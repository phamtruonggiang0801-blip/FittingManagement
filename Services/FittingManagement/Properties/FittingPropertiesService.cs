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
        private const string SEC_FIELDS  = "2. FITTING TABLE FIELDS";
        private const string SEC_BLOCK   = "3. BLOCK";
        private const string SEC_ATTR    = "4. ATTRIBUTES";
        private const string SEC_XRECORD = "5. FITTING — Xrecord on block";
        private const string SEC_NOD     = "6. FITTING — NOD catalog (source of truth)";
        private const string SEC_DIFF    = "7. RECONCILIATION";
        private const string SEC_TABLE   = "8. FITTING TABLE — cell source";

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
                        rows.Add(new PropertyEntry(SEC_ENTITY, "Error", "Could not read the object.", true));
                        tr.Commit();
                        return rows;
                    }

                    AddEntityInfo(rows, ent);

                    // Đối tượng thuộc Fitting Table đã vẽ mang thẻ nguồn riêng — chọn một dòng chữ
                    // trong bảng phải truy được nó là field nào của fitting nào, và giá trị lúc vẽ
                    // có còn khớp catalog không.
                    AddTableCellInfo(rows, tr, db, ent);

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

                    // Cùng 11 field/label mà cột Fitting Table đang dùng (Type/Source/View File
                    // Name/Part Complete ID/Name/Description/Project Pos./UoM/Weight/Originator/
                    // Created) — user chốt: muốn soi 1 block là thấy NGAY đúng những gì sẽ lên bảng,
                    // không phải tự suy ra từ tên field kỹ thuật (Position/Mass/Designer/CreatedDate).
                    AddAlignedFieldsSection(rows, br != null, inNod ?? onBlock);

                    AddRecordSection(rows, SEC_XRECORD, onBlock,
                        emptyNote: br == null
                            ? "Not a block — it cannot carry fitting data."
                            : "This block has NO fitting Xrecord.");

                    AddRecordSection(rows, SEC_NOD, inNod,
                        emptyNote: "No matching entry found in the NOD catalog.");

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
                rows.Add(new PropertyEntry(SEC_ATTR, "(empty)", "This block has no AttributeReference."));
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

        /// <summary>
        /// Cùng bộ field + LABEL với 11 cột cố định của Fitting Table (xem
        /// <c>FittingTableWindow.FixedColumnHeaders</c>) — dùng label giống hệt để user không phải
        /// tự dịch tên field kỹ thuật (Position/Mass/Designer/CreatedDate) sang tên cột thật.
        /// </summary>
        private static void AddAlignedFieldsSection(List<PropertyEntry> rows, bool isBlock, FittingRecord rec)
        {
            if (!isBlock)
            {
                rows.Add(new PropertyEntry(SEC_FIELDS, "(none)", "Not a block — cannot carry fitting data."));
                return;
            }
            if (rec == null)
            {
                rows.Add(new PropertyEntry(SEC_FIELDS, "(none)", "This block has no fitting data yet."));
                return;
            }

            rows.Add(new PropertyEntry(SEC_FIELDS, "Type", "Block"));
            rows.Add(new PropertyEntry(SEC_FIELDS, "Source", rec.Source ?? ""));
            rows.Add(new PropertyEntry(SEC_FIELDS, "View / File Name",
                !string.IsNullOrWhiteSpace(rec.FileName) ? rec.FileName : rec.BlockName ?? ""));
            rows.Add(new PropertyEntry(SEC_FIELDS, "Part Complete ID", rec.PartCompleteId ?? ""));
            rows.Add(new PropertyEntry(SEC_FIELDS, "Name", rec.Name ?? ""));
            rows.Add(new PropertyEntry(SEC_FIELDS, "Description", rec.Description ?? ""));
            rows.Add(new PropertyEntry(SEC_FIELDS, "Project Pos.", rec.Position ?? ""));
            rows.Add(new PropertyEntry(SEC_FIELDS, "UoM", rec.UoM ?? ""));
            rows.Add(new PropertyEntry(SEC_FIELDS, "Weight", (string.IsNullOrWhiteSpace(rec.Mass) ? "0" : rec.Mass) + " kg"));
            rows.Add(new PropertyEntry(SEC_FIELDS, "Originator", rec.Designer ?? ""));
            rows.Add(new PropertyEntry(SEC_FIELDS, "Created", FormatCreatedDate(rec.CreatedDate)));
        }

        /// <summary>ISO 8601 → "yyyy-MM-dd HH:mm" giống mọi nơi khác trong app (Fitting Table,
        /// dialog...). Giữ chuỗi gốc nếu không parse được — dữ liệu cũ có thể không đúng chuẩn ISO.</summary>
        private static string FormatCreatedDate(string iso)
        {
            if (string.IsNullOrWhiteSpace(iso)) return "";
            return DateTime.TryParse(iso, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out DateTime d)
                ? d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                : iso;
        }

        private static void AddRecordSection(List<PropertyEntry> rows, string section,
            FittingRecord rec, string emptyNote)
        {
            if (rec == null)
            {
                rows.Add(new PropertyEntry(section, "(none)", emptyNote));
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
                rows.Add(new PropertyEntry(SEC_DIFF, "Verdict", "Not a block — not applicable."));
                return;
            }

            if (onBlock == null && inNod == null)
            {
                rows.Add(new PropertyEntry(SEC_DIFF, "Verdict",
                    "This block is NOT a fitting yet — no data in either store."));
                return;
            }

            if (onBlock == null)
            {
                rows.Add(new PropertyEntry(SEC_DIFF, "Verdict",
                    "NOD ONLY — the Xrecord on the block is GONE. Was the block copied or redefined without its data?", true));
                return;
            }

            if (inNod == null)
            {
                rows.Add(new PropertyEntry(SEC_DIFF, "Verdict",
                    "BLOCK ONLY — the NOD has no entry yet. Press Scan to reconcile it in.", true));
                return;
            }

            Dictionary<string, string> a = ToFieldMap(onBlock);
            Dictionary<string, string> b = ToFieldMap(inNod);

            var diffs = a.Keys
                .Where(k => !string.Equals(a[k] ?? "", b.ContainsKey(k) ? b[k] ?? "" : "", StringComparison.Ordinal))
                .ToList();

            if (diffs.Count == 0)
            {
                rows.Add(new PropertyEntry(SEC_DIFF, "Verdict", "MATCH — both stores agree."));
                return;
            }

            rows.Add(new PropertyEntry(SEC_DIFF, "Verdict",
                $"{diffs.Count} field(s) DIFFER. The NOD is the source of truth, so its values win.", true));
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

        /// <summary>
        /// Nếu đối tượng thuộc một Fitting Table đã vẽ, hiện nguồn gốc của ô đó và ĐỐI CHIẾU giá
        /// trị đã vẽ với catalog hiện tại.
        ///
        /// Không thuộc bảng thì KHÔNG thêm mục nào — bảng property vốn đã dài, thêm một mục
        /// "(không có)" cho mọi đối tượng chỉ làm nhiễu.
        /// </summary>
        private static void AddTableCellInfo(List<PropertyEntry> rows, Transaction tr, Database db, Entity ent)
        {
            FittingTableCellTag tag = FittingTableCellStore.Read(tr, ent);
            if (tag == null) return;

            rows.Add(new PropertyEntry(SEC_TABLE, "Table", tag.TableTitle ?? ""));
            rows.Add(new PropertyEntry(SEC_TABLE, "Table ID", tag.TableGuid ?? ""));
            rows.Add(new PropertyEntry(SEC_TABLE, "Row key (Part ID)", tag.PartNumber ?? ""));

            // GUID THẬT của fitting trong NOD — khác Row key ở chỗ không đổi dù Part ID bị sửa lại.
            // Đây là khoá để tra cứu chính xác: dán vào ô tìm kiếm trên tab Fitting Manager
            // (khớp CẢ Ô, không cần gõ dấu *) là nhảy thẳng tới đúng fitting.
            //
            // Rỗng ⇒ ô này thuộc bảng vẽ TRƯỚC bản vá gắn GUID (2026-08-13) — không lùi lại tra
            // được, phải Insert lại bảng một lần để có GUID.
            if (!string.IsNullOrWhiteSpace(tag.FittingGuid))
            {
                rows.Add(new PropertyEntry(SEC_TABLE, "Fitting GUID", tag.FittingGuid));
            }
            else
            {
                rows.Add(new PropertyEntry(SEC_TABLE, "Fitting GUID",
                    "(not tagged — table was drawn before this was tracked; re-run Insert to add it)", true));
            }

            if (!string.IsNullOrWhiteSpace(tag.BlockGuid))
            {
                rows.Add(new PropertyEntry(SEC_TABLE, "Block GUID (this view)", tag.BlockGuid));
            }

            rows.Add(new PropertyEntry(SEC_TABLE, "Field", tag.Field ?? ""));
            rows.Add(new PropertyEntry(SEC_TABLE, "Value when drawn", tag.Value ?? ""));

            string current = LookupCatalogValue(tr, db, tag);
            if (current == null)
            {
                rows.Add(new PropertyEntry(SEC_TABLE, "In catalog now",
                    "Fitting no longer found in the catalog — the table is out of date.", true));
                return;
            }

            bool same = string.Equals((current ?? "").Trim(), (tag.Value ?? "").Trim(),
                StringComparison.OrdinalIgnoreCase);

            rows.Add(new PropertyEntry(SEC_TABLE, "In catalog now", current, !same));
            rows.Add(new PropertyEntry(SEC_TABLE, "Status",
                same ? "Up to date." : "STALE — re-run Insert to refresh this table.", !same));
        }

        /// <summary>
        /// Giá trị HIỆN TẠI trong catalog cho đúng field mà ô này vẽ ra. Null nếu không còn tìm
        /// thấy fitting.
        ///
        /// Ưu tiên tra theo <see cref="FittingTableCellTag.FittingGuid"/> — đó là khoá THẬT, không
        /// đổi dù Part ID có bị sửa lại sau này. Chỉ lùi về so PartNumber/FileName khi ô không có
        /// GUID (bảng vẽ trước bản vá gắn GUID), và khi đó chấp nhận rủi ro Part ID trùng/đổi tên.
        /// </summary>
        private static string LookupCatalogValue(Transaction tr, Database db, FittingTableCellTag tag)
        {
            string guid = (tag.FittingGuid ?? "").Trim();
            string key = (tag.PartNumber ?? "").Trim();
            if (guid.Length == 0 && key.Length == 0) return null;

            foreach (FittingRecord r in FittingCatalogStore.ReadAll(tr, db))
            {
                bool match = guid.Length > 0
                    ? string.Equals(r.FittingGuid ?? "", guid, StringComparison.OrdinalIgnoreCase)
                    : string.Equals(r.PartCompleteId ?? "", key, StringComparison.OrdinalIgnoreCase)
                      || string.Equals(r.FileName ?? "", key, StringComparison.OrdinalIgnoreCase);
                if (!match) continue;

                switch ((tag.Field ?? "").ToLowerInvariant())
                {
                    case "pos":         return r.Position ?? "";
                    case "vault name":  return r.BlockName ?? "";
                    case "part id":     return r.PartCompleteId ?? "";
                    case "x.class":     return r.Name ?? "";
                    case "description": return r.Description ?? "";
                    case "weight":      return (r.Mass ?? "0") + " kg";
                    case "designer":    return r.Designer ?? "";
                    case "views":       return tag.Value;   // tên block, không đổi theo catalog
                    default:            return tag.Value;
                }
            }
            return null;
        }

        private static string Fmt(double d) => d.ToString("0.###", CultureInfo.InvariantCulture);

        private static string FormatPoint(Autodesk.AutoCAD.Geometry.Point3d p) =>
            $"{Fmt(p.X)}, {Fmt(p.Y)}, {Fmt(p.Z)}";

        #endregion
    }
}
