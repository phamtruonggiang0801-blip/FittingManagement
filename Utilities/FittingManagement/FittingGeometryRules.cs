using System;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Luật nhận diện fitting KHÔNG phải block (đường, hình, hatch...): 1 CatalogItem non-Block đóng vai
    /// "luật", đối tượng nào trong bản vẽ trùng bộ thuộc tính của luật thì được tính vào BOM.
    ///
    /// Bộ thuộc tính so khớp: <b>EntityType + Layer + Color</b>. Color chỉ so khi luật có ghi màu —
    /// item cũ (tạo trước khi có so màu) để trống thì vẫn khớp mọi màu, không làm hỏng dữ liệu đã có.
    ///
    /// Dùng CHUNG cho cả 3 nơi để định nghĩa không bao giờ lệch nhau:
    /// Add from CAD (<c>PickFeaturesFromCad</c>), Hull BOM (<c>ExtractGeometricItems</c>),
    /// Equipment BOM (<c>ExtractStructureItemsRecursive</c>).
    /// </summary>
    public static class FittingGeometryRules
    {
        /// <summary>
        /// Đối tượng có thể trở thành fitting non-Block. Cố ý KHÔNG nhận Text/MText/Dimension/MLeader —
        /// đó là ghi chú của bản vẽ, đưa vào BOM sẽ đếm rác.
        /// </summary>
        public static bool IsCountableGeometry(Entity ent)
        {
            return ent is Line
                || ent is Polyline || ent is Polyline2d || ent is Polyline3d
                || ent is Circle || ent is Arc || ent is Ellipse || ent is Spline
                || ent is Hatch || ent is Solid || ent is Region;
        }

        /// <summary>Chữ ký nhận dạng 1 nhóm đối tượng non-Block (không phân biệt hoa thường).</summary>
        public static string BuildSignature(string entityType, string layer, string color)
        {
            return $"{entityType}|{layer}|{color}";
        }

        /// <summary>
        /// Tên định danh cho item non-Block — BlockName là KHÓA của catalog (xem
        /// <c>CatalogJsonStore.MergeItems</c>) nên bắt buộc phải có và phải duy nhất theo chữ ký,
        /// nếu không các item non-Block sẽ đè lên nhau khi merge.
        /// </summary>
        public static string BuildItemName(string entityType, string layer, string color)
        {
            var sb = new StringBuilder("OBJ-");
            sb.Append(Sanitize(entityType));
            if (!string.IsNullOrWhiteSpace(layer)) sb.Append("-").Append(Sanitize(layer));
            if (!string.IsNullOrWhiteSpace(color)) sb.Append("-").Append(Sanitize(color));
            return sb.ToString();
        }

        /// <summary>Luật hợp lệ: là item non-Block và có Layer để so khớp.</summary>
        public static bool IsGeometryRule(CatalogItem item)
        {
            return item != null
                && !string.IsNullOrEmpty(item.EntityType)
                && item.EntityType != "Block"
                && !string.IsNullOrEmpty(item.TriggerLayer);
        }

        /// <summary>
        /// Đối tượng trong bản vẽ có khớp luật không. Màu chỉ xét khi luật có ghi màu — giữ tương thích
        /// với item non-Block tạo từ bản cũ (TriggerColor rỗng).
        /// </summary>
        public static bool Matches(CatalogItem rule, string entityType, string entityLayer, string entityColor)
        {
            if (!string.Equals(rule.EntityType, entityType, StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.Equals(rule.TriggerLayer, entityLayer, StringComparison.OrdinalIgnoreCase)) return false;

            if (string.IsNullOrWhiteSpace(rule.TriggerColor)) return true;
            return string.Equals(rule.TriggerColor, entityColor, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Bỏ ký tự không hợp lệ cho tên block/tên file .dwg.</summary>
        private static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
                sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            return sb.ToString();
        }
    }
}
