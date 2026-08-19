using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    public partial class FittingManagementService
    {
        private class DiscoveredFitting
        {
            public string PosNum { get; set; }
            public Point3d ArrowPoint { get; set; }

            /// <summary>
            /// Block TOP-LEVEL (panel/cụm) mà user đã chọn, chứa fitting này. Balloon bám theo bbox của
            /// khối này chứ không phải bbox của cả selection — chọn nhiều panel mà lấy biên chung thì
            /// balloon của panel bên trái bị đẩy sang tận rìa panel bên phải.
            /// </summary>
            public ObjectId OwnerId { get; set; }

            /// <summary>Tên block của hình chiếu — dùng để phân biệt "nhiều hình chiếu KHÁC nhau của cùng
            /// 1 fitting" với "cùng 1 hình chiếu lặp lại nhiều lần" (2 trường hợp đánh balloon khác nhau).</summary>
            public string ViewName { get; set; }
        }

        // ====================================================================
        // HELPER FUNCTIONS (Nội bộ của Balloon Engine)
        // ====================================================================
        private void DiscoverFittings(Transaction tr, BlockReference blk, Matrix3d currentTransform, HashSet<string> balloonedPos, List<DiscoveredFitting> foundFittings, ObjectId ownerId = default(ObjectId))
        {
            string posNum = "";
            bool foundPos = false;
            
            if (blk.AttributeCollection != null)
            {
                foreach (ObjectId attId in blk.AttributeCollection)
                {
                    AttributeReference attRef = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                    if (attRef != null && attRef.Tag.Equals("POS_NUM", StringComparison.OrdinalIgnoreCase))
                    {
                        posNum = attRef.TextString;
                        foundPos = true;
                        break;
                    }
                }
            }

            // Gom MỌI instance, KHÔNG loại theo POS_NUM ở đây nữa: 1 fitting xuất hiện nhiều lần trong cùng
            // khung phải được đánh balloon từng cái (xem FilterByViewRule) — lọc sớm ở đây thì mỗi POS chỉ
            // còn đúng 1 balloon cho cả bản vẽ.
            if (foundPos && !string.IsNullOrWhiteSpace(posNum))
            {
                // Mũi tên phải chỉ vào GIỮA HÌNH của fitting, không phải điểm chèn: block tạo bằng
                // WBLOCK giữ nguyên toạ độ nét vẽ và để điểm chèn ở tận đâu (cùng lỗi Origin đã gặp ở
                // Insert Fitting Table), nên lấy Origin là leader chỉ trỏ ra chỗ trống.
                Point3d arrowPoint = Point3d.Origin.TransformBy(currentTransform);
                var defBtr = tr.GetObject(blk.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                if (defBtr != null &&
                    TryComputeLayoutExtents(tr, defBtr, out double bMinX, out double bMinY, out double bMaxX, out double bMaxY, out _))
                {
                    // Tâm tính trong hệ toạ độ definition rồi mới đưa về world bằng currentTransform
                    // (currentTransform đã gồm BlockTransform của chính block này).
                    arrowPoint = new Point3d((bMinX + bMaxX) / 2.0, (bMinY + bMaxY) / 2.0, 0).TransformBy(currentTransform);
                }

                foundFittings.Add(new DiscoveredFitting
                {
                    PosNum = posNum,
                    ArrowPoint = arrowPoint,
                    OwnerId = ownerId.IsNull ? blk.ObjectId : ownerId,
                    ViewName = FittingBlockUtility.GetEffectiveName(tr, blk)
                });
                balloonedPos.Add(posNum);
            }

            ObjectId btrId = blk.IsDynamicBlock ? blk.DynamicBlockTableRecord : blk.BlockTableRecord;
            BlockTableRecord btr = tr.GetObject(btrId, OpenMode.ForRead) as BlockTableRecord;
            
            foreach (ObjectId childId in btr)
            {
                BlockReference childBlk = tr.GetObject(childId, OpenMode.ForRead) as BlockReference;
                if (childBlk != null)
                {
                    Matrix3d nextTransform = currentTransform * childBlk.BlockTransform;
                    DiscoverFittings(tr, childBlk, nextTransform, balloonedPos, foundFittings, ownerId.IsNull ? blk.ObjectId : ownerId);
                }
            }
        }

        /// <summary>
        /// Quy tắc đánh balloon theo hình chiếu (user chốt), áp dụng TRONG TỪNG KHUNG A1:
        /// - Cùng 1 fitting mà có NHIỀU HÌNH CHIẾU KHÁC NHAU (fv/sv/tv…) → chỉ đánh 1 balloon;
        /// - Cùng 1 hình chiếu LẶP LẠI nhiều lần → đánh balloon cho TẤT CẢ.
        ///
        /// Cách chọn: trong mỗi (khung, POS_NUM), giữ nhóm hình chiếu có SỐ LẦN XUẤT HIỆN NHIỀU NHẤT và bỏ
        /// các hình chiếu còn lại. Nhờ vậy fitting vẽ 3 lần cùng 1 view ra 3 balloon, còn fitting vẽ 1 lần
        /// mỗi view (fv/sv/tv) chỉ ra 1 — cùng tinh thần với cách đếm Qty của Hull BOM
        /// (<c>ResolveMultiViewQuantity</c>: lấy MAX giữa các view, không cộng).
        /// </summary>
        private List<DiscoveredFitting> FilterByViewRule(Transaction tr, Database db, List<DiscoveredFitting> found, out int dropped)
        {
            dropped = 0;
            var kept = new List<DiscoveredFitting>();

            // Fitting bật "Count BOM Qty from Plan View only" thì balloon cũng CHỈ đánh ở Plan View —
            // đếm và đánh dấu phải nói cùng một chuyện, nếu không BOM ghi 1 mà bản vẽ có 3 bóng.
            List<CatalogItem> catalog;
            try { catalog = GetMasterCatalogItems(); }
            catch { catalog = new List<CatalogItem>(); }

            var planOnlyViews = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var planViewNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in catalog)
            {
                if (string.IsNullOrWhiteSpace(c.BlockName)) continue;
                foreach (var n in c.BlockName.Split(';'))
                {
                    string name = n.Trim();
                    if (name.Length == 0) continue;
                    if (c.CountPlanViewOnly) planOnlyViews.Add(name);
                    if (c.IsPlanView) planViewNames.Add(name);
                }
            }

            var byFrameAndPos = found.GroupBy(f =>
            {
                Extents3d fe;
                string frameKey = TryGetA1Extents(tr, db, f.ArrowPoint, out fe)
                    ? $"{fe.MinPoint.X:F0}|{fe.MinPoint.Y:F0}"
                    : "(no-frame)";
                return frameKey + "" + (f.PosNum ?? "");
            });

            foreach (var group in byFrameAndPos)
            {
                var byView = group.GroupBy(f => f.ViewName ?? "", StringComparer.OrdinalIgnoreCase)
                                  .OrderByDescending(g => g.Count())
                                  .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                                  .ToList();

                // Fitting đặt "Plan View only" → chỉ nhận view được đánh dấu Plan View, bất kể view khác
                // xuất hiện nhiều hơn.
                bool planOnly = group.Any(f => planOnlyViews.Contains(f.ViewName ?? ""));
                if (planOnly)
                {
                    var planViews = byView.Where(g => planViewNames.Contains(g.Key)).ToList();
                    if (planViews.Count > 0)
                    {
                        var planWinner = planViews[0];
                        kept.AddRange(planWinner);
                        dropped += group.Count() - planWinner.Count();
                        FileLogger.Log(LOG_PREFIX,
                            $"BALLOON-VIEW pos='{group.First().PosNum}': Plan View only → chỉ đánh '{planWinner.Key}' " +
                            $"({planWinner.Count()} cái), bỏ {group.Count() - planWinner.Count()} view khác.");
                        continue;
                    }
                }

                var winner = byView[0];
                kept.AddRange(winner);
                dropped += group.Count() - winner.Count();

                if (byView.Count > 1)
                    FileLogger.Log(LOG_PREFIX,
                        $"BALLOON-VIEW pos='{group.First().PosNum}': {byView.Count} hình chiếu khác nhau " +
                        $"({string.Join(", ", byView.Select(g => $"{g.Key}×{g.Count()}"))}) → đánh balloon cho '{winner.Key}' ({winner.Count()} cái).");
            }

            return kept;
        }

        /// <summary>
        /// Khung A1 chứa điểm <paramref name="pt"/>. Dùng để KẸP balloon nằm trong khung — mass-balloon
        /// trước đây đẩy balloon ra biên của cả selection nên chúng chạy ra ngoài khung.
        /// </summary>
        private bool TryGetA1Extents(Transaction tr, Database db, Point3d pt, out Extents3d frameExt)
        {
            frameExt = new Extents3d();
            try
            {
                BlockTableRecord ms = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
                foreach (ObjectId id in ms)
                {
                    if (!id.ObjectClass.IsDerivedFrom(RXObject.GetClass(typeof(BlockReference)))) continue;
                    BlockReference br = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                    if (br == null || !string.Equals(br.Name, "A1", StringComparison.OrdinalIgnoreCase)) continue;

                    Extents3d ext;
                    try { ext = br.GeometricExtents; }
                    catch { continue; }

                    if (pt.X >= ext.MinPoint.X && pt.X <= ext.MaxPoint.X &&
                        pt.Y >= ext.MinPoint.Y && pt.Y <= ext.MaxPoint.Y)
                    {
                        frameExt = ext;
                        return true;
                    }
                }
            }
            catch (System.Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} TryGetA1Extents lỗi: {ex.Message}");
            }
            return false;
        }

        /// <summary>
        /// Block có nằm trong 1 trong các khung A1 đã chọn không — thử 3 mốc, TRÚNG CÁI NÀO CŨNG NHẬN:
        /// <list type="number">
        /// <item>tâm bbox ĐÃ LỌC RÁC (<see cref="TryGetCleanExtents"/>) — đáng tin nhất;</item>
        /// <item>tâm bbox thô;</item>
        /// <item>điểm chèn — miễn nhiễm với geometry rác.</item>
        /// </list>
        /// Chỉ xét tâm bbox thô là hỏng: container trong bản vẽ thật có bbox rác rộng hàng triệu đơn vị
        /// (đo được: tâm Y=953046 trong khi khung A1 chỉ cao 20825) nên bị loại sạch — đúng lỗi
        /// "chọn khung A1 xong không có balloon nào".
        /// Dùng CHUNG cho Mass Auto-Balloon và Scan Equipment để 2 luồng không lệch nhau.
        /// </summary>
        private bool IsBlockInsideFrames(Transaction tr, ObjectId blockRefId, BlockReference blk,
                                         List<Extents3d> frames, out string matchedBy)
        {
            matchedBy = "";

            Extents3d cleanExt;
            if (TryGetCleanExtents(tr, blockRefId, out cleanExt))
            {
                var cleanCenter = new Point3d(
                    (cleanExt.MinPoint.X + cleanExt.MaxPoint.X) / 2,
                    (cleanExt.MinPoint.Y + cleanExt.MaxPoint.Y) / 2, 0);
                if (frames.Any(fr => IsPointInsideExtents(cleanCenter, fr)))
                { matchedBy = "tâm bbox đã lọc rác"; return true; }
            }

            if (blk.Bounds.HasValue && frames.Any(fr => IsPointInsideExtents(GetEntityCenter(blk), fr)))
            { matchedBy = "tâm bbox thô"; return true; }

            if (frames.Any(fr => IsPointInsideExtents(blk.Position, fr)))
            { matchedBy = "điểm chèn"; return true; }

            return false;
        }

        /// <summary>
        /// Bbox WORLD của 1 BlockReference, tính từ nội dung definition đã LỌC ENTITY RÁC
        /// (<see cref="TryComputeLayoutExtents"/>) — khác <c>GeometricExtents</c> ở chỗ không bị 1 điểm
        /// lạc ở xa kéo phình ra hàng triệu đơn vị (đo được: X[-1459590, 2186038] cho 1 panel nằm gọn
        /// trong khung A1 rộng 42865).
        /// </summary>
        private bool TryGetCleanExtents(Transaction tr, ObjectId blockRefId, out Extents3d worldExt)
        {
            worldExt = new Extents3d();
            try
            {
                var br = tr.GetObject(blockRefId, OpenMode.ForRead) as BlockReference;
                if (br == null) return false;

                var btr = tr.GetObject(br.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                if (btr == null) return false;

                if (!TryComputeLayoutExtents(tr, btr, out double minX, out double minY, out double maxX, out double maxY, out _))
                    return false;

                // 4 góc của bbox trong hệ definition → world (BlockTransform có thể xoay/scale).
                var corners = new[]
                {
                    new Point3d(minX, minY, 0).TransformBy(br.BlockTransform),
                    new Point3d(maxX, minY, 0).TransformBy(br.BlockTransform),
                    new Point3d(minX, maxY, 0).TransformBy(br.BlockTransform),
                    new Point3d(maxX, maxY, 0).TransformBy(br.BlockTransform)
                };

                double wMinX = corners[0].X, wMaxX = corners[0].X, wMinY = corners[0].Y, wMaxY = corners[0].Y;
                foreach (var c in corners)
                {
                    if (c.X < wMinX) wMinX = c.X;
                    if (c.X > wMaxX) wMaxX = c.X;
                    if (c.Y < wMinY) wMinY = c.Y;
                    if (c.Y > wMaxY) wMaxY = c.Y;
                }

                worldExt = new Extents3d(new Point3d(wMinX, wMinY, 0), new Point3d(wMaxX, wMaxY, 0));
                return true;
            }
            catch { return false; }
        }

        /// <summary>Bbox của 1 entity; false nếu không đọc được extents.</summary>
        private bool TryGetEntityExtents(Transaction tr, ObjectId id, out Extents3d ext)
        {
            ext = new Extents3d();
            try
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) return false;
                ext = ent.GeometricExtents;
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// Ô đặt balloon đã bị chiếm chưa — so CHỒNG LẤN HÌNH CHỮ NHẬT của vòng tròn, không so khoảng cách
        /// tâm như trước. Khoảng cách tâm chỉ đúng khi mọi balloon cùng cỡ và cỡ đó được biết trước; thực
        /// tế bề rộng hiển thị còn bị `mleader.Scale` nhân vào nên số cũ luôn nhỏ hơn thật → balloon đè nhau.
        /// </summary>
        private bool IsSlotOccupied(Point3d pt, double size, List<(Point3d center, double size)> occupied, double gap)
        {
            foreach (var occ in occupied)
            {
                double needX = (size + occ.size) / 2.0 + gap;
                double needY = needX;
                if (Math.Abs(pt.X - occ.center.X) < needX && Math.Abs(pt.Y - occ.center.Y) < needY) return true;
            }
            return false;
        }

        /// <returns>
        /// Bề rộng THẬT của vòng tròn balloon sau khi vẽ (đơn vị bản vẽ), 0 nếu không đo được.
        /// Cần con số này vì `mleader.Scale` còn nhân vào block content, nên bề rộng hiển thị KHÁC bề rộng
        /// block trong definition — lấy nhầm số là balloon đè lên nhau (bug user báo).
        /// </returns>
        private double DrawMagneticMLeader(Transaction tr, BlockTableRecord btrSpace, Database db, Point3d arrowPt, Point3d balloonPt, string rawPosNum, double scale)
        {
            string[] posNumbers = rawPosNum.Split(new char[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (posNumbers.Length == 0) return 0;

            Vector3d doglegDir = (balloonPt.X > arrowPt.X) ? Vector3d.XAxis : -Vector3d.XAxis;
            double measuredWidth = 0;

            // Bắt buộc dùng Block + Circle theo style chuẩn — tự tạo _TagCircle nếu drawing chưa có.
            ObjectId tagCircleId = EnsureTagCircleBlock(db, tr);

            // Style riêng của balloon — gán TRƯỚC mọi thứ khác: đổi MLeaderStyle sẽ nạp lại toàn bộ thuộc
            // tính từ style, gán sau là xoá sạch những gì vừa set.
            ObjectId balloonStyleId = EnsureBalloonMLeaderStyle(db, tr, tagCircleId);

            using (MLeader mleader = new MLeader())
            {
                mleader.SetDatabaseDefaults();
                mleader.MLeaderStyle = balloonStyleId;

                // Scale theo khung A1 chứa fitting (style để mặc định 25) — bản vẽ có khung tỉ lệ khác thì
                // balloon vẫn đúng cỡ.
                mleader.Scale = scale;

                LayerTable lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                if (lt.Has("Mechanical-AM_5")) mleader.Layer = "Mechanical-AM_5";

                // Mleader entity properties → ByLayer (Color/Linetype/LineWeight kế thừa từ Layer trên).
                mleader.ColorIndex = 256;                       // 256 = ByLayer
                mleader.Linetype = "ByLayer";
                mleader.LineWeight = LineWeight.ByLayer;

                int leaderIndex = mleader.AddLeader();
                int leaderLineIndex = mleader.AddLeaderLine(leaderIndex);
                mleader.AddFirstVertex(leaderLineIndex, arrowPt);
                mleader.AddLastVertex(leaderLineIndex, balloonPt);
                mleader.SetDogleg(leaderIndex, doglegDir);

                // Multileader type / Source block / Attachment / Block color / Block scale ĐỀU lấy từ
                // style MCG_Balloon — không set lại ở đây, để entity không mang override so với style
                // (override chính là thứ khiến balloon cũ mất vòng tròn khi ai đó reset style).
                // Chỉ giữ 2 thứ mang tính TỪNG balloon:
                mleader.ContentType = ContentType.BlockContent;   // bắt buộc đặt trước khi gán nội dung
                mleader.BlockContentId = tagCircleId;
                mleader.BlockPosition = balloonPt;

                btrSpace.AppendEntity(mleader);
                tr.AddNewlyCreatedDBObject(mleader, true);

                SetBlockAttributeInternal(tr, tagCircleId, mleader, posNumbers[0]);

                // ĐO bề rộng vòng tròn thật: extents của MLeader gồm cả đường leader nên không dùng trực
                // tiếp được. Nhưng phía SAU điểm balloon (theo hướng dogleg) chỉ có mỗi block content —
                // leader và landing đều nằm ở phía ngược lại. Lấy phần nhô ra đó × 2 (ConnectExtents đặt
                // content cân giữa điểm balloon).
                try
                {
                    Extents3d ext = mleader.GeometricExtents;
                    double overhang = doglegDir.X > 0
                        ? ext.MaxPoint.X - balloonPt.X
                        : balloonPt.X - ext.MinPoint.X;
                    if (overhang > 0) measuredWidth = overhang * 2.0;
                }
                catch (System.Exception ex)
                {
                    Debug.WriteLine($"{LOG_PREFIX} Không đo được bề rộng balloon: {ex.Message}");
                }
            }

            if (posNumbers.Length > 1)
            {
                // Circle phụ phải CÙNG CỠ balloon chính. Balloon chính vẽ qua MLeader nên bị nhân thêm
                // mleader.Scale; circle phụ là BlockReference thường nên phải tự nhân lại đúng bằng tỉ lệ
                // ĐO ĐƯỢC (measuredWidth / bề rộng block), thay vì đoán 1 hay đoán scale.
                double blockW = MeasureTagCircleWidth(tr, tagCircleId);
                double stackedScale = (measuredWidth > 0 && blockW > 0.01) ? measuredWidth / blockW : 1.0;
                double circleSpacing = (measuredWidth > 0 ? measuredWidth : blockW) * 1.15;
                LayerTable lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                bool hasMechLayer = lt.Has("Mechanical-AM_5");

                for (int i = 1; i < posNumbers.Length; i++)
                {
                    Point3d nextPt = balloonPt + doglegDir * (circleSpacing * i);
                    using (BlockReference stackedBlk = new BlockReference(nextPt, tagCircleId))
                    {
                        stackedBlk.ScaleFactors = new Scale3d(stackedScale);
                        if (hasMechLayer) stackedBlk.Layer = "Mechanical-AM_5";

                        // Màu ByBlock (0) cho khớp BlockColor của balloon chính; Linetype/LineWeight vẫn ByLayer.
                        stackedBlk.ColorIndex = 0;
                        stackedBlk.Linetype = "ByLayer";
                        stackedBlk.LineWeight = LineWeight.ByLayer;

                        btrSpace.AppendEntity(stackedBlk);
                        tr.AddNewlyCreatedDBObject(stackedBlk, true);

                        InjectAttributeToBlockInternal(tr, stackedBlk, posNumbers[i]);
                    }
                }

                // Balloon nhiều Pos Num chiếm chỗ rộng hơn: cả cụm circle mới là vùng cần né.
                measuredWidth += circleSpacing * (posNumbers.Length - 1);
            }

            return measuredWidth;
        }

        /// <summary>
        /// Trả về ObjectId của block <c>_TagCircle</c>. Tạo nếu chưa có (Circle radius=1 + AttributeDefinition
        /// tag <c>TAGNUMBER</c> height=1 căn giữa). Sau đó normalize entities BÊN TRONG block về
        /// Layer="0" + Color ByLayer (self-heal cho block tạo ở session cũ chưa có ByLayer).
        /// </summary>
        /// <summary>
        /// Bề rộng thật của block _TagCircle (đơn vị bản vẽ), dùng để giãn các circle phụ khi 1 balloon
        /// mang nhiều Pos Num. Đo không được thì trả 14 — cỡ cũ, đủ dùng cho block bán kính 1 tool tự tạo.
        /// </summary>
        private double MeasureTagCircleWidth(Transaction tr, ObjectId tagCircleId)
        {
            try
            {
                var btr = tr.GetObject(tagCircleId, OpenMode.ForRead) as BlockTableRecord;
                if (btr == null) return 14.0;

                double minX = double.MaxValue, maxX = double.MinValue;
                foreach (ObjectId id in btr)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent == null || ent is AttributeDefinition) continue;
                    try
                    {
                        Extents3d ext = ent.GeometricExtents;
                        if (ext.MinPoint.X < minX) minX = ext.MinPoint.X;
                        if (ext.MaxPoint.X > maxX) maxX = ext.MaxPoint.X;
                    }
                    catch { }
                }

                double width = maxX - minX;
                return width > 0.01 ? width : 14.0;
            }
            catch (System.Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} MeasureTagCircleWidth lỗi (dùng mặc định 14): {ex.Message}");
                return 14.0;
            }
        }

        /// <summary>Tên MLeader Style riêng của balloon — mọi thông số chốt với user nằm ở đây.</summary>
        private const string BALLOON_MLEADER_STYLE = "MCG_Balloon";

        /// <summary>Tên file mẫu chứa block <c>_Circle</c> chuẩn công ty.</summary>
        private const string BALLOON_TEMPLATE_FILE = "MCG_BalloonTemplate.dwg";

        /// <summary>
        /// Đường dẫn file mẫu, xét theo thứ tự — cái nào có trước thì dùng:
        /// 1. <c>%APPDATA%\MCG_FittingManagement\MCG_BalloonTemplate.dwg</c> — đổi được KHÔNG cần build lại,
        ///    tiện khi mỗi máy/mỗi dự án cần bản mẫu riêng;
        /// 2. <c>&lt;thư mục chứa DLL&gt;\MCG_BalloonTemplate.dwg</c> — deploy kèm plugin;
        /// 3. <c>C:\CustomTools\Autocad\MCG_BalloonTemplate.dwg</c> — thư mục cài chuẩn của team.
        /// </summary>
        private static string ResolveBalloonTemplatePath()
        {
            var candidates = new List<string>
            {
                System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "MCG_FittingManagement", BALLOON_TEMPLATE_FILE),
                System.IO.Path.Combine(
                    System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) ?? "",
                    BALLOON_TEMPLATE_FILE),
                System.IO.Path.Combine(@"C:\CustomTools\Autocad", BALLOON_TEMPLATE_FILE)
            };

            foreach (var p in candidates)
            {
                try { if (!string.IsNullOrEmpty(p) && System.IO.File.Exists(p)) return p; }
                catch { }
            }
            return null;
        }

        /// <summary>
        /// Kéo block <c>_Circle</c> từ file mẫu chuẩn vào bản vẽ hiện tại. Trả về ObjectId, hoặc Null nếu
        /// không có file mẫu / file mẫu không chứa block đó.
        ///
        /// Dùng <c>WblockCloneObjects</c> chứ KHÔNG dùng <c>db.Insert(file)</c>: Insert kéo theo TOÀN BỘ
        /// symbol table của file mẫu — chính là thứ đã gây đống "Duplicate definition of block ... ignored"
        /// và làm phình bản vẽ ở phần Fitting Table. Ở đây chỉ cần đúng 1 block.
        /// </summary>
        private ObjectId TryImportCircleFromTemplate(Database db, Transaction tr)
        {
            string path = ResolveBalloonTemplatePath();
            if (path == null)
            {
                Debug.WriteLine($"{LOG_PREFIX} Không tìm thấy file mẫu balloon ({BALLOON_TEMPLATE_FILE}) ở 3 vị trí quy ước.");
                return ObjectId.Null;
            }

            try
            {
                using (var sideDb = new Database(false, true))
                {
                    sideDb.ReadDwgFile(path, System.IO.FileShare.Read, allowCPConversion: true, password: null);

                    var toClone = new ObjectIdCollection();
                    using (var sideTr = sideDb.TransactionManager.StartTransaction())
                    {
                        var sideBt = (BlockTable)sideTr.GetObject(sideDb.BlockTableId, OpenMode.ForRead);
                        if (!sideBt.Has("_Circle"))
                        {
                            FileLogger.Log(LOG_PREFIX, $"BALLOON: file mẫu '{path}' KHÔNG chứa block '_Circle'.");
                            sideTr.Commit();
                            return ObjectId.Null;
                        }
                        toClone.Add(sideBt["_Circle"]);
                        sideTr.Commit();
                    }

                    var map = new IdMapping();
                    db.WblockCloneObjects(toClone, db.BlockTableId, map, DuplicateRecordCloning.Replace, false);
                }

                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                if (bt.Has("_Circle"))
                {
                    FileLogger.Log(LOG_PREFIX, $"BALLOON: đã nạp block '_Circle' từ file mẫu '{path}'.");
                    return bt["_Circle"];
                }
            }
            catch (System.Exception ex)
            {
                FileLogger.Log(LOG_PREFIX, $"BALLOON: nạp '_Circle' từ file mẫu '{path}' LỖI: {ex.Message}");
            }
            return ObjectId.Null;
        }

        /// <summary>
        /// Tạo (hoặc cập nhật) MLeader Style <c>MCG_Balloon</c> theo đúng bảng thông số user chốt, trả về
        /// ObjectId để gán cho từng balloon.
        ///
        /// Vì sao phải có style riêng: trước đây tool chỉ ghi đè Ở MỨC ENTITY nên MLeaderStyle của bản vẽ
        /// vẫn là Content = MText — MLeader user tự vẽ ra một kiểu, balloon của tool một kiểu, và chỉ cần
        /// ai đó gán lại style cho balloon là mất hết override (vòng tròn biến thành text).
        /// </summary>
        private ObjectId EnsureBalloonMLeaderStyle(Database db, Transaction tr, ObjectId blockId)
        {
            var dict = (DBDictionary)tr.GetObject(db.MLeaderStyleDictionaryId, OpenMode.ForRead);

            bool isNew = !dict.Contains(BALLOON_MLEADER_STYLE);
            MLeaderStyle style = isNew
                ? new MLeaderStyle()
                : (MLeaderStyle)tr.GetObject(dict.GetAt(BALLOON_MLEADER_STYLE), OpenMode.ForWrite);

            var byBlock = Color.FromColorIndex(ColorMethod.ByBlock, 0);
            ObjectId byBlockLinetype = SymbolUtilityServices.GetLinetypeByBlockId(db);

            // ---- Leader Format ----
            style.LeaderLineType = LeaderType.StraightLeader;   // Type: Straight
            style.LeaderLineColor = byBlock;                    // Color: ByBlock
            style.LeaderLineTypeId = byBlockLinetype;           // Linetype: ByBlock
            style.LeaderLineWeight = LineWeight.ByBlock;        // Lineweight: ByBlock
            style.ArrowSymbolId = ObjectId.Null;                // Symbol: Closed filled (mặc định)
            style.ArrowSize = 3.0;                              // Size: 3
            style.BreakSize = 0.125;                            // Leader break size

            // ---- Leader Structure ----
            style.MaxLeaderSegmentsPoints = 2;                  // Maximum leader points: 2
            style.EnableLanding = true;                         // Automatically include landing
            style.EnableDogleg = true;                          // Set landing distance
            style.DoglegLength = 0.36;
            style.Annotative = AnnotativeStates.False;
            style.Scale = 25.0;                                 // Specify scale: 25

            // ---- Content ----
            style.ContentType = ContentType.BlockContent;       // Multileader type: Block
            style.BlockId = blockId;                            // Source block: Circle
            style.BlockConnectionType = BlockConnectionType.ConnectExtents;  // Attachment: Center Extents
            style.BlockColor = byBlock;                         // Color: ByBlock
            style.BlockScale = new Scale3d(1.0);                // Scale: 1

            ObjectId styleId;
            if (isNew)
            {
                styleId = style.PostMLeaderStyleToDb(db, BALLOON_MLEADER_STYLE);
                tr.AddNewlyCreatedDBObject(style, true);
                Debug.WriteLine($"{LOG_PREFIX} Đã tạo MLeader Style '{BALLOON_MLEADER_STYLE}'.");
            }
            else
            {
                styleId = style.ObjectId;
            }
            return styleId;
        }

        /// <summary>
        /// Block dùng làm nội dung balloon. Ưu tiên **`_Circle`** — block Circle dựng sẵn của AutoCAD cho
        /// MLeader block content (chốt với user: Source block = Circle); bản vẽ nào cũng nhận ra nó và
        /// MLeaderStyle chuẩn cũng trỏ vào đúng block này.
        /// Không có `_Circle` thì dùng `_TagCircle` (tên cũ, giữ để bản vẽ đã đánh balloon trước đây không
        /// sinh ra 2 loại vòng tròn khác nhau); vẫn không có nữa mới tự tạo.
        /// </summary>
        private ObjectId EnsureTagCircleBlock(Database db, Transaction tr)
        {
            BlockTable bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);

            if (bt.Has("_Circle")) return bt["_Circle"];

            // Bản vẽ chưa có → kéo từ file mẫu chuẩn công ty trước khi nghĩ tới chuyện tự vẽ.
            ObjectId fromTemplate = TryImportCircleFromTemplate(db, tr);
            if (!fromTemplate.IsNull) return fromTemplate;

            ObjectId btrId;
            if (bt.Has("_TagCircle"))
            {
                btrId = bt["_TagCircle"];
            }
            else
            {
                bt.UpgradeOpen();
                using (BlockTableRecord newBtr = new BlockTableRecord())
                {
                    newBtr.Name = "_Circle";   // tên block chuẩn của AutoCAD cho MLeader block content
                    newBtr.Origin = Point3d.Origin;
                    newBtr.BlockScaling = BlockScaling.Uniform;

                    btrId = bt.Add(newBtr);
                    tr.AddNewlyCreatedDBObject(newBtr, true);

                    // Vẽ theo ĐÚNG thông số chuẩn công ty (Attribute.txt): circle R4 (Ø8) + attribute
                    // TAGNUMBER cao 3, justify Center. Gốc block = TÂM circle nên Attachment
                    // "Center Extents" của MLeader rơi đúng tâm vòng tròn.
                    using (Circle circle = new Circle(Point3d.Origin, Vector3d.ZAxis, 4.0))
                    {
                        circle.SetDatabaseDefaults();
                        circle.Layer = "0";
                        circle.ColorIndex = 256;                 // ByLayer
                        circle.Linetype = "ByLayer";
                        circle.LinetypeScale = 1.0;
                        circle.LineWeight = LineWeight.ByLayer;
                        circle.Transparency = new Transparency(TransparencyMethod.ByBlock);
                        newBtr.AppendEntity(circle);
                        tr.AddNewlyCreatedDBObject(circle, true);
                    }

                    using (AttributeDefinition attDef = new AttributeDefinition())
                    {
                        attDef.SetDatabaseDefaults();
                        attDef.Tag = "TAGNUMBER";
                        attDef.Prompt = "Enter tag number";
                        attDef.TextString = "TAGNUMBER";
                        attDef.Height = 3.0;

                        // Justify = Center: điểm canh là ĐIỂM GIỮA ĐƯỜNG CHÂN chữ, nên phải hạ xuống
                        // height/2 = 1.5 mới cân giữa vòng tròn (khớp số đo trong Attribute.txt:
                        // tâm circle Y=83758.567 vs text alignment Y=83757.067).
                        attDef.Justify = AttachmentPoint.BaseCenter;
                        attDef.AlignmentPoint = new Point3d(0, -1.5, 0);
                        attDef.Position = new Point3d(0, -1.5, 0);

                        attDef.Layer = "0";
                        attDef.ColorIndex = 2;                   // Yellow
                        attDef.Linetype = "ByLayer";
                        attDef.LinetypeScale = 1.0;
                        attDef.LineWeight = LineWeight.ByLayer;
                        attDef.Transparency = new Transparency(TransparencyMethod.ByBlock);
                        attDef.WidthFactor = 1.0;
                        attDef.Oblique = 0.0;
                        attDef.Rotation = 0.0;
                        attDef.Annotative = AnnotativeStates.False;
                        attDef.Invisible = false;
                        attDef.Constant = false;
                        attDef.Verifiable = false;
                        attDef.Preset = false;
                        attDef.LockPositionInBlock = false;

                        newBtr.AppendEntity(attDef);
                        tr.AddNewlyCreatedDBObject(attDef, true);
                    }
                    Debug.WriteLine($"{LOG_PREFIX} Đã tự tạo block _Circle theo chuẩn (R4 + TAGNUMBER cao 3).");
                }
            }

            // Normalize entities trong block — Layer="0" + Linetype/LineWeight ByLayer.
            // Color: text/MText → vàng (ColorIndex=2); Circle và entity khác → ByLayer.
            // Áp dụng cho cả block mới tạo và block cũ đã tồn tại (self-heal session cũ).
            BlockTableRecord btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            foreach (ObjectId entId in btr)
            {
                Entity ent = tr.GetObject(entId, OpenMode.ForWrite) as Entity;
                if (ent == null) continue;
                try
                {
                    ent.Layer = "0";
                    ent.Linetype = "ByLayer";
                    ent.LineWeight = LineWeight.ByLayer;

                    // Text-like entities → màu vàng. Khác → ByLayer.
                    bool isTextLike = ent is AttributeDefinition || ent is MText || ent is DBText;
                    ent.ColorIndex = isTextLike ? 2 : 256;
                }
                catch (System.Exception exNorm)
                {
                    Debug.WriteLine($"{LOG_PREFIX} Normalize _TagCircle entity '{ent.GetType().Name}' fail (non-fatal): {exNorm.Message}");
                }
            }

            return btrId;
        }

        /// <summary>
        /// Tìm A1 BlockReference (KeepAsIs name == "A1") trong CurrentSpace có bbox chứa <paramref name="pt"/>,
        /// trả về <c>ScaleFactors.X</c> của nó. Trả null nếu không A1 nào chứa pt — caller dùng fallback.
        /// </summary>
        private double? ComputeA1Scale(Transaction tr, Database db, Point3d pt)
        {
            try
            {
                BlockTableRecord ms = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
                foreach (ObjectId id in ms)
                {
                    if (!id.ObjectClass.IsDerivedFrom(RXObject.GetClass(typeof(BlockReference)))) continue;
                    BlockReference br = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                    if (br == null) continue;

                    // BlockReference.Name resolve về tên gốc của dynamic block — không phải *Uxxx anonymous.
                    string name = br.Name;
                    if (!string.Equals(name, "A1", StringComparison.OrdinalIgnoreCase)) continue;

                    Extents3d ext;
                    try { ext = br.GeometricExtents; }
                    catch { continue; }

                    if (pt.X >= ext.MinPoint.X && pt.X <= ext.MaxPoint.X &&
                        pt.Y >= ext.MinPoint.Y && pt.Y <= ext.MaxPoint.Y)
                    {
                        double s = Math.Abs(br.ScaleFactors.X);
                        Debug.WriteLine($"{LOG_PREFIX} ComputeA1Scale: arrowPt={pt} → A1 '{name}' ScaleX={s:F3}.");
                        return s;
                    }
                }
            }
            catch (System.Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} ComputeA1Scale LỖI (non-fatal): {ex.Message}");
            }
            return null;
        }

        private void SetBlockAttributeInternal(Transaction tr, ObjectId blockId, MLeader leader, string value)
        {
            BlockTableRecord circleBtr = (BlockTableRecord)tr.GetObject(blockId, OpenMode.ForRead);
            ObjectId attDefId = ObjectId.Null;
            foreach (ObjectId id in circleBtr)
            {
                if (id.ObjectClass.IsDerivedFrom(RXObject.GetClass(typeof(AttributeDefinition))))
                {
                    attDefId = id; break;
                }
            }

            if (attDefId != ObjectId.Null)
            {
                AttributeDefinition attDef = (AttributeDefinition)tr.GetObject(attDefId, OpenMode.ForRead);
                AttributeReference attRef = new AttributeReference();
                attRef.SetAttributeFromBlock(attDef, Matrix3d.Identity); 
                attRef.TextString = value;
                leader.SetBlockAttribute(attDefId, attRef);
            }
        }

        private void InjectAttributeToBlockInternal(Transaction tr, BlockReference blkRef, string value)
        {
            BlockTableRecord btr = (BlockTableRecord)tr.GetObject(blkRef.BlockTableRecord, OpenMode.ForRead);
            foreach (ObjectId id in btr)
            {
                if (id.ObjectClass.IsDerivedFrom(RXObject.GetClass(typeof(AttributeDefinition))))
                {
                    AttributeDefinition attDef = (AttributeDefinition)tr.GetObject(id, OpenMode.ForRead);
                    using (AttributeReference attRef = new AttributeReference())
                    {
                        attRef.SetAttributeFromBlock(attDef, blkRef.BlockTransform);
                        attRef.TextString = value;
                        blkRef.AttributeCollection.AppendAttribute(attRef);
                        tr.AddNewlyCreatedDBObject(attRef, true);
                    }
                }
            }
        }
    }
}