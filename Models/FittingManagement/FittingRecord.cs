using System.Collections.Generic;

namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>
    /// Bản ghi dữ liệu của MỘT view block fitting — đơn vị lưu trữ nhỏ nhất của hệ thống mới
    /// (thay thế <see cref="CatalogItem"/> + FittingCatalog.json).
    ///
    /// Được lưu ĐỒNG THỜI ở 2 nơi, cùng payload JSON:
    ///   1. NOD "MCG_FITTING_CATALOG" của bản vẽ, key = <see cref="BlockGuid"/> — NGUỒN GỐC,
    ///      sống sót qua lệnh PURGE (xem FittingCatalogStore).
    ///   2. Xrecord "MCG_FITTING_DATA" trong ExtensionDictionary của BlockTableRecord — bản tự
    ///      mô tả, đi theo block khi copy sang bản vẽ khác (xem FittingBlockXrecord).
    ///
    /// Model thuần — KHÔNG import namespace AutoCAD (CLAUDE.md §6).
    /// </summary>
    public class FittingRecord
    {
        #region Định danh 2 tầng

        /// <summary>
        /// GUID CHUNG cho mọi view block của cùng 1 fitting logic. Ví dụ CAS-0034664_tv/_sv/_fv
        /// đều mang cùng giá trị này. Dùng để gom về 1 dòng trên grid tab Fitting Manager.
        /// </summary>
        public string FittingGuid { get; set; }

        /// <summary>
        /// GUID RIÊNG của từng view block — cũng là KEY của entry trong NOD catalog.
        /// Dùng để zoom/highlight đúng view block trên bản vẽ.
        /// </summary>
        public string BlockGuid { get; set; }

        /// <summary>
        /// Loại view lấy từ Inventor lúc import ("tv" | "sv" | "fv" | ...). Rỗng nếu block không
        /// thuộc view nào (vd item thêm bằng Add from CAD).
        /// </summary>
        public string ViewType { get; set; }

        #endregion

        #region Tên

        /// <summary>Tên block thật trong BlockTable, đã gồm hậu tố view. Ví dụ "CAS-0034664_tv".</summary>
        public string BlockName { get; set; }

        /// <summary>
        /// Tên file gốc, ĐÃ BỎ hậu tố view. Ví dụ "CAS-0034664". Đây là giá trị hiển thị ở cột
        /// File Name trên tab Fitting Manager. Lưu tường minh thay vì parse ngược từ
        /// <see cref="BlockName"/> — vì tên block có thể bị GenerateUniqueBlockName thêm _1, _2.
        /// </summary>
        public string FileName { get; set; }

        #endregion

        #region Thuộc tính nghiệp vụ (hiển thị trên Properties pane)

        public string PartCompleteId { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Mass { get; set; }
        public string Material { get; set; }
        public string Designer { get; set; }
        public string Revision { get; set; }
        public string UoM { get; set; } = "pcs";

        /// <summary>Phân loại BOM: "HULL" | "EQUIPMENT". Quyết định fitting thuộc nhóm filter nào.</summary>
        public string BomType { get; set; }

        /// <summary>
        /// Số Position do user gán trên tab Fitting Manager. Rỗng = chưa gán.
        /// Với BomType = EQUIPMENT thì được đánh tự động từ "01".
        /// </summary>
        public string Position { get; set; }

        /// <summary>
        /// Fitting này ĐÃ được gắn balloon chưa (user chốt 2026-08-14N).
        ///
        /// Tính theo FITTING chứ không theo view block: một fitting có nhiều view (fv/tv/sv) nhưng
        /// **chỉ cần MỘT view được gắn** là coi như xong — các lần quét sau bỏ qua fitting này, không
        /// gắn thêm balloon nữa.
        ///
        /// Đây chỉ là CỜ, không phải bằng chứng: user có thể xoá đối tượng balloon trên bản vẽ mà cờ
        /// vẫn bằng true. Vì vậy bản thân balloon cũng mang metadata trỏ ngược về fitting, và
        /// <c>Audit Project</c> đối chiếu hai bên để phát hiện "đã đánh dấu nhưng balloon biến mất"
        /// (mã <c>BALLOON-MISSING</c>).
        /// </summary>
        public bool IsLabeled { get; set; }

        /// <summary>Nguồn gốc: "Inventor" | "CAD-Block" | "CAD-Linear".</summary>
        public string Source { get; set; }

        /// <summary>Ngày khởi tạo, format "yyyy-MM-dd HH:mm".</summary>
        public string CreatedDate { get; set; }

        #endregion

        #region Dữ liệu mở rộng

        /// <summary>
        /// Mọi iProperty/Vault field khác ngoài các field cố định ở trên. Chính field động này là
        /// lý do phải dùng Xrecord thay XData (XData giới hạn 255 ký tự/chuỗi).
        /// </summary>
        public Dictionary<string, string> ExtraProperties { get; set; } = new Dictionary<string, string>();

        public List<AccessoryItem> Accessories { get; set; } = new List<AccessoryItem>();

        #endregion
    }
}
