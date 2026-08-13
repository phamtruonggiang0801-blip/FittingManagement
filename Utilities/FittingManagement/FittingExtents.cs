using System;
using System.Diagnostics;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Đo bao hình (bounding box) của một BlockTableRecord — nguồn DUY NHẤT cho việc này.
    ///
    /// **Vì sao không dùng thẳng <c>BlockReference.GeometricExtents</c>:** với block lồng bị
    /// gương/xoay, AutoCAD trả về extents SAI THẢM HẠI. Số đo thật đo được trên bản vẽ của user:
    ///
    /// <code>
    /// BlockReference 'CAS-0012706-Pin 60-part 02_fv'  scale=(-1,1)  rot=270.48°
    ///   GeometricExtents  →  X[-435,026 .. 1,050]  Y[-3,708 .. 4,411,222]   (4,4 TRIỆU)
    ///   nội dung thật     →  entity lớn nhất chỉ span 425
    /// </code>
    ///
    /// Sai số ~10.000 lần. Nó làm hỏng dây chuyền: ô Views phình khổng lồ ⇒ bảng giãn, view tràn
    /// khỏi lưới, và cảnh báo "quá khổ" báo nhầm cho fitting hoàn toàn bình thường.
    ///
    /// Cách làm ở đây: gặp BlockReference thì **tự đệ quy** vào định nghĩa của nó rồi biến đổi bao
    /// hình con qua <c>BlockTransform</c> — phép tính mình kiểm soát được, không phụ thuộc chỗ
    /// AutoCAD tính sai.
    /// </summary>
    public static class FittingExtents
    {
        private const string LOG_PREFIX = "[FittingExtents]";

        /// <summary>Giới hạn độ sâu đệ quy — chặn block lồng vòng và block lồng quá nhiều tầng.</summary>
        private const int MAX_DEPTH = 8;

        /// <summary>
        /// Bao hình của <paramref name="btr"/> trong HỆ TOẠ ĐỘ CỦA CHÍNH NÓ.
        ///
        /// Bỏ qua (giống mọi nơi khác trong tool, phải khớp nhau nếu không số đo và bố cục lệch nhau):
        ///   • <see cref="AttributeDefinition"/> — thường đặt lệch xa hình học
        ///   • đối tượng suy biến thành 1 điểm — không hiển thị gì nhưng kéo rộng bao hình
        ///
        /// Trả false nếu block rỗng / không đo được.
        /// </summary>
        public static bool TryGetLocal(Transaction tr, BlockTableRecord btr,
            out double minX, out double minY, out double maxX, out double maxY)
        {
            minX = minY = double.MaxValue;
            maxX = maxY = double.MinValue;

            bool any = Accumulate(tr, btr, Matrix3d.Identity, 0,
                ref minX, ref minY, ref maxX, ref maxY);

            if (!any)
            {
                minX = minY = maxX = maxY = 0;
                return false;
            }
            return true;
        }

        /// <summary>Cạnh lớn nhất của bao hình. 0 nếu không đo được.</summary>
        public static double MaxSpan(Transaction tr, BlockTableRecord btr)
        {
            if (!TryGetLocal(tr, btr, out double minX, out double minY, out double maxX, out double maxY))
                return 0;

            return Math.Max(maxX - minX, maxY - minY);
        }

        /// <summary>
        /// Cộng dồn bao hình của mọi entity trong <paramref name="btr"/>, đã biến đổi qua
        /// <paramref name="toParent"/>. Trả true nếu có ít nhất một entity đóng góp.
        /// </summary>
        private static bool Accumulate(Transaction tr, BlockTableRecord btr, Matrix3d toParent, int depth,
            ref double minX, ref double minY, ref double maxX, ref double maxY)
        {
            if (btr == null || depth > MAX_DEPTH) return false;

            bool any = false;

            foreach (ObjectId id in btr)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent is AttributeDefinition) continue;

                // Block lồng: KHÔNG tin GeometricExtents của nó, tự đi xuống một tầng.
                if (ent is BlockReference br)
                {
                    var inner = tr.GetObject(br.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                    if (inner == null) continue;

                    if (Accumulate(tr, inner, br.BlockTransform * toParent, depth + 1,
                            ref minX, ref minY, ref maxX, ref maxY))
                        any = true;

                    continue;
                }

                try
                {
                    Extents3d e = ent.GeometricExtents;
                    if (e.MaxPoint.X - e.MinPoint.X == 0 && e.MaxPoint.Y - e.MinPoint.Y == 0) continue;

                    if (AddTransformed(e, toParent, ref minX, ref minY, ref maxX, ref maxY)) any = true;
                }
                catch
                {
                    // Entity suy biến (text rỗng…) không có GeometricExtents — bỏ qua, không để
                    // một đối tượng hỏng làm hỏng cả phép đo.
                }
            }

            return any;
        }

        /// <summary>
        /// Biến đổi bao hình qua ma trận rồi cộng vào kết quả.
        ///
        /// Phải lấy CẢ 4 GÓC rồi mới biến đổi: xoay một hình chữ nhật thì hai điểm min/max không
        /// còn là min/max nữa — chỉ transform 2 điểm là ra bao hình sai.
        /// </summary>
        private static bool AddTransformed(Extents3d e, Matrix3d m,
            ref double minX, ref double minY, ref double maxX, ref double maxY)
        {
            var corners = new[]
            {
                new Point3d(e.MinPoint.X, e.MinPoint.Y, e.MinPoint.Z),
                new Point3d(e.MaxPoint.X, e.MinPoint.Y, e.MinPoint.Z),
                new Point3d(e.MinPoint.X, e.MaxPoint.Y, e.MinPoint.Z),
                new Point3d(e.MaxPoint.X, e.MaxPoint.Y, e.MinPoint.Z)
            };

            foreach (Point3d c in corners)
            {
                Point3d p = c.TransformBy(m);

                // Toạ độ vô lý (NaN/vô cực) do dữ liệu hỏng — bỏ, đừng để nó nuốt cả bao hình.
                if (double.IsNaN(p.X) || double.IsNaN(p.Y) ||
                    double.IsInfinity(p.X) || double.IsInfinity(p.Y))
                {
                    Debug.WriteLine($"{LOG_PREFIX} Bỏ qua điểm không hợp lệ ({p.X}, {p.Y}).");
                    return false;
                }

                if (p.X < minX) minX = p.X;
                if (p.X > maxX) maxX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.Y > maxY) maxY = p.Y;
            }
            return true;
        }
    }
}
