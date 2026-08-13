using System.Collections.Generic;
using System.Linq;
using System.Windows;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>Một dòng hiển thị trong hai bảng của hộp thoại. Model thuần cho binding.</summary>
    public class PositionConflictRow
    {
        public string FileName { get; set; }
        public string PartId { get; set; }
        public string Name { get; set; }
        public string Group { get; set; }

        /// <summary>New Pos ở bảng trên, Current Pos ở bảng dưới.</summary>
        public string Position { get; set; }
    }

    /// <summary>Quyết định của user khi gặp Position trùng.</summary>
    public enum PositionConflictChoice
    {
        /// <summary>Không làm gì cả.</summary>
        Cancel = 0,

        /// <summary>Chỉ đánh số cho vùng chọn, để nguyên các dòng trùng — user tự sửa sau.</summary>
        LeaveDuplicates = 1,

        /// <summary>Đánh số vùng chọn và đẩy số các dòng bị trùng.</summary>
        Renumber = 2
    }

    /// <summary>
    /// Cảnh báo Position trùng, kèm ĐẦY ĐỦ hai danh sách để user quyết định có cơ sở:
    ///   1. Fitting sắp được đánh số  — File Name / Part ID / Name / Group / **New Pos**
    ///   2. Fitting đang giữ số trùng — File Name / Part ID / Name / Group / **Current Pos**
    ///
    /// Dùng cửa sổ riêng chứ không phải MessageBox: hai bảng 5 cột không thể trình bày ra hồn
    /// bằng chuỗi văn bản, mà thiếu chúng thì user chỉ thấy vài con số trần và không biết mình
    /// đang đồng ý đổi cái gì.
    /// </summary>
    public partial class PositionConflictDialog : Window
    {
        /// <summary>Lựa chọn cuối cùng. Đóng cửa sổ bằng nút X hoặc Esc ⇒ Cancel.</summary>
        public PositionConflictChoice Choice { get; private set; } = PositionConflictChoice.Cancel;

        /// <param name="assign">Các thay đổi thuộc vùng chọn (Primary).</param>
        /// <param name="conflicts">Các fitting khác đang giữ số bị trùng.</param>
        public PositionConflictDialog(IEnumerable<PositionChange> assign, IEnumerable<FittingGroup> conflicts)
        {
            InitializeComponent();

            List<PositionConflictRow> assignRows = (assign ?? Enumerable.Empty<PositionChange>())
                .Where(c => c?.Group != null)
                .Select(c => ToRow(c.Group, c.NewPosition))
                .ToList();

            List<PositionConflictRow> conflictRows = (conflicts ?? Enumerable.Empty<FittingGroup>())
                .Where(g => g != null)
                .Select(g => ToRow(g, g.Position))
                .ToList();

            GridAssign.ItemsSource = assignRows;
            GridConflict.ItemsSource = conflictRows;

            TxtAssignHeader.Text = $"▸ {assignRows.Count} fitting(s) will be numbered:";
            TxtConflictHeader.Text = $"▸ {conflictRows.Count} fitting(s) already hold a clashing number:";

            TxtSummary.Text =
                $"The range you entered clashes with {conflictRows.Count} fitting(s) already in the drawing " +
                $"(clashing numbers: {string.Join(", ", conflictRows.Select(r => r.Position).Distinct())}).\n" +
                "Do you want to resolve them now or later?";
        }

        private static PositionConflictRow ToRow(FittingGroup g, string position) =>
            new PositionConflictRow
            {
                FileName = g.FileName ?? "",
                PartId = g.PartCompleteId ?? "",
                Name = g.Name ?? "",
                Group = FittingBomType.DisplayName(g.BomType),
                Position = position ?? ""
            };

        private void BtnRenumber_Click(object sender, RoutedEventArgs e) => Finish(PositionConflictChoice.Renumber);
        private void BtnLeave_Click(object sender, RoutedEventArgs e) => Finish(PositionConflictChoice.LeaveDuplicates);
        private void BtnCancel_Click(object sender, RoutedEventArgs e) => Finish(PositionConflictChoice.Cancel);

        private void Finish(PositionConflictChoice choice)
        {
            Choice = choice;
            DialogResult = choice != PositionConflictChoice.Cancel;
            Close();
        }
    }
}
