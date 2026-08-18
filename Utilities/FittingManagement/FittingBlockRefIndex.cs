using System;
using System.Collections.Generic;
using System.Diagnostics;
using Autodesk.AutoCAD.DatabaseServices;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Bảng tra <b>tên block → mọi BlockReference của nó</b> trong bản vẽ, dựng MỘT LẦN rồi dùng lại.
    ///
    /// **Vì sao cần** (user báo renumber rất chậm, 2026-08-14J): <c>SyncAttributeReferences</c> duyệt
    /// TOÀN BỘ <c>BlockTable</c> — mọi định nghĩa block, mọi entity bên trong — để tìm instance của
    /// MỘT tên block. Nó được gọi cho **từng view** của **từng fitting** lúc đánh lại Position, nên
    /// chi phí là:
    /// <code>
    ///     O(số fitting đổi số × số view mỗi fitting × tổng số entity của bản vẽ)
    /// </code>
    /// Trên bản vẽ thật của user (490 định nghĩa block, 607 instance, 42 fitting) là hàng trăm nghìn
    /// lần mở entity cho một thao tác đáng lẽ chỉ ghi vài chục ô chữ.
    ///
    /// Dựng index một lần rồi tra O(1) đưa chi phí về <b>một</b> lần duyệt cho cả thao tác.
    ///
    /// ⚠️ Index chụp tại một thời điểm: chỉ dùng trong PHẠM VI một transaction và khi thao tác đó
    /// KHÔNG thêm/xoá BlockReference (đánh lại Position chỉ sửa attribute nên an toàn).
    /// </summary>
    public sealed class FittingBlockRefIndex
    {
        private const string LOG_PREFIX = "[FittingBlockRefIndex]";

        private static readonly IReadOnlyList<ObjectId> Empty = new List<ObjectId>();

        private readonly Dictionary<string, List<ObjectId>> _byName =
            new Dictionary<string, List<ObjectId>>(StringComparer.OrdinalIgnoreCase);

        private FittingBlockRefIndex() { }

        /// <summary>Số tên block phân biệt có instance trong bản vẽ.</summary>
        public int NameCount => _byName.Count;

        /// <summary>Duyệt BlockTable đúng MỘT lần và gom instance theo tên hiệu dụng.</summary>
        public static FittingBlockRefIndex Build(Transaction tr, Database db)
        {
            var index = new FittingBlockRefIndex();
            var sw = Stopwatch.StartNew();
            int refs = 0;

            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId btrId in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                foreach (ObjectId entId in btr)
                {
                    var br = tr.GetObject(entId, OpenMode.ForRead) as BlockReference;
                    if (br == null) continue;

                    string name = FittingBlockUtility.GetEffectiveName(tr, br);
                    if (string.IsNullOrEmpty(name)) continue;

                    List<ObjectId> list;
                    if (!index._byName.TryGetValue(name, out list))
                    {
                        list = new List<ObjectId>();
                        index._byName[name] = list;
                    }
                    list.Add(entId);
                    refs++;
                }
            }

            sw.Stop();
            Debug.WriteLine($"{LOG_PREFIX} Dựng index: {index._byName.Count} tên block, " +
                            $"{refs} instance, {sw.ElapsedMilliseconds} ms.");
            return index;
        }

        /// <summary>Mọi instance của một tên block. Không có ⇒ danh sách rỗng (không null).</summary>
        public IReadOnlyList<ObjectId> Get(string blockName)
        {
            List<ObjectId> list;
            return !string.IsNullOrEmpty(blockName) && _byName.TryGetValue(blockName, out list)
                ? list : Empty;
        }
    }
}
