using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Properties
{
    /// <summary>
    /// Soi dữ liệu của 1 đối tượng: properties entity, thông tin block, attribute, và QUAN TRỌNG
    /// NHẤT là đối chiếu 2 nơi lưu fitting (Xrecord trên block vs NOD catalog).
    /// </summary>
    public class FittingPropertiesService : IFittingPropertiesService
    {
        #region Fields

        private const string LOG_PREFIX = "[FittingPropertiesService]";

        private const string SEC_ENTITY  = "1. ENTITY";
        private const string SEC_BLOCK   = "2. BLOCK";
        private const string SEC_ATTR    = "3. ATTRIBUTES";
        private const string SEC_XRECORD = "4. FITTING — Xrecord trên block";
        private const string SEC_NOD     = "5. FITTING — NOD catalog (nguồn gốc)";
        private const string SEC_DIFF    = "6. ĐỐI CHIẾU";

        #endregion

        #region Public Methods

        /// <summary>Đọc mọi thông tin của entity thành danh sách dòng đã gom nhóm.</summary>
        public List<PropertyEntry> Inspect(Database db, ObjectId entityId)
        {
            var rows = new List<PropertyEntry>();
            if (db == null || entityId.IsNull) return rows;

            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu Inspect {entityId}...");
            try
            {
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var ent = tr.GetObject(entityId, OpenMode.ForRead) as Entity;
                    if (ent == null)
                    {
                        rows.Add(new PropertyEntry(SEC_ENTITY, "Lỗi", "Không đọc được đối tượng.", true));
                        tr.Commit();
                        return rows;
                    }

                    AddEntityInfo(rows, ent);

                    // Chỉ BlockReference mới có thể mang dữ liệu fitting (dữ liệu nằm trên
                    // BlockTableRecord — tức định nghĩa block, không phải trên từng insert).
                    var br = ent as BlockReference;
                    BlockTableRecord btr = br != null ? ResolveDefinition(tr, br) : null;

                    if (br != null)
                    {
                        AddBlockInfo(rows, tr, br, btr);
                        AddAttributeInfo(rows, tr, br);
                    }

                    FittingRecord onBlock = btr != null ? FittingBlockXrecord.Read(tr, btr) : null;
                    FittingRecord inNod = ResolveNodRecord(tr, db, onBlock, btr);

                    AddRecordSection(rows, SEC_XRECORD, onBlock,
                        emptyNote: br == null
                            ? "Đối tượng không phải block — không thể mang dữ liệu fitting."
                            : "Block này KHÔNG có Xrecord fitting.");

                    AddRecordSection(rows, SEC_NOD, inNod,
                        emptyNote: "Không tìm thấy entry tương ứng trong NOD catalog.");

                    AddComparison(rows, onBlock, inNod, br != null);

                    tr.Commit();
                }

                Debug.WriteLine($"{LOG_PREFIX} Inspect THÀNH CÔNG — {rows.Count} dòng.");
                return rows;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {ex.Message}");
                Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                throw; // KHÔNG swallow ở tầng Service (CLAUDE.md §8)
            }
        }

        #endregion

        #region Private — thu thập từng mục

        private static void AddEntityInfo(List<PropertyEntry> rows, Entity ent)
        {
            rows.Add(new PropertyEntry(SEC_ENTITY, "Type", ent.GetType().Name));
            rows.Add(new PropertyEntry(SEC_ENTITY, "Handle", ent.Handle.ToString()));
            rows.Add(new PropertyEntry(SEC_ENTITY, "ObjectId", ent.ObjectId.ToString()));
            rows.Add(new PropertyEntry(SEC_ENTITY, "Layer", ent.Layer ?? ""));
            rows.Add(new PropertyEntry(SEC_ENTITY, "Color", ent.Color?.ToString() ?? ""));
            rows.Add(new PropertyEntry(SEC_ENTITY, "Linetype", ent.Linetype ?? ""));
        }

        /// <summary>
        /// Lấy BlockTableRecord chứa dữ liệu fitting. Với dynamic block, BlockTableRecord của
        /// insert trỏ tới BTR ẩn danh (*U...) — dữ liệu nằm ở BTR gốc (DynamicBlockTableRecord),
        /// nên phải ưu tiên bản có Xrecord.
        /// </summary>
        private static BlockTableRecord ResolveDefinition(Transaction tr, BlockReference br)
        {
            var direct = tr.GetObject(br.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
            if (direct != null && FittingBlockXrecord.Read(tr, direct) != null) return direct;

            if (br.IsDynamicBlock && !br.DynamicBlockTableRecord.IsNull)
            {
                var dyn = tr.GetObject(br.DynamicBlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                if (dyn != null) return dyn;
            }
            return direct;
        }

        private static void AddBlockInfo(List<PropertyEntry> rows, Transaction tr,
            BlockReference br, BlockTableRecord btr)
        {
            rows.Add(new PropertyEntry(SEC_BLOCK, "Block Name", btr?.Name ?? ""));
            rows.Add(new PropertyEntry(SEC_BLOCK, "Is Dynamic", br.IsDynamicBlock ? "Yes" : "No"));
            rows.Add(new PropertyEntry(SEC_BLOCK, "Position", FormatPoint(br.Position)));
            rows.Add(new PropertyEntry(SEC_BLOCK, "Rotation (deg)",
                (br.Rotation * 180.0 / Math.PI).ToString("0.###", CultureInfo.InvariantCulture)));
            rows.Add(new PropertyEntry(SEC_BLOCK, "Scale (X,Y,Z)",
                $"{Fmt(br.ScaleFactors.X)}, {Fmt(br.ScaleFactors.Y)}, {Fmt(br.ScaleFactors.Z)}"));
        }

        private static void AddAttributeInfo(List<PropertyEntry> rows, Transaction tr, BlockReference br)
        {
            int count = 0;
            foreach (ObjectId attId in br.AttributeCollection)
            {
                var att = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                if (att == null) continue;
                rows.Add(new PropertyEntry(SEC_ATTR, att.Tag ?? "", att.TextString ?? ""));
                count++;
            }
            if (count == 0)
                rows.Add(new PropertyEntry(SEC_ATTR, "(trống)", "Block không có AttributeReference nào."));
        }

        /// <summary>
        /// Tìm entry NOD tương ứng. Ưu tiên tra theo BlockGuid lấy từ Xrecord của block. Nếu block
        /// KHÔNG có Xrecord thì dò theo BlockName — để lộ ra trường hợp "NOD còn dữ liệu nhưng
        /// Xrecord trên block đã mất", vốn là dấu hiệu hỏng dữ liệu cần biết.
        /// </summary>
        private static FittingRecord ResolveNodRecord(Transaction tr, Database db,
            FittingRecord onBlock, BlockTableRecord btr)
        {
            if (onBlock != null && !string.IsNullOrEmpty(onBlock.BlockGuid))
                return FittingCatalogStore.Read(tr, db, onBlock.BlockGuid);

            if (btr == null || string.IsNullOrEmpty(btr.Name)) return null;

            return FittingCatalogStore.ReadAll(tr, db)
                .FirstOrDefault(r => string.Equals(r.BlockName, btr.Name, StringComparison.OrdinalIgnoreCase));
        }

        private static void AddRecordSection(List<PropertyEntry> rows, string section,
            FittingRecord rec, string emptyNote)
        {
            if (rec == null)
            {
                rows.Add(new PropertyEntry(section, "(không có)", emptyNote));
                return;
            }

            foreach (var kv in ToFieldMap(rec))
                rows.Add(new PropertyEntry(section, kv.Key, kv.Value));

            if (rec.ExtraProperties != null)
            {
                foreach (var kv in rec.ExtraProperties)
                    rows.Add(new PropertyEntry(section, "extra: " + kv.Key, kv.Value ?? ""));
            }

            if (rec.Accessories != null && rec.Accessories.Count > 0)
            {
                foreach (AccessoryItem a in rec.Accessories)
                    rows.Add(new PropertyEntry(section, "accessory: " + (a.PartId ?? ""), a.Quantity.ToString()));
            }
        }

        /// <summary>
        /// So khớp 2 nơi lưu — mục quan trọng nhất của tab này. Cho biết dữ liệu đang lành hay lệch,
        /// và lệch ở đúng field nào.
        /// </summary>
        private static void AddComparison(List<PropertyEntry> rows,
            FittingRecord onBlock, FittingRecord inNod, bool isBlock)
        {
            if (!isBlock)
            {
                rows.Add(new PropertyEntry(SEC_DIFF, "Kết luận", "Không phải block — không áp dụng."));
                return;
            }

            if (onBlock == null && inNod == null)
            {
                rows.Add(new PropertyEntry(SEC_DIFF, "Kết luận",
                    "Block này CHƯA phải fitting (không có dữ liệu ở cả 2 nơi)."));
                return;
            }

            if (onBlock == null)
            {
                rows.Add(new PropertyEntry(SEC_DIFF, "Kết luận",
                    "CHỈ có trong NOD — Xrecord trên block đã MẤT. Block bị copy/redefine mà không mang theo dữ liệu?", true));
                return;
            }

            if (inNod == null)
            {
                rows.Add(new PropertyEntry(SEC_DIFF, "Kết luận",
                    "CHỈ có trên block — NOD chưa có entry. Chạy Scan Fitting Table để reconcile bổ sung.", true));
                return;
            }

            Dictionary<string, string> a = ToFieldMap(onBlock);
            Dictionary<string, string> b = ToFieldMap(inNod);

            var diffs = a.Keys
                .Where(k => !string.Equals(a[k] ?? "", b.ContainsKey(k) ? b[k] ?? "" : "", StringComparison.Ordinal))
                .ToList();

            if (diffs.Count == 0)
            {
                rows.Add(new PropertyEntry(SEC_DIFF, "Kết luận", "KHỚP — 2 nơi lưu giống nhau."));
                return;
            }

            rows.Add(new PropertyEntry(SEC_DIFF, "Kết luận",
                $"LỆCH {diffs.Count} field. NOD là nguồn gốc, giá trị NOD được coi là đúng.", true));
            foreach (string k in diffs)
            {
                rows.Add(new PropertyEntry(SEC_DIFF, k,
                    $"block = \"{a[k]}\"   |   NOD = \"{(b.ContainsKey(k) ? b[k] : "")}\"", true));
            }
        }

        #endregion

        #region Private — helper

        /// <summary>Đổ các field cố định của record ra map — dùng cho cả hiển thị lẫn so khớp.</summary>
        private static Dictionary<string, string> ToFieldMap(FittingRecord r)
        {
            return new Dictionary<string, string>
            {
                { "FittingGuid",    r.FittingGuid ?? "" },
                { "BlockGuid",      r.BlockGuid ?? "" },
                { "ViewType",       r.ViewType ?? "" },
                { "BlockName",      r.BlockName ?? "" },
                { "FileName",       r.FileName ?? "" },
                { "PartCompleteId", r.PartCompleteId ?? "" },
                { "Name",           r.Name ?? "" },
                { "Description",    r.Description ?? "" },
                { "Mass",           r.Mass ?? "" },
                { "Material",       r.Material ?? "" },
                { "Designer",       r.Designer ?? "" },
                { "Revision",       r.Revision ?? "" },
                { "UoM",            r.UoM ?? "" },
                { "BomType",        r.BomType ?? "" },
                { "Position",       r.Position ?? "" },
                { "Source",         r.Source ?? "" },
                { "CreatedDate",    r.CreatedDate ?? "" },
            };
        }

        private static string Fmt(double d) => d.ToString("0.###", CultureInfo.InvariantCulture);

        private static string FormatPoint(Autodesk.AutoCAD.Geometry.Point3d p) =>
            $"{Fmt(p.X)}, {Fmt(p.Y)}, {Fmt(p.Z)}";

        #endregion
    }
}
