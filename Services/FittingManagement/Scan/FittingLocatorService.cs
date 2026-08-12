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

        public FittingLocateResult ZoomAndHighlight(Document doc, FittingGroup group)
        {
            if (group?.Views == null || group.Views.Count == 0)
                return new FittingLocateResult { Message = "Fitting không có view block nào." };

            return ZoomAndHighlight(doc, group.Views.Select(v => v.BlockGuid));
        }

        public FittingLocateResult ZoomAndHighlight(Document doc, IEnumerable<string> blockGuids)
        {
            var result = new FittingLocateResult();
            if (doc == null)
            {
                result.Message = "Không có bản vẽ nào đang mở.";
                return result;
            }

            var wanted = new HashSet<string>(
                (blockGuids ?? Enumerable.Empty<string>()).Where(g => !string.IsNullOrEmpty(g)),
                StringComparer.Ordinal);

            if (wanted.Count == 0)
            {
                result.Message = "Fitting chưa có BlockGuid — dữ liệu chưa hợp lệ.";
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
                        result.Message = "Không tìm thấy block definition của fitting này trong bản vẽ.";
                        tr.Commit();
                        return result;
                    }

                    if (refIds.Count == 0)
                    {
                        // Trạng thái HỢP LỆ sau pivot: Import chỉ tạo definition, fitting chỉ hiện
                        // trên bản vẽ sau khi Insert to CAD.
                        result.Message = "Fitting chưa được đặt ra bản vẽ (mới chỉ có định nghĩa block). " +
                                         "Dùng nút Insert to CAD để đặt.";
                        tr.Commit();
                        return result;
                    }

                    Extents3d? extents = ComputeExtents(tr, refIds);
                    if (extents == null)
                    {
                        result.Message = $"Tìm thấy {refIds.Count} đối tượng nhưng không đọc được kích thước để zoom.";
                        tr.Commit();
                        return result;
                    }

                    ApplyZoom(ed, extents.Value);
                    tr.Commit();

                    // Highlight bằng implied selection — user thấy grip và có thể thao tác tiếp ngay.
                    ed.SetImpliedSelection(refIds.ToArray());

                    result.Located = true;
                    result.Message = $"Đã zoom tới {refIds.Count} đối tượng.";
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
            double width = Math.Max(ext.MaxPoint.X - ext.MinPoint.X, MIN_ZOOM_SIZE) * ZOOM_PADDING_FACTOR;
            double height = Math.Max(ext.MaxPoint.Y - ext.MinPoint.Y, MIN_ZOOM_SIZE) * ZOOM_PADDING_FACTOR;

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
