using System.Windows;
using System.Windows.Controls;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>
    /// Tab "Detail Manager" — liệt kê các Detail của bản vẽ và fitting nằm trong từng Detail.
    ///
    /// PHASE 3 — CHỈ dựng khung UI. Logic "Get Detail" chưa được định nghĩa nghiệp vụ
    /// (user chốt "làm sau"), sẽ triển khai ở Phase 11.
    /// </summary>
    public partial class DetailManagerView : UserControl
    {
        public DetailManagerView()
        {
            InitializeComponent();
        }

        private void BtnGetDetail_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show(
                "\"Get Detail\" is not implemented yet (planned for Phase 11).\n\n" +
                "The business rules for this feature have not been defined yet.",
                "Not available yet", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void GridDetails_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Phase 11: đổ Detail Name + danh sách fitting của Detail được chọn xuống pane dưới.
        }
    }
}
