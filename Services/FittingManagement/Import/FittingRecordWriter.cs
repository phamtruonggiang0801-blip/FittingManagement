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

        /// <summary>Ghi FittingRecord cho danh sách CatalogItem.</summary>
        public int Write(Database db, IEnumerable<CatalogItem> items)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));

            List<CatalogItem> list = (items ?? Enumerable.Empty<CatalogItem>())
                .Where(i => i != null && !string.IsNullOrWhiteSpace(i.BlockName))
                .ToList();

            if (list.Count == 0)
            {
                Debug.WriteLine($"{LOG_PREFIX} Không có item hợp lệ để ghi.");
                return 0;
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
                    List<FittingRecord> existing = FittingCatalogStore.ReadAll(tr, db);

                    var byBlockName = new Dictionary<string, FittingRecord>(StringComparer.OrdinalIgnoreCase);
                    var guidByGroupKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                    foreach (FittingRecord r in existing)
                    {
                        if (!string.IsNullOrEmpty(r.BlockName)) byBlockName[r.BlockName] = r;
                        RegisterGroupKeys(guidByGroupKey, r.PartCompleteId, r.FileName, r.FittingGuid);
                    }

                    foreach (CatalogItem item in list)
                    {
                        FittingRecord rec = BuildRecord(item, byBlockName, guidByGroupKey);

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

                Debug.WriteLine($"{LOG_PREFIX} Ghi THÀNH CÔNG {written} record.");
                return written;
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

                FittingBlockUtility.EmbedCatalogProperties(btr, tr, item);
                FittingBlockUtility.SyncAttributeReferences(db, tr, rec.BlockName, item);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} Sync attribute cho '{rec.BlockName}' LỖI (bỏ qua): {ex.Message}");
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
            Dictionary<string, string> guidByGroupKey)
        {
            FittingIdentity.ParseBlockName(item.BlockName, out string fileName, out string viewType);

            byBlockName.TryGetValue(item.BlockName, out FittingRecord prior);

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
                BomType = (item.BomType ?? "").ToUpperInvariant(),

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
