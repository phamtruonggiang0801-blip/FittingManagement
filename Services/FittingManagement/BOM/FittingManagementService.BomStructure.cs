using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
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
            Document promptDoc = Application.DocumentManager.MdiActiveDocument;
            Editor promptEd = promptDoc.Editor;

            PromptSelectionOptions pso = new PromptSelectionOptions();
            pso.MessageForAdding = "\nSelect Panel Block References to analyze: ";
            TypedValue[] filter = { new TypedValue((int)DxfCode.Start, "INSERT") };
            PromptSelectionResult psr = promptEd.GetSelection(pso, new SelectionFilter(filter));

            return HarvestStructureBom(psr);
        }

        /// <summary>
        /// Overload nhận sẵn SELECTION đã chọn từ trước — dùng khi caller đã tự hỏi chọn 1 lần cho
        /// mục đích khác (vd tab Export BOM: 1 lần pick vừa để XÁC ĐỊNH chế độ Hull/Panel, vừa LÀ
        /// chính selection dùng để quét luôn, không bắt user pick lại lần 2 — bug đã báo "pick 2
        /// lần mới được"). <see cref="HarvestStructureBom()"/> (không tham số) tự hỏi rồi gọi lại
        /// đúng hàm này, nên hai lối vào luôn cùng một logic xử lý.
        /// </summary>
        public List<BomHarvestRecord> HarvestStructureBom(PromptSelectionResult psr)
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu HarvestStructureBom...");
            List<BomHarvestRecord> rawRecords = new List<BomHarvestRecord>();
            try
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                Database db = doc.Database;
                Editor ed = doc.Editor;

                List<CatalogItem> masterCatalog = GetMasterCatalogItems();

                if (psr.Status != PromptStatus.OK) return rawRecords;

                BeginHarvestCache(masterCatalog);
                var swHarvest = Stopwatch.StartNew();

                using (DocumentLock docLock = doc.LockDocument())
                {
                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        foreach (SelectedObject selObj in psr.Value)
                        {
                            BlockReference panelRef = tr.GetObject(selObj.ObjectId, OpenMode.ForRead) as BlockReference;
                            if (panelRef == null) continue;

                            string panelName = CachedName(tr, panelRef);
                            panelName = CleanPanelName(panelName);
                            ed.WriteMessage($"\n>>> PROCESSING PANEL: {panelName}");

                            BlockTableRecord btr = tr.GetObject(panelRef.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                            // Panel được chọn có thể là MInsert array → nhân số lượng cho toàn bộ fitting con.
                            ExtractStructureItemsRecursive(tr, btr, panelRef.ScaleFactors.X, panelName, masterCatalog, rawRecords, GetInstanceCount(panelRef));
                        }
                        tr.Commit();
                    }
                }

                swHarvest.Stop();
                FileLogger.Log(LOG_PREFIX,
                    $"SCAN PANEL xong trong {swHarvest.ElapsedMilliseconds} ms — {rawRecords.Count} record thô.");

                var consolidated = ConsolidateRawResults(rawRecords);
                Debug.WriteLine($"{LOG_PREFIX} HarvestStructureBom THÀNH CÔNG. Tìm thấy {consolidated.Count} nhóm.");
                return consolidated;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI HarvestStructureBom: {ex.Message}");
                throw;
            }
            finally
            {
                EndHarvestCache();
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

                    string blkName = CachedName(tr, blkRef);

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

                        results.Add(new BomHarvestRecord {
                            PanelName = panelName, VaultName = effectivePartId, ParentBlockName = blkName,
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