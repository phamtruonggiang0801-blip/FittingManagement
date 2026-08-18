using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement;
using MCG_FittingManagement.Utilities;
using MCG_FittingManagement.Utilities.FittingManagement;
using Microsoft.Win32;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>Một dòng tổng hợp trên grid tab Database — gom theo container.</summary>
    public class DatabaseRow
    {
        public string Item { get; set; }
        public string Kind { get; set; }
        public string Name { get; set; }
        public int Multiplier { get; set; }
        public int LineCount { get; set; }
        public int TotalQty { get; set; }
        public string SourceFile { get; set; }

        /// <summary>Container này trùng tên với container ở file khác — tô đỏ để leader biết mà quyết.</summary>
        public bool HasConflict { get; set; }
        public string ConflictNote { get; set; } = "";
    }

    /// <summary>
    /// Tab "Database" — đọc và GỘP các file <c>db_*.json</c> để tổng hợp BOM cho cả dự án.
    ///
    /// **Vì sao cần** (user chốt 2026-08-14B): nhiều người cùng làm một dự án, mỗi người phụ trách một
    /// số bản vẽ; leader cần gộp lại để ra BOM tổng.
    ///
    /// Tab này KHÔNG đọc bản vẽ nào — nó chỉ làm việc với file trên đĩa, nên dùng được cả khi không mở
    /// bản vẽ nào. Gộp xong thì mọi form export đều là **pivot trên một fact table duy nhất**
    /// (<see cref="BomPivotBuilder"/>), Item ("T"/"Z") chỉ là một chiều của pivot.
    /// </summary>
    public partial class DatabaseView : UserControl
    {
        private const string LOG_PREFIX = "[DatabaseView]";

        private readonly IFittingBomDatabaseService _service = new FittingBomDatabaseService();

        /// <summary>Các file đang gộp. Dùng List có thứ tự để lần merge sau cho kết quả y hệt.</summary>
        private readonly List<string> _files = new List<string>();

        private BomMergeResult _merged = new BomMergeResult();

        public DatabaseView()
        {
            InitializeComponent();
        }

        private void BtnOpenFiles_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Open fitting BOM database",
                Filter = "Fitting BOM database (db_*.json)|db_*.json|JSON file (*.json)|*.json",
                Multiselect = true
            };
            if (dlg.ShowDialog() != true) return;

            AddFiles(dlg.FileNames);
        }

        /// <summary>
        /// Thêm mọi <c>db_*.json</c> trong một thư mục. Dùng OpenFileDialog trỏ vào thư mục thay cho
        /// FolderBrowserDialog của WinForms — tránh kéo thêm tham chiếu System.Windows.Forms chỉ để
        /// chọn thư mục.
        /// </summary>
        private void BtnAddFolder_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Pick any file inside the folder to add",
                Filter = "Fitting BOM database (db_*.json)|db_*.json|All files (*.*)|*.*",
                CheckFileExists = false,
                FileName = "select folder"
            };
            if (dlg.ShowDialog() != true) return;

            string folder = Path.GetDirectoryName(dlg.FileName);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                SetStatus("That folder does not exist.");
                return;
            }

            string[] found = Directory.GetFiles(folder, FittingBomDatabaseService.FILE_PREFIX + "*.json");
            if (found.Length == 0)
            {
                SetStatus($"No {FittingBomDatabaseService.FILE_PREFIX}*.json file in {folder}.");
                return;
            }

            AddFiles(found);
        }

        private void AddFiles(IEnumerable<string> paths)
        {
            int added = 0;
            foreach (string p in paths)
            {
                if (_files.Any(f => string.Equals(f, p, StringComparison.OrdinalIgnoreCase))) continue;
                _files.Add(p);
                added++;
            }

            LstFiles.ItemsSource = null;
            LstFiles.ItemsSource = _files;

            Reload(added);
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            _files.Clear();
            _merged = new BomMergeResult();
            LstFiles.ItemsSource = null;
            GridContainers.ItemsSource = null;
            SetStatus("Cleared.");
        }

        /// <summary>Gộp lại từ đầu mỗi khi danh sách file đổi — merge là hàm thuần, chạy lại rất rẻ.</summary>
        private void Reload(int justAdded)
        {
            try
            {
                _merged = _service.Merge(_files);
                BindGrid();

                var notes = new List<string>();
                if (_merged.Conflicts.Count > 0)
                    notes.Add($"{_merged.Conflicts.Count} container(s) declared in more than one file (in red)");
                if (_merged.Errors.Count > 0)
                    notes.Add($"{_merged.Errors.Count} file(s) could not be read");

                SetStatus($"{_files.Count} file(s), {_merged.Rows.Count} row(s)" +
                          (justAdded > 0 ? $" (+{justAdded} file)" : "") + "." +
                          (notes.Count > 0 ? "  ⚠ " + string.Join("; ", notes) + "." : ""));

                if (_merged.Conflicts.Count > 0) ShowConflictDialog();
            }
            catch (Exception ex)
            {
                SetStatus("Merge failed.");
                MessageBox.Show(FittingErrorText.Describe(ex), "Merge failed",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BindGrid()
        {
            var conflictByName = _merged.Conflicts
                .GroupBy(c => c.ContainerKind + "|" + c.ContainerName, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var rows = _merged.Rows
                .GroupBy(r => new { r.Item, r.ContainerKind, r.ContainerName })
                .Select(g =>
                {
                    string key = g.Key.ContainerKind + "|" + g.Key.ContainerName;
                    BomMergeConflict conflict;
                    bool hasConflict = conflictByName.TryGetValue(key, out conflict);

                    return new DatabaseRow
                    {
                        Item = g.Key.Item,
                        Kind = g.Key.ContainerKind,
                        Name = g.Key.ContainerName,
                        Multiplier = g.First().Multiplier,
                        LineCount = g.Count(),
                        TotalQty = g.Sum(r => r.Qty),
                        SourceFile = g.First().SourceFile,
                        HasConflict = hasConflict,
                        ConflictNote = hasConflict
                            ? $"Also declared in another file — kept {Path.GetFileName(conflict.ResolvedFile)} " +
                              $"(the newer one). Check both before exporting."
                            : ""
                    };
                })
                .OrderBy(r => r.Item, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Kind, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Kind == BomContainerKind.Detail ? 0 : 1)
                .ThenBy(r => r.Name, FittingDetailName.Comparer)
                .ToList();

            GridContainers.ItemsSource = rows;
        }

        /// <summary>
        /// Container trùng tên giữa 2 file — bày ra cả hai bên kèm timestamp để leader tự quyết
        /// (user chốt 2026-08-14C: *"cảnh báo hiển thị cửa sổ hai bên để so sánh có timestamp, leader
        /// sẽ quyết"*). Mặc định đang giữ bản MỚI HƠN; muốn khác thì bỏ bớt file rồi gộp lại.
        /// </summary>
        private void ShowConflictDialog()
        {
            string detail = string.Join("\n\n", _merged.Conflicts.Take(8).Select(c =>
                $"{c.ContainerKind} \"{c.ContainerName}\"\n" +
                $"   A: {Path.GetFileName(c.FileA)}  ·  {Fmt(c.ModifiedA)}  ·  {c.LinesA} fitting\n" +
                $"   B: {Path.GetFileName(c.FileB)}  ·  {Fmt(c.ModifiedB)}  ·  {c.LinesB} fitting\n" +
                $"   → keeping {Path.GetFileName(c.ResolvedFile)} (newer)"));

            if (_merged.Conflicts.Count > 8)
                detail += $"\n\n… and {_merged.Conflicts.Count - 8} more";

            MessageBox.Show(
                $"{_merged.Conflicts.Count} container(s) are declared in more than one file:\n\n{detail}\n\n" +
                "The newer one is used and the older one is ignored — quantities are NOT added up.\n" +
                "If that is not what you want, remove one of the files and merge again.",
                "Same container in several files", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private static string Fmt(DateTime t)
            => t == DateTime.MinValue ? "(no date)" : t.ToString("yyyy-MM-dd HH:mm");

        private void BtnExportExcel_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_merged.Rows.Count == 0) { SetStatus("Nothing to export — open a database first."); return; }

                var dlg = new SaveFileDialog
                {
                    Title = "Export merged BOM",
                    Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                    FileName = $"FittingBOM_{DateTime.Now:yyyyMMdd_HHmm}.xlsx"
                };
                if (dlg.ShowDialog() != true) return;

                List<XlsxSheet> sheets = BomPivotBuilder.BuildWorkbook(_merged.Rows);
                XlsxWriter.Write(dlg.FileName, sheets);

                SetStatus($"Exported {sheets.Count} sheet(s) to {Path.GetFileName(dlg.FileName)}.");
                MessageBox.Show($"Export done!\n\n{dlg.FileName}", "Done",
                                MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                SetStatus("Export failed.");
                MessageBox.Show(FittingErrorText.Describe(ex), "Export failed",
                                MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SetStatus(string text)
        {
            TxtStatus.Text = text;
            Debug.WriteLine($"{LOG_PREFIX} {text}");
        }
    }
}
