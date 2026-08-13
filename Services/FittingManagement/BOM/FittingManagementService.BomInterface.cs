using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    public partial class FittingManagementService
    {
        // ====================================================================
        // 2. QUÉT BOM CHO INTERFACE (DETAIL/HULL)
        // ====================================================================
        public List<BomHarvestRecord> HarvestInterfaceBom()
        {
            Document promptDoc = Application.DocumentManager.MdiActiveDocument;
            Editor promptEd = promptDoc.Editor;

            PromptSelectionOptions selOpt = new PromptSelectionOptions();
            selOpt.MessageForAdding = "\nSelect A1 Frames to scan: ";
            TypedValue[] filter = new TypedValue[] { new TypedValue((int)DxfCode.Start, "INSERT"), new TypedValue((int)DxfCode.BlockName, "`*U*,A1") };
            PromptSelectionResult selRes = promptEd.GetSelection(selOpt, new SelectionFilter(filter));

            return HarvestInterfaceBom(selRes);
        }

        /// <summary>
        /// Overload nhận sẵn SELECTION đã chọn từ trước — dùng khi caller đã tự hỏi chọn 1 lần cho
        /// mục đích khác (vd tab Export BOM: 1 lần pick vừa để XÁC ĐỊNH chế độ Hull/Panel, vừa LÀ
        /// chính selection dùng để quét luôn, không bắt user pick lại lần 2 — bug đã báo "pick 2
        /// lần mới được"). <see cref="HarvestInterfaceBom()"/> (không tham số) tự hỏi rồi gọi lại
        /// đúng hàm này, nên hai lối vào luôn cùng một logic xử lý.
        /// </summary>
        public List<BomHarvestRecord> HarvestInterfaceBom(PromptSelectionResult selRes)
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu HarvestInterfaceBom...");
            List<BomHarvestRecord> rawResults = new List<BomHarvestRecord>();
            try
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                Database db = doc.Database;

                // IsPlanView/CountPlanViewOnly được edit qua "Edit View Type" ở Fitting Table — ghi thẳng
                // vào catalog của Project Folder đang active (1 catalog duy nhất, không còn tầng overlay
                // riêng), nên GetMasterCatalogItems() đã trả về giá trị đúng, không cần overlay thêm.
                List<CatalogItem> masterCatalog = GetMasterCatalogItems();

                if (selRes.Status != PromptStatus.OK) return rawResults;

                using (DocumentLock docLock = doc.LockDocument())
                {
                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        BlockTableRecord currentSpace = tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead) as BlockTableRecord;
                        
                        List<BlockReference> allSpaceBlocks = new List<BlockReference>();
                        List<Entity> allSpaceGeometries = new List<Entity>();
                        // Text top-level — dùng để dò số Detail từ nhãn vẽ trên sheet (bước 3 của chuỗi ưu tiên).
                        List<Entity> allSpaceTexts = new List<Entity>();

                        foreach (ObjectId id in currentSpace)
                        {
                            Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (ent is BlockReference b) allSpaceBlocks.Add(b);
                            else if (ent is MText || ent is DBText) allSpaceTexts.Add(ent);
                            else if (FittingGeometryRules.IsCountableGeometry(ent)) allSpaceGeometries.Add(ent);
                        }

                        // Gom khung A1 hợp lệ TRƯỚC rồi mới đánh số: số Detail phải suy ra từ VỊ TRÍ trên
                        // bản vẽ, không phải thứ tự selection set (thứ tự pick/quét — scan lại lần khác
                        // có thể ra số khác cho cùng một khung).
                        var a1Frames = new List<BlockReference>();
                        foreach (SelectedObject selObj in selRes.Value)
                        {
                            BlockReference a1Blk = tr.GetObject(selObj.ObjectId, OpenMode.ForRead) as BlockReference;
                            if (a1Blk == null || !a1Blk.Bounds.HasValue) continue;

                            string a1Name = FittingBlockUtility.GetEffectiveName(tr, a1Blk);
                            if (!a1Name.Equals("A1", StringComparison.OrdinalIgnoreCase)) continue;

                            a1Frames.Add(a1Blk);
                        }

                        a1Frames = SortFramesTopToBottomLeftToRight(a1Frames);
                        FileLogger.Log(LOG_PREFIX, $"=== SCAN HULL BOM: {a1Frames.Count} khung A1, {allSpaceBlocks.Count} block + {allSpaceTexts.Count} text top-level trong space ===");
                        // Mỗi khung → 1 map Detail: số của cả khung, và (chỉ khi khung có NHIỀU Detail) cách
                        // tách từng block về đúng Detail của nó.
                        List<FrameDetailMap> frameMaps =
                            ResolveDetailMaps(tr, a1Frames, allSpaceBlocks, allSpaceTexts);

                        // Chỉ khi catalog có luật hình học (linear item) mới cần vùng cho geometry — geometry
                        // không có tên block để suy Detail nên bắt buộc phải cắt vùng.
                        bool hasGeoRules = masterCatalog.Any(FittingGeometryRules.IsGeometryRule);

                        for (int i = 0; i < a1Frames.Count; i++)
                        {
                            BlockReference a1Blk = a1Frames[i];
                            Extents3d a1Ext = a1Blk.GeometricExtents;
                            FrameDetailMap map = frameMaps[i];

                            // Mỗi entity chỉ được đếm 1 lần trong 1 khung, dù đệ quy chạm tới nó qua bao
                            // nhiêu nhánh. Reset theo TỪNG khung — cùng 1 fitting nằm trong 2 khung khác
                            // nhau vẫn phải được đếm cho cả 2.
                            var visitedHandles = new HashSet<long>();

                            int descended = 0;
                            foreach (BlockReference innerBlk in allSpaceBlocks)
                            {
                                if (innerBlk.ObjectId == a1Blk.ObjectId) continue;
                                // Xét theo TÂM hình học của block (thống nhất với geometry dùng GetEntityCenter)
                                // thay vì điểm chèn — tránh bỏ sót fitting có điểm chèn nằm ngoài khung dù
                                // hình nằm trong. Không có bounds → fallback về điểm chèn.
                                Point3d testPt = innerBlk.Bounds.HasValue ? GetEntityCenter(innerBlk) : innerBlk.Position;
                                bool centerInside = IsPointInsideExtents(testPt, a1Ext);

                                if (!centerInside)
                                {
                                    // bbox không chạm khung → chắc chắn không có gì của khung này bên trong.
                                    if (!innerBlk.Bounds.HasValue || !ExtentsOverlapXY(innerBlk.Bounds.Value, a1Ext)) continue;

                                    // bbox CHẠM khung nhưng tâm lại ra ngoài: gần như luôn do bbox bị thổi
                                    // phồng bởi entity rác ở rất xa (đo được: container 'Deck 6 - Det.5 - ...'
                                    // rộng ~14 triệu đơn vị, tâm Y=953046 trong khi khung chỉ cao 20825).
                                    // KHÔNG được bỏ cả nhánh — chui xuống và xét vị trí THẬT của từng fitting con.
                                    descended++;
                                }

                                int detailNo = ResolveDetailForBlock(tr, map, innerBlk, testPt, allSpaceGeometries);
                                ExtractFittingsFromBlock(tr, innerBlk, BuildDetailName(detailNo, i), 1, masterCatalog,
                                    rawResults, visitedHandles,
                                    centerInside ? (Extents3d?)null : a1Ext, Matrix3d.Identity);
                            }

                            if (descended > 0)
                                FileLogger.Log(LOG_PREFIX,
                                    $"A1 FRAME[{i}]: {descended} block có bbox chạm khung nhưng tâm ra ngoài " +
                                    $"(bbox phình do geometry rác) — đã chui xuống xét vị trí từng fitting con.");

                            if (map.MultiDetail)
                                FileLogger.Log(LOG_PREFIX,
                                    $"A1 FRAME[{i}] gán Detail cho block: {map.ResolvedByName} theo TÊN BLOCK, " +
                                    $"{map.ResolvedByZone} theo VÙNG (vạch ngăn).");

                            // Linear item: khung nhiều Detail thì phải lọc theo bbox TỪNG vùng.
                            if (hasGeoRules && map.MultiDetail)
                            {
                                foreach (var zone in EnsureZones(tr, map, allSpaceGeometries))
                                    ExtractGeometricItems(tr, allSpaceGeometries, zone.Bounds, BuildDetailName(zone.Number, i), masterCatalog, rawResults);
                            }
                            else
                            {
                                ExtractGeometricItems(tr, allSpaceGeometries, a1Ext, BuildDetailName(map.FrameNumber, i), masterCatalog, rawResults);
                            }
                        }

                        // Fitting có trong Fitting Table (BOM Type Hull) mà không ra record nào → nói rõ
                        // vì sao: không có trong bản vẽ, hay có nhưng nằm ngoài mọi khung A1.
                        LogUncountedCatalogBlocks(tr, currentSpace, masterCatalog, rawResults, a1Frames);

                        tr.Commit();
                    }
                }

                var consolidated = ConsolidateRawResults(rawResults);
                var perFrame = ResolveMultiViewQuantity(consolidated);
                return MergeFramesWithSameDetail(perFrame);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI HarvestInterfaceBom: {ex.Message}");
                throw;
            }
        }

        /// <summary>2 bbox có chồng lấn nhau trên mặt phẳng XY không (chỉ xét X/Y — bản vẽ 2D).</summary>
        private static bool ExtentsOverlapXY(Extents3d a, Extents3d b)
        {
            if (a.MaxPoint.X < b.MinPoint.X || a.MinPoint.X > b.MaxPoint.X) return false;
            if (a.MaxPoint.Y < b.MinPoint.Y || a.MinPoint.Y > b.MaxPoint.Y) return false;
            return true;
        }

        /// <summary>
        /// [DIAG] Với mỗi fitting đang để BOM Type Hull/Detail trong Fitting Table mà lần quét này KHÔNG ra
        /// record nào, ghi log lý do có thể kiểm chứng được:
        /// - không tìm thấy instance nào trong không gian đang quét → block không có trong bản vẽ (hoặc nằm
        ///   ở layout/space khác);
        /// - có instance nhưng tất cả đều nằm NGOÀI mọi khung A1 → chọn thiếu khung hoặc fitting vẽ ngoài khung;
        /// - có instance nằm trong khung → lỗi thuộc bước đếm, kèm tên block cha để lần tiếp.
        /// Nếu không có dòng này thì "quét không ra" hoàn toàn không để lại dấu vết nào để truy.
        /// </summary>
        private void LogUncountedCatalogBlocks(Transaction tr, BlockTableRecord space, List<CatalogItem> catalog,
                                               List<BomHarvestRecord> results, List<BlockReference> frames)
        {
            try
            {
                var counted = new HashSet<string>(
                    results.Select(r => r.ParentBlockName ?? ""), StringComparer.OrdinalIgnoreCase);

                // Tên block của fitting Hull đang nằm trong Fitting Table (BlockName có thể gộp nhiều view).
                var wanted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // tên block -> Part ID
                foreach (var item in catalog)
                {
                    if (item.EntityType != "Block" || string.IsNullOrEmpty(item.BlockName)) continue;
                    string bt = (item.BomType ?? "").Trim().ToUpper();
                    if (bt != "HULL" && bt != "DETAIL") continue;

                    foreach (var n in item.BlockName.Split(';'))
                    {
                        string name = n.Trim();
                        if (!string.IsNullOrEmpty(name) && !counted.Contains(name))
                            wanted[name] = item.PartNumber ?? "";
                    }
                }
                if (wanted.Count == 0) return;

                var frameExtents = new List<Extents3d>();
                foreach (var f in frames)
                {
                    try { frameExtents.Add(f.GeometricExtents); } catch { }
                }
                for (int i = 0; i < frameExtents.Count; i++)
                    FileLogger.Log(LOG_PREFIX,
                        $"SCAN-MISS khung A1[{i}] bbox = ({frameExtents[i].MinPoint.X:F0},{frameExtents[i].MinPoint.Y:F0}) " +
                        $"→ ({frameExtents[i].MaxPoint.X:F0},{frameExtents[i].MaxPoint.Y:F0})");

                // Quét top-level: với mỗi block gốc, tìm trong cả cây con xem có tên nào đang cần không.
                var hits = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (ObjectId id in space)
                {
                    var top = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                    if (top == null) continue;

                    string topName = FittingBlockUtility.GetEffectiveName(tr, top);
                    Point3d topPt = top.Bounds.HasValue ? GetEntityCenter(top) : top.Position;
                    bool inFrame = frameExtents.Any(ext => IsPointInsideExtents(topPt, ext));

                    var namesInside = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    CollectBlockNamesInSubtree(tr, top, topName, wanted.Keys, namesInside, new HashSet<ObjectId>());
                    if (namesInside.Count == 0) continue;

                    // Kèm tâm + bbox của block cha: "ngoài khung" có thể do tâm bị kéo lệch (bbox quá rộng,
                    // có entity rác ở xa) chứ không phải block thật sự nằm ngoài khung.
                    string geo = $"tâm=({topPt.X:F0},{topPt.Y:F0})";
                    if (top.Bounds.HasValue)
                        geo += $" bbox=({top.Bounds.Value.MinPoint.X:F0},{top.Bounds.Value.MinPoint.Y:F0})" +
                               $"→({top.Bounds.Value.MaxPoint.X:F0},{top.Bounds.Value.MaxPoint.Y:F0})";
                    else
                        geo += " (KHÔNG có bounds → dùng điểm chèn)";

                    foreach (var name in namesInside)
                    {
                        if (!hits.TryGetValue(name, out var list)) hits[name] = list = new List<string>();
                        list.Add($"{topName}{(inFrame ? " [TRONG khung]" : " [ngoài khung]")} {geo}");
                    }
                }

                foreach (var kv in wanted)
                {
                    if (!hits.TryGetValue(kv.Key, out var where))
                    {
                        FileLogger.Log(LOG_PREFIX,
                            $"SCAN-MISS blk='{kv.Key}' (Part ID {kv.Value}) — KHÔNG tìm thấy instance nào " +
                            $"trong không gian đang quét. Block không có trong bản vẽ, hoặc đang ở layout/space khác.");
                        continue;
                    }

                    int inFrameCount = where.Count(w => w.Contains("[TRONG khung]"));
                    FileLogger.Log(LOG_PREFIX,
                        $"SCAN-MISS blk='{kv.Key}' (Part ID {kv.Value}) — có {where.Count} vị trí, " +
                        $"{inFrameCount} nằm trong khung A1. Nguồn chứa: {string.Join(" ; ", where.Distinct().Take(10))}");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LogUncountedCatalogBlocks error: {ex.Message}");
            }
        }

        /// <summary>Tìm trong cây con của <paramref name="blk"/> những tên block nằm trong <paramref name="wanted"/>.</summary>
        private void CollectBlockNamesInSubtree(Transaction tr, BlockReference blk, string blkName,
                                                IEnumerable<string> wanted, HashSet<string> found, HashSet<ObjectId> visitedDefs)
        {
            var wantedSet = wanted as HashSet<string> ?? new HashSet<string>(wanted, StringComparer.OrdinalIgnoreCase);
            if (wantedSet.Contains(blkName)) found.Add(blkName);

            // Chặn theo DEFINITION: 1 definition duyệt 1 lần là đủ để biết bên trong có gì.
            if (!visitedDefs.Add(blk.BlockTableRecord)) return;

            var btr = tr.GetObject(blk.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
            if (btr == null) return;

            foreach (ObjectId childId in btr)
            {
                if (!(tr.GetObject(childId, OpenMode.ForRead) is BlockReference child)) continue;
                CollectBlockNamesInSubtree(tr, child, FittingBlockUtility.GetEffectiveName(tr, child),
                                           wantedSet, found, visitedDefs);
            }
        }

        /// <summary>
        /// Hậu tố tạm gắn sau tên Detail trong lúc harvest để phân biệt TỪNG khung A1 (kể cả 2 khung cùng
        /// số Det). Mở đầu bằng ký tự điều khiển U+0001 — không thể xuất hiện trong tên Detail thật nên
        /// không bao giờ va chạm. Bị gỡ ở <see cref="MergeFramesWithSameDetail"/> trước khi trả về cho UI.
        /// </summary>
        private const string FRAME_TAG = "\u0001F";

        /// <summary>Bỏ hậu tố khung khỏi tên Detail (vd "Det. 3" + FRAME_TAG + "1" → "Det. 3").</summary>
        private static string StripFrameTag(string detailName)
        {
            if (string.IsNullOrEmpty(detailName)) return detailName;
            int idx = detailName.IndexOf(FRAME_TAG, StringComparison.Ordinal);
            return idx < 0 ? detailName : detailName.Substring(0, idx);
        }

        /// <summary>
        /// Gộp các khung A1 mang CÙNG số Detail thành 1 Detail duy nhất (quyết định của user).
        /// Số lượng của mỗi fitting lấy <b>MAX</b> giữa các khung, KHÔNG cộng dồn: 2 khung cùng số Det là
        /// hai cách thể hiện của CÙNG một detail (khung copy / vẽ lại), không phải 2 detail khác nhau —
        /// nhất quán với <see cref="ResolveMultiViewQuantity"/> và quy tắc "cùng một thứ hiển thị nhiều
        /// lần thì chỉ đếm 1 lần". InstanceHandles của khung bị loại vẫn được gộp vào record được chọn để
        /// các thao tác ghi ngược xuống CAD (Sync Pos, balloon) không bỏ sót block nào.
        /// Khung có số Detail riêng biệt thì hàm này không đụng tới — chỉ gỡ hậu tố khung.
        /// </summary>
        private List<BomHarvestRecord> MergeFramesWithSameDetail(List<BomHarvestRecord> records)
        {
            foreach (var r in records) r.PanelName = StripFrameTag(r.PanelName);

            var result = new List<BomHarvestRecord>();
            foreach (var group in records.GroupBy(r => new { r.PanelName, r.VaultName, r.IsAccessory, r.ParentPartId }))
            {
                var frameRecords = group.ToList();
                if (frameRecords.Count == 1)
                {
                    result.Add(frameRecords[0]);
                    continue;
                }

                var chosen = frameRecords.OrderByDescending(r => r.Quantity).First();
                chosen.InstanceHandles = frameRecords.SelectMany(r => r.InstanceHandles).Distinct().ToList();
                Debug.WriteLine($"{LOG_PREFIX} MergeFramesWithSameDetail: '{chosen.VaultName}' trong '{chosen.PanelName}' — {frameRecords.Count} khung cùng số Det ({string.Join(" | ", frameRecords.Select(r => r.Quantity))}), chọn MAX={chosen.Quantity}.");
                result.Add(chosen);
            }
            return result;
        }

        /// <summary>
        /// Sắp xếp khung A1 theo VỊ TRÍ đọc bản vẽ: trên→dưới, trong mỗi hàng thì trái→phải.
        /// KHÔNG dùng <c>FittingBlockUtility.SpatialSortByBoundingBox</c> vì hàm đó gom hàng bằng dung sai
        /// CỨNG 10 đơn vị — hợp cho fitting nhỏ nhưng quá chặt với khung A1: hai khung cùng hàng lệch nhau
        /// vài chục đơn vị sẽ bị tách thành 2 hàng và bị đánh số theo chênh lệch Y vụn vặt. Ở đây dung sai
        /// tỉ lệ theo chiều cao khung nên bám đúng bố cục thực tế.
        /// </summary>
        private static List<BlockReference> SortFramesTopToBottomLeftToRight(List<BlockReference> frames)
        {
            if (frames == null || frames.Count <= 1) return frames ?? new List<BlockReference>();

            var items = frames.Select(f =>
            {
                Extents3d e = f.Bounds.Value;
                return new
                {
                    Frame   = f,
                    CenterX = (e.MinPoint.X + e.MaxPoint.X) / 2.0,
                    CenterY = (e.MinPoint.Y + e.MaxPoint.Y) / 2.0,
                    Height  = e.MaxPoint.Y - e.MinPoint.Y
                };
            })
            .OrderByDescending(i => i.CenterY)   // Y giảm dần = từ trên xuống
            .ToList();

            double tolerance = items.Average(i => i.Height) * 0.4;
            if (tolerance <= 0) tolerance = 1.0;

            // items đã sort theo Y giảm dần nên mỗi "hàng" là 1 đoạn LIỀN NHAU trong list.
            var sorted = new List<BlockReference>(items.Count);
            int idx = 0;
            while (idx < items.Count)
            {
                double rowY = items[idx].CenterY;
                int end = idx;
                while (end < items.Count && Math.Abs(items[end].CenterY - rowY) <= tolerance) end++;

                sorted.AddRange(items.GetRange(idx, end - idx).OrderBy(i => i.CenterX).Select(i => i.Frame));
                idx = end;
            }
            return sorted;
        }

        /// <summary>
        /// Số Detail cho từng khung A1 (cùng thứ tự với <paramref name="frames"/> đã sort theo vị trí).
        /// Chuỗi ưu tiên do user chốt — dừng ở bước đầu tiên tìm ra số:
        ///   1. Attribute của các BLOCK nằm trong bbox khung A1 (không phải attribute của chính khung —
        ///      khung A1 thường trống; số Detail nằm ở block khác đặt trong khung).
        ///   2. TÊN BLOCK của các block nằm trong khung (vd "Deck 6 - Det.5 - Under deck 8" → 5).
        ///   3. TEXT/MTEXT vẽ trong khung (nhãn "DET. 5" / "DETAIL 5").
        ///   4. Không thấy gì → đánh số tự động theo thứ tự không gian, TRÁNH trùng số đã tìm được ở
        ///      các khung khác.
        /// Ở bước 2 và 3, nếu không có mẫu "Det" thì thử mẫu SECTION ("29.3 - 29.3" = section của
        /// Detail 29). Nhiều ứng viên trong cùng 1 khung → lấy số XUẤT HIỆN NHIỀU NHẤT (bỏ phiếu), hoà
        /// thì lấy số nhỏ hơn — bám theo khối nội dung chính của khung, không bị 1 nhãn lạc làm sai.
        /// Hai khung ra CÙNG một số thì GIỮ NGUYÊN số trùng đó — chúng được coi là cùng một Detail và sẽ
        /// gộp thành 1 cột ở <see cref="MergeFramesWithSameDetail"/> (số lượng lấy MAX giữa các khung).
        /// </summary>
        private List<FrameDetailMap> ResolveDetailMaps(Transaction tr, List<BlockReference> frames,
                                                       List<BlockReference> spaceBlocks, List<Entity> spaceTexts)
        {
            var frameExtents = new Extents3d[frames.Count];
            var titleHits = new List<DetailTitleHit>[frames.Count];
            var blocksPerFrame = new List<BlockReference>[frames.Count];
            var resolved = new int?[frames.Count];
            var used = new HashSet<int>();

            for (int i = 0; i < frames.Count; i++)
            {
                BlockReference frame = frames[i];
                Extents3d ext = frame.GeometricExtents;
                frameExtents[i] = ext;
                string source;

                // Mọi block nằm TRONG bbox khung (xét theo tâm hình học) — dùng chung cho bước 1 và 2.
                var blocksInFrame = spaceBlocks
                    .Where(b => b.ObjectId != frame.ObjectId)
                    .Where(b => IsPointInsideExtents(b.Bounds.HasValue ? GetEntityCenter(b) : b.Position, ext))
                    .ToList();
                blocksPerFrame[i] = blocksInFrame;

                // --- Bước 1: tag TITLE của block "DETAIL TITLE" nằm trong khung ---
                titleHits[i] = ReadDetailTitleBlocks(tr, blocksInFrame, out string attrEvidence);
                int? n = MostFrequent(titleHits[i].Select(t => t.Number).ToList());
                source = "tag TITLE của block DETAIL TITLE";

                // --- Bước 2: tên block của các block nằm trong khung ---
                if (!n.HasValue)
                {
                    n = VoteDetailNumber(blocksInFrame.Select(b => FittingBlockUtility.GetEffectiveName(tr, b)).ToList());
                    source = "tên block trong khung";
                }

                // --- Bước 3: text/mtext vẽ trong khung ---
                if (!n.HasValue)
                {
                    n = VoteDetailNumber(spaceTexts
                        .Where(t => IsPointInsideExtents(GetEntityCenter(t), ext))
                        .Select(GetTextContent).ToList());
                    source = "text trong khung";
                }

                if (!n.HasValue) source = "KHÔNG TÌM THẤY (sẽ đánh số tự động theo vị trí)";

                FileLogger.Log(LOG_PREFIX,
                    $"A1 FRAME[{i}] handle={frame.ObjectId.Handle} | {blocksInFrame.Count} block trong khung | " +
                    $"attr: {attrEvidence} → số Det khung = {(n.HasValue ? n.Value.ToString() : "?")} (nguồn: {source})");

                if (!n.HasValue) continue;
                resolved[i] = n;
                used.Add(n.Value);
            }

            // Khung không tìm được số → cấp số tự động theo thứ tự không gian, tránh trùng số đã có.
            var frameNumbers = new List<int>(frames.Count);
            int next = 1;
            for (int i = 0; i < frames.Count; i++)
            {
                if (resolved[i].HasValue) { frameNumbers.Add(resolved[i].Value); continue; }
                while (used.Contains(next)) next++;
                used.Add(next);
                frameNumbers.Add(next);
            }
            FileLogger.Log(LOG_PREFIX, $"Số Detail theo KHUNG (đã sort trên→dưới, trái→phải) = [{string.Join(", ", frameNumbers)}]");

            var result = new List<FrameDetailMap>(frames.Count);
            for (int i = 0; i < frames.Count; i++)
            {
                var distinct = titleHits[i].Select(t => t.Number).Distinct().OrderBy(x => x).ToList();
                var map = new FrameDetailMap
                {
                    FrameIndex = i,
                    Frame = frames[i],
                    Bounds = frameExtents[i],
                    FrameNumber = frameNumbers[i],
                    Titles = titleHits[i],
                    BlocksInFrame = blocksPerFrame[i],
                    MultiDetail = distinct.Count >= 2
                };
                if (map.MultiDetail)
                    FileLogger.Log(LOG_PREFIX,
                        $"A1 FRAME[{i}] ĐA-DETAIL: {distinct.Count} số Det phân biệt [{string.Join(", ", distinct)}] " +
                        $"→ ưu tiên lấy số theo TÊN BLOCK của từng block; block nào tên không mang số Det mới dùng vạch ngăn.");
                result.Add(map);
            }
            return result;
        }

        /// <summary>
        /// Số Detail cho MỘT block trong khung.
        /// - Khung chỉ có 1 Detail → dùng luôn số của khung (không đụng tên block: bản vẽ có thể để tên
        ///   block lệch với nhãn Detail, mà khung 1 Detail thì không có gì để tách).
        /// - Khung NHIỀU Detail → ưu tiên số suy từ CHÍNH TÊN BLOCK (vd "Deck 6 - Det.5 - Under deck 8"
        ///   → 5; hoặc mẫu section "5.3 - 5.3" → 5). Chính xác và không tốn quét hình học.
        /// - Tên block không mang số → mới cắt vùng theo vạch ngăn và lấy số của vùng chứa tâm block.
        ///   Việc cắt vùng chạy LƯỜI: chỉ thực hiện ở lần đầu tiên thực sự cần.
        /// </summary>
        private int ResolveDetailForBlock(Transaction tr, FrameDetailMap map, BlockReference blk, Point3d center,
                                          List<Entity> spaceGeometries)
        {
            if (!map.MultiDetail) return map.FrameNumber;

            string name = FittingBlockUtility.GetEffectiveName(tr, blk);
            int? byName = ExtractDetailNumberFromText(name) ?? ExtractDetailNumberFromSection(name);
            if (byName.HasValue)
            {
                map.ResolvedByName++;
                return byName.Value;
            }

            map.ResolvedByZone++;
            var zones = EnsureZones(tr, map, spaceGeometries);
            // Không rơi vào vùng nào (nằm đúng trên vạch ngăn) → vùng đầu tiên, để không mất fitting.
            DetailZone zone = zones.FirstOrDefault(z => IsPointInsideExtents(center, z.Bounds)) ?? zones[0];
            return zone.Number;
        }

        /// <summary>Cắt vùng cho khung — chỉ chạy 1 lần, kết quả cache trong <see cref="FrameDetailMap"/>.</summary>
        private List<DetailZone> EnsureZones(Transaction tr, FrameDetailMap map, List<Entity> spaceGeometries)
        {
            if (map.Zones == null)
                map.Zones = BuildDetailZones(tr, map.FrameIndex, map.Frame, map.Bounds, map.FrameNumber,
                                             map.Titles, map.BlocksInFrame, spaceGeometries);
            return map.Zones;
        }

        /// <summary>Tên Detail dùng trong lúc harvest — kèm hậu tố khung (xem <see cref="FRAME_TAG"/>).</summary>
        private static string BuildDetailName(int detailNumber, int frameIndex) => $"Det. {detailNumber}{FRAME_TAG}{frameIndex}";

        /// <summary>Một vùng Detail bên trong khung A1 — bbox + số Detail của vùng.</summary>
        private class DetailZone
        {
            public Extents3d Bounds;
            public int Number;
        }

        /// <summary>
        /// Cách gán Detail cho các block của MỘT khung A1. <see cref="Zones"/> để null cho tới khi thật sự
        /// cần cắt vùng (xem <see cref="EnsureZones"/>) — khung nào tên block đã đủ thông tin thì không
        /// phải quét đệ quy tìm vạch ngăn.
        /// </summary>
        private class FrameDetailMap
        {
            public int FrameIndex;
            public BlockReference Frame;
            public Extents3d Bounds;
            public int FrameNumber;
            public bool MultiDetail;
            public List<DetailTitleHit> Titles;
            public List<BlockReference> BlocksInFrame;
            public List<DetailZone> Zones;
            public int ResolvedByName;   // thống kê để ghi log
            public int ResolvedByZone;
        }

        /// <summary>Một block "DETAIL TITLE" đọc được — số Detail + vị trí (để gán vào vùng sau khi cắt).</summary>
        private class DetailTitleHit
        {
            public int Number;
            public Point3d Position;
            public string Raw;
        }

        /// <summary>
        /// Chia bbox khung A1 thành các vùng Detail.
        /// - Khung chỉ có 1 số Detail (hoặc không có block DETAIL TITLE nào) → 1 vùng = cả khung.
        /// - Khung có ≥2 số Detail phân biệt → cắt khung bằng các đường kẻ ngăn trên layer
        ///   <see cref="SEPARATOR_LAYER"/> theo kiểu "guillotine": mỗi đường ngang cho 1 nhát cắt theo Y,
        ///   mỗi đường dọc cho 1 nhát cắt theo X → lưới ô chữ nhật. Mỗi ô lấy số Detail của block
        ///   DETAIL TITLE nằm trong ô; ô không có title nào → dùng số của khung.
        /// - Có ≥2 Detail nhưng KHÔNG tìm ra đường ngăn nào → GIỮ NGUYÊN 1 vùng và ghi cảnh báo rõ ràng
        ///   vào log (thà báo còn hơn chia bừa làm sai số lượng).
        /// </summary>
        private List<DetailZone> BuildDetailZones(Transaction tr, int frameIndex, BlockReference frame, Extents3d ext,
                                                  int frameNumber, List<DetailTitleHit> titles,
                                                  List<BlockReference> blocksInFrame, List<Entity> spaceGeometries)
        {
            var wholeFrame = new List<DetailZone> { new DetailZone { Bounds = ext, Number = frameNumber } };

            var distinctNumbers = titles.Select(t => t.Number).Distinct().OrderBy(x => x).ToList();
            if (distinctNumbers.Count < 2) return wholeFrame;

            var cuts = CollectSeparatorCuts(tr, frame, ext, blocksInFrame, spaceGeometries, out string sepEvidence);
            FileLogger.Log(LOG_PREFIX,
                $"A1 FRAME[{frameIndex}] CẮT VÙNG (có block tên không mang số Det) | " +
                $"vạch ngăn (layer '{SEPARATOR_LAYER}'): {sepEvidence}");

            if (cuts.XCuts.Count == 0 && cuts.YCuts.Count == 0)
            {
                // Layer chỉ định không cho vạch nào → dump ứng viên trên MỌI layer để biết vạch ngăn thật
                // đang nằm ở layer nào, thay vì chỉ báo "không thấy".
                LogFrameSeparatorDiagnostics(tr, frameIndex, frame, ext, blocksInFrame, spaceGeometries);
                FileLogger.Log(LOG_PREFIX,
                    $"A1 FRAME[{frameIndex}] CẢNH BÁO: khung có {distinctNumbers.Count} Detail nhưng KHÔNG tìm được vạch ngăn nào " +
                    $"→ giữ nguyên 1 vùng = Det. {frameNumber}; fitting của các Detail khác sẽ bị gộp vào cột này.");
                return wholeFrame;
            }

            // Guillotine: biên khung + các nhát cắt → lưới ô chữ nhật.
            var xs = BuildGridLines(ext.MinPoint.X, ext.MaxPoint.X, cuts.XCuts);
            var ys = BuildGridLines(ext.MinPoint.Y, ext.MaxPoint.Y, cuts.YCuts);

            var zones = new List<DetailZone>();
            for (int xi = 0; xi < xs.Count - 1; xi++)
            {
                for (int yi = 0; yi < ys.Count - 1; yi++)
                {
                    var cell = new Extents3d(new Point3d(xs[xi], ys[yi], 0), new Point3d(xs[xi + 1], ys[yi + 1], 0));
                    var inCell = titles.Where(t => IsPointInsideExtents(t.Position, cell)).Select(t => t.Number).ToList();
                    int number = MostFrequent(inCell) ?? frameNumber;
                    zones.Add(new DetailZone { Bounds = cell, Number = number });

                    FileLogger.Log(LOG_PREFIX,
                        $"A1 FRAME[{frameIndex}] VÙNG[{xi},{yi}] x={xs[xi]:F0}..{xs[xi + 1]:F0} y={ys[yi]:F0}..{ys[yi + 1]:F0} " +
                        $"| {inCell.Count} title trong vùng → Det. {number}{(inCell.Count == 0 ? " (không có title, dùng số của khung)" : "")}");
                }
            }
            return zones;
        }

        /// <summary>Biên trái/phải (hoặc dưới/trên) + các nhát cắt nằm hẳn bên trong → mốc lưới đã sort.</summary>
        private static List<double> BuildGridLines(double min, double max, List<double> cuts)
        {
            const double EDGE_TOL = 1e-6;
            var lines = new List<double> { min, max };
            foreach (double c in cuts)
                if (c > min + EDGE_TOL && c < max - EDGE_TOL) lines.Add(c);
            return lines.Distinct().OrderBy(v => v).ToList();
        }

        /// <summary>
        /// [DIAG] Khảo sát dữ liệu phục vụ phương án "1 khung A1 chứa nhiều Detail, ngăn nhau bằng đường
        /// Line/Polyline". Ghi ra plugin.log:
        ///   - Các số Detail PHÂN BIỆT tìm được trong khung (theo tên block container) kèm số lần xuất hiện
        ///     → khung nào có từ 2 số trở lên chính là khung đa-Detail.
        ///   - Các đường kẻ ỨNG VIÊN làm vách ngăn: gần thẳng ngang/dọc và vắt ≥60% chiều rộng/cao khung,
        ///     kèm layer + kiểu entity + toạ độ → để chốt tiêu chí lọc (theo layer hay theo độ dài).
        /// CHƯA đổi logic đếm — chỉ thu thập dữ liệu để quyết định có làm phân vùng theo đường kẻ hay không.
        /// LƯU Ý: chỉ xét geometry TOP-LEVEL; nếu log báo 0 ứng viên mà bản vẽ rõ ràng có vạch ngăn thì
        /// đường kẻ đang nằm BÊN TRONG một block và phải quét đệ quy mới thấy.
        /// </summary>
        private void LogFrameSeparatorDiagnostics(Transaction tr, int frameIndex, BlockReference frame,
                                                  Extents3d ext, List<BlockReference> blocksInFrame,
                                                  List<Entity> spaceGeometries)
        {
            double w = ext.MaxPoint.X - ext.MinPoint.X;
            double h = ext.MaxPoint.Y - ext.MinPoint.Y;
            if (w <= 0 || h <= 0) return;

            var detailCounts = blocksInFrame
                .Select(b => FittingBlockUtility.GetEffectiveName(tr, b))
                .Select(nm => ExtractDetailNumberFromText(nm) ?? ExtractDetailNumberFromSection(nm))
                .Where(v => v.HasValue).Select(v => v.Value)
                .GroupBy(x => x).OrderBy(g => g.Key)
                .Select(g => $"Det.{g.Key}×{g.Count()}")
                .ToList();

            const double STRAIGHT_TOL = 0.02;  // lệch ≤2% kích thước khung thì coi là thẳng
            const double SPAN_MIN = 0.60;      // vắt ≥60% chiều tương ứng mới coi là vách ngăn

            var candidates = new List<string>();
            foreach (var ent in spaceGeometries)
            {
                if (!ent.Bounds.HasValue) continue;
                if (!IsPointInsideExtents(GetEntityCenter(ent), ext)) continue;

                Extents3d e = ent.Bounds.Value;
                double dx = e.MaxPoint.X - e.MinPoint.X;
                double dy = e.MaxPoint.Y - e.MinPoint.Y;

                bool horiz = dy <= h * STRAIGHT_TOL && dx >= w * SPAN_MIN;
                bool vert  = dx <= w * STRAIGHT_TOL && dy >= h * SPAN_MIN;
                if (!horiz && !vert) continue;

                candidates.Add(horiz
                    ? $"NGANG y={(e.MinPoint.Y + e.MaxPoint.Y) / 2:F0} dài={dx:F0} ({dx / w * 100:F0}% rộng khung) layer='{ent.Layer}' [{ent.GetType().Name}]"
                    : $"DỌC x={(e.MinPoint.X + e.MaxPoint.X) / 2:F0} dài={dy:F0} ({dy / h * 100:F0}% cao khung) layer='{ent.Layer}' [{ent.GetType().Name}]");
            }

            FileLogger.Log(LOG_PREFIX,
                $"A1 FRAME[{frameIndex}] PARTITION-DIAG: khung {w:F0}x{h:F0} | " +
                $"Det phân biệt trong khung: {(detailCounts.Count == 0 ? "(không thấy)" : string.Join(", ", detailCounts))}" +
                $"{(detailCounts.Count > 1 ? "  ← KHUNG ĐA-DETAIL" : "")} | " +
                $"đường kẻ ứng viên: {candidates.Count}" +
                (candidates.Count > 0 ? " → " + string.Join(" ; ", candidates.Take(10)) : ""));
        }

        /// <summary>
        /// Bỏ phiếu số Detail từ một tập chuỗi (tên block hoặc nội dung text): ưu tiên mẫu "Det"/"Detail",
        /// không có thì mới xét mẫu SECTION. Trả số xuất hiện NHIỀU NHẤT; hoà phiếu → số nhỏ hơn.
        /// </summary>
        private static int? VoteDetailNumber(IEnumerable<string> candidates)
        {
            if (candidates == null) return null;
            var list = candidates.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();

            var byDetail = list.Select(ExtractDetailNumberFromText).Where(v => v.HasValue).Select(v => v.Value).ToList();
            if (byDetail.Count > 0) return MostFrequent(byDetail);

            var bySection = list.Select(ExtractDetailNumberFromSection).Where(v => v.HasValue).Select(v => v.Value).ToList();
            return bySection.Count > 0 ? MostFrequent(bySection) : (int?)null;
        }

        private static int? MostFrequent(List<int> numbers)
        {
            return numbers.GroupBy(x => x)
                          .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                          .Select(g => (int?)g.Key)
                          .FirstOrDefault();
        }

        /// <summary>Số Detail trong chuỗi theo mẫu "Det"/"Detail" — "Deck 6 - Det.5 - Under deck 8" → 5,
        /// "DETAIL 29" → 29. Bắt buộc có chữ Det/Detail nên không nhặt nhầm số khác trong tên.</summary>
        private static int? ExtractDetailNumberFromText(string s)
        {
            var m = Regex.Match(s ?? "", @"(?i)\bdet(?:ail)?s?[\s\.\-_:]*(\d+)");
            return m.Success && int.TryParse(m.Groups[1].Value, out int n) && n > 0 ? (int?)n : null;
        }

        /// <summary>Số Detail suy từ nhãn SECTION: "29.3 - 29.3" là section của Detail 29 → 29.
        /// Chỉ dùng khi trong khung không có chuỗi nào mang chữ Det/Detail.</summary>
        private static int? ExtractDetailNumberFromSection(string s)
        {
            var m = Regex.Match(s ?? "", @"(?<![\d\.])(\d+)\.\d+\s*-\s*\d+\.\d+(?![\d\.])");
            return m.Success && int.TryParse(m.Groups[1].Value, out int n) && n > 0 ? (int?)n : null;
        }

        /// <summary>Nội dung chữ của MText/DBText (MText.Text đã bỏ mã định dạng).</summary>
        private static string GetTextContent(Entity ent)
        {
            if (ent is MText mt) return mt.Text ?? "";
            if (ent is DBText dt) return dt.TextString ?? "";
            return "";
        }

        /// <summary>Layer chứa đường kẻ ngăn giữa 2 Detail trong cùng 1 khung A1 (user chỉ định).</summary>
        private const string SEPARATOR_LAYER = "Mechanical-AM_7";

        /// <summary>Toạ độ các nhát cắt guillotine thu được từ vạch ngăn.</summary>
        private class SeparatorCuts
        {
            public readonly List<double> XCuts = new List<double>();  // vạch DỌC  → cắt theo X
            public readonly List<double> YCuts = new List<double>();  // vạch NGANG → cắt theo Y
        }

        /// <summary>
        /// Tìm vạch ngăn trên <see cref="SEPARATOR_LAYER"/> trong bbox khung → toạ độ nhát cắt.
        /// Quét CẢ geometry top-level LẪN geometry nằm trong block (đệ quy, có nhân dồn transform về WCS) —
        /// khảo sát trước đó cho thấy top-level không có vạch nào, nên chắc chắn phải vào trong block.
        /// Chỉ nhận vạch gần thẳng ngang/dọc và vắt ≥<c>SPAN_MIN</c> chiều tương ứng của khung: nhát cắt
        /// guillotine chia ĐÔI cả khung, nên một đoạn ngắn cùng layer mà nhận nhầm sẽ cắt sai toàn khung.
        /// </summary>
        private SeparatorCuts CollectSeparatorCuts(Transaction tr, BlockReference frame, Extents3d ext,
                                                   List<BlockReference> blocksInFrame, List<Entity> spaceGeometries,
                                                   out string evidence)
        {
            const double STRAIGHT_TOL = 0.02;   // lệch ≤2% kích thước khung thì coi là thẳng
            const double SPAN_MIN = 0.50;       // vắt ≥50% chiều tương ứng mới coi là vạch ngăn

            double w = ext.MaxPoint.X - ext.MinPoint.X;
            double h = ext.MaxPoint.Y - ext.MinPoint.Y;
            var cuts = new SeparatorCuts();
            var found = new List<string>();
            int onLayerCount = 0;

            // Gom ứng viên: top-level + đệ quy trong block (bbox đã đưa về WCS).
            var candidates = new List<Extents3d>();
            foreach (var ent in spaceGeometries)
            {
                if (!IsSeparatorLayer(ent.Layer) || !ent.Bounds.HasValue) continue;
                candidates.Add(ent.Bounds.Value);
            }
            CollectSeparatorsInBlock(tr, frame, Matrix3d.Identity, 0, candidates);
            // Vạch ngăn thường được vẽ trong block container của Detail chứ không ở model space.
            foreach (var b in blocksInFrame)
                CollectSeparatorsInBlock(tr, b, Matrix3d.Identity, 0, candidates);

            foreach (var e in candidates)
            {
                Point3d center = new Point3d((e.MinPoint.X + e.MaxPoint.X) / 2, (e.MinPoint.Y + e.MaxPoint.Y) / 2, 0);
                if (!IsPointInsideExtents(center, ext)) continue;
                onLayerCount++;

                double dx = e.MaxPoint.X - e.MinPoint.X;
                double dy = e.MaxPoint.Y - e.MinPoint.Y;
                bool horiz = dy <= h * STRAIGHT_TOL && dx >= w * SPAN_MIN;
                bool vert  = dx <= w * STRAIGHT_TOL && dy >= h * SPAN_MIN;

                if (horiz) { cuts.YCuts.Add(center.Y); found.Add($"NGANG y={center.Y:F0} ({dx / w * 100:F0}% rộng khung)"); }
                else if (vert) { cuts.XCuts.Add(center.X); found.Add($"DỌC x={center.X:F0} ({dy / h * 100:F0}% cao khung)"); }
            }

            evidence = onLayerCount == 0
                ? "0 entity nào trên layer này nằm trong khung"
                : $"{onLayerCount} entity trên layer trong khung, nhận {found.Count} vạch" +
                  (found.Count > 0 ? " → " + string.Join(" ; ", found.Take(8)) : " (không cái nào đủ dài/thẳng)");
            return cuts;
        }

        /// <summary>
        /// Đệ quy vào định nghĩa block để nhặt geometry trên <see cref="SEPARATOR_LAYER"/>, quy bbox về WCS
        /// bằng cách nhân dồn <c>BlockTransform</c>. Giới hạn độ sâu để không đi quá lâu trên cây block lớn.
        /// </summary>
        private void CollectSeparatorsInBlock(Transaction tr, BlockReference blkRef, Matrix3d toWorld, int depth, List<Extents3d> output)
        {
            const int MAX_DEPTH = 4;
            if (depth > MAX_DEPTH) return;

            Matrix3d xform = toWorld * blkRef.BlockTransform;
            var btr = tr.GetObject(blkRef.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
            if (btr == null) return;

            foreach (ObjectId id in btr)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) continue;

                if (ent is BlockReference child)
                {
                    CollectSeparatorsInBlock(tr, child, xform, depth + 1, output);
                    continue;
                }

                if (!(ent is Line || ent is Polyline)) continue;
                if (!IsSeparatorLayer(ent.Layer)) continue;
                if (!ent.Bounds.HasValue) continue;

                output.Add(TransformExtents(ent.Bounds.Value, xform));
            }
        }

        private static bool IsSeparatorLayer(string layer) =>
            !string.IsNullOrEmpty(layer) && layer.Equals(SEPARATOR_LAYER, StringComparison.OrdinalIgnoreCase);

        /// <summary>Đưa bbox từ hệ toạ độ block về WCS — biến đổi 4 góc rồi lấy min/max (đủ cho vạch
        /// thẳng ngang/dọc, kể cả khi block bị xoay 90°).</summary>
        private static Extents3d TransformExtents(Extents3d e, Matrix3d m)
        {
            var corners = new[]
            {
                new Point3d(e.MinPoint.X, e.MinPoint.Y, 0).TransformBy(m),
                new Point3d(e.MaxPoint.X, e.MinPoint.Y, 0).TransformBy(m),
                new Point3d(e.MinPoint.X, e.MaxPoint.Y, 0).TransformBy(m),
                new Point3d(e.MaxPoint.X, e.MaxPoint.Y, 0).TransformBy(m)
            };
            return new Extents3d(
                new Point3d(corners.Min(p => p.X), corners.Min(p => p.Y), 0),
                new Point3d(corners.Max(p => p.X), corners.Max(p => p.Y), 0));
        }

        /// <summary>Tên block mang danh tính Detail (tag TITLE của nó là tiêu đề detail).</summary>
        private const string DETAIL_TITLE_BLOCK = "DETAIL TITLE";

        /// <summary>
        /// Bước 1 của chuỗi ưu tiên: đọc số Detail từ <b>tag TITLE</b> của các block có tên chứa
        /// "<see cref="DETAIL_TITLE_BLOCK"/>" nằm trong bbox khung A1.
        /// CHỈ đọc đúng tag TITLE — quét mọi tag như trước là sai: tag NOTE của chính block này chứa các
        /// câu tham chiếu sang detail khác ("OTHERWISE SEE DET. 3"), gom vào bỏ phiếu thì detail được nhắc
        /// nhiều nhất sẽ thắng và ghi đè danh tính thật của khung.
        /// Giá trị TITLE dạng "%%U61.3 - 61.3" (mã %%U là gạch chân của AutoCAD) → mẫu section cho Detail 61.
        /// Trả về TỪNG block title kèm VỊ TRÍ — vị trí dùng để gán số cho từng vùng sau khi cắt khung.
        /// </summary>
        private List<DetailTitleHit> ReadDetailTitleBlocks(Transaction tr, List<BlockReference> blocksInFrame, out string evidence)
        {
            var hits = new List<DetailTitleHit>();
            int titleBlockCount = 0;
            var skipped = new List<string>();

            foreach (var br in blocksInFrame)
            {
                if (br.AttributeCollection == null || br.AttributeCollection.Count == 0) continue;
                string brName = FittingBlockUtility.GetEffectiveName(tr, br);
                if (brName.IndexOf(DETAIL_TITLE_BLOCK, StringComparison.OrdinalIgnoreCase) < 0) continue;
                titleBlockCount++;

                foreach (ObjectId attId in br.AttributeCollection)
                {
                    var att = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                    if (att?.Tag == null) continue;
                    if (!att.Tag.Equals("TITLE", StringComparison.OrdinalIgnoreCase)) continue;

                    string raw = att.TextString ?? "";
                    string val = StripFormattingCodes(raw);
                    int? v = ExtractDetailNumberFromText(val) ?? ExtractDetailNumberFromSection(val);
                    if (v.HasValue)
                        hits.Add(new DetailTitleHit
                        {
                            Number = v.Value,
                            Position = br.Bounds.HasValue ? GetEntityCenter(br) : br.Position,
                            Raw = raw
                        });
                    else
                        skipped.Add($"'{raw}'");
                }
            }

            if (hits.Count > 0)
            {
                evidence = $"{titleBlockCount} block '{DETAIL_TITLE_BLOCK}'; TITLE đọc được: " +
                           string.Join(" ; ", hits.Take(6).Select(h => $"'{h.Raw}'→{h.Number}")) +
                           (hits.Count > 6 ? $" ...(+{hits.Count - 6})" : "");
            }
            else
            {
                evidence = titleBlockCount == 0
                    ? $"KHÔNG có block nào tên chứa '{DETAIL_TITLE_BLOCK}' trong khung"
                    : $"{titleBlockCount} block '{DETAIL_TITLE_BLOCK}' nhưng TITLE không suy ra được số: " +
                      string.Join(" ; ", skipped.Take(6));
            }
            return hits;
        }

        /// <summary>Bỏ mã định dạng của AutoCAD trong giá trị text/attribute: %%U (gạch chân), %%O
        /// (gạch trên), %%D (độ)... để regex bắt số không bị nhiễu.</summary>
        private static string StripFormattingCodes(string s) => Regex.Replace(s ?? "", @"%%[a-zA-Z]", "");

        /// <summary>
        /// 1 fitting có thể xuất hiện qua NHIỀU view khác nhau (Front/Side/Section...) trong CÙNG 1
        /// khung A1 — mỗi view là 1 BlockName riêng nên <c>ConsolidateRawResults</c> KHÔNG gộp được
        /// (group theo <c>ParentBlockName</c>). Nếu cộng dồn Quantity của tất cả view lại thì sẽ đếm dư
        /// khi các view chỉ là nhiều cách minh hoạ cho CÙNG 1 vật lý (không phải nhiều fitting khác nhau).
        /// Quy tắc (theo quyết định user):
        ///   - Mặc định: lấy Quantity của view có số lượng LỚN NHẤT (MAX), không cộng dồn các view.
        ///   - Fitting được đánh dấu <see cref="CatalogItem.CountPlanViewOnly"/> (qua "Edit View Type" ở
        ///     Master Library — KHÔNG hardcode theo tên/Title, tường minh và mở rộng được cho fitting
        ///     khác trong tương lai): CHỈ lấy Quantity từ view được đánh dấu
        ///     <see cref="BomHarvestRecord.IsPlanView"/> (Plan/Top view) — bỏ qua toàn bộ view khác dù
        ///     Qty cao hơn. Nếu KHÔNG có view nào được đánh dấu Plan (block cũ import trước khi có tính
        ///     năng này, chưa có dữ liệu hướng camera) → fallback về quy tắc MAX chung.
        /// InstanceHandles của view bị loại vẫn được gộp vào record được chọn, để Sync Pos Num từ Item
        /// Library vẫn cập nhật đúng cho MỌI block minh hoạ, không chỉ view được dùng để tính Qty.
        /// </summary>
        private List<BomHarvestRecord> ResolveMultiViewQuantity(List<BomHarvestRecord> consolidated)
        {
            var result = new List<BomHarvestRecord>();

            var groups = consolidated.GroupBy(r => new { r.PanelName, r.VaultName, r.IsAccessory, r.ParentPartId });
            foreach (var group in groups)
            {
                var viewRecords = group.ToList();
                if (viewRecords.Count == 1)
                {
                    result.Add(viewRecords[0]);
                    continue;
                }

                bool countPlanViewOnly = viewRecords[0].CountPlanViewOnly;

                BomHarvestRecord chosen;
                if (countPlanViewOnly)
                {
                    var planViews = viewRecords.Where(r => r.IsPlanView).ToList();
                    chosen = planViews.Count > 0
                        ? planViews.OrderByDescending(r => r.Quantity).First()
                        : viewRecords.OrderByDescending(r => r.Quantity).First(); // fallback: chưa có dữ liệu Plan View
                }
                else
                {
                    chosen = viewRecords.OrderByDescending(r => r.Quantity).First();
                }

                chosen.InstanceHandles = viewRecords.SelectMany(r => r.InstanceHandles).Distinct().ToList();
                Debug.WriteLine($"{LOG_PREFIX} ResolveMultiViewQuantity: '{chosen.VaultName}' trong '{chosen.PanelName}' — {viewRecords.Count} view, chọn Qty={chosen.Quantity} (CountPlanViewOnly={countPlanViewOnly}).");
                result.Add(chosen);
            }

            return result;
        }

        /// <param name="frameFilter">
        /// null = block cha đã được xác nhận nằm trong khung → đếm mọi thứ trong cây con (hành vi cũ).
        /// Có giá trị = block cha có bbox chạm khung nhưng tâm ra ngoài (bbox phình do geometry rác) →
        /// mỗi block con phải TỰ chứng minh tâm THẬT của nó nằm trong khung mới được đếm.
        /// </param>
        /// <param name="toWorld">
        /// Ma trận đưa toạ độ của KHÔNG GIAN CHỨA block này về world. Top-level = Identity; xuống con thì
        /// nhân thêm BlockTransform của cha — extents của block lồng nhau nằm trong hệ toạ độ của
        /// definition cha, không phải world, nên không đổi hệ thì so với bbox khung là vô nghĩa.
        /// </param>
        private void ExtractFittingsFromBlock(Transaction tr, BlockReference blkRef, string detailName, int multiplier, List<CatalogItem> catalog, List<BomHarvestRecord> results, HashSet<long> visitedHandles,
                                              Extents3d? frameFilter = null, Matrix3d? toWorld = null)
        {
            string blkName = FittingBlockUtility.GetEffectiveName(tr, blkRef);
            Matrix3d spaceToWorld = toWorld ?? Matrix3d.Identity;

            // Chỉ đếm block này khi không phải lọc, hoặc tâm thật của nó nằm trong khung. Dù không đếm vẫn
            // PHẢI đệ quy xuống con: cha nằm ngoài không có nghĩa con nằm ngoài.
            bool countThis = true;
            if (frameFilter.HasValue)
            {
                // Xét CẢ tâm bbox LẪN điểm chèn, trong khung 1 trong 2 là tính. Mỗi cái hỏng một kiểu:
                // - tâm bbox sai khi definition chứa geometry rác ở xa (đo được: block 'Hook with wire end - tv'
                //   mang 359 block AM thừa, kéo bbox rộng ~14 triệu đơn vị nên tâm văng khỏi khung);
                // - điểm chèn sai khi block được vẽ lệch khỏi gốc toạ độ của chính nó.
                Point3d insertPt = blkRef.Position.TransformBy(spaceToWorld);
                countThis = IsPointInsideExtents(insertPt, frameFilter.Value);

                if (!countThis && blkRef.Bounds.HasValue)
                    countThis = IsPointInsideExtents(GetEntityCenter(blkRef).TransformBy(spaceToWorld), frameFilter.Value);

                // [DIAG] Fitting CÓ trong Fitting Table mà vẫn bị loại theo vị trí → in số ra để đối chiếu
                // với bbox khung, khỏi phải đoán tiếp. Chỉ log block có trong catalog nên không spam.
                if (!countThis && FindCatalogItemByBlockName(catalog, blkName) != null)
                {
                    string centerTxt = blkRef.Bounds.HasValue
                        ? $"tâm=({GetEntityCenter(blkRef).TransformBy(spaceToWorld).X:F0},{GetEntityCenter(blkRef).TransformBy(spaceToWorld).Y:F0})"
                        : "tâm=(không có bounds)";
                    FileLogger.Log(LOG_PREFIX,
                        $"OUT-OF-FRAME blk='{blkName}' handle={blkRef.ObjectId.Handle} " +
                        $"chèn=({insertPt.X:F0},{insertPt.Y:F0}) {centerTxt} | khung=" +
                        $"({frameFilter.Value.MinPoint.X:F0},{frameFilter.Value.MinPoint.Y:F0})→" +
                        $"({frameFilter.Value.MaxPoint.X:F0},{frameFilter.Value.MaxPoint.Y:F0})");
                }
            }

            // Quy tắc đếm (user chốt): "hình chiếu cùng nằm trong 1 Block, mà Block đó xuất hiện nhiều
            // lần thì chỉ đếm 1 lần". Nội dung bên trong 1 block definition luôn mang CÙNG handle dù
            // definition được chèn bao nhiêu lần, nên chỉ cần chặn theo handle.
            // Đã chạm entity này trong khung hiện tại rồi → bỏ qua CẢ việc đếm lẫn đệ quy xuống con.
            // Bỏ qua luôn nhánh con là đúng và cần thiết: lần chạm đầu đã duyệt hết cây bên dưới, đi lại
            // chỉ tốn thời gian. Đây chính là chỗ chặn container dùng chung (vd 'Deck 6 - Det.1 - Common'
            // được chèn vào 2 nơi) làm nội dung bên trong bị đếm 2 lần.
            if (!visitedHandles.Add(blkRef.ObjectId.Handle.Value)) return;

            if (blkName.Equals("A1", StringComparison.OrdinalIgnoreCase) || blkName.Equals("CAS_HEAD", StringComparison.OrdinalIgnoreCase)) return;

            // Opt-in: chỉ đếm khi BOM_TYPE khớp ĐÚNG DETAIL/HULL — không còn dựa vào tên block chứa
            // "CAS-" (naming convention dễ vỡ). Đối xứng với HarvestStructureBom (opt-in EQUIPMENT/PANEL).
            // Loại hẳn rủi ro double-count (1 block để trống BOM_TYPE mà vừa lồng trong Panel vừa nằm
            // trong khung A1) và sửa lỗ hổng ngược: block gắn đúng BOM_TYPE nhưng tên không có "CAS-"
            // trước đây bị loại khỏi CẢ 2 BOM.
            // Attribute trên instance là nguồn chính, trống thì lấy BomType đã chọn ở Fitting Table.
            string bomType = ResolveEffectiveBomType(tr, blkRef, blkName, catalog);
            // Số bản thể thực của block này (MInsert array = Columns×Rows) — nhân vào multiplier.
            int count = GetInstanceCount(blkRef);
            int effMultiplier = multiplier * count;

            // [DIAG] Block bị loại NGAY ở bước quét, không bao giờ tới bộ lọc catalog. Ghi log để phân biệt
            // 2 nguyên nhân "quét không ra": sai BOM_TYPE (ở đây) hay chưa có trong Fitting Table (ở BOM
            // window). Log cả block ĐÃ CÓ trong Fitting Table — trước đây chỉ log block tên có
            // CAS-xxxxxxx nên fitting đặt tên tự do (vd 'Hook with wire end - tv') biến mất không dấu vết.
            if (bomType != "DETAIL" && bomType != "HULL"
                && (Regex.IsMatch(blkName ?? "", @"(?i)CAS-\d{7}") || FindCatalogItemByBlockName(catalog, blkName) != null))
            {
                FileLogger.Log(LOG_PREFIX,
                    $"SKIP-BOMTYPE [{StripFrameTag(detailName)}] blk='{blkName}' handle={blkRef.ObjectId.Handle} " +
                    $"BOM_TYPE='{bomType}' (cần DETAIL hoặc HULL) PART_NUMBER='{GetAttributeValue(tr, blkRef, "PART_NUMBER")}'");
            }

            if (countThis && (bomType == "DETAIL" || bomType == "HULL"))
            {
                string vaultName = CleanVaultName(blkName);
                // Match theo BlockName (= File Name/CAS) của đúng view đang xử lý (mỗi view = 1 CatalogItem).
                var mainCatItem =
                    catalog.FirstOrDefault(c => c.BlockName != null && c.BlockName.Split(';').Contains(blkName, StringComparer.OrdinalIgnoreCase));

                // Đọc thuộc tính TRỰC TIẾP trên block (Import/Legacy attach đã gắn) làm NGUỒN CHÍNH —
                // fallback catalog. Fix: block chưa vào catalog vẫn ra đúng Part ID / Name (XClass).
                string attrPart  = GetAttributeValue(tr, blkRef, "PART_NUMBER");
                string attrTitle = GetAttributeValue(tr, blkRef, "TITLE");
                string attrDesc  = GetAttributeValue(tr, blkRef, "DESCRIPTION");
                string attrPos   = GetAttributeValue(tr, blkRef, "POS_NUM");

                string partId = !string.IsNullOrWhiteSpace(attrPart)  ? attrPart.Trim()  : (mainCatItem?.PartNumber ?? "");
                string name   = !string.IsNullOrWhiteSpace(attrTitle) ? attrTitle.Trim() : (mainCatItem?.Title ?? "");   // XClass = Name = Title
                string desc   = !string.IsNullOrWhiteSpace(attrDesc)  ? attrDesc.Trim()  : (mainCatItem?.Description ?? "");
                // POS cố định TỪ FITTING TABLE (catalog ProjectPosNum) — fallback POS_NUM trên block.
                string pos    = !string.IsNullOrWhiteSpace(mainCatItem?.ProjectPosNum) ? mainCatItem.ProjectPosNum.Trim() : (attrPos?.Trim() ?? "");

                results.Add(new BomHarvestRecord {
                    // VaultName = CAS (File Name); PartId = Part ID (400xxx); XClass = Name/Title.
                    PanelName = detailName, VaultName = vaultName, ParentBlockName = blkName,
                    Quantity = effMultiplier, UoM = "pcs", PartId = partId,
                    Description = !string.IsNullOrEmpty(desc) ? desc : "Hull Fitting",
                    XClass = name, ProjectPosNum = pos,
                    IsAccessory = false, ParentPartId = "", IsPlanView = mainCatItem?.IsPlanView ?? false,
                    CountPlanViewOnly = mainCatItem?.CountPlanViewOnly ?? false,
                    InstanceHandles = new List<long> { blkRef.ObjectId.Handle.Value }
                });

                if (mainCatItem != null && mainCatItem.Accessories != null && mainCatItem.Accessories.Count > 0)
                {
                    foreach (var acc in mainCatItem.Accessories)
                    {
                        var accCatItem = catalog.FirstOrDefault(c => c.PartNumber == acc.PartId);
                        results.Add(new BomHarvestRecord {
                            PanelName = detailName, VaultName = acc.PartId, ParentBlockName = blkName,
                            Quantity = acc.Quantity * effMultiplier, UoM = accCatItem?.UoM ?? "pcs", PartId = acc.PartId,
                            Description = accCatItem != null && !string.IsNullOrEmpty(accCatItem.Description) ? accCatItem.Description : "Accessory",
                            XClass = accCatItem?.Title ?? "Accessory", ProjectPosNum = accCatItem?.ProjectPosNum ?? "",
                            IsAccessory = true, ParentPartId = vaultName, IsPlanView = accCatItem?.IsPlanView ?? false,
                            CountPlanViewOnly = accCatItem?.CountPlanViewOnly ?? false,
                            InstanceHandles = new List<long> { blkRef.ObjectId.Handle.Value }
                        });
                    }
                }
            }

            if (!blkRef.IsDynamicBlock)
            {
                BlockTableRecord btr = tr.GetObject(blkRef.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                foreach (ObjectId childId in btr)
                {
                    if (tr.GetObject(childId, OpenMode.ForRead) is BlockReference childBlk)
                    {
                        // Con thừa hưởng số array của cha (effMultiplier = multiplier × count của block này)
                        // và ma trận về world = (không gian chứa cha → world) ∘ (definition cha → không gian chứa cha).
                        ExtractFittingsFromBlock(tr, childBlk, detailName, effMultiplier, catalog, results, visitedHandles,
                            frameFilter, spaceToWorld * blkRef.BlockTransform);
                    }
                }
            }
        }

        private void ExtractGeometricItems(Transaction tr, List<Entity> geometries, Extents3d a1Ext, string detailName, List<CatalogItem> catalog, List<BomHarvestRecord> results)
        {
            var geoRules = catalog.Where(FittingGeometryRules.IsGeometryRule).ToList();
            if (geoRules.Count == 0) return;

            var lt = (LayerTable)tr.GetObject(HostApplicationServices.WorkingDatabase.LayerTableId, OpenMode.ForRead);

            foreach (var ent in geometries)
            {
                Point3d centerPt = GetEntityCenter(ent);
                if (!IsPointInsideExtents(centerPt, a1Ext)) continue;

                string entType = ent.GetType().Name;
                string entLayer = ent.Layer;
                string entColor = ResolveTriggerColor(tr, lt, ent);

                foreach (var rule in geoRules)
                {
                    if (FittingGeometryRules.Matches(rule, entType, entLayer, entColor))
                    {
                        double qty = 1.0;
                        if (rule.UoM == "m") 
                        {
                            if (ent is Polyline pl) qty = pl.Length / 1000.0;
                            else if (ent is Line ln) qty = ln.Length / 1000.0;
                            else if (ent is Arc arc) qty = arc.Length / 1000.0;
                        }

                        // Part ID có thể còn trống (user chưa nhập tay) → hiện tạm tên định danh của item
                        // để dòng không bị trắng trên bảng BOM.
                        string displayName = !string.IsNullOrEmpty(rule.PartNumber) ? rule.PartNumber : rule.BlockName;

                        results.Add(new BomHarvestRecord {
                            PanelName = detailName, VaultName = displayName, ParentBlockName = "Non-Block Item",
                            Quantity = (int)Math.Ceiling(qty), UoM = rule.UoM, PartId = rule.PartNumber ?? "",
                            Description = string.IsNullOrEmpty(rule.Description) ? "Virtual Item" : rule.Description,
                            XClass = rule.Title ?? "", ProjectPosNum = rule.ProjectPosNum ?? "",
                            IsAccessory = false, ParentPartId = "",
                            InstanceHandles = new List<long> { ent.ObjectId.Handle.Value }
                        });
                        break; 
                    }
                }
            }
        }
    }
}