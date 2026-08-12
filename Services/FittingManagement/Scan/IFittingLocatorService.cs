using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Scan
{
    /// <summary>Kết quả một lần định vị fitting trên bản vẽ.</summary>
    public class FittingLocateResult
    {
        /// <summary>true nếu tìm thấy block definition tương ứng trong BlockTable.</summary>
        public bool DefinitionFound { get; set; }

        /// <summary>Số BlockReference thực sự nằm trong Model Space.</summary>
        public int ReferenceCount { get; set; }

        /// <summary>true nếu đã zoom + highlight được.</summary>
        public bool Located { get; set; }

        /// <summary>Thông báo hiển thị cho user (tiếng Việt).</summary>
        public string Message { get; set; }
    }

    /// <summary>
    /// Định vị fitting trên bản vẽ: tìm BlockReference theo BlockGuid, zoom tới và highlight.
    ///
    /// Lưu ý kiến trúc: sau pivot, Import chỉ tạo **block definition**; fitting chỉ xuất hiện trên
    /// bản vẽ sau khi user bấm Insert to CAD. Vì vậy "có definition nhưng 0 reference" là trạng
    /// thái HỢP LỆ và thường gặp — phải báo đúng cho user chứ không coi là lỗi.
    /// </summary>
    public interface IFittingLocatorService
    {
        /// <summary>Zoom tới và highlight mọi view block của <paramref name="group"/>.</summary>
        FittingLocateResult ZoomAndHighlight(Document doc, FittingGroup group);

        /// <summary>Zoom tới và highlight theo danh sách BlockGuid cụ thể.</summary>
        FittingLocateResult ZoomAndHighlight(Document doc, IEnumerable<string> blockGuids);
    }
}
