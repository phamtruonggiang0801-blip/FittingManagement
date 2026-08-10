using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MCG_FittingManagement.Models.FittingManagement;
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
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu HarvestInterfaceBom...");
            List<BomHarvestRecord> rawResults = new List<BomHarvestRecord>();
            try
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                Database db = doc.Database;
                Editor ed = doc.Editor;

                // IsPlanView/CountPlanViewOnly được edit qua "Edit View Type" ở Fitting Table — ghi thẳng
                // vào catalog của Project Folder đang active (1 catalog duy nhất, không còn tầng overlay
                // riêng), nên GetMasterCatalogItems() đã trả về giá trị đúng, không cần overlay thêm.
                List<CatalogItem> masterCatalog = GetMasterCatalogItems();

                PromptSelectionOptions selOpt = new PromptSelectionOptions();
                selOpt.MessageForAdding = "\nSelect A1 Frames to scan: ";
                TypedValue[] filter = new TypedValue[] { new TypedValue((int)DxfCode.Start, "INSERT"), new TypedValue((int)DxfCode.BlockName, "`*U*,A1") };
                PromptSelectionResult selRes = ed.GetSelection(selOpt, new SelectionFilter(filter));
                
                if (selRes.Status != PromptStatus.OK) return rawResults;

                using (DocumentLock docLock = doc.LockDocument())
                {
                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        BlockTableRecord currentSpace = tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead) as BlockTableRecord;
                        
                        List<BlockReference> allSpaceBlocks = new List<BlockReference>();
                        List<Entity> allSpaceGeometries = new List<Entity>();

                        foreach (ObjectId id in currentSpace)
                        {
                            Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (ent is BlockReference b) allSpaceBlocks.Add(b);
                            else if (ent is Polyline || ent is Line || ent is Circle || ent is Arc) allSpaceGeometries.Add(ent);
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
                        List<int> detailNumbers = ResolveDetailNumbers(tr, a1Frames);
                        Debug.WriteLine($"{LOG_PREFIX} HarvestInterfaceBom: {a1Frames.Count} khung A1 hợp lệ, số Detail = [{string.Join(", ", detailNumbers)}].");

                        for (int i = 0; i < a1Frames.Count; i++)
                        {
                            BlockReference a1Blk = a1Frames[i];

                            Extents3d a1Ext = a1Blk.GeometricExtents;
                            // Header luôn thống nhất dạng "Det. <số>" theo Template-Hull BOM.xlsx.
                            // KHÔNG đọc VIEW_NAME/TITLE của khung nữa — đó là tag của fitting, không phải
                            // của khung A1, nên luôn rỗng và làm header rơi về "Hull N".
                            string detailName = $"Det. {detailNumbers[i]}";

                            // Mỗi entity chỉ được đếm 1 lần trong 1 khung, dù đệ quy chạm tới nó qua bao
                            // nhiêu nhánh. Reset theo TỪNG khung — cùng 1 fitting nằm trong 2 khung khác
                            // nhau vẫn phải được đếm cho cả 2.
                            var visitedHandles = new HashSet<long>();

                            foreach (BlockReference innerBlk in allSpaceBlocks)
                            {
                                if (innerBlk.ObjectId == a1Blk.ObjectId) continue;
                                // Xét theo TÂM hình học của block (thống nhất với geometry dùng GetEntityCenter)
                                // thay vì điểm chèn — tránh bỏ sót fitting có điểm chèn nằm ngoài khung dù
                                // hình nằm trong. Không có bounds → fallback về điểm chèn.
                                Point3d testPt = innerBlk.Bounds.HasValue ? GetEntityCenter(innerBlk) : innerBlk.Position;
                                if (IsPointInsideExtents(testPt, a1Ext))
                                    ExtractFittingsFromBlock(tr, innerBlk, detailName, 1, masterCatalog, rawResults, visitedHandles);
                            }

                            ExtractGeometricItems(tr, allSpaceGeometries, a1Ext, detailName, masterCatalog, rawResults);
                        }
                        tr.Commit();
                    }
                }

                var consolidated = ConsolidateRawResults(rawResults);
                return ResolveMultiViewQuantity(consolidated);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI HarvestInterfaceBom: {ex.Message}");
                throw;
            }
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
        /// Ưu tiên đọc số THẬT từ attribute của khung (tag có chứa "DET" — vd DETAIL_NO, DET_NO, DETAIL);
        /// khung nào không có thì cấp số tự động theo thứ tự không gian, và luôn TRÁNH trùng với số đã đọc
        /// được từ attribute (nếu khung A đã là Det. 3 thì số tự động sẽ bỏ qua 3).
        /// </summary>
        private List<int> ResolveDetailNumbers(Transaction tr, List<BlockReference> frames)
        {
            var fromAttribute = new int?[frames.Count];
            var used = new HashSet<int>();

            for (int i = 0; i < frames.Count; i++)
            {
                int? n = ReadDetailNumberFromAttributes(tr, frames[i]);
                // Trùng số giữa 2 khung → chỉ khung đầu giữ, khung sau rơi về đánh số tự động.
                if (n.HasValue && used.Add(n.Value)) fromAttribute[i] = n;
            }

            var result = new List<int>(frames.Count);
            int next = 1;
            for (int i = 0; i < frames.Count; i++)
            {
                if (fromAttribute[i].HasValue) { result.Add(fromAttribute[i].Value); continue; }
                while (used.Contains(next)) next++;
                used.Add(next);
                result.Add(next);
            }
            return result;
        }

        /// <summary>Tìm số Detail trong attribute của khung A1 — lấy cụm chữ số đầu tiên của attribute
        /// đầu tiên có tag chứa "DET". Trả null nếu khung không có attribute nào như vậy.</summary>
        private int? ReadDetailNumberFromAttributes(Transaction tr, BlockReference frame)
        {
            if (frame.AttributeCollection == null) return null;

            foreach (ObjectId attId in frame.AttributeCollection)
            {
                var att = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                if (att?.Tag == null) continue;
                if (att.Tag.IndexOf("DET", StringComparison.OrdinalIgnoreCase) < 0) continue;

                var m = System.Text.RegularExpressions.Regex.Match(att.TextString ?? "", @"\d+");
                if (m.Success && int.TryParse(m.Value, out int n) && n > 0)
                {
                    Debug.WriteLine($"{LOG_PREFIX} Detail number đọc từ attribute '{att.Tag}' = '{att.TextString}' → {n}.");
                    return n;
                }
            }
            return null;
        }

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

        private void ExtractFittingsFromBlock(Transaction tr, BlockReference blkRef, string detailName, int multiplier, List<CatalogItem> catalog, List<BomHarvestRecord> results, HashSet<long> visitedHandles)
        {
            string blkName = FittingBlockUtility.GetEffectiveName(tr, blkRef);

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
            string bomType = GetAttributeValue(tr, blkRef, "BOM_TYPE").ToUpper();
            // Số bản thể thực của block này (MInsert array = Columns×Rows) — nhân vào multiplier.
            int count = GetInstanceCount(blkRef);
            int effMultiplier = multiplier * count;
            if (bomType == "DETAIL" || bomType == "HULL")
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
                        // Con thừa hưởng số array của cha (effMultiplier = multiplier × count của block này).
                        ExtractFittingsFromBlock(tr, childBlk, detailName, effMultiplier, catalog, results, visitedHandles);
                    }
                }
            }
        }

        private void ExtractGeometricItems(Transaction tr, List<Entity> geometries, Extents3d a1Ext, string detailName, List<CatalogItem> catalog, List<BomHarvestRecord> results)
        {
            var geoRules = catalog.Where(c => c.EntityType != "Block" && !string.IsNullOrEmpty(c.TriggerLayer)).ToList();
            if (geoRules.Count == 0) return;

            foreach (var ent in geometries)
            {
                Point3d centerPt = GetEntityCenter(ent);
                if (!IsPointInsideExtents(centerPt, a1Ext)) continue;

                string entType = ent.GetType().Name;
                string entLayer = ent.Layer;

                foreach (var rule in geoRules)
                {
                    if (rule.EntityType == entType && rule.TriggerLayer == entLayer)
                    {
                        double qty = 1.0;
                        if (rule.UoM == "m") 
                        {
                            if (ent is Polyline pl) qty = pl.Length / 1000.0;
                            else if (ent is Line ln) qty = ln.Length / 1000.0;
                            else if (ent is Arc arc) qty = arc.Length / 1000.0;
                        }

                        results.Add(new BomHarvestRecord {
                            PanelName = detailName, VaultName = rule.PartNumber, ParentBlockName = "Linear Item",
                            Quantity = (int)Math.Ceiling(qty), UoM = rule.UoM, PartId = rule.PartNumber,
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