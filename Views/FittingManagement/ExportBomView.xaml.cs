using System.Windows;
using System.Windows.Controls;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>
    /// Tab "Export BOM" — quét fitting đã đặt trong bản vẽ, dựng BOM và xuất ra, kèm ballooning.
    /// Thay thế tab "Fitting Handle" cũ (đã gỡ khỏi palette ở Phase 3).
    ///
    /// PHASE 3 — CHỈ dựng khung UI. Logic ở Phase 9, khi đó sẽ tái dùng phần lớn code sẵn có:
    /// <c>BomPreviewWindow</c>, <c>BomScanCache</c>, <c>InteractivePlaceBalloon</c>,
    /// <c>MassAutoBalloon</c> (hiện vẫn nằm trong <c>FittingHandleView</c> — file được GIỮ LẠI
    /// dù đã bỏ khỏi palette, chính vì lý do này).
    /// </summary>
    public partial class ExportBomView : UserControl
    {
        public ExportBomView()
        {
            InitializeComponent();
        }

        private void BtnScanFittings_Click(object sender, RoutedEventArgs e) => NotImplementedYet("Scan Fittings");
        private void BtnExportBom_Click(object sender, RoutedEventArgs e) => NotImplementedYet("Export BOM");

        private void BtnPlaceBalloon_Click(object sender, RoutedEventArgs e)
        {
            string mode = RdoBalloonAuto.IsChecked == true ? "Automatic" : "Manual";
            NotImplementedYet($"Place Balloon ({mode})");
        }

        private static void NotImplementedYet(string feature)
        {
            MessageBox.Show($"\"{feature}\" is not implemented yet (planned for Phase 9).",
                "Not available yet", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
