using System;
using System.Collections.Generic;
using System.Diagnostics;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Lưu/đọc nội dung Fitting Table ĐÃ VẼ dưới dạng Xrecord gắn trên chính bảng đó.
    ///
    /// **Vì sao cần:** trước đây vẽ bảng xong là mất dấu — sửa Position trên palette thì bảng đã
    /// vẽ vẫn nằm trên bản vẽ với số cũ, không ai biết. Có Xrecord này thì Scan trả lời được
    /// "bảng trên giấy có còn khớp catalog không", và palette đồng bộ lại được.
    ///
    /// Chỗ lưu: ExtensionDictionary của entity nền header (chính chỗ đã giữ
    /// <c>MCG_FITTING_TABLE_ROWS</c>), key riêng <see cref="TABLE_DATA_KEY"/>. Dùng lại
    /// <see cref="FittingXrecordCodec"/> nên payload cũng là JSON như mọi nơi khác.
    ///
    /// Đây là BẢN CHỤP, không phải nguồn gốc — nguồn gốc vẫn là NOD catalog. Lệch nhau thì catalog
    /// đúng, bảng là thứ cần vẽ lại.
    /// </summary>
    public static class FittingTableStore
    {
        private const string LOG_PREFIX = "[FittingTableStore]";

        /// <summary>Key Xrecord chứa toàn bộ nội dung bảng.</summary>
        public const string TABLE_DATA_KEY = "MCG_FITTING_TABLE_DATA";

        /// <summary>
        /// Ghi nội dung bảng lên <paramref name="anchor"/> (entity nền header).
        /// <paramref name="anchor"/> PHẢI đang mở ForWrite.
        /// </summary>
        public static void Save(Transaction tr, Entity anchor, FittingTableData data)
        {
            if (anchor == null || data == null) return;

            try
            {
                if (anchor.ExtensionDictionary == ObjectId.Null)
                {
                    if (!anchor.IsWriteEnabled) anchor.UpgradeOpen();
                    anchor.CreateExtensionDictionary();
                }

                var dict = (DBDictionary)tr.GetObject(anchor.ExtensionDictionary, OpenMode.ForWrite);
                FittingXrecordCodec.Write(tr, dict, TABLE_DATA_KEY, data);

                Debug.WriteLine($"{LOG_PREFIX} Đã lưu nội dung bảng '{data.Title}' — {data.Rows.Count} hàng.");
            }
            catch (Exception ex)
            {
                // Bảng đã vẽ xong rồi; không lưu được bản chụp thì mất khả năng dò lệch, KHÔNG
                // được để nó làm hỏng cả lần chèn.
                Debug.WriteLine($"{LOG_PREFIX} LỖI lưu nội dung bảng (bỏ qua): {ex.Message}");
            }
        }

        /// <summary>Đọc nội dung bảng gắn trên <paramref name="ent"/>. Null nếu entity không mang.</summary>
        public static FittingTableData Read(Transaction tr, Entity ent)
        {
            if (ent == null || ent.ExtensionDictionary == ObjectId.Null) return null;

            var dict = tr.GetObject(ent.ExtensionDictionary, OpenMode.ForRead) as DBDictionary;
            return FittingXrecordCodec.Read<FittingTableData>(tr, dict, TABLE_DATA_KEY);
        }

        /// <summary>
        /// Quét Model Space tìm MỌI Fitting Table đã vẽ.
        ///
        /// Chỉ những entity thật sự mang Xrecord mới được nhận — bảng vẽ bằng bản cũ (chưa có tính
        /// năng này) sẽ không xuất hiện, và đó là hành vi đúng: không có bản chụp thì không so được.
        /// </summary>
        public static List<FittingTableData> ReadAll(Transaction tr, Database db)
        {
            var found = new List<FittingTableData>();
            if (db == null) return found;

            try
            {
                var ms = (BlockTableRecord)tr.GetObject(
                    SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);

                foreach (ObjectId id in ms)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent == null || ent.ExtensionDictionary == ObjectId.Null) continue;

                    FittingTableData data = Read(tr, ent);
                    if (data != null) found.Add(data);
                }

                Debug.WriteLine($"{LOG_PREFIX} Tìm thấy {found.Count} Fitting Table đã vẽ trong bản vẽ.");
                return found;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI ReadAll (bỏ qua): {ex.Message}");
                return found;
            }
        }
    }
}
