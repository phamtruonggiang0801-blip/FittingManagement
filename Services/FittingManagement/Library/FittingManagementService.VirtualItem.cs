using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// Chuyên xử lý việc quét chọn các đối tượng hình học (Line, Polyline, Block...)
    /// trên mặt bằng CAD để biến chúng thành Fitting Ảo (Virtual Items).
    /// </summary>
    public partial class FittingManagementService
    {
        /// <summary>
        /// Pick nhiều đối tượng CAD → MỖI block (theo tên) thành 1 CatalogItem RIÊNG (không ghép view).
        /// Thuật ngữ: <b>BlockName = tên block = File Name</b> (chứa CAS-xxxxxxx); <b>PartNumber = Part ID</b>
        /// đọc từ attribute PART_NUMBER trên block (KHÔNG dùng CAS). Cây Category gom Sub Folder theo
        /// PartNumber (Part ID) — các view cùng 1 Part ID tự gom về 1 fitting. Đọc luôn các attribute chuẩn
        /// khác vào field/ExtraProperties. Nếu KHÔNG có block, chỉ có geometry → trả 1 item Linear. Dùng cho
        /// "Add from CAD". List rỗng nếu hủy / không có đối tượng hợp lệ.
        /// </summary>
        public List<CatalogItem> PickFeaturesFromCad()
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu PickFeaturesFromCad (multi)...");
            var items = new List<CatalogItem>();
            try
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                Editor ed = doc.Editor;
                Database db = doc.Database;

                PromptSelectionOptions pso = new PromptSelectionOptions();
                pso.MessageForAdding = "\nSelect objects (Blocks, Lines, Polylines, Circles, Arcs) to define as Fitting(s): ";
                PromptSelectionResult psr = ed.GetSelection(pso);
                if (psr.Status != PromptStatus.OK) return items;

                using (DocumentLock docLock = doc.LockDocument())
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    try
                    {
                        LayerTable lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);

                        // MỖI BLOCK (theo tên) = 1 CatalogItem RIÊNG — KHÔNG ghép nhiều view vào 1 item.
                        // BlockName = tên block (File Name, chứa CAS); PartNumber = Part ID (attribute
                        // PART_NUMBER). Cây Category gom Sub Folder theo PartNumber (Part ID).
                        // Dedup theo tên block (nhiều insert cùng 1 block name → 1 item, vì catalog unique
                        // theo BlockName).
                        var blockNames = new List<string>();                 // distinct, giữ thứ tự chọn
                        var repByName = new Dictionary<string, Entity>(StringComparer.OrdinalIgnoreCase);

                        // Đối tượng KHÔNG phải block: gom theo "chữ ký" = EntityType + Layer + Color —
                        // đúng bộ thuộc tính mà BOM dùng để nhận diện sau này. Chọn 20 đường cùng layer/màu
                        // → 1 item duy nhất; khác layer hoặc khác màu → item riêng.
                        var geoSignatures = new List<string>();             // distinct, giữ thứ tự chọn
                        var geoBySignature = new Dictionary<string, Entity>(StringComparer.OrdinalIgnoreCase);

                        foreach (ObjectId id in psr.Value.GetObjectIds())
                        {
                            Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (ent == null) continue;

                            if (ent is BlockReference blk)
                            {
                                string blkName = FittingBlockUtility.GetEffectiveName(tr, blk);
                                if (!repByName.ContainsKey(blkName))
                                {
                                    repByName[blkName] = blk;
                                    blockNames.Add(blkName);
                                }
                            }
                            else if (FittingGeometryRules.IsCountableGeometry(ent))
                            {
                                string sig = FittingGeometryRules.BuildSignature(
                                    ent.GetType().Name, ent.Layer, ResolveTriggerColor(tr, lt, ent));
                                if (!geoBySignature.ContainsKey(sig))
                                {
                                    geoBySignature[sig] = ent;
                                    geoSignatures.Add(sig);
                                }
                            }
                        }

                        var stdTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                        { "PART_NUMBER", "DESCRIPTION", "MATERIAL", "MASS", "REVISION", "DESIGNER", "TITLE", "BOM_TYPE", "UOM", "POS_NUM" };

                        // 1 CatalogItem cho MỖI block name — ĐỌC attribute có sẵn trên block vào item.
                        foreach (var name in blockNames)
                        {
                            var rep = repByName[name];

                            // Đọc attribute có sẵn trên block instance (block Inventor/legacy đã có 10 tag chuẩn).
                            var attrs = ReadBlockAttributes(tr, rep as BlockReference);

                            var item = new CatalogItem
                            {
                                EntityType = "Block",
                                Source = "CAD-Block",
                                // BlockName = tên block = File Name (chứa CAS). KHÔNG phải Part Number.
                                BlockName = name,
                                // PartNumber = Part ID — đọc từ attribute PART_NUMBER (KHÔNG dùng CAS).
                                PartNumber = attrs.TryGetValue("PART_NUMBER", out var pn) ? pn : "",
                                TriggerLayer = rep.Layer,
                                TriggerColor = ResolveTriggerColor(tr, lt, rep),
                                CreatedDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                                // Map 10 tag chuẩn -> field (rỗng/ mặc định nếu block chưa có).
                                Description = attrs.TryGetValue("DESCRIPTION", out var ds) ? ds : "",
                                Material = attrs.TryGetValue("MATERIAL", out var ma) ? ma : "",
                                Mass = attrs.TryGetValue("MASS", out var mss) && !string.IsNullOrWhiteSpace(mss) ? mss : "0",
                                Revision = attrs.TryGetValue("REVISION", out var rv) ? rv : "",
                                Designer = attrs.TryGetValue("DESIGNER", out var dg) ? dg : "",
                                Title = attrs.TryGetValue("TITLE", out var tl) ? tl : "",
                                BomType = attrs.TryGetValue("BOM_TYPE", out var bt) && !string.IsNullOrWhiteSpace(bt) ? bt : "HULL",
                                UoM = attrs.TryGetValue("UOM", out var uo) && !string.IsNullOrWhiteSpace(uo) ? uo : "pcs",
                                ProjectPosNum = attrs.TryGetValue("POS_NUM", out var ps) ? ps : ""
                            };

                            // Attribute KHÁC (ngoài 10 tag chuẩn) -> ExtraProperties để hiện trên preview/grid.
                            foreach (var kv in attrs)
                                if (!stdTags.Contains(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                                    item.ExtraProperties[kv.Key] = kv.Value;

                            items.Add(item);
                        }

                        // Đối tượng non-Block → 1 item cho MỖI chữ ký, kể cả khi trong lựa chọn có block.
                        // Item loại này chưa có thuộc tính gì (không đọc được attribute) — user nhập tay
                        // qua Edit Properties, y như block chưa có CAS.
                        foreach (var sig in geoSignatures)
                            items.Add(BuildLinearItem(tr, lt, geoBySignature[sig]));

                        tr.Commit();
                        Debug.WriteLine($"{LOG_PREFIX} PickFeaturesFromCad THÀNH CÔNG — {items.Count} fitting.");
                        return items;
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"{LOG_PREFIX} Transaction ABORT (PickFeaturesFromCad): {ex.Message}");
                        throw;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI PickFeaturesFromCad: {ex.Message}");
                throw;
            }
        }

        /// <summary>Đọc toàn bộ AttributeReference (tag → giá trị) trên 1 block instance. Rỗng nếu block
        /// không có attribute.</summary>
        private static Dictionary<string, string> ReadBlockAttributes(Transaction tr, BlockReference blk)
        {
            var attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (blk?.AttributeCollection == null) return attrs;
            foreach (ObjectId attId in blk.AttributeCollection)
            {
                if (tr.GetObject(attId, OpenMode.ForRead) is AttributeReference ar)
                    attrs[ar.Tag] = ar.TextString ?? "";
            }
            return attrs;
        }

        /// <summary>Trả chuỗi mô tả màu trigger của entity (ByLayer index hoặc index trực tiếp).</summary>
        private string ResolveTriggerColor(Transaction tr, LayerTable lt, Entity ent)
        {
            if (ent.Color.IsByLayer)
            {
                if (lt.Has(ent.Layer))
                {
                    var ltr = (LayerTableRecord)tr.GetObject(lt[ent.Layer], OpenMode.ForRead);
                    return $"ByLayer (Index: {ltr.Color.ColorIndex})";
                }
                return "ByLayer";
            }
            return $"Index: {ent.ColorIndex}";
        }

        /// <summary>Dựng 1 CatalogItem dạng Linear (Line/Polyline/Arc...) — dùng khi chọn geometry (không block).</summary>
        private CatalogItem BuildLinearItem(Transaction tr, LayerTable lt, Entity ent)
        {
            string entType = ent.GetType().Name;
            string color = ResolveTriggerColor(tr, lt, ent);

            var item = new CatalogItem
            {
                EntityType = entType,
                Source = "CAD-Linear",
                TriggerLayer = ent.Layer,
                TriggerColor = color,
                // BlockName là KHÓA của catalog — item non-Block không có tên block thật nên sinh định danh
                // theo chữ ký (type/layer/color). Không có tên thì mọi item non-Block sẽ đè lên nhau lúc merge.
                BlockName = FittingGeometryRules.BuildItemName(entType, ent.Layer, color),
                BomType = "HULL",
                Title = "",
                Mass = "0",
                PartNumber = "",
                CreatedDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
            };

            double width = 0;
            if (ent is Polyline pline)
            {
                try { width = pline.ConstantWidth; }
                catch { if (pline.NumberOfVertices > 0) width = pline.GetStartWidthAt(0); }
                item.UoM = "m";
            }
            else if (ent is Polyline2d p2d) { try { width = p2d.DefaultStartWidth; } catch { } item.UoM = "m"; }
            else if (ent is Line || ent is Arc) item.UoM = "m";
            else item.UoM = "pcs";

            if (width > 0) item.Description = $"[Width: {width}] ";
            return item;
        }

        public CatalogItem PickGeometricFeatureFromCad()
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu pick Geometric Feature (Virtual Item)...");
            try
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                Editor ed = doc.Editor;
                Database db = doc.Database;

                PromptSelectionOptions pso = new PromptSelectionOptions();
                pso.MessageForAdding = "\nSelect objects (Blocks, Lines, Polylines, Circles, Arcs) to define as a Fitting: ";
                PromptSelectionResult psr = ed.GetSelection(pso);

                if (psr.Status != PromptStatus.OK)
                {
                    Debug.WriteLine($"{LOG_PREFIX} Lệnh Pick bị hủy.");
                    return null;
                }

                using (DocumentLock docLock = doc.LockDocument())
                {
                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        try
                        {
                            CatalogItem draftItem = new CatalogItem();
                            List<string> collectedBlockNames = new List<string>();
                            Entity firstValidEnt = null;

                            ObjectId[] ids = psr.Value.GetObjectIds();
                            foreach (ObjectId id in ids)
                            {
                                Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                                if (ent == null) continue;

                                bool isValidObject = ent is Line || ent is Polyline || ent is Polyline2d || ent is Polyline3d || ent is Circle || ent is Arc || ent is BlockReference;
                                if (!isValidObject) continue;

                                if (firstValidEnt == null) firstValidEnt = ent;

                                if (ent is BlockReference blk)
                                {
                                    string blkName = FittingBlockUtility.GetEffectiveName(tr, blk);
                                    if (!collectedBlockNames.Contains(blkName)) collectedBlockNames.Add(blkName);
                                }
                            }

                            if (firstValidEnt == null)
                            {
                                throw new Exception("No valid geometric objects selected.");
                            }

                            draftItem.EntityType = collectedBlockNames.Count > 0 ? "Block" : firstValidEnt.GetType().Name;
                            draftItem.TriggerLayer = firstValidEnt.Layer;

                            if (firstValidEnt.Color.IsByLayer)
                            {
                                LayerTable lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                                if (lt.Has(firstValidEnt.Layer))
                                {
                                    LayerTableRecord ltr = (LayerTableRecord)tr.GetObject(lt[firstValidEnt.Layer], OpenMode.ForRead);
                                    draftItem.TriggerColor = $"ByLayer (Index: {ltr.Color.ColorIndex})";
                                }
                            }
                            else
                            {
                                draftItem.TriggerColor = $"Index: {firstValidEnt.ColorIndex}";
                            }

                            double width = 0;
                            if (collectedBlockNames.Count > 0)
                            {
                                // BlockName = tên block (File Name, chứa CAS). PartNumber (Part ID) đọc từ
                                // attribute PART_NUMBER, KHÔNG lấy CAS làm PartNumber.
                                draftItem.BlockName = string.Join(";", collectedBlockNames);
                                draftItem.UoM = "pcs";
                            }
                            else if (firstValidEnt is Polyline pline)
                            {
                                try { width = pline.ConstantWidth; }
                                catch { if (pline.NumberOfVertices > 0) width = pline.GetStartWidthAt(0); }
                                draftItem.UoM = "m";
                            }
                            else if (firstValidEnt is Polyline2d pline2d)
                            {
                                try { width = pline2d.DefaultStartWidth; } catch { }
                                draftItem.UoM = "m";
                            }
                            else if (firstValidEnt is Line || firstValidEnt is Arc) { draftItem.UoM = "m"; }
                            else { draftItem.UoM = "pcs"; }

                            if (width > 0) draftItem.Description = $"[Width: {width}] ";
                            draftItem.BomType = "HULL";
                            draftItem.Source = collectedBlockNames.Count > 0 ? "CAD-Block" : "CAD-Linear";
                            if (string.IsNullOrEmpty(draftItem.PartNumber)) draftItem.PartNumber = "";
                            draftItem.Title = "";
                            draftItem.Mass = "0";
                            draftItem.CreatedDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm");

                            tr.Commit();
                            Debug.WriteLine($"{LOG_PREFIX} Pick Feature THÀNH CÔNG.");
                            return draftItem;
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"{LOG_PREFIX} Transaction ABORT (PickFeature): {ex.Message}");
                            throw;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI PickGeometricFeatureFromCad: {ex.Message}");
                throw;
            }
        }
    }
}