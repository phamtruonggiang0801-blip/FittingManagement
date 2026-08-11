using System.Collections.Generic;

namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>
    /// Kết quả 1 lần chèn Fitting Table — đường dẫn báo cáo chẩn đoán + danh sách view có kích thước
    /// BẤT THƯỜNG (extents vượt xa trung vị).
    /// Vì sao cần: layout đặt view ở tỉ lệ thật 1:1, nên một block có extents khổng lồ (thường do nét vẽ
    /// lạc nằm xa gốc trong định nghĩa block) sẽ kéo cả bảng phình lên hàng trăm mét. Tool KHÔNG tự scale
    /// hay bỏ view (quyết định của user) — chỉ cảnh báo để user tự sửa block nguồn.
    /// Model thuần, KHÔNG import namespace AutoCAD.
    /// </summary>
    public class FittingTableInsertResult
    {
        /// <summary>Đường dẫn file báo cáo chẩn đoán (.txt) trong Project Folder.</summary>
        public string ReportPath { get; set; }

        /// <summary>Tên các block có kích thước bất thường, đã sắp theo kích thước giảm dần.</summary>
        public List<string> OversizedViews { get; set; } = new List<string>();

        /// <summary>Bề rộng bảng vừa vẽ (mm).</summary>
        public double TableWidth { get; set; }

        /// <summary>Chiều cao bảng vừa vẽ (mm).</summary>
        public double TableHeight { get; set; }

        /// <summary>Có view nào quá khổ không — dùng để quyết định có hiện cảnh báo hay không.</summary>
        public bool HasOversizedViews => OversizedViews != null && OversizedViews.Count > 0;
    }
}
