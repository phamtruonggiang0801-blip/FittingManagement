using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>Một đoạn thẳng 2D thuần — KHÔNG dùng <c>Autodesk.AutoCAD.DatabaseServices.Line</c>.</summary>
    public struct FrameSeg
    {
        public double X1, Y1, X2, Y2;

        public FrameSeg(double x1, double y1, double x2, double y2)
        {
            X1 = x1; Y1 = y1; X2 = x2; Y2 = y2;
        }

        public double LengthSquared
        {
            get { double dx = X2 - X1, dy = Y2 - Y1; return dx * dx + dy * dy; }
        }
    }

    /// <summary>
    /// Một miền khép kín bên trong khung A1 — đa giác THẬT (không phải bbox).
    /// </summary>
    public sealed class FrameRegion
    {
        /// <summary>Đỉnh đa giác theo thứ tự đi vòng. Không lặp lại đỉnh đầu ở cuối.</summary>
        public double[] Xs { get; }
        public double[] Ys { get; }

        public double MinX { get; }
        public double MinY { get; }
        public double MaxX { get; }
        public double MaxY { get; }

        /// <summary>Diện tích (luôn dương).</summary>
        public double Area { get; }

        public double CentroidX { get; }
        public double CentroidY { get; }

        public FrameRegion(IList<double> xs, IList<double> ys)
        {
            Xs = xs.ToArray();
            Ys = ys.ToArray();

            MinX = Xs.Min(); MaxX = Xs.Max();
            MinY = Ys.Min(); MaxY = Ys.Max();

            // Shoelace — diện tích có dấu, đồng thời cho centroid thật của đa giác.
            double a2 = 0, cx = 0, cy = 0;
            int n = Xs.Length;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                double cross = Xs[i] * Ys[j] - Xs[j] * Ys[i];
                a2 += cross;
                cx += (Xs[i] + Xs[j]) * cross;
                cy += (Ys[i] + Ys[j]) * cross;
            }

            Area = Math.Abs(a2) / 2.0;

            // a2 ≈ 0 (đa giác suy biến) thì công thức centroid chia cho 0 — lùi về tâm bbox.
            if (Math.Abs(a2) > 1e-9)
            {
                CentroidX = cx / (3.0 * a2);
                CentroidY = cy / (3.0 * a2);
            }
            else
            {
                CentroidX = (MinX + MaxX) / 2.0;
                CentroidY = (MinY + MaxY) / 2.0;
            }
        }

        /// <summary>
        /// Điểm có nằm trong đa giác không — ray casting (bắn tia ngang, đếm số lần cắt cạnh).
        ///
        /// Toán thuần, KHÔNG gọi API AutoCAD: chạy nhanh (mỗi lần gọi O(số đỉnh)) và quan trọng hơn là
        /// KIỂM THỬ ĐƯỢC NGOÀI AutoCAD — phần còn lại của tính năng này phải mở AutoCAD mới thử được.
        /// </summary>
        public bool Contains(double x, double y)
        {
            // Chặn bbox trước: đa số điểm rơi ngoài, khỏi phải chạy vòng lặp cạnh.
            if (x < MinX || x > MaxX || y < MinY || y > MaxY) return false;

            bool inside = false;
            int n = Xs.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                // Cạnh (j → i) có bắc qua cao độ y không, và giao điểm có nằm bên phải x không.
                if ((Ys[i] > y) == (Ys[j] > y)) continue;

                double t = (y - Ys[i]) / (Ys[j] - Ys[i]);
                if (x < Xs[i] + t * (Xs[j] - Xs[i])) inside = !inside;
            }
            return inside;
        }
    }

    /// <summary>
    /// Chia khung A1 thành các MIỀN khép kín theo các vạch ngăn, bằng thuật toán
    /// <b>planar graph + right-hand rule</b>.
    ///
    /// **Vì sao cần:** cách cũ (guillotine — mỗi vạch cắt xuyên suốt cả khung theo X hoặc Y rồi lấy lưới
    /// chữ nhật) chỉ đúng khi mọi vạch đều vắt hết khung. Bản vẽ thật không như vậy: cột trái chia ngang
    /// 2 phần, trong khi vùng phải lại là lưới 2×3 ở cao độ khác hẳn ⇒ guillotine đem vạch ngang của vùng
    /// phải áp luôn cho cột trái, băm cột trái thành những dải KHÔNG chứa nhãn Detail nào; fitting rơi vào
    /// các dải đó bị gán về số Detail mặc định của khung ⇒ đếm sai.
    ///
    /// **Cách làm:** dựng 4 tường từ biên khung + các vạch ngăn → băm mọi đoạn tại giao điểm → dựng đồ thị
    /// phẳng → duyệt right-hand (luôn rẽ phải nhất, cấm quay đầu) để lấy các mặt khép kín → bỏ mặt ngoài
    /// cùng. Kết quả là hình THẬT của từng miền, không ép về lưới.
    ///
    /// Nguồn thuật toán: repo tham khảo <c>MCG_FittingClosedBoundary</c> (nguyenvananhtts-art). Đã sửa 4
    /// điểm so với bản gốc — xem ghi chú tại từng hàm:
    ///   1. Dùng toán 2D thuần thay cho <c>Line</c> DBObject (bản gốc tạo hàng nghìn DBObject không
    ///      dispose, và gọi <c>IntersectWith</c> qua COM rất chậm).
    ///   2. Tra node bằng lưới băm O(1) thay cho <c>FirstOrDefault</c> tuyến tính O(n).
    ///   3. Vòng duyệt đi vào cạnh đã thăm mà không đóng được vòng thì GHI NHẬN (bản gốc thoát im lặng,
    ///      mất luôn miền đó mà không ai biết).
    ///   4. Khử trùng lặp theo centroid + diện tích (bản gốc chỉ theo diện tích — hai miền khác nhau mà
    ///      cùng diện tích thì mất một).
    /// </summary>
    public static class FittingFrameRegions
    {
        /// <summary>Sai số hình học chung (đơn vị bản vẽ = mm).</summary>
        private const double TOL = 1e-3;

        /// <summary>Đầu mút cách biên khung trong khoảng này thì coi như chạm biên, kéo về đúng biên.</summary>
        private const double SNAP_TOL = 1.0;

        /// <summary>Miền nhỏ hơn ngần này (mm²) là rác do vạch chồng nhau — bỏ.</summary>
        private const double MIN_AREA = 100.0;

        /// <summary>Miền chiếm ≥ tỉ lệ này của khung chính là mặt ngoài cùng (cả khung) — bỏ.</summary>
        private const double OUTER_HULL_RATIO = 0.95;

        /// <summary>Chặn đồ thị phình quá to trên bản vẽ bệnh — thà trả rỗng (caller tự lùi về cách cũ).</summary>
        private const int MAX_SEGMENTS = 4000;

        /// <summary>
        /// Chia khung thành các miền.
        ///
        /// <paramref name="dividers"/> là các vạch ngăn ĐÃ quy về toạ độ thế giới (WCS).
        /// Trả danh sách rỗng nếu không chia được — caller phải tự quyết cách lùi.
        /// </summary>
        public static List<FrameRegion> Build(double frameMinX, double frameMinY, double frameMaxX, double frameMaxY,
                                              IEnumerable<FrameSeg> dividers, out string log)
        {
            var result = new List<FrameRegion>();
            double frameArea = Math.Abs(frameMaxX - frameMinX) * Math.Abs(frameMaxY - frameMinY);

            var raw = (dividers ?? Enumerable.Empty<FrameSeg>())
                .Where(s => s.LengthSquared > TOL * TOL)
                .ToList();

            if (raw.Count == 0)
            {
                log = "0 vạch ngăn → không chia được miền nào.";
                return result;
            }

            if (raw.Count > MAX_SEGMENTS)
            {
                log = $"{raw.Count} vạch ngăn > ngưỡng {MAX_SEGMENTS} → bỏ qua (tránh treo AutoCAD).";
                return result;
            }

            // 1. Bốn bức tường từ biên khung.
            var pool = new List<FrameSeg>
            {
                new FrameSeg(frameMinX, frameMinY, frameMaxX, frameMinY),
                new FrameSeg(frameMaxX, frameMinY, frameMaxX, frameMaxY),
                new FrameSeg(frameMaxX, frameMaxY, frameMinX, frameMaxY),
                new FrameSeg(frameMinX, frameMaxY, frameMinX, frameMinY)
            };

            // 2. Bắt dính đầu mút gần biên vào đúng biên — vạch vẽ lệch vài phần mười mm là chuyện thường,
            //    không snap thì miền không bao giờ khép kín được.
            int snapped = 0;
            foreach (FrameSeg s in raw)
            {
                double x1 = SnapAxis(s.X1, frameMinX, frameMaxX, ref snapped);
                double y1 = SnapAxis(s.Y1, frameMinY, frameMaxY, ref snapped);
                double x2 = SnapAxis(s.X2, frameMinX, frameMaxX, ref snapped);
                double y2 = SnapAxis(s.Y2, frameMinY, frameMaxY, ref snapped);
                pool.Add(new FrameSeg(x1, y1, x2, y2));
            }

            // 3. Băm mọi đoạn tại giao điểm.
            List<FrameSeg> edges = SplitAtIntersections(pool);

            // 4. Đồ thị phẳng + duyệt right-hand.
            List<FrameRegion> faces = TraverseFaces(edges, out int abandoned);

            // 5. Bỏ mặt ngoài cùng + rác + trùng lặp.
            foreach (FrameRegion f in faces.OrderByDescending(f => f.Area))
            {
                if (f.Area < MIN_AREA) continue;
                if (frameArea > 0 && f.Area >= frameArea * OUTER_HULL_RATIO) continue;

                // Trùng = cùng centroid VÀ cùng diện tích. Bản gốc chỉ so diện tích nên hai miền khác chỗ
                // mà bằng diện tích (rất hay gặp: lưới ô đều nhau) thì bị nuốt mất.
                bool dup = result.Any(r =>
                    Math.Abs(r.Area - f.Area) < 1.0 &&
                    Math.Abs(r.CentroidX - f.CentroidX) < SNAP_TOL &&
                    Math.Abs(r.CentroidY - f.CentroidY) < SNAP_TOL);
                if (!dup) result.Add(f);
            }

            log = $"{raw.Count} vạch (snap {snapped} đầu mút) → {edges.Count} cạnh → {faces.Count} mặt kín " +
                  $"→ {result.Count} miền hợp lệ" +
                  (abandoned > 0 ? $"; {abandoned} vòng duyệt KHÔNG khép được (bỏ)" : "");
            return result;
        }

        private static double SnapAxis(double v, double lo, double hi, ref int snapped)
        {
            if (Math.Abs(v - lo) <= SNAP_TOL) { snapped++; return lo; }
            if (Math.Abs(v - hi) <= SNAP_TOL) { snapped++; return hi; }
            return v;
        }

        /// <summary>
        /// Băm từng đoạn tại mọi giao điểm với các đoạn khác.
        ///
        /// Dùng công thức giao 2 đoạn thẳng bằng tích có hướng (toán thuần) thay cho
        /// <c>Entity.IntersectWith</c> của bản gốc: không tạo DBObject, không qua COM. Có chặn bbox trước
        /// nên phần lớn cặp bị loại ngay, cắt hẳn chi phí O(n²) trên thực tế.
        /// </summary>
        private static List<FrameSeg> SplitAtIntersections(List<FrameSeg> pool)
        {
            var edges = new List<FrameSeg>();
            int n = pool.Count;

            for (int i = 0; i < n; i++)
            {
                FrameSeg a = pool[i];
                double aMinX = Math.Min(a.X1, a.X2), aMaxX = Math.Max(a.X1, a.X2);
                double aMinY = Math.Min(a.Y1, a.Y2), aMaxY = Math.Max(a.Y1, a.Y2);

                // Tham số t dọc theo đoạn a của các điểm cắt (0 = đầu, 1 = cuối).
                var ts = new List<double> { 0.0, 1.0 };

                for (int j = 0; j < n; j++)
                {
                    if (i == j) continue;
                    FrameSeg b = pool[j];

                    if (Math.Max(b.X1, b.X2) < aMinX - TOL || Math.Min(b.X1, b.X2) > aMaxX + TOL) continue;
                    if (Math.Max(b.Y1, b.Y2) < aMinY - TOL || Math.Min(b.Y1, b.Y2) > aMaxY + TOL) continue;

                    if (TryIntersect(a, b, out double t)) ts.Add(t);
                }

                ts.Sort();

                double ax = a.X1, ay = a.Y1, dx = a.X2 - a.X1, dy = a.Y2 - a.Y1;
                double prev = ts[0];
                for (int k = 1; k < ts.Count; k++)
                {
                    double cur = ts[k];
                    double segLen2 = (cur - prev) * (cur - prev) * (dx * dx + dy * dy);
                    if (segLen2 <= TOL * TOL) continue;   // đoạn dài 0 — bỏ

                    edges.Add(new FrameSeg(ax + prev * dx, ay + prev * dy, ax + cur * dx, ay + cur * dy));
                    prev = cur;
                }
            }
            return edges;
        }

        /// <summary>Giao 2 đoạn thẳng — trả tham số <paramref name="t"/> dọc theo <paramref name="a"/>.
        /// Song song/trùng nhau ⇒ false (bản gốc cũng không xử lý chồng lấn cùng phương).</summary>
        private static bool TryIntersect(FrameSeg a, FrameSeg b, out double t)
        {
            t = 0;
            double rx = a.X2 - a.X1, ry = a.Y2 - a.Y1;
            double sx = b.X2 - b.X1, sy = b.Y2 - b.Y1;

            double denom = rx * sy - ry * sx;
            if (Math.Abs(denom) < 1e-12) return false;   // song song

            double qpx = b.X1 - a.X1, qpy = b.Y1 - a.Y1;
            t = (qpx * sy - qpy * sx) / denom;
            double u = (qpx * ry - qpy * rx) / denom;

            return t >= -1e-9 && t <= 1 + 1e-9 && u >= -1e-9 && u <= 1 + 1e-9;
        }

        #region Đồ thị phẳng + right-hand traversal

        private sealed class Node
        {
            public double X, Y;
            public readonly List<int> Out = new List<int>();   // chỉ số cạnh có hướng đi ra
        }

        private sealed class HalfEdge
        {
            public int From, To;
            public double Angle;
            public bool Visited;
        }

        /// <summary>
        /// Dựng đồ thị (mỗi đoạn = 2 cạnh có hướng) rồi duyệt right-hand để lấy mọi mặt khép kín.
        ///
        /// Tra node bằng LƯỚI BĂM (làm tròn toạ độ theo ô <see cref="TOL"/>, xét cả 9 ô lân cận) — bản gốc
        /// dùng <c>FirstOrDefault</c> quét tuyến tính, khung nhiều vạch là O(n²) lần so sánh khoảng cách.
        /// </summary>
        private static List<FrameRegion> TraverseFaces(List<FrameSeg> edges, out int abandoned)
        {
            abandoned = 0;
            var nodes = new List<Node>();
            var grid = new Dictionary<long, List<int>>();
            var halves = new List<HalfEdge>();

            int GetNode(double x, double y)
            {
                long gx = (long)Math.Floor(x / SNAP_TOL);
                long gy = (long)Math.Floor(y / SNAP_TOL);

                for (long ox = -1; ox <= 1; ox++)
                {
                    for (long oy = -1; oy <= 1; oy++)
                    {
                        long key = ((gx + ox) << 32) ^ (gy + oy) & 0xFFFFFFFFL;
                        if (!grid.TryGetValue(key, out List<int> bucket)) continue;

                        foreach (int idx in bucket)
                        {
                            double dx = nodes[idx].X - x, dy = nodes[idx].Y - y;
                            if (dx * dx + dy * dy < TOL * TOL) return idx;
                        }
                    }
                }

                var node = new Node { X = x, Y = y };
                nodes.Add(node);
                int newIdx = nodes.Count - 1;

                long ownKey = (gx << 32) ^ gy & 0xFFFFFFFFL;
                if (!grid.TryGetValue(ownKey, out List<int> own)) { own = new List<int>(); grid[ownKey] = own; }
                own.Add(newIdx);

                return newIdx;
            }

            foreach (FrameSeg s in edges)
            {
                int a = GetNode(s.X1, s.Y1);
                int b = GetNode(s.X2, s.Y2);
                if (a == b) continue;   // đoạn suy biến sau khi gộp node

                AddHalf(nodes, halves, a, b);
                AddHalf(nodes, halves, b, a);
            }

            // Sắp cạnh ra của mỗi node theo góc — cần cho phép "rẽ phải nhất".
            foreach (Node nd in nodes) nd.Out.Sort((p, q) => halves[p].Angle.CompareTo(halves[q].Angle));

            var faces = new List<FrameRegion>();

            for (int start = 0; start < halves.Count; start++)
            {
                if (halves[start].Visited) continue;

                var xs = new List<double>();
                var ys = new List<double>();
                int cur = start;
                bool closed = false;

                while (true)
                {
                    halves[cur].Visited = true;
                    xs.Add(nodes[halves[cur].From].X);
                    ys.Add(nodes[halves[cur].From].Y);

                    int next = NextRightMost(nodes, halves, cur);
                    if (next < 0) break;

                    if (next == start) { closed = true; break; }

                    // Đi vào cạnh đã thăm mà chưa về được điểm xuất phát: topology hở/tự cắt.
                    // Bản gốc thoát IM LẶNG ở đây, mất luôn miền mà không để lại dấu vết nào để truy.
                    if (halves[next].Visited) break;

                    cur = next;
                    if (xs.Count > halves.Count) break;   // chặn vòng lặp vô tận
                }

                if (closed && xs.Count >= 3) faces.Add(new FrameRegion(xs, ys));
                else if (!closed) abandoned++;
            }

            return faces;
        }

        private static void AddHalf(List<Node> nodes, List<HalfEdge> halves, int from, int to)
        {
            double angle = Math.Atan2(nodes[to].Y - nodes[from].Y, nodes[to].X - nodes[from].X);
            if (angle < 0) angle += 2 * Math.PI;

            halves.Add(new HalfEdge { From = from, To = to, Angle = angle });
            nodes[from].Out.Add(halves.Count - 1);
        }

        /// <summary>Cạnh rẽ phải nhất tại node đích, cấm quay đầu về node vừa rời.</summary>
        private static int NextRightMost(List<Node> nodes, List<HalfEdge> halves, int cur)
        {
            HalfEdge e = halves[cur];
            Node at = nodes[e.To];
            if (at.Out.Count == 0) return -1;

            double incoming = e.Angle + Math.PI;
            if (incoming >= 2 * Math.PI) incoming -= 2 * Math.PI;

            int best = -1;
            double bestDiff = double.MaxValue;

            foreach (int idx in at.Out)
            {
                if (halves[idx].To == e.From) continue;   // cấm quay đầu

                double diff = halves[idx].Angle - incoming;
                if (diff < 0) diff += 2 * Math.PI;

                if (diff < bestDiff) { bestDiff = diff; best = idx; }
            }

            // Ngõ cụt (chỉ có đường quay lại) — buộc phải quay đầu, nếu không nhánh cụt sẽ chặn cả vòng.
            if (best < 0) best = at.Out.FirstOrDefault(idx => halves[idx].To == e.From);
            return best;
        }

        #endregion

        /// <summary>Mô tả ngắn dùng cho log chẩn đoán.</summary>
        public static string Describe(FrameRegion r) =>
            string.Format(CultureInfo.InvariantCulture,
                "[{0:F0},{1:F0}]..[{2:F0},{3:F0}] area={4:F0} tâm=({5:F0},{6:F0})",
                r.MinX, r.MinY, r.MaxX, r.MaxY, r.Area, r.CentroidX, r.CentroidY);
    }
}
