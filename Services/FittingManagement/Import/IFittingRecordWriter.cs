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
        /// Phân loại item vừa pick thành 2 nhóm — block MỚI và block ĐÃ CÓ trong catalog.
        ///
        /// Gọi TRƯỚC <see cref="Write"/> để Command biết cần hỏi user điều gì: block mới thì hỏi
        /// "có quét Vault không", block đã có thì hỏi "có đồng bộ lại / add lại không". Không có
        /// bước này thì mọi lần Add đều quét Vault lại từ đầu và ghi đè im lặng.
        ///
        /// CHỈ ĐỌC — không mở transaction ghi, không đổi gì trong bản vẽ.
        /// </summary>
        FittingWriteScope Classify(Database db, IEnumerable<CatalogItem> items);

        /// <summary>
        /// Ghi FittingRecord cho từng item (định danh block qua <see cref="CatalogItem.BlockName"/>).
        ///
        /// Định danh được giữ ỔN ĐỊNH qua nhiều lần import:
        ///   - Block đã có record  → giữ nguyên FittingGuid và BlockGuid, chỉ cập nhật thuộc tính.
        ///   - Cùng PartNumber với fitting đã có → dùng lại FittingGuid đó (các view gom về 1 fitting).
        ///   - Còn lại → sinh mới cả hai.
        /// </summary>
        FittingWriteResult Write(Database db, IEnumerable<CatalogItem> items);
    }

    /// <summary>
    /// Kết quả phân loại của <see cref="IFittingRecordWriter.Classify"/>.
    /// Model thuần — Command dựa vào đây để quyết định hỏi user câu nào.
    /// </summary>
    public class FittingWriteScope
    {
        /// <summary>
        /// Block THẬT SỰ mới: không có entry NOD, cũng không mang Xrecord có dữ liệu.
        /// Nhóm này cần quét Vault mới có gì để hiển thị.
        /// </summary>
        public List<CatalogItem> NewItems { get; set; } = new List<CatalogItem>();

        /// <summary>
        /// Block **mang sẵn dữ liệu trong Xrecord** nhưng chưa có trong catalog của bản vẽ NÀY —
        /// điển hình là block vừa copy từ bản vẽ khác sang (mô hình template drawing).
        ///
        /// Nhóm này KHÔNG hỏi gì cả: dữ liệu đã đi theo block nên quét Vault là thừa (chậm, và có
        /// nguy cơ ghi đè bằng dữ liệu Vault mới hơn), còn cảnh báo "đã có trong catalog" thì sai
        /// vì ở bản vẽ này nó chưa hề có.
        /// </summary>
        public List<CatalogItem> CarriedItems { get; set; } = new List<CatalogItem>();

        /// <summary>Block đã có record ĐẦY ĐỦ metadata trong NOD — add lại chỉ có nghĩa là ghi đè.</summary>
        public List<CatalogItem> ExistingItems { get; set; } = new List<CatalogItem>();

        public bool HasNew => NewItems.Count > 0;
        public bool HasCarried => CarriedItems.Count > 0;
        public bool HasExisting => ExistingItems.Count > 0;
    }

    /// <summary>Kết quả một lần ghi. Model thuần.</summary>
    public class FittingWriteResult
    {
        /// <summary>Tổng số record đã ghi (cả mới lẫn ghi đè).</summary>
        public int Written { get; set; }

        /// <summary>
        /// BlockGuid của các view block ĐÃ TỒN TẠI từ trước và vừa bị ghi đè — dùng để chấm dấu
        /// vàng trên grid qua <c>FittingReAddMarker</c>.
        /// </summary>
        public List<string> ReAddedBlockGuids { get; set; } = new List<string>();
    }
}
