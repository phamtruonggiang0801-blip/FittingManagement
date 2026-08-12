using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Import
{
    /// <summary>
    /// Chuyển <see cref="CatalogItem"/> (định dạng cũ, do các luồng Import/Add hiện có dựng ra)
    /// thành <see cref="FittingRecord"/> rồi ghi vào bản vẽ — NOD catalog + Xrecord trên block.
    ///
    /// Đặt riêng thành 1 lớp để MỌI luồng nạp fitting đều dùng chung 1 đường ghi:
    ///   - Add from CAD        → <c>PickFeaturesFromCad()</c> → writer này
    ///   - Import từ Inventor  → <c>PublishToCentralLibrary()</c> → writer này
    ///   - Import từ Drawing   → tương tự
    /// Nhờ vậy không phải viết lại logic đọc thuộc tính block vốn đã chạy ổn định.
    /// </summary>
    public interface IFittingRecordWriter
    {
        /// <summary>
        /// Ghi FittingRecord cho từng item (định danh block qua <see cref="CatalogItem.BlockName"/>).
        ///
        /// Định danh được giữ ỔN ĐỊNH qua nhiều lần import:
        ///   - Block đã có record  → giữ nguyên FittingGuid và BlockGuid, chỉ cập nhật thuộc tính.
        ///   - Cùng PartNumber với fitting đã có → dùng lại FittingGuid đó (các view gom về 1 fitting).
        ///   - Còn lại → sinh mới cả hai.
        ///
        /// Trả về số record đã ghi.
        /// </summary>
        int Write(Database db, IEnumerable<CatalogItem> items);
    }
}
