using System;
using System.Collections.Generic;
using System.Diagnostics;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Đọc/ghi <see cref="FittingRecord"/> trong ExtensionDictionary của BlockTableRecord.
    ///
    /// Đây là BẢN TỰ MÔ TẢ — dữ liệu đi theo block khi user copy block sang bản vẽ khác.
    /// KHÔNG phải nguồn gốc: nguồn gốc là NOD catalog (xem <see cref="FittingCatalogStore"/>),
    /// vì Xrecord ở đây sẽ bị PURGE xoá sạch nếu block chưa được Insert ra model space.
    /// Khi 2 nơi lệch nhau → NOD thắng.
    /// </summary>
    public static class FittingBlockXrecord
    {
        private const string LOG_PREFIX = "[FittingBlockXrecord]";

        /// <summary>Key của Xrecord trong ExtensionDictionary của BlockTableRecord.</summary>
        public const string DICT_KEY = "MCG_FITTING_DATA";

        #region Read

        /// <summary>
        /// Đọc record gắn trên <paramref name="btr"/>. Trả null nếu block không phải fitting
        /// (không có ExtensionDictionary hoặc không có key).
        /// </summary>
        public static FittingRecord Read(Transaction tr, BlockTableRecord btr)
        {
            if (btr == null || btr.ExtensionDictionary == ObjectId.Null) return null;

            var extDict = tr.GetObject(btr.ExtensionDictionary, OpenMode.ForRead) as DBDictionary;
            return FittingXrecordCodec.Read<FittingRecord>(tr, extDict, DICT_KEY);
        }

        /// <summary>Overload theo ObjectId của BlockTableRecord.</summary>
        public static FittingRecord Read(Transaction tr, ObjectId btrId)
        {
            if (btrId.IsNull) return null;
            return Read(tr, tr.GetObject(btrId, OpenMode.ForRead) as BlockTableRecord);
        }

        /// <summary>
        /// Quét TOÀN BỘ BlockTable, trả về mọi block có gắn FittingRecord.
        /// Bỏ qua block Layout (*Paper_Space…) và block ẩn danh (*U…) — không bao giờ là fitting.
        /// Dùng cho bước reconcile của <see cref="FittingCatalogStore"/> và cho Scan Fitting Table.
        /// </summary>
        public static List<FittingRecord> ScanAll(Transaction tr, Database db)
        {
            var result = new List<FittingRecord>();
            if (db == null) return result;

            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId btrId in bt)
            {
                var btr = tr.GetObject(btrId, OpenMode.ForRead) as BlockTableRecord;
                if (btr == null || btr.IsLayout || btr.IsAnonymous) continue;

                FittingRecord rec = Read(tr, btr);
                if (rec == null) continue;

                // Tên block là sự thật tại thời điểm quét — user có thể đã Rename Block sau khi
                // record được ghi, nên đồng bộ lại thay vì tin giá trị cũ trong Xrecord.
                rec.BlockName = btr.Name;
                result.Add(rec);
            }

            Debug.WriteLine($"{LOG_PREFIX} ScanAll: tìm thấy {result.Count} fitting block.");
            return result;
        }

        #endregion

        #region Write

        /// <summary>
        /// Ghi (upsert) record lên <paramref name="btr"/>. Tự tạo ExtensionDictionary nếu chưa có.
        /// <paramref name="btr"/> PHẢI đang mở ForWrite khi chưa có ExtensionDictionary.
        /// </summary>
        public static void Write(Transaction tr, BlockTableRecord btr, FittingRecord record)
        {
            if (btr == null) throw new ArgumentNullException(nameof(btr));
            if (record == null) throw new ArgumentNullException(nameof(record));

            if (btr.ExtensionDictionary == ObjectId.Null)
            {
                if (!btr.IsWriteEnabled) btr.UpgradeOpen();
                btr.CreateExtensionDictionary();
            }

            var extDict = (DBDictionary)tr.GetObject(btr.ExtensionDictionary, OpenMode.ForWrite);
            FittingXrecordCodec.Write(tr, extDict, DICT_KEY, record);
        }

        /// <summary>Xoá record khỏi block (không xoá block). Trả true nếu thật sự có xoá.</summary>
        public static bool Remove(Transaction tr, BlockTableRecord btr)
        {
            if (btr == null || btr.ExtensionDictionary == ObjectId.Null) return false;

            var extDict = (DBDictionary)tr.GetObject(btr.ExtensionDictionary, OpenMode.ForWrite);
            if (!extDict.Contains(DICT_KEY)) return false;

            extDict.Remove(DICT_KEY);
            Debug.WriteLine($"{LOG_PREFIX} Đã xoá record khỏi block '{btr.Name}'.");
            return true;
        }

        #endregion
    }
}
