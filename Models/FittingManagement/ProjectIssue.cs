using System.Collections.Generic;

namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>Mức nghiêm trọng của một vấn đề — quyết định icon và thứ tự sắp xếp.</summary>
    public enum IssueSeverity
    {
        /// <summary>Chỉ để biết, không cần làm gì.</summary>
        Info = 0,

        /// <summary>Nên xử lý — số liệu vẫn dùng được nhưng có thể không như mong đợi.</summary>
        Warning = 1,

        /// <summary>Phải xử lý — số liệu tổng hợp sẽ SAI nếu bỏ qua.</summary>
        Error = 2
    }

    /// <summary>
    /// Một vấn đề phát hiện khi bấm **Audit Project**.
    ///
    /// User chốt 2026-08-14M: *"không tự động check drawing và database, có nút Audit Project… sẽ có
    /// tab Issues… khi click vào sẽ có thể zoom tới block hoặc đối tượng liên quan… và có icon status
    /// để người dùng biết issue đó là gì, giải quyết ra sao… tool đóng vai trò hỗ trợ và cảnh báo"*.
    ///
    /// Nguyên tắc: mỗi vấn đề phải trả lời được BA câu — **cái gì sai**, **sai ở đâu** (zoom tới được),
    /// và **sửa thế nào**. Thiếu câu thứ ba thì chỉ là một dòng cảnh báo vô dụng.
    ///
    /// Model thuần, KHÔNG import AutoCAD (CLAUDE.md mục 6).
    /// </summary>
    public class ProjectIssue
    {
        public IssueSeverity Severity { get; set; } = IssueSeverity.Warning;

        /// <summary>Mã ngắn để tra cứu/nhóm, vd <c>"DB-MISSING"</c>.</summary>
        public string Code { get; set; } = "";

        /// <summary>Một câu nói rõ cái gì sai.</summary>
        public string Title { get; set; } = "";

        /// <summary>Chi tiết: giá trị hai bên, số liệu cụ thể.</summary>
        public string Detail { get; set; } = "";

        /// <summary>**Sửa thế nào** — hướng dẫn thao tác cụ thể, không nói chung chung.</summary>
        public string HowToFix { get; set; } = "";

        public string PartId { get; set; } = "";
        public string VaultName { get; set; } = "";

        /// <summary>Panel/Detail liên quan; rỗng nếu vấn đề không thuộc container nào.</summary>
        public string Container { get; set; } = "";

        /// <summary>
        /// BlockGuid của các view block để zoom tới. Rỗng ⇒ vấn đề không có đối tượng nào trên bản
        /// vẽ (vd fitting chỉ còn trong database) — UI phải khoá nút zoom thay vì báo lỗi.
        /// </summary>
        public List<string> BlockGuids { get; set; } = new List<string>();

        /// <summary>Có zoom tới được không.</summary>
        public bool CanLocate => BlockGuids.Count > 0;

        public override string ToString() => $"[{Severity}] {Code} — {Title}";
    }

    /// <summary>Kết quả một lần Audit Project.</summary>
    public class ProjectAuditResult
    {
        public List<ProjectIssue> Issues { get; set; } = new List<ProjectIssue>();

        /// <summary>Số fitting trong NOD của bản vẽ.</summary>
        public int DrawingFittingCount { get; set; }

        /// <summary>Số fitting ghi trong file database.</summary>
        public int DatabaseFittingCount { get; set; }

        /// <summary>Số container (Panel + Detail) trong database.</summary>
        public int ContainerCount { get; set; }

        /// <summary>Chưa từng Save To DB — không phải lỗi, nhưng phải nói rõ để user khỏi tưởng sạch lỗi.</summary>
        public bool DatabaseMissing { get; set; }

        public string DatabasePath { get; set; } = "";

        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }
    }
}
