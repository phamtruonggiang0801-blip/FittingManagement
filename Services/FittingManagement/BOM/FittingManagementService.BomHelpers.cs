using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    public partial class FittingManagementService
    {
        // ====================================================================
        // 3. CÁC HÀM HELPER NỘI BỘ DÀNH RIÊNG CHO BOM HARVESTER
        // ====================================================================
        
        private List<BomHarvestRecord> ConsolidateRawResults(List<BomHarvestRecord> rawList)
        {
            return rawList
                .GroupBy(r => new { r.PanelName, r.VaultName, r.ParentBlockName, r.UoM, r.IsAccessory, r.ParentPartId })
                .Select(g => new BomHarvestRecord
                {
                    PanelName = g.Key.PanelName, VaultName = g.Key.VaultName, ParentBlockName = g.Key.ParentBlockName,
                    UoM = g.Key.UoM, PartId = g.First().PartId, Description = g.First().Description,
                    XClass = g.First().XClass, ProjectPosNum = g.First().ProjectPosNum,
                    IsAccessory = g.Key.IsAccessory, ParentPartId = g.Key.ParentPartId,
                    IsPlanView = g.First().IsPlanView, CountPlanViewOnly = g.First().CountPlanViewOnly,
                    Quantity = g.Sum(r => r.Quantity),
                    InstanceHandles = g.SelectMany(r => r.InstanceHandles).ToList()
                }).ToList();
        }

        private string CleanPanelName(string fullName)
        {
            string clean = fullName.Trim();
            if (clean.StartsWith("New ", StringComparison.OrdinalIgnoreCase)) clean = clean.Substring(4).Trim();
            if (clean.StartsWith("T.", StringComparison.OrdinalIgnoreCase)) clean = clean.Substring(2).Trim();
            if (clean.EndsWith("_Assy", StringComparison.OrdinalIgnoreCase)) clean = clean.Substring(0, clean.Length - 5);
            return clean;
        }

        private string CleanVaultName(string fullName)
        {
            var match = Regex.Match(fullName, @"(?i)CAS-\d{7}");
            return match.Success ? match.Value.ToUpper() : fullName;
        }

        private bool IsPointInsideExtents(Point3d pt, Extents3d ext)
        {
            return pt.X >= ext.MinPoint.X && pt.X <= ext.MaxPoint.X && pt.Y >= ext.MinPoint.Y && pt.Y <= ext.MaxPoint.Y;
        }

        private Point3d GetEntityCenter(Entity ent)
        {
            try
            {
                if (ent.Bounds.HasValue)
                {
                    Extents3d ext = ent.Bounds.Value;
                    return new Point3d((ext.MinPoint.X + ext.MaxPoint.X) / 2, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2, 0);
                }
            }
            catch { }
            return Point3d.Origin;
        }

        /// <summary>
        /// Số bản thể THỰC của 1 BlockReference khi đếm BOM:
        ///   - MInsert array (MInsertBlock): Columns × Rows.
        ///   - Block thường: 1.
        /// Lưu ý: array kiểu DYNAMIC BLOCK không tính được ở đây (phải đọc action/parameter state của
        /// dynamic block — ngoài phạm vi); trường hợp đó vẫn đếm = 1.
        /// </summary>
        private static int GetInstanceCount(BlockReference blkRef)
        {
            if (blkRef is MInsertBlock mi)
            {
                int cols = Math.Max(1, (int)mi.Columns);
                int rows = Math.Max(1, (int)mi.Rows);
                return cols * rows;
            }
            return 1;
        }

        /// <summary>
        /// BOM_TYPE hiệu lực của 1 block instance: <b>attribute trên instance là nguồn chính</b>, TRỐNG thì
        /// mới lấy BomType của item tương ứng trong Fitting Table.
        ///
        /// Vì sao cần fallback: "Add from CAD" chỉ ghi attribute vào block DEFINITION
        /// (<c>EmbedBimAttributesInDrawing</c> → <c>UpsertAttributeDefs</c>). AutoCAD KHÔNG tự tạo
        /// AttributeReference cho các INSERT đã có sẵn (đúng lý do lệnh ATTSYNC tồn tại), nên fitting vừa
        /// add xong, đã chọn BOM Type = HULL trên Fitting Table, vẫn bị bước quét loại vì
        /// <c>GetAttributeValue(...,"BOM_TYPE")</c> đọc instance ra rỗng. Fitting Table là lựa chọn tường
        /// minh của user nên phải được tính.
        ///
        /// Không sợ đếm 2 lần: mỗi item chỉ mang 1 BomType, HULL thì chỉ Hull BOM nhận, EQUIPMENT/PANEL thì
        /// chỉ Equipment BOM nhận. Attribute có giá trị vẫn luôn thắng, nên block gắn cứng EQUIPMENT không
        /// bị catalog kéo ngược về HULL.
        /// </summary>
        private string ResolveEffectiveBomType(Transaction tr, BlockReference blk, string blkName, List<CatalogItem> catalog)
        {
            string bomType = GetAttributeValue(tr, blk, "BOM_TYPE");
            if (!string.IsNullOrWhiteSpace(bomType)) return bomType.Trim().ToUpper();

            var catItem = FindCatalogItemByBlockName(catalog, blkName);
            return (catItem?.BomType ?? "").Trim().ToUpper();
        }

        /// <summary>Item trong catalog khớp tên block (BlockName có thể gộp nhiều view, ngăn bằng ';').</summary>
        private CatalogItem FindCatalogItemByBlockName(List<CatalogItem> catalog, string blkName)
        {
            if (catalog == null || string.IsNullOrEmpty(blkName)) return null;
            return catalog.FirstOrDefault(c => c.BlockName != null
                && c.BlockName.Split(';').Contains(blkName, StringComparer.OrdinalIgnoreCase));
        }

        private string GetAttributeValue(Transaction tr, BlockReference blk, string tag)
        {
            if (blk.AttributeCollection != null)
            {
                foreach (ObjectId attId in blk.AttributeCollection)
                {
                    AttributeReference att = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                    if (att != null && att.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase)) return att.TextString;
                }
            }
            return "";
        }
    }
}