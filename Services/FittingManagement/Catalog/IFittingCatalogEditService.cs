using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Catalog
{
    /// <summary>
    /// Sửa/xoá fitting đã có trong catalog của bản vẽ.
    ///
    /// Tách khỏi <c>IFittingRecordWriter</c> (chuyên NẠP fitting vào) vì đây là chiều ngược lại và
    /// có rủi ro khác hẳn — xoá nhầm là mất dữ liệu, nên đường xoá phải đi qua đúng một chỗ.
    /// </summary>
    public interface IFittingCatalogEditService
    {
        /// <summary>
        /// Gỡ các fitting khỏi catalog: xoá entry trong NOD và Xrecord trên block, cho MỌI view
        /// block của từng nhóm.
        ///
        /// KHÔNG xoá block khỏi bản vẽ và KHÔNG xoá hình đã vẽ — chỉ gỡ phần dữ liệu quản lý.
        /// Cố ý như vậy: user bấm Delete trên bảng quản lý là muốn thôi theo dõi fitting đó, chứ
        /// không phải muốn mất hình trên bản vẽ; muốn xoá hình thì dùng lệnh ERASE của AutoCAD.
        ///
        /// Trả về số VIEW BLOCK thực sự đã gỡ (không phải số nhóm).
        /// </summary>
        int DeleteGroups(Database db, IEnumerable<FittingGroup> groups);

        /// <summary>
        /// Chuyển các fitting sang nhóm BOM khác (Hull ⇄ Panel) — ghi xuống MỌI view block của
        /// từng nhóm để các view của cùng fitting không bao giờ lệch nhóm nhau.
        ///
        /// <paramref name="bomType"/> phải là giá trị chuẩn của
        /// <see cref="MCG_FittingManagement.Utilities.FittingManagement.FittingBomType"/>.
        ///
        /// Trả về số VIEW BLOCK đã đổi (không phải số nhóm).
        /// </summary>
        int ReassignBomType(Database db, IEnumerable<FittingGroup> groups, string bomType);
    }
}
