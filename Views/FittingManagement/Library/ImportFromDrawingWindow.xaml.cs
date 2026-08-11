using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>
    /// Import from Drawing — tái sử dụng fitting từ bản vẽ dự án cũ: chọn 1 file .dwg, quét bảng fitting
    /// table trong đó, xem trước rồi tick chọn fitting cần đưa vào project đang active.
    /// Code-behind tối thiểu: mọi logic đọc/ghi nằm ở <see cref="IMasterLibraryService"/>.
    /// </summary>
    public partial class ImportFromDrawingWindow : Window
    {
        #region Fields
        private const string LOG_PREFIX = "[ImportFromDrawingWindow]";

        private readonly IMasterLibraryService _masterService;
        private List<ImportedFittingRow> _allRows = new List<ImportedFittingRow>();
        private string _scannedPath;

        /// <summary>Đang chạy import (nút Import biến thành Cancel).</summary>
        private bool _importing;
        /// <summary>User đã bấm huỷ — vòng lặp trong service sẽ dừng ở block kế tiếp.</summary>
        private bool _cancelRequested;

        /// <summary>True nếu đã import ít nhất 1 fitting — để cửa sổ gọi biết mà refresh grid.</summary>
        public bool ImportedSomething { get; private set; }
        #endregion

        #region Constructor
        /// <summary>Khởi tạo cửa sổ Import from Drawing.</summary>
        public ImportFromDrawingWindow(IMasterLibraryService masterService)
        {
            InitializeComponent();
            _masterService = masterService ?? throw new ArgumentNullException(nameof(masterService));
            Debug.WriteLine($"{LOG_PREFIX} Khởi tạo.");
        }
        #endregion

        #region Event Handlers
        private void BtnBrowse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Select the old project drawing containing the fitting table",
                Filter = "AutoCAD Drawing (*.dwg)|*.dwg|All files (*.*)|*.*",
                CheckFileExists = true
            };
            if (dlg.ShowDialog(this) != true) return;

            TxtDwgPath.Text = dlg.FileName;
            TxtStatus.Text = "Click Scan Table to read the fitting table in this drawing.";
            BtnImport.IsEnabled = false;
            GridRows.ItemsSource = null;
            _allRows.Clear();
        }

        private void BtnScan_Click(object sender, RoutedEventArgs e)
        {
            string path = TxtDwgPath.Text;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                MessageBox.Show("No source drawing selected.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu quét bảng: {path}");
            WaitCursor.Set(true);
            try
            {
                _allRows = _masterService.ScanFittingTableFromDrawing(path) ?? new List<ImportedFittingRow>();
                _scannedPath = path;
                ApplyFilter();

                int existing = _allRows.Count(r => r.AlreadyInProject);
                int noBlock = _allRows.Count(r => r.BlockCount == 0);
                TxtStatus.Text = $"Found {_allRows.Count} fitting(s) — {existing} already in project, {noBlock} without a block.";
                BtnImport.IsEnabled = _allRows.Count > 0;
                Debug.WriteLine($"{LOG_PREFIX} Quét THÀNH CÔNG — {_allRows.Count} hàng.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI khi quét: {ex.Message}");
                MessageBox.Show(ex.Message, "Cannot Read Table", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtStatus.Text = "Scan failed.";
            }
            finally
            {
                WaitCursor.Set(false);
            }
        }

        private void BtnImport_Click(object sender, RoutedEventArgs e)
        {
            // Đang import → nút này là "Cancel": chỉ bật cờ, vòng lặp trong service tự dừng ở block kế tiếp.
            if (_importing)
            {
                _cancelRequested = true;
                TxtStatus.Text = "Cancelling — waiting for the current block to finish...";
                return;
            }

            var selected = _allRows.Where(r => r.Selected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("No fitting ticked for import.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            int blocks = selected.Sum(r => Math.Max(r.BlockCount, 1));
            var confirm = MessageBox.Show(
                $"Import {selected.Count} fitting(s) ({blocks} view/block) into the active project?\n\n" +
                "• Fittings already in the project are KEPT AS-IS, never overwritten.\n" +
                "• Project Pos. is NOT imported — run Auto-Assign Pos afterwards.",
                "Confirm Import", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.OK) return;

            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu import {selected.Count} hàng...");
            SetImportingState(true);
            try
            {
                ImportResult result = _masterService.ImportFittingsFromDrawing(_scannedPath, selected, ReportProgress);
                ImportedSomething = result.SuccessCount > 0;

                string msg = _cancelRequested
                    ? $"CANCELLED. Kept {result.SuccessCount} item(s) already imported."
                    : $"Added {result.SuccessCount} item(s) to the Fitting Table.";
                if (result.FailCount > 0) msg += $"\nSkipped {result.FailCount} item(s) already present in the project.";
                if (result.Errors.Count > 0)
                    msg += "\n\nErrors while exporting blocks:\n" + string.Join("\n", result.Errors.Take(10));

                TxtStatus.Text = msg.Replace("\n", "  ");
                MessageBox.Show(msg, "Import Done", MessageBoxButton.OK, MessageBoxImage.Information);

                // Quét lại để cập nhật cột Trạng thái (các hàng vừa import nay đã "đã có trong project").
                SetImportingState(false);
                BtnScan_Click(sender, e);
                return;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI khi import: {ex.Message}");
                MessageBox.Show(ex.Message, "Import Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetImportingState(false);
            }
        }

        /// <summary>
        /// Callback tiến độ do service gọi trước mỗi block. Cập nhật status rồi BƠM message queue để
        /// cửa sổ vẽ lại và nhận được click Cancel — toàn bộ việc nặng chạy trên thread chính của
        /// AutoCAD (API AutoCAD không dùng được từ thread nền) nên không bơm là UI đứng hình.
        /// Trả false khi user đã bấm Cancel → service dừng vòng lặp.
        /// </summary>
        private bool ReportProgress(int done, int total, string blockName)
        {
            TxtStatus.Text = $"Exporting block {done}/{total}: {blockName}";
            Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
            return !_cancelRequested;
        }

        /// <summary>Bật/tắt trạng thái đang import: nút Import đổi thành Cancel, khoá các nút còn lại.</summary>
        private void SetImportingState(bool importing)
        {
            _importing = importing;
            if (importing) _cancelRequested = false;

            BtnImport.Content = importing ? "Cancel" : "Import Selected";
            BtnImport.Background = importing
                ? System.Windows.Media.Brushes.OrangeRed
                : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x28, 0xA7, 0x45));

            BtnScan.IsEnabled = !importing;
            BtnBrowse.IsEnabled = !importing;
            BtnCancel.IsEnabled = !importing;
            GridRows.IsEnabled = !importing;
            WaitCursor.Set(importing);
        }

        private void BtnSelectAll_Click(object sender, RoutedEventArgs e) => SetSelectionForVisible(true);

        private void BtnSelectNone_Click(object sender, RoutedEventArgs e) => SetSelectionForVisible(false);

        private void TxtFilter_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

        private void ChkHideExisting_Changed(object sender, RoutedEventArgs e) => ApplyFilter();

        private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
        #endregion

        #region Private Methods
        /// <summary>Lọc grid theo ô Filter + tuỳ chọn ẩn fitting đã có trong project.</summary>
        private void ApplyFilter()
        {
            string keyword = (TxtFilter.Text ?? "").Trim();
            bool hideExisting = ChkHideExisting.IsChecked == true;

            IEnumerable<ImportedFittingRow> view = _allRows;
            if (hideExisting) view = view.Where(r => !r.AlreadyInProject);
            if (keyword.Length > 0)
                view = view.Where(r =>
                    Contains(r.Cas, keyword) || Contains(r.PartNumber, keyword) ||
                    Contains(r.Title, keyword) || Contains(r.Description, keyword));

            GridRows.ItemsSource = view.ToList();
        }

        private static bool Contains(string source, string keyword) =>
            !string.IsNullOrEmpty(source) && source.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Tick/bỏ tick cho đúng các hàng ĐANG hiển thị (tôn trọng bộ lọc).</summary>
        private void SetSelectionForVisible(bool selected)
        {
            if (!(GridRows.ItemsSource is IEnumerable<ImportedFittingRow> visible)) return;
            foreach (var row in visible.ToList()) row.Selected = selected;
            GridRows.Items.Refresh();
        }
        #endregion
    }

    /// <summary>
    /// Helper đổi con trỏ chuột. KHÔNG đặt tên "Mouse" — trùng tên sẽ che
    /// <c>System.Windows.Input.Mouse</c> cho mọi file khác trong cùng namespace.
    /// </summary>
    internal static class WaitCursor
    {
        public static void Set(bool waiting)
        {
            System.Windows.Input.Mouse.OverrideCursor = waiting ? System.Windows.Input.Cursors.Wait : null;
        }
    }
}
