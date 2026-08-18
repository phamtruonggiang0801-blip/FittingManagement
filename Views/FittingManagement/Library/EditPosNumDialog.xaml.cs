using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>
    /// Dialog nhỏ để sửa <see cref="CatalogItem.ProjectPosNum"/> cho item(s) đang chọn trong Item Library.
    /// Thay cho việc edit trực tiếp trên Grid.
    /// </summary>
    public partial class EditPosNumDialog : Window
    {
        private readonly IList<CatalogItem> _items;
        private readonly IList<CatalogItem> _catalog;

        /// <param name="catalog">
        /// Toàn bộ catalog để dò POS trùng. Null = bỏ qua bước kiểm tra (giữ tương thích chỗ gọi cũ).
        /// </param>
        public EditPosNumDialog(IList<CatalogItem> items, IList<CatalogItem> catalog = null)
        {
            InitializeComponent();
            _items = items;
            _catalog = catalog;

            LblSummary.Text = _items.Count == 1
                ? $"Item: {_items[0].Title ?? _items[0].BlockName}"
                : $"{_items.Count} items selected";

            var distinctPos = _items.Select(i => i.ProjectPosNum).Distinct().ToList();
            TxtPosNum.Text = distinctPos.Count == 1 ? distinctPos[0] : "";
            TxtPosNum.Focus();
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            string newPos = (TxtPosNum.Text ?? "").Trim();

            // Chuẩn hoá về D3 như Auto-Assign Pos ghi ra: gõ "5" mà lưu "5" thì trên bảng nhìn ra 2 POS
            // khác nhau ("5" vs "005") dù cùng một số.
            if (newPos.Length > 0)
            {
                int parsed;
                if (!int.TryParse(newPos, out parsed) || parsed < 0)
                {
                    MessageBox.Show("Pos must be a whole number (or empty to clear it).",
                        "Edit Pos Num", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtPosNum.Focus();
                    TxtPosNum.SelectAll();
                    return;
                }
                newPos = parsed.ToString("D3");
            }

            if (!ConfirmDuplicate(newPos)) return;

            foreach (var item in _items) item.ProjectPosNum = newPos;
            DialogResult = true;
            Close();
        }

        /// <summary>
        /// Cảnh báo nếu POS này đang được fitting KHÁC dùng — vẫn cho lưu nếu user xác nhận.
        /// Chỉ so giữa các Part ID KHÁC NHAU: các view của cùng 1 fitting dùng chung POS là đúng thiết kế,
        /// cảnh báo ở đó chỉ gây nhiễu.
        ///
        /// Với fitting Hull, xác nhận xong sẽ KHÔNG để 2 số trùng nhau: tool dời fitting này tới vị trí đó
        /// rồi đánh lại POS cả nhóm thành dãy liên tục (xem FittingTableWindow.ApplyPosEditAsReorder) —
        /// nên câu hỏi phải nói đúng việc sắp xảy ra, không nói "vẫn lưu số trùng".
        /// </summary>
        private bool ConfirmDuplicate(string newPos)
        {
            if (_catalog == null || newPos.Length == 0) return true;

            var editedParts = new HashSet<string>(
                _items.Select(i => i.PartNumber ?? "").Where(p => p.Length > 0),
                System.StringComparer.OrdinalIgnoreCase);

            var clashes = _catalog
                .Where(c => !string.IsNullOrWhiteSpace(c.ProjectPosNum))
                .Where(c => NormalizePos(c.ProjectPosNum) == newPos)
                .Where(c => !editedParts.Contains(c.PartNumber ?? ""))
                .GroupBy(c => c.PartNumber ?? c.BlockName ?? "")
                .Select(g => g.First().Title ?? g.First().BlockName ?? g.Key)
                .ToList();

            if (clashes.Count == 0) return true;

            bool isHull = _items.Any(i =>
            {
                string t = (i.BomType ?? "").Trim().ToUpperInvariant();
                return t == "HULL" || t == "DETAIL";
            });

            string first = clashes[0];
            string who = clashes.Count == 1 ? first : $"{first} (+{clashes.Count - 1} more)";

            string message = isHull
                ? $"Pos {newPos} belongs to {who}.\n\nMove here and renumber the rest?"
                : $"Pos {newPos} is already used by {who}.\n\nSave anyway?";

            var answer = MessageBox.Show(message, "Pos already used", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            return answer == MessageBoxResult.Yes;
        }

        /// <summary>So POS theo GIÁ TRỊ SỐ — "5", "05", "005" phải được coi là cùng một POS.</summary>
        private static string NormalizePos(string pos)
        {
            int n;
            return int.TryParse((pos ?? "").Trim(), out n) ? n.ToString("D3") : (pos ?? "").Trim();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void TxtPosNum_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) BtnOk_Click(sender, e);
        }
    }
}
