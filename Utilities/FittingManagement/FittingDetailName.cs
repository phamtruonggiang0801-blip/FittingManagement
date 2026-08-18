using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Đọc và so sánh TÊN DETAIL ("Det.3", "DET.51M", "Detail 12"…).
    ///
    /// **Vì sao tên Detail là CHUỖI chứ không phải số nguyên** (đổi 2026-08-14F): luật cũ dùng
    /// <c>int</c> nên hậu tố chữ bị nuốt — <c>"DET.3"</c> và <c>"DET.3M"</c> cùng ra 3 và bị gộp làm
    /// một. Đo trên bản vẽ thật (<c>Test Working Detail.dxf</c>): khai báo có **57 tên phân biệt**
    /// nhưng luật cũ chỉ còn **53** — mất đúng 4 tên `DET.3M`, `DET.4M`, `DET.6M`, `DET.51M`. File
    /// mẫu <c>fittings-in-hull-exported-data.md</c> cũng có `Det.3` và `Det.3m` là HAI cột riêng với
    /// `QTY of Det.` khác nhau ⇒ gộp chúng là đếm sai số lượng.
    ///
    /// Luật do user chốt 2026-08-14: chuẩn hoá (bỏ mã định dạng, chuyển thường, bỏ khoảng trắng) rồi
    /// lấy **số ngay sau** chuỗi `det` / `detail` (dấu chấm tuỳ chọn), **kèm hậu tố chữ nếu có**.
    ///
    /// Toán/chuỗi thuần, KHÔNG gọi API AutoCAD ⇒ kiểm thử được ngoài AutoCAD (cùng lý do với
    /// <see cref="FittingFrameRegions"/>).
    /// </summary>
    public static class FittingDetailName
    {
        /// <summary>
        /// Số ngay sau "det"/"detail" (chấm tuỳ chọn), kèm hậu tố chữ.
        /// Cố tình KHÔNG cho token chữ xen giữa: nhãn `"DETAIL EIL 4"` trong bản vẽ là tên VIEW/SECTION,
        /// không phải Detail — xác nhận bằng danh sách khai báo ở block "Working Details" chỉ có `DET.n`
        /// (session 2026-08-14F). Nới regex ở đây sẽ nuốt nhầm chúng thành Detail.
        /// </summary>
        private static readonly Regex DetailPattern =
            new Regex(@"det(?:ail)?s?\.?(\d+)([a-z]*)", RegexOptions.Compiled);

        /// <summary>Mã định dạng của AutoCAD (%%U gạch chân, %%D độ…) — phải bỏ trước khi đọc số.</summary>
        private static readonly Regex FormattingCodes = new Regex(@"%%[a-zA-Z]", RegexOptions.Compiled);

        /// <summary>Khoảng trắng — bỏ hết để "Det. 3 M" và "DET.3M" ra cùng một tên.</summary>
        private static readonly Regex Whitespace = new Regex(@"\s+", RegexOptions.Compiled);

        /// <summary>
        /// Chuẩn hoá chuỗi thô trước khi dò: bỏ mã định dạng, chuyển chữ thường, bỏ mọi khoảng trắng.
        /// </summary>
        public static string Normalize(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = FormattingCodes.Replace(raw, "");
            s = Whitespace.Replace(s, "");
            return s.ToLowerInvariant();
        }

        /// <summary>
        /// Thử đọc tên Detail từ một chuỗi bất kỳ (nội dung TEXT/MTEXT, tên block, giá trị attribute).
        /// </summary>
        /// <param name="raw">Chuỗi thô, có thể chứa mã định dạng và khoảng trắng.</param>
        /// <param name="name">Tên chuẩn hoá dạng <c>"Det.3m"</c>; rỗng nếu không đọc được.</param>
        /// <returns>True nếu đọc được tên Detail.</returns>
        public static bool TryParse(string raw, out string name)
        {
            name = null;

            Match m = DetailPattern.Match(Normalize(raw));
            if (!m.Success) return false;

            name = Format(m.Groups[1].Value, m.Groups[2].Value);
            return true;
        }

        /// <summary>Đọc tên Detail, trả null nếu không có — tiện cho LINQ.</summary>
        public static string Parse(string raw) => TryParse(raw, out string n) ? n : null;

        /// <summary>
        /// Dựng tên hiển thị chuẩn: <c>"Det." + số + hậu tố thường</c> (vd <c>Det.3</c>, <c>Det.3m</c>).
        /// Bám theo file mẫu <c>fittings-in-hull-exported-data.md</c> — đây là tên sẽ lên ĐẦU CỘT của
        /// form Hull nên phải khớp với cách user đang ghi trong Excel.
        /// </summary>
        public static string Format(string number, string suffix)
        {
            // Bỏ số 0 vô nghĩa ở đầu ("Det.007" và "Det.7" là một).
            string n = long.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out long v)
                ? v.ToString(CultureInfo.InvariantCulture)
                : (number ?? "");

            return "Det." + n + (suffix ?? "").ToLowerInvariant();
        }

        /// <summary>Phần SỐ của tên Detail (dùng để sắp xếp). Không đọc được ⇒ <see cref="int.MaxValue"/>.</summary>
        public static int NumberOf(string detailName)
        {
            Match m = Regex.Match(detailName ?? "", @"\d+");
            return m.Success && int.TryParse(m.Value, out int n) ? n : int.MaxValue;
        }

        /// <summary>Phần HẬU TỐ chữ của tên Detail ("Det.3m" → "m"; "Det.3" → "").</summary>
        public static string SuffixOf(string detailName)
        {
            Match m = Regex.Match(detailName ?? "", @"\d+([a-zA-Z]*)$");
            return m.Success ? m.Groups[1].Value.ToLowerInvariant() : "";
        }

        /// <summary>
        /// So sánh để sắp thứ tự cột: theo SỐ trước, rồi tới hậu tố ⇒ <c>Det.3</c> đứng trước
        /// <c>Det.3m</c>, và <c>Det.2</c> đứng trước <c>Det.10</c> (sắp theo chuỗi thuần sẽ sai).
        /// </summary>
        public static int Compare(string a, string b)
        {
            int na = NumberOf(a), nb = NumberOf(b);
            if (na != nb) return na.CompareTo(nb);

            int bySuffix = string.CompareOrdinal(SuffixOf(a), SuffixOf(b));
            if (bySuffix != 0) return bySuffix;

            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Bộ so sánh dùng cho <c>OrderBy</c> / <c>SortedSet</c>.</summary>
        public static IComparer<string> Comparer { get; } = new DetailNameComparer();

        private sealed class DetailNameComparer : IComparer<string>
        {
            public int Compare(string x, string y) => FittingDetailName.Compare(x, y);
        }
    }
}
