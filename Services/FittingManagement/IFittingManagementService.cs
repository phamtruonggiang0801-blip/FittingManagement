using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Autodesk.AutoCAD.EditorInput;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// Hợp đồng chính cho FittingManagement: import IDW, BOM harvest, balloon, block utilities,
    /// drawing collection và 2 thao tác library "thuộc tính chéo" (Insert + Pick virtual item).
    /// Library CRUD (catalog của Project Folder đang active) đã tách ra <see cref="IMasterLibraryService"/>.
    /// </summary>
    public interface IFittingManagementService
    {
        // --- Giai đoạn 1+2: IDW → Extract DWG/JSON → Split View → Create Blocks ---
        Task<ImportResult> ImportIdwFilesAsync(string[] idwPaths, string bomType, bool pullFromVault = false, IProgress<string> progress = null);

        // --- Giai đoạn 3.1: Library — operations chéo (Insert vào CAD, Pick từ CAD) ---
        // Đọc/ghi catalog đã chuyển sang IMasterLibraryService.
        void InsertBlockFromLibrary(string dwgPath, string blockName);

        /// <summary>
        /// Chèn nhiều block cùng lúc: load tất cả definitions, hỏi 1 điểm duy nhất,
        /// trải các block theo trục X với khoảng cách tự động theo extents từng block.
        /// </summary>
        void InsertMultipleBlocksFromLibrary(IList<CatalogItem> items);

        CatalogItem PickGeometricFeatureFromCad();

        /// <summary>Pick nhiều đối tượng CAD → MỖI block = 1 CatalogItem riêng. BlockName = tên block (File
        /// Name, chứa CAS); PartNumber = Part ID (attribute PART_NUMBER). Cây gom Sub Folder theo PartNumber.
        /// Dùng cho Add from CAD khi chọn ≥2 block. List rỗng nếu hủy/không có đối tượng hợp lệ.</summary>
        System.Collections.Generic.List<CatalogItem> PickFeaturesFromCad();

        /// <summary>
        /// Tra Vault theo mã CAS trong BlockName để điền sẵn Part Number / Title / Description /
        /// Revision / Designer cho fitting vừa pick từ CAD — user khỏi nhập tay.
        /// Lấy từ MODEL (.ipt/.iam) cùng tên trước, .idw chỉ là phương án cuối — Part Number/Mass là
        /// iProperty của model, .idw chỉ là bản vẽ nên property thường rỗng.
        /// CHỈ điền field đang trống (block đã có attribute thì dữ liệu trên block mới đúng).
        /// Vault không kết nối được hoặc không tìm thấy CAS → trả 0, user nhập tay như cũ.
        /// Trả về số item được điền thêm ít nhất 1 field.
        /// </summary>
        int EnrichItemsFromVault(System.Collections.Generic.IList<CatalogItem> items);

        /// <summary>
        /// Chèn "Fitting Table" — bảng lưới N hàng (mỗi hàng 1 fitting, gom theo PartNumber từ
        /// <paramref name="projectItems"/>) x cột (Views/Pos./Vault Name/Part ID/X.Class/Description/
        /// Weight/Designer). Cột "Views" gộp tất cả hình chiếu của fitting đó vào chung 1 ô, chèn ở tỉ
        /// lệ THẬT 1:1. <paramref name="tableTitle"/> hiện trên dòng Title phía trên bảng (thường là
        /// tên Category user đang chọn khi bấm Insert — xem FittingTableWindow); null/rỗng thì chỉ hiện
        /// "FITTING TABLE" trơn.
        /// Hỗ trợ UPDATE-IN-PLACE (CHỈ 1 CLICK): trước khi vẽ, hỏi user click chọn (tùy chọn) Title/1
        /// entity của Fitting Table cũ trong bản vẽ — nếu chọn đúng, xóa bảng cũ rồi vẽ bảng mới NGAY
        /// TẠI VỊ TRÍ CŨ (không hỏi lại điểm chèn), giữ nguyên ngày Created gốc, và tô ĐỎ những hàng có
        /// dữ liệu thay đổi so với lần trước; nếu bỏ qua (Enter), chèn bảng mới như bình thường (hỏi
        /// điểm chèn).
        /// Trả về đường dẫn file báo cáo chẩn đoán (.txt) để đánh giá chất lượng bảng vừa chèn mà
        /// không cần gửi ảnh chụp màn hình; trả về null nếu user hủy chọn điểm chèn.
        /// </summary>
        FittingTableInsertResult InsertFittingTable(IList<CatalogItem> projectItems, string tableTitle = null,
            Autodesk.AutoCAD.Geometry.Point3d? fixedInsertPoint = null);

        /// <summary>
        /// Chèn CỤM VIEW của MỘT fitting (bố cục fv/sv/tv) — KHÔNG vẽ bảng/lưới/text. Dùng khi
        /// Insert với vùng chọn là một phần danh sách (xem ghi chú đầy đủ tại nơi cài đặt).
        /// Trả về null nếu user huỷ chọn điểm chèn.
        /// </summary>
        FittingTableInsertResult InsertFittingCluster(List<CatalogItem> viewsOfOneFitting);

        // --- Giai đoạn 3.2: BOM Harvester & Ballooning ---
        List<BomHarvestRecord> HarvestStructureBom();
        List<BomHarvestRecord> HarvestInterfaceBom();

        /// <summary>Overload nhận sẵn selection đã chọn từ trước (xem ghi chú đầy đủ tại nơi cài
        /// đặt) — tránh bắt user pick 2 lần khi caller đã tự hỏi chọn 1 lần cho mục đích khác.</summary>
        List<BomHarvestRecord> HarvestStructureBom(PromptSelectionResult selection);

        /// <summary>Overload nhận sẵn selection — xem <see cref="HarvestStructureBom(PromptSelectionResult)"/>.</summary>
        List<BomHarvestRecord> HarvestInterfaceBom(PromptSelectionResult selection);
        void MassAutoBalloon();
        void InteractivePlaceBalloon();

        // --- Giai đoạn 3.3: Block Utilities ---
        void InteractiveBlockRenameClone();
        void SmartReplaceBlocks();
        void RedefineBlocksFromOpenDrawing();
        void ExtractEntitiesFromBlock();
        void ChangeBlockBasePoint();
        void AddEntitiesToBlock();

        // --- Giai đoạn 3.4: Drawing Collection ---
        Task<ImportResult> CollectDrawingsAsync(string[] dwgPaths, IProgress<string> progress = null);
        Task<ImportResult> CollectIdwDrawingsAsync(string[] idwPaths, IProgress<string> progress = null);
    }
}
