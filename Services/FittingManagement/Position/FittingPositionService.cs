using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;
// FittingBomType nằm ở Utilities — đã import ở trên.

namespace MCG_FittingManagement.Services.FittingManagement.Position
{
    /// <summary>
    /// Nghiệp vụ gán Position cho fitting (spec mục 4.2).
    /// Xem <see cref="IFittingPositionService"/> cho quy trình Plan → Apply.
    /// </summary>
    public class FittingPositionService : IFittingPositionService
    {
        #region Fields

        private const string LOG_PREFIX = "[FittingPositionService]";

        /// <summary>Số chữ số mặc định khi không suy ra được từ giá trị user nhập.</summary>
        private const int DEFAULT_DIGITS = 3;

        #endregion

        #region Plan

        /// <summary>
        /// Chia vùng chọn theo nhóm BOM, đánh số độc lập từng nhóm rồi gộp thành 1 kế hoạch.
        /// Xem <see cref="IFittingPositionService.PlanSequentialAcrossGroups"/>.
        /// </summary>
        public PositionPlan PlanSequentialAcrossGroups(IList<FittingGroup> selected,
            IList<FittingGroup> allGroups, string startPosition, DuplicateHandling handling)
        {
            var merged = new PositionPlan();

            if (selected == null || selected.Count == 0)
            {
                merged.Error = "No fitting selected.";
                return merged;
            }

            allGroups = allGroups ?? new List<FittingGroup>();

            // Giữ THỨ TỰ XUẤT HIỆN của nhóm trong vùng chọn (GroupBy của LINQ bảo toàn thứ tự này)
            // để danh sách hiện ra cho user đọc thuận theo bảng.
            var buckets = selected
                .Where(g => g != null)
                .GroupBy(g => BomKey(g.BomType), StringComparer.Ordinal)
                .ToList();

            foreach (var bucket in buckets)
            {
                List<FittingGroup> peers = allGroups
                    .Where(g => g != null && BomKey(g.BomType) == bucket.Key)
                    .ToList();

                PositionPlan part = PlanSequential(bucket.ToList(), peers, startPosition, handling);

                // Một nhóm hỏng (số nhập sai) thì cả lượt hỏng — số nhập là chung cho mọi nhóm nên
                // không có chuyện nhóm này hợp lệ mà nhóm kia không.
                if (!part.IsValid) return part;

                merged.Changes.AddRange(part.Changes);
                merged.ConflictGroups.AddRange(part.ConflictGroups);
                merged.ConflictPositions.AddRange(part.ConflictPositions);
            }

            merged.ConflictPositions = merged.ConflictPositions.Distinct(StringComparer.Ordinal).ToList();

            Debug.WriteLine($"{LOG_PREFIX} PlanSequentialAcrossGroups: {buckets.Count} nhóm, " +
                            $"{merged.Changes.Count} thay đổi, {merged.ConflictGroups.Count} dòng trùng.");
            return merged;
        }

        /// <summary>
        /// Khoá nhóm BOM dùng để chia dãy số. Quy chuỗi về giá trị chuẩn để "PANEL" và "EQUIPMENT"
        /// không bị tách thành hai dãy khác nhau; chuỗi lạ/rỗng gom chung vào nhóm "chưa phân loại".
        /// </summary>
        private static string BomKey(string bomType) => FittingBomType.Normalize(bomType);

        /// <summary>Gán số tuần tự cho nhóm được chọn, tuỳ chọn đẩy số các dòng bị trùng.</summary>
        public PositionPlan PlanSequential(IList<FittingGroup> selected, IList<FittingGroup> allGroups,
            string startPosition, DuplicateHandling handling)
        {
            var plan = new PositionPlan();

            if (selected == null || selected.Count == 0)
            {
                plan.Error = "No fitting selected.";
                return plan;
            }

            if (!TryParsePosition(startPosition, out int startNum, out int digits))
            {
                plan.Error = $"\"{startPosition}\" is not a valid Position number.";
                return plan;
            }

            allGroups = allGroups ?? new List<FittingGroup>();

            // 1. Nhóm được chọn: đánh số tăng dần từ startNum.
            var assigned = new Dictionary<string, int>(StringComparer.Ordinal); // FittingGuid -> số mới
            for (int i = 0; i < selected.Count; i++)
            {
                FittingGroup g = selected[i];
                if (g?.FittingGuid == null) continue;
                assigned[g.FittingGuid] = startNum + i;
            }

            var selectedGuids = new HashSet<string>(assigned.Keys, StringComparer.Ordinal);
            var newNumbers = new HashSet<int>(assigned.Values);

            // 2. Tìm fitting KHÁC đang giữ số trùng với số vừa gán.
            var conflicts = allGroups
                .Where(g => g?.FittingGuid != null && !selectedGuids.Contains(g.FittingGuid))
                .Where(g => TryParsePosition(g.Position, out int n, out _) && newNumbers.Contains(n))
                .OrderBy(g => { TryParsePosition(g.Position, out int n, out _); return n; })
                .ToList();

            plan.ConflictGroups = conflicts;
            plan.ConflictPositions = conflicts
                .Select(g => g.Position)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            // 3. Kế hoạch LUÔN gồm phần đánh số cho vùng chọn, kể cả khi có trùng — View phải
            //    liệt kê được "sẽ đổi thành gì" trong hộp thoại cảnh báo. Việc có ghi xuống bản vẽ
            //    hay không do View quyết định sau khi hỏi user.
            foreach (FittingGroup g in selected)
            {
                if (g?.FittingGuid == null) continue;
                plan.Changes.Add(new PositionChange
                {
                    Group = g,
                    OldPosition = g.Position,
                    NewPosition = Format(assigned[g.FittingGuid], digits),
                    Kind = PositionChangeKind.Primary
                });
            }

            // 4. LeaveDuplicates ⇒ dừng ở đây: vùng chọn nhận số mới, các dòng trùng giữ nguyên
            //    số cũ. Chấp nhận tồn tại số trùng, user tự dọn sau.
            if (conflicts.Count == 0 || handling == DuplicateHandling.LeaveDuplicates) return plan;

            // 5. Đẩy các dòng trùng ra SAU dải số của nhóm được chọn.
            //    Số nào đang bị fitting KHÔNG đổi chiếm giữ thì bỏ qua — nếu không, việc gỡ trùng
            //    lại đẻ ra trùng mới.
            var changingGuids = new HashSet<string>(selectedGuids, StringComparer.Ordinal);
            foreach (FittingGroup c in conflicts) changingGuids.Add(c.FittingGuid);

            var used = new HashSet<int>(newNumbers);
            foreach (FittingGroup g in allGroups)
            {
                if (g?.FittingGuid == null || changingGuids.Contains(g.FittingGuid)) continue;
                if (TryParsePosition(g.Position, out int n, out _)) used.Add(n);
            }

            int next = startNum + selected.Count;
            foreach (FittingGroup c in conflicts)
            {
                while (used.Contains(next)) next++;

                plan.Changes.Add(new PositionChange
                {
                    Group = c,
                    OldPosition = c.Position,
                    NewPosition = Format(next, digits),
                    Kind = PositionChangeKind.Bumped
                });

                used.Add(next);
                next++;
            }

            Debug.WriteLine($"{LOG_PREFIX} PlanSequential: {plan.Changes.Count} thay đổi " +
                            $"({conflicts.Count} dòng bị đẩy số).");
            return plan;
        }

        /// <summary>Đánh số tự động tăng dần — dùng cho Fittings In Equipment.</summary>
        public PositionPlan PlanAutoNumber(IList<FittingGroup> groups, int startFrom, int digits, bool onlyEmpty)
        {
            var plan = new PositionPlan();
            if (groups == null || groups.Count == 0)
            {
                plan.Error = "No fitting to number.";
                return plan;
            }

            if (digits <= 0) digits = DEFAULT_DIGITS;

            // Chỉ điền chỗ trống ⇒ phải TRÁNH các số đang được dùng, nếu không lại tạo ra trùng.
            var used = new HashSet<int>();
            if (onlyEmpty)
            {
                foreach (FittingGroup g in groups)
                {
                    if (TryParsePosition(g?.Position, out int n, out _)) used.Add(n);
                }
            }

            int next = startFrom;
            foreach (FittingGroup g in groups)
            {
                if (g?.FittingGuid == null) continue;

                bool hasPosition = TryParsePosition(g.Position, out _, out _);
                if (onlyEmpty && hasPosition) continue;

                while (used.Contains(next)) next++;

                plan.Changes.Add(new PositionChange
                {
                    Group = g,
                    OldPosition = g.Position,
                    NewPosition = Format(next, digits),
                    Kind = PositionChangeKind.Primary
                });

                used.Add(next);
                next++;
            }

            if (plan.Changes.Count == 0)
                plan.Error = onlyEmpty
                    ? "Every fitting already has a Position — nothing to fill in."
                    : "No fitting to number.";

            Debug.WriteLine($"{LOG_PREFIX} PlanAutoNumber: {plan.Changes.Count} thay đổi (onlyEmpty={onlyEmpty}).");
            return plan;
        }

        #endregion

        #region Apply

        /// <summary>Ghi kế hoạch xuống bản vẽ — mọi view block của fitting đều nhận cùng Position.</summary>
        public int Apply(Database db, PositionPlan plan)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));
            if (plan == null || !plan.IsValid || plan.Changes.Count == 0) return 0;

            Debug.WriteLine($"{LOG_PREFIX} Apply {plan.Changes.Count} thay đổi...");
            int updated = 0;

            try
            {
                // Gộp thông báo: ghi N fitting mà bắn N sự kiện thì UI nạp lại N lần.
                using (FittingDataChangedNotifier.Batch())
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);

                    // Dựng bảng tra instance MỘT LẦN cho cả thao tác. Thiếu nó thì
                    // FittingAttributeSync.Push → SyncAttributeReferences duyệt lại TOÀN BỘ BlockTable
                    // cho TỪNG view của TỪNG fitting — chi phí O(đổi × view × toàn bộ entity), đây
                    // chính là nguyên nhân "renumber rất lâu mới xong" (user báo 2026-08-14J).
                    // An toàn: vòng lặp dưới chỉ sửa attribute, KHÔNG thêm/xoá BlockReference nào.
                    var refIndex = FittingBlockRefIndex.Build(tr, db);

                    foreach (PositionChange change in plan.Changes)
                    {
                        FittingGroup g = change.Group;
                        if (g?.Views == null) continue;

                        foreach (FittingRecord view in g.Views)
                        {
                            view.Position = change.NewPosition;

                            // Ghi cả 2 nơi. BTR có thể không còn (block đã bị xoá/đổi tên) — khi đó
                            // vẫn ghi được NOD, vì NOD mới là nguồn gốc.
                            BlockTableRecord btr = null;
                            if (!string.IsNullOrEmpty(view.BlockName) && bt.Has(view.BlockName))
                                btr = tr.GetObject(bt[view.BlockName], OpenMode.ForWrite) as BlockTableRecord;

                            FittingCatalogStore.Save(tr, db, btr, view);

                            // Đẩy luôn xuống attribute POS_NUM trên bản vẽ. THIẾU dòng này thì NOD
                            // mang số mới còn bản vẽ vẫn hiện số cũ — và bước dò lệch sẽ báo gần
                            // như MỌI fitting đều lệch, che mất các trường hợp lệch thật.
                            FittingAttributeSync.Push(tr, db, btr, view, refIndex);
                        }

                        // Cập nhật bản hiển thị + màu để grid phản ánh ngay, không phải chờ scan lại.
                        g.Position = change.NewPosition;
                        g.PositionHighlight = change.Kind;
                        updated++;
                    }

                    tr.Commit();
                }

                Debug.WriteLine($"{LOG_PREFIX} Apply THÀNH CÔNG — {updated} fitting.");
                return updated;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {ex.Message}");
                Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                throw; // KHÔNG swallow ở tầng Service (CLAUDE.md §8)
            }
        }

        #endregion

        #region Helper

        /// <summary>
        /// Đọc số Position và GHI NHỚ số chữ số để giữ nguyên cách zero-pad của user:
        /// nhập "005" ⇒ các số sau là "006","007"; nhập "01" ⇒ "02","03".
        /// Trả false nếu rỗng hoặc không phải số.
        /// </summary>
        private static bool TryParsePosition(string text, out int number, out int digits)
        {
            number = 0;
            digits = DEFAULT_DIGITS;

            if (string.IsNullOrWhiteSpace(text)) return false;

            string t = text.Trim();
            if (!int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) return false;
            if (number < 0) return false;

            digits = t.Length;
            return true;
        }

        private static string Format(int number, int digits) =>
            number.ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0');

        #endregion
    }
}
