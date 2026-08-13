using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Scan
{
    /// <summary>
    /// Tìm, zoom và highlight fitting trên bản vẽ theo BlockGuid.
    /// </summary>
    public class FittingLocatorService : IFittingLocatorService
    {
        #region Fields

        private const string LOG_PREFIX = "[FittingLocatorService]";

        /// <summary>Hệ số nới khung nhìn quanh đối tượng — để fitting không dính sát mép màn hình.</summary>
        private const double ZOOM_PADDING_FACTOR = 1.4;

        /// <summary>Bề rộng tối thiểu khi zoom, tránh zoom vô hạn vào đối tượng cực nhỏ/1 điểm.</summary>
        private const double MIN_ZOOM_SIZE = 10.0;

        #endregion

        #region Public Methods

        public FittingLocateResult ZoomAndHighlight(Document doc, FittingGroup group, int occurrenceIndex = 0)
        {
            if (group?.Views == null || group.Views.Count == 0)
                return new FittingLocateResult { Message = "This fitting has no view block." };

            return ZoomAndHighlight(doc, group.Views.Select(v => v.BlockGuid), occurrenceIndex);
        }

        public FittingLocateResult ZoomAndHighlight(Document doc, IEnumerable<string> blockGuids,
            int occurrenceIndex = 0)
        {
            var result = new FittingLocateResult();
            if (doc == null)
            {
                result.Message = "No drawing is open.";
                return result;
            }

            var wanted = new HashSet<string>(
                (blockGuids ?? Enumerable.Empty<string>()).Where(g => !string.IsNullOrEmpty(g)),
                StringComparer.Ordinal);

            if (wanted.Count == 0)
            {
                result.Message = "This fitting has no BlockGuid — its data is not valid yet.";
                return result;
            }

            Debug.WriteLine($"{LOG_PREFIX} Định vị {wanted.Count} block guid...");

            try
            {
                Database db = doc.Database;
                Editor ed = doc.Editor;

                // Lock document: hàm này được gọi từ event handler của WPF (ngoài command context),
                // đụng vào database mà không lock sẽ ném eLockViolation.
                using (DocumentLock docLock = doc.LockDocument())
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    List<ObjectId> refIds = CollectReferences(tr, db, wanted, out bool definitionFound);
                    result.DefinitionFound = definitionFound;
                    result.ReferenceCount = refIds.Count;

                    if (!definitionFound)
                    {
                        result.Message = "No block definition for this fitting was found in the drawing.";
                        tr.Commit();
                        return result;
                    }

                    if (refIds.Count == 0)
                    {
                        // Trạng thái HỢP LỆ sau pivot: Import chỉ tạo definition, fitting chỉ hiện
                        // trên bản vẽ sau khi Insert to CAD.
                        result.Message = "This fitting is not placed in the drawing yet (block definition only). " +
                                         "Use Insert to place it.";
                        tr.Commit();
                        return result;
                    }

                    // Thứ tự ỔN ĐỊNH theo toạ độ — có vậy việc bấm lại nhiều lần mới duyệt qua các
                    // đối tượng theo một trật tự cố định thay vì nhảy lung tung mỗi lần scan lại.
                    refIds = SortByPosition(tr, refIds);

                    int index = Normalize(occurrenceIndex, refIds.Count);
                    Extents3d? extents = ComputeExtents(tr, new[] { refIds[index] });

                    // Đối tượng đích suy biến (block rỗng) thì lùi về gộp cả nhóm — thà zoom rộng
                    // còn hơn không zoom được gì.
                    bool single = extents != null;
                    if (extents == null) extents = ComputeExtents(tr, refIds);

                    if (extents == null)
                    {
                        result.Message = $"Found {refIds.Count} object(s) but could not read their size to zoom.";
                        tr.Commit();
                        return result;
                    }

                    ApplyZoom(ed, extents.Value);
                    tr.Commit();

                    // Highlight bằng implied selection — user thấy grip và có thể thao tác tiếp ngay.
                    // Highlight TẤT CẢ dù chỉ zoom tới một, để user biết fitting còn xuất hiện ở đâu nữa.
                    ed.SetImpliedSelection(refIds.ToArray());

                    result.Located = true;
                    result.ZoomedIndex = index;
                    result.Message = BuildMessage(refIds.Count, index, single);
                    Debug.WriteLine($"{LOG_PREFIX} {result.Message}");
                    return result;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {ex.Message}");
                Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                throw; // KHÔNG swallow ở tầng Service (CLAUDE.md §8)
            }
        }

        #endregion

        #region Private Methods

        /// <summary>Quay vòng chỉ số, chịu được cả số âm (user bấm lùi) lẫn số vượt quá.</summary>
        private static int Normalize(int index, int count)
        {
            if (count <= 0) return 0;
            int i = index % count;
            return i < 0 ? i + count : i;
        }

        /// <summary>
        /// Sắp các đối tượng theo toạ độ điểm chèn (trên→dưới, trái→phải) để trật tự duyệt luôn
        /// giống nhau giữa các lần chạy. Đối tượng không đọc được toạ độ dồn xuống cuối.
        /// </summary>
        private static List<ObjectId> SortByPosition(Transaction tr, List<ObjectId> ids)
        {
            return ids
                .Select(id =>
                {
                    var br = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                    Point3d p = br?.Position ?? new Point3d(double.MaxValue, double.MaxValue, 0);
                    return new { id, p };
                })
                .OrderByDescending(x => x.p.Y)
                .ThenBy(x => x.p.X)
                .Select(x => x.id)
                .ToList();
        }

        /// <summary>Thông báo có kèm gợi ý bấm lại — nếu không, user không biết còn chỗ khác để xem.</summary>
        private static string BuildMessage(int total, int index, bool zoomedSingle)
        {
            if (total <= 1) return "Zoomed to the fitting.";

            return zoomedSingle
                ? $"Zoomed to occurrence {index + 1} of {total} — click again for the next one."
                : $"Found {total} occurrences; could not size occurrence {index + 1}, so zoomed to cover them all.";
        }

        /// <summary>
        /// Tìm mọi BlockReference nằm trong Model Space của các block có BlockGuid mong muốn.
        /// Dùng <c>GetBlockReferenceIds</c> của BlockTableRecord thay vì duyệt Model Space —
        /// AutoCAD đã lập chỉ mục sẵn, nhanh hơn nhiều.
        /// </summary>
        private static List<ObjectId> CollectReferences(Transaction tr, Database db,
            HashSet<string> wanted, out bool definitionFound)
        {
            definitionFound = false;
            var ids = new List<ObjectId>();

            ObjectId msId = SymbolUtilityServices.GetBlockModelSpaceId(db);
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);

            foreach (ObjectId btrId in bt)
            {
                var btr = tr.GetObject(btrId, OpenMode.ForRead) as BlockTableRecord;
                if (btr == null || btr.IsLayout) continue;

                FittingRecord rec = FittingBlockXrecord.Read(tr, btr);
                if (rec == null || string.IsNullOrEmpty(rec.BlockGuid) || !wanted.Contains(rec.BlockGuid))
                    continue;

                definitionFound = true;

                ObjectIdCollection refs = btr.GetBlockReferenceIds(true, false);
                foreach (ObjectId refId in refs)
                {
                    var br = tr.GetObject(refId, OpenMode.ForRead) as BlockReference;
                    // Chỉ lấy reference nằm TRỰC TIẾP trong Model Space — reference nằm lồng bên
                    // trong block khác không có toạ độ tuyệt đối để zoom tới.
                    if (br != null && br.OwnerId == msId) ids.Add(refId);
                }
            }

            return ids;
        }

        /// <summary>Gộp bounding box của các đối tượng. Bỏ qua đối tượng không đọc được extents.</summary>
        private static Extents3d? ComputeExtents(Transaction tr, IEnumerable<ObjectId> ids)
        {
            Extents3d? total = null;

            foreach (ObjectId id in ids)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) continue;

                try
                {
                    Extents3d ext = ent.GeometricExtents;
                    if (total == null) total = ext;
                    else
                    {
                        Extents3d cur = total.Value;
                        cur.AddExtents(ext);
                        total = cur;
                    }
                }
                catch
                {
                    // Block rỗng / entity suy biến không có GeometricExtents — bỏ qua, không để
                    // 1 đối tượng hỏng làm hỏng cả thao tác zoom.
                }
            }

            return total;
        }

        /// <summary>
        /// Đặt khung nhìn bao trọn <paramref name="ext"/>.
        /// GIẢ ĐỊNH: view hiện tại là plan view thẳng trục WCS — đúng với bản vẽ fitting 2D của dự án.
        /// Ở view xoay/3D, khung nhìn có thể lệch (chưa đổi extents sang DCS).
        /// </summary>
        private static void ApplyZoom(Editor ed, Extents3d ext)
        {
            double dx = ext.MaxPoint.X - ext.MinPoint.X;
            double dy = ext.MaxPoint.Y - ext.MinPoint.Y;

            // Dùng CẠNH LỚN cho cả rộng lẫn cao (khung vuông) thay vì đặt rộng/cao riêng theo
            // bounding box: tỉ lệ khung nhìn do viewport quyết định, đặt lệch tỉ lệ thì AutoCAD tự
            // co lại theo một chiều và đối tượng bị cắt mất. Khung vuông thì luôn lọt, đổi lại
            // hơi thừa chỗ với đối tượng dài và dẹt.
            double size = Math.Max(Math.Max(dx, dy), MIN_ZOOM_SIZE) * ZOOM_PADDING_FACTOR;
            double width = size;
            double height = size;

            var center = new Point2d(
                (ext.MinPoint.X + ext.MaxPoint.X) / 2.0,
                (ext.MinPoint.Y + ext.MaxPoint.Y) / 2.0);

            using (ViewTableRecord view = ed.GetCurrentView())
            {
                view.CenterPoint = center;
                view.Width = width;
                view.Height = height;
                ed.SetCurrentView(view);
            }
        }

        #endregion
    }
}
