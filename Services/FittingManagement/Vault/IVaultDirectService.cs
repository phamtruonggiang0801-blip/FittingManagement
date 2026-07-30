using System;
using System.Collections.Generic;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// Vault SDK direct access — bypass Inventor, gọi thẳng VDF API để pull latest file về local.
    /// Workflow: AutoDetectConnection → EnsureSignedIn (silent nếu có cached creds) → DownloadLatest per file.
    /// </summary>
    public interface IVaultDirectService : IDisposable
    {
        /// <summary>
        /// Đọc LoginHistory.xml của Vault Client → trả về Server + Vault gần nhất user dùng.
        /// Return null nếu file không tồn tại / malformed / không có LastServer.
        /// </summary>
        VaultConnectionInfo AutoDetectConnection();

        /// <summary>
        /// Đảm bảo đã login Vault server. Silent nếu Windows Credential Manager có cached token;
        /// nếu không có → bật dialog VDF giống Vault Explorer (user gõ password 1 lần).
        /// Gọi 1 lần trước batch download. Idempotent — re-call khi đã signed-in trả true ngay.
        /// </summary>
        /// <param name="conn">Connection info (từ AutoDetectConnection hoặc config tay).</param>
        /// <returns>true = signed in OK; false = user cancel dialog / login fail.</returns>
        bool EnsureSignedIn(VaultConnectionInfo conn);

        /// <summary>
        /// Download latest version của file (search theo tên file, không path) về <paramref name="localPath"/>.
        /// Overwrite file local nếu có. Gọi SAU <see cref="EnsureSignedIn"/> đã return true.
        /// </summary>
        /// <param name="fileName">Tên file không path (vd "CAS-0057372.idw").</param>
        /// <param name="localPath">Đường dẫn local để ghi file (vd "D:\\temp\\CAS-0057372.idw").</param>
        /// <returns>VaultRefreshResult — Success/SkippedNotInVault/Failed tùy kết quả.</returns>
        VaultRefreshResult DownloadLatest(string fileName, string localPath);

        /// <summary>
        /// Tìm file trên Vault theo tên GẦN ĐÚNG (Contains) — trả về danh sách để user chọn (khác
        /// <see cref="DownloadLatest"/> search exact). Lọc theo đuôi <paramref name="extFilter"/> (mặc
        /// định ".idw"). Gọi SAU <see cref="EnsureSignedIn"/> đã true; nếu chưa sign-in trả list rỗng.
        /// Kết quả (WS.File) được cache theo MasterId trong session để <see cref="DownloadByMasterId"/>
        /// tải lại không cần search lần nữa.
        /// </summary>
        /// <param name="keyword">Từ khoá tên file (một phần), vd "0057372" hoặc "sheave".</param>
        /// <param name="extFilter">Lọc theo đuôi file, vd ".idw". Rỗng = không lọc.</param>
        /// <param name="maxResults">Giới hạn số kết quả trả về (tránh treo UI khi Vault lớn).</param>
        List<VaultFileHit> SearchFiles(string keyword, string extFilter = ".idw", int maxResults = 100);

        /// <summary>
        /// Download latest version của file theo <paramref name="masterId"/> (từ kết quả
        /// <see cref="SearchFiles"/>) về <paramref name="localPath"/>. Chính xác hơn tải theo tên khi
        /// có nhiều file trùng tên khác thư mục. Overwrite file local nếu có.
        /// </summary>
        VaultRefreshResult DownloadByMasterId(long masterId, string localPath);

        /// <summary>True nếu đang trong session đã signed-in (khỏi check lại Mỗi file).</summary>
        bool IsSignedIn { get; }
    }
}
