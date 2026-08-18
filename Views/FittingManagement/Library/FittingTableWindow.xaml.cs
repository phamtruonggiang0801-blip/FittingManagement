using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement;
using MCG_FittingManagement.Utilities;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>
    /// Window "Fitting Table" — quản lý catalog của 1 Project Folder (mô hình "1 Project = 1 Folder",
    /// xem <see cref="ActiveProjectContext"/>). Nguồn dữ liệu hiển thị là toàn bộ catalog
    /// (FittingCatalog.json) của Project Folder đang active — chỉ 1 tầng dữ liệu duy nhất, không còn
    /// Master Catalog toàn công ty + overlay Project riêng như thiết kế cũ. Mở từ tab Palette
    /// "Fitting Table" qua <see cref="ShowOrActivate"/> — dùng chung 1 instance.
    /// </summary>
    public partial class FittingTableWindow : Window
    {
        private const string LOG_PREFIX = "[FittingTableWindow]";

        private readonly IMasterLibraryService _masterService;
        private readonly IFittingManagementService _fittingService;
        private readonly IFittingPreviewService _previewService;
        private readonly ActiveProjectContext _projectContext;
        private IRecentItemsTracker _recentTracker;
        private List<CatalogItem> _fullCatalog;

        // =========================================================
        // Customize Grid — cột cố định (11 cột khai báo tĩnh trong XAML) mặc định HIỆN; cột động (từ
        // CatalogItem.ExtraProperties — iProperty/Vault field ngoài 7 field chính) mặc định ẨN. User
        // click phải Header để bật/tắt bất kỳ cột nào, lưu qua GridColumnSettingsStore (dùng chung mọi
        // Project). Key = Header text (string) của cột — dùng chung cho cả cột tĩnh lẫn động.
        // =========================================================
        private static readonly HashSet<string> FixedColumnHeaders = new HashSet<string>
        {
            "Type", "Source", "View / File Name", "Part Complete ID", "Name", "Description",
            "Project Pos.", "UoM", "Weight", "Originator", "Created"
        };
        private Dictionary<string, bool> _columnVisibilityOverrides;

        // Multi-select Sub Folder (Ctrl/Shift-click) — TreeView chỉ hỗ trợ single-select gốc nên tự
        // quản lý tập chọn riêng (không dùng TreeCategories.SelectedItem cho trường hợp nhiều node).
        private readonly List<CategoryNode> _selectedCategoryNodes = new List<CategoryNode>();
        private CategoryNode _multiSelectAnchor;

        /// <summary>Khoá đồng bộ SelectedItemChanged trong lúc tự khôi phục tập chọn (tránh nó thu về 1 node).</summary>
        private bool _suppressTreeSelectionSync;

        // =========================================================
        // Singleton instance dùng chung giữa tab "Template" và (nếu có) nơi khác gọi
        // =========================================================
        private static FittingTableWindow _instance;

        public static void ShowOrActivate(IMasterLibraryService masterService,
                                          IFittingManagementService fittingService)
        {
            if (_instance != null && _instance.IsLoaded)
            {
                _instance.Activate();
                return;
            }
            _instance = new FittingTableWindow(masterService, fittingService);
            _instance.Closed += (_, __) => _instance = null;
            // Dùng WPF .Show() THAY cho Application.ShowModelessWindow: ShowModelessWindow gán AutoCAD
            // làm owner → cửa sổ (owned) LUÔN nổi trên AutoCAD, click vào bản vẽ không đẩy nó ra sau
            // được (user phải bấm minimize/hide). .Show() (không owner) cho cửa sổ theo z-order chuẩn
            // Windows → user chỉ cần click vào màn hình CAD là cửa sổ tự lùi ra sau (background). Mở lại
            // bằng chính lệnh này (Activate ở nhánh trên) hoặc click nút trên taskbar.
            _instance.Show();
        }

        public FittingTableWindow(IMasterLibraryService masterService,
                                  IFittingManagementService fittingService)
        {
            InitializeComponent();
            _masterService = masterService;
            _fittingService = fittingService;
            _previewService = new FittingPreviewService();
            _projectContext = ActiveProjectContext.Instance;
            _columnVisibilityOverrides = GridColumnSettingsStore.LoadVisibility();
            ApplyColumnVisibility(); // áp override đã lưu (nếu có) cho 11 cột tĩnh khai báo trong XAML

            RefreshRecentTracker();

            _projectContext.ProjectChanged += OnActiveProjectChanged;
            this.Closed += (_, __) =>
            {
                _projectContext.ProjectChanged -= OnActiveProjectChanged;
                _previewService.ClearAllCache();
            };

            PreviewPane.Initialize(_previewService);
            GridCatalog.SelectionChanged += GridCatalog_SelectionChanged;

            UpdateActiveProjectLabel();
            LoadCatalog();
        }

        /// <summary>Recently store nằm TRONG Project Folder đang active — phải tạo lại tracker mỗi khi
        /// folder đổi (không còn cố định như MasterCatalog.recent.json global trước đây).</summary>
        private void RefreshRecentTracker()
        {
            _recentTracker = _projectContext.HasActiveProject
                ? new RecentItemsTracker(Path.Combine(_masterService.MasterLibraryFolder, "RecentItems.json"))
                : null;
        }

        private void GridCatalog_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Khi multi-select: hiện preview của item ĐẦU TIÊN selected (representative)
            var first = GridCatalog.SelectedItems.Cast<CatalogItem>().FirstOrDefault();
            PreviewPane.ShowItem(first);
        }

        private void OnActiveProjectChanged(object sender, EventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                RefreshRecentTracker();
                UpdateActiveProjectLabel();
                LoadCatalog();
            });
        }

        private void UpdateActiveProjectLabel()
        {
            bool hasProject = _projectContext.HasActiveProject;
            TxtActiveProject.Text = hasProject ? _projectContext.ProjectDisplayName : "(none)";
        }

        // =========================================================
        // Right-click context menu — chọn row trước khi mở menu (giống Windows Explorer)
        // =========================================================
        private void GridRow_PreviewMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is DataGridRow row && !row.IsSelected)
            {
                GridCatalog.SelectedItems.Clear();
                row.IsSelected = true;
            }
        }

        // =========================================================
        // Right-click Category — TÁI SỬ DỤNG y hệt 5 thao tác của Grid (Edit Properties/Pos Num/View
        // Type/Sync/Remove) nhưng áp dụng cho TOÀN BỘ fitting trong (các) category đang chọn thay vì
        // chỉ item đang chọn trên Grid. Hỗ trợ multi-select (Ctrl/Shift-click, xem
        // TreeViewItem_PreviewMouseLeftButtonDown) — right-click ngoài vùng đang multi-select sẽ
        // collapse về đúng 1 node (giống Windows Explorer); right-click TRONG vùng đang multi-select
        // giữ nguyên cả nhóm. Không cần viết lại business logic: ApplyFilters() lọc Grid theo union
        // item của (các) node đang chọn → SelectAll() trên Grid → gọi thẳng handler Btn*_Click hiện có
        // (chúng chỉ đọc GridCatalog.SelectedItems).
        // =========================================================
        private void TreeViewItem_PreviewMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!(sender is TreeViewItem item)) return;

            // EventSetter áp cho MỌI TreeViewItem (mọi cấp) — event TUNNEL qua node cha trước khi tới
            // node con dưới chuột. Chỉ xử lý ở ĐÚNG node dưới chuột (không phải node cha lồng ngoài),
            // tránh chọn nhầm category cha khi right-click 1 node con.
            var actualItem = FindAncestorTreeViewItem(e.OriginalSource as DependencyObject);
            if (actualItem != item) return;
            if (!(item.DataContext is CategoryNode node)) return;
            e.Handled = true;

            bool alreadyInMultiSelection = node.Level == 2 && _selectedCategoryNodes.Count > 1 && _selectedCategoryNodes.Contains(node);
            if (!alreadyInMultiSelection)
            {
                if (node.Level == 2) SetSingleCategorySelection(node);
                else ClearCategorySelection();
                item.IsSelected = true; // trigger TreeCategories_SelectedItemChanged (đồng bộ) cho Level 0/1
                item.Focus();
                _multiSelectAnchor = node.Level == 2 ? node : null;
            }

            ApplyFilters();
            GridCatalog.SelectAll(); // chọn TOÀN BỘ fitting đang hiện trên Grid (union của các node đang chọn)

            int itemCount = GridCatalog.SelectedItems.Count;
            // Level 2 (Sub Folder) = ĐÚNG 1 fitting, bên trong là các VIEW (không phải "fitting(s)") —
            // Level 0/1 vẫn là category tổng hợp NHIỀU fitting thật nên giữ nguyên "fitting(s)".
            string label;
            if (_selectedCategoryNodes.Count > 1)
                label = $"{_selectedCategoryNodes.Count} Sub Folders — {itemCount} view(s) total";
            else if (node.Level == 2)
                label = $"{node.CategoryName} — {itemCount} view(s)";
            else
                label = $"{node.CategoryName} — {itemCount} fitting(s)";

            var menu = BuildCategoryContextMenu(label);
            item.ContextMenu = menu;
            menu.IsOpen = true;
        }

        private static TreeViewItem FindAncestorTreeViewItem(DependencyObject source)
        {
            while (source != null && !(source is TreeViewItem))
                source = System.Windows.Media.VisualTreeHelper.GetParent(source);
            return source as TreeViewItem;
        }

        /// <summary>Menu right-click Category — dựng động (giống BuildCustomizeGridMenu), header hiện
        /// đúng <paramref name="label"/> đã format sẵn (xem TreeViewItem_PreviewMouseRightButtonDown —
        /// wording "fitting(s)" vs "view(s)" tuỳ Level). Mỗi MenuItem gọi THẲNG handler y hệt Grid —
        /// không trùng lặp business logic.</summary>
        private ContextMenu BuildCategoryContextMenu(string label)
        {
            var menu = new ContextMenu();
            menu.Items.Add(new MenuItem { Header = label, IsEnabled = false, FontWeight = FontWeights.Bold });
            menu.Items.Add(new Separator());

            var editProps = new MenuItem { Header = "Edit Properties" };
            editProps.Click += BtnEditProperties_Click;
            menu.Items.Add(editProps);

            var editPos = new MenuItem { Header = "Edit Pos Num", ToolTip = "Sửa Project Pos Num của mọi fitting trong category này." };
            editPos.Click += BtnEditPosNum_Click;
            menu.Items.Add(editPos);

            var editView = new MenuItem { Header = "Edit View Type", ToolTip = "Đánh dấu Plan View / quy tắc đếm Qty theo Plan View cho Hull BOM khi 1 fitting có nhiều mặt cắt trong cùng 1 khung A1." };
            editView.Click += BtnEditViewType_Click;
            menu.Items.Add(editView);

            var sync = new MenuItem { Header = "Sync", ToolTip = "Update block AttributeDefinitions and all INSERT instances in the current drawing." };
            sync.Click += BtnSyncToDrawing_Click;
            menu.Items.Add(sync);

            var accessory = new MenuItem { Header = "Sub-BOM / Accessories", ToolTip = "Manage accessories attached to this fitting." };
            accessory.Click += BtnManageAccessory_Click;
            menu.Items.Add(accessory);

            var copyTo = new MenuItem { Header = "Copy to...", ToolTip = "Copy fitting(s) — block .dwg + accessories — sang 1 Project Folder khác và cập nhật FittingCatalog.json của dự án đó." };
            copyTo.Click += BtnCopyTo_Click;
            menu.Items.Add(copyTo);

            menu.Items.Add(new Separator());

            var remove = new MenuItem { Header = "Remove from Project", Foreground = System.Windows.Media.Brushes.Firebrick };
            remove.Click += BtnRemoveFromMaster_Click;
            menu.Items.Add(remove);

            return menu;
        }

        // =========================================================
        // Multi-select Sub Folder (Ctrl/Shift-click). Đổi thứ tự hiển thị dùng NÚT ▲/▼ (xem
        // BtnMoveCategoryUp/Down_Click) — KHÔNG còn kéo-thả: bấm nút chính xác hơn và không đòi giữ
        // chuột kéo trong cây hẹp. Range-select vẫn chỉ trong CÙNG 1 BomType category.
        // =========================================================
        private void TreeViewItem_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var actualItem = FindAncestorTreeViewItem(e.OriginalSource as DependencyObject);
            if (!(sender is TreeViewItem item) || actualItem != item) return;
            if (!(item.DataContext is CategoryNode node)) return;

            bool ctrl = System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control);
            bool shift = System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift);

            if (node.Level == 2 && (ctrl || shift))
            {
                ToggleOrRangeSelectCategoryNode(node, shift);
                ApplyFilters();
                e.Handled = true; // chặn native single-select (mất multi-select)
            }

            // Plain click: để native TreeView tự đổi selection — TreeCategories_SelectedItemChanged sẽ
            // đồng bộ lại _selectedCategoryNodes, tránh xung đột timing giữa Preview/tunnel (chạy TRƯỚC
            // khi native selection cập nhật) và bubble.
        }

        private void ToggleOrRangeSelectCategoryNode(CategoryNode node, bool rangeSelect)
        {
            if (rangeSelect && _multiSelectAnchor != null && node.Parent != null && _multiSelectAnchor.Parent == node.Parent)
            {
                var siblings = node.Parent.Children;
                int i1 = siblings.IndexOf(_multiSelectAnchor);
                int i2 = siblings.IndexOf(node);
                if (i1 >= 0 && i2 >= 0)
                {
                    ClearCategorySelection();
                    int lo = Math.Min(i1, i2), hi = Math.Max(i1, i2);
                    for (int k = lo; k <= hi; k++)
                    {
                        _selectedCategoryNodes.Add(siblings[k]);
                        siblings[k].IsMultiSelected = true;
                    }
                    return;
                }
            }

            // Ctrl toggle (hoặc Shift không có anchor hợp lệ trong cùng parent -> fallback toggle đơn)
            if (_selectedCategoryNodes.Contains(node))
            {
                _selectedCategoryNodes.Remove(node);
                node.IsMultiSelected = false;
            }
            else
            {
                _selectedCategoryNodes.Add(node);
                node.IsMultiSelected = true;
                _multiSelectAnchor = node;
            }
        }

        private void SetSingleCategorySelection(CategoryNode node)
        {
            ClearCategorySelection();
            _selectedCategoryNodes.Add(node);
            node.IsMultiSelected = true;
        }

        private void ClearCategorySelection()
        {
            foreach (var n in _selectedCategoryNodes) n.IsMultiSelected = false;
            _selectedCategoryNodes.Clear();
        }

        // =========================================================
        // Đổi thứ tự Sub Folder bằng NÚT ▲/▼ (thay cho kéo-thả)
        // =========================================================
        private void BtnMoveCategoryUp_Click(object sender, RoutedEventArgs e) => MoveSelectedCategory(-1);

        private void BtnMoveCategoryDown_Click(object sender, RoutedEventArgs e) => MoveSelectedCategory(+1);

        /// <summary>
        /// Dời Sub Folder đang chọn lên/xuống 1 bậc TRONG CÙNG category cha (không cho chéo
        /// Equipment/Hull), rồi đánh số lại <see cref="CatalogItem.CategorySortOrder"/>.
        /// Sau khi ghi, <see cref="RenumberCategorySortOrder"/> gọi LoadCatalog() dựng lại cây từ dữ liệu
        /// mới — nên phải CHỌN LẠI đúng node vừa dời, nếu không user mất vị trí và không bấm tiếp được.
        /// </summary>
        private void MoveSelectedCategory(int delta)
        {
            var moving = GetMovableSelection();
            if (moving.Count == 0) return;

            var parent = moving[0].Parent;
            var siblings = parent.Children;

            // Vị trí hiện tại, sort tăng dần để dời cả khối mà giữ nguyên thứ tự tương đối bên trong.
            var indices = moving.Select(n => siblings.IndexOf(n)).Where(i => i >= 0).OrderBy(i => i).ToList();
            if (indices.Count == 0) return;
            if (delta < 0 && indices[0] == 0) return;                       // cả khối đã chạm đầu
            if (delta > 0 && indices[indices.Count - 1] == siblings.Count - 1) return;   // đã chạm cuối

            // Đi lên thì hoán đổi từ trên xuống, đi xuống thì từ dưới lên — ngược lại sẽ đè lẫn nhau.
            var order = delta < 0 ? indices : Enumerable.Reverse(indices).ToList();
            foreach (int i in order)
            {
                int target = i + delta;
                var tmp = siblings[target];
                siblings[target] = siblings[i];
                siblings[i] = tmp;
            }

            // Nhớ đường đi TRƯỚC khi reload — sau LoadCatalog() các CategoryNode là đối tượng MỚI,
            // tham chiếu cũ không còn dùng để chọn lại được.
            // Khớp lại theo Key (Part ID) chứ KHÔNG theo CategoryName: tên node mang POS ở đầu, mà POS
            // vừa được đánh lại ngay trong RenumberCategorySortOrder → khớp theo tên sẽ trượt hết.
            string parentName = parent.CategoryName;
            var movedKeys = moving.Select(n => n.Key).ToList();

            RenumberCategorySortOrder(parent);
            ReselectCategoryNodes(parentName, movedKeys);
        }

        /// <summary>
        /// Các Sub Folder đang chọn và dời được: ưu tiên tập multi-select (Ctrl/Shift-click) để dời được
        /// nhiều fitting một lượt; không có thì lấy node đang chọn đơn lẻ. Chỉ nhận node CÙNG 1 category
        /// cha (không cho dời chéo Equipment ↔ Hull), theo đúng thứ tự đang hiển thị.
        /// </summary>
        private List<CategoryNode> GetMovableSelection()
        {
            var candidates = _selectedCategoryNodes.Where(n => n != null && n.Level == 2 && n.Parent != null).ToList();
            if (candidates.Count == 0 && TreeCategories.SelectedItem is CategoryNode single
                && single.Level == 2 && single.Parent != null)
            {
                candidates.Add(single);
            }
            if (candidates.Count == 0) return candidates;

            var parent = candidates[0].Parent;
            return candidates.Where(n => ReferenceEquals(n.Parent, parent))
                             .OrderBy(n => parent.Children.IndexOf(n))
                             .ToList();
        }

        /// <summary>Chọn lại (các) node theo <see cref="CategoryNode.Key"/> (Part ID) sau khi cây được
        /// dựng lại; cập nhật trạng thái nút ▲/▼.</summary>
        private void ReselectCategoryNodes(string parentName, List<string> nodeKeys)
        {
            ClearCategorySelection();

            foreach (var root in TreeCategories.Items.OfType<CategoryNode>())
            {
                var parent = FindNodeByName(root, parentName);
                if (parent == null) continue;

                var targets = parent.Children
                    .Where(c => nodeKeys.Contains(c.Key, StringComparer.OrdinalIgnoreCase)).ToList();
                if (targets.Count == 0) continue;

                // Gán IsSelected sẽ bắn TreeCategories_SelectedItemChanged → SetSingleCategorySelection →
                // ClearCategorySelection, tức xoá sạch tập vừa khôi phục. Khoá đồng bộ trong lúc khôi phục
                // rồi mới dựng lại tập chọn — đây chính là chỗ làm mất highlight sau khi move.
                _suppressTreeSelectionSync = true;
                try
                {
                    var container = FindTreeViewItemForNode(TreeCategories, targets[0]);
                    if (container != null)
                    {
                        container.IsSelected = true;
                        container.BringIntoView();
                    }
                }
                finally { _suppressTreeSelectionSync = false; }

                foreach (var t in targets)
                {
                    _selectedCategoryNodes.Add(t);
                    t.IsMultiSelected = true;
                }
                _multiSelectAnchor = targets[0];
                break;
            }

            ApplyFilters();             // grid hiện lại đúng tập fitting đang chọn như trước khi move
            UpdateMoveButtonsState();
        }

        private static CategoryNode FindNodeByName(CategoryNode node, string name)
        {
            if (node == null) return null;
            if (node.CategoryName == name) return node;
            foreach (var child in node.Children)
            {
                var found = FindNodeByName(child, name);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Tìm TreeViewItem ứng với 1 CategoryNode (duyệt đệ quy qua ItemContainerGenerator).</summary>
        private static TreeViewItem FindTreeViewItemForNode(ItemsControl parent, CategoryNode node)
        {
            if (parent == null) return null;
            foreach (object item in parent.Items)
            {
                var container = parent.ItemContainerGenerator.ContainerFromItem(item) as TreeViewItem;
                if (container == null) continue;
                if (ReferenceEquals(item, node)) return container;

                container.UpdateLayout();   // cần thiết để container con được sinh ra trước khi duyệt tiếp
                var found = FindTreeViewItemForNode(container, node);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Bật/tắt nút ▲/▼ theo node đang chọn — chỉ Sub Folder (Level 2) mới đổi được thứ tự,
        /// và node ở đầu/cuối thì không dời tiếp được theo hướng đó.</summary>
        private void UpdateMoveButtonsState()
        {
            var moving = GetMovableSelection();
            if (moving.Count == 0)
            {
                BtnMoveCategoryUp.IsEnabled = false;
                BtnMoveCategoryDown.IsEnabled = false;
                return;
            }

            var siblings = moving[0].Parent.Children;
            var indices = moving.Select(n => siblings.IndexOf(n)).Where(i => i >= 0).OrderBy(i => i).ToList();

            BtnMoveCategoryUp.IsEnabled = indices.Count > 0 && indices[0] > 0;
            BtnMoveCategoryDown.IsEnabled = indices.Count > 0 && indices[indices.Count - 1] < siblings.Count - 1;
        }

        /// <summary>
        /// Gán <see cref="CatalogItem.CategorySortOrder"/> tuần tự (1, 2, 3...) cho MỌI item trong từng
        /// Sub Folder của <paramref name="parent"/>, theo ĐÚNG thứ tự hiện tại của <c>parent.Children</c>
        /// (vừa được dời bằng nút ▲/▼).
        ///
        /// Với nhóm <b>Hull</b>, ghi luôn <see cref="CatalogItem.ProjectPosNum"/> theo thứ tự mới — dời
        /// xong mà POS giữ số cũ thì cây và POS lệch nhau, đúng cái làm user không kiểm soát được.
        /// Mốc bắt đầu lấy POS nhỏ nhất đang có trong nhóm (mặc định 1) để không phá lựa chọn
        /// "start from" mà user đã đặt ở Auto-Assign Pos.
        ///
        /// Nhóm <b>Equipment</b> KHÔNG đụng tới POS: 1 PartNumber ở Equipment có thể mang nhiều POS khác
        /// nhau theo từng panel, đánh lại là mất dữ liệu thật.
        /// Ghi qua MergeIntoMaster rồi LoadCatalog() refresh — tree build lại từ dữ liệu vừa ghi.
        /// </summary>
        private void RenumberCategorySortOrder(CategoryNode parent)
        {
            try
            {
                bool isHullGroup = parent.Items != null && parent.Items.Any(i =>
                {
                    string t = (i.BomType ?? "").Trim().ToUpperInvariant();
                    return t == "HULL" || t == "DETAIL";
                });

                // Mốc POS: giữ nguyên số nhỏ nhất user đang dùng (vd đã đánh từ 100 thì vẫn từ 100).
                int posCounter = 1;
                if (isHullGroup)
                {
                    var existingPos = parent.Children
                        .SelectMany(c => c.Items)
                        .Select(i => i.ProjectPosNum)
                        .Where(p => !string.IsNullOrWhiteSpace(p))
                        .Select(p => { int n; return int.TryParse(p.Trim(), out n) ? n : (int?)null; })
                        .Where(n => n.HasValue)
                        .Select(n => n.Value)
                        .ToList();
                    if (existingPos.Count > 0) posCounter = existingPos.Min();
                }

                var allItems = new List<CatalogItem>();
                int order = 1;
                foreach (var child in parent.Children)
                {
                    string pos = posCounter.ToString("D3");
                    foreach (var it in child.Items)
                    {
                        it.CategorySortOrder = order;
                        if (isHullGroup) it.ProjectPosNum = pos;
                        allItems.Add(it);
                    }
                    order++;
                    posCounter++;
                }

                if (allItems.Count == 0) return;
                _masterService.MergeIntoMaster(allItems);
                LoadCatalog();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadCatalog()
        {
            Debug.WriteLine($"{LOG_PREFIX} LoadCatalog từ {(_projectContext.HasActiveProject ? _masterService.MasterCatalogPath : "<no active project>")}");
            // Nhớ node đang chọn TRƯỚC khi dựng lại — mọi thao tác ghi đều gọi LoadCatalog(), không khôi
            // phục thì user vừa sửa xong là mất chỗ đang đứng, phải bấm lại từ đầu.
            var keptParent = _selectedCategoryNodes.Count > 0 ? _selectedCategoryNodes[0].Parent : null;
            string keptParentName = keptParent?.CategoryName;
            var keptKeys = _selectedCategoryNodes.Select(n => n.Key).Where(k => !string.IsNullOrEmpty(k)).ToList();

            try
            {
                _fullCatalog = _masterService.GetMasterCatalogItems();
                ClearCategorySelection();
                _multiSelectAnchor = null;
                RebuildDynamicColumns();
                BuildCategoryTree();
                ApplyFilters();
                PreviewPane.Clear();

                if (keptKeys.Count > 0 && !string.IsNullOrEmpty(keptParentName))
                    ReselectCategoryNodes(keptParentName, keptKeys);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Cannot load Fitting Table: " + ex.Message);
                _fullCatalog = new List<CatalogItem>();
            }
        }

        // Trạng thái đóng/mở của từng node theo khoá bền (xem NodeStateKey) — cây bị dựng lại sau MỌI thao
        // tác ghi (add, sửa POS, dời thứ tự...), không nhớ lại thì user đóng "Fitting In Equipment" xong
        // thao tác một cái là nó bung ra ngay.
        private readonly Dictionary<string, bool> _treeExpandState = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        private void BuildCategoryTree()
        {
            CaptureExpandState(TreeCategories.ItemsSource as IEnumerable<CategoryNode>);

            var recent = _recentTracker?.GetRecentBlockNames();
            var roots = CatalogTreeBuilder.Build(_fullCatalog, recent);
            RestoreExpandState(roots);

            TreeCategories.ItemsSource = roots;
        }

        /// <summary>Khoá nhận dạng node qua các lần dựng lại: Level 2 dùng Key (Part ID) vì tên có POS ở
        /// đầu và POS thay đổi; Level 0/1 tên cố định nên dùng luôn tên.</summary>
        private static string NodeStateKey(CategoryNode node)
        {
            if (node == null) return "";
            return node.Level == 2 ? $"L2|{node.Key}" : $"L{node.Level}|{node.CategoryName}";
        }

        private void CaptureExpandState(IEnumerable<CategoryNode> nodes)
        {
            if (nodes == null) return;
            foreach (var node in nodes)
            {
                _treeExpandState[NodeStateKey(node)] = node.IsExpanded;
                CaptureExpandState(node.Children);
            }
        }

        private void RestoreExpandState(IEnumerable<CategoryNode> nodes)
        {
            if (nodes == null) return;
            foreach (var node in nodes)
            {
                bool expanded;
                if (_treeExpandState.TryGetValue(NodeStateKey(node), out expanded)) node.IsExpanded = expanded;
                RestoreExpandState(node.Children);
            }
        }

        /// <summary>Fire khi native TreeView đổi SelectedItem (plain click, phím mũi tên...). Đồng bộ
        /// lại _selectedCategoryNodes: Level 2 -> chọn đúng 1 node này (reset multi-select cũ); Level
        /// 0/1 hoặc null -> rỗng, ApplyFilters() fallback dùng TreeCategories.SelectedItem như cũ.</summary>
        private void TreeCategories_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            // Đang khôi phục tập chọn sau khi cây dựng lại → bỏ qua, nếu không handler này thu về 1 node
            // và xoá mất multi-select vừa dựng (xem ReselectCategoryNodes).
            if (_suppressTreeSelectionSync) return;

            if (e.NewValue is CategoryNode node && node.Level == 2)
            {
                SetSingleCategorySelection(node);
                _multiSelectAnchor = node;
            }
            else
            {
                ClearCategorySelection();
            }
            UpdateMoveButtonsState();   // nút ▲/▼ chỉ sáng khi node đang chọn thật sự dời được
            ApplyFilters();
        }

        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilters();

        private void ApplyFilters()
        {
            if (_fullCatalog == null) return;
            IEnumerable<CatalogItem> source;
            if (_selectedCategoryNodes.Count > 0)
            {
                source = _selectedCategoryNodes.SelectMany(n => n.Items).Distinct();
            }
            else
            {
                source = _fullCatalog;
                if (TreeCategories.SelectedItem is CategoryNode node && node.CategoryName != "All Fittings")
                    source = node.Items;
            }
            GridCatalog.ItemsSource = CatalogTreeBuilder.ApplySearch(source, TxtSearch.Text ?? "");
        }

        // =========================================================
        // Customize Grid — cột động (từ CatalogItem.ExtraProperties) + right-click Header để bật/tắt
        // BẤT KỲ cột nào (tĩnh lẫn động). Xem field FixedColumnHeaders/_columnVisibilityOverrides.
        // =========================================================

        /// <summary>Union mọi key trong ExtraProperties của toàn bộ _fullCatalog → thêm cột MỚI (chưa
        /// từng có) vào GridCatalog. Cột đã tồn tại từ lần load trước GIỮ NGUYÊN (không tạo trùng, tránh
        /// xáo trộn thứ tự/độ rộng mỗi lần reload catalog).</summary>
        private void RebuildDynamicColumns()
        {
            if (_fullCatalog == null) return;

            var existingHeaders = new HashSet<string>(GridCatalog.Columns.Select(c => c.Header?.ToString() ?? ""));
            var keys = _fullCatalog
                .Where(i => i?.ExtraProperties != null)
                .SelectMany(i => i.ExtraProperties.Keys)
                .Distinct()
                .OrderBy(k => k, StringComparer.OrdinalIgnoreCase);

            foreach (var key in keys)
            {
                if (existingHeaders.Contains(key)) continue;

                var column = new DataGridTextColumn
                {
                    Header = key,
                    Binding = new System.Windows.Data.Binding($"ExtraProperties[{key}]"),
                    Width = DataGridLength.Auto,
                    Visibility = ResolveVisibility(key)
                };
                GridCatalog.Columns.Add(column);
                existingHeaders.Add(key);
            }
        }

        /// <summary>Áp `_columnVisibilityOverrides` (nếu có) lên MỌI cột hiện có trong GridCatalog (tĩnh
        /// lẫn động) — gọi sau khi load settings (constructor) và mỗi khi có cột mới (RebuildDynamicColumns).</summary>
        private void ApplyColumnVisibility()
        {
            foreach (var column in GridCatalog.Columns)
            {
                string header = column.Header?.ToString() ?? "";
                column.Visibility = ResolveVisibility(header);
            }
        }

        /// <summary>Cột mặc định ẨN dù là cột tĩnh — POS đã hiện ở đầu tên node trên cây Categories nên
        /// để thêm 1 cột bên grid chỉ làm rối. User vẫn bật lại được bằng chuột phải Header.</summary>
        private static readonly HashSet<string> DefaultHiddenColumns = new HashSet<string> { "Project Pos." };

        /// <summary>Có override đã lưu → dùng override; không có → cột tĩnh mặc định HIỆN (trừ
        /// <see cref="DefaultHiddenColumns"/>), cột động (iProperty/Vault field) mặc định ẨN.</summary>
        private Visibility ResolveVisibility(string columnHeader)
        {
            if (_columnVisibilityOverrides != null && _columnVisibilityOverrides.TryGetValue(columnHeader, out bool visible))
                return visible ? Visibility.Visible : Visibility.Collapsed;
            if (DefaultHiddenColumns.Contains(columnHeader)) return Visibility.Collapsed;
            return FixedColumnHeaders.Contains(columnHeader) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ColumnHeader_PreviewMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!(sender is FrameworkElement header)) return;
            header.ContextMenu = BuildCustomizeGridMenu();
            header.ContextMenu.IsOpen = true;
            e.Handled = true;
        }

        /// <summary>Build lại MỚI mỗi lần mở (phản ánh đúng danh sách cột hiện có) — 1 MenuItem
        /// checkable cho MỖI cột (tĩnh lẫn động) trong GridCatalog.Columns.</summary>
        private ContextMenu BuildCustomizeGridMenu()
        {
            var menu = new ContextMenu();
            menu.Items.Add(new MenuItem { Header = "Customize Grid", IsEnabled = false, FontWeight = FontWeights.Bold });
            menu.Items.Add(new Separator());

            foreach (var column in GridCatalog.Columns)
            {
                string header = column.Header?.ToString() ?? "";
                if (string.IsNullOrEmpty(header)) continue;

                var item = new MenuItem
                {
                    Header = header,
                    IsCheckable = true,
                    IsChecked = column.Visibility == Visibility.Visible
                };
                item.Click += (s, args) =>
                {
                    bool newState = item.IsChecked;
                    column.Visibility = newState ? Visibility.Visible : Visibility.Collapsed;
                    _columnVisibilityOverrides[header] = newState;
                    GridColumnSettingsStore.SaveVisibility(_columnVisibilityOverrides);
                };
                menu.Items.Add(item);
            }
            return menu;
        }

        // =========================================================
        // Load Folder — chọn Project Folder; tự tìm/tạo FittingCatalog.json bên trong (không cần nút
        // "Create Project" riêng — file catalog tự sinh lần đầu có thao tác ghi, GetMasterCatalogItems
        // đã tự trả rỗng nếu file chưa tồn tại).
        // =========================================================
        private void BtnLoadFolder_Click(object sender, RoutedEventArgs e)
        {
            string chosen = PromptSelectProjectFolder();
            if (chosen == null) return;

            _projectContext.ProjectFolderPath = chosen;
            // Setter chỉ bắn ProjectChanged nếu path thật sự đổi — gọi LoadCatalog() luôn để chọn lại
            // đúng folder đang active cũng hoạt động như 1 thao tác refresh.
            RefreshRecentTracker();
            UpdateActiveProjectLabel();
            LoadCatalog();
        }

        /// <summary>
        /// Hiện hộp thoại chọn Project Folder — dùng chung cho Load Folder ở đây và bước hỏi folder lần
        /// đầu khi Import IDW (xem <see cref="TemplateView"/>). Trả về null nếu user hủy.
        /// Dùng <see cref="FolderPickerDialog"/> (kiểu Explorer: có ô Search + thanh địa chỉ gõ/dán đường
        /// dẫn) thay cho FolderBrowserDialog cây thư mục cũ. Mở sẵn ở Project Folder đang active để đổi
        /// qua lại giữa các project cho nhanh.
        /// </summary>
        public static string PromptSelectProjectFolder()
        {
            return FolderPickerDialog.Pick(
                "Select Project Folder (contains FittingCatalog.json + the project's .dwg blocks)",
                ActiveProjectContext.Instance.ProjectFolderPath);
        }

        // =========================================================
        // Add from CAD — pick virtual item & save to master
        // =========================================================
        private void BtnAddFromCad_Click(object sender, RoutedEventArgs e)
        {
            this.Hide();
            Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
            Autodesk.AutoCAD.ApplicationServices.Application.Idle += OnAutoCadIdle;
        }

        /// <summary>
        /// Import from Drawing — tái sử dụng fitting từ bản vẽ dự án cũ: mở cửa sổ chọn file .dwg,
        /// quét bảng fitting table trong đó rồi chọn fitting để thêm vào project đang active.
        /// </summary>
        private void BtnImportFromDrawing_Click(object sender, RoutedEventArgs e)
        {
            Debug.WriteLine($"{LOG_PREFIX} Mở Import from Drawing...");
            if (!_projectContext.HasActiveProject)
            {
                MessageBox.Show("No Project Folder is open.\n\nClick \"Load Folder\" before importing.",
                    "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var win = new ImportFromDrawingWindow(_masterService) { Owner = this };
            win.ShowDialog();

            // Chỉ nạp lại grid khi thật sự có item mới — tránh reload thừa toàn bộ catalog.
            if (win.ImportedSomething)
            {
                Debug.WriteLine($"{LOG_PREFIX} Import from Drawing xong — nạp lại catalog.");
                LoadCatalog();
            }
        }

        private void OnAutoCadIdle(object sender, EventArgs e)
        {
            Autodesk.AutoCAD.ApplicationServices.Application.Idle -= OnAutoCadIdle;
            try
            {
                // Pick nhiều đối tượng, gom block theo PartNumber (CAS): cùng số = 1 fitting (nhiều view),
                // khác số = fitting riêng.
                var items = _fittingService.PickFeaturesFromCad();
                if (items == null || items.Count == 0) return;

                // Tra Vault theo mã CAS trong tên block để điền sẵn Part Number / Title / Description...
                // Chỉ điền field trống nên block đã có attribute không bị ghi đè. Vault hỏng/không thấy
                // thì trả 0 và user nhập tay như cũ — KHÔNG chặn luồng Add from CAD.
                int enriched = 0;
                try
                {
                    WaitCursor.Set(true);
                    enriched = _fittingService.EnrichItemsFromVault(items);
                }
                catch (Exception vex) { Debug.WriteLine($"{LOG_PREFIX} Tra Vault lỗi (bỏ qua): {vex.Message}"); }
                finally { WaitCursor.Set(false); }

                if (items.Count == 1)
                {
                    // Add ĐƠN LẺ (1 fitting): giữ UX cũ — mở dialog nhập chi tiết ngay.
                    var draftItem = items[0];
                    var virtualWin = new VirtualItemWindow(_masterService, draftItem) { Owner = this };
                    if (virtualWin.ShowDialog() == true)
                    {
                        _recentTracker?.Track(draftItem.BlockName);
                        LoadCatalog();
                    }
                }
                else
                {
                    // ≥2 fitting: THÊM NHANH thẳng vào catalog (giá trị trích tự động), sửa sau bằng
                    // Edit Properties — tránh mở hàng loạt dialog.
                    if (!_projectContext.HasActiveProject)
                    {
                        MessageBox.Show("Load a folder first.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }
                    // Export .dwg cho TỪNG block trước khi ghi catalog — nhánh này trước đây chỉ
                    // MergeIntoMaster nên item không có FilePath lẫn file .dwg; sang bản vẽ khác là
                    // "Insert Fitting Table" / "Insert to CAD" không load được view nào.
                    foreach (var it in items)
                    {
                        if (it.EntityType != "Block" || string.IsNullOrEmpty(it.BlockName)) continue;

                        // Nhúng đủ bộ attribute chuẩn TRƯỚC khi export, để file .dwg mang theo attribute
                        // (đồng nhất với nhánh Add đơn lẻ ở VirtualItemWindow).
                        try { _masterService.EmbedBimAttributesInDrawing(it); }
                        catch (Exception ex) { Debug.WriteLine($"{LOG_PREFIX} Lỗi embed attribute '{it.BlockName}': {ex.Message}"); }

                        it.FilePath = Path.Combine(_masterService.MasterLibraryFolder, it.BlockName + ".dwg");
                    }

                    var exportable = items.Where(i => i.EntityType == "Block" && !string.IsNullOrEmpty(i.BlockName)).ToList();
                    var pushResult = exportable.Count > 0
                        ? _masterService.PushBlocksFromCurrentDrawing(exportable)
                        : null;

                    // Block nào export hụt thì bỏ FilePath — thà rỗng còn hơn trỏ vào file không tồn tại.
                    int exportFailed = 0;
                    foreach (var it in exportable)
                    {
                        if (!string.IsNullOrEmpty(it.FilePath) && File.Exists(it.FilePath)) continue;
                        it.FilePath = "";
                        exportFailed++;
                    }

                    _masterService.MergeIntoMaster(items);
                    foreach (var it in items) _recentTracker?.Track(it.BlockName);
                    LoadCatalog();

                    string note = $"Added {items.Count} fitting(s).";
                    if (enriched > 0) note += $"\nFilled {enriched} fitting(s) from Vault (Part Number / Title / Description).";
                    if (exportable.Count > 0) note += $"\nExported {exportable.Count - exportFailed}/{exportable.Count} block(s) to the Project Folder.";
                    if (exportFailed > 0) note += $"\n⚠ {exportFailed} block(s) could not be exported to .dwg — reselect them and click \"Push Update\".";
                    note += "\n\nUse right-click → Edit Properties to fill in Title / Description, etc.";
                    MessageBox.Show(note, "Add from CAD", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                this.Show();
            }
        }

        // =========================================================
        // Add from Inventor — import fitting từ file .idw vào Project Folder đang mở. Trước đây nằm ở
        // tab Palette; nay gộp vào cửa sổ cạnh "Add from CAD". KHÔNG tự hỏi/tạo Project Folder — yêu
        // cầu Load Folder trước (khác behavior cũ ở tab). KHÔNG hỏi BOM Type nữa — mặc định HULL, user
        // đổi sau bằng right-click → Edit Properties trên grid.
        // =========================================================
        private async void BtnAddFromInventor_Click(object sender, RoutedEventArgs e)
        {
            if (!_projectContext.HasActiveProject)
            {
                MessageBox.Show("Load a folder first.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Cửa sổ 2 tab: chọn .idw từ Local HOẶC search trực tiếp trên Vault (tải về nếu chưa có local).
            var sourceWin = new IdwSourceWindow { Owner = this };
            if (sourceWin.ShowDialog() != true || sourceWin.SelectedIdwPaths.Length == 0) return;
            string[] idwPaths = sourceWin.SelectedIdwPaths;

            // KHÔNG hỏi BOM Type khi import (yêu cầu user) — mặc định HULL, đổi sau bằng
            // right-click → Edit Properties trên grid. Để mặc định HULL thay vì rỗng vì fitting rỗng
            // BOM_TYPE sẽ bị Hull BOM bỏ qua khi scan, dễ tưởng là quét sót.
            const string bomType = "HULL";

            // File từ Vault đã là latest (vừa tải); file Local vẫn refresh-to-latest như trước.
            const bool pullFromVault = true;
            string originalTitle = this.Title;
            BtnAddFromInventor.IsEnabled = false;
            Mouse.OverrideCursor = Cursors.AppStarting;
            var progress = new Progress<string>(msg => this.Title = $"MacGregor Fitting Table — {msg}");

            try
            {
                ImportResult result = await _fittingService.ImportIdwFilesAsync(idwPaths, bomType, pullFromVault, progress);
                ShowImportResultDialog("Import IDW", result);
                LoadCatalog();
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, "BtnAddFromInventor_Click", ex);
                MessageBox.Show($"Import error: {ex.Message}\n\nSee log: {FileLogger.LogPath}",
                    "Import IDW Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                Mouse.OverrideCursor = null;
                BtnAddFromInventor.IsEnabled = true;
                this.Title = originalTitle;
            }
        }

        /// <summary>
        /// Dialog kết quả import — CHỈ con số, không kèm đường dẫn log, không hỏi mở thư mục log.
        /// Chi tiết lỗi đã có sẵn trong plugin.log; user thường không cần và trước đây hộp thoại dài
        /// lê thê rồi còn bật thêm cửa sổ Explorer.
        /// </summary>
        private void ShowImportResultDialog(string title, ImportResult result)
        {
            string message = $"Success: {result.SuccessCount}";
            if (result.SkippedCount > 0) message += $"\nSkipped: {result.SkippedCount} (already in the project)";
            if (result.FailCount > 0) message += $"\nFailed:  {result.FailCount}";

            var icon = result.FailCount > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information;
            MessageBox.Show(message, $"{title} Result", MessageBoxButton.OK, icon);
        }

        // =========================================================
        // Copy to... — copy fitting(s) đang chọn (block .dwg + Accessories nhúng trong CatalogItem) sang
        // 1 Project Folder KHÁC, cập nhật FittingCatalog.json của dự án đó. Không đổi Project đang active.
        // =========================================================
        private void BtnCopyTo_Click(object sender, RoutedEventArgs e)
        {
            var selected = GridCatalog.SelectedItems.Cast<CatalogItem>().ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("Select item(s) to copy.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string targetFolder = PromptSelectProjectFolder();
            if (targetFolder == null) return;

            // Không cho copy vào chính Project Folder đang mở.
            if (_projectContext.HasActiveProject &&
                string.Equals(Path.GetFullPath(targetFolder).TrimEnd('\\'),
                              Path.GetFullPath(_masterService.MasterLibraryFolder).TrimEnd('\\'),
                              StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("Target folder is the same as the current Project Folder. Choose a different one.",
                    "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                var res = _masterService.CopyItemsToProjectFolder(selected, targetFolder);
                MessageBox.Show(
                    $"Copied {res.Item1} item(s) to:\n{targetFolder}\n\n" +
                    $"Block .dwg files copied: {res.Item2}\n" +
                    "Accessories were copied together with each fitting.\n" +
                    "The target project's FittingCatalog.json has been updated.",
                    "Copy to", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>Sub-BOM / Accessories — dùng chung cho Grid row context menu VÀ Category Sub
        /// Folder/Views context menu. Khi nhiều item đang chọn (multi-view của cùng 1 fitting, hoặc
        /// union nhiều Sub Folder), dùng item ĐẦU TIÊN làm representative (mirror pattern
        /// <c>rep = rows[r][0]</c> của InsertFittingTable cho trường hợp multi-view/fitting).</summary>
        private void BtnManageAccessory_Click(object sender, RoutedEventArgs e)
        {
            var selected = GridCatalog.SelectedItems.Cast<CatalogItem>().ToList();
            var rep = selected.FirstOrDefault();
            if (rep == null)
            {
                MessageBox.Show("Select item(s) first.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try
            {
                var accWin = new AccessoryManagerWindow(_masterService, rep) { Owner = this };
                if (accWin.ShowDialog() == true)
                {
                    _recentTracker?.Track(rep.BlockName);
                    LoadCatalog();
                }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        // =========================================================
        // Insert / Refresh
        // =========================================================
        private void BtnInsert_Click(object sender, RoutedEventArgs e) => InsertSelected();
        private void GridCatalog_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => InsertSelected();

        private void InsertSelected()
        {
            var selected = GridCatalog.SelectedItems.Cast<CatalogItem>().ToList();
            if (selected.Count == 0) return;

            var blockItems    = selected.Where(i => i.EntityType == "Block").ToList();
            var nonBlockItems = selected.Where(i => i.EntityType != "Block").ToList();

            foreach (var item in nonBlockItems)
                MessageBox.Show($"Cannot insert '{item.BlockName}' — entity type '{item.EntityType}' is not a Block.",
                    "Notice", MessageBoxButton.OK, MessageBoxImage.Information);

            if (blockItems.Count == 0) return;

            Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
            try
            {
                if (blockItems.Count == 1)
                {
                    // Single insert: giữ nguyên behavior (prompt riêng từng block)
                    _fittingService.InsertBlockFromLibrary(blockItems[0].FilePath, blockItems[0].BlockName);
                    _recentTracker?.Track(blockItems[0].BlockName);
                }
                else
                {
                    // Multi-insert: 1 prompt duy nhất, trải theo extents
                    _fittingService.InsertMultipleBlocksFromLibrary(blockItems);
                    foreach (var item in blockItems) _recentTracker?.Track(item.BlockName);
                }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        // =========================================================
        // Insert Fitting Table — chèn bảng lưới TOÀN BỘ fitting trong Project (hoặc trong Category
        // đang chọn trên TreeCategories, nếu có). Sau khi chèn, báo luôn đường dẫn file chẩn đoán .txt
        // (kích thước + kiểm tra overlap từng view) để user gửi lại đánh giá thay vì phải chụp màn hình.
        // =========================================================
        private void BtnInsertFittingTable_Click(object sender, RoutedEventArgs e)
        {
            if (!_projectContext.HasActiveProject)
            {
                MessageBox.Show("No active project. Load a folder first.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Nếu user đang chọn 1 Category cụ thể trên TreeCategories (khác "All Fittings"), chỉ lấy
            // fitting trong category đó — mirror đúng logic ApplyFilters().
            IEnumerable<CatalogItem> candidateSource = _fullCatalog;
            if (TreeCategories.SelectedItem is CategoryNode selectedNode && selectedNode.CategoryName != "All Fittings")
                candidateSource = selectedNode.Items;

            var projectItems = candidateSource.Where(i => i.EntityType == "Block").ToList();
            if (projectItems.Count == 0)
            {
                MessageBox.Show("No fitting in the selected category.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Title bảng suy từ BOM Type của CHÍNH đám fitting đang chèn, không lấy tên node đang chọn:
            // chọn Sub Folder thì tên node là "001 - Tên (Part ID)", không chọn gì thì rơi về tên Project
            // Folder (rỗng thì thành "Fitting Table - ()"). Lấy theo BOM Type thì bảng nào cũng ra đúng
            // "FITTING IN HULL" / "FITTING IN EQUIPMENT" bất kể user đang đứng ở đâu trên cây.
            var buckets = projectItems.Select(BomBucketOf).Distinct().ToList();
            string tableTitle;
            if (buckets.Count == 1 && buckets[0] == "HULL") tableTitle = "FITTING IN HULL";
            else if (buckets.Count == 1 && buckets[0] == "EQUIPMENT") tableTitle = "FITTING IN EQUIPMENT";
            else tableTitle = "FITTING TABLE";   // trộn nhiều loại (hoặc chưa gán BOM Type)

            Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
            try
            {
                // Chèn xong KHÔNG hiện dialog nào (theo yêu cầu user) — kể cả khi phát hiện view quá khổ:
                // nguyên nhân đã truy xong và tool đã tự xử lý (bỏ entity suy biến khi tính extents), nên
                // cảnh báo chỉ còn gây phiền. Dữ liệu chẩn đoán vẫn được ghi đầy đủ vào
                // <Project Folder>\FittingTableDiagnostics.txt và plugin.log để tra khi cần.
                _fittingService.InsertFittingTable(projectItems, tableTitle);
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e) => LoadCatalog();

        // =========================================================
        // Edit Properties — mở VirtualItemWindow ở chế độ edit cho item(s) đang chọn (Master fields)
        // Cho phép chọn nhiều item cùng lúc (cùng Name, khác View)
        // =========================================================
        private void BtnEditProperties_Click(object sender, RoutedEventArgs e)
        {
            var selected = GridCatalog.SelectedItems.Cast<CatalogItem>().ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("Select item(s) to edit.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Chỉ cho edit item được add từ CAD (Inventor block không sửa tay)
            if (selected.Any(i => i.Source == "Inventor"))
            {
                MessageBox.Show("Inventor items are managed by the import process and cannot be edited here.\nDeselect Inventor items and try again.",
                    "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                // Mốc POS Hull PHẢI chụp TRƯỚC khi sửa: nếu user đổi BOM Type của chính fitting đang giữ số
                // nhỏ nhất (vd 001) sang Equipment thì sau đó số nhỏ nhất còn lại là 002 — lấy mốc sau khi
                // sửa sẽ giữ nguyên cái lỗ đó thay vì kéo cả dãy về 001.
                int? hullBaseBefore = GetHullBasePos();
                var bucketBefore = selected.ToDictionary(i => i, i => BomBucketOf(i));

                VirtualItemWindow editWin = selected.Count == 1
                    ? new VirtualItemWindow(_masterService, selected[0], isEditMode: true)
                    : new VirtualItemWindow(_masterService, selected);
                editWin.Owner = this;
                if (editWin.ShowDialog() == true)
                {
                    ResetOrderForBucketChanged(selected, bucketBefore);
                    RenumberHullSequential(hullBaseBefore ?? 1);
                    RenumberEquipmentOrder();   // nhóm Equipment cũng phải khép lỗ khi có fitting rời đi
                    LoadCatalog();
                }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        // =========================================================
        // Edit Pos Num — sửa ProjectPosNum, ghi thẳng vào catalog của Project Folder đang active.
        // =========================================================
        private void BtnEditPosNum_Click(object sender, RoutedEventArgs e)
        {
            if (!_projectContext.HasActiveProject)
            {
                MessageBox.Show("No active project. Load a folder first.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var selected = GridCatalog.SelectedItems.Cast<CatalogItem>().ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("Select item(s) to edit.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                var dlg = new EditPosNumDialog(selected, _fullCatalog) { Owner = this };
                if (dlg.ShowDialog() == true)
                {
                    _masterService.MergeIntoMaster(selected);
                    ApplyPosEditAsReorder(selected);
                    foreach (var it in selected) _recentTracker?.Track(it.BlockName);
                    LoadCatalog();
                }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        /// <summary>
        /// Sửa POS của fitting Hull = **đưa fitting đó tới vị trí mang số đó**, rồi đánh lại POS cho TOÀN
        /// BỘ nhóm Hull thành dãy liên tục. Thay cho việc bấm ▲/▼ hàng chục lần: chọn cụm, gõ vị trí mong
        /// muốn, cả cụm nhảy tới đó và giữ nguyên thứ tự tương đối bên trong.
        ///
        /// Hai hành vi, phân biệt bằng chính con số user gõ:
        /// - Sửa fitting ĐẦU TIÊN → **đổi mốc bắt đầu**: giữ nguyên thứ tự, đánh lại từ số vừa gõ
        ///   (đúng quy trình "gán số start mong muốn" lúc bỏ nút Auto-Assign Pos).
        /// - Còn lại → **DỜI** cụm tới vị trí ứng với số đó (kẹp trong khoảng hợp lệ), mốc bắt đầu giữ nguyên.
        ///
        /// Đánh lại cả trước lẫn sau chính là phương án (2) user chọn: dãy POS luôn liên tục, không còn
        /// cảnh sửa 1 ô rồi đẻ ra trùng ngoài ý muốn ở các fitting phía sau.
        /// KHÔNG áp cho Equipment: 1 Part ID ở đó có thể mang nhiều POS khác nhau theo panel.
        /// </summary>
        private void ApplyPosEditAsReorder(List<CatalogItem> edited)
        {
            try
            {
                var hullEdited = edited.Where(IsHullItem).ToList();
                if (hullEdited.Count == 0 || _fullCatalog == null) return;

                int newPos;
                if (!int.TryParse((hullEdited[0].ProjectPosNum ?? "").Trim(), out newPos)) return;

                // Toàn bộ nhóm Hull, gom theo Sub Folder (1 Part ID = 1 fitting, nhiều view), theo thứ tự cây.
                var groups = _fullCatalog
                    .Where(IsHullItem)
                    .GroupBy(SubFolderKeyOf, StringComparer.OrdinalIgnoreCase)
                    .OrderBy(g => g.Min(i => i.CategorySortOrder ?? int.MaxValue))
                    .Select(g => g.ToList())
                    .ToList();
                if (groups.Count == 0) return;

                var editedKeys = new HashSet<string>(hullEdited.Select(SubFolderKeyOf), StringComparer.OrdinalIgnoreCase);
                var moving = groups.Where(g => editedKeys.Contains(SubFolderKeyOf(g[0]))).ToList();
                var others = groups.Where(g => !editedKeys.Contains(SubFolderKeyOf(g[0]))).ToList();
                if (moving.Count == 0) return;

                // Mốc bắt đầu = POS nhỏ nhất của các fitting KHÔNG bị sửa (giữ "start from" user đã đặt).
                int basePos = newPos;
                var otherPos = others.Select(g => ParsePos(g[0].ProjectPosNum)).Where(p => p.HasValue)
                                     .Select(p => p.Value).ToList();
                if (otherPos.Count > 0) basePos = otherPos.Min();

                List<List<CatalogItem>> finalOrder;
                bool editingFirst = groups.IndexOf(moving[0]) == 0;
                if (editingFirst)
                {
                    // Đổi mốc: thứ tự giữ nguyên, cả dãy chạy lại từ số vừa gõ.
                    basePos = newPos;
                    finalOrder = groups;
                }
                else
                {
                    int target = newPos - basePos;
                    if (target < 0) target = 0;
                    if (target > others.Count) target = others.Count;

                    finalOrder = new List<List<CatalogItem>>(others);
                    finalOrder.InsertRange(target, moving);
                }

                int written = WriteHullSequence(finalOrder, basePos);
                Debug.WriteLine($"{LOG_PREFIX} ApplyPosEditAsReorder: {(editingFirst ? "đổi mốc" : "dời cụm")} → đánh lại POS " +
                                $"{basePos:D3}..{(basePos + finalOrder.Count - 1):D3} ({written} item đổi).");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} ApplyPosEditAsReorder lỗi (bỏ qua): {ex.Message}");
            }
        }

        /// <summary>Nhóm BOM Type của 1 item — khớp cách <c>CatalogJsonStore</c> và cây Categories gom nhóm.</summary>
        private static string BomBucketOf(CatalogItem item)
        {
            string type = (item?.BomType ?? "").Trim().ToUpperInvariant();
            if (type == "PANEL" || type == "EQUIPMENT") return "EQUIPMENT";
            if (type == "DETAIL" || type == "HULL") return "HULL";
            return "OTHER";
        }

        /// <summary>
        /// Fitting vừa bị đổi BOM Type = fitting MỚI của nhóm đích: xoá `CategorySortOrder` + `ProjectPosNum`
        /// rồi merge, để <c>CatalogJsonStore</c> cấp lại số theo đúng luật của nhóm đó —
        /// Hull nối tiếp số lớn nhất (xuống cuối danh sách), Equipment chèn theo alphabet.
        ///
        /// Không xoá thì item mang theo số của nhóm CŨ: sang Hull thì chen vào giữa dãy và trùng POS với
        /// fitting đang đứng đó; sang Equipment thì lẫn số thứ tự với các fitting khác.
        /// </summary>
        private void ResetOrderForBucketChanged(List<CatalogItem> edited, Dictionary<CatalogItem, string> bucketBefore)
        {
            try
            {
                var moved = edited.Where(i => bucketBefore.ContainsKey(i) && bucketBefore[i] != BomBucketOf(i)).ToList();
                if (moved.Count == 0) return;

                // KHÔNG để null rồi trông chờ CatalogJsonStore cấp lại: `MergeItems` có bước copy-forward
                // `CategorySortOrder` từ bản ghi CŨ trong file khi giá trị mới là null (thêm ở BE để item
                // dựng lại không nhảy vị trí) — nên số cũ được khôi phục y nguyên, fitting đổi Type xong
                // vẫn nằm đúng chỗ cũ với POS cũ. Phải TÍNH và GÁN THẲNG số cuối của nhóm đích.
                foreach (var group in moved.GroupBy(SubFolderKeyOf, StringComparer.OrdinalIgnoreCase))
                {
                    string bucket = BomBucketOf(group.First());

                    int nextOrder = 0;
                    int nextPos = 0;
                    foreach (var item in _fullCatalog)
                    {
                        if (BomBucketOf(item) != bucket) continue;
                        if (moved.Contains(item)) continue;                 // bỏ chính đám vừa đổi

                        if (item.CategorySortOrder.HasValue && item.CategorySortOrder.Value > nextOrder)
                            nextOrder = item.CategorySortOrder.Value;

                        int p;
                        if (int.TryParse((item.ProjectPosNum ?? "").Trim(), out p) && p > nextPos) nextPos = p;
                    }
                    nextOrder++;
                    nextPos++;

                    foreach (var item in group)
                    {
                        item.CategorySortOrder = nextOrder;
                        // POS chỉ có nghĩa "số thứ tự" ở nhóm Hull; sang Equipment thì POS là số theo panel,
                        // để trống cho luồng Scan tự đánh.
                        item.ProjectPosNum = bucket == "HULL" ? nextPos.ToString("D3") : "";
                    }

                    Debug.WriteLine($"{LOG_PREFIX} Đổi nhóm '{group.Key}' → {bucket}: order {nextOrder}, POS {(bucket == "HULL" ? nextPos.ToString("D3") : "(trống)")}.");
                }

                // MergeItems chèn CHÍNH các object này vào catalog rồi mới cấp số, nên giá trị mới được ghi
                // thẳng lên chúng — _fullCatalog dùng lại được ngay ở bước RenumberHullSequential kế tiếp.
                _masterService.MergeIntoMaster(moved);
                Debug.WriteLine($"{LOG_PREFIX} ResetOrderForBucketChanged: {moved.Count} item đổi nhóm BOM → cấp lại số ở nhóm mới.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} ResetOrderForBucketChanged lỗi (bỏ qua): {ex.Message}");
            }
        }

        /// <summary>Ghi POS + thứ tự cây cho danh sách Sub Folder Hull đã sắp xong. Trả về số item đổi giá trị.</summary>
        private int WriteHullSequence(List<List<CatalogItem>> orderedGroups, int basePos)
        {
            var changed = new List<CatalogItem>();
            for (int i = 0; i < orderedGroups.Count; i++)
            {
                string posText = (basePos + i).ToString("D3");
                foreach (var it in orderedGroups[i])
                {
                    bool diff = it.ProjectPosNum != posText || it.CategorySortOrder != i + 1;
                    it.ProjectPosNum = posText;
                    it.CategorySortOrder = i + 1;   // thứ tự cây bám theo POS
                    if (diff) changed.Add(it);
                }
            }

            if (changed.Count > 0) _masterService.MergeIntoMaster(changed);
            return changed.Count;
        }

        /// <summary>Các Sub Folder Hull hiện có, theo đúng thứ tự đang hiển thị trên cây.</summary>
        private List<List<CatalogItem>> GetHullGroupsInTreeOrder()
        {
            if (_fullCatalog == null) return new List<List<CatalogItem>>();
            return _fullCatalog
                .Where(IsHullItem)
                .GroupBy(SubFolderKeyOf, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Min(i => i.CategorySortOrder ?? int.MaxValue))
                .Select(g => g.ToList())
                .ToList();
        }

        /// <summary>POS nhỏ nhất đang dùng trong nhóm Hull — mốc bắt đầu của dãy.</summary>
        private int? GetHullBasePos()
        {
            if (_fullCatalog == null) return null;
            var all = _fullCatalog.Where(IsHullItem)
                                  .Select(i => ParsePos(i.ProjectPosNum))
                                  .Where(p => p.HasValue).Select(p => p.Value).ToList();
            return all.Count > 0 ? all.Min() : (int?)null;
        }

        /// <summary>
        /// Đánh lại POS Hull liên tục từ <paramref name="basePos"/>, giữ nguyên thứ tự hiện tại.
        /// Dùng sau khi Edit Properties đổi BOM Type: fitting rời khỏi nhóm Hull sẽ để lại LỖ trong dãy
        /// (đổi fitting đang giữ 001 sang Equipment thì Hull còn 002, 003…) — phải kéo cả dãy lên để giữ
        /// đúng mốc bắt đầu cũ. Chiều ngược lại (Equipment → Hull) thì item mới vào cũng được cấp số trong
        /// dãy thay vì mang POS cũ của Equipment sang gây trùng.
        /// </summary>
        private void RenumberHullSequential(int basePos)
        {
            try
            {
                var groups = GetHullGroupsInTreeOrder();
                if (groups.Count == 0) return;

                int written = WriteHullSequence(groups, basePos);
                if (written > 0)
                    Debug.WriteLine($"{LOG_PREFIX} RenumberHullSequential: {basePos:D3}..{(basePos + groups.Count - 1):D3} ({written} item đổi).");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} RenumberHullSequential lỗi (bỏ qua): {ex.Message}");
            }
        }

        /// <summary>
        /// Đánh lại **Order No.** (`CategorySortOrder`) của nhóm Equipment thành 1..N theo thứ tự hiện tại.
        /// Cần khi có fitting RỜI nhóm Equipment (đổi BOM Type sang Hull): số cũ để lại lỗ, và Order No.
        /// hiển thị trên cây lẫn cột đầu của Equipment BOM sẽ nhảy cóc.
        /// KHÔNG đụng `ProjectPosNum` — bên Equipment đó là POS theo từng panel, không phải số thứ tự.
        /// </summary>
        private void RenumberEquipmentOrder()
        {
            try
            {
                if (_fullCatalog == null) return;

                var groups = _fullCatalog
                    .Where(i => BomBucketOf(i) == "EQUIPMENT")
                    .GroupBy(SubFolderKeyOf, StringComparer.OrdinalIgnoreCase)
                    .OrderBy(g => g.Min(i => i.CategorySortOrder ?? int.MaxValue))
                    .ToList();
                if (groups.Count == 0) return;

                var changed = new List<CatalogItem>();
                int order = 1;
                foreach (var g in groups)
                {
                    foreach (var it in g)
                    {
                        if (it.CategorySortOrder != order) { it.CategorySortOrder = order; changed.Add(it); }
                    }
                    order++;
                }

                if (changed.Count == 0) return;
                _masterService.MergeIntoMaster(changed);
                Debug.WriteLine($"{LOG_PREFIX} RenumberEquipmentOrder: 1..{order - 1} ({changed.Count} item đổi).");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} RenumberEquipmentOrder lỗi (bỏ qua): {ex.Message}");
            }
        }

        /// <summary>Khoá Sub Folder trên cây: Part ID, thiếu thì Block Name.</summary>
        private static string SubFolderKeyOf(CatalogItem item)
        {
            return !string.IsNullOrWhiteSpace(item.PartNumber) ? item.PartNumber : (item.BlockName ?? "");
        }

        private static int? ParsePos(string pos)
        {
            int n;
            return int.TryParse((pos ?? "").Trim(), out n) ? n : (int?)null;
        }

        /// <summary>Item thuộc nhóm Hull/Detail — nhóm duy nhất có POS đánh tuần tự theo thứ tự cây.</summary>
        private static bool IsHullItem(CatalogItem item) => BomBucketOf(item) == "HULL";

        // =========================================================
        // Edit View Type — sửa IsPlanView/CountPlanViewOnly, ghi thẳng vào catalog.
        // Chỉ áp dụng Block-type (Accessory không có khái niệm "view").
        // =========================================================
        private void BtnEditViewType_Click(object sender, RoutedEventArgs e)
        {
            if (!_projectContext.HasActiveProject)
            {
                MessageBox.Show("No active project. Load a folder first.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var selected = GridCatalog.SelectedItems.Cast<CatalogItem>().Where(i => i.EntityType == "Block").ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("Select Block-type item(s) to edit (Edit View Type doesn't apply to Accessories).",
                    "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                var dlg = new EditViewTypeDialog(selected) { Owner = this };
                if (dlg.ShowDialog() == true)
                {
                    _masterService.MergeIntoMaster(selected);
                    foreach (var it in selected) _recentTracker?.Track(it.BlockName);
                    LoadCatalog();
                }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        // =========================================================
        // Remove from Project — xoá vĩnh viễn khỏi FittingCatalog.json của Project Folder đang active
        // =========================================================
        private void BtnRemoveFromMaster_Click(object sender, RoutedEventArgs e)
        {
            var selected = GridCatalog.SelectedItems.Cast<CatalogItem>().ToList();
            if (selected.Count == 0) return;

            if (MessageBox.Show($"Permanently remove {selected.Count} item(s) from this Project?",
                "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            try
            {
                _masterService.RemoveFromMaster(selected.Select(s => s.BlockName));
                LoadCatalog();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        // =========================================================
        // Push Update — Wblock block từ drawing đang mở GHI ĐÈ file .dwg trong Master Library.
        // Khác với "Redefine Blocks" (drawing -> drawing khác đang mở): Push Update là drawing -> file .dwg trong Library.
        // =========================================================
        private void BtnUpdateLibrary_Click(object sender, RoutedEventArgs e)
        {
            var selected = GridCatalog.SelectedItems.Cast<CatalogItem>().ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("Select item(s) in the grid first.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Chỉ áp dụng cho item type Block (Accessory/Virtual không có .dwg để ghi đè).
            // KHÔNG lọc theo FilePath: item thêm bằng "Add from CAD" hàng loạt có FilePath rỗng, mà đó
            // chính là những item CẦN Push nhất — service sẽ tự cấp đường dẫn theo quy ước.
            var blockItems = selected.Where(i => i.EntityType == "Block" && !string.IsNullOrEmpty(i.BlockName)).ToList();
            if (blockItems.Count == 0)
            {
                MessageBox.Show("No Block-type items selected (Push Update only applies to Block entries).",
                    "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var confirm = MessageBox.Show(
                $"Push current drawing definition of {blockItems.Count} block(s) back to the Project Folder?\n\n" +
                "This will OVERWRITE the .dwg file(s) in the Project Folder with the block definition\n" +
                "from the currently open drawing.",
                "Confirm Push Update", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                var result = _masterService.PushBlocksFromCurrentDrawing(blockItems);

                // Item nào vừa được service cấp FilePath theo quy ước thì phải GHI LẠI vào catalog —
                // nếu không, file .dwg có tồn tại nhưng catalog vẫn rỗng FilePath và lần sau vẫn hỏng.
                var newlyPathed = blockItems.Where(i => !string.IsNullOrEmpty(i.FilePath) && File.Exists(i.FilePath)).ToList();
                if (newlyPathed.Count > 0) _masterService.MergeIntoMaster(newlyPathed);

                // Invalidate preview cache cho tất cả item user vừa Push (file .dwg vừa thay đổi)
                foreach (var it in blockItems) _previewService.InvalidatePreview(it);
                // Đẩy các block update thành công vào danh sách Recently
                if (result?.Updated != null)
                {
                    foreach (var name in result.Updated) _recentTracker?.Track(name);
                }
                ShowPushUpdateResult(result);
                LoadCatalog();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // =========================================================
        // Sync — đồng bộ property của catalog xuống drawing đang mở.
        // =========================================================
        private void BtnSyncToDrawing_Click(object sender, RoutedEventArgs e)
        {
            var selected = GridCatalog.SelectedItems.Cast<CatalogItem>().ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("Select item(s) in the grid first.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var blockItems = selected.Where(i => i.EntityType == "Block" && !string.IsNullOrEmpty(i.BlockName)).ToList();
            if (blockItems.Count == 0)
            {
                MessageBox.Show("No Block-type items selected (Sync only applies to Block entries).",
                    "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var confirm = MessageBox.Show(
                $"Sync catalog properties for {blockItems.Count} block(s) to the current drawing?\n\n" +
                "Updates both block definitions (AttributeDefinitions) and all existing\n" +
                "INSERT instances (AttributeReferences) in the current drawing.",
                "Confirm Sync to Drawing", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                var result = _masterService.SyncPropertiesFromCatalogToDrawing(blockItems);
                ShowPushUpdateResult(result, "Sync to Drawing Result");
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ShowPushUpdateResult(Models.FittingManagement.PushUpdateResult result, string title = "Push Update Result")
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"✓ Updated:  {result.SuccessCount}");
            sb.AppendLine($"⚠ Skipped:  {result.SkippedCount}  (block not in current drawing)");
            sb.AppendLine($"✗ Failed:   {result.FailCount}");

            if (result.NotFoundInDrawing.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("── Not found in drawing ──");
                foreach (var n in result.NotFoundInDrawing.Take(8)) sb.AppendLine($"  • {n}");
                if (result.NotFoundInDrawing.Count > 8) sb.AppendLine($"  ... and {result.NotFoundInDrawing.Count - 8} more");
            }

            if (result.Errors.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("── Errors ──");
                foreach (var err in result.Errors.Take(8)) sb.AppendLine(err);
                if (result.Errors.Count > 8) sb.AppendLine($"  ... and {result.Errors.Count - 8} more (see log).");
            }

            var icon = result.FailCount > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information;
            MessageBox.Show(sb.ToString(), title, MessageBoxButton.OK, icon);
        }
    }
}
