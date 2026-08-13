using System;
using System.Collections.Generic;
using System.Diagnostics;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Catalog fitting của bản vẽ — NGUỒN DỮ LIỆU GỐC, thay thế FittingCatalog.json.
    ///
    /// Lưu ở NamedObjectsDictionary (cấp Database) nên lệnh PURGE KHÔNG đụng tới. Đây là điều
    /// bắt buộc cho mô hình template drawing: template luôn chứa nhiều block chưa được Insert
    /// ra model space; nếu chỉ lưu Xrecord trên block thì một lệnh PURGE là mất sạch.
    ///
    /// Key của mỗi entry = <see cref="FittingRecord.BlockGuid"/> — 1 entry cho MỖI view block,
    /// KHÔNG phải FittingGuid (1 fitting có nhiều view). Gom nhóm theo FittingGuid làm trên bộ nhớ.
    ///
    /// Mọi I/O catalog phải đi qua class này — tránh mỗi nơi tự mở dictionary lệch logic
    /// (cùng vai trò mà CatalogJsonStore từng đảm nhiệm cho file JSON).
    /// </summary>
    public static class FittingCatalogStore
    {
        private const string LOG_PREFIX = "[FittingCatalogStore]";

        /// <summary>Tên sub-dictionary trong NamedObjectsDictionary của bản vẽ.</summary>
        public const string CATALOG_DICT_NAME = "MCG_FITTING_CATALOG";

        #region Truy cập dictionary

        /// <summary>
        /// Lấy dictionary catalog.
        /// <paramref name="forWrite"/> = false và bản vẽ chưa từng có catalog thì trả null
        /// (bản vẽ chưa dùng tool bao giờ); = true thì mở ForWrite và tạo nếu thiếu.
        /// </summary>
        private static DBDictionary GetCatalogDict(Transaction tr, Database db, bool forWrite)
        {
            if (db == null) return null;
            var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId,
                forWrite ? OpenMode.ForWrite : OpenMode.ForRead);
            return FittingXrecordCodec.GetOrCreateSubDictionary(tr, nod, CATALOG_DICT_NAME, forWrite);
        }

        #endregion

        #region Read

        /// <summary>
        /// Đọc toàn bộ catalog. Trả list rỗng nếu bản vẽ chưa có catalog — KHÔNG throw.
        /// Entry hỏng JSON bị bỏ qua im lặng (đã log trong codec), không làm hỏng cả lần đọc.
        /// </summary>
        public static List<FittingRecord> ReadAll(Transaction tr, Database db)
        {
            var result = new List<FittingRecord>();

            DBDictionary dict = GetCatalogDict(tr, db, forWrite: false);
            if (dict == null)
            {
                Debug.WriteLine($"{LOG_PREFIX} Bản vẽ chưa có catalog '{CATALOG_DICT_NAME}'.");
                return result;
            }

            foreach (DBDictionaryEntry entry in dict)
            {
                FittingRecord rec = FittingXrecordCodec.Read<FittingRecord>(tr, dict, entry.Key);
                if (rec == null) continue;

                // Key là sự thật — nếu payload thiếu BlockGuid (bản ghi lỗi) thì lấy lại từ key.
                if (string.IsNullOrEmpty(rec.BlockGuid)) rec.BlockGuid = entry.Key;
                result.Add(rec);
            }

            Debug.WriteLine($"{LOG_PREFIX} ReadAll: {result.Count} record.");
            return result;
        }

        /// <summary>Đọc 1 record theo BlockGuid. Trả null nếu không có.</summary>
        public static FittingRecord Read(Transaction tr, Database db, string blockGuid)
        {
            if (string.IsNullOrEmpty(blockGuid)) return null;
            DBDictionary dict = GetCatalogDict(tr, db, forWrite: false);
            return FittingXrecordCodec.Read<FittingRecord>(tr, dict, blockGuid);
        }

        #endregion

        #region Write

        /// <summary>
        /// Upsert 1 record vào catalog (key = BlockGuid). Tự tạo catalog dictionary nếu bản vẽ
        /// chưa có. Ném <see cref="ArgumentException"/> nếu record thiếu BlockGuid — thiếu key
        /// thì không thể lưu, và nuốt lỗi ở đây sẽ khiến dữ liệu mất im lặng.
        /// </summary>
        /// <param name="protectedBlockId">
        /// BlockTableRecord của fitting, nếu có. Được gắn làm hard pointer để block KHÔNG bị PURGE
        /// xoá mất — xem <see cref="FittingXrecordCodec.Write{T}(Transaction, DBDictionary, string, T, ObjectId)"/>.
        /// </param>
        public static void Upsert(Transaction tr, Database db, FittingRecord record,
            ObjectId protectedBlockId = default(ObjectId))
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            if (string.IsNullOrEmpty(record.BlockGuid))
                throw new ArgumentException("FittingRecord thiếu BlockGuid — không có key để lưu.", nameof(record));

            DBDictionary dict = GetCatalogDict(tr, db, forWrite: true);
            FittingXrecordCodec.Write(tr, dict, record.BlockGuid, record, protectedBlockId);
            FittingDataChangedNotifier.Notify();
        }

        /// <summary>
        /// Upsert nhiều record trong cùng 1 lần mở dictionary. Trả về số record đã ghi.
        /// Tự gộp thông báo — chỉ bắn 1 sự kiện Changed cho cả lô.
        /// </summary>
        public static int UpsertMany(Transaction tr, Database db, IEnumerable<FittingRecord> records)
        {
            if (records == null) return 0;

            int count = 0;
            using (FittingDataChangedNotifier.Batch())
            {
                DBDictionary dict = GetCatalogDict(tr, db, forWrite: true);
                foreach (FittingRecord rec in records)
                {
                    if (rec == null || string.IsNullOrEmpty(rec.BlockGuid)) continue;
                    FittingXrecordCodec.Write(tr, dict, rec.BlockGuid, rec);
                    count++;
                }
                if (count > 0) FittingDataChangedNotifier.Notify();
            }

            Debug.WriteLine($"{LOG_PREFIX} UpsertMany: đã ghi {count} record.");
            return count;
        }

        /// <summary>Xoá record khỏi catalog theo BlockGuid. Trả true nếu thật sự có xoá.</summary>
        public static bool Remove(Transaction tr, Database db, string blockGuid)
        {
            if (string.IsNullOrEmpty(blockGuid)) return false;

            DBDictionary dict = GetCatalogDict(tr, db, forWrite: false);
            if (dict == null || !dict.Contains(blockGuid)) return false;

            if (!dict.IsWriteEnabled) dict.UpgradeOpen();
            dict.Remove(blockGuid);
            FittingDataChangedNotifier.Notify();
            Debug.WriteLine($"{LOG_PREFIX} Đã xoá record BlockGuid={blockGuid}.");
            return true;
        }

        #endregion

        #region Ghi đồng thời 2 nơi

        /// <summary>
        /// ĐÂY LÀ ĐƯỜNG GHI CHUẨN — mọi thay đổi dữ liệu fitting nên đi qua method này.
        ///
        /// Ghi record vào CẢ HAI nơi trong cùng 1 transaction (spec mục 2.2):
        ///   1. NOD catalog  — nguồn gốc, sống sót PURGE
        ///   2. Xrecord trên block — bản tự mô tả, đi theo block khi copy sang bản vẽ khác
        ///
        /// Gọi riêng lẻ <see cref="Upsert"/> hoặc <see cref="FittingBlockXrecord.Write"/> sẽ làm
        /// 2 nơi lệch nhau — chỉ làm vậy khi thật sự chỉ muốn động vào một bên.
        /// </summary>
        public static void Save(Transaction tr, Database db, BlockTableRecord btr, FittingRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));

            // Truyền ObjectId của block để entry NOD giữ hard pointer ⇒ block không purge được.
            Upsert(tr, db, record, btr?.ObjectId ?? ObjectId.Null);

            if (btr != null) FittingBlockXrecord.Write(tr, btr, record);
        }

        /// <summary>
        /// Rà lại và gắn hard pointer chống purge cho những entry còn thiếu.
        ///
        /// Cần bước tự vá này vì entry có thể được ghi ở lúc chưa biết block (import khi block chưa
        /// tồn tại, reconcile hàng loạt, hoặc dữ liệu do bản cũ ghi ra). Chạy mỗi lần Scan nên
        /// catalog tự lành dần mà user không phải làm gì.
        ///
        /// CHỈ ghi lại entry nào thật sự thiếu pointer — ghi đè cả catalog mỗi lần scan là lãng phí
        /// và làm bản vẽ phình vô cớ.
        ///
        /// Trả về số entry vừa được bảo vệ thêm.
        /// </summary>
        public static int EnsureBlockProtection(Transaction tr, Database db)
        {
            DBDictionary dict = GetCatalogDict(tr, db, forWrite: false);
            if (dict == null) return 0;

            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);

            // Gom trước, ghi sau: sửa dictionary trong lúc đang duyệt nó là nguồn lỗi kinh điển.
            var toFix = new List<FittingRecord>();
            foreach (DBDictionaryEntry entry in dict)
            {
                if (FittingXrecordCodec.HasHardReference(tr, dict, entry.Key)) continue;

                FittingRecord rec = FittingXrecordCodec.Read<FittingRecord>(tr, dict, entry.Key);
                if (rec == null || string.IsNullOrEmpty(rec.BlockName)) continue;
                if (!bt.Has(rec.BlockName)) continue; // block không còn ⇒ không có gì để bảo vệ

                if (string.IsNullOrEmpty(rec.BlockGuid)) rec.BlockGuid = entry.Key;
                toFix.Add(rec);
            }

            if (toFix.Count == 0) return 0;

            // Gọi thẳng codec chứ KHÔNG qua Upsert: Upsert bắn sự kiện Changed, mà đây chỉ là vá
            // kỹ thuật (dữ liệu nghiệp vụ không đổi) — bắn ra sẽ khiến UI nạp lại ngay giữa lúc
            // đang scan, tức là đệ quy.
            DBDictionary writable = GetCatalogDict(tr, db, forWrite: true);
            foreach (FittingRecord rec in toFix)
            {
                FittingXrecordCodec.Write(tr, writable, rec.BlockGuid, rec, bt[rec.BlockName]);
            }

            Debug.WriteLine($"{LOG_PREFIX} Đã gắn chống purge cho {toFix.Count} block.");
            return toFix.Count;
        }

        #endregion

        #region Reconcile

        /// <summary>
        /// Đồng bộ NOD catalog với các block đang có trong bản vẽ — giải bài toán block đến từ
        /// bản vẽ KHÁC: khi user copy block sang, Xrecord đi theo block nhưng NOD entry thì không.
        ///
        /// Quét BlockTable, block nào có FittingRecord mà BlockGuid CHƯA có trong NOD thì đăng ký
        /// bổ sung. KHÔNG ghi đè entry đã có — NOD là nguồn gốc, thắng khi lệch (xem spec mục 2.2).
        ///
        /// Trả về số record vừa được đăng ký bổ sung.
        /// </summary>
        public static int ReconcileFromBlocks(Transaction tr, Database db)
        {
            List<FittingRecord> onBlocks = FittingBlockXrecord.ScanAll(tr, db);
            if (onBlocks.Count == 0) return 0;

            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (FittingRecord rec in ReadAll(tr, db))
            {
                if (!string.IsNullOrEmpty(rec.BlockGuid)) known.Add(rec.BlockGuid);
            }

            var missing = new List<FittingRecord>();
            foreach (FittingRecord rec in onBlocks)
            {
                if (string.IsNullOrEmpty(rec.BlockGuid) || known.Contains(rec.BlockGuid)) continue;
                missing.Add(rec);
            }

            if (missing.Count == 0)
            {
                Debug.WriteLine($"{LOG_PREFIX} Reconcile: NOD đã đầy đủ, không cần bổ sung.");
                return 0;
            }

            int written = UpsertMany(tr, db, missing);
            Debug.WriteLine($"{LOG_PREFIX} Reconcile: đăng ký bổ sung {written} record từ block ngoài.");
            return written;
        }

        #endregion
    }
}
