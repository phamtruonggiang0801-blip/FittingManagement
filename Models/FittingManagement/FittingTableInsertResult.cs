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

        /// <summary>
        /// Góc TRÊN-TRÁI của bảng vừa vẽ (toạ độ WCS). Cùng với Width/Height là đủ để zoom tới
        /// đúng bảng — cần cho việc "vẽ xong bảng nào thì hiện ngay bảng đó rồi mới hỏi điểm chèn
        /// của bảng tiếp theo".
        ///
        /// Kiểu double thay vì Point3d để Model không phải import namespace AutoCAD (CLAUDE.md §6).
        /// </summary>
        public double InsertX { get; set; }

        public double InsertY { get; set; }

        /// <summary>
        /// ĐIỂM CHÈN đã dùng (đỉnh dải Title, cao hơn <see cref="InsertY"/> đúng bằng chiều cao
        /// Title). Cần riêng khỏi InsertX/InsertY vì để đặt bảng THỨ HAI ngang hàng bảng thứ nhất
        /// thì phải truyền lại đúng loại điểm mà hàm vẽ nhận vào, không phải góc thân bảng.
        /// </summary>
        public double InsertPointX { get; set; }

        public double InsertPointY { get; set; }

        public double InsertPointZ { get; set; }

        /// <summary>true nếu InsertX/InsertY có giá trị thật (bảng đã thực sự được vẽ).</summary>
        public bool HasBounds => TableWidth > 0 && TableHeight > 0;

        /// <summary>Có view nào quá khổ không — dùng để quyết định có hiện cảnh báo hay không.</summary>
        public bool HasOversizedViews => OversizedViews != null && OversizedViews.Count > 0;
    }
}
