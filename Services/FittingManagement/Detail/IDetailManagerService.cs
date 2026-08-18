using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// Quản lý DANH SÁCH KHAI BÁO Detail của bản vẽ — nguồn dữ liệu cho tab "Detail Manager" và là
    /// bộ lọc cho bước scan BOM bên tab "Export BOM".
    /// </summary>
    public interface IDetailManagerService
    {
        /// <summary>
        /// Hỏi user CHỌN block chứa khai báo Detail trên bản vẽ, rồi đọc mọi nhãn Detail bên trong.
        ///
        /// Cố tình KHÔNG tự tìm block theo tên: tên block khác nhau giữa các bản vẽ (bản mẫu là
        /// <c>"V. Working Details"</c> nhưng không có gì bảo đảm) — user chốt 2026-08-14G.
        /// </summary>
        DetailScanResult ScanDeclaredDetails();
    }
}
