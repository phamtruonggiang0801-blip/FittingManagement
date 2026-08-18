using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.IO;
using Microsoft.Win32;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement;
using MCG_FittingManagement.Utilities;
using MCG_FittingManagement.Utilities.FittingManagement;
using Autodesk.AutoCAD.DatabaseServices;

// GIẢI QUYẾT LỖI XUNG ĐỘT TÊN DATATABLE
using DataTable = System.Data.DataTable;
using DataRow = System.Data.DataRow;
using DataColumn = System.Data.DataColumn;
// GIẢI QUYẾT LỖI XUNG ĐỘT TÊN VISIBILITY (AutoCAD vs WPF)
using Visibility = System.Windows.Visibility;

namespace MCG_FittingManagement.Views.FittingManagement
{
    public partial class BomPreviewWindow : Window
    {
        private const string LOG_PREFIX = "[BomPreviewWindow]";

        private readonly IFittingManagementService _service;
        private readonly BomMode _mode;
        private DataTable _bomDataTable;
        private List<BomHarvestRecord> _lastScanResults;

        public BomPreviewWindow(IFittingManagementService service, BomMode mode)
        {
            InitializeComponent();
            _service = service;
            _mode = mode;
            ApplyMode();
            InitializeEmptyGrid();
            RestoreFromCache();
        }

        /// <summary>Bản vẽ đang hoạt động, null nếu không có bản vẽ nào mở.</summary>
        private static Autodesk.AutoCAD.ApplicationServices.Document ActiveDoc =>
            Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;

        /// <summary>
        /// Dựng lại bảng từ dữ liệu đã cộng dồn của TẤT CẢ bản vẽ đã scan trong phiên này. Cache nằm
        /// NGOÀI vòng đời cửa sổ nên đóng/mở lại cửa sổ không mất kết quả scan.
        /// </summary>
        /// <returns>True nếu có dữ liệu và đã dựng lại bảng.</returns>
        private bool RestoreFromCache()
        {
            try
            {
                var merged = BomScanCache.GetMerged(_mode);
                if (merged.Count == 0) return false;

                RebuildBomTable(merged);
                // Cache không biết bản vẽ có bị sửa sau lúc scan hay không — nói rõ đây là số cũ.
                int groups = merged.Select(r => r.PanelName).Distinct().Count();
                TxtStatus.Text = $"Restored {groups} group(s) from previous scans — Scan more frames to add them in.";
                Debug.WriteLine($"{LOG_PREFIX} Restored {merged.Count} records from cache.");
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} RestoreFromCache error: {ex.Message}");
                return false;
            }
        }

        /// <summary>Xoá toàn bộ dữ liệu đã cộng dồn để bắt đầu một BOM mới.</summary>
        private void BtnClearScans_Click(object sender, RoutedEventArgs e)
        {
            int drawings = BomScanCache.CountDrawings(_mode);
            if (drawings == 0) { TxtStatus.Text = "Nothing to clear."; return; }

            var answer = MessageBox.Show(
                $"Clear scanned data of {drawings} drawing(s)?\n\nThe table will be emptied and you will have to scan again.",
                "Clear All Scans", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;

            BomScanCache.ClearAll(_mode);
            _lastScanResults = null;
            InitializeEmptyGrid();
            TxtStatus.Text = "Cleared. Ready to scan.";
        }

        private void ApplyMode()
        {
            if (_mode == BomMode.Hull)
            {
                Title = "Hull BOM Export";
                TxtModeLabel.Text = "Hull BOM Export";
                BtnScanDrawing.Content = "Scan Hull from Drawing";
                // Hull: POS cố định từ Fitting Table và được TỰ ĐỘNG nạp khi Scan (OverlayHullPositions) —
                // không cần nút "Sync Pos from Item Lib" thủ công nữa (ẩn). Nút Sync Pos to CAD cũng ẩn.
                MenuItemSyncPosFromItemLib.Visibility = Visibility.Collapsed;
                BtnSyncPosToCad.Visibility = Visibility.Collapsed;
            }
            else
            {
                Title = "Equipment BOM Export";
                TxtModeLabel.Text = "Equipment BOM Export";
                BtnScanDrawing.Content = "Scan Equipment from Drawing";
                MenuItemSyncPosFromItemLib.Visibility = Visibility.Collapsed;
                BtnSyncPosToCad.Visibility = Visibility.Visible;
            }
        }

        private void InitializeEmptyGrid()
        {
            _bomDataTable = new DataTable();
            foreach (var h in EquipmentFixedColumns) _bomDataTable.Columns.Add(h, typeof(string));
            GridBomMatrix.ItemsSource = _bomDataTable.DefaultView;
        }

        // Cột cố định của form Hull BOM (theo template Excel).
        private static readonly HashSet<string> HullFixedColumns = new HashSet<string>
        { "POS.", "Vault name", "Part ID", "X.Class", "Description" };

        // Equipment: cột đầu là "Order No." — số thứ tự fitting bên Fitting Table (CategorySortOrder).
        // Equipment KHÔNG có POS chung cho cả dòng (mỗi panel 1 POS riêng, nằm ở các cột "<panel> Pos"),
        // nên thuật ngữ ở nhóm này là Order No. chứ không phải Pos.
        private static readonly string[] EquipmentFixedColumns =
        { "Order No.", "Vault name", "Part ID", "X.Class", "Description" };

        private void GridBomMatrix_AutoGeneratingColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
        {
            // Binding path của WPF dùng '.' làm dấu phân cách property: cột DataTable tên "X.Class" bị
            // hiểu thành property "X" → sub-property "Class" (không tồn tại trên DataRowView) nên ô LUÔN
            // rỗng dù DataTable có dữ liệu; "POS." (chấm cuối) cũng hỏng tương tự. Đổi sang binding kiểu
            // indexer "[tên cột]" — trong ngoặc vuông, '.' được coi là ký tự thường của khóa indexer.
            // Áp dụng cho MỌI cột có dấu chấm: cột cố định Hull (POS./X.Class) lẫn cột Detail/Qty sinh
            // động theo tên khung A1 (VIEW_NAME có thể chứa dấu chấm).
            if (e.PropertyName.Contains(".") && e.Column is DataGridBoundColumn boundColumn)
            {
                boundColumn.Binding = new System.Windows.Data.Binding("[" + e.PropertyName + "]");
                // SortMemberPath mặc định lấy theo binding path ("[X.Class]") → sort sẽ hỏng. Trả về tên cột thật.
                e.Column.SortMemberPath = e.PropertyName;
            }

            // ---- Form Hull BOM (POS. | Vault name | Part ID | X.Class | Description | Detail Qty...) ----
            if (_mode == BomMode.Hull)
            {
                e.Column.IsReadOnly = true; // Pos sửa ở Item Library; các cột thông tin chỉ hiển thị.
                if (e.PropertyName == "Description")
                    e.Column.Width = new DataGridLength(1, DataGridLengthUnitType.Star);
                else if (!HullFixedColumns.Contains(e.PropertyName))
                {
                    // Cột Detail (Qty) — nền xanh nhạt, ô đã sửa tay chuyển vàng. Sửa bằng double-click
                    // (mở QtyInputWindow), KHÔNG mở edit trực tiếp trên grid — xem GridBomMatrix_MouseDoubleClick.
                    e.Column.CellStyle = BuildQtyCellStyle(e.PropertyName);
                }
                return;
            }

            if (EquipmentFixedColumns.Contains(e.PropertyName))
            {
                e.Column.IsReadOnly = true;
                if (e.PropertyName == "Description") e.Column.Width = new DataGridLength(1, DataGridLengthUnitType.Star);
            }
            else if (e.PropertyName.EndsWith(" Qty") || e.PropertyName.EndsWith(" Pos"))
            {
                bool isPosColumn = e.PropertyName.EndsWith(" Pos");
                if (isPosColumn)
                {
                    // Hull: Pos được sửa trực tiếp ở Item Library (Auto-Assign Pos / Edit Properties) rồi
                    // kéo qua bằng "Sync Pos from Item Lib" — không cho sửa tay trên grid này nữa.
                    e.Column.IsReadOnly = _mode == BomMode.Hull;
                    Style posStyle = new Style(typeof(DataGridCell));
                    posStyle.Setters.Add(new Setter(BackgroundProperty,
                        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 250, 205))));
                    posStyle.Setters.Add(new Setter(ForegroundProperty, System.Windows.Media.Brushes.Black));
                    e.Column.CellStyle = posStyle;
                }
                else
                {
                    // Cột Qty — sửa tay bằng double-click (QtyInputWindow), ô đã sửa chuyển vàng.
                    e.Column.IsReadOnly = true;
                    e.Column.CellStyle = BuildQtyCellStyle(e.PropertyName);
                }
            }
        }

        #region Manual quantity editing

        // Ngăn cách giữa khóa dòng và tên cột trong khóa ô — ký tự này không xuất hiện trong tên fitting.
        private const string CELL_KEY_SEP = "|@|";

        private static readonly System.Windows.Media.Brush QtyNormalBrush =
            Freeze(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(240, 248, 255)));
        // Vàng: dấu hiệu ô đã bị sửa TAY, số không còn khớp với kết quả quét.
        private static readonly System.Windows.Media.Brush QtyManualBrush =
            Freeze(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 224, 102)));

        private static System.Windows.Media.Brush Freeze(System.Windows.Media.SolidColorBrush b)
        {
            b.Freeze();
            return b;
        }

        /// <summary>Style cho cột số lượng: nền đổi theo việc ô đó đã bị sửa tay hay chưa.</summary>
        private Style BuildQtyCellStyle(string columnName)
        {
            var st = new Style(typeof(DataGridCell));
            // Binding "." → DataContext của ô chính là DataRowView của dòng; converter tự tra bảng sửa tay.
            st.Setters.Add(new Setter(BackgroundProperty, new System.Windows.Data.Binding(".")
            {
                Converter = new ManualQtyBrushConverter(_mode, columnName)
            }));
            st.Setters.Add(new Setter(ForegroundProperty, System.Windows.Media.Brushes.Black));
            st.Setters.Add(new Setter(ToolTipProperty, "Double-click to edit. Manually edited cells turn yellow."));
            return st;
        }

        /// <summary>Trả về nền vàng nếu ô (dòng + cột) đã được user sửa tay.</summary>
        private class ManualQtyBrushConverter : System.Windows.Data.IValueConverter
        {
            private readonly BomMode _mode;
            private readonly string _column;

            public ManualQtyBrushConverter(BomMode mode, string column)
            {
                _mode = mode;
                _column = column;
            }

            public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            {
                var drv = value as System.Data.DataRowView;
                if (drv == null) return QtyNormalBrush;

                string key = BuildRowKey(drv.Row) + CELL_KEY_SEP + _column;
                return BomScanCache.GetManualQty(_mode).ContainsKey(key) ? QtyManualBrush : QtyNormalBrush;
            }

            public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            {
                throw new NotSupportedException();
            }
        }

        /// <summary>
        /// Khóa nhận dạng 1 dòng fitting, phải BỀN qua các lần scan lại (không dùng chỉ số dòng vì thứ tự
        /// dòng đổi khi scan thêm khung mới).
        /// </summary>
        private static string BuildRowKey(DataRow row)
        {
            var cols = row.Table.Columns;
            string vault = cols.Contains("Vault name") ? System.Convert.ToString(row["Vault name"])
                         : cols.Contains("Vault Name") ? System.Convert.ToString(row["Vault Name"]) : "";
            string partId = cols.Contains("Part ID") ? System.Convert.ToString(row["Part ID"]) : "";
            string type = cols.Contains("Type") ? System.Convert.ToString(row["Type"]) : "";
            return $"{vault}|{partId}|{type}";
        }

        /// <summary>
        /// Tên cột DataTable của 1 cột trên grid. `SortMemberPath` chỉ được gán cho cột có dấu chấm
        /// (xem GridBomMatrix_AutoGeneratingColumn) nên phải lần thêm binding path rồi Header.
        /// </summary>
        private static string GetColumnName(DataGridColumn col)
        {
            if (col == null) return null;
            if (!string.IsNullOrEmpty(col.SortMemberPath)) return col.SortMemberPath;

            var bound = col as DataGridBoundColumn;
            var binding = bound != null ? bound.Binding as System.Windows.Data.Binding : null;
            string path = binding != null && binding.Path != null ? binding.Path.Path : null;
            if (!string.IsNullOrEmpty(path))
            {
                // Binding kiểu indexer "[tên cột]" → bóc ngoặc vuông.
                if (path.StartsWith("[") && path.EndsWith("]")) path = path.Substring(1, path.Length - 2);
                return path;
            }
            return col.Header as string;
        }

        /// <summary>
        /// Double-click vào ô số lượng → mở hộp thoại nhập số, tự ghi vào DataTable.
        ///
        /// KHÔNG dùng cơ chế edit sẵn có của DataGrid: cột Detail Hull có dấu chấm trong tên nên phải bind
        /// kiểu indexer "[Det. 1]", lúc DataGrid commit ô thì BindingGroup của dòng ném
        /// NullReferenceException → AutoCAD tắt (đã gặp thật). Ghi thẳng vào DataRow ngoài edit transaction
        /// thì không dính lỗi đó.
        /// Cả thân hàm bọc try/catch: exception lọt ra khỏi event handler WPF là crash cả AutoCAD.
        /// </summary>
        private void GridBomMatrix_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            try
            {
                var cell = FindVisualParent<DataGridCell>(e.OriginalSource as System.Windows.DependencyObject);
                if (cell == null) return;

                string column = GetColumnName(cell.Column);
                var drv = cell.DataContext as System.Data.DataRowView;
                if (drv == null || string.IsNullOrEmpty(column)) return;

                // Chỉ cột số lượng mới sửa được (cột thông tin và cột Pos bỏ qua).
                if (!_bomDataTable.Columns.Contains(column)) return;
                if (_bomDataTable.Columns[column].DataType != typeof(int)) return;

                var row = drv.Row;
                int current = row[column] is int ? (int)row[column] : 0;

                string vault = row.Table.Columns.Contains("Vault name") ? System.Convert.ToString(row["Vault name"])
                             : row.Table.Columns.Contains("Vault Name") ? System.Convert.ToString(row["Vault Name"]) : "";

                var dlg = new QtyInputWindow($"{vault} — {column}", current) { Owner = this };
                if (dlg.ShowDialog() != true) return;

                int qty = dlg.Quantity;
                row[column] = qty > 0 ? (object)qty : System.DBNull.Value;   // 0 → để trống như ô không có số

                string key = BuildRowKey(row) + CELL_KEY_SEP + column;
                BomScanCache.SetManualQty(_mode, key, qty);
                Debug.WriteLine($"{LOG_PREFIX} Manual edit: {key} = {qty}");

                // Ép binding nền tính lại (converter tra bảng sửa tay → ra vàng). KHÔNG gán
                // cell.Background trực tiếp: local value sẽ dính lại khi DataGrid tái dùng container
                // lúc cuộn, làm ô của dòng khác cũng vàng oan.
                var bg = System.Windows.Data.BindingOperations.GetBindingExpression(cell, BackgroundProperty);
                if (bg != null) bg.UpdateTarget();
                else cell.Background = QtyManualBrush;

                TxtStatus.Text = $"{column} of {vault} set to {qty} manually.";
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} MouseDoubleClick error: {ex.Message}");
                FileLogger.LogException(LOG_PREFIX, "GridBomMatrix_MouseDoubleClick", ex);
            }
        }

        /// <summary>Leo ngược visual tree tìm phần tử cha thuộc kiểu T.</summary>
        private static T FindVisualParent<T>(System.Windows.DependencyObject child) where T : System.Windows.DependencyObject
        {
            while (child != null)
            {
                var hit = child as T;
                if (hit != null) return hit;
                child = System.Windows.Media.VisualTreeHelper.GetParent(child);
            }
            return null;
        }

        /// <summary>Đắp lại các giá trị sửa tay lên bảng vừa dựng từ dữ liệu scan.</summary>
        private void ApplyManualOverrides()
        {
            var manual = BomScanCache.GetManualQty(_mode);
            if (manual.Count == 0) return;

            int applied = 0;
            foreach (DataRow row in _bomDataTable.Rows)
            {
                string rowKey = BuildRowKey(row);
                foreach (DataColumn col in _bomDataTable.Columns)
                {
                    if (col.DataType != typeof(int)) continue;

                    int qty;
                    if (!manual.TryGetValue(rowKey + CELL_KEY_SEP + col.ColumnName, out qty)) continue;

                    row[col] = qty > 0 ? (object)qty : System.DBNull.Value;
                    applied++;
                }
            }
            Debug.WriteLine($"{LOG_PREFIX} Re-applied {applied} manual quantity cell(s).");
        }

        /// <summary>Bỏ mọi giá trị sửa tay, trả bảng về đúng số quét được.</summary>
        private void MenuItemResetManualQty_Click(object sender, RoutedEventArgs e)
        {
            int count = BomScanCache.GetManualQty(_mode).Count;
            if (count == 0) { TxtStatus.Text = "No manually edited cell."; return; }

            var answer = MessageBox.Show(
                $"Discard {count} manually edited quantity cell(s) and show the scanned numbers again?",
                "Reset Manual Quantities", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;

            BomScanCache.ClearManualQty(_mode);
            if (_lastScanResults != null) RebuildBomTable(_lastScanResults);
            TxtStatus.Text = $"{count} manual edit(s) discarded.";
        }

        #endregion

        private void BtnScanDrawing_Click(object sender, RoutedEventArgs e)
        {
            // Bắt buộc có active project trước khi scan — BOM chỉ đếm block đã có trong catalog
            var ctx = ActiveProjectContext.Instance;
            if (!ctx.HasActiveProject)
            {
                MessageBox.Show(
                    "No active project.\n\nOpen the \"Fitting Table\" tab → Load Folder before scanning the BOM.",
                    "No Active Project", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            this.Visibility = Visibility.Hidden;
            try
            {
                List<BomHarvestRecord> rawData;
                if (_mode == BomMode.Hull)
                {
                    rawData = _service.HarvestInterfaceBom();
                    if (rawData != null) OverlayHullPositions(rawData);
                }
                else
                {
                    rawData = _service.HarvestStructureBom();
                }

                // Chỉ giữ block đã có trong catalog của Project Folder đang active — loại block copy tự do
                int rawCount = rawData?.Count ?? 0;
                if (rawData != null) rawData = FilterByProjectCatalog(rawData, ctx);
                int excludedCount = rawCount - (rawData?.Count ?? 0);

                if (rawData == null || rawData.Count == 0)
                {
                    TxtStatus.Text = excludedCount > 0
                        ? $"No valid blocks found in active project. ({excludedCount} block(s) excluded — not in Fitting Table)"
                        : "No valid blocks found.";
                    return;
                }

                // CỘNG DỒN vào kết quả các lần scan trước (mỗi lần user chỉ chọn một số khung A1) — scan
                // khung B không được xoá kết quả khung A. Detail nào vừa scan lại thì lấy số mới.
                int newDetailCount = rawData.Select(r => r.PanelName).Distinct().Count();
                int replacedDetails;
                BomScanCache.MergeScan(ActiveDoc, _mode, rawData, out replacedDetails);

                // Bảng hiển thị BOM CHUNG của mọi khung/bản vẽ đã scan trong phiên.
                var merged = BomScanCache.GetMerged(_mode);
                RebuildBomTable(merged);

                int containerCount = merged.Select(r => r.PanelName).Distinct().Count();
                string excludedNote = excludedCount > 0 ? $"  ({excludedCount} excluded — not in Fitting Table)" : "";
                // Nêu rõ số Detail bị ghi đè: nếu khung vừa scan trùng số Detail với khung cũ thì cột cũ bị
                // thay chứ không cộng thêm — user phải thấy để kiểm tra lại số Detail.
                string replacedNote = replacedDetails > 0 ? $"  ({replacedDetails} refreshed)" : "";
                TxtStatus.Text = containerCount > newDetailCount
                    ? $"Scan complete. Added {newDetailCount} — table now shows {containerCount} group(s).{replacedNote}{excludedNote}"
                    : $"Scan complete. Found {containerCount} group(s).{replacedNote}{excludedNote}";
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "System Error", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { this.Visibility = Visibility.Visible; }
        }

        /// <summary>
        /// Build lại toàn bộ _bomDataTable (cột Qty/Pos theo container + row group theo fitting) từ
        /// <paramref name="data"/>. Dùng chung cho Scan (data mới harvest) và Sync Pos from Item Lib
        /// (data cũ, chỉ ProjectPosNum vừa được refresh) — tách riêng để không phải rescan CAD lúc Sync.
        /// </summary>
        private void RebuildBomTable(List<BomHarvestRecord> data)
        {
            _lastScanResults = data;
            _bomDataTable.Clear();
            _bomDataTable.Columns.Clear();

            // Hull dùng form riêng theo template Excel: POS. | Vault name | Part ID | X.Class | Description
            // | (mỗi Detail = 1 cột Qty). Equipment giữ nguyên form ma trận cũ.
            if (_mode == BomMode.Hull) { RebuildHullTable(data); ApplyManualOverrides(); return; }

            foreach (var h in EquipmentFixedColumns) _bomDataTable.Columns.Add(h, typeof(string));

            var uniqueContainers = data.Select(r => r.PanelName).Distinct().OrderBy(p => p).ToList();
            foreach (var container in uniqueContainers)
            {
                _bomDataTable.Columns.Add($"{container} Qty", typeof(int));
                _bomDataTable.Columns.Add($"{container} Pos", typeof(string));
            }

            // Thứ tự dòng bám theo thứ tự fitting trong Fitting Table (CategorySortOrder) để việc đánh POS
            // trên grid khớp với cây bên đó. Accessory xếp NGAY SAU fitting cha (dùng rank của ParentPartId).
            var catalogRank = BuildCatalogOrderMap();
            var groupedFittings = data
                .GroupBy(r => new { r.VaultName, r.ParentPartId, r.IsAccessory })
                .OrderBy(g => RankOf(catalogRank, g.Key.IsAccessory ? g.Key.ParentPartId : g.First().PartId))
                .ThenBy(g => g.Key.IsAccessory ? 1 : 0)
                .ThenBy(g => g.Key.VaultName, StringComparer.OrdinalIgnoreCase);

            foreach (var group in groupedFittings)
            {
                DataRow newRow = _bomDataTable.NewRow();
                // Order No. lấy theo Part ID của CHÍNH fitting; accessory không có số riêng nên mượn số của
                // fitting cha để vẫn đọc được nó thuộc cụm nào.
                int orderNo = RankOf(catalogRank, group.Key.IsAccessory ? group.Key.ParentPartId : group.First().PartId);
                newRow["Order No."]    = orderNo == int.MaxValue ? "" : orderNo.ToString("D3");
                newRow["Vault name"]   = group.Key.VaultName;
                newRow["Part ID"]      = group.First().PartId ?? "";
                newRow["X.Class"]      = group.First().XClass ?? "";
                newRow["Description"]  = group.First().Description ?? "";

                foreach (var container in uniqueContainers)
                {
                    int totalQty = group.Where(r => r.PanelName == container).Sum(r => r.Quantity);
                    if (totalQty > 0)
                    {
                        newRow[$"{container} Qty"] = totalQty;
                        string posNum = group.First().ProjectPosNum;
                        newRow[$"{container} Pos"] = (!string.IsNullOrEmpty(posNum) && int.TryParse(posNum, out int pNum))
                            ? pNum.ToString("D3") : (posNum ?? "");
                        foreach (var r in group.Where(r => r.PanelName == container))
                            r.Position = newRow[$"{container} Pos"].ToString();
                    }
                    else
                    {
                        newRow[$"{container} Pos"] = "";
                    }
                }
                _bomDataTable.Rows.Add(newRow);
            }

            ApplyManualOverrides();

            // POS Equipment đánh TỰ ĐỘNG ngay sau khi dựng bảng (bỏ nút "Auto-Assign Positions") — bảng
            // dựng xong là đã có số, user không phải nhớ bấm thêm.
            AutoAssignEquipmentPositions();

            GridBomMatrix.ItemsSource = null;
            GridBomMatrix.ItemsSource = _bomDataTable.DefaultView;
        }

        /// <summary>
        /// Map Part ID → <b>Order No.</b> (= <c>CategorySortOrder</c>) — chính con số hiện ở đầu tên fitting
        /// bên cây Categories. Dùng cho CẢ hai việc: sắp thứ tự dòng trên BOM cho khớp Fitting Table, và
        /// đổ vào cột "Order No." của Equipment BOM.
        /// </summary>
        private Dictionary<string, int> BuildCatalogOrderMap()
        {
            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var ctx = ActiveProjectContext.Instance;
                if (!ctx.HasActiveProject) return map;

                var items = CatalogJsonStore.Read<CatalogItem>(ctx.CatalogFilePath);
                foreach (var g in items.Where(i => !string.IsNullOrWhiteSpace(i.PartNumber))
                                       .GroupBy(i => i.PartNumber, StringComparer.OrdinalIgnoreCase))
                {
                    int? order = g.Select(i => i.CategorySortOrder).FirstOrDefault(o => o.HasValue);
                    if (order.HasValue) map[g.Key] = order.Value;
                }
                Debug.WriteLine($"{LOG_PREFIX} BuildCatalogOrderMap: {map.Count} Part ID.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} BuildCatalogOrderMap error (giữ thứ tự mặc định): {ex.Message}");
            }
            return map;
        }

        /// <summary>Thứ hạng của 1 Part ID; không có trong catalog → xếp cuối.</summary>
        private static int RankOf(Dictionary<string, int> map, string partId)
        {
            int rank;
            return !string.IsNullOrEmpty(partId) && map.TryGetValue(partId, out rank) ? rank : int.MaxValue;
        }

        /// <summary>
        /// Form Hull BOM theo template Excel (Template-Hull BOM.xlsx):
        ///   POS. | Vault name (CAS) | Part ID | X.Class | Description | [mỗi Detail/A1 = 1 cột Qty].
        /// 1 hàng = 1 fitting (group theo VaultName=CAS). POS = ProjectPosNum (đồng bộ từ Item Library).
        /// </summary>
        private void RebuildHullTable(List<BomHarvestRecord> data)
        {
            _bomDataTable.Columns.Add("POS.", typeof(string));
            _bomDataTable.Columns.Add("Vault name", typeof(string));
            _bomDataTable.Columns.Add("Part ID", typeof(string));
            _bomDataTable.Columns.Add("X.Class", typeof(string));
            _bomDataTable.Columns.Add("Description", typeof(string));

            // Mỗi Detail (khung A1) = 1 cột Qty, tên cột = "Det. <số>" (xem HarvestInterfaceBom).
            // Sort theo SỐ chứ không theo chuỗi: OrderBy(p => p) sẽ cho Det. 1, Det. 10, Det. 11, Det. 2...
            var details = data.Select(r => r.PanelName).Distinct()
                .OrderBy(p => ExtractLeadingNumber(p))
                .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
            foreach (var d in details)
                if (!_bomDataTable.Columns.Contains(d)) _bomDataTable.Columns.Add(d, typeof(int));

            var groups = data
                .GroupBy(r => new { r.VaultName, r.ParentPartId, r.IsAccessory })
                .OrderBy(g => g.Key.IsAccessory ? g.Key.ParentPartId : g.Key.VaultName)
                .ThenBy(g => g.Key.IsAccessory).ThenBy(g => g.Key.VaultName);

            foreach (var g in groups)
            {
                var rep = g.First();
                DataRow row = _bomDataTable.NewRow();

                string pos = rep.ProjectPosNum;
                string posDisplay = (!string.IsNullOrEmpty(pos) && int.TryParse(pos, out int p)) ? p.ToString("D3") : (pos ?? "");
                row["POS."]       = posDisplay;
                row["Vault name"] = g.Key.VaultName;                                   // CAS (File Name)
                row["Part ID"]    = rep.PartId ?? "";                                  // Part ID (400xxx)
                row["X.Class"]    = rep.XClass ?? "";
                row["Description"] = rep.Description ?? "";

                foreach (var d in details)
                {
                    int qty = g.Where(r => r.PanelName == d).Sum(r => r.Quantity);
                    if (qty > 0) row[d] = qty;
                }

                // Gán Position cho record (Sync Pos to CAD ẩn ở Hull nhưng vẫn giữ đồng bộ dữ liệu).
                foreach (var r in g) r.Position = posDisplay;

                _bomDataTable.Rows.Add(row);
            }

            GridBomMatrix.ItemsSource = null;
            GridBomMatrix.ItemsSource = _bomDataTable.DefaultView;
        }

        /// <summary>Cụm chữ số đầu tiên trong tên detail ("Det. 12" → 12) để sort cột theo số.
        /// Tên không chứa chữ số nào → đẩy xuống cuối.</summary>
        private static int ExtractLeadingNumber(string name)
        {
            var m = System.Text.RegularExpressions.Regex.Match(name ?? "", @"\d+");
            return m.Success && int.TryParse(m.Value, out int n) ? n : int.MaxValue;
        }

        /// <summary>
        /// Hull mode — kéo lại ProjectPosNum mới nhất từ Item Library (project catalog) xuống
        /// bảng đã scan, không cần rescan lại toàn bộ bản vẽ. Dùng sau khi user Auto-Assign Pos /
        /// Edit Properties (Pos Num) bên Item Library.
        /// </summary>
        private void BtnSyncPosFromItemLib_Click(object sender, RoutedEventArgs e)
        {
            if (_lastScanResults == null || _lastScanResults.Count == 0)
            {
                MessageBox.Show("Scan the drawing first.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var ctx = ActiveProjectContext.Instance;
            if (!ctx.HasActiveProject)
            {
                MessageBox.Show("No active project. Open \"Fitting Table\" and Load Folder first.",
                    "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            OverlayHullPositions(_lastScanResults);
            RebuildBomTable(_lastScanResults);
            TxtStatus.Text = "Position synced from Item Library.";
        }

        /// <summary>
        /// Hull mode: TỰ ĐỘNG nạp ProjectPosNum (POS) từ Fitting Table (catalog) cho từng fitting đã scan,
        /// khớp theo CAS (record.VaultName ↔ CAS trong BlockName của catalog item). POS cố định từ Fitting
        /// Table nên chạy tự động mỗi lần Scan (không cần Sync thủ công).
        /// </summary>
        private void OverlayHullPositions(List<BomHarvestRecord> records)
        {
            var ctx = ActiveProjectContext.Instance;
            if (!ctx.HasActiveProject) return;

            try
            {
                var projectItems = CatalogJsonStore.Read<CatalogItem>(ctx.CatalogFilePath);

                // Map CAS (trích từ BlockName) -> ProjectPosNum. 1 fitting = 1 CAS.
                var posByCas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in projectItems)
                {
                    if (string.IsNullOrEmpty(p.ProjectPosNum) || string.IsNullOrEmpty(p.BlockName)) continue;
                    var m = System.Text.RegularExpressions.Regex.Match(p.BlockName, @"(?i)CAS-\d{7}");
                    string cas = m.Success ? m.Value.ToUpper() : p.BlockName;
                    if (!posByCas.ContainsKey(cas)) posByCas[cas] = p.ProjectPosNum;
                }

                foreach (var record in records)
                {
                    if (string.IsNullOrEmpty(record.VaultName)) continue;
                    if (posByCas.TryGetValue(record.VaultName, out string pos))
                        record.ProjectPosNum = pos;
                }
                Debug.WriteLine($"{LOG_PREFIX} OverlayHullPositions: matched CAS against {posByCas.Count} project items.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} OverlayHullPositions error: {ex.Message}");
            }
        }

        /// <summary>
        /// Chỉ giữ lại record có PartId tồn tại trong catalog của Project Folder đang active.
        /// Block trong drawing nhưng chưa từng add vào catalog → loại khỏi BOM.
        /// </summary>
        private List<BomHarvestRecord> FilterByProjectCatalog(List<BomHarvestRecord> records, ActiveProjectContext ctx)
        {
            try
            {
                var projectItems = CatalogJsonStore.Read<CatalogItem>(ctx.CatalogFilePath);
                var validPartIds = new HashSet<string>(
                    projectItems.Select(p => p.PartNumber).Where(p => !string.IsNullOrEmpty(p)),
                    StringComparer.OrdinalIgnoreCase);

                // Item chưa có Part ID (non-Block vừa add, block chưa nhập CAS) vẫn phải lên BOM — nhận
                // theo tên định danh (BlockName). Không có nhánh này thì fitting mới add bị loại âm thầm.
                var validNames = new HashSet<string>(
                    projectItems.Select(p => p.BlockName).Where(n => !string.IsNullOrEmpty(n)),
                    StringComparer.OrdinalIgnoreCase);

                var filtered = records
                    .Where(r => (!string.IsNullOrEmpty(r.PartId) && validPartIds.Contains(r.PartId))
                             || (!string.IsNullOrEmpty(r.VaultName) && validNames.Contains(r.VaultName)))
                    .ToList();

                Debug.WriteLine($"{LOG_PREFIX} FilterByProjectCatalog: {filtered.Count}/{records.Count} records kept.");

                // [DIAG] Ghi rõ fitting nào bị loại vì chưa có trong Fitting Table — trước đây chỉ hiện
                // con số "(N excluded)" trên status bar, không biết là fitting nào nên rất khó truy.
                var excluded = records.Except(filtered)
                    .GroupBy(r => new { r.PartId, r.VaultName })
                    .Select(g => $"{(string.IsNullOrEmpty(g.Key.PartId) ? "(trống)" : g.Key.PartId)}/{g.Key.VaultName}×{g.Count()}")
                    .ToList();
                FileLogger.Log(LOG_PREFIX,
                    $"FilterByProjectCatalog: giữ {filtered.Count}/{records.Count} record; catalog có {validPartIds.Count} Part ID." +
                    (excluded.Count > 0
                        ? $" LOẠI (chưa có trong Fitting Table): {string.Join(" ; ", excluded.Take(20))}" +
                          (excluded.Count > 20 ? $" ...(+{excluded.Count - 20})" : "")
                        : " Không loại record nào."));

                return filtered;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} FilterByProjectCatalog error (fallback — no filter): {ex.Message}");
                return records;
            }
        }

        /// <summary>
        /// Đánh POS cho fitting Equipment theo TỪNG panel — chạy TỰ ĐỘNG mỗi lần dựng lại bảng Equipment
        /// (scan mới hoặc khôi phục từ cache), không còn nút bấm.
        ///
        /// Idempotent: thứ tự đánh số suy ra từ thứ tự dòng (Order No. bên Fitting Table) nên chạy lại bao
        /// nhiêu lần cũng ra đúng bộ số đó.
        /// </summary>
        private void AutoAssignEquipmentPositions()
        {
            if (_lastScanResults == null || _lastScanResults.Count == 0) return;
            var uniqueContainers = _lastScanResults.Select(r => r.PanelName).Distinct().ToList();

            // Đánh POS theo ĐÚNG thứ tự dòng đang hiện trên grid (thứ tự Fitting Table) — nếu không, số POS
            // chạy một đằng, dòng xếp một nẻo.
            var catalogRank = BuildCatalogOrderMap();

            foreach (var container in uniqueContainers)
            {
                int posCounter = 1;
                var recordsInContainer = _lastScanResults
                    .Where(r => r.PanelName == container)
                    .GroupBy(r => new { r.VaultName, r.ParentPartId, r.IsAccessory })
                    .OrderBy(g => RankOf(catalogRank, g.Key.IsAccessory ? g.Key.ParentPartId : g.First().PartId))
                    .ThenBy(g => g.Key.IsAccessory ? 1 : 0)
                    .ThenBy(g => g.Key.VaultName, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                foreach (var group in recordsInContainer)
                {
                    string finalPos = posCounter.ToString("D3");
                    foreach (var record in group) record.Position = finalPos;

                    // Nhận dạng dòng bằng Vault name + Part ID (cột "Type" cũ đã bỏ để bảng Equipment
                    // dùng đúng bộ cột như Hull) — Part ID phân biệt được cả accessory lẫn fitting chính.
                    string partId = group.First().PartId ?? "";
                    foreach (DataRow row in _bomDataTable.Rows)
                    {
                        if (row["Vault name"].ToString() == group.Key.VaultName &&
                            row["Part ID"].ToString() == partId)
                        {
                            row[$"{container} Pos"] = finalPos;
                        }
                    }
                    posCounter++;
                }
            }
            // Không Refresh ở đây: hàm chạy ngay trước khi RebuildBomTable gán lại ItemsSource.
        }

        private void BtnSyncPosToCad_Click(object sender, RoutedEventArgs e)
        {
            if (_lastScanResults == null || _lastScanResults.Count == 0) return;

            Autodesk.AutoCAD.ApplicationServices.Document doc =
                Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            Database db = doc.Database;
            int updatedCount = 0;
            this.Visibility = Visibility.Hidden;

            try
            {
                using (doc.LockDocument())
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var blockPosMap = new Dictionary<ObjectId, HashSet<string>>();

                    foreach (var record in _lastScanResults)
                    {
                        if (string.IsNullOrEmpty(record.Position) || record.InstanceHandles == null) continue;
                        foreach (long handleValue in record.InstanceHandles)
                        {
                            Handle h = new Handle(handleValue);
                            if (db.TryGetObjectId(h, out ObjectId objId))
                            {
                                if (!blockPosMap.ContainsKey(objId)) blockPosMap[objId] = new HashSet<string>();
                                blockPosMap[objId].Add(record.Position);
                            }
                        }
                    }

                    foreach (var kvp in blockPosMap)
                    {
                        BlockReference blkRef = tr.GetObject(kvp.Key, OpenMode.ForRead) as BlockReference;
                        if (blkRef?.AttributeCollection == null) continue;

                        string combinedPos = string.Join(",", kvp.Value.OrderBy(x => x));
                        foreach (ObjectId attId in blkRef.AttributeCollection)
                        {
                            AttributeReference attRef = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                            if (attRef != null && attRef.Tag.Equals("POS_NUM", StringComparison.OrdinalIgnoreCase))
                            {
                                attRef.UpgradeOpen();
                                attRef.TextString = combinedPos;
                                updatedCount++;
                                break;
                            }
                        }
                    }
                    tr.Commit();
                }
                MessageBox.Show($"Successfully synced {updatedCount} Position Tags to CAD!", "Complete", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { this.Visibility = Visibility.Visible; }
        }

        private void BtnExportExcel_Click(object sender, RoutedEventArgs e)
        {
            if (_bomDataTable == null || _bomDataTable.Rows.Count == 0) return;
            bool isHull = _mode == BomMode.Hull;

            SaveFileDialog sfd = new SaveFileDialog
            {
                Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                FileName = (isHull ? "Hull" : "Equipment") + "_BOM_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".xlsx"
            };
            if (sfd.ShowDialog() != true) return;
            string path = sfd.FileName;

            // Snapshot dữ liệu ra kiểu thuần (thread nền KHÔNG được đụng WPF DataTable/UI).
            var colNames = _bomDataTable.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToArray();
            var matrix = new List<string[]>();
            foreach (DataRow row in _bomDataTable.Rows)
            {
                var arr = new string[colNames.Length];
                for (int i = 0; i < colNames.Length; i++) arr[i] = row[i] == DBNull.Value ? "" : row[i].ToString();
                matrix.Add(arr);
            }

            string[] dataHeaders = { isHull ? "Hull Name" : "Equipment Name", "Vault Name", "Part ID", "XClass", "Description", "Quantity", "UoM", "Position" };
            var dataRows = _lastScanResults
                .OrderBy(r => r.PanelName).ThenBy(r => r.IsAccessory ? r.ParentPartId : r.VaultName).ThenBy(r => r.IsAccessory)
                .Select(r => new[] { r.PanelName, r.VaultName, r.PartId, r.XClass, r.Description, r.Quantity.ToString(), r.UoM, r.Position })
                .ToList();

            string matrixSheet = isHull ? "FittingInHull" : "FittingInEquipment";
            string dataSheet   = isHull ? "Data" : "Part BOM";

            // Chạy NGẦM trên STA thread — không treo UI; báo done khi ghi xong.
            TxtStatus.Text = "Exporting to Excel (running in background)...";
            BtnExportExcel.IsEnabled = false;

            var th = new System.Threading.Thread(() =>
            {
                string err = null;
                try { WriteExcelFile(path, colNames, matrix, dataHeaders, dataRows, matrixSheet, dataSheet); }
                catch (Exception ex) { err = ex.Message; }

                Dispatcher.Invoke(() =>
                {
                    BtnExportExcel.IsEnabled = true;
                    if (err == null)
                    {
                        TxtStatus.Text = "Export done: " + path;
                        MessageBox.Show("Export done!\n\n" + path, "Done", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else
                    {
                        TxtStatus.Text = "Export failed. See message.";
                        MessageBox.Show("Export error: " + err, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                });
            });
            th.SetApartmentState(System.Threading.ApartmentState.STA);
            th.IsBackground = true;
            th.Start();
        }

        /// <summary>
        /// Ghi 2 sheet ra file .xlsx theo chuẩn OpenXML (SpreadsheetML) — GHI TRỰC TIẾP file zip, KHÔNG
        /// dùng Excel COM. Loại bỏ hoàn toàn lỗi 0x80010114 (COM/RPC) và không cần cài Excel.
        /// </summary>
        private static void WriteExcelFile(string path, string[] colNames, List<string[]> matrix,
                                           string[] dataHeaders, List<string[]> dataRows, string matrixSheet, string dataSheet)
        {
            var sheet1 = new List<string[]> { colNames };
            sheet1.AddRange(matrix);
            var sheet2 = new List<string[]> { dataHeaders };
            sheet2.AddRange(dataRows);

            var sheets = new List<XlsxSheet>
            {
                new XlsxSheet { Name = SafeSheetName(matrixSheet), Rows = sheet1 },
                new XlsxSheet { Name = SafeSheetName(dataSheet),   Rows = sheet2 },
            };
            WriteXlsx(path, sheets);
        }

        /// <summary>1 sheet trong file .xlsx sẽ ghi ra.</summary>
        private class XlsxSheet
        {
            public string Name;
            public List<string[]> Rows;
        }

        // =========================================================================================
        // OpenXML .xlsx writer tối giản (inline strings) — không phụ thuộc Excel/COM.
        // =========================================================================================
        private static void WriteXlsx(string path, List<XlsxSheet> sheets)
        {
            if (File.Exists(path)) File.Delete(path);
            using (var fs = new FileStream(path, FileMode.Create))
            using (var zip = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
            {
                AddZipEntry(zip, "[Content_Types].xml", ContentTypesXml(sheets.Count));
                AddZipEntry(zip, "_rels/.rels", PackageRelsXml());
                AddZipEntry(zip, "xl/workbook.xml", WorkbookXml(sheets));
                AddZipEntry(zip, "xl/_rels/workbook.xml.rels", WorkbookRelsXml(sheets.Count));
                for (int i = 0; i < sheets.Count; i++)
                    AddZipEntry(zip, $"xl/worksheets/sheet{i + 1}.xml", SheetXml(sheets[i].Rows));
            }
        }

        private static void AddZipEntry(System.IO.Compression.ZipArchive zip, string entryName, string content)
        {
            var entry = zip.CreateEntry(entryName, System.IO.Compression.CompressionLevel.Optimal);
            using (var s = entry.Open())
            using (var w = new StreamWriter(s, new System.Text.UTF8Encoding(false)))
                w.Write(content);
        }

        private static string ContentTypesXml(int sheetCount)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            sb.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
            sb.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            sb.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
            for (int i = 1; i <= sheetCount; i++)
                sb.Append("<Override PartName=\"/xl/worksheets/sheet").Append(i).Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            sb.Append("</Types>");
            return sb.ToString();
        }

        private static string PackageRelsXml()
            => "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
             + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
             + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>"
             + "</Relationships>";

        private static string WorkbookXml(List<XlsxSheet> sheets)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>");
            for (int i = 0; i < sheets.Count; i++)
            {
                sb.Append("<sheet name=\"").Append(EscAttr(sheets[i].Name))
                  .Append("\" sheetId=\"").Append(i + 1)
                  .Append("\" r:id=\"rId").Append(i + 1).Append("\"/>");
            }
            sb.Append("</sheets></workbook>");
            return sb.ToString();
        }

        private static string WorkbookRelsXml(int sheetCount)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (int i = 1; i <= sheetCount; i++)
                sb.Append("<Relationship Id=\"rId").Append(i).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet").Append(i).Append(".xml\"/>");
            sb.Append("</Relationships>");
            return sb.ToString();
        }

        private static string SheetXml(List<string[]> rows)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
            for (int r = 0; r < rows.Count; r++)
            {
                int rowNum = r + 1;
                sb.Append("<row r=\"").Append(rowNum).Append("\">");
                var cells = rows[r];
                for (int c = 0; c < cells.Length; c++)
                {
                    string v = cells[c];
                    if (string.IsNullOrEmpty(v)) continue;
                    // Ghi TẤT CẢ dạng inlineStr (text) — giữ nguyên Part ID / POS leading-zero / CAS, tránh
                    // Excel tự đổi kiểu.
                    sb.Append("<c r=\"").Append(ColLetter(c)).Append(rowNum)
                      .Append("\" t=\"inlineStr\"><is><t xml:space=\"preserve\">")
                      .Append(EscText(Sanitize(v)))
                      .Append("</t></is></c>");
                }
                sb.Append("</row>");
            }
            sb.Append("</sheetData></worksheet>");
            return sb.ToString();
        }

        private static string ColLetter(int index0)
        {
            string s = "";
            int n = index0 + 1;
            while (n > 0) { int rem = (n - 1) % 26; s = (char)('A' + rem) + s; n = (n - 1) / 26; }
            return s;
        }

        private static string EscText(string s)
            => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        private static string EscAttr(string s)
            => EscText(s).Replace("\"", "&quot;");

        private static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (char ch in s)
                if (ch == '\t' || ch == '\n' || ch == '\r' || (ch >= 0x20 && ch != 0xFFFE && ch != 0xFFFF))
                    sb.Append(ch);
            return sb.ToString();
        }

        private static string SafeSheetName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Sheet";
            foreach (char bad in new[] { '\\', '/', '?', '*', '[', ']', ':' }) name = name.Replace(bad, '_');
            return name.Length > 31 ? name.Substring(0, 31) : name;
        }
    }
}
