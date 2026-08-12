using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Scan
{
    /// <summary>
    /// Hợp đồng cho chức năng **Scan Fitting Table** — nạp toàn bộ fitting của bản vẽ đang mở
    /// vào bộ nhớ để palette hiển thị.
    ///
    /// Nguồn dữ liệu là NOD catalog của chính bản vẽ (<see cref="Utilities.FittingManagement.FittingCatalogStore"/>),
    /// KHÔNG còn file JSON và KHÔNG còn Project Folder — "bản vẽ chính là database" (spec mục 1).
    /// </summary>
    public interface IFittingScanService
    {
        /// <summary>
        /// Scan bản vẽ được chỉ định: reconcile block "lạ" vào NOD → đọc toàn bộ catalog →
        /// gom nhóm theo FittingGuid. Có ghi vào database (bước reconcile) nên tự quản lý
        /// transaction và commit.
        /// </summary>
        FittingScanResult Scan(Database db);

        /// <summary>
        /// Scan bản vẽ đang active. Ném <see cref="System.InvalidOperationException"/> nếu không
        /// có bản vẽ nào đang mở — palette phải chặn trước khi gọi.
        /// </summary>
        FittingScanResult ScanActiveDocument();

        /// <summary>
        /// Gom danh sách record thành nhóm theo <see cref="FittingRecord.FittingGuid"/>.
        /// Tách riêng khỏi <see cref="Scan"/> để tái dùng khi lọc/refresh trên bộ nhớ mà không
        /// phải đọc lại database.
        /// </summary>
        List<FittingGroup> GroupByFitting(IEnumerable<FittingRecord> records);
    }
}
