using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace MCG_FittingManagement.Utilities
{
    /// <summary>Một sheet sẽ ghi ra file .xlsx.</summary>
    public class XlsxSheet
    {
        public string Name { get; set; } = "Sheet";

        /// <summary>Từng hàng, mỗi hàng là mảng ô. Hàng đầu thường là tiêu đề cột.</summary>
        public List<string[]> Rows { get; set; } = new List<string[]>();
    }

    /// <summary>
    /// Ghi file .xlsx theo chuẩn OpenXML (SpreadsheetML) bằng cách **ghi thẳng file zip** — KHÔNG
    /// dùng Excel COM.
    ///
    /// Lý do (giữ nguyên từ bản gốc trong <c>BomPreviewWindow</c>): dùng COM dính lỗi 0x80010114
    /// (COM/RPC) và bắt máy phải cài Excel. Cách này không cần gì cả.
    ///
    /// Mọi ô ghi dạng <c>inlineStr</c> (text) để giữ nguyên Part ID / POS có số 0 ở đầu / mã CAS —
    /// Excel rất hay tự đổi kiểu và ăn mất số 0.
    ///
    /// Tách ra khỏi <c>BomPreviewWindow</c> ngày 2026-08-14I: cửa sổ đó sắp bị xoá (code chết, xem
    /// session C), còn hàm ghi Excel thì cả tab Export BOM lẫn tab Database đều cần.
    /// </summary>
    public static class XlsxWriter
    {
        /// <summary>Ghi danh sách sheet ra <paramref name="path"/>, ghi đè nếu file đã tồn tại.</summary>
        public static void Write(string path, List<XlsxSheet> sheets)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Thiếu đường dẫn file.", nameof(path));
            if (sheets == null || sheets.Count == 0) throw new ArgumentException("Không có sheet nào để ghi.", nameof(sheets));

            if (File.Exists(path)) File.Delete(path);

            using (var fs = new FileStream(path, FileMode.Create))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                AddEntry(zip, "[Content_Types].xml", ContentTypesXml(sheets.Count));
                AddEntry(zip, "_rels/.rels", PackageRelsXml());
                AddEntry(zip, "xl/workbook.xml", WorkbookXml(sheets));
                AddEntry(zip, "xl/_rels/workbook.xml.rels", WorkbookRelsXml(sheets.Count));
                for (int i = 0; i < sheets.Count; i++)
                    AddEntry(zip, $"xl/worksheets/sheet{i + 1}.xml", SheetXml(sheets[i].Rows));
            }
        }

        /// <summary>Tên sheet hợp lệ: bỏ ký tự cấm, cắt còn 31 ký tự.</summary>
        public static string SafeSheetName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Sheet";
            foreach (char bad in new[] { '\\', '/', '?', '*', '[', ']', ':' }) name = name.Replace(bad, '_');
            return name.Length > 31 ? name.Substring(0, 31) : name;
        }

        #region OpenXML parts
        private static void AddEntry(ZipArchive zip, string entryName, string content)
        {
            ZipArchiveEntry entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
            using (Stream s = entry.Open())
            using (var w = new StreamWriter(s, new UTF8Encoding(false)))
                w.Write(content);
        }

        private static string ContentTypesXml(int sheetCount)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            sb.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
            sb.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            sb.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
            for (int i = 1; i <= sheetCount; i++)
                sb.Append("<Override PartName=\"/xl/worksheets/sheet").Append(i)
                  .Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            sb.Append("</Types>");
            return sb.ToString();
        }

        private static string PackageRelsXml()
            => "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
             + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
             + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>"
             + "</Relationships>";

        private static string WorkbookXml(List<XlsxSheet> sheets)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" ")
              .Append("xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>");
            for (int i = 0; i < sheets.Count; i++)
                sb.Append("<sheet name=\"").Append(EscAttr(SafeSheetName(sheets[i].Name)))
                  .Append("\" sheetId=\"").Append(i + 1)
                  .Append("\" r:id=\"rId").Append(i + 1).Append("\"/>");
            sb.Append("</sheets></workbook>");
            return sb.ToString();
        }

        private static string WorkbookRelsXml(int sheetCount)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (int i = 1; i <= sheetCount; i++)
                sb.Append("<Relationship Id=\"rId").Append(i)
                  .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet")
                  .Append(i).Append(".xml\"/>");
            sb.Append("</Relationships>");
            return sb.ToString();
        }

        private static string SheetXml(List<string[]> rows)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");

            for (int r = 0; r < rows.Count; r++)
            {
                int rowNum = r + 1;
                sb.Append("<row r=\"").Append(rowNum).Append("\">");

                string[] cells = rows[r] ?? new string[0];
                for (int c = 0; c < cells.Length; c++)
                {
                    string v = cells[c];
                    if (string.IsNullOrEmpty(v)) continue;   // ô rỗng thì bỏ hẳn, file nhẹ hơn

                    sb.Append("<c r=\"").Append(ColLetter(c)).Append(rowNum)
                      .Append("\" t=\"inlineStr\"><is><t xml:space=\"preserve\">")
                      .Append(EscText(Sanitize(v)))
                      .Append("</t></is></c>");
                }
                sb.Append("</row>");
            }

            sb.Append("</sheetData></worksheet>");
            return sb.ToString();
        }

        /// <summary>Chỉ số cột 0-based → chữ cái cột Excel (0 → A, 26 → AA).</summary>
        private static string ColLetter(int index0)
        {
            string s = "";
            int n = index0 + 1;
            while (n > 0) { int rem = (n - 1) % 26; s = (char)('A' + rem) + s; n = (n - 1) / 26; }
            return s;
        }

        private static string EscText(string s)
            => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        private static string EscAttr(string s)
            => EscText(s).Replace("\"", "&quot;");

        /// <summary>Bỏ ký tự điều khiển XML không chấp nhận — file sẽ hỏng nếu để lọt.</summary>
        private static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char ch in s)
                if (ch == '\t' || ch == '\n' || ch == '\r' || (ch >= 0x20 && ch != 0xFFFE && ch != 0xFFFF))
                    sb.Append(ch);
            return sb.ToString();
        }
        #endregion
    }
}
