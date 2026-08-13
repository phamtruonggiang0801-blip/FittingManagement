using System;
using System.Collections.Generic;

namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>
    /// Một HÀNG đúng như đã được VẼ RA trên Fitting Table.
    ///
    /// Đây là bản chụp nội dung bảng tại thời điểm chèn, KHÔNG phải nguồn gốc dữ liệu (nguồn gốc
    /// vẫn là NOD catalog). Có nó thì Scan mới trả lời được câu "bảng đang vẽ trên giấy có còn
    /// khớp với catalog không" — trước đây bảng vẽ xong là mất dấu, sửa Position trên palette thì
    /// bảng cũ vẫn nằm đó với số cũ mà không ai biết.
    ///
    /// Model thuần — KHÔNG import namespace AutoCAD (CLAUDE.md §6).
    /// </summary>
    public class FittingTableRow
    {
        /// <summary>Khoá gom hàng của bảng (Part Complete ID, hoặc File Name khi thiếu Part ID).</summary>
        public string PartNumber { get; set; }

        /// <summary>GUID định danh THẬT của fitting trong NOD — nguồn tra cứu chính xác, không phụ thuộc Part ID có đổi hay không.</summary>
        public string FittingGuid { get; set; }

        public string Position { get; set; }
        public string VaultName { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string Mass { get; set; }
        public string Designer { get; set; }

        /// <summary>Tên các view block đã vẽ trong ô Views của hàng này.</summary>
        public List<string> ViewBlocks { get; set; } = new List<string>();
    }

    /// <summary>Toàn bộ nội dung một Fitting Table đã vẽ, lưu trong Xrecord của bảng.</summary>
    public class FittingTableData
    {
        /// <summary>Định danh bảng — trùng Table ID gắn trong XData của mọi entity thuộc bảng.</summary>
        public string TableGuid { get; set; }

        /// <summary>Tiêu đề bảng, vd "FITTING IN HULL".</summary>
        public string Title { get; set; }

        /// <summary>Thời điểm vẽ, ISO 8601.</summary>
        public string CreatedIso { get; set; }

        public List<FittingTableRow> Rows { get; set; } = new List<FittingTableRow>();
    }

    /// <summary>
    /// Thẻ gắn trên MỘT Ô của bảng đã vẽ — cho biết ô đó đến từ đâu.
    ///
    /// Có nó thì click vào một dòng chữ bất kỳ trong bảng là biết ngay nó thuộc bảng nào, fitting
    /// nào, field nào, và giá trị LÚC VẼ là bao nhiêu (so với catalog hiện tại để biết đã cũ chưa).
    /// </summary>
    public class FittingTableCellTag
    {
        public string TableGuid { get; set; }
        public string TableTitle { get; set; }

        /// <summary>Khoá hàng — Part Complete ID, hoặc File Name khi fitting chưa có Part ID.</summary>
        public string PartNumber { get; set; }

        /// <summary>GUID định danh THẬT của fitting trong NOD — dùng để tra cứu chính xác, thay cho việc chỉ dựa vào PartNumber.</summary>
        public string FittingGuid { get; set; }

        /// <summary>GUID của đúng view block này (rỗng với ô chữ, chỉ có ở ô Views).</summary>
        public string BlockGuid { get; set; }

        /// <summary>Tên cột, vd "Pos", "Description". Rỗng = ô Views.</summary>
        public string Field { get; set; }

        /// <summary>Giá trị đã vẽ ra ô tại thời điểm chèn bảng.</summary>
        public string Value { get; set; }
    }

    /// <summary>Một khác biệt giữa bảng đã vẽ và catalog hiện tại.</summary>
    public class FittingTableDiff
    {
        /// <summary>Tiêu đề bảng chứa khác biệt này.</summary>
        public string TableTitle { get; set; }

        public string PartNumber { get; set; }

        /// <summary>Tên field lệch, hoặc rỗng khi cả hàng thừa/thiếu.</summary>
        public string Field { get; set; }

        public string InTable { get; set; }
        public string InCatalog { get; set; }

        /// <summary>Mô tả loại khác biệt: "changed" | "missing-in-table" | "extra-in-table".</summary>
        public string Kind { get; set; }

        public override string ToString() =>
            Kind == "changed"
                ? $"{PartNumber} · {Field}: bảng='{InTable}' | catalog='{InCatalog}'"
                : $"{PartNumber} · {Kind}";
    }
}
