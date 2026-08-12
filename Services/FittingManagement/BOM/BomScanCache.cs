using System;
using System.Collections.Generic;
using System.Diagnostics;
using Autodesk.AutoCAD.ApplicationServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// Kết quả 1 lần scan BOM, giữ lại để dựng lại bảng khi user mở lại cửa sổ.
    /// </summary>
    public class BomScanSnapshot
    {
        /// <summary>Dữ liệu thô đã harvest (đã lọc theo catalog của Project Folder).</summary>
        public List<BomHarvestRecord> Records { get; set; } = new List<BomHarvestRecord>();

        /// <summary>Thời điểm scan — hiện lên status bar để user biết số liệu cũ tới đâu.</summary>
        public DateTime ScannedAt { get; set; }
    }

    /// <summary>
    /// Cache RAM giữ kết quả scan BOM theo từng bản vẽ + mode, sống NGOÀI vòng đời cửa sổ
    /// <c>BomPreviewWindow</c> nên đóng/mở lại cửa sổ không phải scan lại. Snapshot của MỌI bản vẽ đã
    /// scan đều được giữ song song, kể cả sau khi đóng bản vẽ — chỉ mất khi thoát AutoCAD.
    ///
    /// Cửa sổ BOM hiển thị <see cref="GetMerged"/> = gộp record của tất cả bản vẽ đã scan, nên scan A
    /// rồi scan B sẽ ra BOM chung của cả A và B. Lưu theo khóa bản vẽ ⇒ scan lại A chỉ THAY phần của A,
    /// không nhân đôi số liệu.
    /// </summary>
    public static class BomScanCache
    {
        private const string LOG_PREFIX = "[BomScanCache]";

        /// <summary>Số bản vẽ giữ tối đa — chặn phình RAM nếu user scan hàng loạt bản vẽ trong 1 phiên.</summary>
        private const int MAX_DRAWINGS = 20;

        private static readonly Dictionary<string, BomScanSnapshot> _cache =
            new Dictionary<string, BomScanSnapshot>(StringComparer.OrdinalIgnoreCase);

        // Số lượng user sửa TAY trên grid, theo mode. Key ô = "<row key>|@|<tên cột>" (do View dựng).
        // Tách khỏi _cache vì bảng là BOM chung của nhiều lần scan/nhiều bản vẽ, còn giá trị sửa tay gắn
        // với Ô TRÊN BẢNG chứ không thuộc riêng bản vẽ nào; scan lại phải giữ nguyên giá trị đã sửa.
        private static readonly Dictionary<BomMode, Dictionary<string, int>> _manualQty =
            new Dictionary<BomMode, Dictionary<string, int>>();

        static BomScanCache()
        {
            try
            {
                // CHỈ dọn bản vẽ CHƯA SAVE: tên kiểu "Drawing1.dwg" không phải đường dẫn thật nên bản vẽ
                // mới sau đó có thể trùng tên → dính nhầm dữ liệu. Bản vẽ đã save thì GIỮ snapshot lại,
                // user đóng rồi mở lại vẫn không phải scan lần nữa.
                Application.DocumentManager.DocumentToBeDestroyed += OnDocumentToBeDestroyed;
                Debug.WriteLine($"{LOG_PREFIX} Initialized, hooked DocumentToBeDestroyed.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} ERROR hooking DocumentToBeDestroyed: {ex.Message}");
            }
        }

        private static void OnDocumentToBeDestroyed(object sender, DocumentCollectionEventArgs e)
        {
            try
            {
                var doc = e.Document;
                if (doc == null) return;

                if (IsUnsavedDrawing(doc))
                {
                    Debug.WriteLine($"{LOG_PREFIX} Closing unsaved drawing '{doc.Name}' — dropping its snapshots.");
                    Clear(doc);
                }
                else
                {
                    Debug.WriteLine($"{LOG_PREFIX} Closing '{doc.Name}' — snapshots KEPT for this AutoCAD session.");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} ERROR in OnDocumentToBeDestroyed: {ex.Message}");
            }
        }

        /// <summary>Bản vẽ chưa từng save: Name là "Drawing1.dwg" chứ không phải đường dẫn tuyệt đối.</summary>
        private static bool IsUnsavedDrawing(Document doc)
        {
            try { return !System.IO.Path.IsPathRooted(doc.Name); }
            catch { return true; }
        }

        /// <summary>Bỏ bớt snapshot cũ nhất khi vượt <see cref="MAX_DRAWINGS"/> bản vẽ.</summary>
        private static void TrimIfNeeded()
        {
            var drawings = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in _cache)
            {
                string drawing = kv.Key.Substring(0, kv.Key.LastIndexOf('|'));
                DateTime newest;
                if (!drawings.TryGetValue(drawing, out newest) || kv.Value.ScannedAt > newest)
                    drawings[drawing] = kv.Value.ScannedAt;
            }
            if (drawings.Count <= MAX_DRAWINGS) return;

            var oldest = new List<KeyValuePair<string, DateTime>>(drawings);
            oldest.Sort((a, b) => a.Value.CompareTo(b.Value));

            int removeCount = drawings.Count - MAX_DRAWINGS;
            for (int i = 0; i < removeCount; i++)
            {
                string drawing = oldest[i].Key;
                foreach (BomMode mode in Enum.GetValues(typeof(BomMode)))
                    _cache.Remove($"{drawing}|{mode}");
                Debug.WriteLine($"{LOG_PREFIX} Trimmed oldest snapshot: '{drawing}'.");
            }
        }

        /// <summary>Khóa cache = tên bản vẽ + mode. Null nếu không có bản vẽ nào đang mở.</summary>
        private static string BuildKey(Document doc, BomMode mode)
        {
            return doc == null ? null : $"{doc.Name}|{mode}";
        }

        /// <summary>
        /// CỘNG DỒN kết quả 1 lần scan vào dữ liệu đã có của bản vẽ. Mỗi lần scan user chỉ chọn một số
        /// khung A1, nên lần scan sau KHÔNG được xoá kết quả các khung đã scan trước đó.
        ///
        /// Quy tắc gộp theo tên Detail (PanelName = tên cột trên bảng):
        /// - Detail có trong lần scan này  → THAY bằng số mới (scan lại khung cũ để cập nhật, không nhân đôi).
        /// - Detail chỉ có ở các lần trước → GIỮ NGUYÊN.
        /// </summary>
        /// <param name="replacedDetails">
        /// Số Detail bị THAY (đã có từ lần scan trước và vừa được scan lại) — cửa sổ hiện lên status để
        /// user thấy rõ, tránh trường hợp khung mới bị đánh trùng số Detail rồi âm thầm đè khung cũ.
        /// </param>
        /// <returns>Snapshot sau khi gộp.</returns>
        public static BomScanSnapshot MergeScan(Document doc, BomMode mode, List<BomHarvestRecord> newRecords,
            out int replacedDetails)
        {
            string key = BuildKey(doc, mode);
            var merged = new List<BomHarvestRecord>();
            var replacedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Tên Detail vừa scan — dùng để loại bản ghi cũ của CHÍNH các Detail đó.
            var rescanned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (newRecords != null)
                foreach (var r in newRecords) rescanned.Add(r.PanelName ?? "");

            BomScanSnapshot existing = null;
            if (key != null) _cache.TryGetValue(key, out existing);

            int kept = 0, replaced = 0;
            if (existing != null)
            {
                foreach (var r in existing.Records)
                {
                    if (rescanned.Contains(r.PanelName ?? ""))
                    {
                        replaced++;
                        replacedNames.Add(r.PanelName ?? "");
                        continue;
                    }
                    merged.Add(r);
                    kept++;
                }
            }
            if (newRecords != null) merged.AddRange(newRecords);
            replacedDetails = replacedNames.Count;

            var snapshot = new BomScanSnapshot { Records = merged, ScannedAt = DateTime.Now };
            if (key != null)
            {
                _cache[key] = snapshot;
                TrimIfNeeded();
            }

            Debug.WriteLine($"{LOG_PREFIX} MergeScan '{key}': +{newRecords?.Count ?? 0} new, {kept} kept, " +
                            $"{replaced} replaced → {merged.Count} records.");
            return snapshot;
        }

        /// <summary>
        /// GỘP record của TẤT CẢ bản vẽ đã scan ở mode này thành 1 danh sách duy nhất — bảng BOM là BOM
        /// của cả cụm bản vẽ, không phải của riêng bản vẽ đang mở. Thứ tự theo thời điểm scan để cột
        /// Detail của bản vẽ scan trước nằm trước.
        /// </summary>
        public static List<BomHarvestRecord> GetMerged(BomMode mode)
        {
            var snapshots = new List<BomScanSnapshot>();
            string suffix = "|" + mode;
            foreach (var kv in _cache)
                if (kv.Key.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    snapshots.Add(kv.Value);

            snapshots.Sort((a, b) => a.ScannedAt.CompareTo(b.ScannedAt));

            var merged = new List<BomHarvestRecord>();
            foreach (var s in snapshots) merged.AddRange(s.Records);

            Debug.WriteLine($"{LOG_PREFIX} Merged {merged.Count} records from {snapshots.Count} drawing(s) for {mode}.");
            return merged;
        }

        /// <summary>Số bản vẽ đang góp dữ liệu vào BOM của mode này.</summary>
        public static int CountDrawings(BomMode mode)
        {
            int n = 0;
            string suffix = "|" + mode;
            foreach (var kv in _cache)
                if (kv.Key.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) n++;
            return n;
        }

        /// <summary>Bảng số lượng sửa tay của mode (luôn khác null, sửa trực tiếp được).</summary>
        public static Dictionary<string, int> GetManualQty(BomMode mode)
        {
            Dictionary<string, int> map;
            if (!_manualQty.TryGetValue(mode, out map))
            {
                map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                _manualQty[mode] = map;
            }
            return map;
        }

        /// <summary>Ghi nhận 1 ô số lượng do user sửa tay.</summary>
        public static void SetManualQty(BomMode mode, string cellKey, int qty)
        {
            if (string.IsNullOrEmpty(cellKey)) return;
            GetManualQty(mode)[cellKey] = qty;
            Debug.WriteLine($"{LOG_PREFIX} Manual qty '{cellKey}' = {qty} ({mode}).");
        }

        /// <summary>Bỏ toàn bộ giá trị sửa tay của mode — bảng trở về đúng số quét được.</summary>
        public static void ClearManualQty(BomMode mode)
        {
            int n = GetManualQty(mode).Count;
            GetManualQty(mode).Clear();
            Debug.WriteLine($"{LOG_PREFIX} ClearManualQty({mode}) removed {n} cell(s).");
        }

        /// <summary>Xoá toàn bộ dữ liệu đã cộng dồn của 1 mode (nút "Clear All" trên cửa sổ BOM).</summary>
        public static void ClearAll(BomMode mode)
        {
            ClearManualQty(mode);
            string suffix = "|" + mode;
            var keys = new List<string>();
            foreach (var kv in _cache)
                if (kv.Key.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) keys.Add(kv.Key);

            foreach (var k in keys) _cache.Remove(k);
            Debug.WriteLine($"{LOG_PREFIX} ClearAll({mode}) removed {keys.Count} snapshot(s).");
        }

        /// <summary>Xoá toàn bộ snapshot (mọi mode) của 1 bản vẽ.</summary>
        public static void Clear(Document doc)
        {
            if (doc == null) return;

            foreach (BomMode mode in Enum.GetValues(typeof(BomMode)))
            {
                string key = $"{doc.Name}|{mode}";
                if (_cache.Remove(key))
                    Debug.WriteLine($"{LOG_PREFIX} Cleared '{key}'.");
            }
        }
    }
}
