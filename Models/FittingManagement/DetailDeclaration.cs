using System.Collections.Generic;

namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>
    /// Một Detail được KHAI BÁO trong bản vẽ (đọc từ block "Working Details" — xem
    /// <c>IDetailManagerService</c>).
    ///
    /// Đây là **danh sách đóng** dùng để kiểm tra: nhãn quét được trong khung A1 chỉ được nhận là
    /// Detail khi có tên trong danh sách này. Trước đây regex tự ĐOÁN cái gì là Detail nên vừa nuốt
    /// nhầm (nhãn view "DETAIL EIL 4") vừa bỏ sót — xem SESSION_LOG session 2026-08-14E/F.
    ///
    /// Model thuần, KHÔNG import AutoCAD namespace (theo CLAUDE.md mục 6).
    /// </summary>
    public class DetailDeclaration
    {
        /// <summary>Tên chuẩn hoá, vd <c>"Det.3m"</c>. Đây cũng là tên cột trên form Hull.</summary>
        public string Name { get; set; }

        /// <summary>
        /// Số lần Detail này lặp lại trên tàu — hàng <c>QTY of Det.</c> của form Hull.
        ///
        /// Mặc định = **số lần nhãn xuất hiện** trong block "Working Details" (đếm tự động, không bắt
        /// user nhập tay). Đo trên <c>Test Working Detail.dxf</c>: DET.1 xuất hiện 12 lần, DET.2 5 lần,
        /// DET.19 4 lần… User vẫn sửa tay được (xem <see cref="IsQuantityOverridden"/>).
        /// </summary>
        public int Quantity { get; set; } = 1;

        /// <summary>Số lần nhãn thực sự xuất hiện lúc quét — giữ lại để biết user đã sửa lệch bao nhiêu.</summary>
        public int ScannedQuantity { get; set; }

        /// <summary>User đã sửa tay <see cref="Quantity"/> ⇒ lần quét sau KHÔNG được ghi đè.</summary>
        public bool IsQuantityOverridden { get; set; }

        /// <summary>Chuỗi thô đọc được (vd <c>"%%UDET.3M"</c>) — chỉ phục vụ chẩn đoán.</summary>
        public string RawLabel { get; set; }

        /// <summary>Số fitting đếm được thuộc Detail này (điền sau, từ kết quả scan bên Export BOM).</summary>
        public int FittingCount { get; set; }

        public override string ToString() => $"{Name} ×{Quantity}";
    }

    /// <summary>Kết quả một lần quét khai báo Detail — đủ để hiện lên UI mà không cần đọc lại bản vẽ.</summary>
    public class DetailScanResult
    {
        /// <summary>Danh sách Detail đã khai báo, sắp theo số rồi hậu tố.</summary>
        public List<DetailDeclaration> Details { get; set; } = new List<DetailDeclaration>();

        /// <summary>Tên các block user đã chọn làm nguồn khai báo.</summary>
        public List<string> SourceBlocks { get; set; } = new List<string>();

        /// <summary>User bấm ESC / huỷ lúc chọn block — KHÔNG phải lỗi, chỉ là không làm gì.</summary>
        public bool Cancelled { get; set; }

        /// <summary>
        /// Đã phải chui xuống block LỒNG mới thấy nhãn (con trực tiếp không có nhãn nào).
        /// Hiện lên UI vì lúc này <c>QTY of Det.</c> có nguy cơ đếm trùng — xem
        /// <c>DetailManagerService.CollectLabels</c>.
        /// </summary>
        public bool UsedNestedFallback { get; set; }

        /// <summary>Tổng số nhãn đọc được (kể cả trùng) — <c>Details</c> là bản đã gom nhóm.</summary>
        public int TotalLabels { get; set; }

        /// <summary>
        /// Chuỗi text nằm trong block nguồn nhưng KHÔNG đọc ra tên Detail — hiện lên để user biết có
        /// bỏ sót gì không, thay vì im lặng loại bỏ (nguyên tắc đã chốt ở session AS: hiện ra, không giấu).
        /// </summary>
        public List<string> UnparsedLabels { get; set; } = new List<string>();

        /// <summary>Không có block nguồn nào (user không chọn được block hợp lệ).</summary>
        public bool SourceMissing => SourceBlocks.Count == 0;
    }
}
