using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Vẽ preview cho 1 block bằng cách ĐỌC HÌNH HỌC trong file .dwg rồi render ra bitmap.
    ///
    /// Vì sao không dùng thumbnail nhúng sẵn (<see cref="DwgThumbnailExtractor"/>): ảnh đó do AutoCAD sinh
    /// lúc save, phụ thuộc khung nhìn đang mở — file wblock ra từ Add from CAD thường cho ảnh lệch, trống
    /// hoặc dính cả phần bản vẽ xung quanh. Vẽ lại từ nét thì fitting nào cũng ra khung hình sạch, cùng cỡ.
    /// </summary>
    public static class DwgBlockRenderer
    {
        private const string LOG_PREFIX = "[DwgBlockRenderer]";

        /// <summary>Số điểm lấy mẫu trên 1 đường cong (line chỉ cần 2).</summary>
        private const int CURVE_SAMPLES = 48;

        /// <summary>Độ sâu tối đa khi chui vào block lồng — đủ cho fitting thật, chặn đệ quy vô tận.</summary>
        private const int MAX_DEPTH = 4;

        /// <summary>
        /// Render block <paramref name="blockName"/> trong file <paramref name="dwgPath"/>.
        /// Không có block đó thì vẽ model space. Trả null nếu không đọc được gì.
        /// </summary>
        public static BitmapSource Render(string dwgPath, string blockName, int pixelSize = 256)
        {
            if (string.IsNullOrEmpty(dwgPath) || !File.Exists(dwgPath)) return null;

            try
            {
                var strokes = new List<Point[]>();

                using (var db = new Database(false, true))
                {
                    db.ReadDwgFile(dwgPath, FileShare.Read, allowCPConversion: true, password: null);

                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);

                        ObjectId btrId = (!string.IsNullOrEmpty(blockName) && bt.Has(blockName))
                            ? bt[blockName]
                            : SymbolUtilityServices.GetBlockModelSpaceId(db);

                        var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                        Collect(tr, btr, Matrix3d.Identity, strokes, 0);
                        tr.Commit();
                    }
                }

                if (strokes.Count == 0)
                {
                    Debug.WriteLine($"{LOG_PREFIX} Block '{blockName}': không có nét nào để vẽ.");
                    return null;
                }

                return Draw(FilterOutliers(strokes), pixelSize);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} Render '{blockName}' lỗi: {ex.Message}");
                return null;
            }
        }

        /// <summary>Gom nét của BTR (đệ quy vào block lồng), mỗi nét là 1 chuỗi điểm đã đưa về hệ toạ độ gốc.</summary>
        private static void Collect(Transaction tr, BlockTableRecord btr, Matrix3d toParent, List<Point[]> strokes, int depth)
        {
            if (depth > MAX_DEPTH) return;

            foreach (ObjectId id in btr)
            {
                Entity ent;
                try { ent = tr.GetObject(id, OpenMode.ForRead) as Entity; }
                catch { continue; }
                if (ent == null) continue;

                // Chữ (kể cả AttributeDefinition) bỏ qua: preview cần hình dạng, thêm chữ vào chỉ rối và
                // ở cỡ 256px thì cũng không đọc được.
                if (ent is DBText || ent is MText || ent is AttributeDefinition) continue;

                if (ent is BlockReference nested)
                {
                    try
                    {
                        var nestedBtr = (BlockTableRecord)tr.GetObject(nested.BlockTableRecord, OpenMode.ForRead);
                        Collect(tr, nestedBtr, toParent * nested.BlockTransform, strokes, depth + 1);
                    }
                    catch { }
                    continue;
                }

                var curve = ent as Curve;
                if (curve == null) continue;

                // Lấy mẫu theo THAM SỐ: 1 công thức chạy đúng cho Line/Arc/Circle/Ellipse/Polyline/Spline,
                // không phải viết riêng từng kiểu.
                try
                {
                    double p0 = curve.StartParam, p1 = curve.EndParam;
                    if (double.IsNaN(p0) || double.IsNaN(p1) || p1 <= p0) continue;

                    int samples = (curve is Line) ? 2 : CURVE_SAMPLES;
                    var pts = new List<Point>(samples);
                    for (int i = 0; i < samples; i++)
                    {
                        double t = p0 + (p1 - p0) * i / (samples - 1.0);
                        Point3d p = curve.GetPointAtParameter(t).TransformBy(toParent);
                        pts.Add(new Point(p.X, p.Y));
                    }

                    if (curve.Closed && pts.Count > 2) pts.Add(pts[0]);
                    strokes.Add(pts.ToArray());
                }
                catch { }
            }
        }

        /// <summary>
        /// Bỏ nét nằm rất xa cụm chính — cùng bệnh đã gặp ở Fitting Table/BOM: block mang theo entity rác
        /// (POINT lạc, block lồng khổng lồ) làm khung hình co lại chỉ còn một chấm.
        /// </summary>
        private static List<Point[]> FilterOutliers(List<Point[]> strokes)
        {
            if (strokes.Count < 3) return strokes;

            var centers = strokes.Select(s => new Point(s.Average(p => p.X), s.Average(p => p.Y))).ToList();
            double medX = Median(centers.Select(c => c.X).ToList());
            double medY = Median(centers.Select(c => c.Y).ToList());

            var sizes = strokes.Select(s =>
                Math.Max(s.Max(p => p.X) - s.Min(p => p.X), s.Max(p => p.Y) - s.Min(p => p.Y))).ToList();
            double limit = Math.Max(Median(sizes), 1.0) * 50.0;

            var kept = new List<Point[]>();
            for (int i = 0; i < strokes.Count; i++)
            {
                if (Math.Abs(centers[i].X - medX) > limit || Math.Abs(centers[i].Y - medY) > limit) continue;
                kept.Add(strokes[i]);
            }

            return kept.Count > 0 ? kept : strokes;
        }

        private static double Median(List<double> values)
        {
            if (values == null || values.Count == 0) return 0;
            var sorted = values.OrderBy(v => v).ToList();
            int mid = sorted.Count / 2;
            return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0;
        }

        /// <summary>Vẽ các nét vào bitmap vuông, tự canh giữa và scale vừa khung.</summary>
        private static BitmapSource Draw(List<Point[]> strokes, int pixelSize)
        {
            double minX = strokes.Min(s => s.Min(p => p.X));
            double maxX = strokes.Max(s => s.Max(p => p.X));
            double minY = strokes.Min(s => s.Min(p => p.Y));
            double maxY = strokes.Max(s => s.Max(p => p.Y));

            double w = maxX - minX, h = maxY - minY;
            if (w <= 1e-9 && h <= 1e-9) return null;

            const double PAD = 8.0;
            double usable = pixelSize - PAD * 2;
            double scale = Math.Min(usable / Math.Max(w, 1e-9), usable / Math.Max(h, 1e-9));

            double offX = PAD + (usable - w * scale) / 2.0;
            double offY = PAD + (usable - h * scale) / 2.0;

            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, pixelSize, pixelSize));

                var pen = new Pen(new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x22)), 1.0);
                pen.Freeze();

                foreach (var stroke in strokes)
                {
                    var geo = new StreamGeometry();
                    using (StreamGeometryContext ctx = geo.Open())
                    {
                        for (int i = 0; i < stroke.Length; i++)
                        {
                            // LẬT TRỤC Y: bản vẽ Y hướng lên, ảnh Y hướng xuống.
                            var p = new Point(
                                offX + (stroke[i].X - minX) * scale,
                                pixelSize - (offY + (stroke[i].Y - minY) * scale));

                            if (i == 0) ctx.BeginFigure(p, false, false);
                            else ctx.LineTo(p, true, false);
                        }
                    }
                    geo.Freeze();
                    dc.DrawGeometry(null, pen, geo);
                }
            }

            var bmp = new RenderTargetBitmap(pixelSize, pixelSize, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            bmp.Freeze();
            return bmp;
        }
    }
}
