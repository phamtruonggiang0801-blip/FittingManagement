using System.Collections.Generic;
using System.Linq;
using System.Windows;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>Hướng xử lý lệch dữ liệu mà user chọn.</summary>
    public enum DataSyncChoice
    {
        /// <summary>Không làm gì.</summary>
        Cancel = 0,

        /// <summary>Tin catalog — ghi đè lại attribute trên bản vẽ.</summary>
        Push = 1,

        /// <summary>Tin bản vẽ — cập nhật catalog theo giá trị user đã sửa tay.</summary>
        Pull = 2
    }

    /// <summary>
    /// Liệt kê các fitting có dữ liệu lệch giữa catalog và bản vẽ, cho user chọn hướng xử lý.
    ///
    /// Mỗi dòng mở rộng được (RowDetails) để xem đúng field nào lệch và hai giá trị đang là gì —
    /// không có phần đó thì user phải chọn Push/Pull mà không biết mình sắp mất giá trị nào.
    /// </summary>
    public partial class DataSyncDialog : Window
    {
        /// <summary>Lựa chọn cuối cùng. Đóng bằng ✕ hoặc Esc ⇒ Cancel.</summary>
        public DataSyncChoice Choice { get; private set; } = DataSyncChoice.Cancel;

        /// <summary>Các dòng user đã tick — chỉ hợp lệ khi <see cref="Choice"/> khác Cancel.</summary>
        public List<FittingDrift> SelectedDrifts { get; private set; } = new List<FittingDrift>();

        private readonly List<FittingDrift> _all;
        private readonly int _scopeCount;

        /// <param name="scopeCount">
        /// Số fitting ĐANG CHỌN mà lần dò này xét tới. Nêu ra để user không nhầm với con số tổng
        /// trên thanh trạng thái — Check Data Sync chỉ xử lý vùng chọn, không xử lý cả bảng.
        /// </param>
        public DataSyncDialog(List<FittingDrift> drifts, int scopeCount = 0)
        {
            InitializeComponent();

            _all = drifts ?? new List<FittingDrift>();
            _scopeCount = scopeCount;
            GridDrifts.ItemsSource = _all;

            int cannotPull = _all.Count(d => !d.CanPull);
            string note = cannotPull > 0
                ? $" {cannotPull} of them can only be pushed (their instances hold different values)."
                : "";

            string scope = _scopeCount > 0
                ? $" — checked the {_scopeCount} fitting(s) you selected, not the whole table"
                : "";

            TxtSummary.Text =
                $"{_all.Count} fitting(s) differ between the tool catalog and the drawing attributes{scope}.\n" +
                "Usually because someone edited them by hand with ATTEDIT or the AutoCAD Properties palette." + note +
                "\nExpand a row to see exactly which fields differ.";
        }

        private void BtnPush_Click(object sender, RoutedEventArgs e) => Finish(DataSyncChoice.Push);

        private void BtnPull_Click(object sender, RoutedEventArgs e) => Finish(DataSyncChoice.Pull);

        private void BtnCancel_Click(object sender, RoutedEventArgs e) => Finish(DataSyncChoice.Cancel);

        private void Finish(DataSyncChoice choice)
        {
            if (choice != DataSyncChoice.Cancel)
            {
                // Lọc theo tick. Với Pull thì bỏ luôn dòng không pull được — để lại chỉ khiến user
                // tưởng đã xử lý xong trong khi service sẽ bỏ qua chúng.
                SelectedDrifts = _all
                    .Where(d => d.IsSelected)
                    .Where(d => choice != DataSyncChoice.Pull || d.CanPull)
                    .ToList();

                if (SelectedDrifts.Count == 0)
                {
                    MessageBox.Show(
                        choice == DataSyncChoice.Pull
                            ? "None of the ticked rows can be pulled."
                            : "No row is ticked.",
                        "Nothing to do", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
            }

            Choice = choice;
            DialogResult = choice != DataSyncChoice.Cancel;
            Close();
        }
    }
}
