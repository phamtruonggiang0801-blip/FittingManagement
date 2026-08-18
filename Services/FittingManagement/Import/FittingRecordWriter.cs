using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Import
{
    /// <summary>
    /// Chuyển CatalogItem → FittingRecord và ghi vào NOD catalog + Xrecord trên block.
    /// Xem <see cref="IFittingRecordWriter"/> cho vai trò và quy tắc định danh.
    /// </summary>
    public class FittingRecordWriter : IFittingRecordWriter
    {
        #region Fields

        private const string LOG_PREFIX = "[FittingRecordWriter]";

        #endregion

        #region Public Methods

        /// <summary>
        /// Phân loại item thành block MỚI / block ĐÃ CÓ. Chỉ đọc catalog, không ghi gì.
        /// </summary>
        public FittingWriteScope Classify(Database db, IEnumerable<CatalogItem> items)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));

            var scope = new FittingWriteScope();
            List<CatalogItem> list = ValidItems(items);
            if (list.Count == 0) return scope;

            try
            {
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    Dictionary<string, FittingRecord> byBlockName = ReadNodByBlockName(tr, db);

                    foreach (CatalogItem item in list)
                    {
                        byBlockName.TryGetValue(item.BlockName, out FittingRecord prior);

                        // "Đã có" = CÓ record trong NOD, bất kể record đó đủ hay thiếu metadata.
                        //
                        // Trước 2026-08-14K còn đòi thêm `HasMetadata(prior)`: record thiếu Part
                        // Complete ID thì rơi xuống nhánh dưới và bị hỏi "block mới, chưa có
                        // metadata" — trong khi nó ĐANG NẰM trong Fitting Manager. User chốt: cứ có
                        // trong Fitting Manager là báo "đã có, ghi đè không?"; muốn bổ sung metadata
                        // thì chọn ghi đè, không cần một nhánh riêng.
                        if (prior != null)
                        {
                            scope.ExistingItems.Add(item);
                            continue;
                        }

                        // Chưa có trong NOD nhưng dữ liệu đã có sẵn ở đâu đó — quét Vault là thừa.
                        // Hai nguồn:
                        //   1. Xrecord trên block (block copy từ bản vẽ khác — mô hình template).
                        //   2. CHÍNH item vừa dựng từ ATTRIBUTE của block lúc pick. Thiếu vế này là
                        //      lỗi user báo 2026-08-14K: "block đã có đủ trường dữ liệu nhưng vẫn
                        //      báo không có metadata" — vì trước đây chỉ soi NOD và Xrecord.
                        if (HasMetadata(ReadBlockRecord(tr, db, item.BlockName)) || HasMetadata(item))
                            scope.CarriedItems.Add(item);
                        else
                            scope.NewItems.Add(item);
                    }

                    tr.Commit();
                }

                Debug.WriteLine($"{LOG_PREFIX} Classify: {scope.NewItems.Count} block mới, " +
                                $"{scope.CarriedItems.Count} block mang sẵn dữ liệu, " +
                                $"{scope.ExistingItems.Count} block đã có trong catalog.");
                return scope;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Classify: {ex.Message}");
                throw;
            }
        }

        /// <summary>Ghi FittingRecord cho danh sách CatalogItem.</summary>
        public FittingWriteResult Write(Database db, IEnumerable<CatalogItem> items)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));

            var result = new FittingWriteResult();
            List<CatalogItem> list = ValidItems(items);

            if (list.Count == 0)
            {
                Debug.WriteLine($"{LOG_PREFIX} Không có item hợp lệ để ghi.");
                return result;
            }

            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu ghi {list.Count} item...");
            int written = 0;

            try
            {
                // Gộp thông báo — ghi N record mà bắn N sự kiện thì UI nạp lại N lần.
                using (FittingDataChangedNotifier.Batch())
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);

                    // Đọc catalog HIỆN CÓ 1 lần để tra lại định danh cũ, tránh sinh GUID mới mỗi
                    // lần import lại cùng 1 block (sẽ làm fitting bị nhân đôi trên grid).
                    var byBlockName = ReadNodByBlockName(tr, db);

                    var guidByGroupKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (FittingRecord r in byBlockName.Values)
                    {
                        RegisterGroupKeys(guidByGroupKey, r.PartCompleteId, r.FileName, r.FittingGuid);
                    }

                    foreach (CatalogItem item in list)
                    {
                        // Chụp TRƯỚC khi BuildRecord — sau lời gọi đó `byBlockName` đã được cập
                        // nhật nên không còn phân biệt được block cũ với block vừa thêm trong lô.
                        bool isReAdd = byBlockName.ContainsKey(item.BlockName);

                        // Block chưa có trong NOD nhưng mang sẵn Xrecord (copy từ bản vẽ khác) ⇒
                        // TÁI DÙNG định danh gốc của nó. Sinh GUID mới ở đây thì cùng một fitting
                        // sẽ mang hai FittingGuid khác nhau ở hai bản vẽ, phá vỡ mô hình template
                        // drawing — và đúng bằng cách mà bước Reconcile vẫn làm khi Scan.
                        FittingRecord carried = isReAdd ? null : ReadBlockRecord(tr, db, item.BlockName);

                        FittingRecord rec = BuildRecord(item, byBlockName, guidByGroupKey, carried);

                        if (isReAdd) result.ReAddedBlockGuids.Add(rec.BlockGuid);

                        // BTR có thể chưa/không tồn tại (item hình học thuần, hoặc block chưa được
                        // tạo). Vẫn ghi NOD — NOD là nguồn gốc, Xrecord trên block chỉ là bản sao.
                        BlockTableRecord btr = bt.Has(rec.BlockName)
                            ? tr.GetObject(bt[rec.BlockName], OpenMode.ForWrite) as BlockTableRecord
                            : null;

                        FittingCatalogStore.Save(tr, db, btr, rec);

                        SyncAttributes(tr, db, btr, item, rec);

                        // Cập nhật bảng tra để các item SAU trong cùng lô nhìn thấy định danh vừa cấp
                        // — nếu không, 3 view của cùng 1 fitting sẽ nhận 3 FittingGuid khác nhau.
                        byBlockName[rec.BlockName] = rec;
                        RegisterGroupKeys(guidByGroupKey, rec.PartCompleteId, rec.FileName, rec.FittingGuid);

                        written++;
                    }

                    tr.Commit();
                }

                result.Written = written;
                Debug.WriteLine($"{LOG_PREFIX} Ghi THÀNH CÔNG {written} record " +
                                $"({result.ReAddedBlockGuids.Count} add lại).");
                return result;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {ex.Message}");
                Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                throw; // KHÔNG swallow ở tầng Service (CLAUDE.md §8)
            }
        }

        #endregion

        #region Private Methods

        /// <summary>Catalog NOD hiện có, tra theo tên block.</summary>
        private static Dictionary<string, FittingRecord> ReadNodByBlockName(Transaction tr, Database db)
        {
            var map = new Dictionary<string, FittingRecord>(StringComparer.OrdinalIgnoreCase);
            foreach (FittingRecord r in FittingCatalogStore.ReadAll(tr, db))
            {
                if (!string.IsNullOrEmpty(r.BlockName)) map[r.BlockName] = r;
            }
            return map;
        }

        /// <summary>
        /// Đọc FittingRecord gắn trên chính block (bản đi theo block khi copy sang bản vẽ khác).
        /// Trả null nếu block không tồn tại hoặc không mang Xrecord.
        /// </summary>
        private static FittingRecord ReadBlockRecord(Transaction tr, Database db, string blockName)
        {
            if (string.IsNullOrWhiteSpace(blockName)) return null;

            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            if (!bt.Has(blockName)) return null;

            return FittingBlockXrecord.Read(tr, bt[blockName]);
        }

        /// <summary>
        /// Record có thật sự mang dữ liệu nghiệp vụ không. Dùng Part Complete ID làm thước đo:
        /// đó là field mà mọi luồng nạp (Vault, Inventor, bảng trên bản vẽ) đều phải điền được.
        /// </summary>
        private static bool HasMetadata(FittingRecord rec) =>
            rec != null && !string.IsNullOrWhiteSpace(rec.PartCompleteId);

        /// <summary>
        /// Item vừa dựng từ attribute của block đã mang sẵn dữ liệu chưa. Cùng thước đo với
        /// <see cref="HasMetadata(FittingRecord)"/> — Part Complete ID (ở CatalogItem là PartNumber).
        /// </summary>
        private static bool HasMetadata(CatalogItem item) =>
            item != null && !string.IsNullOrWhiteSpace(item.PartNumber);

        /// <summary>Bỏ item null / không có tên block — không có tên block thì không định danh được.</summary>
        private static List<CatalogItem> ValidItems(IEnumerable<CatalogItem> items) =>
            (items ?? Enumerable.Empty<CatalogItem>())
                .Where(i => i != null && !string.IsNullOrWhiteSpace(i.BlockName))
                .ToList();

        /// <summary>
        /// Đẩy dữ liệu vừa ghi xuống 10 attribute chuẩn của block (spec mục 2.3: Attribute là BẢN SAO
        /// hiển thị, sync MỘT CHIỀU từ nguồn gốc xuống — user sửa bằng ATTEDIT sẽ bị ghi đè).
        ///
        /// Cần thiết vì: (a) block hiện đúng thông tin trên bản vẽ, (b) luồng Export BOM (Phase 9)
        /// đọc BOM qua attribute chứ không qua Xrecord — thiếu bước này thì Phase 9 sẽ không thấy gì.
        ///
        /// Lỗi ở đây KHÔNG được làm hỏng cả lần ghi: dữ liệu gốc (NOD + Xrecord) đã lưu xong,
        /// attribute chỉ là bản sao nên hỏng thì log rồi đi tiếp.
        /// </summary>
        private static void SyncAttributes(Transaction tr, Database db, BlockTableRecord btr,
            CatalogItem item, FittingRecord rec)
        {
            if (btr == null || item == null) return;

            try
            {
                // Dùng giá trị CUỐI CÙNG của record — Position có thể được giữ lại từ bản ghi cũ
                // chứ không phải giá trị trong item.
                item.ProjectPosNum = rec.Position ?? "";

                // EmbedCatalogProperties: thêm/cập nhật AttributeDefinition trên BTR (định nghĩa).
                // PHẢI có bước này TRƯỚC khi SyncAttributeReferences, vì nếu tag mới thì instance
                // cũ chưa có AttributeReference tương ứng.
                try
                {
                    FittingBlockUtility.EmbedCatalogProperties(btr, tr, item);
                }
                catch (Exception ex1)
                {
                    Debug.WriteLine($"{LOG_PREFIX} EmbedCatalogProperties cho '{rec.BlockName}' lỗi (bỏ qua): {ex1.Message}");
                }

                // SyncAttributeReferences: đi duyệt MỌI BlockReference + tạo/update AttributeReference.
                // Hành động này có thể vướng lock hoặc object không mở đúng mode — nếu lỗi thì
                // CHỈ LOG mà không crash, vì attribute là bản sao (nguồn gốc đã lưu ở NOD/Xrecord).
                try
                {
                    FittingBlockUtility.SyncAttributeReferences(db, tr, rec.BlockName, item);
                }
                catch (Exception ex2)
                {
                    Debug.WriteLine($"{LOG_PREFIX} SyncAttributeReferences cho '{rec.BlockName}' lỗi (bỏ qua): {ex2.Message}");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} Sync attribute cho '{rec.BlockName}' LỖI NGOÀI: {ex.Message}");
            }
        }

        /// <summary>
        /// Các khoá dùng để gom view block về CÙNG một fitting, theo THỨ TỰ ƯU TIÊN.
        ///
        /// - `pn:<Part ID>`  — đúng nghiệp vụ nhất: các view của cùng 1 fitting luôn chung Part ID.
        /// - `file:<FileName>` — dự phòng: Part ID chỉ có khi block mang sẵn attribute PART_NUMBER
        ///   hoặc tra được Vault, mà thực tế nhiều block KHÔNG có. `CAS-0010334_tv/_sv/_fv` hiển
        ///   nhiên là cùng 1 fitting nên tên file đủ để gom.
        ///
        /// Trả về CẢ HAI khoá (không phải chỉ khoá đầu tiên) và mỗi record đăng ký cả hai. Nếu chỉ
        /// lấy 1 khoá thì gặp cảnh view đầu tra được Vault (có Part ID) còn view sau thì không, hai
        /// khoá lệch nhau ⇒ cùng 1 fitting lại bị tách thành 2 dòng.
        ///
        /// Rỗng nếu không suy ra được khoá nào ⇒ item được cấp FittingGuid riêng.
        /// </summary>
        private static List<string> GroupKeys(string partNumber, string fileName)
        {
            var keys = new List<string>(2);
            if (!string.IsNullOrWhiteSpace(partNumber)) keys.Add("pn:" + partNumber.Trim());
            if (!string.IsNullOrWhiteSpace(fileName)) keys.Add("file:" + fileName.Trim());
            return keys;
        }

        /// <summary>
        /// Đăng ký MỌI khoá của 1 fitting về cùng <paramref name="fittingGuid"/>.
        /// Khoá đã có thì giữ nguyên chủ cũ — fitting nào đăng ký trước thì giữ, tránh việc item
        /// sau cướp khoá của item trước rồi làm nhóm bị xé.
        /// </summary>
        private static void RegisterGroupKeys(Dictionary<string, string> map,
            string partNumber, string fileName, string fittingGuid)
        {
            if (string.IsNullOrEmpty(fittingGuid)) return;

            foreach (string key in GroupKeys(partNumber, fileName))
            {
                if (!map.ContainsKey(key)) map[key] = fittingGuid;
            }
        }

        /// <summary>
        /// Dựng FittingRecord từ CatalogItem, tái dùng định danh cũ nếu có.
        ///
        /// Ánh xạ tên field (CatalogItem → FittingRecord):
        ///   PartNumber → PartCompleteId   (Part ID, KHÔNG phải mã CAS)
        ///   Title      → Name             (cột "Name" trên grid, vd "Guide Assembly")
        ///   ProjectPosNum → Position
        /// </summary>
        private static FittingRecord BuildRecord(CatalogItem item,
            Dictionary<string, FittingRecord> byBlockName,
            Dictionary<string, string> guidByGroupKey,
            FittingRecord carried = null)
        {
            FittingIdentity.ParseBlockName(item.BlockName, out string fileName, out string viewType);

            // Ưu tiên NOD (nguồn gốc); không có thì dùng Xrecord đi theo block.
            if (!byBlockName.TryGetValue(item.BlockName, out FittingRecord prior)) prior = carried;

            string fittingGuid = prior?.FittingGuid;                 // block cũ → giữ nguyên
            if (string.IsNullOrEmpty(fittingGuid))
            {
                // Tra lần lượt theo thứ tự ưu tiên: Part ID trước, tên file sau.
                foreach (string key in GroupKeys(item.PartNumber, fileName))
                {
                    if (!guidByGroupKey.TryGetValue(key, out string sharedGuid)) continue;
                    fittingGuid = sharedGuid;                        // cùng nhóm → cùng fitting
                    break;
                }
            }
            if (string.IsNullOrEmpty(fittingGuid)) fittingGuid = FittingIdentity.NewGuid();

            return new FittingRecord
            {
                FittingGuid = fittingGuid,
                BlockGuid = prior?.BlockGuid ?? FittingIdentity.NewGuid(),
                ViewType = viewType,

                BlockName = item.BlockName,
                FileName = fileName,

                PartCompleteId = item.PartNumber ?? "",
                Name = item.Title ?? "",
                Description = item.Description ?? "",
                Mass = item.Mass ?? "",
                Material = item.Material ?? "",
                Designer = item.Designer ?? "",
                Revision = item.Revision ?? "",
                UoM = string.IsNullOrEmpty(item.UoM) ? "pcs" : item.UoM,
                // Nhóm BOM: lấy của item (do checkbox trên palette đặt). Rỗng thì giữ nhóm đã có —
                // block copy từ bản vẽ khác mang sẵn nhóm trong Xrecord, xoá trắng nó là fitting
                // rơi khỏi cả hai bộ lọc và biến mất khỏi bảng.
                BomType = !string.IsNullOrWhiteSpace(item.BomType)
                    ? item.BomType.ToUpperInvariant()
                    : (prior?.BomType ?? ""),


                // Giữ Position đã có — import lại KHÔNG được xoá số user đã gán bằng tay.
                Position = !string.IsNullOrWhiteSpace(prior?.Position)
                    ? prior.Position
                    : (item.ProjectPosNum ?? ""),

                Source = item.Source ?? "",
                CreatedDate = !string.IsNullOrWhiteSpace(prior?.CreatedDate)
                    ? prior.CreatedDate
                    : (!string.IsNullOrWhiteSpace(item.CreatedDate)
                        ? item.CreatedDate
                        : DateTime.Now.ToString("yyyy-MM-dd HH:mm")),

                ExtraProperties = item.ExtraProperties != null
                    ? new Dictionary<string, string>(item.ExtraProperties)
                    : new Dictionary<string, string>(),

                Accessories = item.Accessories != null
                    ? new List<AccessoryItem>(item.Accessories)
                    : new List<AccessoryItem>()
            };
        }

        #endregion
    }
}
