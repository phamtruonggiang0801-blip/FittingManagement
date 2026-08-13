using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Export
{
    /// <summary>
    /// Xuất bảng Fitting Manager ra clipboard / CSV.
    /// Xem <see cref="IFittingTableExportService"/> cho vai trò và các quyết định về định dạng.
    /// </summary>
    public class FittingTableExportService : IFittingTableExportService
    {
        #region Fields

        private const string LOG_PREFIX = "[FittingTableExportService]";

        /// <summary>
        /// Cột xuất ra — NHIỀU hơn cột hiển thị trên grid (grid hẹp nên chỉ hiện 4 cột chính).
        /// Bảng xuất ra là để dùng ngoài Excel, cắt bớt dữ liệu ở đây chẳng lợi gì.
        /// </summary>
        private static readonly string[] HEADERS =
        {
            "Pos", "File Name", "Part Complete ID", "Name", "Description",
            "Mass", "Material", "Designer", "Revision", "UoM",
            "BOM Group", "Views", "Block Name"
        };

        #endregion

        #region Public Methods

        /// <summary>Dựng nội dung bảng dạng phân cách.</summary>
        public string BuildDelimitedText(IEnumerable<FittingGroup> groups, char delimiter)
        {
            List<FittingGroup> list = (groups ?? Enumerable.Empty<FittingGroup>())
                .Where(g => g != null)
                .ToList();

            var sb = new StringBuilder();
            sb.AppendLine(string.Join(delimiter.ToString(), HEADERS.Select(h => Escape(h, delimiter))));

            foreach (FittingGroup g in list)
            {
                string[] cells =
                {
                    g.Position, g.FileName, g.PartCompleteId, g.Name, g.Description,
                    g.Mass, g.Material, g.Designer, g.Revision, g.UoM,
                    FittingBomType.DisplayName(g.BomType),
                    $"{g.ViewCount} ({g.ViewTypeSummary})",
                    g.BlockName
                };
                sb.AppendLine(string.Join(delimiter.ToString(), cells.Select(c => Escape(c, delimiter))));
            }

            Debug.WriteLine($"{LOG_PREFIX} Đã dựng bảng {list.Count} dòng (delimiter='{delimiter}').");
            return sb.ToString();
        }

        /// <summary>Ghi CSV vào thư mục chỉ định, trả về đường dẫn đã ghi.</summary>
        public string ExportCsv(IEnumerable<FittingGroup> groups, string folder, string drawingName)
        {
            if (string.IsNullOrWhiteSpace(folder))
                throw new ArgumentException("Target folder is missing.", nameof(folder));
            if (!Directory.Exists(folder))
                throw new DirectoryNotFoundException($"Folder not found: {folder}");

            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu ExportCsv vào '{folder}'...");

            try
            {
                string baseName = SanitizeFileName(
                    string.IsNullOrWhiteSpace(drawingName) ? "Drawing" : drawingName);

                string path = Path.Combine(folder,
                    $"{baseName}_FittingTable_{DateTime.Now:yyyyMMdd_HHmmss}.csv");

                string content = BuildDelimitedText(groups, ',');

                // UTF8Encoding(true) = CÓ BOM. Bắt buộc, xem ghi chú ở interface.
                File.WriteAllText(path, content, new UTF8Encoding(true));

                Debug.WriteLine($"{LOG_PREFIX} ExportCsv THÀNH CÔNG — {path}");
                return path;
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
        /// Bọc ô theo luật CSV (RFC 4180): có dấu phân cách, dấu nháy kép hoặc xuống dòng thì
        /// bọc trong nháy kép và nhân đôi nháy kép bên trong.
        ///
        /// Cần thật sự — cột Description thường xuyên chứa dấu phẩy
        /// ("Blade 30.0, Double, One Level, Low Sweep"), không escape là lệch cột toàn bảng.
        /// </summary>
        private static string Escape(string value, char delimiter)
        {
            string v = value ?? "";

            bool needsQuote = v.IndexOf(delimiter) >= 0
                              || v.IndexOf('"') >= 0
                              || v.IndexOf('\n') >= 0
                              || v.IndexOf('\r') >= 0;

            return needsQuote ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
        }

        /// <summary>Bỏ ký tự không hợp lệ trong tên file để tên bản vẽ lạ không làm hỏng lần ghi.</summary>
        private static string SanitizeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name;
        }

        #endregion
    }
}
