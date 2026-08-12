using System.Collections.Generic;

namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>Vai trò của 1 thay đổi Position — quyết định màu hiển thị trên grid.</summary>
    public enum PositionChangeKind
    {
        /// <summary>Không tô màu.</summary>
        None = 0,

        /// <summary>Nhóm user CHỦ ĐỘNG chọn để gán số — tô 🔵 XANH.</summary>
        Primary = 1,

        /// <summary>Dòng bị ĐẨY số vì trùng với nhóm được chọn — tô 🔴 ĐỎ.</summary>
        Bumped = 2
    }

    /// <summary>Một thay đổi Position của 1 fitting.</summary>
    public class PositionChange
    {
        public FittingGroup Group { get; set; }
        public string OldPosition { get; set; }
        public string NewPosition { get; set; }
        public PositionChangeKind Kind { get; set; }
    }

    /// <summary>
    /// Kế hoạch gán Position — kết quả TÍNH TOÁN THUẦN, chưa ghi gì xuống bản vẽ.
    ///
    /// Tách plan khỏi apply để: (1) hỏi user trước khi ghi khi phát hiện trùng số,
    /// (2) tô màu grid theo đúng những gì sắp/đã đổi, (3) test được logic mà không cần AutoCAD.
    /// </summary>
    public class PositionPlan
    {
        public List<PositionChange> Changes { get; set; } = new List<PositionChange>();

        /// <summary>
        /// Các số Position bị trùng giữa nhóm được chọn và fitting khác. Rỗng = không xung đột,
        /// áp dụng được ngay mà không cần hỏi user.
        /// </summary>
        public List<string> ConflictPositions { get; set; } = new List<string>();

        /// <summary>Có xung đột cần hỏi user không.</summary>
        public bool HasConflict => ConflictPositions.Count > 0;

        /// <summary>Thông báo lỗi nếu kế hoạch không hợp lệ (số nhập sai...). Null = hợp lệ.</summary>
        public string Error { get; set; }

        public bool IsValid => string.IsNullOrEmpty(Error);
    }
}
