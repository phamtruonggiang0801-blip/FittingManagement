using System;
using System.Text.RegularExpressions;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Sinh GUID 2 tầng và tách tên block thành (FileName, ViewType).
    /// Tách riêng khỏi store để logic định danh chỉ nằm ở MỘT chỗ.
    /// </summary>
    public static class FittingIdentity
    {
        /// <summary>
        /// Sinh GUID mới dạng chuỗi "N" (32 ký tự hex, không dấu gạch) — dùng cho cả FittingGuid
        /// và BlockGuid. Chọn format "N" vì GUID còn được dùng làm KEY trong DBDictionary của
        /// AutoCAD, tránh ký tự đặc biệt.
        /// </summary>
        public static string NewGuid() => Guid.NewGuid().ToString("N");

        /// <summary>
        /// Hậu tố GenerateUniqueBlockName thêm vào khi tên block bị trùng ("_1", "_2"...).
        /// Phải bóc lớp này TRƯỚC khi lấy view type, nếu không "CAS-0034664_tv_1" sẽ cho ra
        /// ViewType = "1" thay vì "tv".
        /// </summary>
        private static readonly Regex DuplicateSuffix = new Regex(@"_\d+$", RegexOptions.Compiled);

        /// <summary>
        /// Hậu tố hình chiếu ở CUỐI tên block, chấp nhận mọi dấu phân cách gặp trong thực tế:
        /// <c>_fv</c> · <c>-FV</c> · <c> - fv</c> · <c>_TV</c>…
        ///
        /// Cố ý CHỈ khớp đúng ba giá trị fv/sv/tv. Cho phép chuỗi tuỳ ý sau dấu gạch ngang sẽ cắt
        /// bậy những tên vốn đầy gạch ngang như <c>71-54735-Pin 60-OverLift</c>.
        /// </summary>
        private static readonly Regex ViewSuffix = new Regex(
            @"^(?<file>.+?)\s*[-_]\s*(?<vt>fv|sv|tv)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// Tách tên block thành (fileName, viewType) — CHỈ dùng làm FALLBACK cho block chưa có
        /// FittingRecord (vd block cũ, hoặc block do người khác tạo). Với block do tool tạo,
        /// luôn ưu tiên đọc <see cref="Models.FittingManagement.FittingRecord.FileName"/> và
        /// <see cref="Models.FittingManagement.FittingRecord.ViewType"/> đã lưu tường minh —
        /// parse chuỗi không đáng tin bằng.
        ///
        /// Quy ước tên do Import sinh ra: "{baseFileName}_{view.Name}" (xem
        /// FittingManagementService.JsonImport.cs), có thể kèm hậu tố _1/_2 nếu trùng tên.
        /// Ví dụ: "CAS-0034664_tv"   → ("CAS-0034664", "tv")
        ///        "CAS-0034664_tv_1" → ("CAS-0034664", "tv")
        ///        "SomeBlock"        → ("SomeBlock", "")
        /// </summary>
        public static void ParseBlockName(string blockName, out string fileName, out string viewType)
        {
            fileName = blockName ?? "";
            viewType = "";
            if (string.IsNullOrWhiteSpace(blockName)) return;

            // Bóc hậu tố trùng tên trước (nếu có)
            string working = DuplicateSuffix.Replace(blockName, "");

            // Hậu tố hình chiếu đứng TRƯỚC luật gạch dưới chung, vì thực tế bản vẽ dùng ĐỦ KIỂU
            // dấu phân cách cho cùng một thứ:
            //     CAS-0034664_tv  ·  CAS-0013965-FV  ·  CAS-0055210 - fv  ·  CAS-0012706-Pin 60-Stowed_fv
            // Chỉ nhận dấu gạch ngang khi đuôi ĐÚNG là fv/sv/tv — nếu không, tên như
            // "71-54735-Pin 60-OverLift" sẽ bị cắt bậy ở mọi dấu gạch.
            Match view = ViewSuffix.Match(working);
            if (view.Success)
            {
                fileName = view.Groups["file"].Value;
                viewType = view.Groups["vt"].Value.ToLowerInvariant();
                return;
            }

            int lastUnderscore = working.LastIndexOf('_');
            if (lastUnderscore <= 0 || lastUnderscore == working.Length - 1)
            {
                // Không có dấu _ , hoặc _ ở đầu/cuối → coi như block không thuộc view nào
                fileName = working;
                return;
            }

            fileName = working.Substring(0, lastUnderscore);
            viewType = working.Substring(lastUnderscore + 1);
        }
    }
}
