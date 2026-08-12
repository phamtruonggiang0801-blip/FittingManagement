using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Autodesk.AutoCAD.ApplicationServices;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement.Position;
using MCG_FittingManagement.Services.FittingManagement.Scan;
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
        private readonly FittingManagementService _serviceImpl;

        /// <summary>Toàn bộ fitting của lần scan gần nhất — nguồn để lọc, KHÔNG bị bộ lọc làm mất.</summary>
        private List<FittingGroup> _allGroups = new List<FittingGroup>();

        /// <summary>
        /// Màu của lần gán Position gần nhất, theo FittingGuid. Phải giữ ngoài <see cref="_allGroups"/>
        /// vì mỗi lần scan lại sinh ra đối tượng FittingGroup MỚI — không lưu riêng thì màu biến mất
        /// ngay sau khi ghi xong (ghi xong là notifier bắn ⇒ nạp lại).
        /// </summary>
        private readonly Dictionary<string, PositionChangeKind> _lastHighlight =
            new Dictionary<string, PositionChangeKind>(StringComparer.Ordinal);

        /// <summary>Chặn đệ quy khi thao tác Position tự kích hoạt nạp lại qua notifier.</summary>
        private bool _applyingPosition;

        #endregion

        #region Constructor

        public FittingManagerView()
        {
            InitializeComponent();
            _scanService = new FittingScanService();
            _locatorService = new FittingLocatorService();
            _positionService = new FittingPositionService();
            _serviceImpl = new FittingManagementService();

            // Binding 2 chiều: bất kỳ nơi nào ghi dữ liệu (tab này, Fitting Database, import...)
            // đều đi qua FittingCatalogStore và bắn sự kiện — tab tự nạp lại, không cần biết ai sửa.
            FittingDataChangedNotifier.Changed += OnFittingDataChanged;
            Unloaded += OnViewUnloaded;

            // Khôi phục kết quả scan của phiên trước (nếu có) để mở lại tab không phải scan lại.
            if (FittingScanCache.Current != null)
            {
                _allGroups = FittingScanCache.Current.Groups ?? new List<FittingGroup>();
                ApplyFilter();
                SetStatus($"{_allGroups.Count} fitting (từ lần scan lúc {FittingScanCache.Current.ScannedAt:HH:mm}).");
            }
        }

        /// <summary>
        /// HUỶ đăng ký sự kiện static — nếu quên, event giữ tham chiếu tới View đã chết gây rò rỉ
        /// bộ nhớ và gọi vào control đã dispose.
        /// </summary>
        private void OnViewUnloaded(object sender, RoutedEventArgs e)
        {
            FittingDataChangedNotifier.Changed -= OnFittingDataChanged;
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
            FittingScanCache.Invalidate();
            ReloadFromDrawing(silent: true);
        }

        #endregion

        #region Scan

        private void BtnScanFittingTable_Click(object sender, RoutedEventArgs e)
            => ReloadFromDrawing(silent: false);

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
                    SetStatus("Không có bản vẽ nào đang mở.");
                    return;
                }

                FittingScanResult result = _scanService.ScanActiveDocument();
                FittingScanCache.Set(doc.Name, result);

                _allGroups = result.Groups ?? new List<FittingGroup>();
                ApplyFilter();

                string extra = result.ReconciledCount > 0
                    ? $" (+{result.ReconciledCount} block từ bản vẽ khác)"
                    : "";
                SetStatus(_allGroups.Count == 0
                    ? "Bản vẽ chưa có fitting nào."
                    : $"{_allGroups.Count} fitting / {result.Records.Count} view block{extra}.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Scan: {ex.Message}");
                if (silent) SetStatus($"Không nạp lại được: {ex.Message}");
                else MessageBox.Show(ex.Message, "Lỗi khi scan", MessageBoxButton.OK, MessageBoxImage.Error);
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
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("Không có bản vẽ nào đang mở."); return; }

                List<FittingGroup> displayed = GridFittings.ItemsSource as List<FittingGroup>
                                               ?? new List<FittingGroup>();
                var selectedSet = new HashSet<FittingGroup>(GridFittings.SelectedItems.OfType<FittingGroup>());

                List<FittingGroup> ordered = displayed.Where(selectedSet.Contains).ToList();
                int idx = ordered.IndexOf(edited);
                List<FittingGroup> target = idx >= 0
                    ? ordered.Skip(idx).ToList()
                    : new List<FittingGroup> { edited };

                PositionPlan plan = _positionService.PlanSequential(target, _allGroups, typed, false);

                if (!plan.IsValid)
                {
                    SetStatus(plan.Error);
                    ReloadFromDrawing(silent: true); // khôi phục giá trị thật từ bản vẽ
                    return;
                }

                if (plan.HasConflict)
                {
                    string dup = string.Join(", ", plan.ConflictPositions);
                    MessageBoxResult answer = MessageBox.Show(
                        $"Đã có fitting khác đang dùng Position: {dup}.\n\n" +
                        "Đánh lại số cho các fitting bị trùng đó?\n" +
                        "(Nhóm bạn chọn giữ số mới — tô xanh; các dòng bị trùng được đẩy số tiếp theo — tô đỏ.)",
                        "Trùng Position", MessageBoxButton.YesNo, MessageBoxImage.Question);

                    if (answer != MessageBoxResult.Yes)
                    {
                        SetStatus("Đã huỷ — Position giữ nguyên.");
                        ReloadFromDrawing(silent: true);
                        return;
                    }

                    plan = _positionService.PlanSequential(target, _allGroups, typed, true);
                    if (!plan.IsValid) { SetStatus(plan.Error); ReloadFromDrawing(silent: true); return; }
                }

                CommitPlan(doc, plan);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI gán Position: {ex.Message}");
                MessageBox.Show(ex.Message, "Lỗi khi gán Position", MessageBoxButton.OK, MessageBoxImage.Error);
                ReloadFromDrawing(silent: true);
            }
        }

        private void BtnAutoNumber_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { SetStatus("Không có bản vẽ nào đang mở."); return; }

                List<FittingGroup> displayed = CurrentFilteredGroups();
                if (displayed.Count == 0) { SetStatus("Không có fitting nào để đánh số."); return; }

                if (MessageBox.Show(
                        $"Đánh lại Position từ 01 cho {displayed.Count} fitting đang hiển thị?\n\n" +
                        "Số Position hiện có sẽ bị GHI ĐÈ.",
                        "Auto Number", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;

                PositionPlan plan = _positionService.PlanAutoNumber(displayed, 1, 2, onlyEmpty: false);
                if (!plan.IsValid) { SetStatus(plan.Error); return; }

                CommitPlan(doc, plan);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Auto Number: {ex.Message}");
                MessageBox.Show(ex.Message, "Lỗi khi đánh số", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Khi bộ lọc chuyển sang RIÊNG "Fittings In Equipment", tự đánh số từ 01 (spec mục 4.2).
        ///
        /// CHỈ điền fitting CHƯA có Position — ghi đè số user đã gán chỉ vì một cú tick checkbox là
        /// mất dữ liệu ngoài ý muốn. Muốn đánh lại toàn bộ thì dùng nút Auto Number (có xác nhận).
        /// </summary>
        private void AutoNumberEquipmentIfNeeded()
        {
            bool equipmentOnly = ChkFilterEquipment?.IsChecked == true && ChkFilterHull?.IsChecked != true;
            if (!equipmentOnly || _applyingPosition) return;

            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return;

                List<FittingGroup> displayed = CurrentFilteredGroups();
                if (displayed.Count == 0) return;

                PositionPlan plan = _positionService.PlanAutoNumber(displayed, 1, 2, onlyEmpty: true);
                if (!plan.IsValid || plan.Changes.Count == 0) return; // đã đủ số ⇒ không làm gì

                CommitPlan(doc, plan);
                SetStatus($"Đã tự đánh Position cho {plan.Changes.Count} fitting Equipment chưa có số.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI auto number Equipment: {ex.Message}");
                SetStatus($"Không đánh số tự động được: {ex.Message}");
            }
        }

        /// <summary>Ghi kế hoạch xuống bản vẽ, giữ lại màu để hiển thị sau khi nạp lại.</summary>
        private void CommitPlan(Document doc, PositionPlan plan)
        {
            // Lưu màu TRƯỚC khi Apply: Apply bắn notifier ngay trong lúc chạy ⇒ nạp lại xảy ra
            // TRƯỚC khi Apply trả về, lúc đó ApplyFilter đã cần tới _lastHighlight rồi.
            _lastHighlight.Clear();
            foreach (PositionChange c in plan.Changes)
            {
                if (c.Group?.FittingGuid != null) _lastHighlight[c.Group.FittingGuid] = c.Kind;
            }

            _applyingPosition = true;
            try
            {
                int updated = _positionService.Apply(doc.Database, plan);

                int bumped = plan.Changes.Count(c => c.Kind == PositionChangeKind.Bumped);
                SetStatus(bumped > 0
                    ? $"Đã gán Position cho {updated} fitting — {bumped} dòng bị đẩy số do trùng (tô đỏ)."
                    : $"Đã gán Position cho {updated} fitting.");
            }
            finally
            {
                _applyingPosition = false;
            }

            // Apply có thể đã kích hoạt nạp lại qua notifier; gọi lại cho chắc để màu và số
            // hiển thị đúng kể cả khi notifier không chạy.
            ReloadFromDrawing(silent: true);
        }

        #endregion

        #region Zoom & highlight

        /// <summary>
        /// Zoom tới fitting của dòng chứa nút vừa bấm. Lấy fitting từ DataContext của nút chứ KHÔNG
        /// dùng SelectedItem — user bấm icon ở dòng chưa được chọn thì vẫn phải đúng dòng đó.
        /// </summary>
        private void BtnZoomToFitting_Click(object sender, RoutedEventArgs e)
        {
            var group = (sender as FrameworkElement)?.DataContext as FittingGroup;
            if (group == null) return;

            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null)
                {
                    SetStatus("Không có bản vẽ nào đang mở.");
                    return;
                }

                FittingLocateResult res = _locatorService.ZoomAndHighlight(doc, group);
                SetStatus(res.Message);

                // Trả focus về bản vẽ để user thấy ngay kết quả zoom (CLAUDE.md §9).
                if (res.Located) Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Zoom: {ex.Message}");
                MessageBox.Show(ex.Message, "Lỗi khi zoom", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion

        #region Bộ lọc + hiển thị

        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            ApplyFilter();
            AutoNumberEquipmentIfNeeded();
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
                    g.FittingGuid != null && _lastHighlight.TryGetValue(g.FittingGuid, out PositionChangeKind k)
                        ? k
                        : PositionChangeKind.None;
            }

            GridFittings.ItemsSource = view;
        }

        /// <summary>Danh sách fitting đang hiển thị theo bộ lọc hiện tại, giữ nguyên thứ tự.</summary>
        private List<FittingGroup> CurrentFilteredGroups()
        {
            bool hull = ChkFilterHull?.IsChecked == true;
            bool equipment = ChkFilterEquipment?.IsChecked == true;

            IEnumerable<FittingGroup> view = _allGroups;
            if (hull ^ equipment)
            {
                string want = hull ? "HULL" : "EQUIPMENT";
                view = _allGroups.Where(g =>
                    string.Equals(g.BomType, want, StringComparison.OrdinalIgnoreCase));
            }
            return view.ToList();
        }

        private void GridFittings_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var g = GridFittings.SelectedItem as FittingGroup;

            TxtPropPartId.Text      = g?.PartCompleteId ?? "";
            TxtPropName.Text        = g?.Name ?? "";
            TxtPropDescription.Text = g?.Description ?? "";
            TxtPropMass.Text        = g?.Mass ?? "";
            TxtPropMaterial.Text    = g?.Material ?? "";
            TxtPropDesigner.Text    = g?.Designer ?? "";
            TxtPropRevision.Text    = g?.Revision ?? "";
            TxtPropUoM.Text         = g?.UoM ?? "";
            TxtPropBlockName.Text   = g?.BlockName ?? "";
            TxtPropViews.Text       = g == null ? "" : $"{g.ViewCount} ({g.ViewTypeSummary})";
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
                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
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
                if (doc == null) { SetStatus("Không có bản vẽ nào đang mở."); return; }

                Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
                doc.SendStringToExecute("MCG_AddFittingFromCad ", true, false, true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Add from CAD: {ex.Message}");
                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void MnuAddFromInventor_Click(object sender, RoutedEventArgs e) => NotImplementedYet("Add from Inventor", 7);
        private void MnuImportFromDrawing_Click(object sender, RoutedEventArgs e) => NotImplementedYet("Import From Drawing", 7);
        private void BtnInsertToCad_Click(object sender, RoutedEventArgs e) => NotImplementedYet("Insert to CAD", 8);
        private void BtnInsertFittingTable_Click(object sender, RoutedEventArgs e) => NotImplementedYet("Insert Fitting Table", 8);

        /// <summary>
        /// Báo rõ chức năng chưa làm và thuộc phase nào — thà nói thật còn hơn để nút bấm không
        /// phản hồi khiến user tưởng hỏng.
        /// </summary>
        private static void NotImplementedYet(string feature, int phase)
        {
            MessageBox.Show($"\"{feature}\" chưa được triển khai (dự kiến Phase {phase}).",
                "Chưa khả dụng", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        #endregion
    }
}
