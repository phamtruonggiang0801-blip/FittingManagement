using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Sync
{
    /// <summary>
    /// Dò và xử lý LỆCH dữ liệu giữa catalog (NOD — nguồn gốc của tool) và attribute trên bản vẽ.
    ///
    /// **Vì sao cần:** attribute là bản sao hiển thị, tool sync một chiều xuống. User hoàn toàn có
    /// thể sửa tay bằng ATTEDIT hoặc bảng Properties của AutoCAD — trước đây những sửa đó bị ghi
    /// đè trong im lặng ở lần ghi kế tiếp. Nay: **phát hiện, báo, để user chọn hướng.**
    ///
    /// Quy ước chủ sở hữu dữ liệu:
    ///   • Position, BOM Type, định danh  → TOOL làm chủ (sửa qua palette)
    ///   • Part ID, Name, Description…    → VAULT làm chủ (kéo về bằng Sync from Vault)
    ///   • User sửa tay attribute         → KHÔNG ai làm chủ ⇒ hỏi user Push hay Pull
    /// </summary>
    public interface IFittingSyncService
    {
        /// <summary>
        /// Dò lệch cho <paramref name="groups"/>.
        ///
        /// **Hiệu năng** — chi phí tỉ lệ với số instance CỦA CÁC BLOCK FITTING, không phụ thuộc độ
        /// nặng của bản vẽ: dùng chỉ mục <c>GetBlockReferenceIds</c> của AutoCAD chứ KHÔNG duyệt
        /// model space. Vượt <paramref name="instanceLimit"/> thì bỏ qua và đánh dấu
        /// <see cref="FittingDriftReport.Skipped"/> — thà không kiểm còn hơn làm treo palette.
        /// </summary>
        FittingDriftReport Detect(Database db, IList<FittingGroup> groups, int instanceLimit);

        /// <summary>
        /// PUSH — ghi đè attribute trên bản vẽ theo catalog. Dùng khi công nhận tool là đúng.
        /// Trả về số fitting đã xử lý.
        /// </summary>
        int Push(Database db, IEnumerable<FittingDrift> drifts);

        /// <summary>
        /// PULL — cập nhật catalog theo giá trị đang có trên bản vẽ (công nhận sửa tay của user),
        /// rồi đẩy ngược xuống mọi instance để tất cả thống nhất.
        ///
        /// Bỏ qua drift có <see cref="FittingDrift.InstancesDisagree"/> — các instance mâu thuẫn
        /// nhau thì không biết lấy giá trị nào làm chuẩn.
        /// Trả về số fitting đã xử lý.
        /// </summary>
        int Pull(Database db, IEnumerable<FittingDrift> drifts);

        /// <summary>
        /// So MỌI Fitting Table đã vẽ trên bản vẽ với catalog hiện tại.
        ///
        /// Trả lời câu "bảng trên giấy có còn khớp dữ liệu không" — sửa Position trên palette xong
        /// thì bảng đã vẽ vẫn mang số cũ, trước đây không ai biết cho tới lúc in ra.
        ///
        /// Bảng vẽ bằng bản cũ (chưa lưu Xrecord nội dung) sẽ không xuất hiện — không có bản chụp
        /// thì không so được, và đoán bừa còn tệ hơn im lặng.
        /// </summary>
        List<FittingTableDiff> CompareDrawnTables(Database db, IList<FittingGroup> groups);
    }
}
