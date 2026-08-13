using System.Collections.Generic;

namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>
    /// Vai trò của 1 dòng sau thao tác Position — quyết định màu hiển thị trên grid.
    ///
    /// Quy ước màu: 🔵 **XANH = vừa được đánh số mới** · 🔴 **ĐỎ = ĐANG còn trùng số**.
    /// Màu nói về TRẠNG THÁI HIỆN TẠI của dòng, không phải về việc tool đã làm gì với nó — đỏ
    /// nghĩa là "chỗ này còn hỏng, phải dọn", nên dòng đã được đẩy số xong thì không còn đỏ nữa.
    /// </summary>
    public enum PositionChangeKind
    {
        /// <summary>Không tô màu.</summary>
        None = 0,

        /// <summary>Nhóm user CHỦ ĐỘNG chọn để gán số — tô 🔵 XANH.</summary>
        Primary = 1,

        /// <summary>
        /// Dòng bị ĐẨY số vì trùng với nhóm được chọn — cũng tô 🔵 XANH: nó vừa nhận số mới và
        /// KHÔNG còn trùng nữa. (Trước đây tô đỏ, nhưng như vậy đỏ vừa mang nghĩa "bị đổi" vừa
        /// mang nghĩa "đang hỏng" — hai thứ khác hẳn nhau.)
        /// </summary>
        Bumped = 2,

        /// <summary>
        /// Dòng ĐANG giữ số bị trùng mà user chọn "để sửa sau" — tô 🔴 ĐỎ.
        /// Không phải một thay đổi: Position của nó giữ nguyên, chỉ là dấu cảnh báo trên grid.
        /// </summary>
        Duplicated = 3
    }

    /// <summary>Cách xử lý các fitting KHÁC đang giữ số bị trùng với dải số sắp gán.</summary>
    public enum DuplicateHandling
    {
        /// <summary>
        /// Chỉ đánh số cho vùng chọn, ĐỂ NGUYÊN các dòng bị trùng — chấp nhận tồn tại số trùng,
        /// user tự sửa sau. Kế hoạch vẫn liệt kê đầy đủ dòng trùng trong
        /// <see cref="PositionPlan.ConflictGroups"/> để View cảnh báo.
        /// </summary>
        LeaveDuplicates = 0,

        /// <summary>Đánh số cho vùng chọn VÀ đẩy số các dòng bị trùng ra sau dải số đó.</summary>
        Renumber = 1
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

        /// <summary>
        /// Các fitting KHÁC đang giữ số bị trùng, kèm Position hiện tại của chúng.
        ///
        /// Cần cả đối tượng chứ không chỉ dãy số ở <see cref="ConflictPositions"/>: hộp thoại cảnh
        /// báo phải liệt kê File Name / Part ID / Name để user biết đích danh fitting nào bị đụng,
        /// chứ nhìn dãy số trần thì không đi tìm được.
        /// </summary>
        public List<FittingGroup> ConflictGroups { get; set; } = new List<FittingGroup>();

        /// <summary>Có xung đột cần hỏi user không.</summary>
        public bool HasConflict => ConflictGroups.Count > 0;

        /// <summary>Các thay đổi thuộc vùng chọn (tô xanh) — phần user chủ động yêu cầu.</summary>
        public List<PositionChange> PrimaryChanges =>
            Changes.FindAll(c => c.Kind == PositionChangeKind.Primary);

        /// <summary>Thông báo lỗi nếu kế hoạch không hợp lệ (số nhập sai...). Null = hợp lệ.</summary>
        public string Error { get; set; }

        public bool IsValid => string.IsNullOrEmpty(Error);
    }
}
