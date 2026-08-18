using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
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
        /// <summary>Tra số balloon từ database — xem <see cref="FittingBalloonResolver"/>.</summary>
        private readonly FittingBalloonResolver _balloonResolver = new FittingBalloonResolver();

        /// <summary>
        /// Bật <see cref="FittingRecord.IsLabeled"/> cho MỌI view block của fitting.
        ///
        /// Ghi cho tất cả view chứ không chỉ view vừa gắn: cờ mang nghĩa "fitting này đã có ballou"
        /// nên phải nhất quán, nếu không quét view khác lại thấy cờ tắt và gắn thêm balloon thứ hai.
        /// </summary>
        private static void MarkFittingLabeled(Transaction tr, Database db, string fittingGuid)
        {
            if (string.IsNullOrEmpty(fittingGuid)) return;

            try
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);

                foreach (FittingRecord rec in FittingCatalogStore.ReadAll(tr, db)
                    .Where(r => string.Equals(r.FittingGuid, fittingGuid, StringComparison.OrdinalIgnoreCase)))
                {
                    if (rec.IsLabeled) continue;
                    rec.IsLabeled = true;

                    BlockTableRecord btr = !string.IsNullOrEmpty(rec.BlockName) && bt.Has(rec.BlockName)
                        ? tr.GetObject(bt[rec.BlockName], OpenMode.ForWrite) as BlockTableRecord
                        : null;

                    FittingCatalogStore.Save(tr, db, btr, rec);
                }
            }
            catch (Exception ex)
            {
                // Balloon đã vẽ xong; cờ chỉ phục vụ lần quét sau nên hỏng thì log rồi đi tiếp.
                Debug.WriteLine($"[MarkFittingLabeled] LỖI (bỏ qua): {ex.Message}");
            }
        }

        // ====================================================================
        // 2. INTERACTIVE BALLOON (Click cắm bóng thủ công)
        // ====================================================================
        public void InteractivePlaceBalloon()
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu InteractivePlaceBalloon...");
            try
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                Database db = doc.Database;
                Editor ed = doc.Editor;

                // Method này gọi từ Palette button (WPF context) — KHÔNG có auto-lock như [CommandMethod].
                // Phải LockDocument trước khi mở transaction ghi, nếu không sẽ throw eLockViolation
                // tại dòng OpenMode.ForWrite ở BlockTableRecord btrSpace.
                using (DocumentLock docLock = doc.LockDocument())
                {
                while (true)
                {
                    PromptNestedEntityOptions pneo = new PromptNestedEntityOptions("\nSelect Fitting to balloon (or press ESC to exit): ");
                    PromptNestedEntityResult pner = ed.GetNestedEntity(pneo);

                    if (pner.Status != PromptStatus.OK) break;

                    Point3d arrowHeadPoint = pner.PickedPoint;
                    ObjectId[] containers = pner.GetContainers();

                    if (containers == null || containers.Length == 0)
                    {
                        ed.WriteMessage("\nSelected entity is not inside a Block! Try again.");
                        continue;
                    }

                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        // Số balloon tra từ DATABASE theo (fitting, panel/detail) — KHÔNG đọc attribute
                        // nữa (user chốt 2026-08-14M: one source of truth là database). Block fitting
                        // dùng lại qua nhiều dự án nên attribute không thể mang Position của dự án này.
                        BalloonResolveResult resolved = _balloonResolver.Resolve(
                            tr, db, db.Filename, containers, FittingDetailRegistry.GetSelectedContainer());

                        if (resolved.Status != BalloonResolveStatus.Ok)
                        {
                            ed.WriteMessage("\n" + resolved.Message);
                            continue;
                        }

                        string rawPosNumber = resolved.Position;

                        PromptPointOptions ppo = new PromptPointOptions($"\nPlace balloon for Pos [{rawPosNumber}] (or press ESC to exit): ");
                        ppo.UseBasePoint = true;
                        ppo.BasePoint = arrowHeadPoint; 

                        PromptPointResult ppr = ed.GetPoint(ppo);
                        if (ppr.Status != PromptStatus.OK) break;

                        Point3d balloonPoint = ppr.Value;

                        // Lấy scale từ A1 BlockReference chứa arrowHeadPoint (ScaleFactors.X).
                        // Không tìm thấy A1 → fallback 25.0 (giữ behavior cũ).
                        double mleaderScale = ComputeA1Scale(tr, db, arrowHeadPoint) ?? 25.0;

                        BlockTableRecord btrSpace = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                        DrawMagneticMLeader(tr, btrSpace, db, arrowHeadPoint, balloonPoint, rawPosNumber, mleaderScale,
                            new BalloonTag
                            {
                                FittingGuid = resolved.FittingGuid,
                                Container = resolved.ContainerName,
                                ContainerKind = resolved.ContainerKind,
                                Position = rawPosNumber,
                                CreatedDate = DateTime.Now.ToString("o", CultureInfo.InvariantCulture)
                            });

                        // Bật cờ đã-gắn-balloon cho fitting. Chỉ cần MỘT view được gắn là cả fitting
                        // coi như xong, các lần quét sau bỏ qua (user chốt 2026-08-14N).
                        MarkFittingLabeled(tr, db, resolved.FittingGuid);

                        ed.WriteMessage($"\n{resolved.Message}");
                        tr.Commit();
                    }
                }
                }
                Debug.WriteLine($"{LOG_PREFIX} Thoát InteractivePlaceBalloon an toàn.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI InteractivePlaceBalloon: {ex.Message}");
                throw;
            }
        }
    }
}