using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Properties
{
    /// <summary>
    /// Hợp đồng cho tab "Properties" — soi toàn bộ dữ liệu của 1 đối tượng trên bản vẽ.
    ///
    /// Đây là công cụ CHẨN ĐOÁN chính của tầng lưu trữ mới: ngoài properties thường của entity,
    /// nó đọc CẢ HAI nơi lưu (Xrecord trên block và NOD catalog) rồi ĐỐI CHIẾU — chỗ duy nhất
    /// nhìn thấy được 2 nơi có lệch nhau không.
    /// </summary>
    public interface IFittingPropertiesService
    {
        /// <summary>
        /// Đọc mọi thông tin của <paramref name="entityId"/> thành danh sách dòng name/value đã
        /// gom nhóm sẵn. Trả list rỗng nếu ObjectId không hợp lệ — không throw.
        /// </summary>
        List<PropertyEntry> Inspect(Database db, ObjectId entityId);
    }
}
