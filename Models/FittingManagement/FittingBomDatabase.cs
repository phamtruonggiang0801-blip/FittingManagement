using System;
using System.Collections.Generic;

namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>
    /// Nội dung file <c>db_&lt;project&gt;_&lt;drawing&gt;.json</c> đặt cạnh file .dwg — **nguồn sự
    /// thật** cho việc tổng hợp BOM cả dự án (user chốt 2026-08-14C).
    ///
    /// Ba tầng lưu trữ, đừng nhầm lẫn:
    ///   • NOD/Xrecord   — bản NHÁP đang làm dở của MỘT bản vẽ, ghi liên tục.
    ///   • File này      — bản ĐÃ CHỐT, chỉ ghi khi user bấm "Save To DB" và xác nhận.
    ///   • FittingCatalog.json — thư viện item theo Project Folder, KHÔNG chứa kết quả quét.
    ///
    /// Models thuần, KHÔNG import AutoCAD (CLAUDE.md mục 6).
    /// </summary>
    public class FittingBomDatabase
    {
        /// <summary>Đổi khi cấu trúc file đổi — cho phép sau này đọc được file cũ.</summary>
        public int SchemaVersion { get; set; } = 1;

        public BomProjectInfo Project { get; set; } = new BomProjectInfo();

        /// <summary>Item ("T", "Z"…) — một CHIỀU của pivot lúc export, nhập ở tab Detail Manager.</summary>
        public BomItemInfo Item { get; set; } = new BomItemInfo();

        public BomDrawingInfo Drawing { get; set; } = new BomDrawingInfo();

        /// <summary>
        /// Danh sách fitting (đã khử trùng theo Part ID) — chụp lại thuộc tính để sau khi merge vẫn
        /// đọc được mà không cần mở lại bản vẽ gốc.
        /// </summary>
        public List<BomItemLine> Items { get; set; } = new List<BomItemLine>();

        /// <summary>Panel và Detail dùng CHUNG cấu trúc, chỉ khác <see cref="BomContainer.Kind"/>.</summary>
        public List<BomContainer> Containers { get; set; } = new List<BomContainer>();
    }

    public class BomProjectInfo
    {
        public string Name { get; set; } = "";
        public string Code { get; set; } = "";
    }

    public class BomItemInfo
    {
        /// <summary>Mã Item, vd "T" / "Z".</summary>
        public string Name { get; set; } = "";
    }

    public class BomDrawingInfo
    {
        public string FileName { get; set; } = "";
        public string Author { get; set; } = "";
        public string CreatedDate { get; set; } = "";
        public string ModifiedDate { get; set; } = "";
    }

    /// <summary>Một fitting trong danh sách chủ của bản vẽ.</summary>
    public class BomItemLine
    {
        public string VaultName { get; set; } = "";
        public string PartId { get; set; } = "";
        public string XClass { get; set; } = "";
        public string Description { get; set; } = "";
        public string UoM { get; set; } = "pcs";

        /// <summary>
        /// Thứ tự trong danh sách chủ = <c>Position</c> của fitting nhóm Panel bên Fitting Manager
        /// (user chốt 2026-08-14H: *"fittings in panel thì position được hiểu là order number"*).
        /// Lưu lại để lúc merge nhiều bản vẽ vẫn sắp đúng thứ tự mà không phải mở lại bản vẽ nào.
        /// </summary>
        public int OrderNo { get; set; }

        public bool IsAccessory { get; set; }
        public string ParentPartId { get; set; } = "";
    }

    /// <summary>Một Panel hoặc một Detail, kèm danh sách fitting bên trong.</summary>
    public class BomContainer
    {
        /// <summary><c>"Panel"</c> hoặc <c>"Detail"</c>.</summary>
        public string Kind { get; set; } = BomContainerKind.Panel;

        /// <summary>Tên hiển thị: <c>"9D-03P"</c> (Panel) hoặc <c>"Det.3m"</c> (Detail).</summary>
        public string Name { get; set; } = "";

        /// <summary>
        /// Số lần container này lặp lại — hàng <c>QTY of Det.</c> của form Hull, lấy từ tab Detail
        /// Manager (đếm số lần nhãn xuất hiện trong block "Working Details"). Panel mặc định 1.
        /// </summary>
        public int Multiplier { get; set; } = 1;

        public string CreatedDate { get; set; } = "";
        public string ModifiedDate { get; set; } = "";

        public List<BomContainerLine> Lines { get; set; } = new List<BomContainerLine>();
    }

    /// <summary>Một fitting NẰM TRONG một container, kèm số lượng và vị trí.</summary>
    public class BomContainerLine
    {
        public string PartId { get; set; } = "";
        public int Qty { get; set; }

        /// <summary>
        /// Position TRONG container này — với Panel là số dẫn xuất bắt đầu từ <c>002</c>, đánh theo
        /// thứ tự <see cref="BomItemLine.OrderNo"/>, chỉ cấp cho fitting THỰC SỰ có mặt.
        ///
        /// Cùng một fitting ở panel khác nhau có Position KHÁC nhau — vì thế nó nằm ở đây chứ không
        /// nằm trên <see cref="BomItemLine"/> (xem SESSION_LOG session 2026-08-14H, Vấn đề 2).
        /// </summary>
        public string Pos { get; set; } = "";

        /// <summary>User đã sửa tay số lượng — giữ lại để biết số này không còn khớp kết quả quét.</summary>
        public bool ManualQty { get; set; }
    }

    /// <summary>Giá trị hợp lệ của <see cref="BomContainer.Kind"/>.</summary>
    public static class BomContainerKind
    {
        public const string Panel = "Panel";
        public const string Detail = "Detail";
    }

    /// <summary>Một khác biệt giữa file JSON đã lưu và NOD của bản vẽ đang mở.</summary>
    public class BomDatabaseDrift
    {
        /// <summary>Loại lệch — xem <see cref="BomDriftKind"/>.</summary>
        public string Kind { get; set; }

        public string PartId { get; set; } = "";
        public string VaultName { get; set; } = "";

        /// <summary>Giá trị trong file JSON (bản đã chốt lần trước).</summary>
        public string InDatabase { get; set; } = "";

        /// <summary>Giá trị hiện tại trên bản vẽ (NOD).</summary>
        public string InDrawing { get; set; } = "";

        public override string ToString() => $"[{Kind}] {VaultName}/{PartId}";
    }

    /// <summary>Các loại lệch giữa JSON và NOD.</summary>
    public static class BomDriftKind
    {
        /// <summary>Có trong JSON nhưng KHÔNG còn trong bản vẽ — đã bị xoá sau lần Save To DB gần nhất.</summary>
        public const string MissingInDrawing = "Removed from the drawing";

        /// <summary>Có trong bản vẽ nhưng CHƯA có trong JSON — thêm mới, chưa Save To DB.</summary>
        public const string NotSavedYet = "Not saved to the database yet";

        /// <summary>Order number (Position bên Fitting Manager) đã đổi kể từ lần lưu.</summary>
        public const string OrderChanged = "Order number changed";
    }

    /// <summary>Kết quả đối chiếu JSON ↔ NOD lúc mở lại bản vẽ.</summary>
    public class BomDatabaseSyncResult
    {
        /// <summary>Chưa có file JSON — bản vẽ này chưa từng Save To DB. KHÔNG phải lỗi.</summary>
        public bool DatabaseMissing { get; set; }

        public List<BomDatabaseDrift> Drifts { get; set; } = new List<BomDatabaseDrift>();

        /// <summary>Số container (Panel + Detail) đọc được từ JSON.</summary>
        public int ContainerCount { get; set; }

        public bool InSync => Drifts.Count == 0;
    }

    /// <summary>Kết quả một lần gộp nhiều file JSON — dùng cho tab Database.</summary>
    public class BomMergeResult
    {
        /// <summary>Dữ liệu đã gộp, phẳng thành bảng fact để pivot.</summary>
        public List<BomFactRow> Rows { get; set; } = new List<BomFactRow>();

        public List<string> SourceFiles { get; set; } = new List<string>();

        /// <summary>
        /// Container trùng tên giữa 2 file khác nhau — leader phải tự quyết giữ bản nào
        /// (user chốt 2026-08-14C: cảnh báo + so sánh 2 bên kèm timestamp, KHÔNG tự cộng dồn).
        /// </summary>
        public List<BomMergeConflict> Conflicts { get; set; } = new List<BomMergeConflict>();

        public List<string> Errors { get; set; } = new List<string>();
    }

    /// <summary>
    /// Một dòng của "fact table" sau khi merge — mọi form export đều là pivot trên bảng này
    /// (user chốt 2026-08-14C: *"cứ gộp thôi"*, Item chỉ là một chiều của pivot).
    /// </summary>
    public class BomFactRow
    {
        public string ProjectName { get; set; } = "";
        public string Item { get; set; } = "";
        public string ContainerKind { get; set; } = "";
        public string ContainerName { get; set; } = "";
        public int Multiplier { get; set; } = 1;

        public string VaultName { get; set; } = "";
        public string PartId { get; set; } = "";
        public string XClass { get; set; } = "";
        public string Description { get; set; } = "";
        public int OrderNo { get; set; }

        public int Qty { get; set; }
        public string Pos { get; set; } = "";

        /// <summary>File nguồn — để truy ngược khi số liệu đáng ngờ.</summary>
        public string SourceFile { get; set; } = "";
    }

    /// <summary>Hai file cùng khai báo một container — cần user quyết.</summary>
    public class BomMergeConflict
    {
        public string ContainerKind { get; set; } = "";
        public string ContainerName { get; set; } = "";

        public string FileA { get; set; } = "";
        public string FileB { get; set; } = "";
        public DateTime ModifiedA { get; set; }
        public DateTime ModifiedB { get; set; }
        public int LinesA { get; set; }
        public int LinesB { get; set; }

        /// <summary>File được giữ sau khi user quyết (mặc định: bản mới hơn).</summary>
        public string ResolvedFile { get; set; } = "";

        public override string ToString() =>
            $"{ContainerKind} '{ContainerName}': {FileA} ({LinesA} dòng) vs {FileB} ({LinesB} dòng)";
    }
}
