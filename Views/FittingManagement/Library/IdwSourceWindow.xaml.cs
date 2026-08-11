using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement;
using MCG_FittingManagement.Utilities;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>
    /// 1 dòng trên grid chọn nguồn .idw — có thể là file Local đã browse, hoặc kết quả search Vault.
    /// </summary>
    public class IdwRow
    {
        public string Source { get; set; }          // "Vault" | "Local"
        public bool IsLocal { get; set; }
        public string LocalPath { get; set; }        // chỉ Local
        public long MasterId { get; set; }           // chỉ Vault

        public string Name { get; set; }
        public string PartNumber { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string Revision { get; set; }
        public string Author { get; set; }

        public long VersionNumber { get; set; }
        public long FileSizeBytes { get; set; }

        public string VersionDisplay => IsLocal ? "" : (VersionNumber > 0 ? $"v{VersionNumber}" : "");
        public string SizeDisplay
        {
            get
            {
                if (FileSizeBytes <= 0) return "";
                double kb = FileSizeBytes / 1024.0;
                return kb < 1024 ? $"{kb:0.#} KB" : $"{kb / 1024.0:0.#} MB";
            }
        }

        public static IdwRow FromVault(VaultFileHit h) => new IdwRow
        {
            Source = "Vault",
            IsLocal = false,
            MasterId = h.MasterId,
            Name = h.Name,
            PartNumber = h.PartNumber,
            Title = h.Title,
            Description = h.Description,
            Revision = h.Revision,
            Author = h.Author,
            VersionNumber = h.VersionNumber,
            FileSizeBytes = h.FileSizeBytes
        };

        public static IdwRow FromLocal(string path)
        {
            long size = 0;
            try { if (File.Exists(path)) size = new FileInfo(path).Length; } catch { }
            return new IdwRow
            {
                Source = "Local",
                IsLocal = true,
                LocalPath = path,
                Name = Path.GetFileName(path),
                FileSizeBytes = size
            };
        }
    }

    /// <summary>
    /// Cửa sổ chọn nguồn file .idw cho "Add from Inventor" — GỘP Local + Vault trong 1 grid duy nhất:
    /// gõ từ khoá (hỗ trợ wildcard) để search trực tiếp trên Vault (kể cả chưa get local) và/hoặc bấm
    /// "Add Local .idw..." để thêm file trên máy. Chọn dòng → Import. Vault rows sẽ được tải về thư mục
    /// cache tạm trước khi trả về. Kết quả qua <see cref="SelectedIdwPaths"/> (chỉ hợp lệ khi DialogResult == true).
    /// </summary>
    public partial class IdwSourceWindow : Window
    {
        private const string LOG_PREFIX = "[IdwSourceWindow]";

        /// <summary>Danh sách đường dẫn .idw (local hoặc đã tải từ Vault) để import.</summary>
        public string[] SelectedIdwPaths { get; private set; } = new string[0];

        private readonly ObservableCollection<IdwRow> _rows = new ObservableCollection<IdwRow>();

        // Vault service tạo lazy khi user Search lần đầu; dispose khi đóng cửa sổ.
        private IVaultDirectService _vault;

        // Thư mục cache tạm cho file tải từ Vault (input transient của import).
        private static string VaultCacheDir =>
            Path.Combine(Path.GetTempPath(), "MCG_FittingManagement", "VaultCache");

        public IdwSourceWindow()
        {
            InitializeComponent();
            GridResults.ItemsSource = _rows;
            this.Closed += (_, __) => _vault?.Dispose();
        }

        // =========================================================
        // LOCAL — thêm file .idw có sẵn trên máy vào grid
        // =========================================================
        private void BtnBrowseLocal_Click(object sender, RoutedEventArgs e)
        {
            var ofd = new OpenFileDialog
            {
                Title = "Select Inventor Drawing Files (.idw)",
                Filter = "Inventor Drawing (*.idw)|*.idw",
                Multiselect = true
            };
            if (ofd.ShowDialog() != true) return;

            int added = 0;
            foreach (var f in ofd.FileNames)
            {
                if (_rows.Any(r => r.IsLocal && string.Equals(r.LocalPath, f, StringComparison.OrdinalIgnoreCase)))
                    continue;
                _rows.Add(IdwRow.FromLocal(f));
                added++;
            }
            TxtStatus.Text = added > 0 ? $"Added {added} local file(s)." : "No new local files added.";
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            _rows.Clear();
            TxtStatus.Text = "";
        }

        // =========================================================
        // VAULT — search
        // =========================================================
        private void TxtVaultSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) BtnVaultSearch_Click(sender, e);
        }

        private async void BtnVaultSearch_Click(object sender, RoutedEventArgs e)
        {
            string keyword = (TxtVaultSearch.Text ?? "").Trim();
            if (string.IsNullOrEmpty(keyword))
            {
                TxtStatus.Text = "Enter a search keyword first.";
                return;
            }

            // Sign-in phải trên UI thread (VDF có thể bật dialog WinForms).
            if (!EnsureVaultSignedIn())
            {
                TxtStatus.Text = "Cannot sign in to Vault. Open Vault Explorer and sign in once, then try again.";
                return;
            }

            SetBusy(true, "Searching Vault...");
            try
            {
                var vault = _vault;
                List<VaultFileHit> hits = await Task.Run(() => vault.SearchFiles(keyword, ".idw", 200));

                // Xoá các dòng Vault cũ, GIỮ dòng Local đã thêm.
                for (int i = _rows.Count - 1; i >= 0; i--)
                    if (!_rows[i].IsLocal) _rows.RemoveAt(i);

                foreach (var h in hits) _rows.Add(IdwRow.FromVault(h));

                // Không tìm thấy → nhắc luôn giới hạn "khớp từ ĐẦU tên": nguyên nhân phổ biến nhất là user
                // gõ phần đuôi mã (vd '*372'), Vault không bao giờ tìm ra kiểu đó.
                TxtStatus.Text = hits.Count == 0
                    ? "No matching .idw on Vault. Vault matches from the START of the name — type the CAS code or its full number (e.g. '0057372' or '57372'), not a trailing fragment."
                    : $"{hits.Count} Vault result(s). Select rows and click Import.";
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, "BtnVaultSearch_Click", ex);
                TxtStatus.Text = $"Vault search error: {ex.Message}";
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        /// <summary>Tạo service + sign-in (UI thread). True nếu sẵn sàng gọi Search/Download.</summary>
        private bool EnsureVaultSignedIn()
        {
            try
            {
                if (_vault == null) _vault = new VaultDirectService();
                if (_vault.IsSignedIn) return true;

                var conn = _vault.AutoDetectConnection();
                if (conn == null)
                {
                    TxtStatus.Text = "Vault config not found (LoginHistory.xml). Sign in via Vault Explorer once.";
                    return false;
                }
                return _vault.EnsureSignedIn(conn);
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, "EnsureVaultSignedIn", ex);
                TxtStatus.Text = $"Vault connection error: {ex.Message}";
                return false;
            }
        }

        // =========================================================
        // IMPORT — gom Local + tải Vault về cache
        // =========================================================
        private async void BtnImport_Click(object sender, RoutedEventArgs e)
        {
            var selected = GridResults.SelectedItems.Cast<IdwRow>().ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("Select at least one row.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var localPaths = selected.Where(r => r.IsLocal && !string.IsNullOrEmpty(r.LocalPath))
                                     .Select(r => r.LocalPath).ToList();
            var vaultRows = selected.Where(r => !r.IsLocal && r.MasterId != 0).ToList();

            var okPaths = new List<string>(localPaths);
            var fails = new List<string>();

            if (vaultRows.Count > 0)
            {
                if (!EnsureVaultSignedIn())
                {
                    MessageBox.Show("Cannot sign in to Vault.", "Notice", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                SetBusy(true, $"Downloading {vaultRows.Count} file(s) from Vault...");
                try
                {
                    Directory.CreateDirectory(VaultCacheDir);
                    var vault = _vault;
                    await Task.Run(() =>
                    {
                        foreach (var row in vaultRows)
                        {
                            string localPath = Path.Combine(VaultCacheDir, row.Name);
                            var r = vault.DownloadByMasterId(row.MasterId, localPath);
                            if (r.IsSuccess && File.Exists(localPath)) okPaths.Add(localPath);
                            else fails.Add($"{row.Name}: {r.Message}");
                        }
                    });
                }
                catch (Exception ex)
                {
                    FileLogger.LogException(LOG_PREFIX, "BtnImport_Click(Vault)", ex);
                    fails.Add($"(exception) {ex.Message}");
                }
                finally
                {
                    SetBusy(false, null);
                }
            }

            if (okPaths.Count == 0)
            {
                MessageBox.Show("No file could be prepared for import.\n\n" + string.Join("\n", fails.Take(8)),
                    "Add from Inventor", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (fails.Count > 0)
            {
                MessageBox.Show($"Ready to import {okPaths.Count} file(s). {fails.Count} failed:\n\n" +
                    string.Join("\n", fails.Take(8)), "Add from Inventor", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            SelectedIdwPaths = okPaths.Distinct().ToArray();
            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void SetBusy(bool busy, string status)
        {
            Mouse.OverrideCursor = busy ? Cursors.AppStarting : null;
            BtnImport.IsEnabled = !busy;
            BtnVaultSearch.IsEnabled = !busy;
            BtnBrowseLocal.IsEnabled = !busy;
            if (status != null) TxtStatus.Text = status;
        }
    }
}
