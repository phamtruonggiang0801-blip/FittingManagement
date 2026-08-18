using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>
    /// Một dòng trên <c>GridDetails</c> — bọc <see cref="DetailDeclaration"/> thêm số thứ tự hiển thị.
    /// </summary>
    public class DetailRow
    {
        public int No { get; set; }
        public string Name { get; set; }
        public int Quantity { get; set; }
        public int FittingCount { get; set; }

        /// <summary>Bản ghi gốc — nơi giữ trạng thái "user đã sửa tay QTY".</summary>
        public DetailDeclaration Source { get; set; }
    }

    /// <summary>
    /// Tab "Detail Manager" — quản lý DANH SÁCH KHAI BÁO Detail của bản vẽ.
    ///
    /// **Vai trò trong toàn hệ (user chốt 2026-08-14F):** đây là **danh sách đóng** để đối chiếu.
    /// Tab Export BOM quét khung A1 ra một đống nhãn, nhưng chỉ nhãn nào CÓ TÊN trong danh sách này
    /// mới được nhận là Detail. Trước đây regex tự đoán nên vừa nuốt nhầm nhãn view ("DETAIL EIL 4")
    /// vừa bỏ sót hậu tố ("Det.3m" bị gộp vào "Det.3") — xem SESSION_LOG session 2026-08-14E/F.
    ///
    /// Nguồn dữ liệu: block có tên chứa "working details" trong bản vẽ
    /// (<see cref="IDetailManagerService.ScanDeclaredDetails"/>).
    /// </summary>
    public partial class DetailManagerView : UserControl
    {
        private const string LOG_PREFIX = "[DetailManagerView]";

        private readonly IDetailManagerService _service;

        /// <summary>
        /// Khai báo đang hiện trên grid. Giữ ở mức view để lần "Get Detail" sau còn biết QTY nào
        /// user đã sửa tay mà không ghi đè lên.
        /// </summary>
        private List<DetailDeclaration> _declarations = new List<DetailDeclaration>();

        public DetailManagerView()
        {
            InitializeComponent();
            _service = new DetailManagerService();
        }

        /// <summary>Danh sách tên Detail đã khai báo — Export BOM dùng làm bộ lọc đối chiếu.</summary>
        public IReadOnlyList<DetailDeclaration> Declarations => _declarations;

        /// <summary>
        /// Hỏi user CHỌN block khai báo rồi đọc danh sách Detail trong đó.
        ///
        /// Bắt chọn chứ không tự dò theo tên (user chốt 2026-08-14G) — tên block khác nhau giữa các
        /// bản vẽ. Phải trả focus về bản vẽ trước, nếu không thao tác pick sẽ không ăn (CLAUDE.md §9).
        ///
        /// Giữ nguyên QTY user đã sửa tay: bản vẽ có thể khai báo thiếu/thừa nhãn, mà con số user tự
        /// chỉnh là quyết định nghiệp vụ — quét lại không được xoá nó.
        /// </summary>
        private void BtnGetDetail_Click(object sender, RoutedEventArgs e)
        {
            Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
            try
            {
                DetailScanResult result = _service.ScanDeclaredDetails();

                if (result.Cancelled) { SetStatus("Cancelled."); return; }

                if (result.Details.Count == 0)
                {
                    string picked = result.SourceMissing
                        ? "no block"
                        : $"\"{string.Join(", ", result.SourceBlocks)}\"";
                    SetStatus($"No Detail label found in {picked}.");
                    MessageBox.Show(
                        $"No Detail label was found in {picked}.\n\n" +
                        "Expected text such as \"DET.1\", \"DET.3M\" or \"Detail 12\" inside the block.\n" +
                        "Pick the block that holds the Detail list and try again.",
                        "No Detail found", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                CarryOverManualQuantities(result.Details);
                _declarations = result.Details;
                BindGrid();

                // Chia sẻ sang tab Export BOM: từ đây bước scan chỉ nhận nhãn CÓ TRONG danh sách này,
                // và tên Project/Item đi thẳng vào db_<project>_<drawing>.json khi bấm "Save To DB".
                var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
                FittingDetailRegistry.SetDeclared(doc, _declarations);
                FittingDetailRegistry.SetProjectInfo(doc, TxtProjectName.Text, TxtItemName.Text);

                var notes = new List<string>();
                if (result.UsedNestedFallback)
                    notes.Add("read from nested blocks — check QTY of Det., it may be counted twice");
                if (result.UnparsedLabels.Count > 0)
                    notes.Add($"{result.UnparsedLabels.Count} label(s) contain \"det\" but could not be read " +
                              $"(e.g. \"{result.UnparsedLabels[0]}\")");

                SetStatus($"{_declarations.Count} Detail(s) from {result.TotalLabels} label(s) " +
                          $"in [{string.Join(", ", result.SourceBlocks)}]." +
                          (notes.Count > 0 ? "  ⚠ " + string.Join("; ", notes) + "." : ""));
            }
            catch (Exception ex)
            {
                SetStatus("Get Detail failed.");
                MessageBox.Show(FittingErrorText.Describe(ex), "Get Detail failed",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Chuyển giá trị QTY user đã sửa tay từ danh sách CŨ sang danh sách vừa quét (khớp theo tên).
        /// Detail mới xuất hiện thì dùng số đếm được.
        /// </summary>
        private void CarryOverManualQuantities(List<DetailDeclaration> fresh)
        {
            var overridden = _declarations
                .Where(d => d.IsQuantityOverridden)
                .ToDictionary(d => d.Name, d => d.Quantity, StringComparer.OrdinalIgnoreCase);

            if (overridden.Count == 0) return;

            int kept = 0;
            foreach (DetailDeclaration d in fresh)
            {
                if (!overridden.TryGetValue(d.Name, out int qty)) continue;
                d.Quantity = qty;
                d.IsQuantityOverridden = true;
                kept++;
            }
            Debug.WriteLine($"{LOG_PREFIX} Giữ lại {kept} giá trị QTY user đã sửa tay.");
        }

        private void BindGrid()
        {
            var rows = _declarations
                .Select((d, i) => new DetailRow
                {
                    No = i + 1,
                    Name = d.Name,
                    Quantity = d.Quantity,
                    FittingCount = d.FittingCount,
                    Source = d
                })
                .ToList();

            GridDetails.ItemsSource = rows;
        }

        /// <summary>
        /// User sửa cột "QTY of Det." → ghi ngược vào <see cref="DetailDeclaration"/> và đánh dấu đã
        /// sửa tay. Đọc giá trị từ <c>EditingElement</c> vì lúc này binding CHƯA commit về nguồn.
        /// </summary>
        private void GridDetails_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            try
            {
                if (e.EditAction != DataGridEditAction.Commit) return;

                var row = e.Row?.Item as DetailRow;
                var box = e.EditingElement as TextBox;
                if (row?.Source == null || box == null) return;

                if (!int.TryParse(box.Text, out int qty) || qty < 0)
                {
                    // Giá trị vô lý — trả về số cũ thay vì ghi bừa.
                    box.Text = row.Source.Quantity.ToString();
                    SetStatus("QTY of Det. must be a whole number of 0 or more.");
                    return;
                }

                row.Source.Quantity = qty;
                row.Source.IsQuantityOverridden = qty != row.Source.ScannedQuantity;
                row.Quantity = qty;

                SetStatus(row.Source.IsQuantityOverridden
                    ? $"{row.Name}: QTY of Det. set to {qty} manually (scanned {row.Source.ScannedQuantity})."
                    : $"{row.Name}: QTY of Det. back to the scanned value ({qty}).");
            }
            catch (Exception ex)
            {
                // Exception lọt ra khỏi event handler WPF là crash cả AutoCAD.
                Debug.WriteLine($"{LOG_PREFIX} LỖI CellEditEnding: {ex.Message}");
            }
        }

        private void GridDetails_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var row = GridDetails.SelectedItem as DetailRow;
            TxtDetailName.Text = row?.Name ?? "";

            // Danh sách fitting của từng Detail sẽ được đổ vào khi nối với kết quả scan bên Export BOM.
            GridDetailFittings.ItemsSource = null;
        }

        private void SetStatus(string text)
        {
            TxtStatus.Text = text;
            Debug.WriteLine($"{LOG_PREFIX} {text}");
        }
    }
}
