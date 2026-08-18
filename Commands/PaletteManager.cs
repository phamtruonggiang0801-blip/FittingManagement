using System;
using System.Diagnostics;
using System.Drawing;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Windows;
using Exception = System.Exception;
using MCG_FittingManagement.Utilities.FittingManagement;
using MCG_FittingManagement.Views.FittingManagement;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MCG_FittingManagement.Commands
{
    /// <summary>
    /// Quản lý PaletteSet duy nhất của toàn plugin — Singleton.
    /// Đây là nguồn gốc duy nhất (Single Source of Truth) cho PaletteSet.
    /// Tất cả Command của các Module đều gọi qua class này.
    /// KHÔNG tạo PaletteSet ở bất kỳ file nào khác.
    /// </summary>
    public sealed class PaletteManager
    {
        #region Singleton

        private const string LOG_PREFIX = "[PaletteManager]";

        // Instance duy nhất — thread-safe với Lazy
        private static readonly Lazy<PaletteManager> _instance =
            new Lazy<PaletteManager>(() => new PaletteManager());

        /// <summary>Truy cập instance duy nhất của PaletteManager</summary>
        public static PaletteManager Instance => _instance.Value;

        // Constructor private — ngăn tạo instance từ bên ngoài
        private PaletteManager() { }

        #endregion

        #region Fields

        private PaletteSet _paletteSet;

        /// <summary>
        /// Đang tự đổi <c>Visible</c> lúc chuyển bản vẽ ⇒ KHÔNG ghi vào
        /// <see cref="FittingDocumentState.PaletteVisible"/>.
        ///
        /// Cờ này là mấu chốt của việc "nhớ palette có mở ở bản vẽ nào": thiếu nó thì thao tác tự
        /// ẩn của tool bị hiểu là user đóng palette, đi một vòng bản vẽ rồi quay lại là trạng thái
        /// sai bét.
        /// </summary>
        private bool _switchingDocument;

        /// <summary>
        /// GUID cố định — AutoCAD dùng để nhớ vị trí dock của palette.
        /// KHÔNG BAO GIỜ thay đổi giá trị này sau khi đã deploy.
        /// </summary>
        private static readonly Guid PaletteGuid =
            new Guid("2b80cfe9-c560-49d6-8a09-9d636260fcf2");
        #endregion

        #region Public Properties

        /// <summary>Kiểm tra PaletteSet đã được khởi tạo chưa</summary>
        public bool IsInitialized => _paletteSet != null;

        /// <summary>Kiểm tra PaletteSet đang hiển thị không</summary>
        public bool IsVisible => _paletteSet?.Visible ?? false;

        #endregion

        #region Public Methods

        /// <summary>
        /// Hiển thị PaletteSet. Tự động khởi tạo nếu chưa có.
        /// Đây là method duy nhất các Command cần gọi để mở UI.
        /// </summary>
        public void Show()
        {
            Debug.WriteLine($"{LOG_PREFIX} Yêu cầu hiển thị PaletteSet...");
            try
            {
                if (!IsInitialized)
                    Initialize();

                // Visible phải set TRƯỚC Dock — AutoCAD chỉ cho phép dock sau khi palette đã visible.
                _paletteSet.Visible = true;

                // Style phải set SAU Visible=true — AutoCAD có thể restore style cũ từ GUID cache
                // ngay khi palette trở thành visible, override những gì đã set trong Initialize().
                // Set lại mỗi lần Show() để đảm bảo không bị override.
                _paletteSet.Style = PaletteSetStyles.ShowAutoHideButton
                                  | PaletteSetStyles.ShowCloseButton
                                  | PaletteSetStyles.ShowTabForSingle
                                  | PaletteSetStyles.Snappable;

                _paletteSet.Dock = DockSides.Right;

                // User chủ động mở ⇒ ghi nhớ cho ĐÚNG bản vẽ này, để lát nữa quay lại thì tự mở.
                RememberVisibility(true);

                Debug.WriteLine($"{LOG_PREFIX} PaletteSet hiển thị THÀNH CÔNG — docked Right " +
                                $"(bản vẽ '{ActiveDocumentName()}').");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI khi hiển thị: {ex.Message}");
                throw;
            }
        }

        /// <summary>Ẩn PaletteSet nếu đang hiển thị</summary>
        public void Hide()
        {
            Debug.WriteLine($"{LOG_PREFIX} Yêu cầu ẩn PaletteSet...");
            if (IsInitialized)
            {
                _paletteSet.Visible = false;
                RememberVisibility(false); // user chủ động đóng ⇒ quay lại bản vẽ này vẫn đóng
                Debug.WriteLine($"{LOG_PREFIX} PaletteSet đã ẩn.");
            }
        }

        /// <summary>Bật/tắt hiển thị PaletteSet</summary>
        public void Toggle()
        {
            if (IsVisible) Hide();
            else Show();
        }

        #endregion

        #region AutoCAD Commands

        // PHẢI là static — AutoCAD PerDocumentCommandClass.Invoke gọi Activator.CreateInstance(type)
        // để tạo instance của class chứa [CommandMethod]. Singleton ctor private → crash
        // MissingMethodException nếu method là instance. Static method không cần instance.

        #endregion

        #region Private Methods

        /// <summary>
        /// Khởi tạo PaletteSet "Fitting Management" với 5 tab:
        /// Detail Manager / Fitting Manager / Export BOM / Properties / Block Utilities.
        /// Chỉ chạy 1 lần duy nhất trong vòng đời plugin.
        /// </summary>
        private void Initialize()
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu khởi tạo PaletteSet...");

            // 1. Tạo PaletteSet với GUID cố định
            _paletteSet = new PaletteSet("Fitting Management", PaletteGuid);

            // 2. Nạp 5 tab — PHẢI thực hiện TRƯỚC khi set Dock/Size.
            //
            //    Cấu trúc tab được thay TOÀN BỘ ở Phase 3 (xem .claude/FITTING_MANAGER_SPEC.md mục 4):
            //      - BỎ tab "Fitting Handle"  → BOM Export + Ballooning chuyển sang tab "Export BOM"
            //      - BỎ tab "Fitting Table"   → mở cửa sổ nay là nút "Fitting Database" trong Fitting Manager
            //      - THÊM Detail Manager / Fitting Manager / Export BOM / Properties
            //    FittingHandleView.cs và TemplateView.cs được GIỮ LẠI trong repo (không xoá) vì
            //    Phase 9 còn tái dùng logic BOM/Balloon trong đó — chỉ gỡ khỏi palette.
            //
            //    LƯU Ý: AutoCAD nhớ thứ tự/vị trí tab theo GUID của PaletteSet. User đã dùng bản cũ
            //    PHẢI Reset Palette mới thấy đúng cấu trúc mới — điều này đã được chấp nhận khi chốt
            //    spec (đổi thứ tự tab sau deploy là ngoại lệ có chủ đích, không phải sơ suất).
            _paletteSet.AddVisual("Detail Manager", new DetailManagerView());
            _paletteSet.AddVisual("Fitting Manager", new FittingManagerView());
            _paletteSet.AddVisual("Export BOM", new ExportBomView());
            _paletteSet.AddVisual("Properties", new PropertiesView());
            _paletteSet.AddVisual("Block Utilities", new BlockUtilitiesView());

            // Tab "Database" (2026-08-14I) — đọc/gộp các file db_*.json để tổng hợp BOM cả dự án.
            // PHẢI thêm CUỐI CÙNG: AutoCAD nhớ index tab theo GUID của PaletteSet, chèn vào giữa sẽ
            // xáo thứ tự của mọi user đang dùng bản cũ (CLAUDE.md §9 — "thứ tự tab KHÔNG đổi sau deploy").
            _paletteSet.AddVisual("Database", new DatabaseView());

            // Tab "Issues" (2026-08-14M) — kết quả nút Audit Project. Thêm SAU Database, vẫn giữ
            // nguyên tắc "tab mới luôn nối vào cuối" để không xáo index tab của user bản cũ.
            _paletteSet.AddVisual("Issues", new IssuesView());

            // 3. Thiết lập thuộc tính — SAU AddVisual
            // Style được set trong Show() sau Visible=true, không set ở đây.
            _paletteSet.DockEnabled = DockSides.Left | DockSides.Right;
            _paletteSet.Size = new Size(400, 600);
            _paletteSet.KeepFocus = true;

            // 4. Bám theo bản vẽ. Đăng ký ở đây (chứ không lúc plugin nạp) nên user chưa bao giờ
            //    mở palette thì plugin không can thiệp gì vào việc chuyển bản vẽ.
            HookDocumentEvents();

            Debug.WriteLine($"{LOG_PREFIX} PaletteSet khởi tạo THÀNH CÔNG — 5 tab đã đăng ký.");
        }

        #endregion

        #region Bám theo từng bản vẽ (per-document)

        /// <summary>
        /// Đăng ký các sự kiện để palette chỉ "thuộc về" bản vẽ đã mở nó.
        ///
        /// <c>StateChanged</c> bắt được cả trường hợp user bấm nút ✕ trên palette — đường đóng
        /// KHÔNG đi qua <see cref="Hide"/> nên thiếu nó thì tool tưởng palette vẫn đang mở.
        /// </summary>
        private void HookDocumentEvents()
        {
            DocumentCollection docs = AcadApp.DocumentManager;

            docs.DocumentActivated += OnDocumentActivated;
            docs.DocumentToBeDestroyed += OnDocumentToBeDestroyed;
            _paletteSet.StateChanged += OnPaletteStateChanged;

            Debug.WriteLine($"{LOG_PREFIX} Đã bám sự kiện document — palette theo từng bản vẽ.");
        }

        /// <summary>
        /// Chuyển bản vẽ: đặt lại tình trạng hiện/ẩn theo bản vẽ MỚI, rồi báo các View nạp lại dữ
        /// liệu của bản vẽ đó.
        /// </summary>
        private void OnDocumentActivated(object sender, DocumentCollectionEventArgs e)
        {
            if (!IsInitialized) return;

            bool wanted = FittingDocumentState.For(e.Document).PaletteVisible;
            Debug.WriteLine($"{LOG_PREFIX} Chuyển sang '{e.Document?.Name}' — palette {(wanted ? "MỞ" : "ẨN")}.");

            // Đổi Visible ở đây là tool tự làm, KHÔNG phải ý user ⇒ chặn ghi vào state.
            _switchingDocument = true;
            try
            {
                _paletteSet.Visible = wanted;
            }
            finally
            {
                _switchingDocument = false;
            }

            // Báo dù palette đang ẩn: user mở lại bằng MCG_Fitting thì nội dung phải sẵn sàng đúng
            // của bản vẽ mới, không phải dữ liệu còn sót của bản vẽ trước.
            FittingDocumentState.NotifyActiveDocumentChanged();
        }

        /// <summary>
        /// Đóng bản vẽ ⇒ vứt state. Quyết định đã chốt: mở lại file là bắt đầu từ đầu — giữa hai
        /// lần mở, file có thể đã đổi nên cache cũ là dữ liệu sai.
        /// </summary>
        private void OnDocumentToBeDestroyed(object sender, DocumentCollectionEventArgs e)
            => FittingDocumentState.Forget(e.Document);

        /// <summary>Bắt việc user tự bấm ✕ / mở lại palette — đường không đi qua Show()/Hide().</summary>
        private void OnPaletteStateChanged(object sender, PaletteSetStateEventArgs e)
        {
            if (_switchingDocument) return;

            if (e.NewState == StateEventIndex.Show) RememberVisibility(true);
            else if (e.NewState == StateEventIndex.Hide) RememberVisibility(false);
        }

        /// <summary>Ghi ý định của user cho bản vẽ đang hoạt động.</summary>
        private static void RememberVisibility(bool visible)
            => FittingDocumentState.Current.PaletteVisible = visible;

        private static string ActiveDocumentName()
            => AcadApp.DocumentManager?.MdiActiveDocument?.Name ?? "(không có)";

        #endregion
    }
}