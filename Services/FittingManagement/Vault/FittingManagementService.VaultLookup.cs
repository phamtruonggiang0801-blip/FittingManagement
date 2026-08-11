using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// Tra cứu Vault theo mã CAS lấy từ TÊN BLOCK để điền sẵn thông tin fitting khi "Add from CAD" —
    /// user không phải gõ tay Part Number / Title / Description nữa.
    /// Chỉ điền vào field đang TRỐNG: block Inventor/legacy đã mang sẵn attribute thì dữ liệu trên block
    /// mới là nguồn đúng, không được để Vault ghi đè.
    /// Vault không kết nối được / không tìm thấy CAS → im lặng bỏ qua, user nhập tay như cũ.
    /// </summary>
    public partial class FittingManagementService
    {
        #region Fields
        /// <summary>Mã CAS trong tên block, vd "CAS-0057372 - fv" → "CAS-0057372".</summary>
        private static readonly Regex CasPattern = new Regex(@"(?i)CAS-\d{7}", RegexOptions.Compiled);
        #endregion

        #region Public Methods
        /// <summary>
        /// Điền thông tin từ Vault cho các fitting vừa pick từ CAD (theo mã CAS trong BlockName).
        /// Trả về số item được điền thêm ít nhất 1 field.
        /// </summary>
        public int EnrichItemsFromVault(IList<CatalogItem> items)
        {
            if (items == null || items.Count == 0) return 0;

            // Gom CAS phân biệt — nhiều view (fv/sv/tv) cùng 1 CAS chỉ tra Vault MỘT lần.
            var casByItem = new Dictionary<CatalogItem, string>();
            foreach (var it in items)
            {
                if (it == null || string.IsNullOrEmpty(it.BlockName)) continue;
                var m = CasPattern.Match(it.BlockName);
                if (m.Success) casByItem[it] = m.Value.ToUpperInvariant();
            }

            var distinctCas = casByItem.Values.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (distinctCas.Count == 0)
            {
                FileLogger.Log(LOG_PREFIX, "VAULT LOOKUP: không block nào có mã CAS trong tên — bỏ qua.");
                return 0;
            }

            IVaultDirectService vault = null;
            try
            {
                vault = new VaultDirectService();
                if (!TrySignIn(vault))
                {
                    FileLogger.Log(LOG_PREFIX, "VAULT LOOKUP: không đăng nhập được Vault — user sẽ nhập tay.");
                    return 0;
                }

                // CAS → thông tin tìm được (null = đã tra và KHÔNG thấy, khỏi tra lại).
                var hitByCas = new Dictionary<string, VaultFileHit>(StringComparer.OrdinalIgnoreCase);
                var sw = Stopwatch.StartNew();
                foreach (string cas in distinctCas)
                    hitByCas[cas] = FindBestHit(vault, cas);
                sw.Stop();

                int found = hitByCas.Count(kv => kv.Value != null);
                FileLogger.Log(LOG_PREFIX,
                    $"VAULT LOOKUP: tra {distinctCas.Count} mã CAS trong {sw.ElapsedMilliseconds} ms — thấy {found}, không thấy {distinctCas.Count - found}.");

                int enriched = 0;
                foreach (var kv in casByItem)
                {
                    if (!hitByCas.TryGetValue(kv.Value, out VaultFileHit hit) || hit == null) continue;
                    if (ApplyHit(kv.Key, hit)) enriched++;
                }

                FileLogger.Log(LOG_PREFIX, $"VAULT LOOKUP: điền được thông tin cho {enriched}/{items.Count} fitting.");
                return enriched;
            }
            catch (Exception ex)
            {
                // Tra Vault chỉ là tiện ích — hỏng thì vẫn cho user nhập tay, KHÔNG chặn Add from CAD.
                FileLogger.LogException(LOG_PREFIX, "EnrichItemsFromVault (non-fatal)", ex);
                return 0;
            }
            finally
            {
                try { vault?.Dispose(); } catch { }
            }
        }
        #endregion

        #region Private Methods
        /// <summary>Kết nối + đăng nhập Vault. False nếu chưa cấu hình hoặc user huỷ dialog đăng nhập.</summary>
        private bool TrySignIn(IVaultDirectService vault)
        {
            try
            {
                if (vault.IsSignedIn) return true;
                var conn = vault.AutoDetectConnection();
                if (conn == null)
                {
                    Debug.WriteLine($"{LOG_PREFIX} Vault: không đọc được LoginHistory.xml (chưa từng đăng nhập Vault Explorer?).");
                    return false;
                }
                return vault.EnsureSignedIn(conn);
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, "TrySignIn (non-fatal)", ex);
                return false;
            }
        }

        /// <summary>
        /// Tìm file .idw khớp mã CAS nhất. SearchFiles khớp GẦN ĐÚNG nên có thể trả nhiều file cùng chứa
        /// chuỗi CAS (vd CAS-0057372_old.idw) — ưu tiên tên trùng khít trước.
        /// </summary>
        private VaultFileHit FindBestHit(IVaultDirectService vault, string cas)
        {
            try
            {
                var hits = vault.SearchFiles(cas, ".idw", 20);
                if (hits == null || hits.Count == 0) return null;

                string exact = cas + ".idw";
                return hits.FirstOrDefault(h => string.Equals(h.Name, exact, StringComparison.OrdinalIgnoreCase))
                    ?? hits.FirstOrDefault(h => (h.Name ?? "").StartsWith(cas, StringComparison.OrdinalIgnoreCase))
                    ?? hits[0];
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, $"SearchFiles '{cas}' (non-fatal)", ex);
                return null;
            }
        }

        /// <summary>
        /// Đổ dữ liệu Vault vào item — CHỈ field đang trống. Trả true nếu có ít nhất 1 field được điền.
        /// </summary>
        private bool ApplyHit(CatalogItem item, VaultFileHit hit)
        {
            bool changed = false;
            changed |= FillIfEmpty(() => item.PartNumber, v => item.PartNumber = v, hit.PartNumber);
            changed |= FillIfEmpty(() => item.Title, v => item.Title = v, hit.Title);
            changed |= FillIfEmpty(() => item.Description, v => item.Description = v, hit.Description);
            changed |= FillIfEmpty(() => item.Revision, v => item.Revision = v, hit.Revision);
            changed |= FillIfEmpty(() => item.Designer, v => item.Designer = v, hit.Author);

            if (changed)
            {
                item.Source = "Vault";
                Debug.WriteLine($"{LOG_PREFIX} Vault → '{item.BlockName}': PartNumber='{item.PartNumber}', Title='{item.Title}'.");
            }
            return changed;
        }

        private static bool FillIfEmpty(Func<string> get, Action<string> set, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            if (!string.IsNullOrWhiteSpace(get())) return false;   // giữ dữ liệu đã có trên block
            set(value.Trim());
            return true;
        }
        #endregion
    }
}
