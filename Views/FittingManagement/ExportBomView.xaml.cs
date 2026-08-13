using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>
    /// Một dòng hiển thị trên <c>GridBom</c>. Cột grid chính (Detail/Vault Name/Part ID/X.Class/
    /// Description/Qty/UoM/Position) là dữ liệu quét thô của <see cref="BomHarvestRecord"/>. Các
    /// field CÒN LẠI (Type/Source/Weight/Originator/Created/Material/Revision) chỉ hiện ở Properties
    /// pane, lấy bằng cách tra thêm NOD catalog theo Part ID/Vault Name (giống hệt field/label bên
    /// Properties pane của tab Fitting Manager) — SẼ RỖNG nếu fitting đó không (còn) khớp NOD, vì
    /// đây là dữ liệu quét hình học của MỘT Equipment/Panel/khung A1 cụ thể, không phải catalog.
    /// </summary>
    public class BomScanRow
    {
        public string Type { get; set; } = "Block";
        public string Detail { get; set; }
        public string VaultName { get; set; }
        public string PartId { get; set; }
        public string XClass { get; set; }
        public string Description { get; set; }
        public int Quantity { get; set; }
        public string UoM { get; set; }
        public string Position { get; set; }

        // Chỉ tra được nếu khớp NOD catalog — xem BtnScanFittings_Click.
        public string Source { get; set; } = "";
        public string Weight { get; set; } = "";
        public string Originator { get; set; } = "";
        public string Created { get; set; } = "";
        public string Material { get; set; } = "";
        public string Revision { get; set; } = "";

        /// <summary>Handle thật của (các) BlockReference đã tìm thấy lúc Harvest — dùng để Zoom &
        /// Highlight (xem <see cref="ExportBomView.BtnZoomToRow_Click"/>). Có thể RỖNG (không zoom
        /// được) khi record chỉ tồn tại nhờ gộp accessory/instance khác.</summary>
        public List<long> InstanceHandles { get; set; } = new List<long>();
    }

    /// <summary>
    /// Tab "Export BOM" — quét fitting đã đặt trong bản vẽ, dựng BOM và xuất ra, kèm ballooning.
    /// Thay thế tab "Fitting Handle" cũ (đã gỡ khỏi palette ở Phase 3).
    ///
    /// PHASE 9: nối vào đúng service đã có sẵn của toàn app — không dựng lại logic riêng:
    ///   - Scan   → MỘT lần pick (<see cref="PickScanSelection"/>) vừa XÁC ĐỊNH chế độ (có block
    ///     tên "A1" trong vùng chọn = Fittings In Hull, ngược lại = Fittings In Panel) vừa LÀ chính
    ///     selection dùng để quét, gọi
    ///     <see cref="IFittingManagementService.HarvestInterfaceBom(Autodesk.AutoCAD.EditorInput.PromptSelectionResult)"/>
    ///     (Hull) hoặc <see cref="IFittingManagementService.HarvestStructureBom(Autodesk.AutoCAD.EditorInput.PromptSelectionResult)"/>
    ///     (Panel) — 2 overload này share NGUYÊN logic quét gốc của <c>BomPreviewWindow</c>
    ///     (<c>FittingManagementService.BomInterface.cs</c>/<c>BomStructure.cs</c>), chỉ tách bước
    ///     "hỏi chọn" ra khỏi bước "xử lý" để không bắt user pick 2 lần.
    ///   - Export → xuất CSV từ đúng dữ liệu vừa quét (không qua catalog).
    ///   - Balloon → <see cref="IFittingManagementService.InteractivePlaceBalloon"/> (Manual) /
    ///     <see cref="IFittingManagementService.MassAutoBalloon"/> (Automatic) — y hệt 2 nút balloon
    ///     của tab "Fitting Handle" cũ.
    ///
    /// KHÁC BIỆT CÓ CHỦ Ý với tab Fitting Manager (user hỏi 2026-08-13, xem SESSION_LOG): Fitting
    /// Manager liệt kê TOÀN BỘ catalog của bản vẽ (1 dòng / FittingGuid duy nhất trong NOD, không
    /// quan tâm số lượng đặt). Tab này liệt kê kết quả QUÉT HÌNH HỌC của ĐÚNG khung A1/Panel vừa
    /// chọn — 1 dòng / lần xuất hiện thật trong khung đó, có thể trùng Part ID nếu đặt nhiều lần
    /// trong CÙNG khung, và fitting nằm NGOÀI khung/panel đã chọn sẽ không xuất hiện. Đây là khác
    /// biệt DATA SOURCE cố ý (đúng vai trò "BOM của MỘT Detail/Panel" khác "toàn catalog"), không
    /// phải lỗi.
    /// </summary>
    public partial class ExportBomView : UserControl
    {
        private const string LOG_PREFIX = "[ExportBomView]";

        private readonly IFittingManagementService _service;

        private List<BomHarvestRecord> _lastScan = new List<BomHarvestRecord>();
        private string _lastScanMode = "";

        /// <summary>ObjectId của các block A1/Panel mà user đã PICK lúc Scan (top-level, luôn có toạ
        /// độ tuyệt đối) — dùng làm phương án dự phòng khi Zoom vào một dòng mà fitting của nó chỉ
        /// tồn tại LỒNG trong định nghĩa block (không tự zoom đúng vị trí được, xem
        /// <see cref="BtnZoomToRow_Click"/>).</summary>
        private List<ObjectId> _lastScanContainers = new List<ObjectId>();

        public ExportBomView()
        {
            InitializeComponent();
            _service = new FittingManagementService();
        }

        /// <summary>
        /// MỘT lần pick duy nhất — vừa XÁC ĐỊNH chế độ (bất kỳ block nào trong vùng chọn tên "A1"
        /// ⇒ Hull, ngược lại ⇒ Panel), vừa LÀ chính selection dùng để quét luôn.
        ///
        /// Trước đây pick 2 lần (bug đã báo — "pick lần đầu không chọn được block ngay"): 1 lần để
        /// phân loại rồi VỨT ĐI, sau đó <c>HarvestInterfaceBom()</c>/<c>HarvestStructureBom()</c> tự
        /// hỏi lại TỪ ĐẦU vì 2 hàm đó vốn tự prompt selection bên trong. Sửa bằng cách thêm overload
        /// <c>Harvest...Bom(PromptSelectionResult)</c> nhận sẵn selection — giữ NGUYÊN mọi logic xử
        /// lý gốc, chỉ tách bước "hỏi chọn" ra khỏi bước "xử lý" để tái dùng đúng 1 lần pick.
        /// </summary>
        private void BtnScanFittings_Click(object sender, RoutedEventArgs e)
        {
            Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }
                Editor ed = doc.Editor;

                PromptSelectionResult selRes = PickScanSelection(doc, ed, out bool isHull);
                if (selRes == null || selRes.Status != PromptStatus.OK) { SetStatus("Cancelled."); return; }

                _lastScanMode = isHull ? "Fittings In Hull" : "Fittings In Panel";
                _lastScanContainers = selRes.Value.Cast<SelectedObject>().Select(so => so.ObjectId).ToList();

                List<BomHarvestRecord> raw = (isHull ? _service.HarvestInterfaceBom(selRes) : _service.HarvestStructureBom(selRes))
                    ?? new List<BomHarvestRecord>();

                // Chỉ giữ block ĐÃ có trong catalog của Project Folder đang active (Fitting Table
                // JSON) — y hệt BomPreviewWindow.BtnScanDrawing_Click: block copy tự do, chưa từng
                // Add vào Fitting Table thì không được lên BOM. Không có Project active thì bỏ qua
                // bước lọc (không chặn Scan — chỉ là mất đi phần lọc, không phải lỗi).
                int rawCount = raw.Count;
                _lastScan = ActiveProjectContext.Instance.HasActiveProject
                    ? FilterByProjectCatalog(raw, ActiveProjectContext.Instance)
                    : raw;
                int excluded = rawCount - _lastScan.Count;

                GridBom.ItemsSource = BuildRows(doc, _lastScan);
                string excludedNote = excluded > 0 ? $"  ({excluded} excluded — not in Fitting Table)" : "";
                SetStatus($"Scanned {_lastScan.Count} row(s) — {_lastScanMode}.{excludedNote}");
            }
            catch (Exception ex)
            {
                SetStatus("Scan failed.");
                MessageBox.Show(FittingErrorText.Describe(ex), "Scan failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Chỉ giữ record có PartId HOẶC VaultName khớp catalog của Project Folder đang active —
        /// y hệt <c>BomPreviewWindow.FilterByProjectCatalog</c> (cùng logic, cổng vào khác: ở đây
        /// đổ thẳng vào datagrid của palette thay vì mở form riêng).
        /// </summary>
        private static List<BomHarvestRecord> FilterByProjectCatalog(List<BomHarvestRecord> records, ActiveProjectContext ctx)
        {
            try
            {
                var projectItems = CatalogJsonStore.Read<CatalogItem>(ctx.CatalogFilePath);
                var validPartIds = new HashSet<string>(
                    projectItems.Select(p => p.PartNumber).Where(p => !string.IsNullOrEmpty(p)),
                    StringComparer.OrdinalIgnoreCase);

                // Item chưa có Part ID (non-Block vừa add, block chưa nhập CAS) vẫn phải lên BOM —
                // nhận theo tên định danh (BlockName). Thiếu nhánh này thì fitting mới add bị loại
                // âm thầm khỏi BOM.
                var validNames = new HashSet<string>(
                    projectItems.Select(p => p.BlockName).Where(n => !string.IsNullOrEmpty(n)),
                    StringComparer.OrdinalIgnoreCase);

                return records
                    .Where(r => (!string.IsNullOrEmpty(r.PartId) && validPartIds.Contains(r.PartId))
                             || (!string.IsNullOrEmpty(r.VaultName) && validNames.Contains(r.VaultName)))
                    .ToList();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} FilterByProjectCatalog error (bỏ qua, không lọc): {ex.Message}");
                return records;
            }
        }

        /// <summary>
        /// Chọn NHIỀU block trong MỘT lần <c>ed.GetSelection</c> — filter chung (mọi INSERT), không
        /// giới hạn riêng A1 như filter gốc của <c>HarvestInterfaceBom()</c>, vì mode chưa biết trước
        /// khi đang hỏi. An toàn: <c>HarvestInterfaceBom(selRes)</c> tự bỏ qua mọi block KHÔNG tên
        /// "A1" trong vùng chọn (xem vòng lặp gán <c>a1Frames</c>), nên lỡ lẫn block khác vào cũng
        /// không sai kết quả, chỉ đơn giản là không được tính.
        ///
        /// <paramref name="isHull"/>: true nếu BẤT KỲ block nào trong vùng chọn tên "A1".
        /// </summary>
        private static PromptSelectionResult PickScanSelection(Document doc, Editor ed, out bool isHull)
        {
            isHull = false;
            using (DocumentLock loc = doc.LockDocument())
            {
                PromptSelectionOptions pso = new PromptSelectionOptions();
                pso.MessageForAdding = "\nSelect blocks to scan (pick A1 frame(s) for Hull, or Panel block(s) for Panel): ";
                TypedValue[] filter = { new TypedValue((int)DxfCode.Start, "INSERT") };
                PromptSelectionResult selRes = ed.GetSelection(pso, new SelectionFilter(filter));
                if (selRes.Status != PromptStatus.OK) return selRes;

                using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                {
                    foreach (SelectedObject so in selRes.Value)
                    {
                        var br = tr.GetObject(so.ObjectId, OpenMode.ForRead) as BlockReference;
                        if (br == null) continue;
                        if (string.Equals(FittingBlockUtility.GetEffectiveName(tr, br), "A1", StringComparison.OrdinalIgnoreCase))
                        {
                            isHull = true;
                            break;
                        }
                    }
                    tr.Commit();
                }
                return selRes;
            }
        }

        /// <summary>Xuất CSV cạnh file bản vẽ — cùng quy tắc đặt tên/escape với
        /// <c>FittingTableExportService</c> (tên file kèm dấu thời gian, UTF-8 BOM, escape RFC 4180),
        /// nhưng đọc trực tiếp <see cref="BomHarvestRecord"/> vừa quét — dữ liệu này KHÔNG đi qua
        /// catalog nên không tái dùng được service của tab Fitting Manager.</summary>
        private void BtnExportBom_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_lastScan.Count == 0) { SetStatus("Nothing scanned yet — click Scan Fittings first."); return; }

                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }

                string dwgPath = doc.Database.Filename;
                if (string.IsNullOrWhiteSpace(dwgPath) || !Path.IsPathRooted(dwgPath))
                {
                    MessageBox.Show(
                        "This drawing has never been saved, so there is no folder for the CSV file.\n\n" +
                        "Save the drawing (SAVEAS) and export again.",
                        "Drawing not saved", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                string folder = Path.GetDirectoryName(dwgPath);
                string baseName = SanitizeFileName(Path.GetFileNameWithoutExtension(dwgPath));
                string suffix = string.IsNullOrEmpty(_lastScanMode)
                    ? "BOM" : _lastScanMode.Replace(" ", "");
                string path = Path.Combine(folder, $"{baseName}_{suffix}_{DateTime.Now:yyyyMMdd_HHmmss}.csv");

                File.WriteAllText(path, BuildCsv(_lastScan), new UTF8Encoding(true));

                SetStatus($"Exported {_lastScan.Count} row(s) to {Path.GetFileName(path)}.");
            }
            catch (Exception ex)
            {
                SetStatus("Export failed.");
                MessageBox.Show(FittingErrorText.Describe(ex), "Export failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>Cập nhật panel PROPERTIES theo dòng đang chọn trên GridBom — cùng field/label với
        /// panel PROPERTIES của tab Fitting Manager (Type/Source/.../Weight/Originator/Created/
        /// Material/Revision), phần còn lại (Detail/Vault Name/Part ID/X.Class/Description/Qty/UoM/
        /// Position) là dữ liệu Scan thô, không phải catalog.</summary>
        private void GridBom_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var row = GridBom.SelectedItem as BomScanRow;

            TxtPropType.Text        = row?.Type ?? "";
            TxtPropSource.Text      = row?.Source ?? "";
            TxtPropDetail.Text      = row?.Detail ?? "";
            TxtPropVaultName.Text   = row?.VaultName ?? "";
            TxtPropPartId.Text      = row?.PartId ?? "";
            TxtPropXClass.Text      = row?.XClass ?? "";
            TxtPropDescription.Text = row?.Description ?? "";
            TxtPropQty.Text         = row == null ? "" : row.Quantity.ToString();
            TxtPropUoM.Text         = row?.UoM ?? "";
            TxtPropWeight.Text      = row?.Weight ?? "";
            TxtPropOriginator.Text  = row?.Originator ?? "";
            TxtPropCreated.Text     = row?.Created ?? "";
            TxtPropMaterial.Text    = row?.Material ?? "";
            TxtPropRevision.Text    = row?.Revision ?? "";
            TxtPropPosition.Text    = row?.Position ?? "";
        }

        /// <summary>
        /// Zoom & highlight fitting của dòng vừa bấm — dùng
        /// <see cref="BomHarvestRecord.InstanceHandles"/> (handle THẬT của BlockReference tìm thấy
        /// lúc Harvest), không phải tra lại theo tên.
        ///
        /// User lưu ý đúng: fitting quét được có thể là block NẰM LỒNG bên trong định nghĩa của
        /// Panel/khung A1 (Harvest đệ quy vào bên trong block cha để đếm fitting con — ĐA SỐ dòng
        /// của Panel BOM rơi vào trường hợp này) hoặc block FLOATING (chèn thẳng ngoài Model Space).
        /// CHỈ loại floating mới có toạ độ tuyệt đối để zoom trực tiếp — block lồng trong ĐỊNH NGHĨA
        /// (OwnerId không phải Model/Paper Space) có toạ độ cục bộ theo hệ của khối cha, zoom thẳng
        /// theo đó sẽ RA SAI VỊ TRÍ trên bản vẽ thật.
        ///
        /// "Cách khác" cho trường hợp lồng (user hỏi 2026-08-13, bản đầu chỉ báo lỗi suông — không
        /// dùng được cho Panel BOM vì HẦU HẾT dòng đều lồng): lùi về zoom tới (các) block Panel/A1
        /// mà chính user đã PICK lúc Scan (<see cref="_lastScanContainers"/> — toạ độ tuyệt đối,
        /// luôn đúng). Không trỏ đúng TỪNG fitting bên trong, nhưng chỉ ra được "nằm trong khối
        /// nào" — vẫn hữu ích hơn hẳn một thông báo lỗi không làm gì cả.
        /// </summary>
        private void BtnZoomToRow_Click(object sender, RoutedEventArgs e)
        {
            var row = (sender as FrameworkElement)?.DataContext as BomScanRow;
            if (row == null || row.InstanceHandles == null || row.InstanceHandles.Count == 0)
            {
                SetStatus("This row has no located instance to zoom to.");
                return;
            }

            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }
                Database db = doc.Database;
                Editor ed = doc.Editor;

                using (DocumentLock loc = doc.LockDocument())
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    ObjectId msId = SymbolUtilityServices.GetBlockModelSpaceId(db);
                    ObjectId psId = SymbolUtilityServices.GetBlockPaperSpaceId(db);

                    var floating = new List<ObjectId>();
                    int nested = 0;

                    foreach (long h in row.InstanceHandles)
                    {
                        if (!db.TryGetObjectId(new Handle(h), out ObjectId id)) continue;
                        var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;

                        if (ent.OwnerId == msId || ent.OwnerId == psId) floating.Add(id);
                        else nested++;
                    }

                    // Không có instance floating nào (đa số dòng của Panel BOM rơi vào đây — Harvest
                    // Panel đệ quy vào TRONG định nghĩa của chính panel đã pick, nên fitting con luôn
                    // "lồng") ⇒ KHÔNG bỏ cuộc, lùi về zoom tới (các) block Panel/A1 mà user đã pick
                    // lúc Scan (toạ độ tuyệt đối, luôn đúng) — chỉ đạo được "fitting nằm TRONG khối
                    // này", tuy không chỉ đúng điểm nhưng vẫn hữu ích hơn hẳn báo lỗi suông.
                    List<ObjectId> targets = floating;
                    bool zoomedToContainer = false;
                    if (targets.Count == 0)
                    {
                        targets = _lastScanContainers.Where(id => !id.IsErased && id.IsValid).ToList();
                        zoomedToContainer = targets.Count > 0;
                    }

                    if (targets.Count == 0)
                    {
                        tr.Commit();
                        SetStatus(nested > 0
                            ? $"This fitting is nested inside the Panel/A1 block definition ({nested} instance(s)) — cannot zoom directly. Open the block for editing to see it."
                            : "Could not resolve this fitting's instance in the drawing (may have been erased).");
                        return;
                    }

                    Extents3d? ext = null;
                    foreach (ObjectId id in targets)
                    {
                        try
                        {
                            var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                            Extents3d one = ent.GeometricExtents;
                            if (ext == null) ext = one;
                            else { Extents3d cur = ext.Value; cur.AddExtents(one); ext = cur; }
                        }
                        catch { /* block rỗng/suy biến — bỏ qua, các block khác vẫn tính */ }
                    }

                    if (ext == null)
                    {
                        tr.Commit();
                        SetStatus("Found the instance(s) but could not read their size to zoom.");
                        return;
                    }

                    ApplyZoom(ed, ext.Value);
                    ed.SetImpliedSelection(targets.ToArray());
                    tr.Commit();

                    string msg = zoomedToContainer
                        ? $"Zoomed to the Panel/A1 block containing this fitting ({targets.Count} block(s)) — the fitting itself is nested inside, not shown as a separate highlight."
                        : $"Zoomed to {targets.Count} instance(s)." + (nested > 0 ? $" ({nested} other instance(s) nested in the block definition, not shown)" : "");
                    SetStatus(msg);
                    Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
                }
            }
            catch (Exception ex)
            {
                SetStatus("Zoom failed.");
                MessageBox.Show(FittingErrorText.Describe(ex), "Zoom failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>Cùng công thức zoom-vuông-có-đệm với <c>FittingLocatorService.ApplyZoom</c> —
        /// giữ nhất quán trải nghiệm zoom giữa 2 tab.</summary>
        private static void ApplyZoom(Editor ed, Extents3d ext)
        {
            const double PADDING = 1.4;
            const double MIN_SIZE = 10.0;

            double dx = ext.MaxPoint.X - ext.MinPoint.X;
            double dy = ext.MaxPoint.Y - ext.MinPoint.Y;
            double size = Math.Max(Math.Max(dx, dy), MIN_SIZE) * PADDING;

            var center = new Point2d(
                (ext.MinPoint.X + ext.MaxPoint.X) / 2.0,
                (ext.MinPoint.Y + ext.MaxPoint.Y) / 2.0);

            using (ViewTableRecord view = ed.GetCurrentView())
            {
                view.CenterPoint = center;
                view.Width = size;
                view.Height = size;
                ed.SetCurrentView(view);
            }
            ed.UpdateScreen();
        }

        /// <summary>Automatic = <see cref="IFittingManagementService.MassAutoBalloon"/> (chọn cả
        /// khối rồi tự rải balloon cho mọi fitting bên trong); Manual =
        /// <see cref="IFittingManagementService.InteractivePlaceBalloon"/> (chọn từng fitting, tự
        /// chỉ điểm đặt). Cả hai đều tương tác với bản vẽ nên PHẢI trả focus về bản vẽ trước — nút
        /// bấm trên Palette giữ focus ở WPF, pick/select sẽ không ăn nếu thiếu dòng này.</summary>
        private void BtnPlaceBalloon_Click(object sender, RoutedEventArgs e)
        {
            Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
            try
            {
                if (RdoBalloonAuto.IsChecked == true) _service.MassAutoBalloon();
                else _service.InteractivePlaceBalloon();
            }
            catch (Exception ex)
            {
                MessageBox.Show(FittingErrorText.Describe(ex), "Balloon failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Dựng dòng hiển thị + tra thêm NOD catalog (theo Part ID rồi tới Vault Name — cùng thứ tự
        /// ưu tiên với <see cref="FilterByProjectCatalog"/>) để điền Source/Weight/Originator/
        /// Created/Material/Revision cho Properties pane — CÙNG field/label với tab Fitting Manager
        /// (user chốt 2026-08-13). Không khớp được thì để trống, KHÔNG chặn hiển thị dòng đó.
        /// </summary>
        private static List<BomScanRow> BuildRows(Document doc, List<BomHarvestRecord> records)
        {
            var byPartId = new Dictionary<string, FittingRecord>(StringComparer.OrdinalIgnoreCase);
            var byBlockName = new Dictionary<string, FittingRecord>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                {
                    foreach (FittingRecord rec in FittingCatalogStore.ReadAll(tr, doc.Database))
                    {
                        if (!string.IsNullOrEmpty(rec.PartCompleteId) && !byPartId.ContainsKey(rec.PartCompleteId))
                            byPartId[rec.PartCompleteId] = rec;
                        if (!string.IsNullOrEmpty(rec.BlockName) && !byBlockName.ContainsKey(rec.BlockName))
                            byBlockName[rec.BlockName] = rec;
                    }
                    tr.Commit();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} Không đọc được NOD catalog để tra thêm Properties (bỏ qua): {ex.Message}");
            }

            return records.Select(r => ToRow(r, byPartId, byBlockName)).ToList();
        }

        private static BomScanRow ToRow(BomHarvestRecord r,
            Dictionary<string, FittingRecord> byPartId, Dictionary<string, FittingRecord> byBlockName)
        {
            FittingRecord nod = null;
            if (!string.IsNullOrEmpty(r.PartId)) byPartId.TryGetValue(r.PartId, out nod);
            if (nod == null && !string.IsNullOrEmpty(r.VaultName)) byBlockName.TryGetValue(r.VaultName, out nod);

            return new BomScanRow
            {
                Detail = r.PanelName ?? "",
                VaultName = r.VaultName ?? "",
                PartId = r.PartId ?? "",
                XClass = r.XClass ?? "",
                Description = r.Description ?? "",
                Quantity = r.Quantity,
                UoM = r.UoM ?? "",
                Position = r.ProjectPosNum ?? r.Position ?? "",
                InstanceHandles = r.InstanceHandles ?? new List<long>(),
                Source = nod?.Source ?? "",
                Weight = nod == null ? "" : (string.IsNullOrWhiteSpace(nod.Mass) ? "0" : nod.Mass) + " kg",
                Originator = nod?.Designer ?? "",
                Created = FormatCreatedDate(nod?.CreatedDate),
                Material = nod?.Material ?? "",
                Revision = nod?.Revision ?? ""
            };
        }

        private static string FormatCreatedDate(string iso)
        {
            if (string.IsNullOrWhiteSpace(iso)) return "";
            return DateTime.TryParse(iso, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out DateTime d)
                ? d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                : iso;
        }

        private static string BuildCsv(List<BomHarvestRecord> rows)
        {
            var sb = new StringBuilder();
            string[] headers = { "Detail", "Vault Name", "Part ID", "X.Class", "Description", "Qty", "UoM", "Position" };
            sb.AppendLine(string.Join(",", headers.Select(h => Escape(h))));

            foreach (BomHarvestRecord r in rows)
            {
                string[] cells =
                {
                    r.PanelName, r.VaultName, r.PartId, r.XClass, r.Description,
                    r.Quantity.ToString(), r.UoM, r.ProjectPosNum ?? r.Position
                };
                sb.AppendLine(string.Join(",", cells.Select(c => Escape(c))));
            }
            return sb.ToString();
        }

        private static string Escape(string value)
        {
            string v = value ?? "";
            bool needsQuote = v.IndexOf(',') >= 0 || v.IndexOf('"') >= 0 || v.IndexOf('\n') >= 0 || v.IndexOf('\r') >= 0;
            return needsQuote ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
        }

        private static string SanitizeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name;
        }

        private void SetStatus(string text)
        {
            TxtStatus.Text = text;
            Debug.WriteLine($"{LOG_PREFIX} {text}");
        }
    }
}
