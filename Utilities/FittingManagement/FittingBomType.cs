using System;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Hai nhóm BOM của fitting và cách so khớp chúng.
    ///
    /// ⚠️ **"PANEL" và "EQUIPMENT" là CÙNG MỘT nhóm.** Giao diện gọi là *Panel*, nhưng giá trị lưu
    /// xuống bản vẽ vẫn là <c>"EQUIPMENT"</c>. Đây là quyết định có chủ đích, KHÔNG phải sơ suất:
    ///
    ///   - Dữ liệu cũ trong các bản vẽ đang chạy đều mang <c>"EQUIPMENT"</c>.
    ///   - Nhiều nơi khác đã khoá theo giá trị đó — <c>CatalogTreeBuilder.cs:65</c> và
    ///     <c>FittingManagementService.BomStructure.cs:91</c> đều nhận CẢ HAI chuỗi, còn
    ///     <c>DrawingTableImport.cs:648</c> đọc tiêu đề bảng "…PANEL" rồi lưu ra <c>"EQUIPMENT"</c>.
    ///
    /// Đổi giá trị lưu sang "PANEL" sẽ làm mọi fitting cũ rơi khỏi bộ lọc và khỏi BOM. Vì vậy:
    /// **ghi luôn dùng <see cref="Equipment"/>; đọc luôn dùng <see cref="Matches"/>** (chấp nhận cả
    /// hai chuỗi), không so sánh chuỗi trực tiếp ở nơi khác nữa.
    /// </summary>
    public static class FittingBomType
    {
        /// <summary>Fitting gắn trên thân tàu.</summary>
        public const string Hull = "HULL";

        /// <summary>Fitting thuộc panel/equipment — giá trị CHUẨN để ghi xuống bản vẽ.</summary>
        public const string Equipment = "EQUIPMENT";

        /// <summary>Chuỗi đồng nghĩa của <see cref="Equipment"/>, chỉ dùng khi ĐỌC.</summary>
        private const string PanelAlias = "PANEL";

        /// <summary>Nhãn hiển thị trên giao diện cho nhóm <see cref="Equipment"/>.</summary>
        public const string PanelDisplayName = "Panel";

        /// <summary>
        /// True nếu <paramref name="stored"/> thuộc nhóm <paramref name="wanted"/>.
        /// Với nhóm Equipment thì nhận cả "EQUIPMENT" lẫn "PANEL".
        /// </summary>
        public static bool Matches(string stored, string wanted)
        {
            string s = Normalize(stored);
            string w = Normalize(wanted);
            return !string.IsNullOrEmpty(w) && s == w;
        }

        /// <summary>
        /// Quy chuỗi bất kỳ về đúng một trong hai giá trị chuẩn.
        /// Chuỗi lạ/rỗng trả về rỗng — KHÔNG đoán bừa thành HULL, vì đoán sai sẽ đẩy fitting vào
        /// nhầm bảng BOM mà không ai biết.
        /// </summary>
        public static string Normalize(string bomType)
        {
            string t = (bomType ?? "").Trim().ToUpperInvariant();

            if (t == Hull) return Hull;
            if (t == Equipment || t == PanelAlias) return Equipment;
            return "";
        }

        /// <summary>Tên hiển thị cho user: "Hull" | "Panel" | "—" (chưa phân loại).</summary>
        public static string DisplayName(string bomType)
        {
            string t = Normalize(bomType);
            if (t == Hull) return "Hull";
            if (t == Equipment) return PanelDisplayName;
            return "—";
        }
    }
}
