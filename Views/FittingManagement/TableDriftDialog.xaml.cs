using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>Một dòng hiển thị trong DataGrid — bọc <see cref="FittingTableDiff"/> thêm cột mô tả
    /// đã dịch sẵn, không bắt XAML tự suy luận từ Kind.</summary>
    public class TableDriftRow
    {
        public string KindDisplay { get; set; }
        public string PartNumber { get; set; }
        public string Field { get; set; }
        public string InTable { get; set; }
        public string InCatalog { get; set; }
    }

    /// <summary>
    /// Menu chuột phải → Check Table vs Drawing.
    ///
    /// Trước đây là 1 MessageBox liệt kê tối đa 15 dòng rồi đóng luôn — "chết", không theo dõi được
    /// gì thêm (user báo lỗi: xem xong không biết bảng còn khác gì nữa, phải bấm lại từ đầu để xem
    /// tiếp). Cửa sổ này thay bằng DataGrid đầy đủ + nút Rescan để dò lại TẠI CHỖ (không phải đóng mở
    /// lại), cho user vừa sửa tay trên bản vẽ vừa theo dõi danh sách co lại dần.
    /// </summary>
    public partial class TableDriftDialog : Window
    {
        /// <summary>true nếu user bấm "Redraw Table Now" — caller tự thực hiện việc vẽ lại (đi qua
        /// đúng luồng Insert hiện có), dialog này không tự vẽ.</summary>
        public bool RedrawRequested { get; private set; }

        private readonly Func<List<FittingTableDiff>> _rescan;

        /// <param name="diffs">Danh sách sai khác ban đầu (đã dò trước khi mở dialog).</param>
        /// <param name="rescan">Gọi lại để dò MỚI — trả về danh sách sai khác hiện tại. Cũng cập nhật
        /// việc tô đỏ trên palette (caller tự làm bên trong hàm này trước khi trả về).</param>
        public TableDriftDialog(List<FittingTableDiff> diffs, Func<List<FittingTableDiff>> rescan)
        {
            InitializeComponent();
            _rescan = rescan;
            Bind(diffs);
        }

        private void Bind(List<FittingTableDiff> diffs)
        {
            diffs = diffs ?? new List<FittingTableDiff>();

            int deleted = diffs.Count(d => d.Kind == "deleted-in-drawing");
            int edited = diffs.Count(d => d.Kind == "edited-in-drawing");
            int stale = diffs.Count(d => d.Kind == "changed" || d.Kind == "extra-in-table");

            GridDiffs.ItemsSource = diffs
                .OrderBy(d => d.Kind, StringComparer.Ordinal)
                .ThenBy(d => d.PartNumber, StringComparer.OrdinalIgnoreCase)
                .Select(ToRow)
                .ToList();

            TxtSummary.Text = diffs.Count == 0
                ? "The drawn Fitting Table matches both the drawing and the catalog."
                : $"{diffs.Count} difference(s) — {deleted} deleted from the drawing, {edited} hand-edited, {stale} out of date.";

            TxtLastScan.Text = $"Last scan: {DateTime.Now:HH:mm:ss}";
            BtnRedraw.IsEnabled = diffs.Count > 0;
        }

        private static TableDriftRow ToRow(FittingTableDiff d) => new TableDriftRow
        {
            KindDisplay = KindDisplay(d.Kind),
            PartNumber = d.PartNumber ?? "",
            Field = d.Field ?? "",
            InTable = d.InTable ?? "",
            InCatalog = d.InCatalog ?? ""
        };

        private static string KindDisplay(string kind)
        {
            switch (kind)
            {
                case "deleted-in-drawing": return "Deleted from drawing";
                case "edited-in-drawing": return "Hand-edited";
                case "extra-in-table": return "No longer in catalog";
                case "changed": return "Out of date";
                default: return kind ?? "";
            }
        }

        private void BtnRescan_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                List<FittingTableDiff> fresh = _rescan?.Invoke() ?? new List<FittingTableDiff>();
                Bind(fresh);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not rescan: {ex.Message}", "Rescan failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnRedraw_Click(object sender, RoutedEventArgs e)
        {
            RedrawRequested = true;
            DialogResult = true;
            Close();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            RedrawRequested = false;
            DialogResult = false;
            Close();
        }
    }
}
