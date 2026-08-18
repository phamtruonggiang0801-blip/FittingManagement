using System;
using System.Collections.Generic;
using System.Diagnostics;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MCG_FittingManagement.Utilities;

namespace MCG_FittingManagement.Services.FittingManagement
{
    public partial class FittingManagementService
    {
        // ====================================================================
        // 1. MASS AUTO-BALLOON (Quét vùng chọn & Cắm bóng hàng loạt)
        // ====================================================================
        public void MassAutoBalloon()
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu MassAutoBalloon...");
            try
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                Database db = doc.Database;
                Editor ed = doc.Editor;

                using (DocumentLock docLock = doc.LockDocument())
                {
                    PromptSelectionOptions pso = new PromptSelectionOptions();
                    pso.MessageForAdding = "\nSelect Equipment or Hull blocks to mass-balloon: ";
                    TypedValue[] filter = { new TypedValue((int)DxfCode.Start, "INSERT") };
                    PromptSelectionResult psr = ed.GetSelection(pso, new SelectionFilter(filter));

                    if (psr.Status != PromptStatus.OK) return;

                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        const double FALLBACK_SCALE = 25.0;
                        List<ObjectId> selectedIds = new List<ObjectId>(psr.Value.GetObjectIds());

                        List<DiscoveredFitting> foundFittings = new List<DiscoveredFitting>();
                        HashSet<string> balloonedPos = new HashSet<string>();

                        foreach (ObjectId id in selectedIds)
                        {
                            BlockReference topBlk = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                            if (topBlk != null)
                            {
                                DiscoverFittings(tr, topBlk, topBlk.BlockTransform, balloonedPos, foundFittings);
                            }
                        }

                        if (foundFittings.Count == 0)
                        {
                            ed.WriteMessage("\nNo valid fittings with POS_NUM found in selection.");
                            return;
                        }

                        // Quy tắc hình chiếu: nhiều view KHÁC nhau của cùng fitting trong 1 khung → 1 balloon;
                        // cùng 1 view lặp lại → balloon từng cái.
                        int droppedByViewRule;
                        int totalInstances = foundFittings.Count;
                        foundFittings = FilterByViewRule(tr, db, foundFittings, out droppedByViewRule);
                        FileLogger.Log(LOG_PREFIX,
                            $"MASS BALLOON: {totalInstances} instance có POS_NUM → giữ {foundFittings.Count}, " +
                            $"bỏ {droppedByViewRule} (hình chiếu khác của cùng fitting trong cùng khung).");

                        var perFittingScale = new Dictionary<DiscoveredFitting, double>();
                        foreach (var f in foundFittings)
                            perFittingScale[f] = ComputeA1Scale(tr, db, f.ArrowPoint) ?? FALLBACK_SCALE;

                        // Khoảng cách bố trí phải theo TỈ LỆ BẢN VẼ, không chỉ theo cỡ balloon: đo được
                        // _TagCircle rộng 8 đơn vị trong bản vẽ có khung A1 rộng 42865 → margin 16 đặt
                        // balloon cách mũi tên đúng 16 đơn vị, tức đè lên chính đối tượng.
                        double circleW = MeasureTagCircleWidth(tr, EnsureTagCircleBlock(db, tr));
                        double maxScale = 0;
                        foreach (var s in perFittingScale.Values) if (s > maxScale) maxScale = s;
                        if (maxScale <= 0) maxScale = FALLBACK_SCALE;

                        double margin = Math.Max(circleW * 2.0, 8.0 * maxScale);

                        // Cỡ balloon THẬT chưa biết trước khi vẽ (mleader.Scale còn nhân vào block content).
                        // Ước lượng ban đầu = circleW * scale, vẽ xong balloon đầu tiên thì lấy SỐ ĐO THẬT
                        // cho các balloon sau — tự đúng dù AutoCAD nhân scale kiểu nào.
                        double balloonSize = Math.Max(circleW * maxScale, circleW);
                        double gap = balloonSize * 0.25;

                        // Gom fitting theo KHUNG A1 chứa nó: balloon của mỗi khung xếp thành cột dọc ngay
                        // bên rìa CỤM FITTING của khung đó. Cụm mũi tên là mốc đáng tin duy nhất — bbox
                        // khối cha thì hay dính entity rác, còn lấy chung cả selection thì balloon của
                        // khung này bị ném sang khung khác.
                        var clusterByFrame = new Dictionary<string, (double minX, double maxX)>();
                        var frameKeyOf = new Dictionary<DiscoveredFitting, string>();
                        foreach (var f in foundFittings)
                        {
                            Extents3d fe;
                            string key = TryGetA1Extents(tr, db, f.ArrowPoint, out fe)
                                ? $"{fe.MinPoint.X:F0}|{fe.MinPoint.Y:F0}"
                                : "(no-frame)";
                            frameKeyOf[f] = key;

                            if (!clusterByFrame.TryGetValue(key, out var span))
                                clusterByFrame[key] = (f.ArrowPoint.X, f.ArrowPoint.X);
                            else
                                clusterByFrame[key] = (Math.Min(span.minX, f.ArrowPoint.X), Math.Max(span.maxX, f.ArrowPoint.X));
                        }

                        var occupiedSlots = new List<(Point3d center, double size)>();
                        BlockTableRecord currentSpace = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);

                        int clampedCount = 0, noFrameCount = 0, logged = 0;
                        const int MAX_DETAIL_LOG = 40;

                        foreach (var f in foundFittings)
                        {
                            Extents3d frameExt;
                            bool hasFrame = TryGetA1Extents(tr, db, f.ArrowPoint, out frameExt);
                            if (!hasFrame) noFrameCount++;

                            // Biên ưu tiên bbox ĐÃ LỌC RÁC của khối cha: cụm mũi tên chỉ là các ĐIỂM nên
                            // balloon đặt ở rìa cụm vẫn đè lên phần hình của panel nằm ngoài cụm đó.
                            var span = clusterByFrame[frameKeyOf[f]];
                            double leftBoundary = span.minX - margin;
                            double rightBoundary = span.maxX + margin;
                            string boundSrc = "cụm mũi tên";

                            Extents3d ownerExt;
                            if (TryGetCleanExtents(tr, f.OwnerId, out ownerExt))
                            {
                                double ownerW = ownerExt.MaxPoint.X - ownerExt.MinPoint.X;
                                double frameW = hasFrame ? frameExt.MaxPoint.X - frameExt.MinPoint.X : 0;
                                // Vẫn kiểm tra lần cuối: lọc rác rồi mà còn rộng hơn khung thì không dùng.
                                if (ownerW > 0 && (frameW <= 0 || ownerW <= frameW))
                                {
                                    leftBoundary = Math.Min(leftBoundary, ownerExt.MinPoint.X - margin);
                                    rightBoundary = Math.Max(rightBoundary, ownerExt.MaxPoint.X + margin);
                                    boundSrc = $"bbox khối cha X[{ownerExt.MinPoint.X:F0},{ownerExt.MaxPoint.X:F0}]";
                                }
                                else boundSrc = $"cụm mũi tên (bbox khối cha rộng {ownerW:F0} > khung {frameW:F0} → bỏ)";
                            }

                            // Kẹp trong khung A1 chứa fitting — balloon không được ra ngoài khung.
                            if (hasFrame)
                            {
                                double innerLeft = frameExt.MinPoint.X + margin;
                                double innerRight = frameExt.MaxPoint.X - margin;
                                if (innerLeft < innerRight)
                                {
                                    if (leftBoundary < innerLeft) { leftBoundary = innerLeft; clampedCount++; }
                                    if (rightBoundary > innerRight) { rightBoundary = innerRight; clampedCount++; }
                                }
                            }

                            if (logged < MAX_DETAIL_LOG)
                            {
                                logged++;
                                string ownerTxt = $"biên theo {boundSrc}";
                                string frameTxt = hasFrame
                                    ? $"khung A1 X[{frameExt.MinPoint.X:F0},{frameExt.MaxPoint.X:F0}] Y[{frameExt.MinPoint.Y:F0},{frameExt.MaxPoint.Y:F0}]"
                                    : "KHÔNG tìm thấy khung A1 chứa mũi tên";
                                FileLogger.Log(LOG_PREFIX,
                                    $"MASS BALLOON pos='{f.PosNum}' mũi tên=({f.ArrowPoint.X:F0},{f.ArrowPoint.Y:F0}) | {ownerTxt} | {frameTxt} " +
                                    $"→ biên trái={leftBoundary:F0} phải={rightBoundary:F0}");
                            }

                            double distLeft = Math.Abs(f.ArrowPoint.X - leftBoundary);
                            double distRight = Math.Abs(rightBoundary - f.ArrowPoint.X);

                            double targetX = (distLeft < distRight) ? leftBoundary : rightBoundary;
                            double targetY = f.ArrowPoint.Y;

                            Point3d candidate = new Point3d(targetX, targetY, 0);

                            double step = balloonSize + gap;
                            int attempt = 1;
                            while (IsSlotOccupied(candidate, balloonSize, occupiedSlots, gap))
                            {
                                double offset = step * ((attempt + 1) / 2);
                                if (attempt % 2 != 0) offset = -offset;
                                candidate = new Point3d(targetX, targetY + offset, 0);
                                attempt++;
                                if (attempt > 200) break;   // chặn vòng lặp vô tận nếu vùng đã kín đặc
                            }

                            double drawnWidth = DrawMagneticMLeader(tr, currentSpace, db, f.ArrowPoint, candidate, f.PosNum, perFittingScale[f]);

                            // Số ĐO THẬT của balloon vừa vẽ → dùng cho các balloon sau (và ghi lại đúng chỗ
                            // nó chiếm, vì balloon nhiều Pos Num rộng hơn balloon 1 số).
                            if (drawnWidth > 0)
                            {
                                occupiedSlots.Add((candidate, drawnWidth));
                                balloonSize = Math.Max(balloonSize, drawnWidth);
                                gap = balloonSize * 0.25;
                            }
                            else occupiedSlots.Add((candidate, balloonSize));

                            if (logged <= MAX_DETAIL_LOG)
                                FileLogger.Log(LOG_PREFIX,
                                    $"MASS BALLOON pos='{f.PosNum}' → ĐẶT tại ({candidate.X:F0},{candidate.Y:F0}), " +
                                    $"cách mũi tên {(candidate.X - f.ArrowPoint.X):F0} theo X | bề rộng balloon ĐO ĐƯỢC = {drawnWidth:F1} " +
                                    $"(ước lượng ban đầu {circleW * maxScale:F1}), lùi {attempt - 1} nấc để né.");
                        }

                        FileLogger.Log(LOG_PREFIX,
                            $"MASS BALLOON: {foundFittings.Count} balloon trong {clusterByFrame.Count} khung | " +
                            $"circle rộng {circleW:F1}, scale {maxScale:F0} → margin {margin:F1}, " +
                            $"cỡ balloon dùng để né {balloonSize:F1} (gap {gap:F1}) | " +
                            $"kẹp vào khung {clampedCount} lần | {noFrameCount} balloon KHÔNG tìm thấy khung A1.");

                        tr.Commit();
                        ed.WriteMessage($"\nMass Ballooning complete! Placed {foundFittings.Count} smart balloon clusters.");
                        Debug.WriteLine($"{LOG_PREFIX} MassAutoBalloon THÀNH CÔNG.");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI MassAutoBalloon: {ex.Message}");
                throw;
            }
        }
    }
}