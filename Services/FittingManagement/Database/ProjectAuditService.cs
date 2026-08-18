using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities;
using MCG_FittingManagement.Utilities.FittingManagement;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// Kiểm tra tính nhất quán giữa bản vẽ (NOD) và database (file JSON), sinh danh sách
    /// <see cref="ProjectIssue"/> cho tab Issues.
    ///
    /// **Nguyên tắc**: mỗi vấn đề phải nói được *cái gì sai*, *ở đâu* (zoom tới được), *sửa thế nào*.
    /// Không phát hiện được cách sửa thì đừng báo — cảnh báo mà user không làm gì được chỉ gây nhiễu.
    ///
    /// **Chỉ ĐỌC.** Lấy bên nào là quyết định nghiệp vụ của user, tool không tự chọn hộ.
    /// </summary>
    public class ProjectAuditService : IProjectAuditService
    {
        #region Fields
        private const string LOG_PREFIX = "[ProjectAuditService]";

        private readonly IFittingBomDatabaseService _database;
        #endregion

        #region Constructor
        /// <summary>Khởi tạo ProjectAuditService</summary>
        public ProjectAuditService(IFittingBomDatabaseService database = null)
        {
            _database = database ?? new FittingBomDatabaseService();
            Debug.WriteLine($"{LOG_PREFIX} Khởi tạo.");
        }
        #endregion

        #region Public Methods
        /// <summary>Chạy toàn bộ các phép kiểm và gom kết quả.</summary>
        public ProjectAuditResult Audit()
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu Audit Project...");
            var result = new ProjectAuditResult();

            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null)
                {
                    Debug.WriteLine($"{LOG_PREFIX} Không có bản vẽ nào đang mở.");
                    return result;
                }

                List<FittingRecord> nod = ReadNod(doc);
                var fittings = GroupFittings(nod);
                result.DrawingFittingCount = fittings.Count;

                result.DatabasePath = _database.ResolveDatabasePath(
                    doc.Database.Filename, FittingDetailRegistry.GetProjectName());

                FittingBomDatabase db = string.IsNullOrEmpty(result.DatabasePath) || !File.Exists(result.DatabasePath)
                    ? null
                    : _database.Load(result.DatabasePath);

                result.DatabaseMissing = db == null;
                if (db != null)
                {
                    result.DatabaseFittingCount = db.Items.Count;
                    result.ContainerCount = db.Containers.Count;
                }

                // --- Các phép kiểm chỉ cần bản vẽ ---
                CheckMissingMetadata(fittings, result.Issues);
                CheckDuplicateOrderNumbers(fittings, result.Issues);
                CheckMissingOrderNumber(fittings, result.Issues);
                CheckBalloons(doc, fittings, result.Issues);

                // --- Các phép kiểm cần cả database ---
                if (db != null)
                {
                    CheckDatabaseVsDrawing(db, fittings, result.Issues);
                    CheckEmptyContainers(db, result.Issues);
                }

                result.ErrorCount = result.Issues.Count(i => i.Severity == IssueSeverity.Error);
                result.WarningCount = result.Issues.Count(i => i.Severity == IssueSeverity.Warning);

                result.Issues = result.Issues
                    .OrderByDescending(i => i.Severity)
                    .ThenBy(i => i.Code, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(i => i.VaultName, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                FileLogger.Log(LOG_PREFIX,
                    $"Audit: {result.DrawingFittingCount} fitting trên bản vẽ, " +
                    $"{result.DatabaseFittingCount} trong database, {result.ContainerCount} container " +
                    $"→ {result.ErrorCount} lỗi, {result.WarningCount} cảnh báo" +
                    (result.DatabaseMissing ? " (CHƯA có file database)" : ""));

                Debug.WriteLine($"{LOG_PREFIX} Audit THÀNH CÔNG — {result.Issues.Count} vấn đề.");
                return result;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {ex.Message}");
                Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                throw;
            }
        }
        #endregion

        #region Các phép kiểm
        /// <summary>Fitting chưa có Part Complete ID — mọi phép gom nhóm theo Part ID sẽ lùi về File Name.</summary>
        private static void CheckMissingMetadata(List<FittingSummary> fittings, List<ProjectIssue> issues)
        {
            foreach (FittingSummary f in fittings.Where(f => string.IsNullOrWhiteSpace(f.PartId)))
            {
                issues.Add(new ProjectIssue
                {
                    Severity = IssueSeverity.Warning,
                    Code = "META-NOPARTID",
                    Title = "Fitting has no Part Complete ID",
                    Detail = $"\"{f.VaultName}\" is in the Fitting Manager but has no Part Complete ID, " +
                             "so every table and export falls back to its File Name.",
                    HowToFix = "Fitting Manager → right-click the row → \"Sync from Vault…\" to fill the data in.",
                    VaultName = f.VaultName,
                    BlockGuids = f.BlockGuids
                });
            }
        }

        /// <summary>
        /// Hai fitting CÙNG nhóm BOM mang cùng order number — thứ tự và số Position dẫn xuất sẽ
        /// không xác định.
        /// </summary>
        private static void CheckDuplicateOrderNumbers(List<FittingSummary> fittings, List<ProjectIssue> issues)
        {
            var byGroup = fittings
                .Where(f => f.OrderNo > 0)
                .GroupBy(f => new { f.BomType, f.OrderNo });

            foreach (var g in byGroup.Where(g => g.Count() > 1))
            {
                string names = string.Join(", ", g.Select(f => f.VaultName));
                issues.Add(new ProjectIssue
                {
                    Severity = IssueSeverity.Error,
                    Code = "POS-DUPLICATE",
                    Title = $"Order number {g.Key.OrderNo:D3} is used by {g.Count()} fittings",
                    Detail = $"In the {FittingBomType.DisplayName(g.Key.BomType)} group: {names}. " +
                             "Positions inside a panel are numbered from this order, so the result is unpredictable.",
                    HowToFix = "Fitting Manager → select the rows → \"Set Position…\" and give each one its own number.",
                    VaultName = g.First().VaultName,
                    BlockGuids = g.SelectMany(f => f.BlockGuids).Distinct().ToList()
                });
            }
        }

        /// <summary>Fitting chưa được đánh order number — sẽ bị dồn xuống cuối mọi bảng.</summary>
        private static void CheckMissingOrderNumber(List<FittingSummary> fittings, List<ProjectIssue> issues)
        {
            var missing = fittings.Where(f => f.OrderNo <= 0).ToList();
            if (missing.Count == 0) return;

            issues.Add(new ProjectIssue
            {
                Severity = IssueSeverity.Warning,
                Code = "POS-NONE",
                Title = $"{missing.Count} fitting(s) have no position number yet",
                Detail = "They are: " + string.Join(", ", missing.Take(8).Select(f => f.VaultName)) +
                         (missing.Count > 8 ? $" … and {missing.Count - 8} more" : "") +
                         ". Fittings without a number sort to the bottom of every table.",
                HowToFix = "Fitting Manager → select them → \"Set Position…\".",
                BlockGuids = missing.SelectMany(f => f.BlockGuids).Distinct().ToList()
            });
        }

        /// <summary>
        /// Đối chiếu cờ <c>IsLabeled</c> của fitting với các đối tượng balloon THỰC SỰ còn trên bản vẽ.
        ///
        /// Đây chính là lý do balloon phải mang metadata (user chốt 2026-08-14N): cờ nói "đã gắn"
        /// nhưng user xoá mất balloon thì không ai biết — fitting sẽ không bao giờ được gắn lại vì
        /// lần quét sau thấy cờ đã bật là bỏ qua.
        /// </summary>
        private static void CheckBalloons(Document doc, List<FittingSummary> fittings, List<ProjectIssue> issues)
        {
            List<BalloonTag> balloons;
            using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                balloons = FittingBalloonXrecord.ReadAll(tr, doc.Database);
                tr.Commit();
            }

            var ballooned = new HashSet<string>(
                balloons.Select(b => b.FittingGuid).Where(g => !string.IsNullOrEmpty(g)),
                StringComparer.OrdinalIgnoreCase);

            // 1. Cờ bật nhưng KHÔNG còn balloon nào trỏ về fitting ⇒ balloon đã bị xoá.
            var orphaned = fittings
                .Where(f => f.IsLabeled && !string.IsNullOrEmpty(f.FittingGuid) && !ballooned.Contains(f.FittingGuid))
                .ToList();

            foreach (FittingSummary f in orphaned)
            {
                issues.Add(new ProjectIssue
                {
                    Severity = IssueSeverity.Error,
                    Code = "BALLOON-MISSING",
                    Title = "Marked as ballooned but the balloon is gone",
                    Detail = $"\"{f.VaultName}\" is flagged as already ballooned, but no balloon on the drawing " +
                             "points back to it — it was most likely deleted by hand. " +
                             "Auto-balloon skips flagged fittings, so it will never be labelled again.",
                    HowToFix = "Export BOM → Place Balloon on this fitting again; the flag is refreshed when the " +
                               "new balloon is drawn.",
                    PartId = f.PartId,
                    VaultName = f.VaultName,
                    BlockGuids = f.BlockGuids
                });
            }

            // 2. Balloon trỏ về fitting KHÔNG còn trong catalog ⇒ balloon mồ côi, chú thích cho thứ đã xoá.
            var known = new HashSet<string>(
                fittings.Select(f => f.FittingGuid).Where(g => !string.IsNullOrEmpty(g)),
                StringComparer.OrdinalIgnoreCase);

            var strays = balloons
                .Where(b => !string.IsNullOrEmpty(b.FittingGuid) && !known.Contains(b.FittingGuid))
                .ToList();

            if (strays.Count > 0)
            {
                issues.Add(new ProjectIssue
                {
                    Severity = IssueSeverity.Warning,
                    Code = "BALLOON-STRAY",
                    Title = $"{strays.Count} balloon(s) point to a fitting that no longer exists",
                    Detail = "They label fittings that have been removed from the Fitting Manager, so the numbers " +
                             "on them mean nothing: " +
                             string.Join(", ", strays.Take(6).Select(b => $"{b.Container} {b.Position}")) +
                             (strays.Count > 6 ? $" … and {strays.Count - 6} more" : "") + ".",
                    HowToFix = "Delete those balloons on the drawing, or add the fittings back to the Fitting Manager."
                });
            }
        }

        /// <summary>Ba loại lệch giữa database và bản vẽ.</summary>
        private static void CheckDatabaseVsDrawing(FittingBomDatabase db, List<FittingSummary> fittings,
                                                   List<ProjectIssue> issues)
        {
            var inDrawing = fittings
                .GroupBy(f => KeyOf(f.PartId, f.VaultName), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var inDb = db.Items
                .GroupBy(i => KeyOf(i.PartId, i.VaultName), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            foreach (var kv in inDb)
            {
                FittingSummary f;
                if (!inDrawing.TryGetValue(kv.Key, out f))
                {
                    issues.Add(new ProjectIssue
                    {
                        Severity = IssueSeverity.Error,
                        Code = "DB-MISSING",
                        Title = "In the database but gone from the drawing",
                        Detail = $"\"{kv.Value.VaultName}\" ({kv.Value.PartId}) is saved in the database but is no " +
                                 "longer in this drawing. The project BOM still counts it.",
                        HowToFix = "Either put the fitting back in the drawing, or scan the affected " +
                                   "Panel/Detail again and press Save To DB to drop it from the database.",
                        PartId = kv.Value.PartId,
                        VaultName = kv.Value.VaultName
                        // Không có BlockGuids: fitting không còn trên bản vẽ nên không zoom tới được.
                    });
                    continue;
                }

                if (f.OrderNo != kv.Value.OrderNo)
                {
                    issues.Add(new ProjectIssue
                    {
                        Severity = IssueSeverity.Warning,
                        Code = "DB-ORDER",
                        Title = "Position number changed since the last save",
                        Detail = $"\"{f.VaultName}\": database has {kv.Value.OrderNo:D3}, the drawing now says " +
                                 $"{(f.OrderNo > 0 ? f.OrderNo.ToString("D3", CultureInfo.InvariantCulture) : "(none)")}. " +
                                 "Positions inside panels are derived from this, so the saved numbers are stale.",
                        HowToFix = "Export BOM → scan the affected Panel/Detail again → Save To DB.",
                        PartId = f.PartId,
                        VaultName = f.VaultName,
                        BlockGuids = f.BlockGuids
                    });
                }
            }

            var notSaved = inDrawing.Where(kv => !inDb.ContainsKey(kv.Key)).Select(kv => kv.Value).ToList();
            if (notSaved.Count > 0)
            {
                issues.Add(new ProjectIssue
                {
                    Severity = IssueSeverity.Warning,
                    Code = "DB-NOTSAVED",
                    Title = $"{notSaved.Count} fitting(s) are not in the database yet",
                    Detail = "They are: " + string.Join(", ", notSaved.Take(8).Select(f => f.VaultName)) +
                             (notSaved.Count > 8 ? $" … and {notSaved.Count - 8} more" : "") +
                             ". They will be missing from the project BOM.",
                    HowToFix = "Export BOM → scan the Panel/Detail that holds them → Save To DB.",
                    BlockGuids = notSaved.SelectMany(f => f.BlockGuids).Distinct().ToList()
                });
            }
        }

        /// <summary>Container đã lưu nhưng không có fitting nào — gần như luôn là quét nhầm.</summary>
        private static void CheckEmptyContainers(FittingBomDatabase db, List<ProjectIssue> issues)
        {
            foreach (BomContainer c in db.Containers.Where(c => c.Lines.Count == 0))
            {
                issues.Add(new ProjectIssue
                {
                    Severity = IssueSeverity.Info,
                    Code = "DB-EMPTY",
                    Title = $"{c.Kind} \"{c.Name}\" holds no fitting",
                    Detail = "It is saved in the database but contains nothing, so it adds nothing to the BOM.",
                    HowToFix = "Scan it again if that is wrong; otherwise you can ignore this.",
                    Container = c.Name
                });
            }
        }
        #endregion

        #region Đọc dữ liệu
        /// <summary>Bản tóm tắt một fitting — gom mọi view block về một dòng.</summary>
        private class FittingSummary
        {
            public string FittingGuid = "";
            public string PartId = "";
            public string VaultName = "";
            public string BomType = "";
            public int OrderNo;
            public bool IsLabeled;
            public List<string> BlockGuids = new List<string>();
        }

        private static List<FittingRecord> ReadNod(Document doc)
        {
            using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                List<FittingRecord> all = FittingCatalogStore.ReadAll(tr, doc.Database).ToList();
                tr.Commit();
                return all;
            }
        }

        /// <summary>Gom record theo FittingGuid — một fitting có nhiều view block.</summary>
        private static List<FittingSummary> GroupFittings(List<FittingRecord> records)
        {
            return records
                .Where(r => r != null)
                .GroupBy(r => string.IsNullOrEmpty(r.FittingGuid) ? KeyOf(r.PartCompleteId, r.FileName) : r.FittingGuid,
                         StringComparer.OrdinalIgnoreCase)
                .Select(g => new FittingSummary
                {
                    FittingGuid = g.First().FittingGuid ?? "",
                    PartId = g.First().PartCompleteId ?? "",
                    VaultName = g.First().FileName ?? "",
                    BomType = g.First().BomType ?? "",
                    OrderNo = ParseOrder(g.First().Position),
                    // Chỉ cần MỘT view được gắn là cả fitting coi như đã có balloon (user chốt).
                    IsLabeled = g.Any(r => r.IsLabeled),
                    BlockGuids = g.Select(r => r.BlockGuid).Where(b => !string.IsNullOrEmpty(b)).Distinct().ToList()
                })
                .ToList();
        }

        /// <summary>Khoá đối chiếu: Part ID, thiếu thì lùi về Vault Name — cùng quy tắc với bảng trên bản vẽ.</summary>
        private static string KeyOf(string partId, string vaultName)
            => !string.IsNullOrWhiteSpace(partId) ? partId : (vaultName ?? "");

        private static int ParseOrder(string position)
        {
            int n;
            return int.TryParse((position ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)
                ? n : 0;
        }
        #endregion
    }
}
