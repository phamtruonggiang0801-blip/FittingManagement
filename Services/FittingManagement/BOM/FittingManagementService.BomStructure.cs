using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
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
        // 1. QUÉT BOM CHO STRUCTURE (PANEL)
        // ====================================================================
        public List<BomHarvestRecord> HarvestStructureBom()
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu HarvestStructureBom...");
            List<BomHarvestRecord> rawRecords = new List<BomHarvestRecord>();
            try
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                Database db = doc.Database;
                Editor ed = doc.Editor;

                List<CatalogItem> masterCatalog = GetMasterCatalogItems();

                using (DocumentLock docLock = doc.LockDocument())
                {
                    // Chọn KHUNG A1 (giống Scan Hull và Mass Auto-Balloon) thay vì chỉ từng panel: tool tự
                    // gom mọi block top-level nằm trong khung rồi coi mỗi block là 1 panel.
                    PromptSelectionOptions pso = new PromptSelectionOptions();
                    pso.MessageForAdding = "\nSelect A1 Frames to scan Equipment: ";
                    TypedValue[] filter =
                    {
                        new TypedValue((int)DxfCode.Start, "INSERT"),
                        new TypedValue((int)DxfCode.BlockName, "`*U*,A1")
                    };
                    PromptSelectionResult psr = ed.GetSelection(pso, new SelectionFilter(filter));

                    if (psr.Status != PromptStatus.OK) return rawRecords;

                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        var frames = new List<Extents3d>();
                        foreach (SelectedObject selObj in psr.Value)
                        {
                            var frameBlk = tr.GetObject(selObj.ObjectId, OpenMode.ForRead) as BlockReference;
                            if (frameBlk == null) continue;
                            if (!string.Equals(FittingBlockUtility.GetEffectiveName(tr, frameBlk), "A1", StringComparison.OrdinalIgnoreCase))
                                continue;
                            try { frames.Add(frameBlk.GeometricExtents); } catch { }
                        }

                        if (frames.Count == 0)
                        {
                            ed.WriteMessage("\nNo A1 frame in selection. Pick the A1 frame(s), not the panels.");
                            return rawRecords;
                        }

                        var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
                        int panelCount = 0;

                        foreach (ObjectId id in space)
                        {
                            BlockReference panelRef = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                            if (panelRef == null) continue;

                            string rawName = FittingBlockUtility.GetEffectiveName(tr, panelRef);
                            if (string.Equals(rawName, "A1", StringComparison.OrdinalIgnoreCase)) continue;  // bỏ chính khung

                            // Dùng CHUNG phép xét với Mass Auto-Balloon (3 mốc: tâm bbox đã lọc rác → tâm
                            // bbox thô → điểm chèn) — xem IsBlockInsideFrames để biết vì sao không thể chỉ
                            // xét tâm bbox thô.
                            string matchedBy;
                            if (!IsBlockInsideFrames(tr, id, panelRef, frames, out matchedBy)) continue;

                            string panelName = CleanPanelName(rawName);
                            panelCount++;
                            ed.WriteMessage($"\n>>> PROCESSING PANEL: {panelName}");
                            FileLogger.Log(LOG_PREFIX, $"SCAN EQUIPMENT: nhận panel '{panelName}' (khớp theo {matchedBy}).");

                            BlockTableRecord btr = tr.GetObject(panelRef.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                            // Panel có thể là MInsert array → nhân số lượng cho toàn bộ fitting con.
                            ExtractStructureItemsRecursive(tr, btr, panelRef.ScaleFactors.X, panelName, masterCatalog, rawRecords, GetInstanceCount(panelRef));
                        }

                        FileLogger.Log(LOG_PREFIX,
                            $"SCAN EQUIPMENT: chọn {frames.Count} khung A1 → quét {panelCount} block top-level trong khung. " +
                            $"Block không chứa fitting EQUIPMENT/PANEL sẽ không sinh cột nào.");

                        tr.Commit();
                    }
                }

                var consolidated = ConsolidateRawResults(rawRecords);

                // Tổng accessory sau khi gộp — user đã xác nhận phép nhân/cộng chạy đúng, giữ 1 dòng/accessory
                // để về sau còn đối chiếu nhanh, bỏ log chi tiết từng lần gặp (quá dày).
                foreach (var acc in consolidated.Where(r => r.IsAccessory))
                    FileLogger.Log(LOG_PREFIX,
                        $"EQUIP-ACC [{acc.PanelName}] accessory {acc.PartId} của {acc.ParentPartId} = {acc.Quantity}");

                Debug.WriteLine($"{LOG_PREFIX} HarvestStructureBom THÀNH CÔNG. Tìm thấy {consolidated.Count} nhóm.");
                return consolidated;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI HarvestStructureBom: {ex.Message}");
                throw;
            }
        }

        private void ExtractStructureItemsRecursive(Transaction tr, BlockTableRecord btr, double currentScale, string panelName, List<CatalogItem> catalog, List<BomHarvestRecord> results, int multiplier = 1)
        {
            var geoRules = catalog.Where(FittingGeometryRules.IsGeometryRule).ToList();
            var layerTable = (LayerTable)tr.GetObject(HostApplicationServices.WorkingDatabase.LayerTableId, OpenMode.ForRead);

            foreach (ObjectId id in btr)
            {
                Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) continue;

                if (ent is BlockReference blkRef)
                {
                    if (blkRef.Layer == "Mechanical-AM_7") continue; 

                    string blkName = FittingBlockUtility.GetEffectiveName(tr, blkRef);

                    // Opt-in: chỉ đếm khi BOM_TYPE khớp ĐÚNG EQUIPMENT/PANEL — không còn dựa vào
                    // tên block chứa "CAS-" (naming convention dễ vỡ). Loại hẳn rủi ro double-count
                    // (1 block để trống BOM_TYPE mà vừa lồng trong Panel vừa nằm trong khung A1)
                    // và sửa luôn lỗ hổng ngược: block gắn đúng BOM_TYPE nhưng tên không có "CAS-"
                    // trước đây bị loại khỏi CẢ 2 BOM.
                    // Attribute trên instance là nguồn chính, trống thì lấy BomType đã chọn ở Fitting Table
                    // (xem ResolveEffectiveBomType — block add từ CAD chưa có AttributeReference trên instance).
                    string bomType = ResolveEffectiveBomType(tr, blkRef, blkName, catalog);
                    if (bomType == "EQUIPMENT" || bomType == "PANEL")
                    {
                        string vaultName = CleanVaultName(blkName);
                        // Match theo BlockName (= File Name/CAS). KHÔNG fallback PartNumber vì PartNumber =
                        // Part ID (khác CAS) — so PartNumber với CAS là sai thuật ngữ (đã gỡ).
                        var mainCatItem =
                            catalog.FirstOrDefault(c => c.BlockName != null && c.BlockName.Split(';').Contains(blkName, StringComparer.OrdinalIgnoreCase));

                        // C: dùng catalog PartNumber làm nguồn truth; fallback về vaultName nếu chưa có trong catalog
                        string effectivePartId = mainCatItem?.PartNumber ?? vaultName;

                        // Nhân số lượng theo array thực (MInsert = Columns×Rows) × multiplier kế thừa từ
                        // container/panel array bên ngoài; block thường = 1.
                        int instanceCount = GetInstanceCount(blkRef) * multiplier;

                        // VaultName = CAS (tên file/block), KHÔNG phải Part ID — trước đây gán
                        // effectivePartId nên cột "Vault name" bên Equipment BOM hiện toàn Part ID.
                        // Hull vốn đã đúng (dùng vaultName), giờ 2 luồng thống nhất.
                        results.Add(new BomHarvestRecord {
                            PanelName = panelName, VaultName = vaultName, ParentBlockName = blkName,
                            Quantity = instanceCount, UoM = mainCatItem?.UoM ?? "pcs", PartId = effectivePartId,
                            Description = mainCatItem != null && !string.IsNullOrEmpty(mainCatItem.Description) ? mainCatItem.Description : "Harvested from CAD",
                            XClass = mainCatItem?.Title ?? "", ProjectPosNum = mainCatItem?.ProjectPosNum ?? "",
                            IsAccessory = false, ParentPartId = "",
                            InstanceHandles = new List<long> { blkRef.ObjectId.Handle.Value }
                        });

                        if (mainCatItem != null && mainCatItem.Accessories != null)
                        {
                            foreach (var acc in mainCatItem.Accessories)
                            {
                                var accCatItem = catalog.FirstOrDefault(c => c.PartNumber == acc.PartId);
                                results.Add(new BomHarvestRecord {
                                    PanelName = panelName, VaultName = acc.PartId, ParentBlockName = blkName,
                                    Quantity = acc.Quantity * instanceCount, UoM = accCatItem?.UoM ?? "pcs", PartId = acc.PartId,
                                    Description = accCatItem != null && !string.IsNullOrEmpty(accCatItem.Description) ? accCatItem.Description : "Accessory",
                                    XClass = accCatItem?.Title ?? "Accessory", ProjectPosNum = accCatItem?.ProjectPosNum ?? "",
                                    IsAccessory = true, ParentPartId = effectivePartId,
                                    InstanceHandles = new List<long> { blkRef.ObjectId.Handle.Value }
                                });

                            }
                        }
                    }

                    if (!blkRef.IsDynamicBlock)
                    {
                        double nextScale = Math.Abs(blkRef.ScaleFactors.X) * currentScale;
                        BlockTableRecord nestedBtr = tr.GetObject(blkRef.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                        // Con thừa hưởng array của block hiện tại: multiplier × count(blkRef).
                        ExtractStructureItemsRecursive(tr, nestedBtr, nextScale, panelName, catalog, results, multiplier * GetInstanceCount(blkRef));
                    }
                }
                else if (geoRules.Count > 0 && FittingGeometryRules.IsCountableGeometry(ent))
                {
                    string entType = ent.GetType().Name;
                    string entLayer = ent.Layer;
                    string entColor = ResolveTriggerColor(tr, layerTable, ent);

                    foreach (var rule in geoRules)
                    {
                        if (FittingGeometryRules.Matches(rule, entType, entLayer, entColor))
                        {
                            double qty = 1.0;
                            if (rule.UoM == "m")
                            {
                                if (ent is Polyline pl) qty = (pl.Length * currentScale) / 1000.0;
                                else if (ent is Line ln) qty = (ln.Length * currentScale) / 1000.0;
                                else if (ent is Arc arc) qty = (arc.Length * currentScale) / 1000.0;
                            }

                            // Part ID có thể còn trống (user chưa nhập tay) → hiện tạm tên định danh của item.
                            string displayName = !string.IsNullOrEmpty(rule.PartNumber) ? rule.PartNumber : rule.BlockName;

                            results.Add(new BomHarvestRecord {
                                PanelName = panelName, VaultName = displayName, ParentBlockName = "Non-Block Item",
                                Quantity = (int)Math.Ceiling(qty) * multiplier, UoM = rule.UoM, PartId = rule.PartNumber ?? "",
                                Description = !string.IsNullOrEmpty(rule.Description) ? rule.Description : "Virtual Item",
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
}