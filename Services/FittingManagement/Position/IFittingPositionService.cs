using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Position
{
    /// <summary>
    /// Hợp đồng cho nghiệp vụ gán Position (spec mục 4.2).
    ///
    /// Quy trình 2 bước — LUÔN Plan trước, Apply sau:
    ///   1. <see cref="PlanSequential"/> / <see cref="PlanAutoNumber"/> — tính toán thuần, không
    ///      đụng bản vẽ. Nếu <see cref="PositionPlan.HasConflict"/> thì View hỏi user trước.
    ///   2. <see cref="Apply"/> — ghi xuống bản vẽ (NOD + Xrecord của MỌI view block).
    /// </summary>
    public interface IFittingPositionService
    {
        /// <summary>
        /// Lập kế hoạch cho MỘT nhóm BOM: gán <paramref name="startPosition"/> cho fitting ĐẦU
        /// TIÊN trong <paramref name="selected"/>, các fitting sau đánh số tăng dần.
        ///
        /// <paramref name="allGroups"/> là phạm vi dò trùng — caller phải truyền vào các fitting
        /// CÙNG nhóm BOM. Muốn xử lý vùng chọn nằm ở nhiều nhóm thì dùng
        /// <see cref="PlanSequentialAcrossGroups"/>.
        ///
        /// Kế hoạch LUÔN liệt kê đầy đủ <see cref="PositionPlan.ConflictGroups"/> dù
        /// <paramref name="handling"/> là gì — View cần danh sách đó để cảnh báo.
        /// </summary>
        PositionPlan PlanSequential(IList<FittingGroup> selected, IList<FittingGroup> allGroups,
            string startPosition, DuplicateHandling handling);

        /// <summary>
        /// Như <see cref="PlanSequential"/> nhưng chịu được vùng chọn nằm ở NHIỀU nhóm BOM.
        ///
        /// Position của Hull và Panel là hai dãy số ĐỘC LẬP — Hull 01,02,03 và Panel 01,02,03 tồn
        /// tại song song, trùng số giữa hai nhóm KHÔNG phải xung đột. Vì vậy hàm này chia vùng
        /// chọn theo <see cref="FittingGroup.BomType"/>, đánh số RIÊNG cho từng nhóm (mỗi nhóm đều
        /// bắt đầu từ <paramref name="startPosition"/>) và chỉ dò trùng trong nội bộ nhóm, rồi gộp
        /// lại thành MỘT kế hoạch để ghi trong một transaction.
        ///
        /// Hệ quả cần nói cho user biết: chọn lẫn 2 nhóm rồi nhập "005" sẽ sinh ra HAI dòng cùng
        /// mang số 005 — đúng theo thiết kế, không phải lỗi.
        /// </summary>
        PositionPlan PlanSequentialAcrossGroups(IList<FittingGroup> selected,
            IList<FittingGroup> allGroups, string startPosition, DuplicateHandling handling);

        /// <summary>
        /// Lập kế hoạch đánh số tự động từ <paramref name="startFrom"/> cho
        /// <paramref name="groups"/> (dùng cho Fittings In Equipment — spec mục 4.2).
        ///
        /// <paramref name="onlyEmpty"/> = true thì CHỈ điền fitting chưa có Position, không đụng
        /// số user đã gán — dùng khi đánh số tự động lúc đổi bộ lọc, tránh xoá dữ liệu ngoài ý muốn.
        /// </summary>
        PositionPlan PlanAutoNumber(IList<FittingGroup> groups, int startFrom, int digits, bool onlyEmpty);

        /// <summary>
        /// Ghi kế hoạch xuống bản vẽ. Position được ghi cho TẤT CẢ view block của mỗi fitting
        /// (mọi view chia sẻ cùng 1 Position), vào cả NOD lẫn Xrecord trên block.
        /// Trả về số fitting đã cập nhật.
        /// </summary>
        int Apply(Database db, PositionPlan plan);
    }
}
