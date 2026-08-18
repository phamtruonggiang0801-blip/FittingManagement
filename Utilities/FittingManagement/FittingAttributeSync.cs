using System;
using System.Diagnostics;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Đẩy <see cref="FittingRecord"/> xuống 10 attribute chuẩn của block (định nghĩa + mọi instance).
    ///
    /// **Vì sao phải gom về một chỗ:** attribute là BẢN SAO hiển thị, sync MỘT CHIỀU từ NOD xuống.
    /// Trước đây mỗi đường ghi tự làm lấy — và `FittingPositionService.Apply` thì QUÊN HẲN, nên gán
    /// Position xong thì NOD có số mới còn attribute POS_NUM trên bản vẽ vẫn là số cũ. Hậu quả:
    /// bước dò lệch báo gần như MỌI fitting đều lệch, che mất những trường hợp lệch thật.
    ///
    /// Lỗi ở đây KHÔNG được làm hỏng cả thao tác: dữ liệu gốc (NOD + Xrecord) đã lưu xong,
    /// attribute chỉ là bản sao nên hỏng thì log rồi đi tiếp.
    /// </summary>
    public static class FittingAttributeSync
    {
        private const string LOG_PREFIX = "[FittingAttributeSync]";

        /// <summary>Đẩy record xuống attribute. Bỏ qua im lặng nếu block không tồn tại.</summary>
        /// <param name="index">
        /// Bảng tra instance dựng sẵn — truyền vào khi gọi LẶP nhiều lần trong cùng transaction để
        /// khỏi duyệt lại toàn bộ BlockTable mỗi lần (xem <see cref="FittingBlockRefIndex"/>).
        /// </param>
        public static void Push(Transaction tr, Database db, BlockTableRecord btr, FittingRecord rec,
                                FittingBlockRefIndex index = null)
        {
            if (btr == null || rec == null || string.IsNullOrWhiteSpace(rec.BlockName)) return;

            try
            {
                CatalogItem item = ToCatalogItem(rec);
                FittingBlockUtility.EmbedCatalogProperties(btr, tr, item);
                FittingBlockUtility.SyncAttributeReferences(db, tr, rec.BlockName, item, index);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} Đẩy attribute cho '{rec.BlockName}' LỖI (bỏ qua): {ex.Message}");
            }
        }

        /// <summary>
        /// Ánh xạ sang <see cref="CatalogItem"/> — dạng mà FittingBlockUtility nhận.
        /// Tên field lệch nhau nên phải ánh xạ tay: PartCompleteId→PartNumber, Name→Title,
        /// Position→ProjectPosNum.
        /// </summary>
        public static CatalogItem ToCatalogItem(FittingRecord r) => new CatalogItem
        {
            EntityType = "Block",
            BlockName = r.BlockName,
            PartNumber = r.PartCompleteId ?? "",
            Title = r.Name ?? "",
            Description = r.Description ?? "",
            Material = r.Material ?? "",
            Mass = r.Mass ?? "",
            Revision = r.Revision ?? "",
            Designer = r.Designer ?? "",
            UoM = r.UoM ?? "",
            BomType = r.BomType ?? "",
            ProjectPosNum = r.Position ?? ""
        };
    }
}
