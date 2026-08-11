using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
                    $"VAULT LOOKUP: tra {distinctCas.Count} mã CAS trong {sw.ElapsedMilliseconds} ms — thấy {found}, không thấy {distinctCas.Count - found}.\n" +
                    "  File dùng để lấy thông tin: " +
                    string.Join(", ", hitByCas.Where(kv => kv.Value != null).Select(kv => $"{kv.Key}→{kv.Value.Name}")));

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
        /// Thứ tự ưu tiên loại file khi lấy thông tin fitting: MODEL trước, bản vẽ sau.
        /// Part Number / Mass là iProperty của MODEL (.ipt/.iam); .idw chỉ là bản vẽ nên property của nó
        /// thường rỗng hoặc là của bản vẽ chứ không phải của chi tiết. Cùng lý do với Add from Inventor —
        /// luồng đó đọc Referenced Model (IPT/IAM) chứ không đọc iProperties của drawing.
        /// </summary>
        private static readonly string[] ExtPriority = { ".ipt", ".iam", ".idw" };

        /// <summary>
        /// Tìm file khớp mã CAS nhất để lấy thông tin. Tìm MỘT lượt không lọc đuôi (rẻ hơn tra riêng từng
        /// đuôi), rồi tự xếp hạng.
        /// Quy tắc xếp hạng — TÊN TRÙNG KHÍT quan trọng hơn loại file:
        ///   1. Tên (bỏ đuôi) == mã CAS  → trong nhóm này chọn theo <see cref="ExtPriority"/>.
        ///   2. Tên bắt đầu bằng mã CAS  → cũng chọn theo ExtPriority.
        ///   3. Không có gì khớp kiểu trên → lấy kết quả đầu.
        /// Nếu xếp theo đuôi TRƯỚC thì fitting dạng cụm (CAS-xxx.iam) sẽ bị chi tiết con
        /// (CAS-xxx-01.ipt) chiếm chỗ chỉ vì .ipt đứng trước .iam — nên tên phải xét trước.
        /// </summary>
        private VaultFileHit FindBestHit(IVaultDirectService vault, string cas, bool modelsOnly = false)
        {
            try
            {
                // extFilter rỗng = không lọc đuôi (xem IVaultDirectService.SearchFiles) — cần .ipt/.iam
                // chứ không chỉ .idw.
                // maxResults nhỏ: mỗi kết quả đều phải lấy property từ Vault, lấy 50 dòng rồi bỏ đi 48
                // là tự làm chậm. Tên tra là mã CAS đầy đủ nên số file khớp vốn rất ít.
                var hits = vault.SearchFiles(cas, "", 12);
                if (hits == null || hits.Count == 0) return null;

                // modelsOnly: chỉ nhận .ipt/.iam. Dùng khi đã có sẵn property của .idw nhưng biết chúng
                // SAI (là của bản vẽ) — lấy nhầm .idw lần nữa thì vô nghĩa.
                if (modelsOnly)
                {
                    hits = hits.Where(h => IsModelFileName(h.Name)).ToList();
                    if (hits.Count == 0) return null;
                }

                var exactName = hits.Where(h => IsBaseNameEqual(h.Name, cas)).ToList();
                if (exactName.Count > 0) return PickByExtension(exactName);

                var startsWith = hits.Where(h => (h.Name ?? "").StartsWith(cas, StringComparison.OrdinalIgnoreCase)).ToList();
                if (startsWith.Count > 0) return PickByExtension(startsWith);

                return hits[0];
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, $"SearchFiles '{cas}' (non-fatal)", ex);
                return null;
            }
        }

        /// <summary>Tên file là model (.ipt/.iam)?</summary>
        private static bool IsModelFileName(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return false;
            return fileName.EndsWith(".ipt", StringComparison.OrdinalIgnoreCase)
                || fileName.EndsWith(".iam", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Lấy iProperties của MODEL từ Vault cho các bản vẽ mà Inventor KHÔNG mở được model
        /// (thường vì file .ipt/.iam chưa được get từ Vault về máy — chỉ có .idw ở local).
        /// Không tải model về, chỉ đọc property Vault đã index → nhanh và không phụ thuộc Inventor.
        /// GHI ĐÈ giá trị đang có, khác với <see cref="EnrichItemsFromVault"/> chỉ điền chỗ trống: ở đây
        /// giá trị hiện tại là của BẢN VẼ và đã biết là sai (Part Number của .idw, không phải của chi tiết).
        /// Trả về số bản vẽ được sửa.
        /// </summary>
        private int FillMetadataFromVaultModel(List<ExtractedIdw> extracted, IVaultDirectService vault,
                                               IProgress<string> progress = null)
        {
            var needFix = extracted?.Where(e => e?.Metadata != null && e.Metadata.ModelNotResolved).ToList();
            if (needFix == null || needFix.Count == 0) return 0;

            // KHÔNG tự tạo service / tự sign-in ở đây: hàm này chạy trong Task.Run (worker thread), mà
            // dialog login của VDF cần STA/UI thread → gọi ở đây sẽ TREO AutoCAD. Service phải được
            // sign-in sẵn ở PHASE 0 trên UI thread rồi truyền xuống.
            if (vault == null || !vault.IsSignedIn)
            {
                FileLogger.Log(LOG_PREFIX,
                    $"VAULT MODEL LOOKUP: {needFix.Count} bản vẽ không mở được model nhưng chưa đăng nhập Vault " +
                    "— Part Number giữ nguyên của .idw.");
                return 0;
            }

            try
            {
                int fixedCount = 0;
                var sw = Stopwatch.StartNew();

                for (int i = 0; i < needFix.Count; i++)
                {
                    var item = needFix[i];
                    string baseName = Path.GetFileNameWithoutExtension(item.SourceIdwName ?? "");
                    if (string.IsNullOrEmpty(baseName)) continue;

                    // Báo tiến độ TỪNG file: mỗi lượt hỏi Vault mất vài trăm ms, im lặng thì trông như treo.
                    progress?.Report($"[{i + 1}/{needFix.Count}] Vault: resolving Part Number for {baseName}...");

                    var hit = FindBestHit(vault, baseName, modelsOnly: true);
                    if (hit == null)
                    {
                        FileLogger.Log(LOG_PREFIX, $"  VAULT MODEL: '{baseName}' — không thấy .ipt/.iam trên Vault.");
                        continue;
                    }

                    var md = item.Metadata;
                    string before = md.PartNumber;
                    Override(v => md.PartNumber = v, hit.PartNumber);
                    Override(v => md.Title = v, hit.Title);
                    Override(v => md.Description = v, hit.Description);
                    Override(v => md.Revision = v, hit.Revision);
                    Override(v => md.Designer = v, hit.Author);

                    fixedCount++;
                    FileLogger.Log(LOG_PREFIX,
                        $"  VAULT MODEL: '{baseName}' → {hit.Name} | PartNumber '{before}' → '{md.PartNumber}'.");
                }

                sw.Stop();
                FileLogger.Log(LOG_PREFIX,
                    $"VAULT MODEL LOOKUP: sửa được {fixedCount}/{needFix.Count} bản vẽ trong {sw.ElapsedMilliseconds} ms.");
                return fixedCount;
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, "FillMetadataFromVaultModel (non-fatal)", ex);
                return 0;
            }
        }

        private static void Override(Action<string> set, string value)
        {
            if (!string.IsNullOrWhiteSpace(value)) set(value.Trim());
        }

        /// <summary>Tên file (đã bỏ đuôi) trùng khít mã CAS?</summary>
        private static bool IsBaseNameEqual(string fileName, string cas)
        {
            if (string.IsNullOrEmpty(fileName)) return false;
            int dot = fileName.LastIndexOf('.');
            string baseName = dot > 0 ? fileName.Substring(0, dot) : fileName;
            return string.Equals(baseName, cas, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Chọn file theo <see cref="ExtPriority"/>; đuôi lạ xếp sau cùng.</summary>
        private static VaultFileHit PickByExtension(List<VaultFileHit> candidates)
        {
            return candidates
                .OrderBy(h =>
                {
                    string name = h.Name ?? "";
                    for (int i = 0; i < ExtPriority.Length; i++)
                        if (name.EndsWith(ExtPriority[i], StringComparison.OrdinalIgnoreCase)) return i;
                    return ExtPriority.Length;
                })
                .First();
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
