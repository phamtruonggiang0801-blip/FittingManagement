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

        /// <summary>
        /// Vị trí (0-based) của đối tượng thực sự được zoom tới, trong danh sách
        /// <see cref="ReferenceCount"/> đối tượng tìm được. Dùng để View hiển thị "đang xem 2/3".
        /// </summary>
        public int ZoomedIndex { get; set; }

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
        /// <summary>
        /// Zoom tới MỘT đối tượng của <paramref name="group"/> và highlight TẤT CẢ.
        ///
        /// Cố ý zoom vào từng đối tượng một chứ KHÔNG gộp bounding box của cả nhóm: cùng một view
        /// block thường được chèn ở nhiều nơi (trong Fitting Table và ngoài bản vẽ), gộp lại thì
        /// khung nhìn trải rộng cả bản vẽ và fitting hiện ra chỉ còn một chấm.
        ///
        /// <paramref name="occurrenceIndex"/> chọn đối tượng thứ mấy, tự quay vòng theo số đối
        /// tượng tìm được — View tăng dần chỉ số này mỗi lần user bấm lại cùng một dòng để duyệt
        /// qua mọi chỗ fitting xuất hiện.
        /// </summary>
        FittingLocateResult ZoomAndHighlight(Document doc, FittingGroup group, int occurrenceIndex = 0);

        /// <summary>Zoom tới và highlight theo danh sách BlockGuid cụ thể.</summary>
        FittingLocateResult ZoomAndHighlight(Document doc, IEnumerable<string> blockGuids, int occurrenceIndex = 0);
    }
}
