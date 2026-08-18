using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>Vì sao không lấy được số cho balloon.</summary>
    public enum BalloonResolveStatus
    {
        Ok,
        /// <summary>Đối tượng vừa pick không thuộc fitting nào đã đăng ký.</summary>
        NoFitting,
        /// <summary>Không suy ra được block Panel/Detail bao quanh fitting.</summary>
        NoContainer,
        /// <summary>Có container nhưng chưa Save To DB cho nó.</summary>
        NotInDatabase,
        /// <summary>Container tra ra KHÁC với container đang chọn trên palette.</summary>
        ContainerMismatch,
        /// <summary>Fitting đã có balloon rồi (<see cref="FittingRecord.IsLabeled"/>).</summary>
        AlreadyLabeled
    }

    /// <summary>Kết quả tra số balloon cho một lần pick.</summary>
    public class BalloonResolveResult
    {
        public BalloonResolveStatus Status { get; set; } = BalloonResolveStatus.NoFitting;

        public string FittingGuid { get; set; } = "";
        public string PartId { get; set; } = "";
        public string VaultName { get; set; } = "";

        /// <summary>Panel/Detail suy được từ hình học (block bao quanh fitting).</summary>
        public string ContainerName { get; set; } = "";
        public string ContainerKind { get; set; } = "";

        /// <summary>Số sẽ in lên balloon. Chỉ có nghĩa khi <see cref="Status"/> = Ok.</summary>
        public string Position { get; set; } = "";

        /// <summary>Thông báo tiếng Anh hiển thị cho user.</summary>
        public string Message { get; set; } = "";
    }

    /// <summary>
    /// Tra số Position cho balloon **từ DATABASE**, không đọc attribute nữa.
    ///
    /// User chốt 2026-08-14M/N:
    /// > *"khi đánh balloon, sẽ kiểm tra fitting guid nào, ở panel case hay hull case, có guid gì, và
    /// > position tương ứng là bao nhiêu từ đó mới đính balloon… Luôn đảm bảo chuẩn one source of
    /// > truth là database"*
    /// > *"khi đánh balloon sẽ bắt được fitting đó nằm trong block nào để kiểm tra dropdown list có
    /// > đúng panel đó hay không, nếu không cảnh báo để người dùng chọn panel đó"*
    ///
    /// Trình tự:
    /// <code>
    ///   1. Từ chuỗi block cha (GetNestedEntity) → tìm block MANG Xrecord fitting  → FittingGuid
    ///   2. Đi tiếp ra ngoài → tìm block khớp tên một container trong database      → Panel/Detail
    ///   3. Tra database (container, PartId)                                        → Position
    ///   4. Đối chiếu với container đang chọn trên palette; lệch ⇒ báo user chọn lại
    /// </code>
    /// </summary>
    public class FittingBalloonResolver
    {
        private const string LOG_PREFIX = "[FittingBalloonResolver]";

        private readonly IFittingBomDatabaseService _database;

        public FittingBalloonResolver(IFittingBomDatabaseService database = null)
        {
            _database = database ?? new FittingBomDatabaseService();
        }

        /// <summary>
        /// Tra số cho một lần pick.
        /// </summary>
        /// <param name="containers">
        /// Chuỗi block cha do <c>PromptNestedEntityResult.GetContainers()</c> trả về — thứ tự từ
        /// NGOÀI vào trong, nên phần tử đầu là block ngoài cùng (thường chính là Panel).
        /// </param>
        /// <param name="selectedOnPalette">Panel/Detail đang chọn ở tab Export BOM; rỗng = chưa chọn.</param>
        public BalloonResolveResult Resolve(Transaction tr, Database db, string drawingPath,
                                            ObjectId[] containers, string selectedOnPalette)
        {
            var result = new BalloonResolveResult();

            // ---- 1. Fitting nào? ----
            FittingRecord fitting = FindFitting(tr, containers);
            if (fitting == null)
            {
                result.Status = BalloonResolveStatus.NoFitting;
                result.Message = "That object does not belong to a fitting in the Fitting Manager.";
                return result;
            }

            result.FittingGuid = fitting.FittingGuid ?? "";
            result.PartId = fitting.PartCompleteId ?? "";
            result.VaultName = fitting.FileName ?? "";

            if (fitting.IsLabeled)
            {
                result.Status = BalloonResolveStatus.AlreadyLabeled;
                result.Message = $"\"{result.VaultName}\" already has a balloon — skipped.";
                return result;
            }

            // ---- 2. Nằm trong Panel/Detail nào? ----
            FittingBomDatabase database = LoadDatabase(drawingPath);
            if (database == null)
            {
                result.Status = BalloonResolveStatus.NotInDatabase;
                result.Message = "This drawing has no saved database yet — scan the panel and press Save To DB first.";
                return result;
            }

            BomContainer container = FindContainer(tr, containers, database);
            if (container == null)
            {
                result.Status = BalloonResolveStatus.NoContainer;
                result.Message = $"Could not tell which Panel/Detail \"{result.VaultName}\" belongs to. " +
                                 "Scan that panel and press Save To DB, then try again.";
                return result;
            }

            result.ContainerName = container.Name;
            result.ContainerKind = container.Kind;

            // ---- 3. Số của fitting TRONG container đó ----
            BomContainerLine line = container.Lines.FirstOrDefault(
                l => string.Equals(l.PartId ?? "", result.PartId, StringComparison.OrdinalIgnoreCase));

            if (line == null || string.IsNullOrWhiteSpace(line.Pos))
            {
                result.Status = BalloonResolveStatus.NotInDatabase;
                result.Message = $"\"{result.VaultName}\" is not recorded in {container.Kind} \"{container.Name}\". " +
                                 "Scan that panel again and press Save To DB.";
                return result;
            }

            result.Position = line.Pos;

            // ---- 4. Khớp với panel đang chọn trên palette chưa? ----
            if (!string.IsNullOrEmpty(selectedOnPalette) &&
                !string.Equals(selectedOnPalette, container.Name, StringComparison.OrdinalIgnoreCase))
            {
                result.Status = BalloonResolveStatus.ContainerMismatch;
                result.Message = $"This fitting sits in \"{container.Name}\" but the palette is showing " +
                                 $"\"{selectedOnPalette}\". Select \"{container.Name}\" in the dropdown, " +
                                 "then balloon it again.";
                return result;
            }

            result.Status = BalloonResolveStatus.Ok;
            result.Message = $"{result.VaultName} → {container.Name} position {result.Position}";

            Debug.WriteLine($"{LOG_PREFIX} {result.Message}");
            return result;
        }

        #region Private
        /// <summary>
        /// Block nào trong chuỗi cha mang Xrecord fitting. Duyệt từ TRONG ra NGOÀI (cuối mảng là
        /// block gần đối tượng pick nhất) — fitting luôn là block trong cùng có dữ liệu.
        /// </summary>
        private static FittingRecord FindFitting(Transaction tr, ObjectId[] containers)
        {
            if (containers == null) return null;

            for (int i = containers.Length - 1; i >= 0; i--)
            {
                var br = tr.GetObject(containers[i], OpenMode.ForRead) as BlockReference;
                if (br == null) continue;

                FittingRecord rec = FittingBlockXrecord.Read(tr, br.BlockTableRecord);
                if (rec != null && !string.IsNullOrEmpty(rec.FittingGuid)) return rec;
            }
            return null;
        }

        /// <summary>
        /// Block nào trong chuỗi cha khớp tên một container trong database. Duyệt từ NGOÀI vào —
        /// Panel là block bao ngoài cùng, còn fitting nằm sâu bên trong.
        ///
        /// So bằng CÙNG quy tắc đặt tên lúc scan (<c>CleanPanelName</c>) để tên trên bản vẽ và tên
        /// trong database không bao giờ lệch nhau vì tiền tố "New "/"T." hay hậu tố "_Assy".
        /// </summary>
        private static BomContainer FindContainer(Transaction tr, ObjectId[] containers, FittingBomDatabase db)
        {
            if (containers == null) return null;

            foreach (ObjectId id in containers)
            {
                var br = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                if (br == null) continue;

                string name = CleanContainerName(FittingBlockUtility.GetEffectiveName(tr, br));

                BomContainer hit = db.Containers.FirstOrDefault(
                    c => string.Equals(c.Name ?? "", name, StringComparison.OrdinalIgnoreCase));
                if (hit != null) return hit;
            }
            return null;
        }

        /// <summary>Bản sao quy tắc <c>CleanPanelName</c> của bước scan — hai bên PHẢI giống nhau.</summary>
        private static string CleanContainerName(string fullName)
        {
            string clean = (fullName ?? "").Trim();
            if (clean.StartsWith("New ", StringComparison.OrdinalIgnoreCase)) clean = clean.Substring(4).Trim();
            if (clean.StartsWith("T.", StringComparison.OrdinalIgnoreCase)) clean = clean.Substring(2).Trim();
            if (clean.EndsWith("_Assy", StringComparison.OrdinalIgnoreCase)) clean = clean.Substring(0, clean.Length - 5);
            return clean;
        }

        private FittingBomDatabase LoadDatabase(string drawingPath)
        {
            try
            {
                string path = _database.ResolveDatabasePath(drawingPath, FittingDetailRegistry.GetProjectName());
                return string.IsNullOrEmpty(path) || !File.Exists(path) ? null : _database.Load(path);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} Không đọc được database: {ex.Message}");
                return null;
            }
        }
        #endregion
    }
}
