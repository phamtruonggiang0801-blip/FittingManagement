using System.Collections.Generic;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// CRUD cho file <c>db_&lt;project&gt;_&lt;drawing&gt;.json</c> đặt cạnh file .dwg, và gộp nhiều
    /// file lại để tổng hợp cả dự án.
    /// </summary>
    public interface IFittingBomDatabaseService
    {
        /// <summary>Đường dẫn file JSON của một bản vẽ. Rỗng nếu bản vẽ chưa từng được lưu.</summary>
        string ResolveDatabasePath(string drawingPath, string projectName);

        /// <summary>Đọc file JSON; chưa có file thì trả về một database RỖNG (không ném lỗi).</summary>
        FittingBomDatabase Load(string databasePath);

        /// <summary>Ghi đè file JSON.</summary>
        void Save(string databasePath, FittingBomDatabase database);

        /// <summary>
        /// Ghi (các) container vào database: đã có tên đó thì SỬA, chưa có thì TẠO MỚI
        /// (user chốt 2026-08-14C — upsert, không giữ lịch sử phiên bản).
        /// Tự cập nhật <c>CreatedDate</c> / <c>ModifiedDate</c>.
        /// </summary>
        void UpsertContainers(FittingBomDatabase database, IEnumerable<BomContainer> containers,
                              IEnumerable<BomItemLine> items);

        /// <summary>Xoá một container khỏi database. Trả false nếu không tìm thấy.</summary>
        bool DeleteContainer(FittingBomDatabase database, string kind, string name);

        /// <summary>
        /// Đối chiếu file JSON đã lưu với NOD của bản vẽ đang mở — chạy khi mở lại bản vẽ
        /// (user chốt 2026-08-14L: *"khi tắt cad, mở lại thì palette sẽ load dữ liệu trên json sau đó
        /// kiểm tra đồng bộ với database trên drawing"*).
        ///
        /// Chỉ SO SÁNH, không sửa gì — quyết định lấy bên nào là của user.
        /// </summary>
        /// <param name="nodRecords">Catalog hiện tại của bản vẽ (đọc từ NOD).</param>
        BomDatabaseSyncResult Reconcile(FittingBomDatabase database, IEnumerable<FittingRecord> nodRecords);

        /// <summary>
        /// Gộp nhiều file JSON thành MỘT tập dữ liệu phẳng để pivot. Container trùng tên giữa 2 file
        /// được ghi vào <see cref="BomMergeResult.Conflicts"/> để leader tự quyết — KHÔNG tự cộng dồn,
        /// KHÔNG tự lấy bản mới (user chốt 2026-08-14C).
        /// </summary>
        BomMergeResult Merge(IEnumerable<string> databasePaths);
    }
}
