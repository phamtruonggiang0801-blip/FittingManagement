using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Sync
{
    /// <summary>
    /// Dò/xử lý lệch dữ liệu giữa catalog và attribute trên bản vẽ.
    /// Xem <see cref="IFittingSyncService"/> cho vai trò và quy ước chủ sở hữu dữ liệu.
    /// </summary>
    public class FittingSyncService : IFittingSyncService
    {
        #region Fields

        private const string LOG_PREFIX = "[FittingSyncService]";

        /// <summary>
        /// Ánh xạ tag attribute → field của <see cref="FittingRecord"/>.
        /// Phải khớp CHÍNH XÁC danh sách mà <c>FittingBlockUtility.BuildCatalogPropDict</c> ghi
        /// xuống — lệch một tag là dò ra "lệch" giả suốt ngày.
        /// </summary>
        private static readonly Dictionary<string, Func<FittingRecord, string>> FIELD_MAP =
            new Dictionary<string, Func<FittingRecord, string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["PART_NUMBER"] = r => r.PartCompleteId,
                ["DESCRIPTION"] = r => r.Description,
                ["MATERIAL"]    = r => r.Material,
                ["MASS"]        = r => r.Mass,
                ["REVISION"]    = r => r.Revision,
                ["DESIGNER"]    = r => r.Designer,
                ["TITLE"]       = r => r.Name,
                ["BOM_TYPE"]    = r => r.BomType,
                ["UOM"]         = r => r.UoM,
                ["POS_NUM"]     = r => r.Position,
            };

        #endregion

        #region Detect

        /// <summary>Dò lệch — xem ghi chú hiệu năng ở interface.</summary>
        public FittingDriftReport Detect(Database db, IList<FittingGroup> groups, int instanceLimit)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));

            var report = new FittingDriftReport();
            if (groups == null || groups.Count == 0) return report;

            var sw = Stopwatch.StartNew();

            try
            {
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    ObjectId msId = SymbolUtilityServices.GetBlockModelSpaceId(db);

                    // Gom trước danh sách instance để biết TỔNG chi phí, rồi mới quyết định có làm
                    // hay không. Đọc nửa chừng rồi bỏ dở thì vừa tốn thời gian vừa cho kết quả sai.
                    var work = new List<Tuple<FittingGroup, FittingRecord, List<ObjectId>>>();
                    int total = 0;

                    foreach (FittingGroup g in groups)
                    {
                        if (g?.Views == null) continue;

                        foreach (FittingRecord view in g.Views)
                        {
                            if (string.IsNullOrWhiteSpace(view.BlockName) || !bt.Has(view.BlockName))
                                continue;

                            var btr = (BlockTableRecord)tr.GetObject(bt[view.BlockName], OpenMode.ForRead);
                            if (!btr.HasAttributeDefinitions) continue; // không có attribute ⇒ không thể lệch

                            List<ObjectId> refs = ModelSpaceReferences(tr, btr, msId);
                            if (refs.Count == 0) continue;

                            total += refs.Count;
                            work.Add(Tuple.Create(g, view, refs));
                        }
                    }

                    if (total > instanceLimit)
                    {
                        report.Skipped = true;
                        report.InstancesScanned = 0;
                        report.SkipReason =
                            $"Bản vẽ có {total} instance fitting (ngưỡng {instanceLimit}) — bỏ qua dò lệch " +
                            "để không làm chậm palette. Dùng menu chuột phải → Check Data Sync khi cần.";
                        tr.Commit();

                        Debug.WriteLine($"{LOG_PREFIX} BỎ QUA dò lệch: {total} instance > ngưỡng {instanceLimit}.");
                        return report;
                    }

                    foreach (var item in work)
                    {
                        FittingDrift drift = DetectOne(tr, item.Item1, item.Item2, item.Item3);
                        if (drift != null) report.Drifts.Add(drift);
                    }

                    report.InstancesScanned = total;
                    tr.Commit();
                }

                sw.Stop();
                report.ElapsedMs = sw.ElapsedMilliseconds;

                Debug.WriteLine($"{LOG_PREFIX} Dò lệch xong — {report.InstancesScanned} instance, " +
                                $"{report.Drifts.Count} fitting lệch, {report.ElapsedMs} ms.");

                LogDriftBreakdown(report);
                return report;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI Detect: {ex.Message}");
                Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                throw; // KHÔNG swallow ở tầng Service (CLAUDE.md §8)
            }
        }

        /// <summary>
        /// Thống kê FIELD nào hay lệch, kèm vài ví dụ giá trị hai bên.
        ///
        /// Cần thiết vì con số "121/121 fitting lệch" tự nó vô dụng: không biết đó là lệch thật hay
        /// tool báo nhầm. Biết field nào chiếm đa số là ra ngay nguyên nhân — vd toàn POS_NUM thì
        /// lỗi nằm ở chỗ gán Position không đẩy xuống attribute, chứ user chẳng sửa tay gì cả.
        /// </summary>
        private static void LogDriftBreakdown(FittingDriftReport report)
        {
            if (report.Drifts.Count == 0) return;

            var byField = report.Drifts
                .SelectMany(d => d.Diffs)
                .GroupBy(d => d.Field, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count())
                .ToList();

            Debug.WriteLine($"{LOG_PREFIX}   -- field nào lệch --");
            foreach (var g in byField)
            {
                var sample = g.First();
                Debug.WriteLine($"{LOG_PREFIX}     {g.Key,-14} {g.Count(),4} lần   " +
                                $"vd catalog='{Trim(sample.InCatalog)}' | bản vẽ='{Trim(sample.OnDrawing)}'");
            }

            int disagree = report.Drifts.Count(d => d.InstancesDisagree);
            if (disagree > 0)
                Debug.WriteLine($"{LOG_PREFIX}     ({disagree} fitting có các instance mâu thuẫn nhau ⇒ chỉ push được)");
        }

        /// <summary>Cắt ngắn giá trị cho một dòng log khỏi tràn.</summary>
        private static string Trim(string s)
        {
            s = (s ?? "").Replace("\n", " ").Replace("\r", " ");
            return s.Length <= 40 ? s : s.Substring(0, 37) + "…";
        }

        /// <summary>
        /// So một view block với record của nó. Trả null nếu không lệch.
        /// CHỈ so tag mà block THẬT SỰ có — block thiếu POS_NUM thì đó không phải lệch.
        /// </summary>
        private static FittingDrift DetectOne(Transaction tr, FittingGroup group, FittingRecord rec,
            List<ObjectId> refs)
        {
            var onDrawing = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool disagree = false;

            foreach (ObjectId refId in refs)
            {
                var br = tr.GetObject(refId, OpenMode.ForRead) as BlockReference;
                if (br == null) continue;

                foreach (ObjectId attId in br.AttributeCollection)
                {
                    var att = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                    if (att == null || !FIELD_MAP.ContainsKey(att.Tag)) continue;

                    string value = att.TextString ?? "";

                    if (!onDrawing.TryGetValue(att.Tag, out string seen)) onDrawing[att.Tag] = value;
                    else if (!Same(seen, value)) disagree = true; // 2 instance mâu thuẫn nhau
                }
            }

            var diffs = new List<FittingFieldDiff>();
            foreach (KeyValuePair<string, string> pair in onDrawing)
            {
                string expected = FIELD_MAP[pair.Key](rec) ?? "";
                if (Same(expected, pair.Value)) continue;

                diffs.Add(new FittingFieldDiff
                {
                    Field = pair.Key,
                    InCatalog = expected,
                    OnDrawing = pair.Value
                });
            }

            if (diffs.Count == 0) return null;

            return new FittingDrift
            {
                Group = group,
                BlockName = rec.BlockName,
                Diffs = diffs,
                InstancesDisagree = disagree
            };
        }

        /// <summary>
        /// BlockReference nằm TRỰC TIẾP trong Model Space. Dùng chỉ mục sẵn có của AutoCAD thay vì
        /// duyệt model space — đây là điểm giữ cho phép dò không phụ thuộc độ nặng bản vẽ.
        /// </summary>
        private static List<ObjectId> ModelSpaceReferences(Transaction tr, BlockTableRecord btr, ObjectId msId)
        {
            var ids = new List<ObjectId>();

            foreach (ObjectId refId in btr.GetBlockReferenceIds(true, false))
            {
                var br = tr.GetObject(refId, OpenMode.ForRead) as BlockReference;
                if (br != null && br.OwnerId == msId) ids.Add(refId);
            }
            return ids;
        }

        /// <summary>
        /// So hai giá trị attribute. Bỏ qua khoảng trắng đầu/cuối và phân biệt hoa thường —
        /// AutoCAD hay tự thêm space, mà báo "lệch" vì một dấu cách thì user mất niềm tin ngay.
        /// </summary>
        private static bool Same(string a, string b) =>
            string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

        #endregion

        #region So bảng đã vẽ với catalog

        /// <summary>So mọi Fitting Table đã vẽ với catalog. Xem interface cho vai trò.</summary>
        public List<FittingTableDiff> CompareDrawnTables(Database db, IList<FittingGroup> groups)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));

            var diffs = new List<FittingTableDiff>();
            if (groups == null || groups.Count == 0) return diffs;

            // Bảng gom hàng theo Part ID, thiếu Part ID thì lấy File Name — phải tra theo CẢ HAI,
            // nếu không mọi fitting chưa có Part ID đều bị báo "thừa trong bảng".
            var byKey = new Dictionary<string, FittingGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (FittingGroup g in groups)
            {
                if (g == null) continue;
                if (!string.IsNullOrWhiteSpace(g.PartCompleteId)) byKey[g.PartCompleteId] = g;
                if (!string.IsNullOrWhiteSpace(g.FileName) && !byKey.ContainsKey(g.FileName))
                    byKey[g.FileName] = g;
            }

            try
            {
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    // Ảnh chụp THỰC TẾ đang có trên bản vẽ. Thiếu bước này thì xoá một ô hay một
                    // hình trong bảng sẽ KHÔNG ai phát hiện: bản chụp Xrecord vẫn nguyên vì nó ghi
                    // "lúc vẽ có gì", không phải "bây giờ còn gì".
                    Dictionary<string, string> live = CollectLiveCells(tr, db);

                    foreach (FittingTableData table in FittingTableStore.ReadAll(tr, db))
                    {
                        foreach (FittingTableRow row in table.Rows)
                        {
                            // A. Bảng so với BẢN VẼ — ô/hình bị xoá hoặc bị sửa tay.
                            CompareRowAgainstDrawing(table, row, live, diffs);

                            // B. Bảng so với CATALOG — dữ liệu đã cũ so với palette.
                            if (!byKey.TryGetValue(row.PartNumber ?? "", out FittingGroup g))
                            {
                                diffs.Add(new FittingTableDiff
                                {
                                    TableTitle = table.Title,
                                    PartNumber = row.PartNumber,
                                    Kind = "extra-in-table"
                                });
                                continue;
                            }
                            CompareRow(table, row, g, diffs);
                        }
                    }
                    tr.Commit();
                }

                Debug.WriteLine($"{LOG_PREFIX} So bảng đã vẽ: {diffs.Count} khác biệt.");
                foreach (FittingTableDiff d in diffs.Take(15))
                    Debug.WriteLine($"{LOG_PREFIX}   [{d.TableTitle}] {d}");

                return diffs;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI CompareDrawnTables: {ex.Message}");
                throw;
            }
        }

        /// <summary>Bảy cột chữ mà bảng vẽ ra — phải khớp danh sách gắn thẻ trong InsertFittingTable.</summary>
        private static readonly string[] TABLE_FIELDS =
            { "Pos", "Vault Name", "Part ID", "X.Class", "Description", "Weight", "Designer" };

        /// <summary>
        /// Quét Model Space, thu về giá trị HIỆN TẠI của mọi ô đang mang thẻ Fitting Table.
        ///
        /// Khoá gồm cả tên block với ô Views, vì một hàng có nhiều view block cùng Field="Views" —
        /// không tách ra thì xoá một view mà vẫn còn view khác sẽ bị coi là "còn đủ".
        /// </summary>
        private static Dictionary<string, string> CollectLiveCells(Transaction tr, Database db)
        {
            var live = new Dictionary<string, string>(StringComparer.Ordinal);

            var ms = (BlockTableRecord)tr.GetObject(
                SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);

            foreach (ObjectId id in ms)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.ExtensionDictionary == ObjectId.Null) continue;

                FittingTableCellTag tag = FittingTableCellStore.Read(tr, ent);
                if (tag == null) continue;

                // Giá trị đang hiện: MText lấy text thuần (bỏ mã định dạng), block lấy tên.
                string current =
                    ent is MText mt ? mt.Text :
                    ent is BlockReference br ? br.Name :
                    tag.Value;

                live[CellKey(tag.TableGuid, tag.PartNumber, tag.Field, tag.Value)] = current ?? "";
            }

            return live;
        }

        /// <summary>Khoá định danh một ô. Ô Views kèm tên block vì một hàng có nhiều view.</summary>
        private static string CellKey(string tableGuid, string partNumber, string field, string viewBlock)
        {
            string key = $"{tableGuid}{partNumber}{field}";
            return string.Equals(field, "Views", StringComparison.OrdinalIgnoreCase)
                ? key + "" + viewBlock
                : key;
        }

        /// <summary>
        /// So một hàng của bản chụp với những gì THẬT SỰ còn trên bản vẽ.
        ///
        /// Bắt hai loại hỏng mà phép so với catalog không thấy:
        ///   • ô/hình bị **XOÁ** khỏi bảng ⇒ `deleted-in-drawing`
        ///   • ô bị **SỬA TAY** trên bản vẽ ⇒ `edited-in-drawing`
        /// </summary>
        private static void CompareRowAgainstDrawing(FittingTableData table, FittingTableRow row,
            Dictionary<string, string> live, List<FittingTableDiff> diffs)
        {
            void CheckCell(string field, string drawnValue)
            {
                string key = CellKey(table.TableGuid, row.PartNumber, field, drawnValue);

                if (!live.TryGetValue(key, out string current))
                {
                    diffs.Add(new FittingTableDiff
                    {
                        TableTitle = table.Title,
                        PartNumber = row.PartNumber,
                        Field = field,
                        InTable = drawnValue,
                        Kind = "deleted-in-drawing"
                    });
                    return;
                }

                // Bỏ MỌI khoảng trắng khi so: BreakLongTokens có chèn ngắt dòng vào từ dài, nên
                // text đọc lại từ MText không giống hệt chuỗi gốc dù nội dung không đổi.
                if (NoSpace(current) == NoSpace(drawnValue)) return;

                diffs.Add(new FittingTableDiff
                {
                    TableTitle = table.Title,
                    PartNumber = row.PartNumber,
                    Field = field,
                    InTable = current,
                    InCatalog = drawnValue,     // giá trị lúc vẽ — mốc để biết đã bị sửa
                    Kind = "edited-in-drawing"
                });
            }

            CheckCell("Pos", row.Position ?? "");
            CheckCell("Vault Name", row.VaultName ?? "");
            CheckCell("Part ID", row.PartNumber ?? "");
            CheckCell("X.Class", row.Title ?? "");
            CheckCell("Description", row.Description ?? "");
            CheckCell("Weight", (row.Mass ?? "0") + " kg");
            CheckCell("Designer", row.Designer ?? "");

            foreach (string block in row.ViewBlocks ?? new List<string>())
                CheckCell("Views", block ?? "");
        }

        /// <summary>
        /// Giá trị Part ID mà bảng THỰC SỰ vẽ ra cho fitting này: <c>PartCompleteId</c>, thiếu thì
        /// lùi về <c>FileName</c> — đúng quy tắc gom hàng của bảng (xem <c>byKey</c> ở
        /// <c>CompareTableAgainstCatalog</c> và cảnh báo trong hộp thoại Pre-flight).
        /// </summary>
        private static string EffectivePartId(FittingGroup g)
        {
            if (g == null) return "";
            return !string.IsNullOrWhiteSpace(g.PartCompleteId) ? g.PartCompleteId : (g.FileName ?? "");
        }

        /// <summary>Bỏ mọi khoảng trắng để so nội dung, không so cách trình bày.</summary>
        private static string NoSpace(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";

            var sb = new StringBuilder(s.Length);
            foreach (char c in s) if (!char.IsWhiteSpace(c)) sb.Append(char.ToUpperInvariant(c));
            return sb.ToString();
        }

        /// <summary>So từng field của một hàng bảng với fitting tương ứng trong catalog.</summary>
        private static void CompareRow(FittingTableData table, FittingTableRow row, FittingGroup g,
            List<FittingTableDiff> diffs)
        {
            void Check(string field, string inTable, string inCatalog)
            {
                if (Same(inTable, inCatalog)) return;

                diffs.Add(new FittingTableDiff
                {
                    TableTitle = table.Title,
                    PartNumber = row.PartNumber,
                    Field = field,
                    InTable = inTable ?? "",
                    InCatalog = inCatalog ?? "",
                    Kind = "changed"
                });
            }

            // Chỉ so những field THẬT SỰ hiện trên bảng. So thêm field không vẽ ra thì báo lệch mà
            // user nhìn vào bảng chẳng thấy gì khác — vô nghĩa.
            Check("Pos", row.Position, g.Position);

            // Part ID phải so với GIÁ TRỊ THẬT SỰ ĐƯỢC VẼ, không phải với PartCompleteId thô.
            //
            // Bảng gom hàng theo Part ID, thiếu Part ID thì LẤY FILE NAME — chính hộp thoại Pre-flight
            // cũng báo trước điều đó ("these will fall back to File Name"), và hàm dựng `byKey` ở trên
            // cũng đã tra theo cả hai. Nhưng chỗ SO SÁNH này lại quên áp cùng quy tắc, nên fitting nào
            // chưa có Part Complete ID đều bị báo "Out of date" oan: bảng ghi File Name còn catalog
            // rỗng (user báo 2026-08-14J — 2 dòng "2000045993" và "71-54735-Pin 60-OverLift (-20)").
            Check("Part ID", row.PartNumber, EffectivePartId(g));
            Check("X.Class", row.Title, g.Name);
            Check("Description", row.Description, g.Description);
            Check("Weight", row.Mass, g.Mass);
            Check("Designer", row.Designer, g.Designer);
        }

        #endregion

        #region Push / Pull

        /// <summary>Ghi đè attribute trên bản vẽ theo catalog.</summary>
        public int Push(Database db, IEnumerable<FittingDrift> drifts)
        {
            return Apply(db, drifts, pullFirst: false);
        }

        /// <summary>Cập nhật catalog theo bản vẽ, rồi đẩy ngược xuống mọi instance.</summary>
        public int Pull(Database db, IEnumerable<FittingDrift> drifts)
        {
            return Apply(db, drifts, pullFirst: true);
        }

        /// <summary>
        /// Lõi chung của Push/Pull. Khác nhau đúng một bước: Pull cập nhật record TRƯỚC rồi mới
        /// ghi xuống. Sau đó cả hai đều đẩy xuống attribute để mọi instance thống nhất — có vậy
        /// lần dò sau mới sạch.
        /// </summary>
        private int Apply(Database db, IEnumerable<FittingDrift> drifts, bool pullFirst)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));

            List<FittingDrift> list = (drifts ?? Enumerable.Empty<FittingDrift>())
                .Where(d => d?.Group?.Views != null)
                .Where(d => !pullFirst || d.CanPull) // Pull: bỏ qua drift mâu thuẫn nội bộ
                .ToList();

            if (list.Count == 0) return 0;

            Debug.WriteLine($"{LOG_PREFIX} {(pullFirst ? "PULL" : "PUSH")} {list.Count} fitting...");
            int done = 0;

            try
            {
                using (FittingDataChangedNotifier.Batch())
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);

                    foreach (FittingDrift drift in list)
                    {
                        FittingRecord rec = drift.Group.Views
                            .FirstOrDefault(v => string.Equals(v.BlockName, drift.BlockName,
                                StringComparison.OrdinalIgnoreCase));
                        if (rec == null) continue;

                        if (pullFirst) ApplyDrawingValuesToRecord(drift, rec, drift.Group);

                        BlockTableRecord btr = bt.Has(rec.BlockName)
                            ? tr.GetObject(bt[rec.BlockName], OpenMode.ForWrite) as BlockTableRecord
                            : null;

                        // Pull đổi dữ liệu ⇒ phải lưu lại. Push không đổi record nhưng vẫn lưu để
                        // hard pointer chống purge được gắn lại nếu thiếu — rẻ và tự lành.
                        FittingCatalogStore.Save(tr, db, btr, rec);

                        PushToDrawing(tr, db, btr, rec);
                        done++;
                    }

                    tr.Commit();
                }

                Debug.WriteLine($"{LOG_PREFIX} {(pullFirst ? "PULL" : "PUSH")} THÀNH CÔNG — {done} fitting.");
                return done;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {ex.Message}");
                Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                throw;
            }
        }

        /// <summary>
        /// Chép giá trị đang có trên bản vẽ vào record (và vào group để grid hiện ngay).
        /// Position được ghi cho MỌI view của fitting — các view luôn chia sẻ cùng một Position.
        /// </summary>
        private static void ApplyDrawingValuesToRecord(FittingDrift drift, FittingRecord rec, FittingGroup group)
        {
            foreach (FittingFieldDiff d in drift.Diffs)
            {
                string v = d.OnDrawing ?? "";

                switch (d.Field.ToUpperInvariant())
                {
                    case "PART_NUMBER": rec.PartCompleteId = v; group.PartCompleteId = v; break;
                    case "DESCRIPTION": rec.Description = v; group.Description = v; break;
                    case "MATERIAL":    rec.Material = v;    group.Material = v;    break;
                    case "MASS":        rec.Mass = v;        group.Mass = v;        break;
                    case "REVISION":    rec.Revision = v;    group.Revision = v;    break;
                    case "DESIGNER":    rec.Designer = v;    group.Designer = v;    break;
                    case "TITLE":       rec.Name = v;        group.Name = v;        break;
                    case "BOM_TYPE":    rec.BomType = FittingBomType.Normalize(v); group.BomType = rec.BomType; break;
                    case "UOM":         rec.UoM = v;         group.UoM = v;         break;

                    case "POS_NUM":
                        rec.Position = v;
                        group.Position = v;
                        foreach (FittingRecord other in group.Views) other.Position = v;
                        break;
                }
            }
        }

        /// <summary>Đẩy record xuống attribute (định nghĩa + mọi instance).</summary>
        private static void PushToDrawing(Transaction tr, Database db, BlockTableRecord btr, FittingRecord rec)
        {
            if (btr == null) return;

            try
            {
                CatalogItem item = ToCatalogItem(rec);
                FittingBlockUtility.EmbedCatalogProperties(btr, tr, item);
                FittingBlockUtility.SyncAttributeReferences(db, tr, rec.BlockName, item);
            }
            catch (Exception ex)
            {
                // Dữ liệu gốc (NOD + Xrecord) đã lưu xong; attribute chỉ là bản sao hiển thị.
                Debug.WriteLine($"{LOG_PREFIX} Đẩy attribute cho '{rec.BlockName}' LỖI (bỏ qua): {ex.Message}");
            }
        }

        private static CatalogItem ToCatalogItem(FittingRecord r) => new CatalogItem
        {
            EntityType = "Block",
            BlockName = r.BlockName,
            PartNumber = r.PartCompleteId ?? "",
            Title = r.Name ?? "",
            Description = r.Description ?? "",
            Material = r.Material ?? "",
            Mass = r.Mass ?? "",
            Revision = r.Revision ?? "",
            Designer = r.Designer ?? "",
            UoM = r.UoM ?? "",
            BomType = r.BomType ?? "",
            ProjectPosNum = r.Position ?? ""
        };

        #endregion
    }
}
