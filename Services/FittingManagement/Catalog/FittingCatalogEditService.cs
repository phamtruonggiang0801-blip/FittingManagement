using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Catalog
{
    /// <summary>
    /// Xoá fitting khỏi catalog của bản vẽ.
    /// Xem <see cref="IFittingCatalogEditService"/> cho phạm vi và những gì KHÔNG bị xoá.
    /// </summary>
    public class FittingCatalogEditService : IFittingCatalogEditService
    {
        #region Fields

        private const string LOG_PREFIX = "[FittingCatalogEditService]";

        #endregion

        #region Public Methods

        /// <summary>Gỡ các fitting khỏi NOD catalog và khỏi Xrecord trên block.</summary>
        public int DeleteGroups(Database db, IEnumerable<FittingGroup> groups)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));

            List<FittingGroup> list = (groups ?? Enumerable.Empty<FittingGroup>())
                .Where(g => g != null)
                .ToList();

            if (list.Count == 0)
            {
                Debug.WriteLine($"{LOG_PREFIX} Không có fitting nào để xoá.");
                return 0;
            }

            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu xoá {list.Count} fitting...");
            int removed = 0;

            try
            {
                // Gộp thông báo — xoá N fitting mà bắn N sự kiện thì UI nạp lại N lần.
                using (FittingDataChangedNotifier.Batch())
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);

                    foreach (FittingGroup g in list)
                    {
                        if (g.Views == null) continue;

                        foreach (FittingRecord view in g.Views)
                        {
                            // Gỡ NOD trước — NOD là nguồn gốc. Nếu chỉ gỡ Xrecord mà sót NOD thì
                            // fitting vẫn hiện trên bảng sau khi scan lại, user tưởng xoá hỏng.
                            bool gone = FittingCatalogStore.Remove(tr, db, view.BlockGuid);

                            // Gỡ luôn Xrecord trên block, nếu không bước Reconcile của lần scan
                            // kế tiếp sẽ thấy block "có dữ liệu mà thiếu NOD" và đăng ký lại —
                            // fitting vừa xoá tự sống dậy.
                            if (!string.IsNullOrEmpty(view.BlockName) && bt.Has(view.BlockName))
                            {
                                var btr = tr.GetObject(bt[view.BlockName], OpenMode.ForWrite) as BlockTableRecord;
                                if (btr != null) FittingBlockXrecord.Remove(tr, btr);
                            }

                            if (gone) removed++;
                        }
                    }

                    tr.Commit();
                }

                Debug.WriteLine($"{LOG_PREFIX} Xoá THÀNH CÔNG {removed} view block.");
                return removed;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {ex.Message}");
                Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                throw; // KHÔNG swallow ở tầng Service (CLAUDE.md §8)
            }
        }

        /// <summary>Chuyển fitting sang nhóm BOM khác (Hull ⇄ Panel).</summary>
        public int ReassignBomType(Database db, IEnumerable<FittingGroup> groups, string bomType)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));

            string target = FittingBomType.Normalize(bomType);
            if (string.IsNullOrEmpty(target))
                throw new ArgumentException($"Nhóm BOM không hợp lệ: \"{bomType}\".", nameof(bomType));

            List<FittingGroup> list = (groups ?? Enumerable.Empty<FittingGroup>())
                .Where(g => g != null)
                .ToList();

            if (list.Count == 0)
            {
                Debug.WriteLine($"{LOG_PREFIX} Không có fitting nào để chuyển nhóm.");
                return 0;
            }

            Debug.WriteLine($"{LOG_PREFIX} Chuyển {list.Count} fitting sang nhóm {target}...");
            int changed = 0;

            try
            {
                using (FittingDataChangedNotifier.Batch())
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);

                    foreach (FittingGroup g in list)
                    {
                        if (g.Views == null) continue;

                        foreach (FittingRecord view in g.Views)
                        {
                            view.BomType = target;

                            // BTR có thể không còn (block bị xoá/đổi tên) — vẫn ghi được NOD,
                            // vì NOD mới là nguồn gốc.
                            BlockTableRecord btr = null;
                            if (!string.IsNullOrEmpty(view.BlockName) && bt.Has(view.BlockName))
                                btr = tr.GetObject(bt[view.BlockName], OpenMode.ForWrite) as BlockTableRecord;

                            FittingCatalogStore.Save(tr, db, btr, view);
                            changed++;
                        }

                        // Cập nhật bản hiển thị để grid phản ánh ngay, không phải chờ scan lại.
                        g.BomType = target;
                    }

                    tr.Commit();
                }

                Debug.WriteLine($"{LOG_PREFIX} Chuyển nhóm THÀNH CÔNG — {changed} view block.");
                return changed;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {ex.Message}");
                Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                throw; // KHÔNG swallow ở tầng Service (CLAUDE.md §8)
            }
        }

        #endregion
    }
}
