using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Colors;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Chứa các hàm tiện ích xử lý Block, Layer, Attribute tĩnh.
    /// Hoàn toàn KHÔNG chứa logic tương tác UI hay Editor (Prompt).
    /// </summary>
    public static class FittingBlockUtility
    {
        /// <summary>
        /// Kiểm tra và tạo Layer nếu chưa tồn tại.
        /// </summary>
        public static void CheckAndCreateLayer(Database db, Transaction tr, string name, short colorIndex)
        {
            LayerTable lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (!lt.Has(name))
            {
                lt.UpgradeOpen();
                LayerTableRecord ltr = new LayerTableRecord
                {
                    Name = name,
                    Color = Color.FromColorIndex(ColorMethod.ByAci, colorIndex)
                };
                lt.Add(ltr);
                tr.AddNewlyCreatedDBObject(ltr, true);
            }
        }

        /// <summary>
        /// Thêm định nghĩa Attribute (tàng hình) vào Block Table Record.
        /// </summary>
        public static void AddAttributeDef(BlockTableRecord btr, Transaction tr, string tag, string val, string prompt, bool inv)
        {
            AttributeDefinition att = new AttributeDefinition
            {
                Position = new Point3d(0, 0, 0),
                Tag = tag,
                TextString = val ?? "",
                Prompt = prompt,
                Invisible = inv,
                Height = 2.5
            };
            btr.AppendEntity(att);
            tr.AddNewlyCreatedDBObject(att, true);
        }

        /// <summary>
        /// Chèn Block Reference vào ModelSpace và gán các Attribute từ định nghĩa, scale đều 3 trục
        /// theo <paramref name="scale"/> (mặc định 1.0 = giữ nguyên kích thước gốc).
        /// Trả về ObjectId của BlockReference vừa tạo (dùng khi cần đọc lại GeometricExtents sau đó).
        /// </summary>
        public static ObjectId InsertBlockReference(Database db, Transaction tr, ObjectId btrId, Point3d pos, double scale = 1.0)
        {
            BlockTableRecord ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
            BlockReference br = new BlockReference(pos, btrId);
            if (scale != 1.0) br.ScaleFactors = new Scale3d(scale, scale, scale);
            ms.AppendEntity(br);
            tr.AddNewlyCreatedDBObject(br, true);

            BlockTableRecord btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            foreach (ObjectId id in btr)
            {
                Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent is AttributeDefinition ad)
                {
                    AttributeReference ar = new AttributeReference();
                    ar.SetAttributeFromBlock(ad, br.BlockTransform);
                    br.AttributeCollection.AppendAttribute(ar);
                    tr.AddNewlyCreatedDBObject(ar, true);
                }
            }

            return br.ObjectId;
        }

        /// <summary>
        /// Trả về ObjectId của block definition trong drawing hiện tại — nếu đã có thì dùng luôn,
        /// nếu chưa có và <paramref name="filePath"/> hợp lệ thì load từ file .dwg phụ (side database).
        /// Trả về <see cref="ObjectId.Null"/> nếu không tìm/load được (không có trong drawing VÀ
        /// không có file hoặc file không tồn tại).
        /// </summary>
        public static ObjectId ResolveOrLoadBlockDefinition(Database db, Transaction tr, BlockTable bt, string blockName, string filePath)
        {
            if (string.IsNullOrEmpty(blockName)) return ObjectId.Null;
            if (bt.Has(blockName)) return bt[blockName];
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return ObjectId.Null;

            using (Database sideDb = new Database(false, true))
            {
                sideDb.ReadDwgFile(filePath, FileShare.Read, true, "");
                sideDb.Insunits = db.Insunits;

                // Dọn block KHÔNG được tham chiếu trong file .dwg trước khi Insert.
                // Lý do: db.Insert clone CẢ symbol table của side database sang drawing đích; file fitting
                // được wblock ra từ bản vẽ dự án nên mang theo rác tích tụ (kiểu 71-54949-02$0$..._ACMFILLED15
                // — mẫu "$0$" là tên AutoCAD tự đổi khi bind xref/trùng tên). Rác đó không hiển thị gì
                // nhưng vẫn bị clone, và block nào đích đã có sẵn thì AutoCAD in
                // "Duplicate definition of block X ignored." — mỗi file lặp lại cùng bộ, hàng trăm dòng,
                // và chính việc in ra đó làm lần chèn đầu tiên chậm hẳn.
                // Purge KHÔNG đụng tới block đang được dùng: model space là layout (không bao giờ purge
                // được) và mọi block mà hình fitting tham chiếu đều "không purge được" theo đúng định nghĩa.
                int before = CountBlocks(sideDb);
                int purged = PurgeUnreferencedBlocks(sideDb);
                // Purge chuẩn không đụng được block fill của AM (dictionary AM giữ) → phải tự dọn theo
                // khả năng-với-tới. Làm NGAY LÚC NẠP để các file .dwg đã xuất từ trước cũng được hưởng,
                // không phải export lại toàn bộ.
                int unreachable = RemoveUnreachableAcmBlocks(sideDb);
                FileLogger.Log("[FittingBlockUtility]",
                    $"LOAD BLOCK '{blockName}': side db có {before} block, purge {purged} + gỡ {unreachable} block AM không dùng tới " +
                    $"→ clone {before - purged - unreachable} block sang drawing.");

                // Purge ra 0 nghĩa là 362 block kia ĐANG ĐƯỢC THAM CHIẾU chứ không phải rác — cần biết
                // chúng là gì mới quyết định được cách dọn. Dump chi tiết ĐÚNG 1 LẦN mỗi session để
                // không làm phình log.
                DumpSideDbContentsOnce(sideDb, blockName, filePath);

                return db.Insert(blockName, sideDb, true);
            }
        }

        /// <summary>Đã dump chi tiết nội dung side database chưa (chỉ làm 1 lần mỗi session).</summary>
        private static bool _dumpedSideDbOnce;

        /// <summary>
        /// [DIAG] Dump 1 LẦN nội dung side database của file .dwg fitting: model space có gì, block table
        /// gồm những loại nào, và block nào THẬT SỰ được model space tham chiếu.
        /// Mục đích: purge trả 0 nghĩa là mọi block đều "đang được dùng" — cần biết ai dùng chúng thì mới
        /// biết dọn ở đâu (export .dwg? sửa cách tạo block? chấp nhận?).
        /// </summary>
        private static void DumpSideDbContentsOnce(Database sideDb, string blockName, string filePath)
        {
            if (_dumpedSideDbOnce) return;
            _dumpedSideDbOnce = true;

            try
            {
                using (var tr = sideDb.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(sideDb.BlockTableId, OpenMode.ForRead);

                    int layouts = 0, anonymous = 0, acmFilled = 0, xrefBound = 0, others = 0, empty = 0;
                    var otherNames = new List<string>();
                    foreach (ObjectId id in bt)
                    {
                        var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                        int entCount = 0;
                        foreach (ObjectId _ in btr) entCount++;
                        if (entCount == 0) empty++;

                        string n = btr.Name ?? "";
                        if (btr.IsLayout) layouts++;
                        else if (btr.IsAnonymous || n.StartsWith("*")) anonymous++;
                        else if (n.IndexOf("_ACMFILLED", StringComparison.OrdinalIgnoreCase) >= 0) acmFilled++;
                        else if (n.Contains("$0$") || n.Contains("$1$")) xrefBound++;
                        else { others++; if (otherNames.Count < 25) otherNames.Add($"{n}({entCount})"); }
                    }

                    // Block mà MODEL SPACE thật sự chèn — đây mới là thứ hình fitting cần.
                    var msRefs = new List<string>();
                    int msEntities = 0;
                    var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(sideDb), OpenMode.ForRead);
                    foreach (ObjectId id in ms)
                    {
                        msEntities++;
                        if (tr.GetObject(id, OpenMode.ForRead) is BlockReference br)
                        {
                            var refBtr = tr.GetObject(br.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                            if (refBtr != null && !msRefs.Contains(refBtr.Name)) msRefs.Add(refBtr.Name);
                        }
                    }

                    FileLogger.Log("[FittingBlockUtility]",
                        $"=== DUMP side db 1 lần — file '{filePath}' (block '{blockName}') ===\n" +
                        $"  Block table: layouts={layouts} anonymous={anonymous} _ACMFILLED={acmFilled} " +
                        $"xref-bound($0$)={xrefBound} khác={others} | block RỖNG (0 entity)={empty}\n" +
                        $"  Model space: {msEntities} entity, chèn {msRefs.Count} block: " +
                        string.Join(", ", msRefs.Take(15)) + (msRefs.Count > 15 ? $" ...(+{msRefs.Count - 15})" : "") + "\n" +
                        $"  Tên block nhóm 'khác' (tối đa 25, kèm số entity): " + string.Join(", ", otherNames));

                    tr.Commit();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FittingBlockUtility] DumpSideDbContentsOnce bỏ qua lỗi: {ex.Message}");
            }
        }

        /// <summary>
        /// Xoá các block KHÔNG với tới được từ layout nào, mà `Purge` lại từ chối xoá.
        /// Vì sao cần: block fill của AutoCAD Mechanical (`_ACMFILLED*`) được giữ bởi dictionary nội bộ
        /// của AM chứ không phải bởi entity trong bản vẽ → AutoCAD coi là "đang tham chiếu" nên PURGE trả
        /// 0, dù model space không hề chèn cái nào. Đo thật trên file fitting: 362 block thì 358 là
        /// `_ACMFILLED*`, model space chỉ chèn 2 block. Đám này bị clone theo mỗi lần nạp → hàng trăm dòng
        /// "Duplicate definition ... ignored" và ~780 ms mỗi view.
        /// Cách làm: tự đi từ MỌI layout theo BlockReference để dựng tập block THẬT SỰ dùng tới, rồi xoá
        /// phần còn lại — nhưng CHỈ xoá block có tên đúng mẫu rác đã biết, để không đụng nhầm block lạ.
        /// Trả về số block đã xoá.
        /// </summary>
        public static int RemoveUnreachableAcmBlocks(Database targetDb)
        {
            int removed = 0;
            try
            {
                using (var tr = targetDb.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(targetDb.BlockTableId, OpenMode.ForRead);

                    // 1. Tập block với tới được: bắt đầu từ mọi layout, đi theo BlockReference lồng nhau.
                    var reachable = new HashSet<ObjectId>();
                    foreach (ObjectId id in bt)
                    {
                        var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                        if (btr.IsLayout) MarkReachable(tr, btr, reachable, 0);
                    }

                    // 2. Xoá block không với tới được VÀ tên đúng mẫu rác đã biết.
                    foreach (ObjectId id in bt)
                    {
                        var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                        if (btr.IsLayout) continue;
                        if (reachable.Contains(id)) continue;
                        if (!LooksLikeAcmFillJunk(btr.Name)) continue;

                        try
                        {
                            var w = (BlockTableRecord)tr.GetObject(id, OpenMode.ForWrite);
                            w.Erase();
                            removed++;
                        }
                        catch { /* block bị dictionary giữ chặt — bỏ qua, không được làm hỏng cả lượt */ }
                    }
                    tr.Commit();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FittingBlockUtility] RemoveUnreachableAcmBlocks bỏ qua lỗi: {ex.Message}");
            }
            return removed;
        }

        /// <summary>Đánh dấu đệ quy các block được chèn từ <paramref name="btr"/> (kể cả lồng nhiều tầng).</summary>
        private static void MarkReachable(Transaction tr, BlockTableRecord btr, HashSet<ObjectId> reachable, int depth)
        {
            const int MAX_DEPTH = 16;
            if (depth > MAX_DEPTH) return;

            foreach (ObjectId entId in btr)
            {
                if (!(tr.GetObject(entId, OpenMode.ForRead) is BlockReference br)) continue;

                // Dynamic block: phải giữ CẢ định nghĩa động lẫn bản anonymous đang hiển thị.
                foreach (ObjectId defId in new[] { br.BlockTableRecord, br.DynamicBlockTableRecord })
                {
                    if (defId.IsNull || !reachable.Add(defId)) continue;
                    if (tr.GetObject(defId, OpenMode.ForRead) is BlockTableRecord child)
                        MarkReachable(tr, child, reachable, depth + 1);
                }
            }
        }

        /// <summary>
        /// Tên block thuộc nhóm rác đã xác định được bằng đo đạc: fill/hatch của AutoCAD Mechanical và
        /// block bị đổi tên khi bind xref ("$0$"/"$1$"). Chỉ những tên này mới bị xoá khi không dùng tới —
        /// block lạ vẫn giữ nguyên cho an toàn.
        /// </summary>
        private static bool LooksLikeAcmFillJunk(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("_ACMFILLED", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("_ACMOPEN", StringComparison.OrdinalIgnoreCase) >= 0
                || name.Contains("$0$") || name.Contains("$1$");
        }

        /// <summary>Đếm số BlockTableRecord trong 1 database — dùng để đo hiệu quả purge.</summary>
        private static int CountBlocks(Database targetDb)
        {
            try
            {
                using (var tr = targetDb.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(targetDb.BlockTableId, OpenMode.ForRead);
                    int n = 0;
                    foreach (ObjectId _ in bt) n++;
                    tr.Commit();
                    return n;
                }
            }
            catch { return -1; }
        }

        /// <summary>
        /// Xoá các BlockTableRecord không được tham chiếu trong <paramref name="targetDb"/> (tương đương
        /// lệnh PURGE, chỉ phần Block). Lặp nhiều vòng vì block rác có thể lồng nhau: xoá lớp ngoài xong
        /// mới lộ ra lớp trong không còn ai tham chiếu.
        /// Trả về tổng số block đã xoá.
        /// </summary>
        public static int PurgeUnreferencedBlocks(Database targetDb)
        {
            const int MAX_PASSES = 5;
            int totalErased = 0;

            try
            {
                for (int pass = 0; pass < MAX_PASSES; pass++)
                {
                    int erasedThisPass = 0;
                    using (var tr = targetDb.TransactionManager.StartTransaction())
                    {
                        var bt = (BlockTable)tr.GetObject(targetDb.BlockTableId, OpenMode.ForRead);
                        var candidates = new ObjectIdCollection();
                        foreach (ObjectId id in bt)
                        {
                            var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                            if (btr.IsLayout) continue;   // Model/Paper space — không bao giờ purge
                            candidates.Add(id);
                        }

                        // Purge lọc BỚT khỏi collection những cái KHÔNG purge được; còn lại mới là rác thật.
                        targetDb.Purge(candidates);

                        foreach (ObjectId id in candidates)
                        {
                            try
                            {
                                var obj = tr.GetObject(id, OpenMode.ForWrite);
                                obj.Erase();
                                erasedThisPass++;
                            }
                            catch { /* 1 block không xoá được không được phép làm hỏng cả lượt nạp */ }
                        }
                        tr.Commit();
                    }

                    totalErased += erasedThisPass;
                    if (erasedThisPass == 0) break;   // hết rác, không cần lặp nữa
                }
            }
            catch (Exception ex)
            {
                // Purge chỉ là tối ưu — hỏng thì vẫn Insert bình thường, chỉ ồn command line hơn.
                Debug.WriteLine($"[FittingBlockUtility] PurgeUnreferencedBlocks bỏ qua lỗi: {ex.Message}");
            }
            return totalErased;
        }

        /// <summary>
        /// Lấy tên thật của Block (Giải quyết vấn đề tên giả của Dynamic Block).
        /// </summary>
        public static string GetEffectiveName(Transaction tr, BlockReference blk)
        {
            if (blk.IsDynamicBlock)
            {
                BlockTableRecord btr = (BlockTableRecord)tr.GetObject(blk.DynamicBlockTableRecord, OpenMode.ForRead);
                return btr.Name;
            }
            return blk.Name;
        }

        /// <summary>
        /// Nhúng/cập nhật catalog properties (bao gồm POS_NUM) vào AttributeDefinitions của Block Table Record.
        /// Gọi trong transaction với btr đã mở ForWrite. Không đụng tới VIEW_NAME (thuộc về identity
        /// cố định của block/view, không đổi theo catalog nên Sync không ghi đè).
        /// </summary>
        public static void EmbedCatalogProperties(BlockTableRecord btr, Transaction tr, CatalogItem item)
        {
            UpsertAttributeDefs(btr, tr, BuildCatalogPropDict(item));
        }

        /// <summary>
        /// Nhúng đầy đủ 10 attribute chuẩn (giống hệt tag Inventor import: PART_NUMBER, DESCRIPTION,
        /// MATERIAL, MASS, REVISION, DESIGNER, TITLE, BOM_TYPE, POS_NUM, VIEW_NAME) vào BTR.
        /// Dùng khi "Add from CAD" để block tạo theo cách này có attribute tương đương block Inventor.
        /// Upsert an toàn — cập nhật nếu tag đã tồn tại (vd POS_NUM có thể đã được thêm lúc Insert trước đó).
        /// </summary>
        public static void EmbedFullBimAttributes(BlockTableRecord btr, Transaction tr, CatalogItem item, string viewName)
        {
            var props = BuildCatalogPropDict(item);
            props["VIEW_NAME"] = viewName ?? "";
            UpsertAttributeDefs(btr, tr, props);
        }

        /// <summary>Cập nhật AttributeDefinition đã tồn tại (theo Tag, case-insensitive) hoặc thêm mới nếu chưa có.</summary>
        private static void UpsertAttributeDefs(BlockTableRecord btr, Transaction tr, Dictionary<string, string> props)
        {
            // Thu thập AttributeDefinition hiện có trong BTR
            var existing = new Dictionary<string, AttributeDefinition>(StringComparer.OrdinalIgnoreCase);
            foreach (ObjectId id in btr)
            {
                if (tr.GetObject(id, OpenMode.ForRead) is AttributeDefinition ad)
                    existing[ad.Tag] = ad;
            }

            foreach (var kvp in props)
            {
                if (existing.TryGetValue(kvp.Key, out AttributeDefinition def))
                {
                    def.UpgradeOpen();
                    def.TextString = kvp.Value;
                }
                else
                {
                    AddAttributeDef(btr, tr, kvp.Key, kvp.Value, kvp.Key, true);
                }
            }
        }

        /// <summary>
        /// Thêm (hoặc cập nhật nếu đã có sẵn trên layer chỉ định) MText label hiển thị tên block —
        /// quy ước layer "Mechanical-AM_9". Dùng khi tạo block mới (Inventor import) hoặc khi Rename Block.
        /// </summary>
        public static void AddNameLabelText(BlockTableRecord btr, Transaction tr, string labelText, string layerName)
        {
            MText newMText = new MText();
            newMText.SetDatabaseDefaults();
            newMText.Location = new Point3d(0, -15, 0);
            newMText.TextHeight = 10;
            newMText.Contents = labelText ?? "";
            newMText.Layer = layerName;
            newMText.Attachment = AttachmentPoint.BottomLeft;

            btr.UpgradeOpen();
            btr.AppendEntity(newMText);
            tr.AddNewlyCreatedDBObject(newMText, true);
        }

        /// <summary>
        /// Propagate catalog properties xuống tất cả INSERT instances của block trong drawing.
        /// Scan toàn bộ BlockTable (model space, nested blocks...). Instance cũ đã tồn tại trước khi
        /// tag này được thêm vào AttributeDefinition (vd block insert từ lâu, hoặc EmbedCatalogProperties
        /// vừa thêm tag mới) sẽ KHÔNG có AttributeReference tương ứng — AutoCAD không tự đồng bộ instance
        /// khi definition đổi (tương tự lý do lệnh ATTSYNC tồn tại). Nên với các tag còn thiếu trên từng
        /// instance, ta tự tạo mới AttributeReference từ AttributeDefinition gốc thay vì chỉ update cái đã có.
        /// Trả về số AttributeReference đã cập nhật + tạo mới.
        /// </summary>
        /// <param name="index">
        /// Bảng tra instance dựng sẵn (xem <see cref="FittingBlockRefIndex"/>). Truyền vào khi gọi
        /// LẶP nhiều lần trong cùng một transaction — vd đánh lại Position hàng loạt — để khỏi duyệt
        /// lại toàn bộ BlockTable cho từng lần gọi (user báo renumber rất chậm, 2026-08-14J).
        /// Null ⇒ giữ nguyên hành vi cũ: tự duyệt.
        /// </param>
        public static int SyncAttributeReferences(Database db, Transaction tr, string blockName, CatalogItem item,
                                                  FittingBlockRefIndex index = null)
        {
            var props = BuildCatalogPropDict(item);
            int count = 0;

            BlockTable bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            if (!bt.Has(blockName)) return count;

            // AttributeDefinition gốc (theo tag) từ definition BTR — dùng để tạo AttributeReference mới
            // cho instance nào còn thiếu tag đó.
            BlockTableRecord defBtr = (BlockTableRecord)tr.GetObject(bt[blockName], OpenMode.ForRead);
            var attDefs = new Dictionary<string, AttributeDefinition>(StringComparer.OrdinalIgnoreCase);
            foreach (ObjectId defId in defBtr)
            {
                if (tr.GetObject(defId, OpenMode.ForRead) is AttributeDefinition ad && props.ContainsKey(ad.Tag))
                    attDefs[ad.Tag] = ad;
            }

            foreach (BlockReference br in EnumerateInstances(db, tr, blockName, index))
            {
                {
                    // 1. Cập nhật AttributeReference đã tồn tại trên instance
                    var existingTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (ObjectId attId in br.AttributeCollection)
                    {
                        var attRef = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                        if (attRef == null) continue;
                        existingTags.Add(attRef.Tag);
                        if (!props.TryGetValue(attRef.Tag, out string newVal)) continue;
                        attRef.UpgradeOpen();
                        attRef.TextString = newVal;
                        count++;
                    }

                    // 2. Tag nào chưa có trên instance này (block cũ, tag mới thêm sau) → tạo mới
                    foreach (var kvp in attDefs)
                    {
                        if (existingTags.Contains(kvp.Key)) continue;
                        AttributeReference ar = new AttributeReference();
                        ar.SetAttributeFromBlock(kvp.Value, br.BlockTransform);
                        ar.TextString = props[kvp.Key];
                        br.UpgradeOpen();
                        br.AttributeCollection.AppendAttribute(ar);
                        tr.AddNewlyCreatedDBObject(ar, true);
                        count++;
                    }
                }
            }
            return count;
        }

        /// <summary>
        /// Mọi instance của <paramref name="blockName"/>. Có <paramref name="index"/> thì tra O(1);
        /// không thì lùi về cách cũ — duyệt toàn bộ BlockTable.
        /// </summary>
        private static IEnumerable<BlockReference> EnumerateInstances(Database db, Transaction tr,
                                                                      string blockName, FittingBlockRefIndex index)
        {
            if (index != null)
            {
                foreach (ObjectId id in index.Get(blockName))
                {
                    var br = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                    if (br != null) yield return br;
                }
                yield break;
            }

            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId btrId in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                foreach (ObjectId entId in btr)
                {
                    var br = tr.GetObject(entId, OpenMode.ForRead) as BlockReference;
                    if (br == null) continue;
                    if (!GetEffectiveName(tr, br).Equals(blockName, StringComparison.OrdinalIgnoreCase)) continue;
                    yield return br;
                }
            }
        }

        // Props chuẩn nhúng vào block: khớp CHÍNH XÁC tên tag Inventor import dùng
        // (PART_NUMBER/DESCRIPTION/TITLE...) — trước đây dùng tag khác (PART_ID/XCLS/DESCR) gây
        // mismatch: Sync to Drawing tạo attribute trùng thay vì update tag đã có trên block Inventor.
        // POS_NUM nằm trong dict này vì Item Library workflow là Auto-Assign Pos (ghi ProjectPosNum
        // xuống project catalog) rồi Sync — Sync phải đẩy được giá trị Pos Num mới xuống drawing.
        /// <summary>
        /// Bộ attribute ghi xuống block. **KHÔNG còn `POS_NUM`** (user chốt 2026-08-14M).
        ///
        /// Lý do là bản chất dữ liệu, không phải tiện lợi:
        ///   • Block fitting được **dùng lại qua nhiều dự án**, còn Position thì **khác nhau ở mỗi dự
        ///     án** ⇒ nhét Position vào block là gắn dữ liệu của dự án này lên một vật dùng chung.
        ///   • Trong nhóm Panel, cùng MỘT fitting mang **Position khác nhau ở mỗi panel** (đo từ file
        ///     mẫu của user: `CAS-0057355` = 007 / 008 / 006 ở ba panel). Một block chỉ có một giá
        ///     trị attribute nên về cấu trúc là không biểu diễn nổi — dấu vết của việc đâm vào tường
        ///     này còn nằm ở code cũ: nối nhiều Position bằng dấu phẩy thành "006,007,008".
        ///
        /// Nguồn sự thật DUY NHẤT của Position là database (NOD trong phiên, JSON khi đã chốt).
        /// Balloon tra database theo (fitting, panel/hull) chứ không đọc attribute nữa.
        /// </summary>
        private static Dictionary<string, string> BuildCatalogPropDict(CatalogItem item)
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["PART_NUMBER"] = item.PartNumber  ?? "",
                ["DESCRIPTION"] = item.Description ?? "",
                ["MATERIAL"]    = item.Material    ?? "",
                ["MASS"]        = item.Mass        ?? "0",
                ["REVISION"]    = item.Revision    ?? "",
                ["DESIGNER"]    = item.Designer    ?? "",
                ["TITLE"]       = item.Title       ?? "",
                ["BOM_TYPE"]    = item.BomType     ?? "",
                ["UOM"]         = item.UoM         ?? "pcs",
            };
        }

        /// <summary>
        /// Sắp xếp danh sách Block theo không gian (Từ trên xuống dưới, trái qua phải).
        /// Sử dụng tâm Bounding Box để tính toán nhóm.
        /// </summary>
        public static List<BlockReference> SpatialSortByBoundingBox(List<BlockReference> blocks)
        {
            if (blocks == null || blocks.Count == 0) return new List<BlockReference>();

            // 1. Tính toán điểm tâm của hình bao (Bounding Box Center)
            var blockWithCenters = blocks.Select(b => 
            {
                Point3d centerPt = b.Position; // Fallback
                if (b.Bounds.HasValue)
                {
                    Extents3d ext = b.Bounds.Value;
                    centerPt = new Point3d(
                        (ext.MinPoint.X + ext.MaxPoint.X) / 2.0,
                        (ext.MinPoint.Y + ext.MaxPoint.Y) / 2.0,
                        (ext.MinPoint.Z + ext.MaxPoint.Z) / 2.0
                    );
                }
                return new { Block = b, Center = centerPt };
            }).ToList();

            // 2. Sắp xếp sơ bộ theo chiều Y giảm dần
            var sortedByY = blockWithCenters.OrderByDescending(item => item.Center.Y).ToList();
            
            List<BlockReference> finalSorted = new List<BlockReference>();
            var currentGroup = new[] { sortedByY[0] }.ToList(); 
            
            double tolerance = 10.0; 
            double currentY = sortedByY[0].Center.Y;

            // 3. Phân nhóm theo hàng (Row) và sắp xếp trong từng hàng theo chiều X
            for (int i = 1; i < sortedByY.Count; i++)
            {
                if (Math.Abs(currentY - sortedByY[i].Center.Y) <= tolerance)
                {
                    currentGroup.Add(sortedByY[i]);
                }
                else
                {
                    finalSorted.AddRange(currentGroup.OrderBy(item => item.Center.X).Select(item => item.Block));
                    currentGroup.Clear();
                    currentGroup.Add(sortedByY[i]);
                    currentY = sortedByY[i].Center.Y;
                }
            }
            if (currentGroup.Count > 0)
            {
                finalSorted.AddRange(currentGroup.OrderBy(item => item.Center.X).Select(item => item.Block));
            }
            
            return finalSorted;
        }
    }
}