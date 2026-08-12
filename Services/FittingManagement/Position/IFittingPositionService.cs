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
        /// Lập kế hoạch: gán <paramref name="startPosition"/> cho fitting ĐẦU TIÊN trong
        /// <paramref name="selected"/>, các fitting sau đánh số tăng dần.
        ///
        /// <paramref name="renumberDuplicates"/> = false chỉ PHÁT HIỆN trùng (điền
        /// <see cref="PositionPlan.ConflictPositions"/>) mà chưa xử lý — dùng cho lần gọi đầu để
        /// hỏi user. = true thì đẩy số các dòng trùng, đánh dấu <see cref="PositionChangeKind.Bumped"/>.
        /// </summary>
        PositionPlan PlanSequential(IList<FittingGroup> selected, IList<FittingGroup> allGroups,
            string startPosition, bool renumberDuplicates);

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
