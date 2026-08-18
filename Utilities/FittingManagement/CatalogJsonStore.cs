using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Helper đọc/ghi/merge JSON catalog (Master và Project dùng chung định dạng).
    /// Mọi I/O JSON cho catalog phải đi qua class này — tránh mỗi nơi tự deserialize lệch logic.
    /// </summary>
    public static class CatalogJsonStore
    {
        private const string LOG_PREFIX = "[CatalogJsonStore]";

        /// <summary>Đọc catalog dạng <typeparamref name="T"/>. Trả về list rỗng nếu file thiếu / parse fail.</summary>
        public static List<T> Read<T>(string jsonPath) where T : CatalogItem
        {
            if (!File.Exists(jsonPath))
            {
                Debug.WriteLine($"{LOG_PREFIX} File không tồn tại: {jsonPath}");
                return new List<T>();
            }
            try
            {
                string raw = File.ReadAllText(jsonPath);
                if (string.IsNullOrWhiteSpace(raw)) return new List<T>();
                return JsonConvert.DeserializeObject<List<T>>(raw) ?? new List<T>();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Read({jsonPath}): {ex.Message}");
                return new List<T>();
            }
        }

        /// <summary>Ghi đè toàn bộ catalog xuống file JSON (formatting indented).</summary>
        public static void Write<T>(string jsonPath, IEnumerable<T> items) where T : CatalogItem
        {
            string folder = Path.GetDirectoryName(jsonPath);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) Directory.CreateDirectory(folder);
            File.WriteAllText(jsonPath, JsonConvert.SerializeObject(items ?? Enumerable.Empty<T>(), Formatting.Indented));
        }

        /// <summary>
        /// Merge danh sách item vào file JSON theo BlockName (case-sensitive như behavior cũ).
        /// Trả về Tuple(số mới, số cập nhật-revision-khác).
        /// </summary>
        public static Tuple<int, int> MergeItems(string jsonPath, IEnumerable<CatalogItem> newItems)
        {
            if (newItems == null) return new Tuple<int, int>(0, 0);

            List<CatalogItem> catalog = Read<CatalogItem>(jsonPath);
            int newCount = 0;
            int updatedCount = 0;

            foreach (var newItem in newItems)
            {
                var existing = catalog.FirstOrDefault(x => x.BlockName == newItem.BlockName);
                if (existing == null)
                {
                    newCount++;
                    catalog.Add(newItem);
                }
                else
                {
                    if (existing.Revision != newItem.Revision) updatedCount++;
                    // Giữ nguyên CreatedDate gốc — newItem thường được build mới (không mang theo
                    // CreatedDate) nên phải copy forward từ bản ghi cũ, tránh mất ngày khởi tạo mỗi lần merge.
                    if (string.IsNullOrEmpty(newItem.CreatedDate)) newItem.CreatedDate = existing.CreatedDate;
                    // Tương tự với thứ tự hiển thị: luồng nào dựng lại item từ đầu (Add from CAD trên block
                    // đã có, enrich từ Vault...) sẽ không mang theo CategorySortOrder — không copy forward
                    // thì merge xong item nhảy về cuối cây, đúng triệu chứng "thứ tự ngẫu nhiên".
                    if (newItem.CategorySortOrder == null) newItem.CategorySortOrder = existing.CategorySortOrder;
                    catalog.Remove(existing);
                    catalog.Add(newItem);
                }
            }

            AssignMissingSortOrder(catalog);
            AssignMissingHullPos(catalog);
            Write(jsonPath, catalog);
            return new Tuple<int, int>(newCount, updatedCount);
        }

        /// <summary>
        /// Cấp <see cref="CatalogItem.CategorySortOrder"/> cho item chưa có số — item mới add luôn rơi vào
        /// đây vì không luồng add nào (CAD/Inventor/Import from Drawing/Copy to) gán số.
        ///
        /// Quy tắc: đánh số theo TỪNG nhóm BOM Type (Hull / Equipment) độc lập, mỗi Part ID (Sub Folder
        /// trên cây) 1 số, item mới nhận <c>max hiện có + 1</c> ⇒ **thứ tự trên cây = thứ tự thêm vào**,
        /// và item cũ giữ nguyên vị trí. Không có bước này thì item mới mang null, bị
        /// <c>CatalogTreeBuilder</c> xếp thành int.MaxValue rồi tự sort với nhau theo alphabet Part ID —
        /// user nhìn ra là "sắp xếp ngẫu nhiên".
        /// </summary>
        private static void AssignMissingSortOrder(List<CatalogItem> catalog)
        {
            foreach (string bucket in new[] { "HULL", "EQUIPMENT", "OTHER" })
            {
                var items = catalog.Where(i => BomBucket(i.BomType) == bucket).ToList();
                if (items.Count == 0) continue;

                // 1 Sub Folder = 1 Part ID (nhiều view của cùng fitting) → mọi item trong nhóm cùng 1 số.
                var groups = items
                    .GroupBy(GroupKeyOf, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                // Sub Folder đã có số nhưng LẪN item chưa có (vd thêm 1 view mới cho fitting đã tồn tại):
                // điền nốt cho khớp cả nhóm. Bỏ sót thì CatalogTreeBuilder lấy nhầm item null → cả fitting
                // nhảy xuống cuối cây (int.MaxValue), đúng kiểu "add vào vị trí bất kỳ" user báo.
                foreach (var g in groups)
                {
                    var known = g.Select(i => i.CategorySortOrder).FirstOrDefault(o => o.HasValue);
                    if (known == null) continue;
                    foreach (var item in g) if (item.CategorySortOrder == null) item.CategorySortOrder = known;
                }

                var fresh = groups.Where(g => g.All(i => i.CategorySortOrder == null)).ToList();

                var existing = groups.Except(fresh)
                    .OrderBy(g => g.Min(i => i.CategorySortOrder ?? int.MaxValue))
                    .ToList();

                // Order No. của Equipment là số ĐỊNH DANH hiển thị (giống POS bên Hull) nên không được
                // trùng. Dữ liệu cũ có thể còn 2 fitting cùng số — phát hiện thì đánh lại cả nhóm.
                bool duplicateOrders = bucket == "EQUIPMENT"
                    && existing.Select(g => g.Min(i => i.CategorySortOrder ?? int.MaxValue)).Distinct().Count() != existing.Count;

                if (fresh.Count == 0 && !duplicateOrders) continue;

                if (bucket == "EQUIPMENT" && duplicateOrders && fresh.Count == 0)
                {
                    // Chỉ đánh lại khi phát hiện TRÙNG số — Order No. của Equipment là số định danh nên
                    // không được trùng. Không có item mới thì giữ nguyên thứ tự đang có.
                    int order = 1;
                    foreach (var g in existing)
                    {
                        foreach (var item in g) item.CategorySortOrder = order;
                        order++;
                    }
                    Debug.WriteLine($"{LOG_PREFIX} EQUIPMENT: phát hiện Order No. trùng — đánh lại 1..{order - 1}.");
                }
                else
                {
                    // MỌI nhóm (kể cả Equipment): fitting mới NỐI TIẾP CUỐI danh sách, item cũ không xê dịch.
                    // Trước đây Equipment chèn theo alphabet — user chốt lại: thêm tới đâu nằm tới đó, không
                    // muốn cả danh sách bị đánh số lại mỗi lần add.
                    int next = existing.Count == 0 ? 0
                        : existing.Max(g => g.Max(i => i.CategorySortOrder ?? 0));

                    foreach (var g in fresh)
                    {
                        next++;
                        foreach (var item in g) item.CategorySortOrder = next;
                    }
                    Debug.WriteLine($"{LOG_PREFIX} {bucket}: cấp số cho {fresh.Count} Sub Folder mới (tới {next}).");
                }
            }
        }

        /// <summary>Khoá gom Sub Folder: Part ID, thiếu thì lấy Block Name.</summary>
        private static string GroupKeyOf(CatalogItem item)
        {
            return !string.IsNullOrWhiteSpace(item.PartNumber) ? item.PartNumber : (item.BlockName ?? "");
        }

        /// <summary>Tên dùng để sắp alphabet — đúng phần tên hiện trên cây (Title), thiếu thì lấy khoá nhóm.</summary>
        private static string SortNameOf(IGrouping<string, CatalogItem> group)
        {
            string title = group.Select(i => i.Title).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
            return !string.IsNullOrWhiteSpace(title) ? title.Trim() : (group.Key ?? "");
        }

        /// <summary>
        /// Cấp <see cref="CatalogItem.ProjectPosNum"/> cho fitting <b>Hull</b> chưa có POS: nối tiếp ngay
        /// sau POS lớn nhất đang dùng, chưa có cái nào thì bắt đầu từ <c>001</c>. Mỗi Part ID (Sub Folder)
        /// 1 số — mọi view của cùng fitting dùng chung POS.
        ///
        /// Nhờ vậy add fitting vào là có POS liền kề luôn, không cần bấm Auto-Assign; muốn đổi mốc bắt đầu
        /// thì sửa POS của fitting đầu tiên, các fitting sau tự chạy tiếp (xem
        /// <c>FittingTableWindow.CascadePosAfterEdit</c>).
        ///
        /// KHÔNG áp cho Equipment: 1 Part ID bên đó có thể mang nhiều POS khác nhau theo từng panel.
        /// </summary>
        private static void AssignMissingHullPos(List<CatalogItem> catalog)
        {
            var hull = catalog.Where(i => BomBucket(i.BomType) == "HULL").ToList();
            if (hull.Count == 0) return;

            int maxPos = 0;
            foreach (var item in hull)
            {
                int n;
                if (int.TryParse((item.ProjectPosNum ?? "").Trim(), out n) && n > maxPos) maxPos = n;
            }

            // Item chưa có POS, xét theo thứ tự hiển thị trên cây để số chạy đúng chiều từ trên xuống.
            var missing = hull
                .Where(i => string.IsNullOrWhiteSpace(i.ProjectPosNum))
                .GroupBy(i => !string.IsNullOrWhiteSpace(i.PartNumber) ? i.PartNumber : (i.BlockName ?? ""),
                         StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Min(i => i.CategorySortOrder ?? int.MaxValue))
                .ToList();
            if (missing.Count == 0) return;

            foreach (var group in missing)
            {
                maxPos++;
                string pos = maxPos.ToString("D3");
                foreach (var item in group) item.ProjectPosNum = pos;
            }

            Debug.WriteLine($"{LOG_PREFIX} Cấp POS cho {missing.Count} fitting Hull chưa có số (tới {maxPos:D3}).");
        }

        /// <summary>Nhóm BOM Type dùng để đánh số — khớp cách <c>CatalogTreeBuilder</c> gom cây.</summary>
        private static string BomBucket(string bomType)
        {
            string type = (bomType ?? "").Trim().ToUpperInvariant();
            if (type == "PANEL" || type == "EQUIPMENT") return "EQUIPMENT";
            if (type == "DETAIL" || type == "HULL") return "HULL";
            return "OTHER";
        }

        /// <summary>Xoá toàn bộ item trong file JSON khớp BlockName trong <paramref name="blockNames"/>. Trả về số dòng bị xoá.</summary>
        public static int RemoveItems(string jsonPath, IEnumerable<string> blockNames)
        {
            if (blockNames == null) return 0;
            var nameSet = new HashSet<string>(blockNames, StringComparer.Ordinal);
            if (nameSet.Count == 0) return 0;

            List<CatalogItem> catalog = Read<CatalogItem>(jsonPath);
            int before = catalog.Count;
            catalog = catalog.Where(c => !nameSet.Contains(c.BlockName)).ToList();
            int removed = before - catalog.Count;
            if (removed > 0) Write(jsonPath, catalog);
            return removed;
        }
    }
}
