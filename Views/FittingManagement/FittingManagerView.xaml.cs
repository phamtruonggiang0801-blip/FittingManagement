using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement.Catalog;
using MCG_FittingManagement.Services.FittingManagement.Export;
using MCG_FittingManagement.Services.FittingManagement.Import;
using MCG_FittingManagement.Services.FittingManagement.Position;
using MCG_FittingManagement.Services.FittingManagement.Scan;
using MCG_FittingManagement.Services.FittingManagement.Sync;
using MCG_FittingManagement.Utilities.FittingManagement;
// 'Application' tồn tại ở CẢ Autodesk.AutoCAD.ApplicationServices lẫn System.Windows (WPF) —
// file này dùng cả 2 namespace nên phải đặt alias, nếu không sẽ lỗi CS0104 ambiguous reference.
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>
    /// Tab "Fitting Manager" — tab CHÍNH của palette. Nơi user hệ thống hóa fitting của bản vẽ:
    /// scan từ block, lọc theo Hull/Equipment, gán Position, xem properties, đặt ra bản vẽ.
    ///
    /// PHASE 3 — mới dựng khung UI. Đã đấu nối THẬT:
    ///   - Scan Fitting Table  → <see cref="IFittingScanService"/> (Phase 2)
    ///   - Fitting Database    → <see cref="FittingTableWindow"/> (sẽ thành viewer ở Phase 10)
    ///   - Bộ lọc Hull/Equipment + Properties pane (thuần hiển thị)
    /// Các nút còn lại là stub, báo rõ phase sẽ làm — KHÔNG im lặng không phản hồi.
    /// </summary>
    public partial class FittingManagerView : UserControl
    {
        #region Fields

        private const string LOG_PREFIX = "[FittingManagerView]";

        private readonly IFittingScanService _scanService;
        private readonly IFittingLocatorService _locatorService;
        private readonly IFittingPositionService _positionService;
        private readonly IFittingCatalogEditService _editService;
        private readonly IFittingTableExportService _exportService;
        private readonly IFittingSyncService _syncService;
        private readonly FittingManagementService _serviceImpl;

        /// <summary>Toàn bộ fitting của lần scan gần nhất — nguồn để lọc, KHÔNG bị bộ lọc làm mất.</summary>
        private List<FittingGroup> _allGroups = new List<FittingGroup>();

        // ⚠️ Palette chỉ có MỘT thể hiện của UserControl này cho cả phiên AutoCAD, nên mọi field ở
        //    đây thực chất là biến TOÀN CỤC. Những gì thuộc về BẢN VẼ phải lấy từ
        //    FittingDocumentState, nếu không đổi bản vẽ là thấy dữ liệu bản vẽ cũ.
        //    Ngược lại, 2 checkbox lọc và ô tìm kiếm cố ý GIỮ TOÀN CỤC — chúng là thói quen làm
        //    việc, không phải dữ liệu bản vẽ.

        /// <summary>
        /// Màu của lần gán Position gần nhất, theo FittingGuid — RIÊNG từng bản vẽ.
        /// Phải giữ ngoài <see cref="_allGroups"/> vì mỗi lần scan lại sinh ra đối tượng
        /// FittingGroup MỚI; không lưu riêng thì màu biến mất ngay sau khi ghi xong.
        /// </summary>
        private static Dictionary<string, PositionChangeKind> LastHighlight =>
            FittingDocumentState.Current.Highlight;

        /// <summary>
        /// Vị trí kế tiếp sẽ zoom tới, theo FittingGuid — RIÊNG từng bản vẽ. Cho phép bấm nút ⌖
        /// nhiều lần để duyệt qua mọi chỗ fitting xuất hiện trên bản vẽ.
        /// </summary>
        private static Dictionary<string, int> ZoomCursor => FittingDocumentState.Current.ZoomCursor;

        #endregion

        #region Constructor

        public FittingManagerView()
        {
            InitializeComponent();
            _scanService = new FittingScanService();
            _locatorService = new FittingLocatorService();
            _positionService = new FittingPositionService();
            _editService = new FittingCatalogEditService();
            _exportService = new FittingTableExportService();
            _syncService = new FittingSyncService();
            _serviceImpl = new FittingManagementService();

            // Đồng bộ ngay từ đầu — không có dòng này thì lần Add ĐẦU TIÊN sau khi mở palette sẽ
            // hỏi nhóm đích dù user chưa hề đụng vào checkbox.
            PublishAddTarget();

            // Binding 2 chiều: bất kỳ nơi nào ghi dữ liệu (tab này, Fitting Database, import...)
            // đều đi qua FittingCatalogStore và bắn sự kiện — tab tự nạp lại, không cần biết ai sửa.
            FittingDataChangedNotifier.Changed += OnFittingDataChanged;
            FittingDocumentState.ActiveDocumentChanged += OnActiveDocumentChanged;
            Unloaded += OnViewUnloaded;

            RestoreFromDocumentState();
        }

        /// <summary>
        /// HUỶ đăng ký sự kiện static — nếu quên, event giữ tham chiếu tới View đã chết gây rò rỉ
        /// bộ nhớ và gọi vào control đã dispose.
        /// </summary>
        private void OnViewUnloaded(object sender, RoutedEventArgs e)
        {
            FittingDataChangedNotifier.Changed -= OnFittingDataChanged;
            FittingDocumentState.ActiveDocumentChanged -= OnActiveDocumentChanged;
            Unloaded -= OnViewUnloaded;
        }

        /// <summary>Dữ liệu vừa đổi ở đâu đó — nạp lại bảng. Tự marshal về UI thread.</summary>
        private void OnFittingDataChanged()
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(OnFittingDataChanged);
                return;
            }

            // Cache đã cũ so với database — buộc lần hiển thị tới đọc lại.
            FittingDocumentState.Current.ScanResult = null;
            ReloadFromDrawing(silent: true);
        }

        /// <summary>
        /// User vừa chuyển sang bản vẽ khác — thay TOÀN BỘ nội dung bảng bằng dữ liệu của bản vẽ mới.
        ///
        /// Cố ý KHÔNG tự scan lại: scan là thao tác nặng, mà bản vẽ mới có thể user chỉ ghé qua.
        /// Chưa scan bao giờ thì bảng để trống kèm lời nhắc, đúng tinh thần "palette của bản vẽ nào
        /// chỉ valid cho bản vẽ đó".
        /// </summary>
        private void OnActiveDocumentChanged()
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(OnActiveDocumentChanged);
                return;
            }
            RestoreFromDocumentState();
        }

        /// <summary>
        /// Nạp bảng từ state của BẢN VẼ ĐANG HOẠT ĐỘNG. Không có kết quả scan nào thì dọn sạch bảng
        /// — để nguyên dữ liệu cũ là đúng cái lỗi "đổi bản vẽ vẫn thấy fitting của bản vẽ trước".
        /// </summary>
        private void RestoreFromDocumentState()
        {
            FittingScanResult cached = FittingDocumentState.Current.ScanResult;

            _allGroups = cached?.Groups ?? new List<FittingGroup>();
            ApplyFilter();

            if (cached != null)
                SetStatus($"{_allGroups.Count} fitting(s) — from the scan at {cached.ScannedAt:HH:mm}.");
            else
                SetStatus("This drawing has not been scanned yet. Press Scan to load data.");
        }

        #endregion

        #region Scan

        /// <summary>
        /// Scan do user chủ động bấm — xoá dấu ● vàng của lần Add gần nhất.
        /// Dấu đó trả lời "lần vừa rồi tôi đụng vào dòng nào"; user bấm Scan là đã xem xong,
        /// giữ dấu lại chỉ gây nhiễu ở những lần sau.
        /// </summary>
        private void BtnScanFittingTable_Click(object sender, RoutedEventArgs e)
        {
            FittingReAddMarker.Clear();  // dấu vàng "vừa add lại"

            // Chỉ xoá dấu "vừa làm gì" (Primary xanh / Bumped đỏ) — đây là gợi ý TẠM THỜI, ý nghĩa
            // hết ngay khi user xem xong. KHÔNG đụng tới Duplicated: đó là CẢNH BÁO đang còn hiệu
            // lực (user chọn "để trùng, sửa sau"), phải giữ đỏ tới khi thật sự hết trùng — việc đó
            // do RevalidateDuplicateWarnings() trong ReloadFromDrawing tự lo, không phải ở đây.
            var transient = LastHighlight
                .Where(kv => kv.Value != PositionChangeKind.Duplicated)
                .Select(kv => kv.Key)
                .ToList();
            foreach (string key in transient) LastHighlight.Remove(key);

            ReloadFromDrawing(silent: false);
        }

        /// <summary>
        /// Scan lại bản vẽ và nạp vào bảng.
        /// <paramref name="silent"/> = true (khi tự nạp lại do dữ liệu đổi) thì nuốt lỗi và chỉ ghi
        /// status — bật hộp thoại lỗi giữa lúc user đang làm việc khác là quấy rầy vô cớ.
        /// </summary>
        private void ReloadFromDrawing(bool silent)
        {
            Debug.WriteLine($"{LOG_PREFIX} Scan Fitting Table (silent={silent})...");
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null)
                {
                    SetStatus("No drawing is open.");
                    return;
                }

                FittingScanResult result = _scanService.ScanActiveDocument();
                FittingDocumentState.For(doc).ScanResult = result;

                _allGroups = result.Groups ?? new List<FittingGroup>();

                // Cảnh báo "để trùng, sửa sau" (Duplicated) phải TỰ HẾT khi user đã sửa xong —
                // không đợi user bấm Scan lần nữa mới biết. Đây là re-check TRÊN NHỮNG DÒNG ĐÃ
                // ĐƯỢC ĐÁNH DẤU TỪ TRƯỚC (qua CommitPlan), KHÔNG phải quét lại toàn bộ dữ liệu tìm
                // trùng mới — làm vậy sẽ lại tô đỏ tràn lan mọi cặp trùng không liên quan, đúng
                // lỗi đã sửa ở session AB.
                RevalidateDuplicateWarnings();

                ApplyFilter();

                string extra = result.ReconciledCount > 0
                    ? $" (+{result.ReconciledCount} block(s) from another drawing)"
                    : "";
                SetStatus(_allGroups.Count == 0
                    ? "This drawing has no fittings yet."
                    : $"{_allGroups.Count} fitting(s) / {result.Records.Count} view block(s){extra}.");

                // Đang lọc/tìm thì con số tổng ở trên gây hiểu nhầm (bảng hiện 2 dòng mà status
                // báo 13) — để UpdateFilterStatus nói lại theo đúng những gì đang thấy.
                if (IsNarrowing()) UpdateFilterStatus();

                // Dò lệch attribute SAU khi status đã ổn định — nó nối thêm cảnh báo vào cuối.
                DetectDriftAfterScan(doc);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Scan: {ex.Message}");
                if (silent) SetStatus("Could not reload — " + FittingErrorText.DescribeShort(ex));
                else MessageBox.Show(FittingErrorText.Describe(ex), "Scan failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Với MỖI entry đang là <see cref="PositionChangeKind.Duplicated"/> trong
        /// <see cref="LastHighlight"/>, kiểm lại: fitting đó có CÒN trùng Position với ai trong
        /// cùng nhóm BOM không. Còn trùng ⇒ giữ đỏ. Hết trùng (user đã sửa, hoặc fitting không còn
        /// tồn tại) ⇒ xoá khỏi LastHighlight — cảnh báo tự hết đúng lúc, không cần user tự đoán.
        ///
        /// CHỈ xét những entry ĐÃ ĐƯỢC ĐÁNH DẤU TỪ TRƯỚC (do <c>CommitPlan</c> đặt khi user chọn
        /// "để trùng, sửa sau") — KHÔNG quét toàn bộ <see cref="_allGroups"/> tìm cặp trùng mới.
        /// Quét toàn bộ đã thử và bị loại ở session AB: nó tô đỏ mọi cặp trùng bất kể có liên quan
        /// gì đến một hành động cụ thể của user hay không, biến thành nhiễu vĩnh viễn cho dữ liệu
        /// vốn đã trùng từ trước, chưa từng qua Set Position.
        /// </summary>
        private void RevalidateDuplicateWarnings()
        {
            List<string> tracked = LastHighlight
                .Where(kv => kv.Value == PositionChangeKind.Duplicated)
                .Select(kv => kv.Key)
                .ToList();
            if (tracked.Count == 0) return;

            foreach (string guid in tracked)
            {
                FittingGroup g = _allGroups.FirstOrDefault(x => x.FittingGuid == guid);

                bool stillClashing = g != null
                    && !string.IsNullOrWhiteSpace(g.Position)
                    && _allGroups.Any(other =>
                        other.FittingGuid != guid
                        && FittingBomType.Normalize(other.BomType) == FittingBomType.Normalize(g.BomType)
                        && string.Equals((other.Position ?? "").Trim(), g.Position.Trim(),
                            StringComparison.OrdinalIgnoreCase));

                if (!stillClashing) LastHighlight.Remove(guid);
            }
        }

        #endregion

        #region Position (spec mục 4.2)

        /// <summary>
        /// User vừa sửa ô Position. Chạy hoãn qua Dispatcher vì tại thời điểm CellEditEnding, binding
        /// CHƯA ghi giá trị mới vào object — phải đợi grid kết thúc chu trình edit mới xử lý được.
        /// </summary>
        private void GridFittings_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (e.EditAction != DataGridEditAction.Commit) return;
            if (e.Column != ColPosition) return;

            string typed = (e.EditingElement as TextBox)?.Text;
            var edited = e.Row?.Item as FittingGroup;
            if (edited == null) return;

            Dispatcher.BeginInvoke(new Action(() => ApplyPositionEdit(edited, typed)),
                DispatcherPriority.Background);
        }

        /// <summary>
        /// Gán Position tuần tự cho vùng chọn, bắt đầu từ dòng vừa sửa.
        ///
        /// Đánh số từ DÒNG VỪA SỬA trở đi (không phải từ dòng đầu vùng chọn): user sửa dòng giữa mà
        /// tool đi đổi cả những dòng phía trên thì rất bất ngờ. Sửa dòng đầu — cách dùng mà spec mô
        /// tả — cho kết quả y hệt.
        /// </summary>
        private void ApplyPositionEdit(FittingGroup edited, string typed)
        {
            List<FittingGroup> ordered = SelectedGroupsInDisplayOrder();
            int idx = ordered.IndexOf(edited);

            List<FittingGroup> target = idx >= 0
                ? ordered.Skip(idx).ToList()
                : new List<FittingGroup> { edited };

            AssignSequential(target, typed);
        }

        /// <summary>
        /// Menu chuột phải → "Set Position…". Đánh số cho TOÀN BỘ vùng chọn, bắt đầu từ dòng đầu
        /// tiên theo thứ tự đang hiển thị.
        ///
        /// Khác với sửa tay trên ô Pos (bắt đầu từ dòng vừa sửa): ở đây user chọn cả nhóm rồi ra
        /// lệnh cho cả nhóm, nên điểm bắt đầu hợp lý là dòng đầu nhóm.
        /// </summary>
        private void MnuSetPosition_Click(object sender, RoutedEventArgs e)
        {
            List<FittingGroup> target = SelectedGroupsInDisplayOrder();
            if (target.Count == 0)
            {
                SetStatus("Select one or more fittings first.");
                return;
            }

            var dlg = new SetPositionDialog(target.Count, target[0].Position);

            // Owner phải là HWND của AutoCAD, KHÔNG dùng Window.GetWindow(this): palette không
            // phải WPF Window nên hàm đó trả null (dialog chui xuống dưới AutoCAD) hoặc ném lỗi
            // "Cannot set Owner property to a Window that has not been shown previously".
            // Cách này đã dùng ở FittingManagementService.BlockRename.cs:54.
            new WindowInteropHelper(dlg).Owner = AcadApp.MainWindow.Handle;

            if (dlg.ShowDialog() != true) return;

            AssignSequential(target, dlg.StartPosition);
        }

        private void MnuZoomTo_Click(object sender, RoutedEventArgs e)
            => ZoomTo(GridFittings.SelectedItem as FittingGroup);

        /// <summary>
        /// Các fitting đang chọn, theo ĐÚNG thứ tự đang hiển thị trên grid — không phải thứ tự
        /// user bấm chuột. Đánh số phải đi theo thứ tự mắt nhìn thấy, nếu không kết quả trông
        /// như ngẫu nhiên.
        /// </summary>
        private List<FittingGroup> SelectedGroupsInDisplayOrder()
        {
            List<FittingGroup> displayed = GridFittings.ItemsSource as List<FittingGroup>
                                           ?? new List<FittingGroup>();
            var selectedSet = new HashSet<FittingGroup>(GridFittings.SelectedItems.OfType<FittingGroup>());
            return displayed.Where(selectedSet.Contains).ToList();
        }

        /// <summary>
        /// Đường CHUNG cho mọi cách gán Position (sửa ô Pos, menu chuột phải): lập kế hoạch →
        /// hỏi user nếu trùng → ghi. Gộp về một chỗ để hai lối vào không bao giờ xử lý trùng
        /// theo hai kiểu khác nhau.
        /// </summary>
        private void AssignSequential(List<FittingGroup> target, string startPosition)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }

                // Service tự chia vùng chọn theo nhóm BOM và đánh số độc lập từng nhóm — Hull và
                // Panel là hai dãy số song song (xem PlanSequentialAcrossGroups).
                PositionPlan plan = _positionService.PlanSequentialAcrossGroups(
                    target, _allGroups, startPosition, DuplicateHandling.LeaveDuplicates);

                if (!plan.IsValid)
                {
                    SetStatus(plan.Error);
                    ReloadFromDrawing(silent: true); // khôi phục giá trị thật từ bản vẽ
                    return;
                }

                if (plan.HasConflict)
                {
                    switch (AskConflict(plan))
                    {
                        case PositionConflictChoice.Renumber:
                            plan = _positionService.PlanSequentialAcrossGroups(
                                target, _allGroups, startPosition, DuplicateHandling.Renumber);
                            if (!plan.IsValid) { SetStatus(plan.Error); ReloadFromDrawing(silent: true); return; }
                            break;

                        case PositionConflictChoice.LeaveDuplicates:
                            break; // giữ nguyên `plan` — đã là phương án để trùng

                        default:
                            SetStatus("Cancelled — positions unchanged.");
                            ReloadFromDrawing(silent: true);
                            return;
                    }
                }

                int leftDuplicated = plan.HasConflict
                                     && !plan.Changes.Any(c => c.Kind == PositionChangeKind.Bumped)
                    ? plan.ConflictGroups.Count
                    : 0;

                CommitPlan(doc, plan);
                ReportOutcome(plan, target, startPosition, leftDuplicated);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI gán Position: {ex.Message}");
                MessageBox.Show(FittingErrorText.Describe(ex), "Could not assign Position", MessageBoxButton.OK, MessageBoxImage.Error);
                ReloadFromDrawing(silent: true);
            }
        }

        /// <summary>
        /// Hỏi user cách xử lý số trùng, kèm ĐẦY ĐỦ hai danh sách (sẽ đánh số / đang bị trùng).
        /// Dùng cửa sổ riêng thay vì MessageBox — xem <see cref="PositionConflictDialog"/>.
        /// </summary>
        private PositionConflictChoice AskConflict(PositionPlan plan)
        {
            var dlg = new PositionConflictDialog(plan.PrimaryChanges, plan.ConflictGroups);

            // Owner phải là HWND AutoCAD, không dùng Window.GetWindow(this) — xem MnuSetPosition_Click.
            new WindowInteropHelper(dlg).Owner = AcadApp.MainWindow.Handle;

            dlg.ShowDialog();
            return dlg.Choice;
        }

        /// <summary>
        /// Báo kết quả cuối cùng. Hai điều BẮT BUỘC phải nói ra, nếu không user hiểu sai bảng:
        ///   - đánh số nhiều nhóm cùng lúc ⇒ có hai dòng cùng số 005, không phải tool đánh trùng;
        ///   - chọn "để trùng" ⇒ bảng đang CÒN số trùng, cần dọn sau.
        /// </summary>
        private void ReportOutcome(PositionPlan plan, List<FittingGroup> target,
            string startPosition, int leftDuplicated)
        {
            var notes = new List<string>();

            List<string> kinds = target
                .Select(g => FittingBomType.DisplayName(g.BomType))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (kinds.Count > 1)
            {
                notes.Add($"{string.Join(" and ", kinds)} were numbered SEPARATELY, " +
                          $"each group starting at {startPosition}");
            }

            if (leftDuplicated > 0)
                notes.Add($"{leftDuplicated} duplicate row(s) STILL unresolved (shown in RED)");

            if (notes.Count == 0) return; // để nguyên thông báo mặc định của CommitPlan

            SetStatus($"Assigned Position to {plan.PrimaryChanges.Count} fitting(s) — " +
                      string.Join("; ", notes) + ".");
        }

        /// <summary>Ghi kế hoạch xuống bản vẽ, giữ lại màu để hiển thị sau khi nạp lại.</summary>
        private void CommitPlan(Document doc, PositionPlan plan)
        {
            // Lưu màu TRƯỚC khi Apply: Apply bắn notifier ngay trong lúc chạy ⇒ nạp lại xảy ra
            // TRƯỚC khi Apply trả về, lúc đó ApplyFilter đã cần tới LastHighlight rồi.
            LastHighlight.Clear();

            // 1. Đánh dấu ĐỎ mọi dòng đang trùng số.
            foreach (FittingGroup g in plan.ConflictGroups)
            {
                if (g?.FittingGuid != null) LastHighlight[g.FittingGuid] = PositionChangeKind.Duplicated;
            }

            // 2. Rồi mới ghi đè bằng các thay đổi (XANH). Thứ tự này quan trọng: dòng vừa được đẩy
            //    số nằm trong CẢ HAI danh sách — nó từng trùng nhưng nay đã hết, nên phải xanh.
            //    Dòng trùng mà user chọn "để sửa sau" không có thay đổi nào ⇒ giữ nguyên màu đỏ.
            foreach (PositionChange c in plan.Changes)
            {
                if (c.Group?.FittingGuid != null) LastHighlight[c.Group.FittingGuid] = c.Kind;
            }

            int updated;

            // KHOÁ TÀI LIỆU — bắt buộc. Handler của WPF chạy NGOÀI ngữ cảnh lệnh AutoCAD nên
            // document không được khoá sẵn; ghi database lúc đó ném eLockViolation.
            // (Luồng Add from CAD không cần vì nó đi qua SendStringToExecute ⇒ có sẵn ngữ cảnh lệnh.)
            using (DocumentLock docLock = doc.LockDocument())
            {
                updated = _positionService.Apply(doc.Database, plan);
            }


            // Apply có thể đã kích hoạt nạp lại qua notifier; gọi lại cho chắc để màu và số
            // hiển thị đúng kể cả khi notifier không chạy.
            ReloadFromDrawing(silent: true);

            // Báo trạng thái SAU khi nạp lại — ReloadFromDrawing cũng ghi status, đặt trước thì
            // thông báo này bị nó xoá ngay và user không bao giờ đọc được (nhất là câu giải thích
            // vì sao có dòng bị tô đỏ).
            int bumped = plan.Changes.Count(c => c.Kind == PositionChangeKind.Bumped);
            SetStatus(bumped > 0
                ? $"Assigned Position to {updated} fitting(s) — {bumped} row(s) were pushed to free numbers."
                : $"Assigned Position to {updated} fitting(s).");
        }

        #endregion

        #region Delete

        /// <summary>
        /// Gỡ fitting đang chọn khỏi catalog. KHÔNG xoá block, KHÔNG xoá hình trên bản vẽ —
        /// nói rõ điều đó trong hộp xác nhận để user không tưởng mình vừa xoá mất bản vẽ.
        ///
        /// Chỉ còn ở menu chuột phải; nút Delete trên thanh công cụ đã bỏ theo yêu cầu — thao tác
        /// xoá luôn nhắm vào dòng đang chọn nên đặt ngay tại chỗ bấm chuột là đúng ngữ cảnh hơn.
        /// </summary>
        private void DeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }

                List<FittingGroup> selected = SelectedGroupsInDisplayOrder();
                if (selected.Count == 0)
                {
                    SetStatus("Select one or more fittings to remove.");
                    return;
                }

                int viewCount = selected.Sum(g => g.ViewCount);
                string preview = string.Join("\n  • ", selected.Take(8).Select(g => g.FileName));
                if (selected.Count > 8) preview += $"\n  … and {selected.Count - 8} more";

                if (MessageBox.Show(
                        $"Remove {selected.Count} fitting(s) ({viewCount} view blocks) from the catalog?\n\n" +
                        "  • " + preview + "\n\n" +
                        "The blocks and their geometry STAY in the drawing — only the managed data is removed " +
                        "(Part ID, Position, properties…).\n" +
                        "To bring them back, use Add from CAD and pick those blocks again.",
                        "Remove fittings from catalog",
                        MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;

                int removed;
                using (DocumentLock docLock = doc.LockDocument()) // xem ghi chú ở CommitPlan
                {
                    removed = _editService.DeleteGroups(doc.Database, selected);
                }

                ReloadFromDrawing(silent: true);
                SetStatus($"Removed {selected.Count} fitting(s) ({removed} view blocks) from the catalog.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI xoá fitting: {ex.Message}");
                MessageBox.Show(FittingErrorText.Describe(ex), "Could not remove fittings", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion

        #region Chuyển nhóm BOM (Hull ⇄ Panel)

        private void MnuReassignHull_Click(object sender, RoutedEventArgs e)
            => ReassignTo(FittingBomType.Hull);

        private void MnuReassignPanel_Click(object sender, RoutedEventArgs e)
            => ReassignTo(FittingBomType.Equipment);

        /// <summary>
        /// Chuyển các fitting đang chọn sang nhóm BOM khác.
        ///
        /// KHÔNG hỏi xác nhận: thao tác này đảo ngược được chỉ bằng một lần bấm menu ngược lại,
        /// khác hẳn Delete. Bắt xác nhận ở đây chỉ làm chậm việc phân loại hàng loạt.
        /// </summary>
        private void ReassignTo(string bomType)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }

                List<FittingGroup> selected = SelectedGroupsInDisplayOrder();
                if (selected.Count == 0)
                {
                    SetStatus("Select one or more fittings to re-assign.");
                    return;
                }

                using (DocumentLock docLock = doc.LockDocument()) // xem ghi chú ở CommitPlan
                {
                    _editService.ReassignBomType(doc.Database, selected, bomType);
                }

                ReloadFromDrawing(silent: true);

                // Nói rõ khi bộ lọc vừa nuốt mất dòng vừa chuyển — nếu không, user thấy fitting
                // biến mất khỏi bảng và tưởng vừa xoá nhầm.
                //
                // So theo FittingGuid, KHÔNG so tham chiếu: ReloadFromDrawing vừa scan lại nên
                // mọi FittingGroup đều là đối tượng MỚI, so tham chiếu sẽ luôn ra "đã bị ẩn".
                string name = FittingBomType.DisplayName(bomType);

                var movedGuids = new HashSet<string>(
                    selected.Select(g => g.FittingGuid).Where(s => !string.IsNullOrEmpty(s)),
                    StringComparer.Ordinal);

                int stillVisible = CurrentFilteredGroups()
                    .Count(g => g.FittingGuid != null && movedGuids.Contains(g.FittingGuid));

                bool hidden = stillVisible < movedGuids.Count;
                SetStatus(hidden
                    ? $"Moved {selected.Count} fitting(s) to {name} — the current filter is hiding them."
                    : $"Moved {selected.Count} fitting(s) to {name}.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI chuyển nhóm: {ex.Message}");
                MessageBox.Show(FittingErrorText.Describe(ex), "Could not re-assign group", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion

        #region Đồng bộ dữ liệu (catalog ⇄ attribute trên bản vẽ)

        /// <summary>
        /// Ngưỡng instance mà quá đó thì BỎ QUA việc dò lệch tự động sau mỗi lần Scan.
        ///
        /// Dò lệch phải đọc attribute của từng instance. Chi phí đã được giữ tỉ lệ với số instance
        /// CỦA FITTING (dùng chỉ mục GetBlockReferenceIds, không duyệt model space), nhưng bản vẽ
        /// có hàng nghìn fitting thì vẫn đáng kể — thà không kiểm còn hơn làm treo palette.
        /// Vượt ngưỡng thì user vẫn chủ động kiểm được bằng menu Check Data Sync.
        /// </summary>
        private const int DRIFT_SCAN_INSTANCE_LIMIT = 1500;

        /// <summary>Kết quả dò lệch của lần Scan gần nhất — để menu Check Data Sync khỏi dò lại.</summary>
        private FittingDriftReport _lastDrift;

        /// <summary>Khác biệt giữa bảng đã vẽ và (bản vẽ + catalog) của lần Scan gần nhất.</summary>
        private List<FittingTableDiff> _lastTableDiffs = new List<FittingTableDiff>();

        /// <summary>
        /// Khoá hàng của những fitting đang lệch — để tô nền đỏ trên grid.
        ///
        /// Bảng gom hàng theo Part ID, nhưng fitting thiếu Part ID thì lấy File Name; nên phải đối
        /// chiếu theo CẢ HAI, khớp một trong hai là tô.
        /// </summary>
        private readonly HashSet<string> _tableDiffKeys =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private bool MatchesDiffKey(FittingGroup g) =>
            (!string.IsNullOrWhiteSpace(g.PartCompleteId) && _tableDiffKeys.Contains(g.PartCompleteId))
            || (!string.IsNullOrWhiteSpace(g.FileName) && _tableDiffKeys.Contains(g.FileName));

        /// <summary>Ghi lại tập khoá lệch rồi nạp lại bảng để màu hiện ra ngay.</summary>
        private void SetTableDiffs(List<FittingTableDiff> diffs)
        {
            _lastTableDiffs = diffs ?? new List<FittingTableDiff>();

            _tableDiffKeys.Clear();
            foreach (FittingTableDiff d in _lastTableDiffs)
            {
                if (!string.IsNullOrWhiteSpace(d.PartNumber)) _tableDiffKeys.Add(d.PartNumber);
            }
            ApplyFilter();
        }

        /// <summary>
        /// Gộp khác biệt của bảng đã vẽ thành MỘT câu cho thanh trạng thái, TÁCH theo loại.
        ///
        /// Ba loại hỏng khác hẳn nhau về cách xử lý, gộp chung một con số là user không biết phải
        /// làm gì:
        ///   • bị XOÁ khỏi bản vẽ    ⇒ vẽ lại bảng để phục hồi
        ///   • bị SỬA TAY trên bản vẽ ⇒ vẽ lại sẽ ghi đè mất sửa tay đó
        ///   • dữ liệu ĐÃ CŨ so catalog ⇒ vẽ lại để cập nhật
        ///
        /// Trả null nếu bảng còn nguyên vẹn.
        /// </summary>
        private static string DescribeTableDiffs(List<FittingTableDiff> diffs)
        {
            if (diffs == null || diffs.Count == 0) return null;

            int deleted = diffs.Count(d => d.Kind == "deleted-in-drawing");
            int edited = diffs.Count(d => d.Kind == "edited-in-drawing");
            int stale = diffs.Count(d => d.Kind == "changed" || d.Kind == "extra-in-table");

            var parts = new List<string>();
            if (deleted > 0) parts.Add($"{deleted} cell/view DELETED from the drawing");
            if (edited > 0) parts.Add($"{edited} edited by hand");
            if (stale > 0) parts.Add($"{stale} value(s) out of date");

            return "  ⚠ Drawn table: " + string.Join(", ", parts) +
                   " — right-click → Check Table vs Drawing.";
        }

        /// <summary>
        /// Dò lệch sau khi Scan xong và CHỈ báo con số lên thanh trạng thái.
        ///
        /// Cố ý KHÔNG bật hộp thoại: user vừa bấm Scan để xem bảng, chặn họ bằng dialog là quấy rầy.
        /// Muốn xử lý thì vào menu chuột phải → Check Data Sync.
        /// Lỗi ở đây KHÔNG được làm hỏng lần Scan — dò lệch chỉ là tiện ích phụ.
        /// </summary>
        private void DetectDriftAfterScan(Document doc)
        {
            _lastDrift = null;
            try
            {
                _lastDrift = _syncService.Detect(doc.Database, _allGroups, DRIFT_SCAN_INSTANCE_LIMIT);

                if (_lastDrift.Skipped)
                {
                    SetStatus(TxtStatus.Text + "  ⚠ Data-sync check skipped (too many instances).");
                }
                else if (_lastDrift.HasDrift)
                {
                    // Nói RÕ phải chọn dòng trước: Check Data Sync chỉ xử lý vùng chọn, nên user
                    // bấm phải một dòng rồi thấy "1 fitting lệch" trong khi status báo 121 sẽ
                    // tưởng tool mâu thuẫn với chính nó.
                    SetStatus(TxtStatus.Text +
                              $"  ⚠ {_lastDrift.Drifts.Count} fitting(s) OUT OF SYNC with the drawing " +
                              "— select rows (Ctrl+A for all), then right-click → Check Data Sync.");
                }

                // Bảng ĐÃ VẼ cũng là một "bản sao" của catalog và cũng lệch được — sửa Position
                // trên palette thì bảng cũ vẫn mang số cũ. Không báo thì user chỉ phát hiện lúc in.
                string keep = TxtStatus.Text;
                SetTableDiffs(_syncService.CompareDrawnTables(doc.Database, _allGroups));

                string note = DescribeTableDiffs(_lastTableDiffs);
                SetStatus(note != null ? keep + note : keep);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} Dò lệch lỗi (bỏ qua): {ex.Message}");
            }
        }

        /// <summary>
        /// Menu chuột phải → Check Table vs Drawing: liệt kê ô/hình bị xoá, bị sửa tay, hoặc đã cũ
        /// so với palette; rồi mời user vẽ lại bảng để phục hồi.
        ///
        /// Kiểm TOÀN BỘ bảng, không theo vùng chọn — bảng là một khối, kiểm nửa bảng thì vô nghĩa.
        /// </summary>
        private void MnuCheckTable_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }
                if (_allGroups.Count == 0) { SetStatus("This drawing has not been scanned yet."); return; }

                // Dò lại từ đầu — user có thể vừa xoá gì đó xong mới bấm.
                SetTableDiffs(_syncService.CompareDrawnTables(doc.Database, _allGroups));
                List<FittingTableDiff> diffs = _lastTableDiffs;

                if (diffs.Count == 0)
                {
                    MessageBox.Show(
                        "The drawn Fitting Table matches both the drawing and the catalog.\n\n" +
                        "Nothing is missing, nothing was hand-edited, nothing is out of date.",
                        "Table is in sync", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // Cửa sổ TRACKABLE thay cho MessageBox tĩnh (user báo: xem 1 lần rồi "chết", không
                // theo dõi được biến động) — có nút Rescan dò lại TẠI CHỖ, không phải đóng-mở lại.
                // Rescan bên trong CŨNG cập nhật luôn việc tô đỏ trên palette (SetTableDiffs), không
                // chỉ cập nhật danh sách hiển thị trong dialog.
                var dlg = new TableDriftDialog(diffs, () =>
                {
                    Document d2 = AcadApp.DocumentManager.MdiActiveDocument;
                    List<FittingTableDiff> fresh = d2 != null
                        ? _syncService.CompareDrawnTables(d2.Database, _allGroups)
                        : new List<FittingTableDiff>();
                    SetTableDiffs(fresh);
                    return fresh;
                });
                dlg.ShowDialog();

                if (!dlg.RedrawRequested)
                {
                    SetStatus($"Table still differs — {_lastTableDiffs.Count} item(s) unresolved.");
                    return;
                }

                // Vẽ lại đi qua đúng luồng Insert (tự dò bảng cũ theo tiêu đề để dựng lại ĐÚNG chỗ),
                // nhưng BỎ QUA vùng chọn — user vừa chuột phải một dòng, lấy theo vùng chọn là vẽ lại
                // bảng chỉ có đúng dòng đó.
                RunInsert(useSelection: false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Check Table: {ex.Message}");
                MessageBox.Show(FittingErrorText.Describe(ex), "Table check failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>Menu chuột phải → Check Data Sync: dò lại rồi cho user chọn Push/Pull.</summary>
        private void MnuCheckSync_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }

                // CHỈ xử lý dòng đang chọn. Menu chuột phải luôn bảo đảm có ít nhất dòng vừa bấm
                // (xem GridFittings_PreviewMouseRightButtonDown), nên "không chọn gì" chỉ xảy ra
                // khi user gọi từ chỗ khác — khi đó phải bảo họ chọn chứ không tự làm cả bảng.
                List<FittingGroup> target = SelectedGroupsInDisplayOrder();
                if (target.Count == 0)
                {
                    SetStatus("Select one or more fittings first.");
                    return;
                }

                // Dò lại từ đầu, KHÔNG dùng _lastDrift: user có thể vừa sửa attribute xong mới bấm.
                // Ở đây bỏ ngưỡng (int.MaxValue) vì user chủ động yêu cầu, chấp nhận chờ.
                FittingDriftReport report = _syncService.Detect(doc.Database, target, int.MaxValue);
                _lastDrift = report;

                if (!report.HasDrift)
                {
                    MessageBox.Show(
                        $"Everything matches — no fitting is out of sync.\n\n" +
                        $"(Checked {report.InstancesScanned} instances in {report.ElapsedMs} ms.)",
                        "Data sync", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                var dlg = new DataSyncDialog(report.Drifts, target.Count);
                new WindowInteropHelper(dlg).Owner = AcadApp.MainWindow.Handle;
                dlg.ShowDialog();

                if (dlg.Choice == DataSyncChoice.Cancel)
                {
                    SetStatus($"{report.Drifts.Count} fitting(s) still out of sync — nothing changed.");
                    return;
                }

                int done;
                using (DocumentLock docLock = doc.LockDocument()) // xem ghi chú ở CommitPlan
                {
                    done = dlg.Choice == DataSyncChoice.Push
                        ? _syncService.Push(doc.Database, dlg.SelectedDrifts)
                        : _syncService.Pull(doc.Database, dlg.SelectedDrifts);
                }

                ReloadFromDrawing(silent: true);
                SetStatus(dlg.Choice == DataSyncChoice.Push
                    ? $"Pushed catalog data to the drawing for {done} fitting(s)."
                    : $"Pulled drawing data into the catalog for {done} fitting(s).");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Check Data Sync: {ex.Message}");
                MessageBox.Show(FittingErrorText.Describe(ex), "Data sync failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Menu chuột phải → Sync from Vault: tra Vault và cập nhật lại các field do Vault làm chủ.
        ///
        /// Thủ công chứ không tự chạy lúc Scan: tra Vault là thao tác mạng, gắn vào Scan thì mỗi
        /// lần xem bảng đều phải chờ, và dữ liệu có thể đổi ngoài ý muốn.
        /// </summary>
        private void MnuSyncVault_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }

                // CHỈ xử lý dòng đang chọn — xem ghi chú ở MnuCheckSync_Click.
                List<FittingGroup> rows = SelectedGroupsInDisplayOrder();
                if (rows.Count == 0)
                {
                    SetStatus("Select one or more fittings first.");
                    return;
                }

                List<CatalogItem> items = BuildInsertItems(rows, out _);
                if (items.Count == 0) { SetStatus("No valid view block to look up in Vault."); return; }

                if (MessageBox.Show(
                        $"Look up Vault and refresh data for {rows.Count} fitting(s) " +
                        $"({items.Count} view blocks)?\n\n" +
                        "Part Complete ID / Name / Description / Designer / Revision… will be OVERWRITTEN " +
                        "from Vault.\nPosition and the Hull/Panel group are NOT touched.",
                        "Sync from Vault", MessageBoxButton.YesNo, MessageBoxImage.Question)
                    != MessageBoxResult.Yes)
                    return;

                SetStatus("Looking up Vault…");

                int enriched = new FittingManagementService().EnrichItemsFromVault(items);

                int written;
                using (DocumentLock docLock = doc.LockDocument())
                {
                    written = new FittingRecordWriter().Write(doc.Database, items).Written;
                }

                ReloadFromDrawing(silent: true);
                SetStatus($"Vault sync done: {enriched}/{items.Count} view blocks got data, " +
                          $"{written} record(s) updated.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Sync from Vault: {ex.Message}");
                MessageBox.Show(FittingErrorText.Describe(ex), "Vault lookup failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion

        #region Insert Fitting Table

        /// <summary>
        /// Vẽ Fitting Table ra bản vẽ. Phạm vi do VÙNG CHỌN quyết định:
        ///   không chọn dòng nào → toàn bộ fitting đang hiển thị (theo bộ lọc)
        ///   có chọn dòng        → chỉ các fitting đó
        ///
        /// Cả hai đều ra cùng một dạng bảng, chỉ khác số hàng — nên dùng chung một nút và một
        /// đường code, không tách thành hai chức năng.
        ///
        /// Tái dùng <c>FittingManagementService.InsertFittingTable</c> đã có (bố cục lưới, cập nhật
        /// bảng cũ, báo cáo chẩn đoán). Việc duy nhất phải làm ở đây là chuyển
        /// <see cref="FittingGroup"/> → <see cref="CatalogItem"/> mà hàm đó nhận.
        /// </summary>
        private void BtnInsert_Click(object sender, RoutedEventArgs e) => RunInsert(useSelection: true);

        /// <param name="useSelection">
        /// true  — nút Insert: có chọn dòng thì chỉ vẽ các dòng đó.
        /// false — vẽ lại cả bảng: LUÔN lấy toàn bộ dòng đang hiển thị, kệ vùng chọn.
        ///
        /// Phân biệt này là bắt buộc. Trước đây "Check Table vs Drawing" gọi thẳng nút Insert, mà
        /// user vừa chuột phải một dòng ⇒ vùng chọn chỉ có dòng đó ⇒ **xoá cả bảng rồi vẽ lại đúng
        /// một hàng**. Vá lại bảng thì phải vá NGUYÊN bảng.
        /// </param>
        private void RunInsert(bool useSelection)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }

                List<FittingGroup> selected = useSelection
                    ? SelectedGroupsInDisplayOrder()
                    : new List<FittingGroup>();

                bool scoped = selected.Count > 0;
                List<FittingGroup> rows = scoped ? selected : CurrentFilteredGroups();

                if (rows.Count == 0)
                {
                    SetStatus("No fitting to draw a table for.");
                    return;
                }

                // Kiểm TRƯỚC khi vẽ: hàm vẽ bỏ qua view hỏng trong im lặng, không cảnh báo thì
                // user vẽ xong mới phát hiện bảng thiếu dòng / méo mó mà không hiểu vì sao.
                InsertPreflight pre = RunPreflight(doc, rows);

                if (!ConfirmInsert(rows.Count, pre, out bool excludeOversized)) return;

                HashSet<string> exclude = excludeOversized ? pre.OversizedBlocks : null;

                // scoped (đã chọn dòng cụ thể) ⇒ mỗi dòng là MỘT cụm view rời, không có bảng nào cả.
                // Không chọn gì (toàn bộ danh sách) ⇒ vẽ bảng đầy đủ, Hull/Panel tách riêng như cũ.
                List<FittingInsertBatch> batches = scoped
                    ? BuildClusterBatches(rows, exclude)
                    : BuildBatches(rows, exclude);

                if (batches.Count == 0)
                {
                    MessageBox.Show(
                        "No valid view block left to draw.",
                        "Nothing to draw", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // Gửi qua LỆNH thay vì gọi thẳng service: hàm vẽ có hỏi tương tác (chọn bảng cũ,
                // chọn điểm chèn). Gọi từ event handler WPF là ngoài ngữ cảnh lệnh nên prompt bị
                // huỷ giữa chừng — đúng triệu chứng "màn hình nháy rồi lệnh mất, phải bấm 3 lần".
                FittingInsertRequest.Set(batches);

                Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
                doc.SendStringToExecute("MCG_InsertFittingTable ", true, false, true);

                string what = scoped
                    ? $"{batches.Count} fitting cluster(s) — one insertion point per fitting"
                    : batches.Count > 1
                        ? $"{batches.Count} tables ({string.Join(", ", batches.Select(b => b.Title))})"
                        : $"a table for {rows.Count} fitting(s)";
                SetStatus($"Drawing {what} — follow the prompts on the command line.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Insert: {ex.Message}");
                MessageBox.Show(FittingErrorText.Describe(ex), "Could not draw the Fitting Table", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Hệ số coi một view là "quá khổ": lớn hơn ngần này lần so với TRUNG VỊ của cả lô.
        /// Dùng trung vị chứ không dùng trung bình — một view khổng lồ kéo trung bình lên theo nó,
        /// rồi chính nó lại không bị phát hiện.
        /// </summary>
        private const double OVERSIZE_FACTOR = 8.0;

        /// <summary>Kết quả kiểm trước khi vẽ bảng.</summary>
        private sealed class InsertPreflight
        {
            /// <summary>Fitting mất TOÀN BỘ view block ⇒ sẽ không có mặt trong bảng.</summary>
            public List<string> MissingDefinition = new List<string>();

            /// <summary>Mô tả các view quá khổ, để hiện cho user.</summary>
            public List<string> OversizedLabels = new List<string>();

            /// <summary>Tên block quá khổ — dùng để loại nếu user đồng ý.</summary>
            public HashSet<string> OversizedBlocks =
                new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            /// <summary>Fitting chưa có Part Complete ID (sẽ tạm dùng File Name).</summary>
            public int MissingPartId;

            /// <summary>Cỡ trung vị của lô — mốc để user hiểu "quá khổ" là so với cái gì.</summary>
            public double MedianSize;
        }

        /// <summary>
        /// Kiểm mọi thứ có thể làm hỏng bảng, TRONG MỘT lần mở transaction.
        ///
        /// Hai thứ hàm vẽ bỏ qua trong im lặng:
        ///   1. **Mất định nghĩa block** (thường do PURGE) ⇒ fitting biến mất khỏi bảng.
        ///      NOD giữ được DỮ LIỆU nhưng không giữ HÌNH HỌC — hình nằm trong BlockTableRecord.
        ///   2. **View quá khổ** ⇒ bảng bị kéo giãn méo mó: một view to gấp chục lần phần còn lại
        ///      sẽ ép chiều rộng cột và chiều cao hàng của CẢ BẢNG theo nó.
        /// </summary>
        private static InsertPreflight RunPreflight(Document doc, List<FittingGroup> rows)
        {
            var pre = new InsertPreflight();
            var sizes = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

            using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);

                foreach (FittingGroup g in rows)
                {
                    if (g?.Views == null || g.Views.Count == 0) continue;

                    if (string.IsNullOrWhiteSpace(g.PartCompleteId)) pre.MissingPartId++;

                    bool anyDrawable = false;
                    foreach (FittingRecord v in g.Views)
                    {
                        if (string.IsNullOrWhiteSpace(v.BlockName) || !bt.Has(v.BlockName)) continue;
                        anyDrawable = true;

                        if (sizes.ContainsKey(v.BlockName)) continue;
                        double size = MeasureBlock(tr, bt[v.BlockName]);
                        if (size > 0) sizes[v.BlockName] = size;
                    }

                    if (!anyDrawable) pre.MissingDefinition.Add(g.FileName ?? g.BlockName ?? "(unnamed)");
                }

                FlagOversized(sizes, pre);

                // Mổ xẻ TỪNG block quá khổ ngay trong transaction này — đóng transaction rồi mới
                // soi thì phải mở lại, mà lúc đó ObjectId có thể đã khác.
                foreach (string name in pre.OversizedBlocks)
                {
                    if (bt.Has(name)) LogOversizeDiagnostics(tr, bt[name], name, pre.MedianSize);
                }

                tr.Commit();
            }

            return pre;
        }

        /// <summary>
        /// Ghi ra DebugView LÝ DO một block bị coi là quá khổ: liệt kê đích danh những entity đang
        /// chạm vào mép bounding box, kèm bbox sẽ còn lại nếu bỏ chúng ra.
        ///
        /// Vì sao cần: một block đo ra 4.400.000 units trong khi trung vị chỉ 380 thì gần như chắc
        /// chắn có đối tượng lạc ở rất xa (hình được tạo từ toạ độ thật của bản vẽ mà không dời về
        /// gốc), chứ không phải chi tiết đó to thật. Nhìn con số tổng không đoán được là cái gì —
        /// phải chỉ ra handle để user gõ thẳng vào AutoCAD mà xem.
        /// </summary>
        private static void LogOversizeDiagnostics(Transaction tr, ObjectId btrId, string blockName, double median)
        {
            const double EPS = 1e-6;
            const int MAX_LISTED = 12;

            var btr = tr.GetObject(btrId, OpenMode.ForRead) as BlockTableRecord;
            if (btr == null) return;

            // Thu thập extents từng entity — CÙNG luật loại trừ với MeasureBlock, nếu không danh
            // sách in ra sẽ không khớp với con số đã cảnh báo.
            var items = new List<Tuple<Entity, Extents3d>>();
            foreach (ObjectId id in btr)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent is AttributeDefinition) continue;

                try
                {
                    Extents3d e = ent.GeometricExtents;
                    if (e.MaxPoint.X - e.MinPoint.X == 0 && e.MaxPoint.Y - e.MinPoint.Y == 0) continue;
                    items.Add(Tuple.Create(ent, e));
                }
                catch { /* entity suy biến — đã bỏ qua ở MeasureBlock, bỏ qua ở đây cho khớp */ }
            }

            if (items.Count == 0)
            {
                Debug.WriteLine($"{LOG_PREFIX} OVERSIZE '{blockName}': không đọc được entity nào.");
                return;
            }

            double minX = items.Min(i => i.Item2.MinPoint.X), maxX = items.Max(i => i.Item2.MaxPoint.X);
            double minY = items.Min(i => i.Item2.MinPoint.Y), maxY = items.Max(i => i.Item2.MaxPoint.Y);

            Debug.WriteLine($"{LOG_PREFIX} ===== OVERSIZE '{blockName}' =====");
            Debug.WriteLine($"{LOG_PREFIX}   size={Math.Max(maxX - minX, maxY - minY):N1}  (median={median:N1})");
            Debug.WriteLine($"{LOG_PREFIX}   bbox X[{minX:N1} .. {maxX:N1}]  Y[{minY:N1} .. {maxY:N1}]  entities={items.Count}");

            // Entity nào CHẠM mép bbox chính là thủ phạm kéo giãn.
            var culprits = items.Where(i =>
                Math.Abs(i.Item2.MinPoint.X - minX) < EPS || Math.Abs(i.Item2.MaxPoint.X - maxX) < EPS ||
                Math.Abs(i.Item2.MinPoint.Y - minY) < EPS || Math.Abs(i.Item2.MaxPoint.Y - maxY) < EPS)
                .ToList();

            Debug.WriteLine($"{LOG_PREFIX}   -- {culprits.Count} entity chạm mép bbox --");
            foreach (var c in culprits.Take(MAX_LISTED))
            {
                Extents3d e = c.Item2;
                Debug.WriteLine($"{LOG_PREFIX}     {c.Item1.GetType().Name,-16} handle={c.Item1.Handle} " +
                                $"layer={c.Item1.Layer,-24} " +
                                $"X[{e.MinPoint.X:N1} .. {e.MaxPoint.X:N1}] Y[{e.MinPoint.Y:N1} .. {e.MaxPoint.Y:N1}]");

                // Thủ phạm là BLOCK LỒNG thì phải mở nó ra — biết "có một BlockReference to 4 triệu"
                // vẫn chưa đủ để đi sửa, cần tên block và thứ nằm bên trong nó.
                if (c.Item1 is BlockReference nested) LogNestedBlock(tr, nested);
            }
            if (culprits.Count > MAX_LISTED)
                Debug.WriteLine($"{LOG_PREFIX}     … còn {culprits.Count - MAX_LISTED} entity nữa.");

            // Bỏ nhóm chạm mép ra thì phần còn lại to bao nhiêu? Chênh lệch lớn ⇒ đúng là vài đối
            // tượng lạc chứ bản thân chi tiết không hề to.
            var rest = items.Except(culprits).ToList();
            if (rest.Count > 0)
            {
                double rx = rest.Max(i => i.Item2.MaxPoint.X) - rest.Min(i => i.Item2.MinPoint.X);
                double ry = rest.Max(i => i.Item2.MaxPoint.Y) - rest.Min(i => i.Item2.MinPoint.Y);
                Debug.WriteLine($"{LOG_PREFIX}   -> bỏ nhóm trên ra: size còn {Math.Max(rx, ry):N1} " +
                                $"({rest.Count} entity còn lại)");
            }
            Debug.WriteLine($"{LOG_PREFIX} ===== hết '{blockName}' =====");
        }

        /// <summary>
        /// Mở một BlockReference lồng bên trong view block và chỉ ra thứ làm nó phình to.
        ///
        /// Chỉ đi SÂU MỘT CẤP: đủ để tìm ra nguyên nhân trong thực tế, mà không sợ lặp vô tận với
        /// block lồng nhau nhiều tầng.
        /// </summary>
        private static void LogNestedBlock(Transaction tr, BlockReference br)
        {
            const int MAX_LISTED = 6;

            try
            {
                // Dynamic block: Name là tên ẩn danh "*U12", phải lấy DynamicBlockTableRecord mới
                // ra tên thật mà user nhìn thấy trong INSERT.
                string name = br.Name;
                if (br.IsDynamicBlock)
                {
                    var dyn = tr.GetObject(br.DynamicBlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                    if (dyn != null) name = $"{dyn.Name} (dynamic, hiện là {br.Name})";
                }

                Debug.WriteLine($"{LOG_PREFIX}       └ block lồng '{name}'  " +
                                $"pos=({br.Position.X:N1}, {br.Position.Y:N1})  " +
                                $"scale=({br.ScaleFactors.X:0.###}, {br.ScaleFactors.Y:0.###})  " +
                                $"rot={br.Rotation * 180.0 / Math.PI:0.##}°");

                var inner = tr.GetObject(br.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                if (inner == null) return;

                // Liệt kê entity BÊN TRONG theo cỡ giảm dần — cái to nhất gần như luôn là thủ phạm.
                var sized = new List<Tuple<Entity, double>>();
                foreach (ObjectId id in inner)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent == null) continue;

                    try
                    {
                        Extents3d e = ent.GeometricExtents;
                        double span = Math.Max(e.MaxPoint.X - e.MinPoint.X, e.MaxPoint.Y - e.MinPoint.Y);
                        sized.Add(Tuple.Create(ent, span));
                    }
                    catch { /* entity không có extents — không phải thứ làm phình bbox */ }
                }

                Debug.WriteLine($"{LOG_PREFIX}         chứa {sized.Count} entity, lớn nhất:");
                foreach (var s in sized.OrderByDescending(x => x.Item2).Take(MAX_LISTED))
                {
                    Debug.WriteLine($"{LOG_PREFIX}           {s.Item1.GetType().Name,-16} " +
                                    $"handle={s.Item1.Handle} layer={s.Item1.Layer,-20} span={s.Item2:N1}");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX}       └ không mở được block lồng: {ex.Message}");
            }
        }

        /// <summary>
        /// Cạnh lớn nhất của hình học trong block. 0 nếu block rỗng / không đo được.
        ///
        /// ⚠️ Phải khớp CHÍNH XÁC cách đo của <c>FittingManagementService.TryComputeLocalExtents</c>
        /// (file FittingManagementService.FittingTable.cs) — đó mới là phép đo quyết định kích
        /// thước hàng/cột thật sự. Đo khác đi là cảnh báo "quá khổ" cho những view mà bảng vẽ ra
        /// vẫn bình thường, hoặc bỏ sót view thật sự làm giãn bảng.
        ///
        /// Hai luật sao chép từ đó:
        ///   1. **Bỏ AttributeDefinition** — nó thường nằm xa hình học (nhãn đặt lệch ra ngoài),
        ///      tính vào là mọi block có attribute đều thành "quá khổ".
        ///   2. **Bỏ đối tượng suy biến thành 1 điểm** — không đóng góp gì về hiển thị, nhưng nếu
        ///      nằm lạc ở xa thì kéo bounding box rộng ra vô cớ.
        /// </summary>
        private static double MeasureBlock(Transaction tr, ObjectId btrId)
        {
            var btr = tr.GetObject(btrId, OpenMode.ForRead) as BlockTableRecord;
            return btr == null ? 0 : FittingExtents.MaxSpan(tr, btr);
        }

        /// <summary>
        /// Đánh dấu view lớn bất thường so với TRUNG VỊ của cả lô.
        ///
        /// Nhãn ghi kèm SỐ ĐO THẬT (đơn vị bản vẽ) chứ không chỉ tỉ lệ — user cần biết view đó to
        /// bao nhiêu mới phán đoán được vì sao: block chứa đối tượng lạc ở xa, hay đó vốn là cả
        /// một chi tiết chứ không phải một hình chiếu.
        /// </summary>
        private static void FlagOversized(Dictionary<string, double> sizes, InsertPreflight pre)
        {
            if (sizes.Count < 3) return; // quá ít mẫu thì trung vị không có ý nghĩa

            List<double> sorted = sizes.Values.OrderBy(v => v).ToList();
            double median = sorted[sorted.Count / 2];
            if (median <= 0) return;

            pre.MedianSize = median;

            // Bảng phân bố — có nó mới biết ngưỡng 8× đang cắt ở đâu, và block nào sát ngưỡng.
            Debug.WriteLine($"{LOG_PREFIX} Kích thước view: {sizes.Count} block, " +
                            $"nhỏ nhất={sorted[0]:N1}, trung vị={median:N1}, lớn nhất={sorted[sorted.Count - 1]:N1}, " +
                            $"ngưỡng quá khổ={median * OVERSIZE_FACTOR:N1}");

            foreach (KeyValuePair<string, double> pair in sizes.OrderByDescending(p => p.Value).Take(8))
            {
                Debug.WriteLine($"{LOG_PREFIX}   {pair.Value,14:N1}  ({pair.Value / median,7:0.0}×)  {pair.Key}");
            }

            foreach (KeyValuePair<string, double> pair in sizes.OrderByDescending(p => p.Value))
            {
                double ratio = pair.Value / median;
                if (ratio < OVERSIZE_FACTOR) continue;

                pre.OversizedBlocks.Add(pair.Key);
                pre.OversizedLabels.Add(
                    $"{pair.Key}: {pair.Value:N0} units ({ratio:0.#}× the median of {median:N0})");
            }
        }

        /// <summary>
        /// Gộp MỌI cảnh báo vào một hộp thoại duy nhất rồi hỏi một lần.
        /// Bật hai ba hộp liên tiếp cho cùng một cú bấm nút là quấy rầy.
        /// Không có gì đáng cảnh báo thì không hỏi, vẽ luôn.
        /// </summary>
        private static bool ConfirmInsert(int total, InsertPreflight pre, out bool excludeOversized)
        {
            excludeOversized = false;

            var warnings = new List<string>();

            if (pre.MissingPartId > 0)
            {
                warnings.Add($"• {pre.MissingPartId} fitting(s) have no Part Complete ID.\n" +
                             "  The table groups rows by Part ID, so these will fall back to File Name.");
            }

            if (pre.MissingDefinition.Count > 0)
            {
                warnings.Add($"• {pre.MissingDefinition.Count} fitting(s) will NOT be drawn — the drawing " +
                             "no longer holds their block definition (usually after a PURGE):\n     - " +
                             Bullets(pre.MissingDefinition));
            }

            if (pre.OversizedLabels.Count > 0)
            {
                warnings.Add($"• {pre.OversizedLabels.Count} view(s) are OVERSIZED versus the rest:\n     - " +
                             Bullets(pre.OversizedLabels) +
                             "\n  They stretch the whole table — some rows huge, others tiny.");
            }

            if (warnings.Count == 0) return true;

            // Có view quá khổ ⇒ hỏi 3 lựa chọn, vì "bỏ chúng ra" thường là điều user muốn.
            if (pre.OversizedLabels.Count > 0)
            {
                MessageBoxResult answer = MessageBox.Show(
                    $"About to draw a table for {total} fitting(s). Please note:\n\n" +
                    string.Join("\n\n", warnings) + "\n\n" +
                    "[Yes]    Leave the oversized views out and draw (recommended)\n" +
                    "[No]     Draw everything, accept a stretched table\n" +
                    "[Cancel] Do not draw anything",
                    "Pre-flight check",
                    MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);

                excludeOversized = answer == MessageBoxResult.Yes;
                return answer != MessageBoxResult.Cancel;
            }

            return MessageBox.Show(
                $"About to draw a table for {total} fitting(s). Please note:\n\n" +
                string.Join("\n\n", warnings) + "\n\nContinue?",
                "Pre-flight check",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }

        /// <summary>Danh sách gạch đầu dòng, cắt ở 10 để hộp thoại không cao quá màn hình.</summary>
        private static string Bullets(List<string> names)
        {
            string text = string.Join("\n     - ", names.Take(10));
            int rest = names.Count - Math.Min(10, names.Count);
            return rest > 0 ? text + $"\n     … and {rest} more" : text;
        }

        /// <summary>
        /// Chia fitting thành các bảng theo nhóm BOM — Hull một bảng, Panel một bảng.
        /// Fitting chưa phân loại gom thành bảng thứ ba thay vì lặng lẽ biến mất.
        /// </summary>
        private static List<FittingInsertBatch> BuildBatches(List<FittingGroup> rows,
            HashSet<string> excludeBlocks)
        {
            var batches = new List<FittingInsertBatch>();

            // Thứ tự cố định Hull → Panel → chưa phân loại, không phụ thuộc thứ tự dòng trên grid.
            var order = new[] { FittingBomType.Hull, FittingBomType.Equipment, "" };

            foreach (string kind in order)
            {
                List<FittingGroup> part = rows
                    .Where(g => FittingBomType.Normalize(g.BomType) == kind)
                    .ToList();
                if (part.Count == 0) continue;

                List<CatalogItem> items = BuildInsertItems(part, excludeBlocks, out _);
                if (items.Count == 0) continue;

                batches.Add(new FittingInsertBatch { Items = items, Title = TitleFor(kind) });
            }

            return batches;
        }

        /// <summary>
        /// Một batch RIÊNG cho MỖI fitting đang chọn — mỗi batch chỉ chứa view của đúng một
        /// fitting, không gom theo nhóm BOM như <see cref="BuildBatches"/> (không cần, vì không vẽ
        /// bảng nên không có khái niệm "tiêu đề bảng theo nhóm" ở đây).
        /// </summary>
        private static List<FittingInsertBatch> BuildClusterBatches(List<FittingGroup> rows,
            HashSet<string> excludeBlocks)
        {
            var batches = new List<FittingInsertBatch>();

            foreach (FittingGroup g in rows)
            {
                if (g == null) continue;

                List<CatalogItem> items = BuildInsertItems(
                    new List<FittingGroup> { g }, excludeBlocks, out _);
                if (items.Count == 0) continue;

                batches.Add(new FittingInsertBatch
                {
                    Items = items,
                    Title = g.FileName ?? g.PartCompleteId ?? g.FittingGuid ?? "",
                    Mode = FittingInsertMode.Cluster
                });
            }

            return batches;
        }

        /// <summary>Tiêu đề khớp với bảng có sẵn trên bản vẽ.</summary>
        private static string TitleFor(string normalizedBomType)
        {
            if (normalizedBomType == FittingBomType.Hull) return "FITTING IN HULL";
            if (normalizedBomType == FittingBomType.Equipment) return "FITTING IN PANEL";
            return "FITTING TABLE";
        }

        /// <summary>
        /// Chuyển fitting sang <see cref="CatalogItem"/> cho <c>InsertFittingTable</c> — mỗi VIEW
        /// BLOCK là một item, hàm kia tự gom lại thành hàng theo <c>PartNumber</c>.
        ///
        /// <paramref name="missingPartId"/> đếm số fitting phải dùng File Name thay Part ID.
        /// </summary>
        private static List<CatalogItem> BuildInsertItems(List<FittingGroup> groups, out int missingPartId)
            => BuildInsertItems(groups, null, out missingPartId);

        /// <param name="excludeBlocks">Tên block cần loại (view quá khổ user chọn bỏ). Null = giữ hết.</param>
        private static List<CatalogItem> BuildInsertItems(List<FittingGroup> groups,
            HashSet<string> excludeBlocks, out int missingPartId)
        {
            missingPartId = 0;
            var items = new List<CatalogItem>();

            foreach (FittingGroup g in groups)
            {
                if (g?.Views == null || g.Views.Count == 0) continue;

                // Hàm kia LOẠI item có PartNumber rỗng. Thay vì để fitting biến mất khỏi bảng
                // không lời giải thích, lấy File Name làm khoá gom — vẫn duy nhất theo fitting.
                string partNumber = g.PartCompleteId;
                if (string.IsNullOrWhiteSpace(partNumber))
                {
                    partNumber = g.FileName;
                    missingPartId++;
                }
                if (string.IsNullOrWhiteSpace(partNumber)) continue; // không có gì để gom ⇒ bỏ

                foreach (FittingRecord v in g.Views)
                {
                    if (string.IsNullOrWhiteSpace(v?.BlockName)) continue;
                    if (excludeBlocks != null && excludeBlocks.Contains(v.BlockName)) continue;

                    items.Add(new CatalogItem
                    {
                        EntityType = "Block",        // bắt buộc — hàm kia lọc theo trường này
                        BlockName = v.BlockName,
                        PartNumber = partNumber,
                        FittingGuid = g.FittingGuid,
                        BlockGuid = v.BlockGuid,
                        Title = g.Name ?? "",
                        Description = g.Description ?? "",
                        Mass = g.Mass ?? "",
                        Material = g.Material ?? "",
                        Designer = g.Designer ?? "",
                        Revision = g.Revision ?? "",
                        UoM = string.IsNullOrEmpty(g.UoM) ? "pcs" : g.UoM,
                        BomType = g.BomType ?? "",
                        ProjectPosNum = g.Position ?? ""
                    });
                }
            }

            return items;
        }

        #endregion

        #region Copy / Export

        /// <summary>Chép cả bảng đang hiển thị vào clipboard, dạng TAB để dán thẳng vào Excel.</summary>
        private void MnuCopyTable_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                List<FittingGroup> rows = CurrentFilteredGroups();
                if (rows.Count == 0) { SetStatus("The table is empty — nothing to copy."); return; }

                Clipboard.SetText(_exportService.BuildDelimitedText(rows, '\t'));
                SetStatus($"Copied {rows.Count} row(s) to the clipboard.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI copy table: {ex.Message}");
                MessageBox.Show(FittingErrorText.Describe(ex), "Copy failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Xuất bảng ra CSV đặt CẠNH FILE BẢN VẼ, rồi hỏi có mở không.
        ///
        /// Bản vẽ chưa lưu lần nào thì không có thư mục để đặt file — phải chặn và bảo user lưu
        /// trước, chứ không âm thầm ghi vào thư mục làm việc của AutoCAD (user sẽ không tìm thấy).
        /// </summary>
        private void MnuExportCsv_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }

                List<FittingGroup> rows = CurrentFilteredGroups();
                if (rows.Count == 0) { SetStatus("The table is empty — nothing to export."); return; }

                string dwgPath = doc.Database.Filename;
                if (string.IsNullOrWhiteSpace(dwgPath) || !Path.IsPathRooted(dwgPath))
                {
                    MessageBox.Show(
                        "This drawing has never been saved, so there is no folder for the CSV file.\n\n" +
                        "Save the drawing (SAVEAS) and export again.",
                        "Drawing not saved", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                string csvPath = _exportService.ExportCsv(
                    rows,
                    Path.GetDirectoryName(dwgPath),
                    Path.GetFileNameWithoutExtension(dwgPath));

                SetStatus($"Exported {rows.Count} row(s) to {Path.GetFileName(csvPath)}.");

                if (MessageBox.Show(
                        $"Exported {rows.Count} row(s) to:\n\n{csvPath}\n\nOpen the file now?",
                        "Export complete", MessageBoxButton.YesNo, MessageBoxImage.Information)
                    == MessageBoxResult.Yes)
                {
                    OpenFile(csvPath);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI export CSV: {ex.Message}");
                MessageBox.Show(FittingErrorText.Describe(ex), "CSV export failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Mở file bằng ứng dụng mặc định. Mở hỏng KHÔNG được coi là export hỏng — file đã ghi
        /// xong rồi, nên chỉ báo status chứ không bật hộp thoại lỗi.
        /// </summary>
        private void OpenFile(string path)
        {
            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} Không mở được '{path}': {ex.Message}");
                SetStatus("File exported but could not be opened — " + FittingErrorText.DescribeShort(ex));
            }
        }

        #endregion

        #region Zoom & highlight

        /// <summary>
        /// Zoom tới fitting của dòng chứa nút vừa bấm. Lấy fitting từ DataContext của nút chứ KHÔNG
        /// dùng SelectedItem — user bấm icon ở dòng chưa được chọn thì vẫn phải đúng dòng đó.
        /// </summary>
        private void BtnZoomToFitting_Click(object sender, RoutedEventArgs e)
            => ZoomTo((sender as FrameworkElement)?.DataContext as FittingGroup);

        private void ZoomTo(FittingGroup group)
        {
            if (group == null) return;

            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null)
                {
                    SetStatus("No drawing is open.");
                    return;
                }

                // Bấm lại cùng một dòng ⇒ sang vị trí kế tiếp. Cần thiết vì một view block thường
                // được chèn ở nhiều nơi (trong Fitting Table và ngoài bản vẽ); không có bước này
                // thì user chỉ tới được đúng một chỗ.
                string key = group.FittingGuid ?? group.BlockName ?? "";
                ZoomCursor.TryGetValue(key, out int cursor);

                FittingLocateResult res = _locatorService.ZoomAndHighlight(doc, group, cursor);
                SetStatus(res.Message);

                ZoomCursor[key] = res.Located ? res.ZoomedIndex + 1 : 0;

                // Trả focus về bản vẽ để user thấy ngay kết quả zoom (CLAUDE.md §9).
                if (res.Located) Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Zoom: {ex.Message}");
                MessageBox.Show(FittingErrorText.Describe(ex), "Zoom failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion

        #region Bộ lọc + hiển thị

        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            PublishAddTarget();
            ApplyFilter();
            UpdateFilterStatus();
        }

        /// <summary>
        /// Báo cho lệnh Add biết fitting mới thuộc nhóm nào — checkbox vừa lọc bảng vừa chọn nhóm
        /// đích. Tick đúng một ô ⇒ nhóm đó; tick cả hai hoặc bỏ tick cả hai ⇒ rỗng (chưa xác định)
        /// và lệnh Add sẽ tự hỏi user.
        /// </summary>
        private void PublishAddTarget()
        {
            bool hull = ChkFilterHull?.IsChecked == true;
            bool panel = ChkFilterPanel?.IsChecked == true;

            FittingAddTarget.Set(hull ^ panel
                ? (hull ? FittingBomType.Hull : FittingBomType.Equipment)
                : "");
        }

        /// <summary>
        /// Lọc theo BomType. Tick cả hai (hoặc bỏ tick cả hai) = show all — bỏ tick hết mà giấu
        /// sạch bảng thì user tưởng mất dữ liệu, nên chọn hiển thị tất cả cho an toàn.
        /// </summary>
        private void ApplyFilter()
        {
            if (GridFittings == null) return;

            List<FittingGroup> view = CurrentFilteredGroups();

            // Gán lại màu TRƯỚC khi bind — FittingGroup không phải INotifyPropertyChanged nên đổi
            // sau khi bind sẽ không cập nhật giao diện.
            foreach (FittingGroup g in view)
            {
                g.PositionHighlight =
                    g.FittingGuid != null && LastHighlight.TryGetValue(g.FittingGuid, out PositionChangeKind k)
                        ? k
                        : PositionChangeKind.None;

                // Dấu ● vàng: fitting có BẤT KỲ view block nào vừa bị add lại.
                g.IsReAdded = g.Views != null
                              && g.Views.Any(v => FittingReAddMarker.IsMarked(v.BlockGuid));

                // Nền đỏ nhạt: bảng đã vẽ đang lệch ở dòng này.
                g.TableDiffers = _tableDiffKeys.Count > 0 && MatchesDiffKey(g);
            }

            // Đẩy dòng vừa bị Bumped (renumber gần nhất) xuống CUỐI GRID để user rà soát ngay,
            // thay vì chúng nằm lẫn giữa bảng theo đúng thứ tự Position tăng dần như bình thường.
            //
            // CHỈ đổi thứ tự HIỂN THỊ trên palette — KHÔNG sửa `view` bằng cách gọi lại
            // CurrentFilteredGroups() với logic khác, vì hàm đó còn được dùng để build danh sách
            // Insert ra bảng CAD (BuildInsertItems); bảng vẽ ra vẫn phải đúng thứ tự Position tăng
            // dần như một tài liệu xuất bình thường. OrderBy của LINQ ỔN ĐỊNH nên các dòng cùng
            // hạng (0 hoặc 1) giữ nguyên thứ tự Position đã có từ CurrentFilteredGroups().
            if (view.Any(g => g.PositionHighlight == PositionChangeKind.Bumped))
            {
                view = view.OrderBy(g => g.PositionHighlight == PositionChangeKind.Bumped ? 1 : 0).ToList();
            }

            GridFittings.ItemsSource = view;
        }

        /// <summary>
        /// Danh sách fitting đang hiển thị theo bộ lọc hiện tại, SẮP XẾP THEO POSITION TĂNG DẦN.
        ///
        /// Sắp xếp ở đây (chứ không chỉ sau khi đánh số) để thứ tự luôn nhất quán: đánh số xong
        /// bảng tự về đúng trật tự, và lần scan sau vẫn giữ nguyên trật tự đó.
        /// </summary>
        private List<FittingGroup> CurrentFilteredGroups()
        {
            bool hull = ChkFilterHull?.IsChecked == true;
            bool panel = ChkFilterPanel?.IsChecked == true;

            // Tick = hiện, bỏ tick = ẩn. Bỏ tick CẢ HAI ⇒ bảng trống (không phải "hiện tất cả"
            // như bản trước — bỏ tick mà vẫn thấy đủ thì checkbox coi như không có tác dụng).
            //
            // So khớp qua FittingBomType chứ KHÔNG so chuỗi trực tiếp: dữ liệu cũ có bản ghi mang
            // "PANEL" thay vì "EQUIPMENT", so thẳng chuỗi là chúng rơi khỏi bộ lọc.
            IEnumerable<FittingGroup> view;
            if (hull && panel)
            {
                // Tick cả hai = xem tất cả, KỂ CẢ fitting chưa phân loại (BomType rỗng). Đây là
                // trạng thái duy nhất nhìn thấy chúng — không có thì chúng vô hình vĩnh viễn và
                // user không bao giờ biết để Re-assign.
                view = _allGroups;
            }
            else if (hull)
            {
                view = _allGroups.Where(g => FittingBomType.Matches(g.BomType, FittingBomType.Hull));
            }
            else if (panel)
            {
                view = _allGroups.Where(g => FittingBomType.Matches(g.BomType, FittingBomType.Equipment));
            }
            else
            {
                view = Enumerable.Empty<FittingGroup>();
            }

            List<Regex> terms = BuildSearchTerms();
            if (terms != null) view = view.Where(g => MatchesAllTerms(g, terms));

            // So sánh theo SỐ chứ không theo chuỗi — sắp chuỗi thì "10" đứng trước "9".
            // Fitting chưa có Position dồn xuống cuối (int.MaxValue): chúng là việc còn phải làm,
            // để lẫn giữa các dòng đã đánh số thì rất khó rà.
            return view
                .OrderBy(PositionSortKey)
                .ThenBy(g => g.FileName ?? "", StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        #region Tìm kiếm

        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            ApplyFilter();
            UpdateFilterStatus();
        }

        private void BtnClearSearch_Click(object sender, RoutedEventArgs e)
        {
            if (TxtSearch != null) TxtSearch.Text = ""; // TextChanged sẽ tự nạp lại bảng
        }

        /// <summary>
        /// Tách từ khoá thành các mẫu khớp. Trả null nếu ô tìm kiếm rỗng (= không lọc).
        ///
        /// Nhiều từ cách nhau bởi dấu cách ⇒ phải khớp TẤT CẢ (AND). Gõ "CAS-001* eye" nghĩa là
        /// "file bắt đầu bằng CAS-001 VÀ có chữ eye ở đâu đó".
        /// </summary>
        private List<Regex> BuildSearchTerms()
        {
            string text = TxtSearch?.Text?.Trim() ?? "";
            if (text.Length == 0) return null;

            return text
                .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(BuildTermRegex)
                .ToList();
        }

        /// <summary>
        /// Đổi một từ khoá thành Regex.
        ///
        /// Có <c>*</c> hoặc <c>?</c> ⇒ khớp CẢ Ô (neo đầu-cuối): "CAS-0012*" chỉ ăn ô bắt đầu bằng
        /// CAS-0012. Không có ký tự đại diện ⇒ tìm CHUỖI CON: gõ "stopper" ăn cả "Semi-Auto Stopper".
        ///
        /// Hai kiểu khác nhau là cố ý — người gõ ký tự đại diện đang mô tả cả ô, người gõ chữ trơn
        /// chỉ muốn tìm nhanh. Bắt họ gõ "*stopper*" cho mọi lần tìm là thừa.
        /// </summary>
        private static Regex BuildTermRegex(string term)
        {
            bool hasWildcard = term.IndexOf('*') >= 0 || term.IndexOf('?') >= 0;

            // Escape TRƯỚC rồi mới mở lại * và ? — nếu không, ký tự regex trong từ khoá (dấu chấm,
            // ngoặc, dấu +) sẽ được diễn giải thành cú pháp và cho kết quả sai.
            string core = Regex.Escape(term).Replace("\\*", ".*").Replace("\\?", ".");
            string pattern = hasWildcard ? "^" + core + "$" : core;

            return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        /// <summary>Mỗi từ khoá phải khớp ÍT NHẤT MỘT trong ba cột tìm được.</summary>
        private static bool MatchesAllTerms(FittingGroup g, List<Regex> terms)
        {
            foreach (Regex re in terms)
            {
                // FittingGuid vào cuối: dán GUID lấy từ tab Properties (mục "2. FITTING TABLE —
                // cell source" khi Select Object một ô trong bảng đã vẽ) là nhảy thẳng tới đúng
                // dòng — cách để "truy vấn" ngược từ bảng CAD về grid.
                bool hit = re.IsMatch(g.FileName ?? "")
                           || re.IsMatch(g.PartCompleteId ?? "")
                           || re.IsMatch(g.Name ?? "")
                           || re.IsMatch(g.FittingGuid ?? "");
                if (!hit) return false;
            }
            return true;
        }

        /// <summary>True khi bảng đang bị thu hẹp bởi bộ lọc nhóm hoặc ô tìm kiếm.</summary>
        private bool IsNarrowing()
        {
            bool bothTicked = ChkFilterHull?.IsChecked == true && ChkFilterPanel?.IsChecked == true;
            return !bothTicked || !string.IsNullOrWhiteSpace(TxtSearch?.Text);
        }

        /// <summary>
        /// Báo số dòng đang hiện / tổng số. Cần thiết vì cả bộ lọc lẫn tìm kiếm đều có thể làm
        /// bảng trống trơn — không nói rõ thì user tưởng dữ liệu bay mất.
        /// </summary>
        private void UpdateFilterStatus()
        {
            if (_allGroups.Count == 0) return; // chưa scan — giữ nguyên thông báo của lần scan

            bool hull = ChkFilterHull?.IsChecked == true;
            bool panel = ChkFilterPanel?.IsChecked == true;

            if (!hull && !panel)
            {
                SetStatus("No group ticked — the table is hidden. Tick Hull or Panel to see fittings.");
                return;
            }

            int shown = CurrentFilteredGroups().Count;
            bool searching = !string.IsNullOrWhiteSpace(TxtSearch?.Text);

            if (shown == 0)
            {
                SetStatus(searching
                    ? $"No fitting matches \"{TxtSearch.Text.Trim()}\"."
                    : "No fitting belongs to the ticked group(s).");
                return;
            }

            SetStatus(shown == _allGroups.Count
                ? $"{shown} fitting(s)."
                : $"{shown} / {_allGroups.Count} fitting(s) (filtered).");
        }

        #endregion

        /// <summary>Khoá sắp xếp theo Position; fitting chưa có số hoặc số hỏng xếp cuối bảng.</summary>
        private static int PositionSortKey(FittingGroup g)
        {
            return int.TryParse((g?.Position ?? "").Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out int n)
                ? n
                : int.MaxValue;
        }

        /// <summary>
        /// Bấm chuột phải lên dòng CHƯA được chọn thì chọn dòng đó trước khi mở menu — mặc định
        /// WPF DataGrid không đổi vùng chọn khi bấm phải, dẫn tới menu thao tác lên dòng khác với
        /// dòng user vừa bấm.
        ///
        /// Dòng ĐANG nằm trong vùng chọn thì giữ nguyên cả vùng — nếu không, chọn nhiều dòng rồi
        /// bấm phải sẽ rơi mất vùng chọn, đúng thao tác mà chức năng Set Position cần nhất.
        /// </summary>
        private void GridFittings_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            DependencyObject node = e.OriginalSource as DependencyObject;
            while (node != null && !(node is DataGridRow)) node = VisualTreeHelper.GetParent(node);

            if (node is DataGridRow row && !row.IsSelected)
            {
                GridFittings.SelectedItems.Clear();
                row.IsSelected = true;
            }

            UpdateContextMenuState();
        }

        /// <summary>
        /// ESC bỏ chọn toàn bộ dòng đang chọn — không có phím tắt nào khác làm việc này (bấm ra
        /// ngoài vùng dòng không ăn thua vì DataGrid không có khoảng trống dưới hàng cuối; Ctrl+Click
        /// từng dòng để bỏ chọn từng cái một là quá bất tiện khi lỡ chọn nhầm).
        ///
        /// Quan trọng cho Insert: "không chọn dòng nào" = vẽ cả bảng theo bộ lọc; còn chọn nhầm 1
        /// dòng thì Insert chỉ vẽ đúng dòng đó dưới dạng cụm rời — user cần cách thoát chắc chắn.
        /// </summary>
        private void GridFittings_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;
            if (GridFittings.SelectedItems.Count == 0) return;

            GridFittings.SelectedItems.Clear();
            GridFittings.SelectedIndex = -1;
            e.Handled = true;
        }

        /// <summary>
        /// "Set Position…" bị XÁM khi đang tick CẢ HAI nhóm BOM cùng lúc (user chốt).
        ///
        /// Đánh số xuyên hai nhóm về mặt kỹ thuật vẫn làm được (PlanSequentialAcrossGroups), nhưng
        /// khi cả hai bộ lọc đang bật thì rất dễ vô tình bôi đen lẫn lộn Hull/Panel mà không để ý —
        /// chặn tại đây buộc user lọc riêng MỘT nhóm trước khi đánh số, tránh nhầm lẫn phạm vi.
        /// </summary>
        private void UpdateContextMenuState()
        {
            bool bothTicked = ChkFilterHull?.IsChecked == true && ChkFilterPanel?.IsChecked == true;
            if (MnuSetPosition != null) MnuSetPosition.IsEnabled = !bothTicked;
        }

        private void GridFittings_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var g = GridFittings.SelectedItem as FittingGroup;

            TxtPropType.Text        = g == null ? "" : "Block";
            TxtPropSource.Text      = g?.Source ?? "";
            TxtPropFileName.Text    = g?.FileName ?? "";
            TxtPropPartId.Text      = g?.PartCompleteId ?? "";
            TxtPropName.Text        = g?.Name ?? "";
            TxtPropDescription.Text = g?.Description ?? "";
            TxtPropPos.Text         = g?.Position ?? "";
            TxtPropUoM.Text         = g?.UoM ?? "";
            TxtPropMass.Text        = g == null ? "" : (string.IsNullOrWhiteSpace(g.Mass) ? "0" : g.Mass) + " kg";
            TxtPropDesigner.Text    = g?.Designer ?? "";
            TxtPropCreated.Text     = g == null ? "" : FormatCreatedDate(g.CreatedDate);
            TxtPropMaterial.Text    = g?.Material ?? "";
            TxtPropRevision.Text    = g?.Revision ?? "";
            TxtPropBlockName.Text   = g?.BlockName ?? "";
            TxtPropViews.Text       = g == null ? "" : $"{g.ViewCount} ({g.ViewTypeSummary})";
        }

        /// <summary>ISO 8601 → "yyyy-MM-dd HH:mm", cùng định dạng với mọi nơi khác trong app (Fitting
        /// Table, Properties tab...). Giữ chuỗi gốc nếu không parse được.</summary>
        private static string FormatCreatedDate(string iso)
        {
            if (string.IsNullOrWhiteSpace(iso)) return "";
            return DateTime.TryParse(iso, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out DateTime d)
                ? d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                : iso;
        }

        private void SetStatus(string text)
        {
            if (TxtStatus != null) TxtStatus.Text = text;
        }

        #endregion

        #region Fitting Database

        private void BtnFittingDatabase_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Phase 10 sẽ rút gọn cửa sổ này thành viewer read-only.
                FittingTableWindow.ShowOrActivate(_serviceImpl, _serviceImpl);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI mở Fitting Database: {ex.Message}");
                MessageBox.Show(FittingErrorText.Describe(ex), "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion

        #region Stub — sẽ triển khai ở phase sau

        private void BtnAdd_Click(object sender, RoutedEventArgs e)
        {
            // Nút Add chỉ mở menu; hành động thật nằm ở từng MenuItem.
            if (sender is Button btn && btn.ContextMenu != null)
            {
                btn.ContextMenu.PlacementTarget = btn;
                btn.ContextMenu.IsOpen = true;
            }
        }

        /// <summary>
        /// Add from CAD — chạy qua lệnh thay vì gọi thẳng, vì việc pick cần đúng command context
        /// của AutoCAD (event handler WPF nằm ngoài ngữ cảnh đó, dễ vướng document lock).
        /// </summary>
        private void MnuAddFromCad_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("No drawing is open."); return; }

                Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
                doc.SendStringToExecute("MCG_AddFittingFromCad ", true, false, true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Add from CAD: {ex.Message}");
                MessageBox.Show(FittingErrorText.Describe(ex), "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void MnuAddFromInventor_Click(object sender, RoutedEventArgs e) => NotImplementedYet("Add from Inventor", 7);
        private void MnuImportFromDrawing_Click(object sender, RoutedEventArgs e) => NotImplementedYet("Import From Drawing", 7);

        /// <summary>
        /// Báo rõ chức năng chưa làm và thuộc phase nào — thà nói thật còn hơn để nút bấm không
        /// phản hồi khiến user tưởng hỏng.
        /// </summary>
        private static void NotImplementedYet(string feature, int phase)
        {
            MessageBox.Show($"\"{feature}\" is not implemented yet (planned for Phase {phase}).",
                "Not available yet", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        #endregion
    }
}
