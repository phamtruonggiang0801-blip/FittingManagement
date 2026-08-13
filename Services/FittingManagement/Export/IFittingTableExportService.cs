using System.Collections.Generic;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Export
{
    /// <summary>
    /// Xuất bảng của tab Fitting Manager ra clipboard hoặc file CSV.
    ///
    /// Tách khỏi View để phần dựng nội dung (thứ tự cột, quy tắc escape) chỉ tồn tại một chỗ —
    /// copy và export phải cho ra cùng một bảng, lệch nhau là user mất niềm tin vào cả hai.
    /// </summary>
    public interface IFittingTableExportService
    {
        /// <summary>
        /// Dựng nội dung bảng dạng phân cách. Dùng <c>'\t'</c> cho clipboard (dán thẳng vào Excel
        /// ra đúng cột) và <c>','</c> cho file CSV.
        /// </summary>
        string BuildDelimitedText(IEnumerable<FittingGroup> groups, char delimiter);

        /// <summary>
        /// Ghi CSV vào <paramref name="folder"/> và trả về đường dẫn đầy đủ đã ghi.
        ///
        /// Tên file có kèm dấu thời gian nên KHÔNG bao giờ đè lên bản xuất trước — user xuất
        /// nhiều lần để so sánh là chuyện thường, và im lặng đè mất bản cũ thì không cứu lại được.
        ///
        /// Ghi UTF-8 CÓ BOM: thiếu BOM thì Excel đọc file theo codepage hệ thống, mọi ký tự
        /// tiếng Việt trong cột Description sẽ hiện thành ký tự rác.
        /// </summary>
        string ExportCsv(IEnumerable<FittingGroup> groups, string folder, string drawingName);
    }
}
