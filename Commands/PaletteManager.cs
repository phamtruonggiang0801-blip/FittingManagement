using System;
using System.Diagnostics;
using System.Drawing;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Windows;
using Exception = System.Exception;
using MCG_FittingManagement.Views.FittingManagement;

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
                Debug.WriteLine($"{LOG_PREFIX} PaletteSet hiển thị THÀNH CÔNG — docked Right.");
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

            // 3. Thiết lập thuộc tính — SAU AddVisual
            // Style được set trong Show() sau Visible=true, không set ở đây.
            _paletteSet.DockEnabled = DockSides.Left | DockSides.Right;
            _paletteSet.Size = new Size(400, 600);
            _paletteSet.KeepFocus = true;

            Debug.WriteLine($"{LOG_PREFIX} PaletteSet khởi tạo THÀNH CÔNG — 5 tab đã đăng ký.");
        }

        #endregion
    }
}