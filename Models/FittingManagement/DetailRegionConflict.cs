using System.Collections.Generic;

namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>
    /// Một MIỀN trong khung A1 chứa từ 2 nhãn Detail KHÁC NHAU trở lên — nghĩa là bản vẽ thiếu vạch
    /// ngăn <c>Mechanical-AM_7</c> giữa chúng, nên thuật toán chia miền không tách được.
    ///
    /// Hệ quả: mọi fitting trong miền đó bị dồn về MỘT Detail ⇒ đếm sai. Đây là lỗi của BẢN VẼ chứ
    /// không phải của tool, nên phải báo cho user sửa rồi quét lại (user chốt 2026-08-14).
    ///
    /// Đo được trên <c>Test Count Fittings In Detal In Hull.dxf</c>: miền [0] chứa 4 nhãn
    /// (Det.52, EIL 2, EIL 3, EIL 7) vì 2 vạch dọc dừng cách đáy khung 511 mm.
    ///
    /// Toạ độ để dạng <c>double</c> thuần — Models KHÔNG được import AutoCAD (CLAUDE.md mục 6);
    /// View tự dựng <c>Extents3d</c> để highlight.
    /// </summary>
    public class DetailRegionConflict
    {
        /// <summary>Khung A1 thứ mấy (theo thứ tự đã sort trên→dưới, trái→phải).</summary>
        public int FrameIndex { get; set; }

        public double MinX { get; set; }
        public double MinY { get; set; }
        public double MaxX { get; set; }
        public double MaxY { get; set; }

        /// <summary>Các tên Detail cùng nằm trong miền này, đã sắp xếp.</summary>
        public List<string> DetailNames { get; set; } = new List<string>();

        /// <summary>Tên được chọn (nhiều phiếu nhất) — các tên còn lại bị gộp vào đây.</summary>
        public string ChosenName { get; set; }

        public override string ToString() =>
            $"Frame[{FrameIndex}] {string.Join(" + ", DetailNames)} → {ChosenName}";
    }
}
