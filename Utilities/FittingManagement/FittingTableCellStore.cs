using System;
using System.Diagnostics;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Gắn dữ liệu nguồn lên TỪNG Ô của Fitting Table đã vẽ.
    ///
    /// **Khác với <see cref="FittingTableStore"/>:** lớp kia lưu bản chụp CẢ BẢNG trên một entity
    /// (nền header) — đủ để so bảng với catalog, nhưng click vào một dòng chữ bất kỳ trong bảng
    /// thì không biết nó là gì. Lớp này gắn ngay trên chính ô đó: thuộc bảng nào, fitting nào,
    /// field nào, giá trị lúc vẽ là bao nhiêu.
    ///
    /// Nhờ vậy tab Properties chọn một dòng chữ trong bảng là đọc ra nguồn gốc của nó, và Scan
    /// đối chiếu được tới mức từng ô chứ không chỉ từng hàng.
    /// </summary>
    public static class FittingTableCellStore
    {
        private const string LOG_PREFIX = "[FittingTableCellStore]";

        /// <summary>Key Xrecord gắn trên entity của ô.</summary>
        public const string CELL_KEY = "MCG_FITTING_CELL";

        /// <summary>
        /// Gắn thẻ lên entity vừa tạo. Nuốt lỗi có chủ đích: bảng đã vẽ xong, không gắn được thẻ
        /// thì chỉ mất khả năng truy vết chứ không được làm hỏng cả lần chèn.
        /// </summary>
        public static void Tag(Transaction tr, ObjectId entId, FittingTableCellTag tag)
        {
            if (entId.IsNull || tag == null) return;

            try
            {
                var ent = tr.GetObject(entId, OpenMode.ForWrite) as Entity;
                if (ent == null) return;

                if (ent.ExtensionDictionary == ObjectId.Null) ent.CreateExtensionDictionary();

                var dict = (DBDictionary)tr.GetObject(ent.ExtensionDictionary, OpenMode.ForWrite);
                FittingXrecordCodec.Write(tr, dict, CELL_KEY, tag);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} Gắn thẻ ô LỖI (bỏ qua): {ex.Message}");
            }
        }

        /// <summary>Đọc thẻ trên entity. Null nếu entity không thuộc Fitting Table.</summary>
        public static FittingTableCellTag Read(Transaction tr, Entity ent)
        {
            if (ent == null || ent.ExtensionDictionary == ObjectId.Null) return null;

            var dict = tr.GetObject(ent.ExtensionDictionary, OpenMode.ForRead) as DBDictionary;
            return FittingXrecordCodec.Read<FittingTableCellTag>(tr, dict, CELL_KEY);
        }
    }
}
