using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Scan
{
    /// <summary>
    /// Nạp fitting của bản vẽ đang mở vào bộ nhớ cho palette hiển thị.
    ///
    /// Thứ tự bên trong 1 lần scan (quan trọng, không đổi):
    ///   1. <c>ReconcileFromBlocks</c> — block có Xrecord mà NOD chưa biết thì đăng ký bổ sung.
    ///      Phải chạy TRƯỚC bước đọc, nếu không block copy từ bản vẽ khác sẽ không hiện ra.
    ///   2. <c>ReadAll</c> — đọc NOD (nguồn gốc).
    ///   3. Gom nhóm theo FittingGuid.
    /// </summary>
    public class FittingScanService : IFittingScanService
    {
        #region Fields

        private const string LOG_PREFIX = "[FittingScanService]";

        #endregion

        #region Public Methods

        /// <summary>Scan bản vẽ đang active.</summary>
        public FittingScanResult ScanActiveDocument()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null)
                throw new InvalidOperationException("Không có bản vẽ nào đang mở.");

            return Scan(doc.Database);
        }

        /// <summary>Scan bản vẽ chỉ định — reconcile, đọc catalog, gom nhóm.</summary>
        public FittingScanResult Scan(Database db)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));

            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu Scan Fitting Table...");
            var result = new FittingScanResult { ScannedAt = DateTime.Now };

            try
            {
                // KHOÁ TÀI LIỆU — bắt buộc dù tên hàm là "Scan": bước reconcile bên dưới có GHI
                // vào NOD. Palette gọi hàm này từ event handler của WPF, nằm ngoài ngữ cảnh lệnh
                // AutoCAD nên document chưa được khoá ⇒ ném eLockViolation.
                //
                // Lỗi này chỉ lộ ra ở bản vẽ CÓ block cần reconcile (vd vừa paste từ bản vẽ khác);
                // bản vẽ không có gì để bổ sung thì reconcile không ghi nên chạy lọt.
                //
                // Khoá ở ĐÂY chứ không ở nơi gọi: mọi caller đều được bảo vệ, không ai phải nhớ.
                // GetDocument trả null với side database (không thuộc document nào) — khi đó
                // không cần khoá, và `using` với null là hợp lệ.
                Document owner = Application.DocumentManager?.GetDocument(db);

                using (DocumentLock docLock = owner?.LockDocument())
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    // 1. Nhận block đến từ bản vẽ khác — phải làm TRƯỚC khi đọc.
                    result.ReconciledCount = FittingCatalogStore.ReconcileFromBlocks(tr, db);

                    // 2. Gắn chống purge cho block nào còn thiếu. Đặt ở đây để catalog tự lành dần
                    //    qua mỗi lần scan, kể cả dữ liệu do bản cũ ghi ra.
                    result.ProtectedCount = FittingCatalogStore.EnsureBlockProtection(tr, db);

                    // 3. NOD là nguồn gốc.
                    result.Records = FittingCatalogStore.ReadAll(tr, db);

                    // Commit vì bước reconcile có ghi vào NOD. Không commit thì block "lạ"
                    // sẽ phải reconcile lại ở mọi lần scan sau.
                    tr.Commit();
                }

                // 4. Gom nhóm — thuần bộ nhớ, làm ngoài transaction.
                result.Groups = GroupByFitting(result.Records);

                Debug.WriteLine($"{LOG_PREFIX} Scan THÀNH CÔNG — {result.Records.Count} record, " +
                                $"{result.Groups.Count} fitting, {result.ReconciledCount} block bổ sung vào NOD, " +
                                $"{result.ProtectedCount} block vừa được gắn chống purge.");
                return result;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {ex.Message}");
                Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                throw; // KHÔNG swallow ở tầng Service (CLAUDE.md §8)
            }
        }

        /// <summary>Gom record theo FittingGuid thành <see cref="FittingGroup"/>.</summary>
        public List<FittingGroup> GroupByFitting(IEnumerable<FittingRecord> records)
        {
            var groups = new List<FittingGroup>();
            if (records == null) return groups;

            // Record thiếu FittingGuid (dữ liệu lỗi / ghi bởi bản cũ) vẫn phải hiện ra để user biết
            // mà xử lý — cho mỗi record như vậy đứng riêng 1 nhóm, khóa lấy theo BlockGuid.
            IEnumerable<IGrouping<string, FittingRecord>> grouped = records
                .Where(r => r != null)
                .GroupBy(r => !string.IsNullOrEmpty(r.FittingGuid)
                    ? r.FittingGuid
                    : "orphan:" + (r.BlockGuid ?? Guid.NewGuid().ToString("N")));

            foreach (var g in grouped)
            {
                // Sắp xếp view ổn định để "view đại diện" không đổi giữa 2 lần scan — nếu không,
                // cột Block Name trên Properties pane sẽ nhảy lung tung.
                List<FittingRecord> views = g
                    .OrderBy(r => r.ViewType ?? "", StringComparer.OrdinalIgnoreCase)
                    .ThenBy(r => r.BlockName ?? "", StringComparer.OrdinalIgnoreCase)
                    .ToList();

                FittingRecord rep = views[0];

                groups.Add(new FittingGroup
                {
                    FittingGuid    = rep.FittingGuid,
                    FileName       = rep.FileName,
                    PartCompleteId = rep.PartCompleteId,
                    Name           = rep.Name,
                    Description    = rep.Description,
                    Mass           = rep.Mass,
                    Material       = rep.Material,
                    Designer       = rep.Designer,
                    Revision       = rep.Revision,
                    UoM            = rep.UoM,
                    BomType        = rep.BomType,
                    // Mọi view chia sẻ cùng Position; lấy giá trị ĐẦU TIÊN khác rỗng để không bị
                    // rơi về rỗng chỉ vì view đại diện chưa được gán.
                    Position       = views.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Position))?.Position ?? "",
                    Source         = rep.Source,
                    CreatedDate    = rep.CreatedDate,
                    Views          = views
                });
            }

            // Thứ tự hiển thị mặc định: theo File Name. Sort theo Position để sau (phase 6).
            return groups
                .OrderBy(x => x.FileName ?? "", StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        #endregion
    }
}
