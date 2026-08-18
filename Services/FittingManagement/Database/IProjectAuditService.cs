using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// Đối chiếu BẢN VẼ (NOD) với DATABASE (file JSON) và liệt kê mọi vấn đề.
    ///
    /// Chạy **theo yêu cầu**, không tự động (user chốt 2026-08-14M) — user giữ quyền kiểm soát, tool
    /// chỉ hỗ trợ và cảnh báo.
    /// </summary>
    public interface IProjectAuditService
    {
        /// <summary>Kiểm tra bản vẽ đang mở. Chỉ ĐỌC, không sửa gì.</summary>
        ProjectAuditResult Audit();
    }
}
