using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities;

using VDF = Autodesk.DataManagement.Client.Framework;
using VltConn = Autodesk.DataManagement.Client.Framework.Vault.Currency.Connections;
using VltEnt = Autodesk.DataManagement.Client.Framework.Vault.Currency.Entities;
using VltSettings = Autodesk.DataManagement.Client.Framework.Vault.Settings;
using WS = Autodesk.Connectivity.WebServices;
using VDFCurrency = Autodesk.DataManagement.Client.Framework.Currency;
using VltFormsSettings = Autodesk.DataManagement.Client.Framework.Vault.Forms.Settings;
using VltFormsLib = Autodesk.DataManagement.Client.Framework.Vault.Forms.Library;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// VDF SDK wrapper — pull latest file trực tiếp từ Vault server, không qua Inventor.
    /// KHÔNG thread-safe: 1 instance/batch import. Dispose khi xong để LogOut session.
    /// </summary>
    public class VaultDirectService : IVaultDirectService
    {
        private const string LOG_PREFIX = "[VaultDirectService]";

        // Static ctor install AssemblyResolve hook TRƯỚC khi JIT resolve VDF types ở method body.
        // Guaranteed chạy 1 lần per AppDomain, trước new VaultDirectService() hoặc static member access.
        static VaultDirectService()
        {
            VaultAssemblyResolver.Install();
        }

        private VltConn.Connection _connection;
        private bool _disposed;

        // Cache WS.File theo MasterId từ lần SearchFiles gần nhất — để DownloadByMasterId tải lại
        // KHÔNG cần search lại (và tránh cho Model VaultFileHit phải mang type WS.File).
        private readonly Dictionary<long, WS.File> _lastSearchByMasterId = new Dictionary<long, WS.File>();

        public bool IsSignedIn => _connection != null && _connection.IsConnected && !_disposed;

        public VaultConnectionInfo AutoDetectConnection()
        {
            FileLogger.Log(LOG_PREFIX, "Đang auto-detect Vault connection từ LoginHistory.xml...");

            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

                // Probe 2 location — tuỳ Vault version file ở ngay VaultCommon\ hoặc VaultCommon\Servers\.
                string[] candidates =
                {
                    Path.Combine(appData, "Autodesk", "VaultCommon", "LoginHistory.xml"),
                    Path.Combine(appData, "Autodesk", "VaultCommon", "Servers", "LoginHistory.xml"),
                };

                string historyPath = null;
                foreach (var c in candidates)
                {
                    if (File.Exists(c)) { historyPath = c; break; }
                }

                if (historyPath == null)
                {
                    FileLogger.Log(LOG_PREFIX,
                        $"  Không tìm thấy LoginHistory.xml (đã thử: {string.Join(" | ", candidates)}). " +
                        "User cần mở Vault Explorer login ít nhất 1 lần để tạo file này.");
                    return null;
                }

                FileLogger.Log(LOG_PREFIX, $"  Tìm thấy LoginHistory.xml: {historyPath}");

                XDocument doc = XDocument.Load(historyPath);
                XElement root = doc.Root;
                if (root == null) return null;

                string lastServer = GetLocalName(root, "LastServerName");
                string lastVault = GetLocalName(root, "LastVault");
                string lastUser = GetLocalName(root, "LastUserName");

                if (string.IsNullOrWhiteSpace(lastServer) || string.IsNullOrWhiteSpace(lastVault))
                {
                    FileLogger.Log(LOG_PREFIX, "  LoginHistory.xml không có LastServerName/LastVault.");
                    return null;
                }

                var info = new VaultConnectionInfo
                {
                    Server = lastServer.Trim(),
                    Vault = lastVault.Trim(),
                    UserName = lastUser?.Trim() ?? ""
                };
                FileLogger.Log(LOG_PREFIX, $"  Auto-detect OK: {info}");
                return info;
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, "AutoDetectConnection", ex);
                return null;
            }
        }

        public bool EnsureSignedIn(VaultConnectionInfo conn)
        {
            if (IsSignedIn)
            {
                FileLogger.Log(LOG_PREFIX, "  EnsureSignedIn: đã sign-in, bỏ qua.");
                return true;
            }

            if (conn == null || !conn.IsValid)
            {
                FileLogger.Log(LOG_PREFIX, "  EnsureSignedIn FAIL: VaultConnectionInfo không hợp lệ.");
                return false;
            }

            try
            {
                FileLogger.Log(LOG_PREFIX, $"  Đang sign-in: {conn}...");
                FileLogger.Log(LOG_PREFIX,
                    $"  Current thread: ApartmentState={System.Threading.Thread.CurrentThread.GetApartmentState()}, " +
                    $"IsBackground={System.Threading.Thread.CurrentThread.IsBackground}, " +
                    $"ID={System.Threading.Thread.CurrentThread.ManagedThreadId}.");

                var settings = new VltFormsSettings.LoginSettings
                {
                    ServerName = conn.Server,
                    VaultName = conn.Vault,
                    // RestoreAndExecute: silent nếu có cached session, bật dialog nếu không.
                    AutoLoginMode = VltFormsSettings.LoginSettings.AutoLoginModeValues.RestoreAndExecute
                };
                FileLogger.Log(LOG_PREFIX,
                    $"  Settings: ServerName={settings.ServerName}, VaultName={settings.VaultName}, AutoLoginMode={settings.AutoLoginMode}.");

                // Library.Login(LoginSettings) → Connection (null nếu user cancel / auto-login fail).
                _connection = VltFormsLib.Login(settings);

                if (_connection == null)
                {
                    FileLogger.Log(LOG_PREFIX,
                        "  Sign-in FAIL: Library.Login trả null. Nguyên nhân có thể: " +
                        "(a) user cancel dialog, " +
                        "(b) auto-login silent mode không tìm được cached creds và dialog không bật (check STA thread), " +
                        "(c) server unreachable.");
                    return false;
                }

                if (!_connection.IsConnected)
                {
                    FileLogger.Log(LOG_PREFIX,
                        $"  Sign-in FAIL: Connection object không null nhưng IsConnected=false. Server={_connection.Server}, Vault={_connection.Vault}.");
                    _connection = null;
                    return false;
                }

                FileLogger.Log(LOG_PREFIX,
                    $"  ✓ Sign-in OK — {_connection.Server}/{_connection.Vault}, User={_connection.UserName} (ID={_connection.UserID}).");
                return true;
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, "EnsureSignedIn", ex);
                _connection = null;
                return false;
            }
        }

        public VaultRefreshResult DownloadLatest(string fileName, string localPath)
        {
            if (!IsSignedIn)
                return VaultRefreshResult.SkippedNotLoggedIn();

            if (string.IsNullOrWhiteSpace(fileName))
                return VaultRefreshResult.Failed(localPath, "fileName rỗng.");

            try
            {
                FileLogger.Log(LOG_PREFIX, $"  Tìm file '{fileName}' trong Vault...");

                var docSvc = _connection.WebServiceManager.DocumentService;

                // PropDefId của "ClientFileName" (user-visible filename) — lấy dynamic để không hardcode.
                long fileNamePropId = ResolveFileNamePropDefId();
                if (fileNamePropId == 0)
                    return VaultRefreshResult.Failed(localPath, "Không tìm được PropDefId của ClientFileName.");

                var cond = new WS.SrchCond
                {
                    PropDefId = fileNamePropId,
                    PropTyp = WS.PropertySearchType.SingleProperty,
                    SrchOper = 1, // Equals (case-insensitive theo default Vault)
                    SrchTxt = fileName,
                    SrchRule = WS.SearchRuleType.Must
                };

                string bookmark = string.Empty;
                WS.SrchStatus status;
                var files = docSvc.FindFilesBySearchConditions(
                    new[] { cond },
                    null,
                    null,
                    true,   // recurseFolders
                    true,   // latestOnly
                    ref bookmark,
                    out status);

                if (files == null || files.Length == 0)
                {
                    FileLogger.Log(LOG_PREFIX, $"  File '{fileName}' không có trong Vault.");
                    return VaultRefreshResult.SkippedNotInVault(localPath);
                }

                // Exact-match theo tên (tránh partial match nếu search trả fuzzy).
                WS.File match = files.FirstOrDefault(f =>
                    string.Equals(f.Name, fileName, StringComparison.OrdinalIgnoreCase))
                    ?? files[0];

                return AcquireWsFile(match, localPath);
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, $"DownloadLatest '{fileName}'", ex);
                return VaultRefreshResult.Failed(localPath, $"{ex.GetType().Name}: {ex.Message}");
            }
        }

        public List<VaultFileHit> SearchFiles(string keyword, string extFilter = ".idw", int maxResults = 100)
        {
            var hits = new List<VaultFileHit>();
            _lastSearchByMasterId.Clear();

            if (!IsSignedIn)
            {
                FileLogger.Log(LOG_PREFIX, "  SearchFiles: chưa sign-in → trả rỗng.");
                return hits;
            }
            keyword = keyword.Trim();
            if (string.IsNullOrEmpty(keyword)) return hits;

            try
            {
                // WILDCARD: hỗ trợ '*' (nhiều ký tự) và '?' (1 ký tự) — vd "*60531" khớp "CAS-0060531".
                // Vault Contains xử lý '*' không nhất quán giữa version → cách chắc chắn:
                //   (1) gửi lên Vault CHUỖI LITERAL DÀI NHẤT (bỏ ký tự wildcard) để lấy tập ứng viên,
                //   (2) lọc lại CLIENT-SIDE bằng regex dựng từ pattern gốc.
                bool hasWildcard = keyword.IndexOfAny(new[] { '*', '?' }) >= 0;
                Regex wildcardRegex = null;
                string vaultQuery = keyword;

                if (hasWildcard)
                {
                    wildcardRegex = BuildWildcardRegex(keyword);
                    // Token literal dài nhất giữa các '*'/'?' — dùng làm Contains gửi lên Vault.
                    vaultQuery = keyword
                        .Split(new[] { '*', '?' }, StringSplitOptions.RemoveEmptyEntries)
                        .OrderByDescending(t => t.Length)
                        .FirstOrDefault() ?? "";

                    if (string.IsNullOrEmpty(vaultQuery))
                    {
                        FileLogger.Log(LOG_PREFIX, "  SearchFiles: pattern toàn wildcard, cần ≥1 ký tự literal → trả rỗng.");
                        return hits;
                    }
                }

                FileLogger.Log(LOG_PREFIX, $"  SearchFiles keyword='{keyword}', vaultQuery='{vaultQuery}', wildcard={hasWildcard}, ext='{extFilter}', max={maxResults}...");

                var docSvc = _connection.WebServiceManager.DocumentService;
                long fileNamePropId = ResolveFileNamePropDefId();
                if (fileNamePropId == 0)
                {
                    FileLogger.Log(LOG_PREFIX, "  SearchFiles: không resolve được PropDefId ClientFileName.");
                    return hits;
                }

                // SrchOper = 1 trên Vault này thực chất là "BẮT ĐẦU BẰNG", không phải "chứa" như tên gọi.
                // Đo được: 'CAS-0062138' và '0062138' đều ra kết quả, nhưng '062138' / '62138' thì KHÔNG —
                // bỏ chữ số đầu là thành hậu tố, server không tìm ra và bộ lọc wildcard phía client cũng
                // vô dụng vì chẳng còn ứng viên nào để lọc.
                // → Thử LẦN LƯỢT nhiều biến thể query. Điều kiện dừng là "có file KHỚP SAU KHI LỌC",
                // KHÔNG phải "server trả về gì đó": đo thật cho thấy query '138' vẫn ra file (tên bắt đầu
                // bằng "138", chẳng liên quan CAS-0062138) nên vòng lặp dừng ngay ở biến thể đầu, không
                // bao giờ thử tới '0000138' — và cũng không rơi vào nhánh chạy phép đo.
                var matched = new List<WS.File>();
                string usedQuery = null;

                foreach (string q in BuildQueryVariants(vaultQuery))
                {
                    var cond = new WS.SrchCond
                    {
                        PropDefId = fileNamePropId,
                        PropTyp = WS.PropertySearchType.SingleProperty,
                        SrchOper = 1,
                        SrchTxt = q,
                        SrchRule = WS.SearchRuleType.Must
                    };

                    // LẶP PHÂN TRANG: 1 trang của Vault = 100 file. Bản cũ chỉ lấy 1 trang nên mọi tìm
                    // kiếm khớp >100 file đều bị CẮT ÂM THẦM và tham số maxResults thành vô nghĩa.
                    // Vẫn phải có trần (trang + thời gian) để 1 từ khoá chung chung không quét cả Vault —
                    // đo được: ~317 ms mỗi trang.
                    const int MAX_PAGES_PER_VARIANT = 10;
                    const int MAX_MS_PER_VARIANT = 4000;

                    matched.Clear();
                    _lastSearchByMasterId.Clear();

                    string bookmark = string.Empty;
                    int pages = 0, scanned = 0;
                    bool truncated = false;
                    var swVariant = Stopwatch.StartNew();

                    while (true)
                    {
                        WS.SrchStatus status;
                        var page = docSvc.FindFilesBySearchConditions(
                            new[] { cond }, null, null,
                            true,   // recurseFolders
                            true,   // latestOnly
                            ref bookmark, out status);

                        if (page == null || page.Length == 0) break;
                        pages++;
                        scanned += page.Length;

                        foreach (var f in page)
                        {
                            string name = f.Name ?? "";

                            if (!string.IsNullOrEmpty(extFilter) &&
                                !name.EndsWith(extFilter, StringComparison.OrdinalIgnoreCase))
                                continue;

                            if (wildcardRegex != null)
                            {
                                string baseName = Path.GetFileNameWithoutExtension(name);
                                if (!wildcardRegex.IsMatch(baseName) && !wildcardRegex.IsMatch(name))
                                    continue;
                            }

                            if (!_lastSearchByMasterId.ContainsKey(f.MasterId))
                                _lastSearchByMasterId[f.MasterId] = f;

                            matched.Add(f);
                            if (matched.Count >= maxResults) break;
                        }

                        if (matched.Count >= maxResults) break;
                        if (string.IsNullOrEmpty(bookmark)) break;              // hết trang
                        if (pages >= MAX_PAGES_PER_VARIANT || swVariant.ElapsedMilliseconds >= MAX_MS_PER_VARIANT)
                        {
                            truncated = true;
                            break;
                        }
                    }
                    swVariant.Stop();

                    if (truncated)
                        FileLogger.Log(LOG_PREFIX,
                            $"  SearchFiles: biến thể '{q}' — DỪNG SỚM ở {scanned} file / {pages} trang " +
                            $"({swVariant.ElapsedMilliseconds} ms). Kết quả có thể còn thiếu — gõ từ khoá cụ thể hơn.");

                    if (matched.Count > 0)
                    {
                        usedQuery = q;
                        break;
                    }

                    FileLogger.Log(LOG_PREFIX, scanned == 0
                        ? $"  SearchFiles: biến thể '{q}' — server không trả file nào, thử tiếp..."
                        : $"  SearchFiles: biến thể '{q}' — quét {scanned} file nhưng KHÔNG cái nào khớp mẫu, thử tiếp...");
                }

                if (matched.Count == 0)
                {
                    // KHÔNG hỗ trợ tìm theo ĐUÔI mã (vd "*138"): SrchOper=1 của Vault là "bắt đầu bằng",
                    // muốn tìm đuôi thì phải kéo toàn bộ file CAS- về lọc ở client — đã ĐO thực tế:
                    // 6.335 ms cho mới 2000 file mà vẫn chưa tới nơi. Không đặt được vào ô search.
                    // → Chốt: giữ nguyên giới hạn, nói rõ cho user ở UI (xem IdwSourceWindow).
                    FileLogger.Log(LOG_PREFIX,
                        "  SearchFiles: không có kết quả (đã thử mọi biến thể). " +
                        "Lưu ý: Vault chỉ tìm theo ĐẦU tên — gõ mã CAS hoặc trọn phần số, không tìm được theo đuôi.");
                    return hits;
                }

                if (!string.Equals(usedQuery, vaultQuery, StringComparison.OrdinalIgnoreCase))
                    FileLogger.Log(LOG_PREFIX, $"  SearchFiles: '{vaultQuery}' không ra, dùng biến thể '{usedQuery}'.");

                foreach (var f in matched)
                {
                    hits.Add(new VaultFileHit
                    {
                        MasterId = f.MasterId,
                        Name = f.Name,
                        VersionNumber = f.VerNum,
                        FileSizeBytes = f.FileSize
                    });
                }

                // Lấy thêm property Vault (Part Number/Title/Description/Revision/Author) — best-effort.
                EnrichWithVaultProperties(matched, hits);

                FileLogger.Log(LOG_PREFIX, $"  SearchFiles: {hits.Count} kết quả (.idw) sau lọc.");
                return hits;
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, $"SearchFiles '{keyword}'", ex);
                return hits;
            }
        }

        /// <summary>
        /// Sinh các biến thể query gửi lên Vault, theo thứ tự thử.
        /// Cần vì SrchOper=1 của Vault là "BẮT ĐẦU BẰNG": user gõ đuôi mã ("062138", "62138") thì server
        /// không tìm ra, dù tên file "CAS-0062138.idw" rõ ràng chứa chuỗi đó.
        /// Fitting đặt tên theo quy ước <c>CAS-&lt;7 chữ số&gt;</c> nên với chuỗi TOÀN SỐ ta suy ngược được
        /// mã đầy đủ bằng cách đệm '0' cho đủ 7 chữ số, rồi thử thêm cả dạng có tiền tố "CAS-".
        /// Chuỗi không phải toàn số → chỉ trả về chính nó (không đoán bừa).
        /// </summary>
        private static List<string> BuildQueryVariants(string query)
        {
            var variants = new List<string>();
            if (string.IsNullOrWhiteSpace(query)) return variants;

            query = query.Trim();
            variants.Add(query);

            bool allDigits = query.All(char.IsDigit);
            if (!allDigits) return variants;

            const int CAS_DIGITS = 7;
            if (query.Length < CAS_DIGITS)
            {
                string padded = query.PadLeft(CAS_DIGITS, '0');
                variants.Add(padded);
                variants.Add("CAS-" + padded);
            }
            else
            {
                variants.Add("CAS-" + query);
            }

            return variants.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public VaultRefreshResult DownloadByMasterId(long masterId, string localPath)
        {
            if (!IsSignedIn) return VaultRefreshResult.SkippedNotLoggedIn();

            try
            {
                // Ưu tiên WS.File đã cache từ SearchFiles (không cần gọi lại API).
                if (!_lastSearchByMasterId.TryGetValue(masterId, out WS.File match) || match == null)
                {
                    // Fallback: lấy lại latest theo MasterId từ server.
                    var docSvc = _connection.WebServiceManager.DocumentService;
                    WS.File[] files = docSvc.GetLatestFilesByMasterIds(new[] { masterId });
                    match = (files != null && files.Length > 0) ? files[0] : null;
                }

                if (match == null)
                    return VaultRefreshResult.SkippedNotInVault(localPath);

                return AcquireWsFile(match, localPath);
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, $"DownloadByMasterId {masterId}", ex);
                return VaultRefreshResult.Failed(localPath, $"{ex.GetType().Name}: {ex.Message}");
            }
        }

        /// <summary>Tải 1 WS.File cụ thể về <paramref name="localPath"/> qua FileManager.AcquireFiles —
        /// dùng chung cho DownloadLatest (search theo tên) và DownloadByMasterId (theo MasterId).</summary>
        private VaultRefreshResult AcquireWsFile(WS.File match, string localPath)
        {
            FileLogger.Log(LOG_PREFIX,
                $"  Found: {match.Name} (MasterId={match.MasterId}, Ver={match.VerNum}, Size={match.FileSize}B). Đang download...");

            var fileIter = new VltEnt.FileIteration(_connection, match);

            var acqSettings = new VltSettings.AcquireFilesSettings(_connection, false);
            acqSettings.AddFileToAcquire(
                fileIter,
                VltSettings.AcquireFilesSettings.AcquisitionOption.Download,
                new VDFCurrency.FilePathAbsolute(localPath));

            if (!acqSettings.IsValidConfiguration())
                return VaultRefreshResult.Failed(localPath, "AcquireFilesSettings.IsValidConfiguration=false.");

            var results = _connection.FileManager.AcquireFiles(acqSettings);
            if (results == null || results.IsCancelled)
                return VaultRefreshResult.Failed(localPath, "AcquireFiles bị cancel.");

            if (!File.Exists(localPath))
                return VaultRefreshResult.Failed(localPath,
                    $"AcquireFiles hoàn tất nhưng file không xuất hiện tại {localPath}.");

            var info = new FileInfo(localPath);
            FileLogger.Log(LOG_PREFIX, $"  ✓ Downloaded {info.Length} bytes → {localPath}.");
            return VaultRefreshResult.Success(localPath, $"VDF:AcquireFiles(v{match.VerNum})");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            // KHÔNG gọi Library.Logout ở đây — VDF sẽ xoá cached session, làm import kế tiếp
            // phải sign-in lại (nhanh qua SSO nhưng vẫn tốn 1-2s + risk prompt user).
            // Chỉ release local reference; VDF giữ session sống đến khi AutoCAD.exe thoát.
            if (_connection != null)
            {
                FileLogger.Log(LOG_PREFIX, "Dispose — giữ Vault session sống cho import kế tiếp (không logout).");
                _connection = null;
            }
        }

        #region Helpers

        /// <summary>
        /// Dựng regex từ pattern wildcard: '*' = nhiều ký tự bất kỳ, '?' = 1 ký tự bất kỳ. Các ký tự
        /// còn lại được escape (literal). Anchor ^...$ + IgnoreCase → khớp toàn bộ tên. Vd "*60531" →
        /// "^.*60531$" (khớp "CAS-0060531").
        /// </summary>
        private static Regex BuildWildcardRegex(string pattern)
        {
            string escaped = Regex.Escape(pattern)
                .Replace("\\*", ".*")
                .Replace("\\?", ".");
            return new Regex("^" + escaped + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        private static string GetLocalName(XElement root, string localName)
        {
            foreach (var e in root.Elements())
            {
                if (string.Equals(e.Name.LocalName, localName, StringComparison.Ordinal))
                    return (string)e;
            }
            return null;
        }

        // Cached để lookup 1 lần per session (call cost ~100-300ms).
        private long _cachedFileNamePropDefId;

        /// <summary>
        /// Resolve PropDefId của property "ClientFileName" (hệ thống). Cache trong session.
        /// Dùng PropertyDefinitionService.GetPropertyDefinitionsByEntityClassId("FILE").
        /// </summary>
        private long ResolveFileNamePropDefId()
        {
            if (_cachedFileNamePropDefId != 0) return _cachedFileNamePropDefId;

            try
            {
                var propSvc = _connection.WebServiceManager.PropertyService;
                WS.PropDef[] defs = propSvc.GetPropertyDefinitionsByEntityClassId("FILE");
                var clientFileName = defs.FirstOrDefault(d =>
                    string.Equals(d.SysName, "ClientFileName", StringComparison.OrdinalIgnoreCase));
                if (clientFileName != null)
                {
                    _cachedFileNamePropDefId = clientFileName.Id;
                    FileLogger.Log(LOG_PREFIX, $"  Resolved ClientFileName PropDefId={clientFileName.Id}.");
                    return clientFileName.Id;
                }

                // Fallback: common hardcoded id 4 (Vault 2012+ default schema).
                FileLogger.Log(LOG_PREFIX, "  CẢNH BÁO: không tìm thấy 'ClientFileName', fallback PropDefId=4.");
                _cachedFileNamePropDefId = 4;
                return 4;
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, "ResolveFileNamePropDefId", ex);
                return 0;
            }
        }

        // Các property muốn hiển thị trên grid (key nội bộ → danh sách tên có thể có trong Vault).
        private static readonly KeyValuePair<string, string[]>[] ExtraPropSpecs =
        {
            new KeyValuePair<string, string[]>("PartNumber",  new[] { "Part Number", "PartNumber", "Part No", "PartNo" }),
            new KeyValuePair<string, string[]>("Title",       new[] { "Title" }),
            new KeyValuePair<string, string[]>("Description", new[] { "Description" }),
            new KeyValuePair<string, string[]>("Revision",    new[] { "Revision", "Rev" }),
            new KeyValuePair<string, string[]>("Author",      new[] { "Author", "Designer", "Engineer", "Created By" }),
        };

        private Dictionary<string, long> _cachedExtraPropDefIds;

        /// <summary>Map key nội bộ → PropDefId trong Vault (match theo DispName hoặc SysName). Cache session.</summary>
        private Dictionary<string, long> ResolveExtraPropDefIds()
        {
            if (_cachedExtraPropDefIds != null) return _cachedExtraPropDefIds;
            var map = new Dictionary<string, long>();
            try
            {
                var propSvc = _connection.WebServiceManager.PropertyService;
                WS.PropDef[] defs = propSvc.GetPropertyDefinitionsByEntityClassId("FILE");
                foreach (var spec in ExtraPropSpecs)
                {
                    var def = defs.FirstOrDefault(d =>
                        spec.Value.Any(a =>
                            string.Equals(d.DispName, a, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(d.SysName, a, StringComparison.OrdinalIgnoreCase)));
                    if (def != null) map[spec.Key] = def.Id;
                }
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, "ResolveExtraPropDefIds", ex);
            }
            _cachedExtraPropDefIds = map;
            return map;
        }

        /// <summary>Đọc property Vault (Part Number/Title/Description/Revision/Author) cho tập file vừa
        /// search, gán vào <paramref name="hits"/> (song song 1-1 với <paramref name="files"/>). Best-effort:
        /// lỗi/không có property → giữ nguyên hits cơ bản (Name/Version/Size).</summary>
        private void EnrichWithVaultProperties(List<WS.File> files, List<VaultFileHit> hits)
        {
            try
            {
                if (files == null || files.Count == 0) return;
                var specMap = ResolveExtraPropDefIds();
                if (specMap.Count == 0) return;

                var propSvc = _connection.WebServiceManager.PropertyService;
                long[] fileIds = files.Select(f => f.Id).ToArray();
                long[] propIds = specMap.Values.Distinct().ToArray();

                WS.PropInst[] insts = propSvc.GetProperties("FILE", fileIds, propIds);
                if (insts == null) return;

                var byFile = new Dictionary<long, Dictionary<long, string>>();
                foreach (var pi in insts)
                {
                    if (!byFile.TryGetValue(pi.EntityId, out var m))
                    {
                        m = new Dictionary<long, string>();
                        byFile[pi.EntityId] = m;
                    }
                    m[pi.PropDefId] = pi.Val?.ToString() ?? "";
                }

                for (int i = 0; i < files.Count && i < hits.Count; i++)
                {
                    if (!byFile.TryGetValue(files[i].Id, out var vals)) continue;
                    hits[i].PartNumber  = LookupProp(specMap, vals, "PartNumber");
                    hits[i].Title       = LookupProp(specMap, vals, "Title");
                    hits[i].Description = LookupProp(specMap, vals, "Description");
                    hits[i].Revision    = LookupProp(specMap, vals, "Revision");
                    hits[i].Author      = LookupProp(specMap, vals, "Author");
                }
            }
            catch (Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, "EnrichWithVaultProperties", ex);
            }
        }

        private static string LookupProp(Dictionary<string, long> specMap, Dictionary<long, string> vals, string key)
            => (specMap.TryGetValue(key, out long id) && vals.TryGetValue(id, out string v)) ? v : "";

        #endregion
    }
}
