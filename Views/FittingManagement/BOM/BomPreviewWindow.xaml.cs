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
                BtnAutoBalloon.Visibility = Visibility.Collapsed;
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
                BtnAutoBalloon.Visibility = Visibility.Visible;
                MenuItemSyncPosFromItemLib.Visibility = Visibility.Collapsed;
                BtnSyncPosToCad.Visibility = Visibility.Visible;
            }
        }

        private void InitializeEmptyGrid()
        {
            _bomDataTable = new DataTable();
            _bomDataTable.Columns.Add("Vault Name", typeof(string));
            _bomDataTable.Columns.Add("Type", typeof(string));
            _bomDataTable.Columns.Add("Part ID", typeof(string));
            _bomDataTable.Columns.Add("XClass", typeof(string));
            _bomDataTable.Columns.Add("Description", typeof(string));
            GridBomMatrix.ItemsSource = _bomDataTable.DefaultView;
        }

        // Cột cố định của form Hull BOM (theo template Excel).
        private static readonly HashSet<string> HullFixedColumns = new HashSet<string>
        { "POS.", "Vault name", "Part ID", "X.Class", "Description" };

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
                e.Column.IsReadOnly = true; // Pos sửa ở Item Library; grid Hull chỉ hiển thị.
                if (e.PropertyName == "Description")
                    e.Column.Width = new DataGridLength(1, DataGridLengthUnitType.Star);
                else if (!HullFixedColumns.Contains(e.PropertyName))
                {
                    // Cột Detail (Qty) — canh giữa, nền xanh nhạt như cột Qty cũ.
                    var st = new Style(typeof(DataGridCell));
                    st.Setters.Add(new Setter(BackgroundProperty, new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(240, 248, 255))));
                    st.Setters.Add(new Setter(ForegroundProperty, System.Windows.Media.Brushes.Black));
                    e.Column.CellStyle = st;
                }
                return;
            }

            if (e.PropertyName == "Vault Name" || e.PropertyName == "Type" || e.PropertyName == "Part ID" || e.PropertyName == "XClass" || e.PropertyName == "Description")
            {
                e.Column.IsReadOnly = true;
                if (e.PropertyName == "Description") e.Column.Width = new DataGridLength(1, DataGridLengthUnitType.Star);
                if (e.PropertyName == "Type") e.Column.Header = "Hierarchy";
            }
            else if (e.PropertyName.EndsWith(" Qty") || e.PropertyName.EndsWith(" Pos"))
            {
                bool isPosColumn = e.PropertyName.EndsWith(" Pos");
                // Hull: Pos được sửa trực tiếp ở Item Library (Auto-Assign Pos / Edit Properties) rồi
                // kéo qua bằng "Sync Pos from Item Lib" — không cho sửa tay trên grid này nữa.
                e.Column.IsReadOnly = !isPosColumn || _mode == BomMode.Hull;
                Style cellStyle = new Style(typeof(DataGridCell));
                var color = e.PropertyName.EndsWith(" Qty")
                    ? System.Windows.Media.Color.FromRgb(240, 248, 255)
                    : System.Windows.Media.Color.FromRgb(255, 250, 205);
                cellStyle.Setters.Add(new Setter(BackgroundProperty, new System.Windows.Media.SolidColorBrush(color)));
                cellStyle.Setters.Add(new Setter(ForegroundProperty, System.Windows.Media.Brushes.Black));
                e.Column.CellStyle = cellStyle;
            }
        }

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
            if (_mode == BomMode.Hull) { RebuildHullTable(data); return; }

            string[] headers = { "Vault Name", "Type", "Part ID", "XClass", "Description" };
            foreach (var h in headers) _bomDataTable.Columns.Add(h, typeof(string));

            var uniqueContainers = data.Select(r => r.PanelName).Distinct().OrderBy(p => p).ToList();
            foreach (var container in uniqueContainers)
            {
                _bomDataTable.Columns.Add($"{container} Qty", typeof(int));
                _bomDataTable.Columns.Add($"{container} Pos", typeof(string));
            }

            var groupedFittings = data
                .GroupBy(r => new { r.VaultName, r.ParentPartId, r.IsAccessory })
                .OrderBy(g => g.Key.IsAccessory ? g.Key.ParentPartId : g.Key.VaultName)
                .ThenBy(g => g.Key.IsAccessory).ThenBy(g => g.Key.VaultName);

            foreach (var group in groupedFittings)
            {
                DataRow newRow = _bomDataTable.NewRow();
                newRow["Vault Name"]   = group.Key.VaultName;
                newRow["Type"]         = group.Key.IsAccessory ? $"  ↳ Acc. of {group.Key.ParentPartId}" : "Main Fitting";
                newRow["Part ID"]      = group.First().PartId ?? "";
                newRow["XClass"]       = group.First().XClass ?? "N/A";
                newRow["Description"]  = group.First().Description ?? "Harvested from CAD";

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

            GridBomMatrix.ItemsSource = null;
            GridBomMatrix.ItemsSource = _bomDataTable.DefaultView;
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

                var filtered = records
                    .Where(r => !string.IsNullOrEmpty(r.PartId) && validPartIds.Contains(r.PartId))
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

        private void BtnAutoBalloon_Click(object sender, RoutedEventArgs e)
        {
            // Chỉ dùng cho Equipment mode (button bị ẩn ở Hull mode)
            if (_lastScanResults == null || _lastScanResults.Count == 0) return;
            var uniqueContainers = _lastScanResults.Select(r => r.PanelName).Distinct().ToList();

            foreach (var container in uniqueContainers)
            {
                int posCounter = 1;
                var recordsInContainer = _lastScanResults
                    .Where(r => r.PanelName == container)
                    .OrderBy(r => r.IsAccessory ? r.ParentPartId : r.VaultName)
                    .ThenBy(r => r.IsAccessory)
                    .GroupBy(r => new { r.VaultName, r.ParentPartId, r.IsAccessory })
                    .ToList();

                foreach (var group in recordsInContainer)
                {
                    string finalPos = posCounter.ToString("D3");
                    foreach (var record in group) record.Position = finalPos;

                    foreach (DataRow row in _bomDataTable.Rows)
                    {
                        if (row["Vault Name"].ToString() == group.Key.VaultName &&
                            row["Type"].ToString().Contains("Acc.") == group.Key.IsAccessory)
                        {
                            row[$"{container} Pos"] = finalPos;
                        }
                    }
                    posCounter++;
                }
            }
            GridBomMatrix.Items.Refresh();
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

            var sheets = new List<KeyValuePair<string, List<string[]>>>
            {
                new KeyValuePair<string, List<string[]>>(SafeSheetName(matrixSheet), sheet1),
                new KeyValuePair<string, List<string[]>>(SafeSheetName(dataSheet), sheet2),
            };
            WriteXlsx(path, sheets);
        }

        // =========================================================================================
        // OpenXML .xlsx writer tối giản (inline strings) — không phụ thuộc Excel/COM.
        // =========================================================================================
        private static void WriteXlsx(string path, List<KeyValuePair<string, List<string[]>>> sheets)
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
                    AddZipEntry(zip, $"xl/worksheets/sheet{i + 1}.xml", SheetXml(sheets[i].Value));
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

        private static string WorkbookXml(List<KeyValuePair<string, List<string[]>>> sheets)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>");
            for (int i = 0; i < sheets.Count; i++)
                sb.Append("<sheet name=\"").Append(EscAttr(sheets[i].Key)).Append("\" sheetId=\"").Append(i + 1).Append("\" r:id=\"rId").Append(i + 1).Append("\"/>");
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
