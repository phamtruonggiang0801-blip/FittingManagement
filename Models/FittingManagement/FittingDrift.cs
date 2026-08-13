using System.Collections.Generic;

namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>Một field lệch giữa catalog (NOD) và attribute trên bản vẽ.</summary>
    public class FittingFieldDiff
    {
        /// <summary>Tên tag attribute, vd "POS_NUM", "DESCRIPTION".</summary>
        public string Field { get; set; }

        /// <summary>Giá trị tool đang giữ trong catalog.</summary>
        public string InCatalog { get; set; }

        /// <summary>Giá trị đang hiện trên bản vẽ.</summary>
        public string OnDrawing { get; set; }
    }

    /// <summary>
    /// Một fitting có dữ liệu LỆCH giữa catalog và bản vẽ — thường do user sửa tay attribute
    /// bằng ATTEDIT hoặc bảng Properties của AutoCAD.
    ///
    /// Model thuần — KHÔNG import namespace AutoCAD (CLAUDE.md §6).
    /// </summary>
    public class FittingDrift
    {
        public FittingGroup Group { get; set; }

        /// <summary>View block phát hiện lệch.</summary>
        public string BlockName { get; set; }

        public List<FittingFieldDiff> Diffs { get; set; } = new List<FittingFieldDiff>();

        /// <summary>
        /// Các instance của CÙNG block đang mang giá trị KHÁC NHAU.
        ///
        /// Khi đó không "kéo về catalog" được: không biết instance nào mới là ý user. Chỉ còn cách
        /// ghi đè xuôi từ catalog để mọi instance thống nhất lại.
        /// </summary>
        public bool InstancesDisagree { get; set; }

        /// <summary>Có kéo dữ liệu từ bản vẽ về catalog được không.</summary>
        public bool CanPull => !InstancesDisagree;

        /// <summary>Giải thích ngắn cho cột "Can pull?" trên hộp thoại.</summary>
        public string PullHint => CanPull ? "Yes" : "No — instances disagree";

        /// <summary>Người dùng tick chọn xử lý dòng này (dùng cho hộp thoại).</summary>
        public bool IsSelected { get; set; } = true;

        /// <summary>Tóm tắt các field lệch, vd "POS_NUM, DESCRIPTION".</summary>
        public string FieldSummary => string.Join(", ", Diffs.ConvertAll(d => d.Field));
    }

    /// <summary>Kết quả một lần dò lệch dữ liệu.</summary>
    public class FittingDriftReport
    {
        public List<FittingDrift> Drifts { get; set; } = new List<FittingDrift>();

        /// <summary>Số BlockReference đã đọc — để biết chi phí thật của lần dò.</summary>
        public int InstancesScanned { get; set; }

        /// <summary>Thời gian dò (ms) — ghi log để theo dõi hiệu năng trên bản vẽ nặng.</summary>
        public long ElapsedMs { get; set; }

        /// <summary>
        /// true nếu BỎ QUA vì bản vẽ quá nhiều instance. Khi đó <see cref="Drifts"/> rỗng và
        /// KHÔNG có nghĩa là "không lệch" — chỉ là chưa kiểm.
        /// </summary>
        public bool Skipped { get; set; }

        public string SkipReason { get; set; }

        public bool HasDrift => Drifts.Count > 0;
    }
}
