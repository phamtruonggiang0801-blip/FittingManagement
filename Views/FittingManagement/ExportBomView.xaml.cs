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
using MCG_FittingManagement.Utilities;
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

        /// <summary>
        /// Position TRONG container đang xem — với Panel là số DẪN XUẤT, đánh lại từ <c>002</c> theo
        /// thứ tự <see cref="OrderNo"/> (user chốt 2026-08-14H). Với Hull là Position thật lấy từ
        /// Fitting Table.
        /// </summary>
        public string Position { get; set; }

        /// <summary>
        /// Order number = <c>Position</c> của fitting nhóm Panel bên **Fitting Manager**.
        /// Nguyên văn user: *"fittings in panel thì position được hiểu là order number"*. Đây là thứ
        /// tự của DANH SÁCH CHỦ (đủ mọi fitting), khác hẳn <see cref="Position"/> vốn chỉ tính trong
        /// phạm vi MỘT panel. 0 = fitting chưa được đánh số bên Fitting Manager.
        /// </summary>
        public int OrderNo { get; set; }

        /// <summary>
        /// Block quét được trên bản vẽ nhưng KHÔNG tra ra trong Fitting Manager (NOD catalog).
        ///
        /// Trước đây các dòng này bị LOẠI trong im lặng (chỉ hiện con số "(N excluded)" ở thanh trạng
        /// thái) — user không biết mất cái gì, và khi BOM ra rỗng thì không có manh mối nào. Nay giữ
        /// lại và tô đỏ: đây chính là danh sách việc cần sửa (fitting vẽ trên bản vẽ mà quên Add vào
        /// Fitting Manager), đúng vai trò "công cụ hỗ trợ kiểm tra" chứ không chỉ xuất BOM.
        /// </summary>
        public bool IsUnknown { get; set; }

        /// <summary>Mô tả tình trạng dòng — rỗng nghĩa là bình thường.</summary>
        public string Status { get; set; } = "";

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

        private readonly IFittingBomDatabaseService _database = new FittingBomDatabaseService();

        private List<BomHarvestRecord> _lastScan = new List<BomHarvestRecord>();
        private string _lastScanMode = "";

        /// <summary>true = lần quét gần nhất là Fittings In Hull (Detail); false = Panel.</summary>
        private bool _lastScanIsHull;

        /// <summary>Toàn bộ dòng của MỌI container vừa quét — grid chỉ hiện phần thuộc container đang chọn.</summary>
        private List<BomScanRow> _allRows = new List<BomScanRow>();

        /// <summary>
        /// Container đã lưu trong database, theo tên → các dòng của nó. Nhờ đó dropdown thấy được cả
        /// panel/detail quét ở LẦN TRƯỚC, không chỉ lần này (user chốt 2026-08-14J).
        /// </summary>
        private readonly Dictionary<string, List<BomScanRow>> _dbRows =
            new Dictionary<string, List<BomScanRow>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Container đọc từ database thuộc loại nào ("Panel"/"Detail") — quyết định nhãn cột.</summary>
        private readonly Dictionary<string, string> _dbKind =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Chặn <c>CboContainer_SelectionChanged</c> chạy trong lúc đang nạp lại danh sách.</summary>
        private bool _suppressContainerChange;

        /// <summary>ObjectId của các block A1/Panel mà user đã PICK lúc Scan (top-level, luôn có toạ
        /// độ tuyệt đối) — dùng làm phương án dự phòng khi Zoom vào một dòng mà fitting của nó chỉ
        /// tồn tại LỒNG trong định nghĩa block (không tự zoom đúng vị trí được, xem
        /// <see cref="BtnZoomToRow_Click"/>).</summary>
        private List<ObjectId> _lastScanContainers = new List<ObjectId>();

        public ExportBomView()
        {
            InitializeComponent();
            _service = new FittingManagementService();

            // Mở lại bản vẽ (hoặc chuyển sang bản vẽ khác) ⇒ nạp lại từ file JSON của bản vẽ ĐÓ rồi
            // đối chiếu với NOD — user chốt 2026-08-14L. Không có bước này thì mở lại CAD là palette
            // trắng trơn dù database đã có đầy đủ dữ liệu bên cạnh file .dwg.
            Loaded += (_, __) => LoadFromDatabase();
            FittingDocumentState.ActiveDocumentChanged += OnActiveDocumentChanged;
            Unloaded += (_, __) => FittingDocumentState.ActiveDocumentChanged -= OnActiveDocumentChanged;
        }

        private void OnActiveDocumentChanged()
        {
            // Sự kiện bắn từ luồng của AutoCAD — đụng UI phải qua Dispatcher.
            if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(OnActiveDocumentChanged); return; }

            _allRows = new List<BomScanRow>();
            _lastScan = new List<BomHarvestRecord>();
            _lastScanContainers = new List<ObjectId>();
            ClearHighlight();

            LoadFromDatabase();
        }

        /// <summary>
        /// Nạp database JSON của bản vẽ đang mở lên palette, rồi **đối chiếu với NOD** và báo lệch.
        ///
        /// Đây là vế "mở lại CAD" của kiến trúc 3 tầng (user chốt 2026-08-14L):
        /// <code>
        ///   trong phiên : NOD = database · palette = UI
        ///   Save To DB  : NOD → db_&lt;project&gt;_&lt;drawing&gt;.json
        ///   mở lại      : JSON → palette, rồi kiểm tra đồng bộ với NOD    ⇦ hàm này
        /// </code>
        /// Chưa có file JSON là chuyện bình thường (bản vẽ chưa từng Save To DB) — im lặng, không báo lỗi.
        /// </summary>
        private void LoadFromDatabase()
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return;

                PopulateContainerList();
                if (_dbRows.Count == 0) return;   // chưa từng Save To DB

                // CHỈ nạp dữ liệu, KHÔNG tự đối chiếu với bản vẽ (user chốt 2026-08-14M:
                // *"không tự động check drawing và database, có nút Audit Project…"*). Bản cũ bật
                // hộp thoại cảnh báo ngay khi mở bản vẽ — vừa cắt ngang công việc, vừa lấy mất quyền
                // quyết định của user. Việc đối chiếu chuyển hẳn sang tab **Issues**.
                SetStatus($"Loaded {_dbRows.Count} group(s) from the saved database. " +
                          "Use Issues → Audit Project to check them against the drawing.");
            }
            catch (Exception ex)
            {
                // Không đọc được database KHÔNG được chặn việc dùng tab — user vẫn quét lại được.
                Debug.WriteLine($"{LOG_PREFIX} LoadFromDatabase lỗi (bỏ qua): {ex.Message}");
            }
        }


        #region Master–detail: chọn Panel/Detail rồi liệt kê fitting của nó

        /// <summary>
        /// Đổi nhãn theo chế độ vừa quét. Cùng một cột dữ liệu (<c>PanelName</c>) nhưng nghĩa khác
        /// nhau: quét khung A1 ra **Detail**, quét block panel ra **Panel** (user chốt 2026-08-14H).
        /// </summary>
        private void ApplyModeLabels(bool isHull)
        {
            string label = isHull ? "Detail" : "Panel";
            LblContainer.Text = label;
            ColContainer.Header = label;
        }

        /// <summary>
        /// Nạp danh sách Panel/Detail vào ComboBox: gộp container VỪA QUÉT với container **đã có
        /// trong database** (user chốt 2026-08-14J — quét panel A, Save To DB, quét panel B, Save To
        /// DB… thì dropdown phải thấy cả A lẫn B).
        ///
        /// Chọn mục vừa quét nếu có; không thì mục đầu tiên.
        /// </summary>
        private void PopulateContainerList(string preferred = null)
        {
            LoadDatabaseRows();

            var names = _allRows.Select(r => r.Detail ?? "")
                .Concat(_dbRows.Keys)
                .Where(n => !string.IsNullOrEmpty(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, _lastScanIsHull ? FittingDetailName.Comparer : StringComparer.OrdinalIgnoreCase)
                .ToList();

            string select = preferred ?? _allRows.Select(r => r.Detail).FirstOrDefault();

            _suppressContainerChange = true;
            try
            {
                CboContainer.ItemsSource = names;
                CboContainer.SelectedItem = names.FirstOrDefault(
                    n => string.Equals(n, select ?? "", StringComparison.OrdinalIgnoreCase));
                if (CboContainer.SelectedItem == null && names.Count > 0) CboContainer.SelectedIndex = 0;
            }
            finally { _suppressContainerChange = false; }

            BindSelectedContainer();
        }

        /// <summary>
        /// Đọc các container ĐÃ LƯU trong <c>db_&lt;project&gt;_&lt;drawing&gt;.json</c> để dropdown
        /// thấy được cả những panel/detail quét ở lần trước.
        ///
        /// Đây là dữ liệu CHỈ ĐỌC: fitting của chúng không có <c>InstanceHandles</c> nên không zoom
        /// được — muốn thao tác trên bản vẽ thì phải quét lại. Trạng thái ghi rõ để user không tưởng
        /// nút zoom hỏng.
        /// </summary>
        private void LoadDatabaseRows()
        {
            _dbRows.Clear();
            _dbKind.Clear();
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return;

                string dbPath = _database.ResolveDatabasePath(
                    doc.Database.Filename, FittingDetailRegistry.GetProjectName());
                if (string.IsNullOrEmpty(dbPath) || !File.Exists(dbPath)) return;

                FittingBomDatabase db = _database.Load(dbPath);

                var itemByPartId = db.Items
                    .GroupBy(i => i.PartId ?? "", StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

                // Nạp CẢ Panel lẫn Detail: lúc mở lại bản vẽ chưa scan lần nào nên chưa biết mode —
                // lọc theo `_lastScanIsHull` ở đây sẽ giấu mất một nửa dữ liệu đã lưu.
                // Nhãn cột đổi theo kind của container ĐANG CHỌN (xem BindSelectedContainer).
                foreach (BomContainer c in db.Containers)
                {
                    _dbKind[c.Name] = c.Kind ?? BomContainerKind.Panel;

                    _dbRows[c.Name] = c.Lines.Select(l =>
                    {
                        BomItemLine item;
                        itemByPartId.TryGetValue(l.PartId ?? "", out item);

                        return new BomScanRow
                        {
                            Detail = c.Name,
                            VaultName = item?.VaultName ?? "",
                            PartId = l.PartId ?? "",
                            XClass = item?.XClass ?? "",
                            Description = item?.Description ?? "",
                            Quantity = l.Qty,
                            UoM = item?.UoM ?? "pcs",
                            Position = l.Pos ?? "",
                            OrderNo = item?.OrderNo ?? 0,
                            Status = "From the saved database — scan again to zoom or update."
                        };
                    }).ToList();
                }

                Debug.WriteLine($"{LOG_PREFIX} Nạp {_dbRows.Count} container từ database.");
            }
            catch (Exception ex)
            {
                // Không đọc được database KHÔNG được chặn việc xem kết quả vừa quét.
                Debug.WriteLine($"{LOG_PREFIX} Không đọc được database (bỏ qua): {ex.Message}");
            }
        }

        private void CboContainer_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressContainerChange) return;
            BindSelectedContainer();
        }

        /// <summary>
        /// Đổ vào grid CHỈ những dòng thuộc container đang chọn, sắp theo Position.
        /// Container vừa quét thì lấy dữ liệu MỚI; container chỉ có trong database thì lấy từ đó.
        /// </summary>
        private void BindSelectedContainer()
        {
            string selected = CboContainer.SelectedItem as string;

            // Chia sẻ sang luồng đánh balloon: nó đối chiếu container suy từ hình học với lựa chọn ở
            // đây, lệch thì bảo user chọn đúng panel (user chốt 2026-08-14N).
            FittingDetailRegistry.SetSelectedContainer(AcadApp.DocumentManager.MdiActiveDocument, selected);

            if (string.IsNullOrEmpty(selected)) { GridBom.ItemsSource = _allRows; return; }

            List<BomScanRow> rows = _allRows
                .Where(r => string.Equals(r.Detail ?? "", selected, StringComparison.OrdinalIgnoreCase))
                .ToList();

            bool fromDb = false;
            if (rows.Count == 0 && _dbRows.TryGetValue(selected, out List<BomScanRow> saved))
            {
                rows = saved;
                fromDb = true;

                // Dữ liệu từ database có thể là Panel hoặc Detail bất kể lần scan gần nhất là gì —
                // đổi nhãn theo loại của CHÍNH container đang chọn.
                if (_dbKind.TryGetValue(selected, out string kind))
                    ApplyModeLabels(string.Equals(kind, BomContainerKind.Detail, StringComparison.OrdinalIgnoreCase));
            }

            GridBom.ItemsSource = rows
                .OrderBy(r => PositionSortKey(r.Position))
                .ThenBy(r => r.OrderNo > 0 ? r.OrderNo : int.MaxValue)
                .ToList();

            if (fromDb)
                SetStatus($"{selected}: {rows.Count} row(s) read from the saved database — " +
                          "scan it again to zoom or refresh the numbers.");
        }

        private static int PositionSortKey(string pos)
        {
            int n;
            return int.TryParse((pos ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)
                ? n : int.MaxValue;
        }

        /// <summary>
        /// Đánh <see cref="BomScanRow.Position"/> cho chế độ Panel — quy tắc user chốt 2026-08-14H:
        ///
        /// <code>
        /// Với MỖI panel:
        ///   pos = 2
        ///   duyệt fitting theo ORDER NUMBER tăng dần:
        ///       có mặt trong panel này → gán 002/003/004…, pos++
        ///       không có              → bỏ qua, KHÔNG tiêu số
        /// </code>
        ///
        /// Bắt đầu từ <b>002</b> vì <c>001</c> đã được dành sẵn cho panel/assembly cha. Kiểm chứng
        /// bằng file mẫu <c>fittings-in-equipment-exported-data.md</c>: cột 6D-16P chạy 002…029 liên
        /// tiếp theo thứ tự cột <c>No.</c>, bỏ qua dòng không có Qty.
        ///
        /// Chế độ Hull KHÔNG đụng tới: Position ở đó là số thật lấy từ Fitting Table, không phải
        /// số đếm theo container.
        /// </summary>
        private static void AssignDerivedPositions(List<BomScanRow> rows, bool isHull)
        {
            if (isHull) return;

            const int FIRST_POSITION = 2;   // 001 đã có chủ (panel cha)

            foreach (var container in rows.GroupBy(r => r.Detail ?? "", StringComparer.OrdinalIgnoreCase))
            {
                int pos = FIRST_POSITION;
                foreach (BomScanRow row in container
                    .OrderBy(r => r.OrderNo > 0 ? r.OrderNo : int.MaxValue)
                    .ThenBy(r => r.VaultName ?? "", StringComparer.OrdinalIgnoreCase))
                {
                    row.Position = pos.ToString("D3", CultureInfo.InvariantCulture);
                    pos++;
                }
            }
        }

        #endregion

        /// <summary>
        /// Báo cho user những MIỀN chứa từ 2 Detail trở lên — bản vẽ thiếu vạch ngăn
        /// <c>Mechanical-AM_7</c> giữa chúng nên thuật toán không tách được, mọi fitting trong miền bị
        /// dồn về MỘT Detail ⇒ **số lượng sai**.
        ///
        /// Đây là lỗi DỮ LIỆU của bản vẽ, không phải lỗi tool: cứ để kết quả quét hiện ra, nhưng
        /// highlight vàng đúng các miền đó để user biết chỗ nào cần vẽ thêm vạch rồi quét lại
        /// (user chốt 2026-08-14). Highlight là transient — tự mất khi zoom dòng khác hoặc scan lại.
        /// </summary>
        private void WarnAboutRegionConflicts()
        {
            List<DetailRegionConflict> conflicts = FittingDetailRegistry.GetConflicts();
            if (conflicts.Count == 0) return;

            ShowConflictHighlights(conflicts);

            string detail = string.Join("\n", conflicts
                .Take(10)
                .Select(c => $"  • Frame {c.FrameIndex + 1}: {string.Join(" + ", c.DetailNames)}" +
                             $"  → all counted as {c.ChosenName}"));
            if (conflicts.Count > 10) detail += $"\n  … and {conflicts.Count - 10} more";

            SetStatus($"⚠ {conflicts.Count} area(s) hold more than one Detail — quantities are wrong. " +
                      "See the yellow boxes in the drawing.");

            MessageBox.Show(
                $"{conflicts.Count} area(s) inside the frame hold more than one Detail, " +
                $"with no \"Mechanical-AM_7\" line separating them:\n\n{detail}\n\n" +
                "Every fitting in such an area is counted under a single Detail, so the quantities are wrong.\n\n" +
                "The areas are highlighted in yellow. Draw the missing separator lines, then scan again.",
                "Details are not separated", MessageBoxButton.OK, MessageBoxImage.Warning);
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

                // Khung chỉ báo của lần zoom trước trỏ vào dòng sắp bị thay — xoá trước khi quét lại.
                ClearHighlight();
                FittingDetailRegistry.ClearConflicts(doc);

                PromptSelectionResult selRes = PickScanSelection(doc, ed, out bool isHull);
                if (selRes == null || selRes.Status != PromptStatus.OK) { SetStatus("Cancelled."); return; }

                _lastScanIsHull = isHull;
                _lastScanMode = isHull ? "Fittings In Hull" : "Fittings In Panel";
                _lastScanContainers = selRes.Value.Cast<SelectedObject>().Select(so => so.ObjectId).ToList();

                _lastScan = (isHull ? _service.HarvestInterfaceBom(selRes) : _service.HarvestStructureBom(selRes))
                    ?? new List<BomHarvestRecord>();

                // KHÔNG lọc bỏ dòng nào nữa (đổi 2026-08-13AS). Trước đây lọc theo catalog JSON của
                // Project Folder — nhưng Fitting Manager đã chuyển sang NOD trong bản vẽ, nên JSON
                // rỗng/cũ là LOẠI SẠCH mọi dòng, BOM ra trắng mà không rõ vì sao. Nay giữ hết, đối
                // chiếu với NOD rồi TÔ ĐỎ dòng chưa có trong Fitting Manager (xem BomScanRow.IsUnknown).
                _allRows = BuildRows(doc, _lastScan);
                AssignDerivedPositions(_allRows, isHull);
                ApplyModeLabels(isHull);
                PopulateContainerList();

                List<BomScanRow> rows = _allRows;
                int unknown = rows.Count(r => r.IsUnknown);

                if (rows.Count == 0)
                {
                    // BOM rỗng là triệu chứng mơ hồ nhất — nói thẳng 2 nguyên nhân hay gặp nhất và chỉ
                    // đúng chỗ tra, thay vì để user tự đoán.
                    SetStatus($"Scanned {_lastScanMode}: NO fitting found. " +
                              "Check that the blocks carry a BOM_TYPE attribute, and see the log for details.");
                    MessageBox.Show(
                        "The scan found no fitting.\n\n" +
                        "Two most common causes:\n" +
                        "  1. The blocks have no BOM_TYPE attribute, or it does not match this scan mode\n" +
                        $"     (this scan needs {(isHull ? "DETAIL / HULL" : "EQUIPMENT / PANEL")}).\n" +
                        "     Add the fittings via the Fitting Manager tab — that writes the attribute for you.\n" +
                        "  2. Nothing was picked inside the frame / panel you selected.\n\n" +
                        "The log lists every block that was skipped and why:\n" +
                        FileLogger.LogPath,
                        "No fitting found", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                string warn = unknown > 0
                    ? $"  ⚠ {unknown} row(s) NOT in Fitting Manager (in red) — add them so the data is complete."
                    : "";
                SetStatus($"Scanned {rows.Count} row(s) — {_lastScanMode}.{warn}");

                WarnAboutRegionConflicts();
            }
            catch (Exception ex)
            {
                SetStatus("Scan failed.");
                MessageBox.Show(FittingErrorText.Describe(ex), "Scan failed", MessageBoxButton.OK, MessageBoxImage.Error);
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
                // PICKFIRST: nếu user đã chọn sẵn block TRƯỚC khi bấm Scan thì ed.GetSelection lấy luôn
                // vùng chọn đó và KHÔNG hỏi gì cả (user báo 2026-08-14: "chọn block trước thì ấn scan sẽ
                // scan luôn block được chọn đó, đây không được"). Xoá vùng chọn ngầm để LUÔN bắt user
                // chọn lại đúng đối tượng muốn quét — tránh quét nhầm thứ còn sót lại từ thao tác trước.
                ed.SetImpliedSelection(new ObjectId[0]);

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
                if (_allRows.Count == 0) { SetStatus("Nothing scanned yet — click Scan Fittings first."); return; }

                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }

                string dwgPath = doc.Database.Filename;
                if (string.IsNullOrWhiteSpace(dwgPath) || !Path.IsPathRooted(dwgPath))
                {
                    MessageBox.Show(
                        "This drawing has never been saved, so there is no folder for the workbook.\n\n" +
                        "Save the drawing (SAVEAS) and export again.",
                        "Drawing not saved", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // Ma trận nhiều Panel/Detail CHỈ xuất hiện ở đây, không đưa lên palette (user chốt
                // 2026-08-14H) — palette rộng ~400px không chứa nổi 20+ cột.
                List<XlsxSheet> sheets = BomPivotBuilder.BuildWorkbook(BuildFacts());
                if (sheets.Count == 0) { SetStatus("Nothing to export."); return; }

                string folder = Path.GetDirectoryName(dwgPath);
                string baseName = SanitizeFileName(Path.GetFileNameWithoutExtension(dwgPath));
                string path = Path.Combine(folder, $"{baseName}_BOM_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");

                XlsxWriter.Write(path, sheets);

                SetStatus($"Exported {_allRows.Count} row(s) to {Path.GetFileName(path)}.");
                MessageBox.Show($"Export done!\n\n{path}", "Done", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                SetStatus("Export failed.");
                MessageBox.Show(FittingErrorText.Describe(ex), "Export failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Ghi kết quả quét lên <c>db_&lt;project&gt;_&lt;drawing&gt;.json</c> cạnh file .dwg.
        ///
        /// **Luôn HỎI trước** (user chốt 2026-08-14C): *"cần hỏi có chắc chắn lưu lên DB không, nếu có
        /// thì dữ liệu ở palette này sẽ được ghi đè lên dữ liệu DB cũ"*. Ghi theo kiểu **upsert** —
        /// container đã có thì sửa, chưa có thì tạo — nên quét từng panel rồi lưu dần vẫn cộng dồn
        /// đúng vào một file.
        /// </summary>
        private void BtnSaveToDb_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_allRows.Count == 0) { SetStatus("Nothing scanned yet — click Scan Fittings first."); return; }

                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }

                string project = FittingDetailRegistry.GetProjectName();
                string dbPath = _database.ResolveDatabasePath(doc.Database.Filename, project);
                if (string.IsNullOrEmpty(dbPath))
                {
                    MessageBox.Show(
                        "This drawing has never been saved, so there is no folder for the database file.\n\n" +
                        "Save the drawing (SAVEAS) and try again.",
                        "Drawing not saved", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                List<BomContainer> containers = BuildContainers();
                string kind = _lastScanIsHull ? "Detail" : "Panel";

                MessageBoxResult answer = MessageBox.Show(
                    $"Write {containers.Count} {kind}(s) to the database?\n\n{dbPath}\n\n" +
                    "Any of these that already exist in the database will be OVERWRITTEN with what you see here.",
                    "Save To DB", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer != MessageBoxResult.Yes) { SetStatus("Save cancelled."); return; }

                FittingBomDatabase db = _database.Load(dbPath);
                db.Project.Name = project;
                db.Item.Name = FittingDetailRegistry.GetItemName();
                db.Drawing.FileName = Path.GetFileName(doc.Database.Filename);
                db.Drawing.Author = Environment.UserName;

                _database.UpsertContainers(db, containers, BuildItemLines());
                _database.Save(dbPath, db);

                // Nạp lại dropdown ngay: panel/detail vừa lưu phải xuất hiện cạnh những cái đã lưu
                // trước đó, để user quét tiếp cái khác mà vẫn xem lại được cái cũ.
                string keepSelected = CboContainer.SelectedItem as string;
                PopulateContainerList(keepSelected);

                SetStatus($"Saved {containers.Count} {kind}(s) to {Path.GetFileName(dbPath)}. " +
                          $"Database now holds {_dbRows.Count} {kind.ToLowerInvariant()}(s).");
            }
            catch (Exception ex)
            {
                SetStatus("Save To DB failed.");
                MessageBox.Show(FittingErrorText.Describe(ex), "Save To DB failed",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #region Chuyển kết quả quét sang dạng database / fact table

        /// <summary>Danh sách fitting chủ (khử trùng theo Part ID) của lần quét hiện tại.</summary>
        private List<BomItemLine> BuildItemLines()
        {
            return _allRows
                .GroupBy(r => r.PartId ?? "", StringComparer.OrdinalIgnoreCase)
                .Select(g => new BomItemLine
                {
                    PartId = g.Key,
                    VaultName = g.First().VaultName ?? "",
                    XClass = g.First().XClass ?? "",
                    Description = g.First().Description ?? "",
                    UoM = g.First().UoM ?? "pcs",
                    OrderNo = g.Max(r => r.OrderNo)
                })
                .ToList();
        }

        /// <summary>Mỗi Panel/Detail vừa quét → một <see cref="BomContainer"/>.</summary>
        private List<BomContainer> BuildContainers()
        {
            // Multiplier (QTY of Det.) chỉ có nghĩa với Detail và do tab Detail Manager cung cấp.
            var multiplier = FittingDetailRegistry.GetDeclared()
                .GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Quantity, StringComparer.OrdinalIgnoreCase);

            return _allRows
                .GroupBy(r => r.Detail ?? "", StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    int mult;
                    return new BomContainer
                    {
                        Kind = _lastScanIsHull ? BomContainerKind.Detail : BomContainerKind.Panel,
                        Name = g.Key,
                        Multiplier = multiplier.TryGetValue(g.Key, out mult) ? mult : 1,
                        Lines = g.Select(r => new BomContainerLine
                        {
                            PartId = r.PartId ?? "",
                            Qty = r.Quantity,
                            Pos = r.Position ?? ""
                        }).ToList()
                    };
                })
                .ToList();
        }

        /// <summary>Kết quả quét hiện tại dưới dạng fact table — đầu vào của <see cref="BomPivotBuilder"/>.</summary>
        private List<BomFactRow> BuildFacts()
        {
            string project = FittingDetailRegistry.GetProjectName();
            string item = FittingDetailRegistry.GetItemName();
            string kind = _lastScanIsHull ? BomContainerKind.Detail : BomContainerKind.Panel;

            var multiplier = FittingDetailRegistry.GetDeclared()
                .GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Quantity, StringComparer.OrdinalIgnoreCase);

            return _allRows.Select(r =>
            {
                int mult;
                return new BomFactRow
                {
                    ProjectName = project,
                    Item = item,
                    ContainerKind = kind,
                    ContainerName = r.Detail ?? "",
                    Multiplier = multiplier.TryGetValue(r.Detail ?? "", out mult) ? mult : 1,
                    VaultName = r.VaultName ?? "",
                    PartId = r.PartId ?? "",
                    XClass = r.XClass ?? "",
                    Description = r.Description ?? "",
                    OrderNo = r.OrderNo,
                    Qty = r.Quantity,
                    Pos = r.Position ?? ""
                };
            }).ToList();
        }

        #endregion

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
            TxtPropStatus.Text      = string.IsNullOrEmpty(row?.Status) ? "OK" : row.Status;
            TxtPropStatus.Foreground = string.IsNullOrEmpty(row?.Status)
                ? System.Windows.Media.Brushes.Gray
                : System.Windows.Media.Brushes.Firebrick;
        }

        /// <summary>Giới hạn độ sâu đệ quy khi dò tìm entity lồng — cùng giá trị với
        /// <c>FittingExtents.MAX_DEPTH</c>, chặn block lồng vòng/quá nhiều tầng.</summary>
        private const int MAX_NESTED_DEPTH = 8;

        /// <summary>
        /// Zoom & highlight fitting của dòng vừa bấm — dùng
        /// <see cref="BomHarvestRecord.InstanceHandles"/> (handle THẬT của BlockReference tìm thấy
        /// lúc Harvest), không phải tra lại theo tên.
        ///
        /// Fitting quét được có thể là block NẰM LỒNG bên trong định nghĩa của Panel/khung A1
        /// (Harvest đệ quy vào bên trong block cha để đếm fitting con — ĐA SỐ dòng của Panel BOM rơi
        /// vào trường hợp này) hoặc block FLOATING (chèn thẳng ngoài Model Space).
        ///
        /// - **Floating**: toạ độ tuyệt đối sẵn có — zoom + <c>SetImpliedSelection</c> thẳng lên
        ///   CHÍNH entity đó, không cần thêm gì.
        /// - **Lồng** (user đề xuất 2026-08-13, ghi ở SESSION_LOG mục "Ý TƯỞNG"): tự đệ quy từ (các)
        ///   block Panel/A1 đã pick lúc Scan (<see cref="_lastScanContainers"/>) xuống TỚI ĐÚNG entity
        ///   mang handle đích, NHÂN DỒN <c>BlockTransform</c> qua từng tầng (cùng công thức đã kiểm
        ///   chứng ở <c>FittingExtents.Accumulate</c> — nhân TỪ TRONG RA, transform CẢ 4 GÓC chứ
        ///   không chỉ min/max) để có toạ độ THẾ GIỚI THẬT của entity lồng, dù bản thân
        ///   <c>GeometricExtents</c> của nó chỉ là toạ độ cục bộ theo hệ của khối cha. Từ đó vẽ một
        ///   **Polyline boundary tạm** đúng vị trí (polyline luôn có toạ độ tuyệt đối vì vẽ MỚI thẳng
        ///   vào Model Space, không lồng trong block nào) rồi highlight CHÍNH polyline đó — né hẳn
        ///   vấn đề "entity gốc không có toạ độ tuyệt đối để SetImpliedSelection".
        ///
        /// Khung chỉ báo là **transient graphics** (<see cref="ShowHighlight"/>) — vẽ lên màn hình chứ
        /// KHÔNG ghi vào database, nên không cần chờ user bấm ESC để xoá, không tạo layer rác, và không
        /// làm bẩn bản vẽ nếu AutoCAD tắt giữa chừng. Khung cũ tự mất khi zoom sang dòng khác.
        ///
        /// Không tìm được entity lồng qua đệ quy (vd Harvest đã gộp InstanceHandles của nhiều khung khác
        /// nhau, xem <c>MergeFramesWithSameDetail</c>) thì lùi tiếp về zoom tới CẢ block Panel/A1 chứa nó
        /// — chỉ ra được "nằm trong khối nào" dù không trỏ đúng điểm, còn hơn báo lỗi không làm gì.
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

                var targetHandles = new HashSet<long>(row.InstanceHandles);

                // Zoom trước còn đang hiện khung chỉ báo → xoá đi rồi mới vẽ khung mới.
                ClearHighlight();

                using (DocumentLock loc = doc.LockDocument())
                {
                    bool zoomedFloating = false;

                    // ---- 1. Thử floating trước — nếu có, đây là kết quả ĐÚNG NHẤT, không cần polyline. ----
                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        ObjectId msId = SymbolUtilityServices.GetBlockModelSpaceId(db);
                        ObjectId psId = SymbolUtilityServices.GetBlockPaperSpaceId(db);

                        var floating = new List<ObjectId>();
                        foreach (long h in targetHandles)
                        {
                            if (!db.TryGetObjectId(new Handle(h), out ObjectId id)) continue;
                            var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (ent != null && (ent.OwnerId == msId || ent.OwnerId == psId)) floating.Add(id);
                        }

                        if (floating.Count > 0)
                        {
                            Extents3d? ext = SumExtents(tr, floating);
                            if (ext.HasValue)
                            {
                                ApplyZoom(ed, ext.Value);
                                ed.SetImpliedSelection(floating.ToArray());
                                zoomedFloating = true;
                                SetStatus($"Zoomed to {floating.Count} instance(s).");
                            }
                        }

                        tr.Commit();
                    }

                    // ---- 2. Không có floating — đệ quy tìm toạ độ THẬT trong (các) container đã pick. ----
                    if (!zoomedFloating)
                    {
                        using (Transaction tr = db.TransactionManager.StartTransaction())
                        {
                            List<ObjectId> containers = _lastScanContainers.Where(id => !id.IsErased && id.IsValid).ToList();
                            var corners = new List<Point3d>();

                            foreach (ObjectId containerId in containers)
                            {
                                if (!(tr.GetObject(containerId, OpenMode.ForRead) is BlockReference containerRef)) continue;
                                var btr = tr.GetObject(containerRef.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                                if (btr == null) continue;
                                FindNestedCorners(tr, btr, containerRef.BlockTransform, targetHandles, corners, 0);
                            }

                            // ---- 2b. Chế độ HULL: fitting KHÔNG nằm trong khung A1 (user báo 2026-08-14J
                            // "icon zoom chưa hoạt động khi scan fitting từ frame block A1").
                            // Khác hẳn Panel: pick Panel thì fitting nằm LỒNG trong chính block đã pick, nên
                            // đệ quy từ nó là ra. Pick khung A1 thì A1 chỉ là cái KHUNG GIẤY — fitting nằm
                            // trong các block top-level KHÁC (V.Det.1-1.1, V.Det.1 - Common…) tình cờ đặt bên
                            // trong bbox của khung, KHÔNG phải con của A1. Đệ quy từ A1 vì thế không bao giờ
                            // thấy gì và rơi thẳng xuống nhánh lùi "zoom cả khung A1".
                            // ⇒ Không thấy thì quét MỌI block top-level của model space.
                            if (corners.Count == 0)
                            {
                                foreach (ObjectId topId in TopLevelBlockIds(tr, db))
                                {
                                    if (containers.Contains(topId)) continue;   // đã thử ở trên

                                    var topRef = tr.GetObject(topId, OpenMode.ForRead) as BlockReference;
                                    var topBtr = topRef == null
                                        ? null
                                        : tr.GetObject(topRef.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                                    if (topBtr == null) continue;

                                    FindNestedCorners(tr, topBtr, topRef.BlockTransform, targetHandles, corners, 0);
                                    if (corners.Count > 0) break;   // tìm thấy rồi thì dừng, khỏi quét tiếp
                                }
                            }

                            if (corners.Count > 0)
                            {
                                Extents3d ext = CornersToExtents(corners);
                                ApplyZoom(ed, ext);
                                ShowHighlight(ext);
                                SetStatus("Zoomed to the fitting's true position — red boundary marks it.");
                            }
                            else if (containers.Count > 0)
                            {
                                Extents3d? ext = SumExtents(tr, containers);
                                if (ext.HasValue)
                                {
                                    ApplyZoom(ed, ext.Value);
                                    ed.SetImpliedSelection(containers.ToArray());
                                    SetStatus($"Could not trace the fitting's exact position — zoomed to the containing Panel/A1 block instead ({containers.Count} block(s)).");
                                }
                                else
                                {
                                    SetStatus("Found the containing block(s) but could not read their size to zoom.");
                                }
                            }
                            else
                            {
                                SetStatus("Could not resolve this fitting's instance in the drawing (may have been erased).");
                            }

                            tr.Commit();
                        }
                    }

                    Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
                }
            }
            catch (Exception ex)
            {
                SetStatus("Zoom failed.");
                MessageBox.Show(FittingErrorText.Describe(ex), "Zoom failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>Mọi BlockReference nằm TRỰC TIẾP trong Model Space — phạm vi dò cuối cùng khi zoom.</summary>
        private static List<ObjectId> TopLevelBlockIds(Transaction tr, Database db)
        {
            var ids = new List<ObjectId>();
            var ms = tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead) as BlockTableRecord;
            if (ms == null) return ids;

            foreach (ObjectId id in ms)
                if (tr.GetObject(id, OpenMode.ForRead) is BlockReference) ids.Add(id);

            return ids;
        }

        /// <summary>Gộp GeometricExtents của nhiều entity — bỏ qua entity suy biến/không đo được.</summary>
        private static Extents3d? SumExtents(Transaction tr, List<ObjectId> ids)
        {
            Extents3d? ext = null;
            foreach (ObjectId id in ids)
            {
                try
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    Extents3d one = ent.GeometricExtents;
                    if (ext == null) ext = one;
                    else { Extents3d cur = ext.Value; cur.AddExtents(one); ext = cur; }
                }
                catch { /* block rỗng/suy biến — bỏ qua, các entity khác vẫn tính */ }
            }
            return ext;
        }

        /// <summary>
        /// Đệ quy từ <paramref name="btr"/> (định nghĩa của container đã pick) xuống tìm entity mang
        /// handle trong <paramref name="targetHandles"/>, NHÂN DỒN <paramref name="toWorld"/> qua
        /// từng tầng <c>BlockTransform</c> — cùng công thức đã kiểm chứng ở
        /// <see cref="FittingExtents"/> (nhân TỪ TRONG RA: <c>nested.BlockTransform * toWorld</c>).
        /// Tìm thấy thì transform CẢ 4 GÓC của <c>GeometricExtents</c> (không chỉ min/max — xoay hình
        /// chữ nhật thì 2 điểm đó không còn là góc thật) và gom vào <paramref name="corners"/>.
        /// </summary>
        private static void FindNestedCorners(Transaction tr, BlockTableRecord btr, Matrix3d toWorld,
            HashSet<long> targetHandles, List<Point3d> corners, int depth)
        {
            if (btr == null || depth > MAX_NESTED_DEPTH) return;

            foreach (ObjectId id in btr)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) continue;

                if (targetHandles.Contains(ent.ObjectId.Handle.Value))
                {
                    try { AddTransformedCorners(ent.GeometricExtents, toWorld, corners); }
                    catch { /* entity suy biến — bỏ qua */ }
                }

                if (ent is BlockReference nestedBr)
                {
                    var inner = tr.GetObject(nestedBr.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                    if (inner != null)
                        FindNestedCorners(tr, inner, nestedBr.BlockTransform * toWorld, targetHandles, corners, depth + 1);
                }
            }
        }

        private static void AddTransformedCorners(Extents3d e, Matrix3d m, List<Point3d> corners)
        {
            corners.Add(new Point3d(e.MinPoint.X, e.MinPoint.Y, e.MinPoint.Z).TransformBy(m));
            corners.Add(new Point3d(e.MaxPoint.X, e.MinPoint.Y, e.MinPoint.Z).TransformBy(m));
            corners.Add(new Point3d(e.MinPoint.X, e.MaxPoint.Y, e.MinPoint.Z).TransformBy(m));
            corners.Add(new Point3d(e.MaxPoint.X, e.MaxPoint.Y, e.MinPoint.Z).TransformBy(m));
        }

        private static Extents3d CornersToExtents(List<Point3d> corners)
        {
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (Point3d p in corners)
            {
                if (p.X < minX) minX = p.X;
                if (p.X > maxX) maxX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.Y > maxY) maxY = p.Y;
            }
            return new Extents3d(new Point3d(minX, minY, 0), new Point3d(maxX, maxY, 0));
        }

        /// <summary>
        /// Các khung chỉ báo đang hiện trên màn hình — <b>transient graphics</b>, KHÔNG thuộc database.
        /// Giữ static vì đây là trạng thái của MÀN HÌNH, không phải của một dòng grid nào: bấm zoom
        /// dòng khác hoặc scan lại thì mọi khung cũ phải biến mất.
        ///
        /// Danh sách (không phải 1 cái) vì cảnh báo "nhiều Det cùng miền" có thể chỉ ra NHIỀU miền
        /// cùng lúc — xem <see cref="ShowConflictHighlights"/>.
        /// </summary>
        private static readonly List<Polyline> _highlights = new List<Polyline>();

        /// <summary>
        /// Vẽ khung chữ nhật đỏ quanh <paramref name="ext"/> (đệm 5%) bằng transient graphics.
        ///
        /// **Vì sao KHÔNG ghi Polyline vào Model Space như trước (user báo lỗi 2026-08-14):** bản cũ vẽ
        /// entity thật rồi gọi <c>ed.GetPoint()</c> để CHỜ user bấm ESC mới xoá. Palette là modeless nên
        /// user bấm zoom dòng khác trong lúc prompt đó còn treo ⇒ lệnh mới chồng lên lệnh đang chạy,
        /// AutoCAD trả về <c>eInvalidInput</c> ("Zoom failed"). Đúng triệu chứng: zoom lần 1 được, bấm
        /// tiếp lần 2 mà chưa ESC thì lỗi; ESC xong rồi bấm lại thì bình thường.
        ///
        /// Transient không ghi database ⇒ không cần prompt chờ ESC, không cần layer riêng, không tạo rác
        /// trong bản vẽ nếu AutoCAD tắt giữa chừng. Khung cũ bị xoá ngay đầu lần zoom sau.
        /// </summary>
        private static void ShowHighlight(Extents3d ext)
        {
            ClearHighlight();
            AddHighlight(ext, colorIndex: 1);   // ACI 1 = đỏ
        }

        /// <summary>
        /// Vẽ khung chỉ báo cho MỌI miền bị xung đột Detail, màu vàng để phân biệt với khung zoom đỏ.
        /// Tất cả hiện cùng lúc — user cần thấy hết chỗ phải sửa chứ không phải từng cái một.
        /// </summary>
        private static void ShowConflictHighlights(IEnumerable<DetailRegionConflict> conflicts)
        {
            ClearHighlight();
            foreach (DetailRegionConflict c in conflicts)
            {
                var ext = new Extents3d(new Point3d(c.MinX, c.MinY, 0), new Point3d(c.MaxX, c.MaxY, 0));
                AddHighlight(ext, colorIndex: 2);   // ACI 2 = vàng
            }
        }

        /// <summary>Thêm một khung chữ nhật transient quanh <paramref name="ext"/> (đệm 5%).</summary>
        private static void AddHighlight(Extents3d ext, int colorIndex)
        {
            double padX = Math.Max((ext.MaxPoint.X - ext.MinPoint.X) * 0.05, 5.0);
            double padY = Math.Max((ext.MaxPoint.Y - ext.MinPoint.Y) * 0.05, 5.0);

            var pl = new Polyline();
            pl.AddVertexAt(0, new Point2d(ext.MinPoint.X - padX, ext.MinPoint.Y - padY), 0, 0, 0);
            pl.AddVertexAt(1, new Point2d(ext.MaxPoint.X + padX, ext.MinPoint.Y - padY), 0, 0, 0);
            pl.AddVertexAt(2, new Point2d(ext.MaxPoint.X + padX, ext.MaxPoint.Y + padY), 0, 0, 0);
            pl.AddVertexAt(3, new Point2d(ext.MinPoint.X - padX, ext.MaxPoint.Y + padY), 0, 0, 0);
            pl.Closed = true;
            pl.ColorIndex = colorIndex;

            Autodesk.AutoCAD.GraphicsInterface.TransientManager.CurrentTransientManager.AddTransient(
                pl,
                Autodesk.AutoCAD.GraphicsInterface.TransientDrawingMode.DirectShortTerm,
                128,
                new Autodesk.AutoCAD.Geometry.IntegerCollection());

            _highlights.Add(pl);
        }

        /// <summary>Xoá mọi khung chỉ báo đang hiện. An toàn khi gọi nhiều lần.</summary>
        private static void ClearHighlight()
        {
            if (_highlights.Count == 0) return;

            foreach (Polyline pl in _highlights)
            {
                try
                {
                    Autodesk.AutoCAD.GraphicsInterface.TransientManager.CurrentTransientManager.EraseTransient(
                        pl, new Autodesk.AutoCAD.Geometry.IntegerCollection());
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"{LOG_PREFIX} Không xoá được transient highlight (bỏ qua): {ex.Message}");
                }
                pl.Dispose();
            }
            _highlights.Clear();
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

                // Order number lấy TỪ NOD (Position bên Fitting Manager), KHÔNG phải từ kết quả quét:
                // quét chỉ biết fitting nào có mặt, còn thứ tự là do danh sách chủ quyết định.
                OrderNo = ParseOrderNo(nod?.Position),
                InstanceHandles = r.InstanceHandles ?? new List<long>(),
                IsUnknown = nod == null,
                Status = nod == null
                    ? "NOT in Fitting Manager — this block is drawn but has no catalog entry. Add it from the Fitting Manager tab."
                    : "",
                Source = nod?.Source ?? "",
                Weight = nod == null ? "" : (string.IsNullOrWhiteSpace(nod.Mass) ? "0" : nod.Mass) + " kg",
                Originator = nod?.Designer ?? "",
                Created = FormatCreatedDate(nod?.CreatedDate),
                Material = nod?.Material ?? "",
                Revision = nod?.Revision ?? ""
            };
        }

        /// <summary>
        /// Đọc order number từ chuỗi <c>Position</c> của NOD. Chưa đánh số ⇒ 0 (dồn xuống cuối bảng —
        /// chúng là việc còn phải làm bên Fitting Manager, để lẫn giữa các dòng đã đánh thì khó rà).
        /// </summary>
        private static int ParseOrderNo(string position)
        {
            int n;
            return int.TryParse((position ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)
                ? n : 0;
        }

        private static string FormatCreatedDate(string iso)
        {
            if (string.IsNullOrWhiteSpace(iso)) return "";
            return DateTime.TryParse(iso, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out DateTime d)
                ? d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                : iso;
        }

        // BuildCsv/Escape đã bỏ 2026-08-14I — Export giờ ra .xlsx dạng ma trận qua BomPivotBuilder +
        // XlsxWriter, đúng 2 form mẫu user đang dùng; CSV phẳng không dựng được form đó.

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
