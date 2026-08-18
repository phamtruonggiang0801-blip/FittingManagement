using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Newtonsoft.Json;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// Chèn "Fitting Table" — bảng lưới N hàng (1 hàng = 1 fitting) x cột (Views/Pos./Vault Name/
    /// Part ID/X.Class/Description/Weight/Designer) vẽ tay, có 1 dòng Title phía trên = tên Category
    /// user đang chọn lúc Insert (1 bản vẽ có thể chứa nhiều Fitting Table, mỗi bảng ứng với 1
    /// category khác nhau) + 1 dòng "Created" phía dưới đáy bảng.
    /// Views luôn chèn ở TỈ LỆ THẬT 1:1 (Block Scale luôn = 1 trong Properties palette — KHÔNG scale
    /// block để "vừa khít" ô như thiết kế cũ) — mỗi hàng cao thấp khác nhau tuỳ kích thước thật của
    /// fitting đó (rowHeight biến thiên, không cố định). Cỡ chữ ĐỒNG NHẤT cho cả bảng (1 textHeight
    /// chung, tính theo trung vị "median" kích thước view thật — "textBasis"). Độ rộng cột tính theo
    /// ĐỘ DÀI THẬT của dữ liệu từng cột (không phải hằng số ước lượng cố định) để luôn đủ chỗ chứa hết
    /// chữ. Vị trí từng view canh chính xác theo local extents của block (không giả định origin nằm ở
    /// góc nào) — tránh chồng lấn lên đường lưới.
    /// Layer riêng "Mechanical-FittingTable" cho text + lưới (không dùng chung layer
    /// "Mechanical-AM_9" — layer đó dành riêng cho nhãn tên block, xem FittingBlockUtility.AddNameLabelText).
    /// Hỗ trợ UPDATE-IN-PLACE CHỈ 1 CLICK: mỗi entity của 1 lần vẽ (kể cả Title + dòng Created) được
    /// gắn metadata (XData, RegApp "MCG_FITTING_TABLE") gồm Table ID + ngày Created GỐC + điểm chèn
    /// GỐC — user click chọn Title (hoặc bất kỳ entity nào) của bảng cũ để tool tự xóa đúng bảng đó
    /// VÀ vẽ lại NGAY TẠI VỊ TRÍ CŨ (không hỏi lại điểm chèn), giữ nguyên ngày Created, đồng thời tô
    /// ĐỎ những hàng có dữ liệu thay đổi so với snapshot lần trước (lưu qua Xrecord trong Extension
    /// Dictionary của header background).
    /// </summary>
    public partial class FittingManagementService
    {
        private const string FITTING_TABLE_LAYER = "Mechanical-FittingTable";
        private const short FITTING_TABLE_LAYER_COLOR = 3; // Green — phân biệt với hidden(6)/center(4)/label(7)

        /// <summary>Layer cho Title và Header — user chỉ định riêng, khác layer lưới/ô.</summary>
        private const string AM_LAYER = "Mechanical-AM_5";
        private const short AM_LAYER_COLOR = 7;

        #region Kích thước bảng — SỐ TUYỆT ĐỐI (mm), user chốt 2026-08-13R

        /// <summary>Chiều cao hàng dữ liệu — là mức TỐI THIỂU, hàng cao hơn khi view không vừa.</summary>
        private const double ROW_HEIGHT_MIN = 2000.0;

        /// <summary>
        /// Bề rộng mọi cột. Cột Views cũng lấy mức này làm TỐI THIỂU và nở thêm nếu cụm view rộng
        /// hơn — cột phải thẳng hàng qua mọi dòng nên không thể để cụm view tràn sang cột bên.
        /// </summary>
        private const double COL_WIDTH = 4000.0;

        private const double CELL_TEXT_HEIGHT = 250.0;
        private const double HEADER_ROW_HEIGHT = 500.0;
        private const double HEADER_TEXT_HEIGHT = 300.0;
        private const double TITLE_TEXT_HEIGHT = 1000.0;

        /// <summary>Khoảng hở giữa BOUNDARY của hai view kề nhau trong ô Views.</summary>
        private const double VIEW_GAP = 100.0;

        /// <summary>Lề trong của ô — dùng cho cả text lẫn cụm view.</summary>
        private const double CELL_PADDING = 100.0;

        /// <summary>
        /// Khoảng hở giữa hai bảng vẽ liên tiếp (Hull ↔ Panel) khi chèn trong CÙNG một lượt.
        /// Public vì lệnh <c>MCG_InsertFittingTable</c> là nơi xếp nhiều bảng cạnh nhau.
        /// </summary>
        public const double TABLE_GAP = 4000.0;

        /// <summary>Màu text trong ô dữ liệu (ACI 2 = vàng).</summary>
        private const short CELL_TEXT_COLOR = 2;

        #endregion

        // RegApp dùng để gắn XData (Table ID + Created + điểm chèn GỐC) lên MỌI entity của 1 Fitting
        // Table. Mục đích: khi user muốn UPDATE 1 bảng đã có sẵn (thêm/sửa fitting), tool cần xóa đúng
        // bảng cũ + biết vẽ lại ở đâu — nhận diện qua entity user CLICK CHỌN THỦ CÔNG (không tự động
        // quét/đoán cả bản vẽ — tránh xóa nhầm bảng khác nếu có nhiều Fitting Table).
        private const string FITTING_TABLE_XDATA_APP = "MCG_FITTING_TABLE";

        // Key Xrecord (Extension Dictionary của header background) lưu snapshot dữ liệu từng hàng —
        // dùng để so sánh phát hiện hàng nào thay đổi khi Update (tô đỏ).
        private const string ROW_SNAPSHOT_DICT_KEY = "MCG_FITTING_TABLE_ROWS";

        /// <summary>
        /// Chèn bảng lưới TẤT CẢ fitting trong <paramref name="projectItems"/> (gom theo PartNumber,
        /// mỗi group = 1 hàng). <paramref name="tableTitle"/> hiện trên dòng Title phía trên bảng.
        /// Trước khi vẽ, hỏi user chọn (tùy chọn) Title/1 entity của bảng CŨ để UPDATE — nếu chọn
        /// đúng, xóa toàn bộ bảng cũ đó rồi vẽ bảng mới NGAY TẠI VỊ TRÍ CŨ (không hỏi lại điểm chèn),
        /// giữ nguyên ngày Created gốc, tô đỏ hàng thay đổi; nếu Enter/bỏ qua, chèn bảng MỚI như bình
        /// thường (hỏi điểm chèn). Trả về <see cref="FittingTableInsertResult"/>: đường dẫn file báo cáo
        /// chẩn đoán (.txt — kích thước từng thành phần, overlap từng view với ranh giới ô/lưới, và mục
        /// "Size audit" truy nguyên view quá khổ), kèm danh sách view quá khổ + kích thước bảng để View
        /// hiển thị cảnh báo. Trả về null nếu user hủy chọn điểm chèn.
        /// </summary>
        /// <param name="fixedInsertPoint">
        /// Có giá trị ⇒ dùng LUÔN điểm này và **bỏ qua cả hai câu hỏi** (chọn bảng cũ để update,
        /// chọn điểm chèn). Dùng khi chèn nhiều bảng trong một lượt: user pick MỘT lần cho bảng
        /// đầu, các bảng sau tự xếp cạnh — bắt pick lại cho từng bảng là phiền vô ích.
        /// </param>
        /// <summary>
        /// Chèn CỤM VIEW của MỘT fitting theo đúng bố cục fv/sv/tv — KHÔNG vẽ bảng/lưới/text nào
        /// cả, chỉ đặt hình chiếu ra bản vẽ ở tỉ lệ thật 1:1.
        ///
        /// Dùng khi user Insert với vùng chọn là MỘT phần danh sách (không phải toàn bộ): trước
        /// đây luồng này vẫn vẽ ra một "bảng" chỉ có vài hàng — user chốt (2026-08-13) thấy vô lý,
        /// vì mục đích lúc đó thường chỉ là "đặt hình fitting này ra bản vẽ", không cần khung/cột
        /// gì cả. Bảng đầy đủ (có Title/Header/cột dữ liệu) CHỈ còn vẽ khi KHÔNG chọn dòng nào —
        /// tức là user đang muốn xuất toàn bộ danh sách như một tài liệu.
        ///
        /// Tái dùng NGUYÊN <see cref="ArrangeViews"/> — cùng một quy tắc bố cục với bảng, để cụm
        /// chèn rời và cụm trong ô Views của bảng luôn giống hệt nhau.
        /// </summary>
        public FittingTableInsertResult InsertFittingCluster(List<CatalogItem> viewsOfOneFitting)
        {
            var blockItems = viewsOfOneFitting?
                .Where(i => i != null && i.EntityType == "Block" && !string.IsNullOrEmpty(i.BlockName))
                .OrderBy(i => i.BlockName, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (blockItems == null || blockItems.Count == 0)
                throw new InvalidOperationException("No view block to insert for this fitting.");

            Debug.WriteLine($"{LOG_PREFIX} InsertFittingCluster ({blockItems.Count} view(s))...");

            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) throw new InvalidOperationException("Không có drawing nào đang mở.");
            Database db = doc.Database;
            Editor ed = doc.Editor;

            using (DocumentLock loc = doc.LockDocument())
            {
                var viewSizes = new Dictionary<CatalogItem, (ObjectId btrId, double minX, double minY, double width, double height)>();
                var missingViews = new List<string>();

                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    BlockTable bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    foreach (CatalogItem item in blockItems)
                    {
                        string effectivePath = ResolveBlockFilePath(item);
                        ObjectId btrId = FittingBlockUtility.ResolveOrLoadBlockDefinition(db, tr, bt, item.BlockName, effectivePath);
                        if (btrId.IsNull) { missingViews.Add(item.BlockName); continue; }

                        var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForWrite);
                        btr.Units = db.Insunits;
                        if (!TryComputeLocalExtents(tr, btr, out double minX, out double minY, out double maxX, out double maxY))
                            continue;
                        viewSizes[item] = (btrId, minX, minY, maxX - minX, maxY - minY);
                    }
                    tr.Commit();
                }

                if (viewSizes.Count == 0)
                {
                    throw new InvalidOperationException(
                        "No view could be loaded for this fitting.\n\n" +
                        $"Blocks not found: {string.Join(", ", missingViews.Distinct())}");
                }

                PromptPointOptions ppo = new PromptPointOptions(
                    $"\nSelect insertion point for this fitting ({viewSizes.Count} view(s)) (or press ESC to cancel): ");
                PromptPointResult ppr = ed.GetPoint(ppo);
                if (ppr.Status != PromptStatus.OK)
                {
                    Debug.WriteLine($"{LOG_PREFIX} InsertFittingCluster bị hủy.");
                    return null;
                }
                Point3d insertPoint = ppr.Value;

                ViewLayout layout = ArrangeViews(blockItems, viewSizes, VIEW_GAP);

                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    foreach (ViewPlacement p in layout.Placements)
                    {
                        FittingBlockUtility.InsertBlockReference(db, tr, p.BtrId,
                            new Point3d(insertPoint.X + p.InsertX, insertPoint.Y + p.InsertY, insertPoint.Z));
                    }

                    tr.Commit();
                }

                Debug.WriteLine($"{LOG_PREFIX} InsertFittingCluster THÀNH CÔNG — {layout.Placements.Count} view(s), " +
                                $"kích thước {layout.Width:F0}×{layout.Height:F0}.");

                return new FittingTableInsertResult
                {
                    TableWidth = layout.Width,
                    TableHeight = layout.Height,
                    InsertX = insertPoint.X,
                    InsertY = insertPoint.Y,
                    InsertPointX = insertPoint.X,
                    InsertPointY = insertPoint.Y,
                    InsertPointZ = insertPoint.Z
                };
            }
        }

        public FittingTableInsertResult InsertFittingTable(IList<CatalogItem> projectItems,
            string tableTitle = null, Point3d? fixedInsertPoint = null)
        {
            var blockItems = projectItems?
                .Where(i => i != null && i.EntityType == "Block" && !string.IsNullOrEmpty(i.BlockName) && !string.IsNullOrEmpty(i.PartNumber))
                .ToList();
            if (blockItems == null || blockItems.Count == 0)
                throw new InvalidOperationException("Không có fitting (Block-type) nào trong Active Project để tạo Fitting Table.");

            // Gom theo PartNumber -> mỗi group = 1 hàng; sort view trong group theo BlockName;
            // sort hàng theo ProjectPosNum (số) rồi PartNumber.
            var rows = blockItems
                .GroupBy(i => i.PartNumber, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderBy(i => i.BlockName, StringComparer.OrdinalIgnoreCase).ToList())
                .OrderBy(g => ParsePosForSort(g[0].ProjectPosNum))
                .ThenBy(g => g[0].PartNumber, StringComparer.OrdinalIgnoreCase)
                .ToList();

            Debug.WriteLine($"{LOG_PREFIX} InsertFittingTable ({rows.Count} fitting(s), {blockItems.Count} view(s))...");

            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) throw new InvalidOperationException("Không có drawing nào đang mở.");
            Database db = doc.Database;
            Editor ed = doc.Editor;

            using (DocumentLock loc = doc.LockDocument())
            {
                // Phase 1: load definitions + tính local extents (width/height/minX/minY) từng view.
                // minX/minY (theo hệ toạ độ CỦA BLOCK, chưa transform) cần để canh CHÍNH XÁC vị trí
                // chèn — không giả định origin của block nằm ở góc nào của hình học.
                var viewSizes = new Dictionary<CatalogItem, (ObjectId btrId, double minX, double minY, double width, double height)>();
                var missingViews = new List<string>();

                // Nạp block definition từ file .dwg = db.Insert(...) → AutoCAD clone CẢ symbol table của
                // file nguồn, kéo theo mọi block lồng. Block nào drawing đã có sẵn thì in ra
                // "Duplicate definition of block ... ignored", mỗi file lặp lại cùng bộ đó.
                // (Đã thử NOMUTT=1 để tắt tiếng — KHÔNG ăn thua, nhóm thông báo này không đi qua NOMUTT.
                //  Hướng xử lý thật nằm ở ResolveOrLoadBlockDefinition: purge block rác trong side database
                //  TRƯỚC khi Insert, để không có gì thừa để mà trùng.)
                var swLoad = Stopwatch.StartNew();
                int loadedFromFile = 0;

                {
                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        try
                        {
                            BlockTable bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                            foreach (var row in rows)
                            {
                                foreach (var item in row)
                                {
                                    bool alreadyInDrawing = !string.IsNullOrEmpty(item.BlockName) && bt.Has(item.BlockName);

                                    // Catalog cũ (Add from CAD hàng loạt) không lưu FilePath → thử tiếp theo
                                    // QUY ƯỚC <Project Folder>\<BlockName>.dwg trước khi coi là hỏng.
                                    string effectivePath = ResolveBlockFilePath(item);
                                    ObjectId btrId = FittingBlockUtility.ResolveOrLoadBlockDefinition(db, tr, bt, item.BlockName, effectivePath);
                                    if (btrId.IsNull)
                                    {
                                        Debug.WriteLine($"{LOG_PREFIX} FittingTable skip (không load được): {item.BlockName}");
                                        missingViews.Add(item.BlockName);
                                        continue;
                                    }
                                    if (!alreadyInDrawing) loadedFromFile++;

                                    BlockTableRecord btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForWrite);
                                    btr.Units = db.Insunits;
                                    if (!TryComputeLocalExtents(tr, btr, out double minX, out double minY, out double maxX, out double maxY))
                                        continue;
                                    viewSizes[item] = (btrId, minX, minY, maxX - minX, maxY - minY);
                                }
                            }
                            tr.Commit();
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"{LOG_PREFIX} Transaction ABORT (FittingTable Phase1): {ex.Message}");
                            throw;
                        }
                    }
                }

                swLoad.Stop();
                FileLogger.Log(LOG_PREFIX,
                    $"FITTING TABLE phase 1: {viewSizes.Count} view sẵn sàng, {loadedFromFile} view phải nạp từ file .dwg, " +
                    $"{missingViews.Count} view không load được — {swLoad.ElapsedMilliseconds} ms.");

                if (viewSizes.Count == 0)
                {
                    // Báo ĐÍCH DANH block hỏng + cách sửa. Nguyên nhân phổ biến nhất: fitting được thêm
                    // bằng "Add from CAD" hàng loạt — chỉ ghi metadata, chưa hề export .dwg, nên khi chèn
                    // bảng ở bản vẽ KHÁC (không có sẵn block definition) thì không load được gì.
                    string names = string.Join(", ", missingViews.Where(n => !string.IsNullOrEmpty(n)).Distinct().Take(10));
                    throw new InvalidOperationException(
                        "No view could be loaded for the Fitting Table.\n\n" +
                        $"Blocks not found: {(string.IsNullOrEmpty(names) ? "(unknown)" : names)}" +
                        (missingViews.Distinct().Count() > 10 ? $" ...(+{missingViews.Distinct().Count() - 10})" : "") +
                        "\n\nCause: these fittings have no .dwg file in the Project Folder, and the blocks " +
                        "are not present in the currently open drawing either.\n\n" +
                        "Fix: open the drawing that CONTAINS those blocks → select them in the Fitting Table → " +
                        "click \"Push Update\" to export the .dwg files into the Project Folder, then insert the table again.");
                }

                // Update-in-place: TỰ ĐỘNG tìm bảng cũ CÙNG TIÊU ĐỀ (tableTitle) đã có sẵn trên bản
                // vẽ, không còn bắt user click chọn nữa.
                //
                // Trước đây bước "chọn bảng cũ" chỉ hỏi khi fixedInsertPoint null — tức CHỈ hoạt
                // động cho bảng ĐẦU TIÊN trong chuỗi (Hull). Các bảng sau (Panel, đã có
                // fixedInsertPoint từ chuỗi chèn nối tiếp) bỏ qua bước này HOÀN TOÀN ⇒ bảng Panel cũ
                // không bao giờ bị xóa, mỗi lần Insert-cả-hai lại vẽ THÊM một bảng Panel mới đè cạnh
                // bảng cũ (bug đã báo: xóa 1 row trong catalog rồi Insert lại — row đó "không mất" vì
                // đó là bảng CŨ chưa từng bị xóa, không phải bảng vừa vẽ). Đồng thời user không insert
                // riêng được từng bảng — vì bảng Panel-riêng cũng chỉ chạy được ở "vị trí bảng đầu
                // tiên" (fixedInsertPoint null) nên mỗi lần Insert-Panel-riêng lại ra bảng mới chồng
                // lên, không update bảng Panel đã có.
                //
                // Tự dò theo Title khớp CẢ HAI trường hợp trên, không phụ thuộc thứ tự/vị trí trong
                // chuỗi chèn — mỗi batch tự tìm ĐÚNG bảng của riêng mình.
                string oldTableGuid = null;
                string oldCreatedIso = null;
                Point3d? oldInsertPoint = null;
                try
                {
                    using (var trFind = db.TransactionManager.StartTransaction())
                    {
                        FittingTableData found = FittingTableStore.ReadAll(trFind, db)
                            .FirstOrDefault(t => string.Equals(t.Title, tableTitle, StringComparison.OrdinalIgnoreCase));
                        if (found != null)
                        {
                            oldTableGuid = found.TableGuid;
                            oldCreatedIso = found.CreatedIso;
                            oldInsertPoint = FindTableInsertPoint(trFind, db, found.TableGuid);
                            Debug.WriteLine($"{LOG_PREFIX} Tự động tìm thấy bảng cũ '{tableTitle}' (Table ID={oldTableGuid}) để update in-place.");
                        }
                        trFind.Commit();
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"{LOG_PREFIX} LỖI tự dò bảng cũ theo tiêu đề (bỏ qua, coi như bảng mới): {ex.Message}");
                }

                // Không tự tìm được — thường vì bảng vẽ bằng bản cũ chưa có Xrecord tiêu đề (trước khi
                // có FittingTableStore). Chỉ hỏi CLICK CHỌN khi đây KHÔNG phải bảng nằm giữa chuỗi
                // chèn nối tiếp (fixedInsertPoint null) — hỏi giữa chuỗi vô nghĩa vì user đâu còn cơ
                // hội tương tác nữa (điểm chèn đã được tính sẵn).
                if (oldTableGuid == null && !fixedInsertPoint.HasValue)
                {
                    PromptEntityOptions peo = new PromptEntityOptions(
                        "\nSelect the Fitting Table's Title to update it in place (or press ENTER to insert a new table): ");
                    peo.AllowNone = true;
                    PromptEntityResult per = ed.GetEntity(peo);
                    if (per.Status == PromptStatus.Cancel)
                    {
                        Debug.WriteLine($"{LOG_PREFIX} InsertFittingTable bị hủy (ở bước chọn bảng cũ để update).");
                        return null;
                    }
                    if (per.Status == PromptStatus.OK)
                    {
                        using (var trPeek = db.TransactionManager.StartTransaction())
                        {
                            if (trPeek.GetObject(per.ObjectId, OpenMode.ForRead) is Entity pickedEnt)
                            {
                                var meta = TryGetTableMetadata(pickedEnt);
                                oldTableGuid = meta.guid;
                                oldCreatedIso = meta.createdIso;
                                oldInsertPoint = meta.point;
                            }
                            trPeek.Commit();
                        }
                        if (oldTableGuid == null)
                            ed.WriteMessage("\nSelected entity does not belong to a Fitting Table — inserting a new table instead.");
                        else
                            Debug.WriteLine($"{LOG_PREFIX} Sẽ update bảng cũ (Table ID={oldTableGuid}).");
                    }
                }

                // 1-CLICK UPDATE: nếu đã xác định được bảng cũ VÀ nó có lưu điểm chèn gốc, dùng LUÔN vị
                // trí đó — KHÔNG hỏi lại điểm chèn mới. Chỉ hỏi điểm chèn khi chèn bảng MỚI hoàn toàn
                // (hoặc bảng cũ tạo trước khi có tính năng lưu điểm chèn, thiếu dữ liệu này).
                Point3d insertPoint;
                if (fixedInsertPoint.HasValue)
                {
                    insertPoint = fixedInsertPoint.Value;
                    Debug.WriteLine($"{LOG_PREFIX} Dùng điểm chèn đã chỉ định ({insertPoint.X:F2}, {insertPoint.Y:F2}) — không hỏi.");
                }
                else if (oldTableGuid != null && oldInsertPoint.HasValue)
                {
                    insertPoint = oldInsertPoint.Value;
                    Debug.WriteLine($"{LOG_PREFIX} Update-in-place: dùng lại điểm chèn gốc ({insertPoint.X:F2}, {insertPoint.Y:F2}) — không hỏi lại.");
                }
                else
                {
                    PromptPointOptions ppo = new PromptPointOptions(
                        $"\nSelect insertion point for Fitting Table ({rows.Count} fitting(s)) (or press ESC to cancel): ");
                    PromptPointResult ppr = ed.GetPoint(ppo);
                    if (ppr.Status != PromptStatus.OK)
                    {
                        Debug.WriteLine($"{LOG_PREFIX} InsertFittingTable bị hủy.");
                        return null;
                    }
                    insertPoint = ppr.Value;
                }

                // ==== Views luôn chèn ở TỈ LỆ THẬT 1:1 (không scale block) — theo yêu cầu user, Scale
                // trong Properties palette phải luôn = 1. Text/cột vẫn tính TỈ LỆ theo kích thước view
                // thật (median height, "textBasis") để chữ không quá bé/to so với hình chiếu thật —
                // KHÔNG dùng hằng số mm cố định — nhưng textBasis chỉ dùng để tính cỡ CHỮ, không còn
                // dùng để ép rowHeight/scale block như trước (bug đã báo — block bị scale ngoài ý muốn). ====
                // ==== KÍCH THƯỚC CỐ ĐỊNH (mm) — user chốt 2026-08-13R ====
                // Trước đây mọi kích thước suy ra từ refHeight = trung vị chiều cao view. Cách đó làm
                // bảng "co giãn" theo lô fitting: lô toàn hàng nhỏ thì chữ tí xíu, lô có 1 fitting dài
                // 2300mm thì chữ to đùng. Nay dùng số tuyệt đối nên bảng luôn giống nhau giữa các lần.
                double refHeight = ROW_HEIGHT_MIN;      // vẫn cần cho báo cáo chẩn đoán bên dưới
                double textHeight = CELL_TEXT_HEIGHT;
                double headerTextHeight = HEADER_TEXT_HEIGHT;
                double headerHeight = HEADER_ROW_HEIGHT;
                double cellPad = CELL_PADDING;
                double charW = textHeight * 0.65;       // xấp xỉ độ rộng 1 ký tự MText font Standard
                double viewGap = VIEW_GAP;              // khoảng hở GIỮA BOUNDARY của 2 view kề nhau
                double titleTextHeight = TITLE_TEXT_HEIGHT;
                double titlePad = cellPad * 2;
                double titleHeight = titleTextHeight + titlePad * 2;
                double createdTextHeight = textHeight * 0.85; // dòng "Created" cuối bảng — nhỏ, không cần nổi bật
                double createdPad = cellPad * 0.6;

                // rowHeights[r]: chiều cao THẬT của hàng r = chiều cao view lớn nhất (kích thước gốc,
                // KHÔNG scale) + padding — mỗi hàng cao thấp khác nhau tuỳ kích thước fitting thật.
                // Bố trí view TRƯỚC, rồi mới lấy kích thước cụm làm chiều cao hàng / bề rộng cột —
                // ngược lại (dựng ô trước rồi nhồi view vào) là cách cũ, dẫn tới view tràn ô.
                var layoutByRow = new ViewLayout[rows.Count];
                var rowHeights = new double[rows.Count];
                double viewsColWidth = COL_WIDTH;

                for (int r = 0; r < rows.Count; r++)
                {
                    layoutByRow[r] = ArrangeViews(rows[r], viewSizes, viewGap);

                    rowHeights[r] = Math.Max(ROW_HEIGHT_MIN, layoutByRow[r].Height + cellPad * 2);
                    viewsColWidth = Math.Max(viewsColWidth, layoutByRow[r].Width + cellPad * 2);
                }

                // Header dùng chữ HOA — độ rộng cột phải đủ cho CHÍNH header đó (biên an toàn 30%) LẪN
                // độ dài THẬT của dữ liệu trong cột đó (biên an toàn 15%, xem ColWidthFor) — không còn
                // dùng hằng số ước lượng cố định (bug đã báo: cột không đủ rộng chứa hết chữ thật, chữ
                // Views là CỘT ĐẦU TIÊN (theo yêu cầu user); Vault name=BlockName, Part ID=PartNumber,
                // X.Class=Title (khớp đúng ý nghĩa "XClass" đang dùng trong BOM harvest — mainCatItem.Title).
                string[] headersUpper = { "VIEWS", "POS.", "VAULT NAME", "PART ID", "X.CLASS", "DESCRIPTION", "WEIGHT", "DESIGNER" };

                // Mọi cột chữ đều 4000mm cố định (user chốt). Không còn tự co theo độ dài nội dung —
                // MText đã có Width nên chữ dài tự wrap trong ô, không tràn ra lưới.
                double[] colWidths =
                {
                    viewsColWidth,
                    COL_WIDTH, COL_WIDTH, COL_WIDTH, COL_WIDTH, COL_WIDTH, COL_WIDTH, COL_WIDTH
                };
                double tableWidth = colWidths.Sum();

                using (var tr = db.TransactionManager.StartTransaction())
                {
                    try
                    {
                        FittingBlockUtility.CheckAndCreateLayer(db, tr, FITTING_TABLE_LAYER, FITTING_TABLE_LAYER_COLOR);
                        // Layer riêng cho Title/Header — tạo nếu bản vẽ chưa có, nếu không MText sẽ
                        // rơi về layer 0 và user không lọc/tắt được theo layer như mong muốn.
                        FittingBlockUtility.CheckAndCreateLayer(db, tr, AM_LAYER, AM_LAYER_COLOR);
                        EnsureRegApp(db, tr, FITTING_TABLE_XDATA_APP);
                        BlockTableRecord ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);

                        // Update-in-place: nếu user đã chọn 1 entity thuộc bảng cũ ở bước trên, ĐỌC
                        // snapshot dữ liệu từng hàng của bảng cũ (nếu có) TRƯỚC khi xóa — dùng để so
                        // sánh phát hiện hàng thay đổi (tô đỏ) — rồi xóa TOÀN BỘ entity mang cùng Table
                        // ID đó. Cùng transaction với thao tác vẽ nên nếu có lỗi giữa chừng, bảng cũ
                        // KHÔNG bị mất (rollback cả 2).
                        Dictionary<string, string> oldSnapshot = null;
                        int erasedOldCount = 0;
                        if (oldTableGuid != null)
                        {
                            oldSnapshot = TryReadOldSnapshot(tr, ms, oldTableGuid);
                            erasedOldCount = EraseEntitiesByTableGuid(tr, ms, oldTableGuid);
                            Debug.WriteLine($"{LOG_PREFIX} Đã xóa {erasedOldCount} entity của Fitting Table cũ (Table ID={oldTableGuid}) trước khi vẽ bảng mới. Snapshot cũ: {(oldSnapshot == null ? "không có" : $"{oldSnapshot.Count} hàng")}.");
                        }

                        string tableGuid = Guid.NewGuid().ToString();
                        string createdDateIso = oldCreatedIso ?? DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
                        var allTableEntityIds = new List<ObjectId>();

                        double left = insertPoint.X;
                        double tableTop = insertPoint.Y;
                        double top = tableTop - titleHeight; // header row dịch xuống, nhường chỗ cho Title
                        double z = insertPoint.Z;

                        // Table Title — tên Category user đang chọn lúc Insert (vì 1 bản vẽ có thể
                        // chứa NHIỀU Fitting Table, mỗi bảng ứng với 1 category khác nhau). Chữ trắng
                        // (theo yêu cầu user — không thêm nền).
                        // tableTitle đã là tên đầy đủ cần hiện ("FITTING IN HULL"…) — không ghép thêm tiền tố
                        // "FITTING TABLE — " nữa, tiêu đề chỉ cần nói bảng này là bảng gì.
                        string titleText = string.IsNullOrWhiteSpace(tableTitle) ? "FITTING TABLE" : tableTitle.Trim().ToUpperInvariant();
                        allTableEntityIds.Add(AddHeaderText(tr, ms, titleText, left, top, tableWidth, titleHeight, titleTextHeight, z,
                            color: Color.FromRgb(255, 255, 255)));

                        // Header row — nền tô xám nhạt (Solid) để "highlight" thật sự thay vì dựa vào
                        // mã định dạng MText \b1; (KHÔNG hợp lệ khi đứng một mình, gây hiển thị lỗi
                        // "1;**" trước mỗi header — bug đã báo). Chữ HOA + to hơn + canh giữa ô.
                        Solid headerBg = new Solid(
                            new Point3d(left, top - headerHeight, z),               // p1: bottom-left
                            new Point3d(left + tableWidth, top - headerHeight, z),  // p2: bottom-right
                            new Point3d(left, top, z),                             // p3: top-left
                            new Point3d(left + tableWidth, top, z));               // p4: top-right
                        headerBg.Color = Color.FromColorIndex(ColorMethod.ByAci, 9); // ACI 9 — xám nhạt chuẩn
                        headerBg.Layer = FITTING_TABLE_LAYER;
                        ms.AppendEntity(headerBg);
                        tr.AddNewlyCreatedDBObject(headerBg, true);
                        allTableEntityIds.Add(headerBg.ObjectId);

                        double curX = left;
                        foreach (int c in Enumerable.Range(0, headersUpper.Length))
                        {
                            allTableEntityIds.Add(AddHeaderText(tr, ms, headersUpper[c], curX, top - headerHeight, colWidths[c], headerHeight, headerTextHeight, z));
                            curX += colWidths[c];
                        }

                        double rowTop = top - headerHeight;

                        // Ghi lại: ranh giới ô Views thật (dùng cho báo cáo chẩn đoán) + view vừa chèn từng hàng
                        var cellBoundsByRow = new (double left, double right, double top, double bottom)[rows.Count];
                        var createdViewsByRow = new List<(string blockName, ObjectId id)>[rows.Count];
                        var newSnapshot = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        var changedPartNumbers = new List<string>();

                        for (int r = 0; r < rows.Count; r++)
                        {
                            CatalogItem rep = rows[r][0];
                            double rowBottom = rowTop - rowHeights[r];
                            curX = left;

                            // So sánh với snapshot bảng cũ (nếu có) — vẫn GHI LẠI hàng nào vừa đổi
                            // cho báo cáo chẩn đoán (.txt), nhưng KHÔNG còn tô đỏ trên bản vẽ nữa
                            // (user chốt): việc theo dõi "cái gì vừa đổi" là việc của PALETTE
                            // (LastHighlight/PositionHighlight); bảng CAD chỉ là KẾT QUẢ của lần
                            // Insert, không tự làm luôn vai trò diff hiển thị.
                            string rowValue = BuildRowSnapshotValue(rep, rows[r]);
                            newSnapshot[rep.PartNumber] = rowValue;
                            bool isChanged = oldSnapshot != null &&
                                (!oldSnapshot.TryGetValue(rep.PartNumber, out string oldValue) || oldValue != rowValue);
                            if (isChanged) changedPartNumbers.Add(rep.PartNumber);
                            Color rowColor = null;

                            // Ô "Views" — CỘT ĐẦU TIÊN theo yêu cầu user. Canh CHÍNH XÁC theo local extents
                            // từng view (minX/minY), không phải đoán origin nằm ở góc nào — tránh chồng lấn
                            // lên đường lưới (bug đã báo).
                            double cellLeft = curX, cellRight = curX + colWidths[0], cellTop = rowTop, cellBottom = rowBottom;
                            cellBoundsByRow[r] = (cellLeft, cellRight, cellTop, cellBottom);
                            createdViewsByRow[r] = new List<(string, ObjectId)>();

                            // Chèn view ở TỈ LỆ THẬT 1:1 (không truyền scale — InsertBlockReference mặc
                            // định scale=1.0) — theo yêu cầu user, Scale trong Properties palette phải
                            // luôn = 1.
                            //
                            // Vị trí đã tính sẵn ở ArrangeViews theo toạ độ TƯƠNG ĐỐI so với góc
                            // TRÊN-TRÁI của cụm; ở đây chỉ dời cụm vào đúng góc trên-trái của ô.
                            // CĂN GIỮA cụm view trong ô (user chốt): tâm bounding box của cụm trùng
                            // tâm ô. Trước đây dán vào góc trên-trái nên hình lệch hẳn so với text
                            // vốn nằm giữa ô.
                            ViewLayout layout = layoutByRow[r];
                            double originX = cellLeft + (colWidths[0] - layout.Width) / 2.0;
                            double originY = cellTop - (rowHeights[r] - layout.Height) / 2.0;

                            // Khoá hàng dùng cho thẻ ô — trùng khoá gom hàng của bảng.
                            string rowKey = rep.PartNumber ?? "";
                            string rowGuid = rep.FittingGuid ?? "";

                            foreach (ViewPlacement p in layout.Placements)
                            {
                                ObjectId brId = FittingBlockUtility.InsertBlockReference(
                                    db, tr, p.BtrId, new Point3d(originX + p.InsertX, originY + p.InsertY, z));
                                createdViewsByRow[r].Add((p.BlockName, brId));
                                allTableEntityIds.Add(brId);

                                // Cả view block cũng mang thẻ — chọn hình trong bảng cũng phải
                                // truy ra được nó thuộc fitting nào.
                                FittingTableCellStore.Tag(tr, brId, new FittingTableCellTag
                                {
                                    TableGuid = tableGuid,
                                    TableTitle = tableTitle,
                                    PartNumber = rowKey,
                                    FittingGuid = rowGuid,
                                    BlockGuid = p.BlockGuid ?? "",
                                    Field = "Views",
                                    Value = p.BlockName ?? ""
                                });
                            }
                            curX += colWidths[0];

                            // Gom việc vẽ ô + gắn thẻ + dời con trỏ cột vào một chỗ. Trước đây ba
                            // việc này rải ra 14 dòng lặp lại, rất dễ sót một bước khi thêm cột.
                            void Cell(string field, string value, int col)
                            {
                                ObjectId cellId = AddCellText(tr, ms, value, curX, rowBottom,
                                    colWidths[col], rowHeights[r], textHeight, z, rowColor);

                                FittingTableCellStore.Tag(tr, cellId, new FittingTableCellTag
                                {
                                    TableGuid = tableGuid,
                                    TableTitle = tableTitle,
                                    PartNumber = rowKey,
                                    FittingGuid = rowGuid,
                                    Field = field,
                                    Value = value ?? ""
                                });

                                allTableEntityIds.Add(cellId);
                                curX += colWidths[col];
                            }

                            Cell("Pos", rep.ProjectPosNum ?? "", 1);
                            Cell("Vault Name", rep.BlockName ?? "", 2);
                            Cell("Part ID", rep.PartNumber ?? "", 3);
                            Cell("X.Class", rep.Title ?? "", 4);
                            Cell("Description", rep.Description ?? "", 5);
                            Cell("Weight", (rep.Mass ?? "0") + " kg", 6);
                            Cell("Designer", rep.Designer ?? "", 7);

                            rowTop = rowBottom;
                        }

                        double bottom = rowTop;
                        allTableEntityIds.AddRange(DrawScheduleGrid(tr, ms, left, top, bottom, colWidths, headerHeight, rowHeights, z));

                        // Dòng "Created" — cuối bảng, nhỏ + xám, giữ nguyên ngày tạo GỐC qua các lần Update.
                        DateTime createdDisplay = DateTime.TryParse(createdDateIso, CultureInfo.InvariantCulture,
                            DateTimeStyles.RoundtripKind, out DateTime parsedCreated) ? parsedCreated : DateTime.Now;
                        string createdLabel = $"Created: {createdDisplay:yyyy-MM-dd HH:mm}";
                        // Dòng "Created" nằm NGOÀI bảng, ngay dưới đáy — dựng một ô ảo cao bằng
                        // chính dòng chữ. Canh TRÁI (user chốt) — không giữa băng như trước.
                        double createdBandH = createdTextHeight + createdPad * 2;
                        allTableEntityIds.Add(AddCellText(tr, ms, createdLabel,
                            left, bottom - createdBandH, tableWidth, createdBandH, createdTextHeight, z,
                            Color.FromColorIndex(ColorMethod.ByAci, 8), // ACI 8 — xám đậm, không nổi bật
                            AttachmentPoint.MiddleLeft));

                        // Gắn metadata (Table ID + Created GỐC + điểm chèn GỐC) lên MỌI entity vừa vẽ —
                        // dùng để nhận diện + xóa đúng bảng này VÀ vẽ lại đúng vị trí khi user Update ở
                        // lần chạy sau (xem bước chọn entity bảng cũ phía trên — chỉ 1 click).
                        foreach (ObjectId id in allTableEntityIds)
                        {
                            if (tr.GetObject(id, OpenMode.ForWrite) is Entity taggedEnt)
                                TagTableMetadata(taggedEnt, tableGuid, createdDateIso, insertPoint);
                        }

                        // Lưu snapshot dữ liệu từng hàng (Xrecord trong Extension Dictionary của
                        // headerBg) — dùng để so sánh tô đỏ ở lần Update TIẾP THEO.
                        SaveRowSnapshot(tr, headerBg, newSnapshot);

                        // Lưu NGUYÊN nội dung bảng (Xrecord riêng) — để Scan sau này so được bảng
                        // trên giấy với catalog, và palette đồng bộ lại được khi dữ liệu đổi.
                        // Khác snapshot ở trên: snapshot chỉ là chuỗi băm để tô đỏ hàng thay đổi,
                        // còn đây là dữ liệu đầy đủ từng ô.
                        FittingTableStore.Save(tr, headerBg, BuildTableData(tableGuid, tableTitle, createdDateIso, rows));

                        // Báo cáo chẩn đoán — đọc lại GeometricExtents THẬT của từng view vừa chèn (còn
                        // trong transaction, trước commit) để kiểm tra có tràn ra khỏi ô/lưới không.
                        var removedPartNumbers = oldSnapshot != null
                            ? oldSnapshot.Keys.Except(newSnapshot.Keys, StringComparer.OrdinalIgnoreCase).ToList()
                            : new List<string>();
                        var insertResult = BuildDiagnosticReport(
                            tr, insertPoint, refHeight, rowHeights, headerHeight, textHeight, headerTextHeight, cellPad,
                            colWidths, tableWidth, left, top, bottom, rows, cellBoundsByRow, createdViewsByRow,
                            tableGuid, oldTableGuid, erasedOldCount, tableTitle, createdDisplay, changedPartNumbers, removedPartNumbers);

                        tr.Commit();
                        Debug.WriteLine($"{LOG_PREFIX} InsertFittingTable THÀNH CÔNG ({rows.Count} fitting(s)). Report: {insertResult.ReportPath}");
                        return insertResult;
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"{LOG_PREFIX} Transaction ABORT (InsertFittingTable): {ex.Message}");
                        throw;
                    }
                }
            }
        }

        private static double Clamp(double v, double min, double max) => Math.Max(min, Math.Min(max, v));

        private static int ParsePosForSort(string pos) => int.TryParse(pos, out int n) ? n : int.MaxValue;

        /// <summary>Tính extents CỤC BỘ (chưa transform, theo hệ toạ độ riêng của block) của toàn bộ
        /// entity hình học (bỏ qua AttributeDefinition) trong 1 BlockTableRecord.</summary>
        /// <summary>
        /// Soi view nào có kích thước BẤT THƯỜNG so với phần còn lại, và truy vào trong block để chỉ ra
        /// entity nào làm extents phình.
        /// Vì sao cần: layout đặt view ở tỉ lệ THẬT 1:1 (quyết định thiết kế), nên chiều cao hàng = chiều
        /// cao view thật và độ rộng cột Views = tổng bề ngang view của hàng rộng nhất. Chỉ cần MỘT block
        /// có extents khổng lồ (thường do một nét vẽ lạc nằm xa gốc trong định nghĩa block, không phải do
        /// fitting to thật) là cả bảng phình lên hàng trăm mét và mọi hàng bình thường bị ép nhỏ tới mức
        /// không nhìn thấy gì. Ngưỡng: cao/rộng &gt; <c>OUTLIER_FACTOR</c> lần trung vị chiều cao view.
        /// Trả về số view bị đánh dấu bất thường.
        /// </summary>
        private static int AppendSizeAudit(Transaction tr, StringBuilder sb,
                                           List<(string name, double w, double h, ObjectId refId)> viewMetrics,
                                           double refHeight, double[] rowHeights, double tableWidth, double tableHeight,
                                           List<string> oversizedNames)
        {
            // HAI mức, không dùng chung 1 ngưỡng — thực tế cho thấy 2 loại hoàn toàn khác nhau:
            //   - "lớn nhưng hợp lý": fitting cao thật (thanh dài 2-4 m, hàng trăm entity đều đặn).
            //     Chỉ ghi vào report, KHÔNG cảnh báo — báo lên chỉ gây nhiễu.
            //   - "bất thường": vượt ABSURD_LIMIT — không fitting nào trong 1 detail view to cỡ đó, chắc
            //     chắn là lỗi block (hình lạc, block lồng phình, hoặc reference bị scale). Đây mới là thứ
            //     kéo bảng phình hàng trăm mét và cần user xử lý.
            const double OUTLIER_FACTOR = 5.0;
            const double ABSURD_LIMIT = 20000.0;   // mm
            const int TOP_ENTITIES = 5;

            sb.AppendLine("=== Size audit (truy nguyên bảng méo) ===");
            if (viewMetrics.Count == 0)
            {
                sb.AppendLine("Không có view nào để soi.");
                sb.AppendLine();
                return 0;
            }

            double limit = Math.Max(refHeight, 1) * OUTLIER_FACTOR;
            sb.AppendLine($"Median view height: {refHeight:F1} mm → ngưỡng bất thường: > {limit:F1} mm (x{OUTLIER_FACTOR})");
            sb.AppendLine($"Kích thước bảng: {tableWidth:F0} x {tableHeight:F0} mm" +
                          (tableWidth > 100000 || tableHeight > 100000 ? "   ⚠ BẢNG PHÌNH BẤT THƯỜNG (>100 m)" : ""));

            var broken = viewMetrics.Where(v => v.h > ABSURD_LIMIT || v.w > ABSURD_LIMIT)
                                    .OrderByDescending(v => Math.Max(v.w, v.h)).ToList();
            var large = viewMetrics.Where(v => (v.h > limit || v.w > limit) && !broken.Contains(v))
                                   .OrderByDescending(v => Math.Max(v.w, v.h)).ToList();

            if (large.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine($"— {large.Count} view lớn hơn median nhưng vẫn HỢP LÝ (< {ABSURD_LIMIT:F0} mm) — fitting cao thật, KHÔNG cảnh báo:");
                foreach (var v in large)
                    sb.AppendLine($"  · '{v.name}': {v.w:F0} x {v.h:F0} mm");
            }

            if (broken.Count == 0)
            {
                sb.AppendLine();
                sb.AppendLine($"Không có view nào vượt {ABSURD_LIMIT:F0} mm — bảng méo (nếu có) KHÔNG do block hỏng.");
                sb.AppendLine();
                return 0;
            }

            sb.AppendLine();
            sb.AppendLine($"⚠ {broken.Count}/{viewMetrics.Count} view BẤT THƯỜNG (> {ABSURD_LIMIT:F0} mm) — đây là nguyên nhân làm bảng méo:");
            foreach (var v in broken)
            {
                sb.AppendLine($"  • '{v.name}': {v.w:F0} x {v.h:F0} mm  (gấp ~{Math.Max(v.w, v.h) / Math.Max(refHeight, 1):F0} lần median)");
                oversizedNames?.Add($"{v.name}  ({v.w:F0} x {v.h:F0} mm)");
                AppendLargestEntitiesInBlock(tr, sb, v.refId, TOP_ENTITIES);
            }
            sb.AppendLine();
            sb.AppendLine("Cách đọc dòng 'Reference:' và danh sách entity:");
            sb.AppendLine("  - scale != 1        → reference bị scale khi chèn (không phải lỗi hình học trong block).");
            sb.AppendLine("  - định nghĩa NHỎ mà view TO → cũng là chuyện scale/dynamic block, không phải nét vẽ lạc.");
            sb.AppendLine("  - entity lớn nhất nằm XA phần còn lại (toạ độ hàng chục nghìn mm) → nét vẽ lạc: xoá trong");
            sb.AppendLine("    Block Editor rồi Push Update.");
            sb.AppendLine("  - entity lớn nhất là BlockReference (xem nested=...) → lỗi nằm ở block LỒNG bên trong.");
            sb.AppendLine();
            return broken.Count;
        }

        /// <summary>
        /// Liệt kê <paramref name="topN"/> entity có bbox lớn nhất bên trong định nghĩa block của 1
        /// BlockReference — để phân biệt "block to thật" với "một nét vẽ lạc nằm xa gốc".
        /// </summary>
        private static void AppendLargestEntitiesInBlock(Transaction tr, StringBuilder sb, ObjectId blockRefId, int topN)
        {
            try
            {
                if (!(tr.GetObject(blockRefId, OpenMode.ForRead) is BlockReference br)) return;
                var btr = tr.GetObject(br.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                if (btr == null) return;

                // Kích thước THẬT của định nghĩa block (chưa qua transform của reference) — so với kích
                // thước view đã đặt sẽ tách bạch được 2 nguyên nhân hoàn toàn khác nhau:
                //   - định nghĩa to sẵn  → hình học trong block có vấn đề;
                //   - định nghĩa nhỏ mà view to → reference bị SCALE (hoặc block động trỏ định nghĩa khác).
                string defSize = TryComputeLocalExtents(tr, btr, out double dMinX, out double dMinY, out double dMaxX, out double dMaxY, out int degenerate)
                    ? $"{(dMaxX - dMinX):F0}x{(dMaxY - dMinY):F0} mm"
                    : "(không tính được)";

                sb.AppendLine($"      Reference: scale=({br.ScaleFactors.X:F3}, {br.ScaleFactors.Y:F3}, {br.ScaleFactors.Z:F3}) " +
                              $"rotation={br.Rotation * 180.0 / Math.PI:F1}° dynamic={br.IsDynamicBlock} " +
                              $"btr='{btr.Name}' | định nghĩa: {defSize}" +
                              (degenerate > 0 ? $" (đã bỏ qua {degenerate} entity suy biến 0x0, vd POINT)" : ""));

                var items = new List<(string desc, double size)>();
                int total = 0;
                int unreadable = 0;
                // Bám đúng entity đang kéo từng cạnh bbox — cần vì đã gặp ca block có định nghĩa 164 m
                // trong khi mọi entity liệt kê ra đều < 1 m: phải chỉ được đích danh entity gây lệch.
                string srcMinX = "?", srcMaxX = "?", srcMinY = "?", srcMaxY = "?";
                double bMinX = double.MaxValue, bMinY = double.MaxValue, bMaxX = double.MinValue, bMaxY = double.MinValue;

                foreach (ObjectId id in btr)
                {
                    Entity ent = null;
                    try
                    {
                        ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;
                        if (ent is AttributeDefinition) continue;   // khớp với TryComputeLocalExtents
                        total++;
                        Extents3d e = ent.GeometricExtents;
                        double w = e.MaxPoint.X - e.MinPoint.X;
                        double h = e.MaxPoint.Y - e.MinPoint.Y;

                        string tag = $"{ent.GetType().Name}@{ent.Handle}";
                        if (e.MinPoint.X < bMinX) { bMinX = e.MinPoint.X; srcMinX = tag; }
                        if (e.MaxPoint.X > bMaxX) { bMaxX = e.MaxPoint.X; srcMaxX = tag; }
                        if (e.MinPoint.Y < bMinY) { bMinY = e.MinPoint.Y; srcMinY = tag; }
                        if (e.MaxPoint.Y > bMaxY) { bMaxY = e.MaxPoint.Y; srcMaxY = tag; }

                        // Block lồng trong block: ghi thêm tên định nghĩa + scale của chính nó — nhóm
                        // CAS-0050455 cho thấy thủ phạm nằm ở tầng lồng chứ không phải tầng ngoài.
                        string extra = "";
                        if (ent is BlockReference nested)
                        {
                            var nestedBtr = tr.GetObject(nested.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                            extra = $" nested='{nestedBtr?.Name}' nestedScale=({nested.ScaleFactors.X:F3},{nested.ScaleFactors.Y:F3})";
                        }

                        items.Add(($"{ent.GetType().Name}@{ent.Handle} layer='{ent.Layer}' size={w:F0}x{h:F0} " +
                                   $"X[{e.MinPoint.X:F0},{e.MaxPoint.X:F0}] Y[{e.MinPoint.Y:F0},{e.MaxPoint.Y:F0}]{extra}",
                                   Math.Max(w, h)));
                    }
                    catch (Exception exEnt)
                    {
                        // KHÔNG im lặng bỏ qua: entity không đọc được extents chính là ứng viên số 1 gây
                        // lệch bbox mà nhìn danh sách "entity lớn nhất" sẽ không bao giờ thấy.
                        unreadable++;
                        items.Add(($"{ent?.GetType().Name ?? "?"}@{ent?.Handle.ToString() ?? "?"} layer='{ent?.Layer}' " +
                                   $"⚠ KHÔNG đọc được extents: {exEnt.Message}", -1));
                    }
                }

                // Block bất thường thường rất ít entity — in HẾT để không bỏ sót thủ phạm.
                int show = total <= 40 ? items.Count : topN;
                sb.AppendLine($"      ({total} entity trong block, {unreadable} entity không đọc được extents; " +
                              $"liệt kê {Math.Min(show, items.Count)}:)");
                foreach (var it in items.OrderByDescending(i => i.size).Take(show))
                    sb.AppendLine($"      - {it.desc}");

                if (bMinX < double.MaxValue)
                    sb.AppendLine($"      Bbox dựng từ các entity trên: X[{bMinX:F0},{bMaxX:F0}] Y[{bMinY:F0},{bMaxY:F0}] " +
                                  $"| cạnh do: minX={srcMinX} maxX={srcMaxX} minY={srcMinY} maxY={srcMaxY}");
            }
            catch (Exception ex)
            {
                sb.AppendLine($"      (không đọc được nội dung block: {ex.Message})");
            }
        }

        /// <summary>
        /// Khung bao (theo hệ toạ độ CỦA BLOCK) của phần hình học trong 1 block definition.
        /// BỎ QUA entity có bbox suy biến thành 1 ĐIỂM (rộng = cao = 0) — điển hình là DBPoint/POINT.
        /// Lý do: đã gặp ca thật `CAS-0048369 - fv` có 1 DBPoint nằm cách fitting 164 m
        /// (X=-164472, Y=-109760); nó không có kích thước hiển thị, thường còn bị ẩn theo PDMODE, nhưng
        /// vẫn kéo minX/minY nên block "đo" được 164747x110480 mm trong khi hình thật chỉ 275x733 mm →
        /// Fitting Table phình lên hàng trăm mét. Vật thể không có bề rộng lẫn chiều cao thì không nên
        /// định nghĩa khung bao dùng để dàn trang.
        /// <paramref name="ignoredDegenerate"/> trả về số entity bị bỏ qua (để ghi vào report chẩn đoán).
        /// </summary>
        private static bool TryComputeLocalExtents(Transaction tr, BlockTableRecord btr, out double minX, out double minY, out double maxX, out double maxY)
            => TryComputeLocalExtents(tr, btr, out minX, out minY, out maxX, out maxY, out _);

        private static bool TryComputeLocalExtents(Transaction tr, BlockTableRecord btr,
                                                   out double minX, out double minY, out double maxX, out double maxY,
                                                   out int ignoredDegenerate)
        {
            ignoredDegenerate = 0;

            // Đo qua FittingExtents — nó TỰ ĐỆ QUY vào block lồng thay vì tin
            // BlockReference.GeometricExtents, thứ trả về sai tới ~10.000 lần với block bị
            // gương/xoay (xem ghi chú trong FittingExtents). Phép đo sai ở đây làm hỏng cả chuỗi:
            // ô Views phình khổng lồ ⇒ bảng giãn, view tràn ra ngoài lưới.
            if (!FittingExtents.TryGetLocal(tr, btr, out minX, out minY, out maxX, out maxY))
            {
                minX = double.MaxValue; minY = double.MaxValue;
                maxX = double.MinValue; maxY = double.MinValue;
            }
            return minX < double.MaxValue && maxX > double.MinValue;
        }

        /// <summary>Chèn 1 ô text (MText) thường — canh top-left, dùng cho các ô dữ liệu.
        /// <paramref name="color"/> null = giữ màu mặc định (ByLayer); truyền màu cụ thể để tô nổi bật
        /// (vd đỏ cho hàng vừa thay đổi khi Update).</summary>
        /// <summary>
        /// Dựng bản chụp nội dung bảng để lưu vào Xrecord.
        ///
        /// Lấy đúng những giá trị ĐÃ VẼ ra ô (từ <c>rows[r][0]</c> — item đại diện của hàng), không
        /// đọc lại từ catalog: mục đích của bản chụp là ghi lại "trên giấy đang ghi gì", có vậy so
        /// với catalog mới có nghĩa.
        /// </summary>
        private static FittingTableData BuildTableData(string tableGuid, string tableTitle,
            string createdIso, List<List<CatalogItem>> rows)
        {
            var data = new FittingTableData
            {
                TableGuid = tableGuid,
                Title = string.IsNullOrEmpty(tableTitle) ? "FITTING TABLE" : tableTitle,
                CreatedIso = createdIso
            };

            foreach (var row in rows)
            {
                CatalogItem rep = row[0];
                data.Rows.Add(new FittingTableRow
                {
                    PartNumber = rep.PartNumber ?? "",
                    FittingGuid = rep.FittingGuid ?? "",
                    Position = rep.ProjectPosNum ?? "",
                    VaultName = rep.BlockName ?? "",
                    Title = rep.Title ?? "",
                    Description = rep.Description ?? "",
                    Mass = rep.Mass ?? "",
                    Designer = rep.Designer ?? "",
                    ViewBlocks = row.Select(v => v.BlockName ?? "").ToList()
                });
            }

            return data;
        }

        #region Bố trí view trong ô Views

        /// <summary>Một view đã được định vị, toạ độ TƯƠNG ĐỐI so với góc trên-trái của cụm.</summary>
        private sealed class ViewPlacement
        {
            public string BlockName;

            /// <summary>GUID định danh THẬT của view block này trong NOD — cần cho thẻ ô Views.</summary>
            public string BlockGuid;
            public ObjectId BtrId;

            /// <summary>Điểm chèn (không phải góc boundary) — lệch so với gốc cụm.</summary>
            public double InsertX;
            public double InsertY;
        }

        /// <summary>Cụm view của một fitting sau khi đã sắp xếp.</summary>
        private sealed class ViewLayout
        {
            public readonly List<ViewPlacement> Placements = new List<ViewPlacement>();
            public double Width;
            public double Height;
        }

        /// <summary>
        /// Sắp các view của MỘT fitting theo quy ước hình chiếu mà user chốt:
        ///
        /// <code>
        ///   ┌────┐ gap ┌────┐
        ///   │ fv │◄───►│ sv │   fv và sv: ĐIỂM CHÈN cùng Y
        ///   └────┘     └────┘
        ///     ▲ gap
        ///     ▼
        ///   ┌────┐              fv và tv: ĐIỂM CHÈN cùng X
        ///   │ tv │
        ///   └────┘
        /// </code>
        ///
        /// Khoảng hở <paramref name="gap"/> tính giữa BOUNDARY (bounding box), không phải giữa điểm
        /// chèn — hai view có origin lệch nhau vẫn phải cách nhau đúng chừng ấy trên bản vẽ.
        ///
        /// Căn theo ĐIỂM CHÈN chứ không căn mép boundary: điểm chèn là datum của chi tiết, giữ nó
        /// thẳng hàng mới đúng quy tắc hình chiếu (xem ảnh mẫu user gửi).
        ///
        /// Không nhận ra đủ fv/sv/tv (thiếu hậu tố, trùng loại, hoặc có view lạ) ⇒ xếp MỘT HÀNG
        /// NGANG, cùng Y điểm chèn. Cố ép vào lưới 2×2 khi không biết view nào là view nào chỉ tạo
        /// bố cục sai một cách khó hiểu.
        /// </summary>
        private static ViewLayout ArrangeViews(
            List<CatalogItem> views,
            Dictionary<CatalogItem, (ObjectId btrId, double minX, double minY, double width, double height)> viewSizes,
            double gap)
        {
            var layout = new ViewLayout();

            var usable = views.Where(v => viewSizes.ContainsKey(v)).ToList();
            if (usable.Count == 0) return layout;

            var byType = new Dictionary<string, CatalogItem>(StringComparer.OrdinalIgnoreCase);
            bool grid = true;

            foreach (CatalogItem v in usable)
            {
                FittingIdentity.ParseBlockName(v.BlockName, out _, out string viewType);
                viewType = (viewType ?? "").ToLowerInvariant();

                if ((viewType != "fv" && viewType != "sv" && viewType != "tv") || byType.ContainsKey(viewType))
                {
                    grid = false;   // có view lạ hoặc trùng loại ⇒ không xếp lưới được
                    break;
                }
                byType[viewType] = v;
            }

            return grid ? ArrangeAsProjection(byType, viewSizes, gap) : ArrangeAsRow(usable, viewSizes, gap);
        }

        /// <summary>Lưới hình chiếu 2×2: fv trên-trái, sv phải fv, tv dưới fv.</summary>
        private static ViewLayout ArrangeAsProjection(
            Dictionary<string, CatalogItem> byType,
            Dictionary<CatalogItem, (ObjectId btrId, double minX, double minY, double width, double height)> viewSizes,
            double gap)
        {
            var layout = new ViewLayout();

            // Hàng trên = fv + sv, cột trái = fv + tv. Thiếu view nào thì ô đó bỏ trống, phần còn
            // lại vẫn giữ đúng quan hệ với nhau.
            var topRow = new List<CatalogItem>();
            if (byType.TryGetValue("fv", out CatalogItem fv)) topRow.Add(fv);
            if (byType.TryGetValue("sv", out CatalogItem sv)) topRow.Add(sv);

            byType.TryGetValue("tv", out CatalogItem tv);

            // Gốc cụm = (0, 0) là góc TRÊN-TRÁI. Y đi xuống là âm.
            // 1. Hàng trên: mọi view cùng Y điểm chèn, sao cho mép TRÊN cao nhất chạm y = 0.
            double alignYTop = topRow.Count > 0 ? -topRow.Max(v => viewSizes[v].minY + viewSizes[v].height) : 0;

            // 2. Cột trái: fv và tv cùng X điểm chèn, sao cho mép TRÁI của fv chạm x = 0.
            double alignXLeft = fv != null ? -viewSizes[fv].minX
                              : (topRow.Count > 0 ? -viewSizes[topRow[0]].minX : 0);

            double right = 0, bottom = 0;

            foreach (CatalogItem v in topRow)
            {
                var sz = viewSizes[v];
                double insertX;

                if (v == fv || fv == null)
                {
                    insertX = alignXLeft;
                }
                else
                {
                    // sv: mép TRÁI của nó = mép PHẢI của fv + gap.
                    var f = viewSizes[fv];
                    insertX = (alignXLeft + f.minX + f.width) + gap - sz.minX;
                }

                Add(layout, v, sz, insertX, alignYTop, ref right, ref bottom);
            }

            if (tv != null)
            {
                var t = viewSizes[tv];

                // tv: mép TRÊN của nó = mép DƯỚI của fv (hoặc của cả hàng trên) − gap.
                double topRowBottom = topRow.Count > 0
                    ? topRow.Min(v => alignYTop + viewSizes[v].minY)
                    : 0;

                double insertY = (topRowBottom - gap) - (t.minY + t.height);
                Add(layout, tv, t, alignXLeft, insertY, ref right, ref bottom);
            }

            layout.Width = right;
            layout.Height = -bottom;
            return layout;
        }

        /// <summary>Một hàng ngang, cùng Y điểm chèn, boundary cách nhau <paramref name="gap"/>.</summary>
        private static ViewLayout ArrangeAsRow(
            List<CatalogItem> views,
            Dictionary<CatalogItem, (ObjectId btrId, double minX, double minY, double width, double height)> viewSizes,
            double gap)
        {
            var layout = new ViewLayout();

            // Thứ tự ổn định theo tên block để hai lần vẽ ra bảng giống nhau.
            var ordered = views.OrderBy(v => v.BlockName, StringComparer.OrdinalIgnoreCase).ToList();

            double alignY = -ordered.Max(v => viewSizes[v].minY + viewSizes[v].height);
            double cursorLeft = 0;   // mép TRÁI mong muốn của view kế tiếp
            double right = 0, bottom = 0;

            foreach (CatalogItem v in ordered)
            {
                var sz = viewSizes[v];
                Add(layout, v, sz, cursorLeft - sz.minX, alignY, ref right, ref bottom);
                cursorLeft += sz.width + gap;
            }

            layout.Width = right;
            layout.Height = -bottom;
            return layout;
        }

        /// <summary>Ghi một view vào cụm và mở rộng bao hình của cụm.</summary>
        private static void Add(ViewLayout layout, CatalogItem v,
            (ObjectId btrId, double minX, double minY, double width, double height) sz,
            double insertX, double insertY, ref double right, ref double bottom)
        {
            layout.Placements.Add(new ViewPlacement
            {
                BlockName = v.BlockName,
                BlockGuid = v.BlockGuid,
                BtrId = sz.btrId,
                InsertX = insertX,
                InsertY = insertY
            });

            right = Math.Max(right, insertX + sz.minX + sz.width);
            bottom = Math.Min(bottom, insertY + sz.minY);
        }

        #endregion

        private static ObjectId AddCellText(Transaction tr, BlockTableRecord ms, string text,
            double cellLeft, double cellBottom, double cellWidth, double cellHeight,
            double textHeight, double z, Color color = null,
            AttachmentPoint attach = AttachmentPoint.MiddleCenter)
        {
            MText mt = new MText();
            mt.SetDatabaseDefaults();

            // MIDDLE-CENTER trong ô (user chốt) — trước đây neo TopLeft nên chữ dính mép trên,
            // nhìn lệch hẳn so với hình chiếu vốn nằm giữa ô. Dòng "Created" ở cuối bảng là NGOẠI LỆ
            // — user chốt canh TRÁI (MiddleLeft), không giữa băng như các ô dữ liệu khác.
            double anchorX = attach == AttachmentPoint.MiddleLeft
                ? cellLeft + CELL_PADDING
                : cellLeft + cellWidth / 2.0;
            mt.Location = new Point3d(anchorX, cellBottom + cellHeight / 2.0, z);
            double usable = Math.Max(cellWidth - CELL_PADDING * 2, 1);
            mt.Width = usable;
            mt.TextHeight = textHeight;
            mt.Contents = BreakLongTokens(text, usable, textHeight);
            mt.Attachment = attach;
            mt.Layer = FITTING_TABLE_LAYER;
            // Vàng là màu mặc định của text ô dữ liệu (user chốt); hàng vừa thay đổi truyền đỏ đè lên.
            mt.Color = color ?? Color.FromColorIndex(ColorMethod.ByAci, CELL_TEXT_COLOR);
            ms.AppendEntity(mt);
            tr.AddNewlyCreatedDBObject(mt, true);
            return mt.ObjectId;
        }

        /// <summary>Chèn text HEADER/TITLE — canh GIỮA ô (ngang + dọc). KHÔNG dùng mã định dạng MText
        /// \b1; (không hợp lệ khi đứng một mình, gây hiển thị lỗi "1;**" — bug đã báo) — "nổi bật" hoàn
        /// toàn nhờ nền Solid (header, xem InsertFittingTable) + cỡ chữ lớn hơn + viết hoa + màu riêng.
        /// <paramref name="color"/> null = đen tuyệt đối (mặc định cho Header); Title truyền màu trắng riêng.</summary>
        private static ObjectId AddHeaderText(Transaction tr, BlockTableRecord ms, string text, double cellLeft, double cellBottom,
            double cellWidth, double cellHeight, double textHeight, double z, Color color = null)
        {
            MText mt = new MText();
            mt.SetDatabaseDefaults();
            mt.Location = new Point3d(cellLeft + cellWidth / 2.0, cellBottom + cellHeight / 2.0, z);
            mt.Width = Math.Max(cellWidth - 2, 1);
            mt.TextHeight = textHeight;
            mt.Contents = EscapeMText(text);
            mt.Attachment = AttachmentPoint.MiddleCenter;
            // Header và Title nằm ở layer RIÊNG (user chốt) — khác layer của lưới và text ô.
            mt.Layer = AM_LAYER;
            mt.Color = color ?? Color.FromRgb(0, 0, 0); // mặc định đen (header) — Title truyền màu riêng
            ms.AppendEntity(mt);
            tr.AddNewlyCreatedDBObject(mt, true);
            return mt.ObjectId;
        }

        /// <summary>
        /// Chuẩn bị nội dung MText cho ô, có ngắt dòng cho từ QUÁ DÀI.
        ///
        /// **Vì sao cần:** MText chỉ tự xuống dòng ở KHOẢNG TRẮNG. Tên block kiểu
        /// <c>OBJ-Circle-Mechanical-AM_2-ByLayer__Index__40_</c> không có khoảng trắng nào, nên dù
        /// đã đặt <c>mt.Width</c> nó vẫn tràn ngang qua các cột bên cạnh (bug user báo).
        ///
        /// Cách xử lý: chỉ chèn ngắt dòng <c>\P</c> vào những TỪ dài hơn bề rộng ô; từ bình thường
        /// để nguyên cho MText tự xuống dòng — nó tính được bề rộng font tỉ lệ chính xác hơn ước
        /// lượng của mình.
        ///
        /// Escape TỪNG mảnh rồi mới nối bằng <c>\P</c>: escape sau khi nối sẽ biến <c>\P</c> thành
        /// <c>\\P</c> và user nhìn thấy chuỗi đó ngay trên bản vẽ.
        /// </summary>
        private static string BreakLongTokens(string text, double usableWidth, double textHeight)
        {
            string raw = (text ?? "").Trim();
            if (raw.Length == 0) return "";

            // charW: ước lượng bề rộng 1 ký tự — cùng hệ số đang dùng ở chỗ khác trong file này.
            double charW = Math.Max(textHeight * 0.65, 1e-6);
            int maxChars = Math.Max(4, (int)(usableWidth / charW));

            var outParts = new List<string>();   // mỗi phần tử là một DÒNG đã escape
            var current = new StringBuilder();   // dòng đang gom (các từ ngắn, nối bằng space)

            foreach (string token in raw.Split(' '))
            {
                if (token.Length <= maxChars)
                {
                    if (current.Length > 0) current.Append(' ');
                    current.Append(token);
                    continue;
                }

                // Từ dài quá ô: đẩy phần đang gom ra trước, rồi cắt từ đó thành từng khúc.
                if (current.Length > 0)
                {
                    outParts.Add(EscapeMText(current.ToString()));
                    current.Clear();
                }

                for (int i = 0; i < token.Length; i += maxChars)
                {
                    outParts.Add(EscapeMText(token.Substring(i, Math.Min(maxChars, token.Length - i))));
                }
            }

            if (current.Length > 0) outParts.Add(EscapeMText(current.ToString()));

            return string.Join("\\P", outParts);
        }

        /// <summary>Escape ký tự đặc biệt MText (\, {, }) trong text người dùng nhập tự do (Description...).</summary>
        private static string EscapeMText(string s) =>
            (s ?? "").Replace("\\", "\\\\").Replace("{", "\\{").Replace("}", "\\}");

        /// <summary>Đảm bảo RegApp <paramref name="appName"/> tồn tại trong AppId table — bắt buộc phải
        /// đăng ký trước khi gán XData cho entity, nếu không sẽ lỗi khi set <see cref="Entity.XData"/>.</summary>
        private static void EnsureRegApp(Database db, Transaction tr, string appName)
        {
            RegAppTable rat = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
            if (rat.Has(appName)) return;
            rat.UpgradeOpen();
            RegAppTableRecord ratr = new RegAppTableRecord { Name = appName };
            rat.Add(ratr);
            tr.AddNewlyCreatedDBObject(ratr, true);
        }

        /// <summary>Gắn metadata (Table ID GUID + ngày Created GỐC ISO + điểm chèn GỐC) lên 1 entity
        /// qua XData — 3 chuỗi có prefix ("GUID=", "CREATED=", "POINT=") để đọc lại KHÔNG phụ thuộc thứ
        /// tự. Dùng để nhận diện toàn bộ entity thuộc CÙNG 1 lần vẽ Fitting Table (update-in-place) VÀ
        /// biết vẽ lại đúng vị trí/giữ nguyên ngày tạo khi Update (chỉ 1 click, không hỏi lại điểm chèn).</summary>
        private static void TagTableMetadata(Entity ent, string tableGuid, string createdDateIso, Point3d insertPoint)
        {
            string pointStr = string.Join(",",
                insertPoint.X.ToString(CultureInfo.InvariantCulture),
                insertPoint.Y.ToString(CultureInfo.InvariantCulture),
                insertPoint.Z.ToString(CultureInfo.InvariantCulture));
            using (ResultBuffer rb = new ResultBuffer(
                new TypedValue((int)DxfCode.ExtendedDataRegAppName, FITTING_TABLE_XDATA_APP),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "GUID=" + tableGuid),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "CREATED=" + createdDateIso),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "POINT=" + pointStr)))
            {
                ent.XData = rb;
            }
        }

        /// <summary>Đọc lại metadata (Table ID/Created/điểm chèn) từ XData của 1 entity — mọi giá trị
        /// null nếu entity không thuộc Fitting Table nào (dùng khi user click chọn entity của bảng cũ
        /// để update).</summary>
        private static (string guid, string createdIso, Point3d? point) TryGetTableMetadata(Entity ent)
        {
            string guid = null, createdIso = null;
            Point3d? point = null;
            using (ResultBuffer rb = ent.GetXDataForApplication(FITTING_TABLE_XDATA_APP))
            {
                if (rb == null) return (null, null, null);
                foreach (TypedValue tv in rb.AsArray())
                {
                    if (tv.TypeCode != (int)DxfCode.ExtendedDataAsciiString) continue;
                    string s = tv.Value as string;
                    if (string.IsNullOrEmpty(s)) continue;

                    if (s.StartsWith("GUID=", StringComparison.Ordinal)) guid = s.Substring(5);
                    else if (s.StartsWith("CREATED=", StringComparison.Ordinal)) createdIso = s.Substring(8);
                    else if (s.StartsWith("POINT=", StringComparison.Ordinal))
                    {
                        var parts = s.Substring(6).Split(',');
                        if (parts.Length == 3
                            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double px)
                            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double py)
                            && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double pz))
                            point = new Point3d(px, py, pz);
                    }
                }
            }
            return (guid, createdIso, point);
        }

        /// <summary>Xóa toàn bộ entity trong <paramref name="ms"/> mang cùng Table ID
        /// <paramref name="tableGuid"/> — dùng để dọn bảng cũ trước khi vẽ bảng mới (update-in-place).
        /// Trả về số entity đã xóa.</summary>
        private static int EraseEntitiesByTableGuid(Transaction tr, BlockTableRecord ms, string tableGuid)
        {
            int count = 0;
            foreach (ObjectId id in ms)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Entity ent)) continue;
                if (TryGetTableMetadata(ent).guid != tableGuid) continue;
                ent.UpgradeOpen();
                ent.Erase();
                count++;
            }
            return count;
        }

        /// <summary>Duyệt Model Space tìm điểm chèn GỐC của bảng mang <paramref name="tableGuid"/> —
        /// dùng khi tự động dò ra bảng cũ qua tiêu đề (không qua click chọn) nên chưa có điểm chèn nào
        /// trong tay, phải đọc lại từ XData của chính entity nào đó thuộc bảng. Trả về null nếu bảng
        /// vẽ bằng bản cũ chưa từng lưu điểm chèn (trước khi có tính năng 1-click update).</summary>
        private static Point3d? FindTableInsertPoint(Transaction tr, Database db, string tableGuid)
        {
            var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
            foreach (ObjectId id in ms)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Entity ent)) continue;
                var meta = TryGetTableMetadata(ent);
                if (meta.guid == tableGuid && meta.point.HasValue) return meta.point;
            }
            return null;
        }

        /// <summary>Duyệt <paramref name="ms"/> tìm entity đầu tiên mang <paramref name="tableGuid"/> có
        /// lưu snapshot dữ liệu hàng (thường là headerBg cũ) — đọc TRƯỚC khi xóa bảng cũ, dùng để so
        /// sánh phát hiện hàng thay đổi (tô đỏ). Trả về null nếu bảng cũ chưa từng lưu snapshot (vd tạo
        /// trước khi có tính năng này).</summary>
        private static Dictionary<string, string> TryReadOldSnapshot(Transaction tr, BlockTableRecord ms, string tableGuid)
        {
            foreach (ObjectId id in ms)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Entity ent)) continue;
                if (TryGetTableMetadata(ent).guid != tableGuid) continue;
                var snapshot = TryReadRowSnapshot(tr, ent);
                if (snapshot != null) return snapshot;
            }
            return null;
        }

        /// <summary>Ghép dữ liệu 1 hàng thành 1 chuỗi để so sánh phát hiện thay đổi — gồm mọi field
        /// hiển thị trên bảng CAD (Pos/BlockName/PartNumber/Title/Description/Mass/Designer) + danh
        /// sách BlockName của mọi view trong hàng (đã sort, phát hiện được cả trường hợp thêm/bớt view).</summary>
        private static string BuildRowSnapshotValue(CatalogItem rep, List<CatalogItem> viewsInRow)
        {
            string viewNames = string.Join(",", viewsInRow.Select(v => v.BlockName).OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
            return string.Join("|", rep.ProjectPosNum, rep.BlockName, rep.PartNumber, rep.Title, rep.Description, rep.Mass, rep.Designer, viewNames);
        }

        /// <summary>Lưu snapshot dữ liệu từng hàng (JSON qua Newtonsoft) vào Xrecord trong Extension
        /// Dictionary của <paramref name="ent"/> — dùng Xrecord (không phải XData) vì không giới hạn
        /// 255 ký tự/chuỗi, phù hợp lưu JSON cho nhiều hàng. <paramref name="ent"/> phải đang mở
        /// ForWrite (đúng ngay sau khi tạo mới, xem InsertFittingTable).</summary>
        private static void SaveRowSnapshot(Transaction tr, Entity ent, Dictionary<string, string> snapshot)
        {
            string json = JsonConvert.SerializeObject(snapshot);
            if (ent.ExtensionDictionary == ObjectId.Null)
                ent.CreateExtensionDictionary();
            DBDictionary extDict = (DBDictionary)tr.GetObject(ent.ExtensionDictionary, OpenMode.ForWrite);
            if (extDict.Contains(ROW_SNAPSHOT_DICT_KEY))
            {
                var existing = (Xrecord)tr.GetObject(extDict.GetAt(ROW_SNAPSHOT_DICT_KEY), OpenMode.ForWrite);
                existing.Data = new ResultBuffer(new TypedValue((int)DxfCode.Text, json));
            }
            else
            {
                var xrec = new Xrecord { Data = new ResultBuffer(new TypedValue((int)DxfCode.Text, json)) };
                extDict.SetAt(ROW_SNAPSHOT_DICT_KEY, xrec);
                tr.AddNewlyCreatedDBObject(xrec, true);
            }
        }

        /// <summary>Đọc lại snapshot dữ liệu từng hàng đã lưu (nếu có) — trả về null nếu entity không
        /// có Extension Dictionary hoặc không có key snapshot (bảng cũ tạo trước khi có tính năng này).</summary>
        private static Dictionary<string, string> TryReadRowSnapshot(Transaction tr, Entity ent)
        {
            if (ent.ExtensionDictionary == ObjectId.Null) return null;
            DBDictionary extDict = (DBDictionary)tr.GetObject(ent.ExtensionDictionary, OpenMode.ForRead);
            if (!extDict.Contains(ROW_SNAPSHOT_DICT_KEY)) return null;
            if (!(tr.GetObject(extDict.GetAt(ROW_SNAPSHOT_DICT_KEY), OpenMode.ForRead) is Xrecord xrec)) return null;
            var tv = xrec.Data?.AsArray()?.FirstOrDefault();
            string json = tv?.Value as string;
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonConvert.DeserializeObject<Dictionary<string, string>>(json); }
            catch { return null; }
        }

        /// <summary>Tính độ rộng cột đủ cho CẢ header (chữ HOA, biên an toàn 30% vì charW chỉ là ước
        /// lượng font) LẪN dữ liệu THẬT (biên an toàn 15% — nhẹ hơn header vì đã lấy đúng độ dài dữ liệu
        /// thật thay vì đoán, nhưng vẫn cần chút biên phòng charW ước lượng lệch so với font thật) — lấy
        /// max, tránh chữ (header hoặc dữ liệu) xuống dòng đè lên lưới.</summary>
        private static double ColWidthFor(string headerUpper, int dataCharEstimate, double charW, double cellPad)
        {
            int headerChars = (int)Math.Ceiling(headerUpper.Length * 1.3);
            int dataChars = (int)Math.Ceiling(dataCharEstimate * 1.15);
            int chars = Math.Max(dataChars, headerChars);
            return charW * chars + cellPad * 2;
        }

        /// <summary>Vẽ lưới: đường ngang mỗi hàng (header + N hàng dữ liệu, chiều cao từng hàng lấy từ
        /// <paramref name="rowHeights"/> — biến thiên theo kích thước view thật, không cố định — + đáy)
        /// và đường dọc mỗi biên cột, tạo cảm giác 1 bảng thật thay vì các ô rời rạc.</summary>
        private static List<ObjectId> DrawScheduleGrid(Transaction tr, BlockTableRecord ms, double left, double top, double bottom,
            double[] colWidths, double headerHeight, double[] rowHeights, double z)
        {
            var lineIds = new List<ObjectId>();
            double right = left + colWidths.Sum();

            var horizontalYs = new List<double> { top, top - headerHeight };
            double y = top - headerHeight;
            foreach (var rh in rowHeights)
            {
                y -= rh;
                horizontalYs.Add(y);
            }
            foreach (var hy in horizontalYs)
                lineIds.Add(AddLine(tr, ms, new Point3d(left, hy, z), new Point3d(right, hy, z)));

            double x = left;
            lineIds.Add(AddLine(tr, ms, new Point3d(x, top, z), new Point3d(x, bottom, z)));
            foreach (var w in colWidths)
            {
                x += w;
                lineIds.Add(AddLine(tr, ms, new Point3d(x, top, z), new Point3d(x, bottom, z)));
            }
            return lineIds;
        }

        private static ObjectId AddLine(Transaction tr, BlockTableRecord ms, Point3d p1, Point3d p2)
        {
            Line line = new Line(p1, p2);
            line.Layer = FITTING_TABLE_LAYER;
            ms.AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
            return line.ObjectId;
        }

        /// <summary>
        /// Ghi file .txt chẩn đoán bảng vừa chèn — kích thước từng thành phần + kiểm tra overlap
        /// của từng view thật (GeometricExtents đọc lại từ DB) với ranh giới ô Views/lưới + danh sách
        /// hàng vừa thay đổi/hàng bị xóa (nếu là Update). Mục đích: user gửi lại file này thay vì ảnh
        /// chụp màn hình để đánh giá chất lượng bảng.
        /// </summary>
        private FittingTableInsertResult BuildDiagnosticReport(
            Transaction tr, Point3d insertPoint, double refHeight, double[] rowHeights, double headerHeight,
            double textHeight, double headerTextHeight, double cellPad, double[] colWidths, double tableWidth,
            double left, double top, double bottom,
            List<List<CatalogItem>> rows,
            (double left, double right, double top, double bottom)[] cellBoundsByRow,
            List<(string blockName, ObjectId id)>[] createdViewsByRow,
            string tableGuid, string oldTableGuid, int erasedOldCount,
            string tableTitle, DateTime created, List<string> changedPartNumbers, List<string> removedPartNumbers)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== MCG Fitting Table — Diagnostic Report ===");
            sb.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Table ID: {tableGuid}");
            sb.AppendLine($"Title: {(string.IsNullOrEmpty(tableTitle) ? "(none)" : tableTitle)}");
            sb.AppendLine($"Created: {created:yyyy-MM-dd HH:mm}");
            sb.AppendLine(oldTableGuid != null
                ? $"Mode: UPDATE existing table (old Table ID={oldTableGuid}, erased {erasedOldCount} old entity/entities)"
                : "Mode: INSERT new table");
            if (oldTableGuid != null)
            {
                sb.AppendLine(changedPartNumbers.Count > 0
                    ? $"Changed rows: {string.Join(", ", changedPartNumbers)}"
                    : "Changed rows: none");
                if (removedPartNumbers.Count > 0)
                    sb.AppendLine($"Removed since last update (không còn trong bảng mới): {string.Join(", ", removedPartNumbers)}");
            }
            sb.AppendLine($"Insertion point: ({insertPoint.X:F2}, {insertPoint.Y:F2}, {insertPoint.Z:F2})");
            sb.AppendLine($"Reference view height (median): {refHeight:F2} mm");
            sb.AppendLine($"Views inserted at TRUE 1:1 scale (Block Scale luôn = 1 trong Properties palette) — row height BIẾN THIÊN theo kích thước view thật: min={rowHeights.Min():F2} mm, max={rowHeights.Max():F2} mm");
            sb.AppendLine($"Header height: {headerHeight:F2} mm");
            sb.AppendLine($"Text height: {textHeight:F2} mm | Header text height: {headerTextHeight:F2} mm | Cell padding: {cellPad:F2} mm");
            sb.AppendLine($"Column widths (mm): Views={colWidths[0]:F1} | Pos.={colWidths[1]:F1} | Vault Name={colWidths[2]:F1} | " +
                $"Part ID={colWidths[3]:F1} | X.Class={colWidths[4]:F1} | Description={colWidths[5]:F1} | Weight={colWidths[6]:F1} | Designer={colWidths[7]:F1}");
            sb.AppendLine($"Table bounds: X[{left:F2}, {(left + tableWidth):F2}]  Y[{bottom:F2}, {top:F2}]  (Width={tableWidth:F2}, Height={(top - bottom):F2})");
            sb.AppendLine();

            int overlapCount = 0;
            int totalViews = 0;
            const double TOL = 0.05; // mm — sai số cho phép trước khi tính là overlap thật

            // Thu kích thước THẬT từng view để soi outlier — view khổng lồ là nguyên nhân số 1 làm bảng
            // méo: layout để view ở tỉ lệ 1:1 nên 1 block phình to sẽ kéo cả chiều cao hàng lẫn độ rộng
            // cột Views lên hàng trăm mét, mọi hàng bình thường bị ép nhỏ tới mức không đọc được.
            var viewMetrics = new List<(string name, double w, double h, ObjectId refId)>();

            for (int r = 0; r < rows.Count; r++)
            {
                CatalogItem rep = rows[r][0];
                var cell = cellBoundsByRow[r];
                sb.AppendLine($"--- Row {r + 1}: {rep.PartNumber} (Pos {(string.IsNullOrEmpty(rep.ProjectPosNum) ? "-" : rep.ProjectPosNum)}) — {rows[r].Count} view(s), row height={rowHeights[r]:F2} mm ---");
                sb.AppendLine($"  Views cell bounds (grid): X[{cell.left:F2}, {cell.right:F2}]  Y[{cell.bottom:F2}, {cell.top:F2}]");

                foreach (var (blockName, id) in createdViewsByRow[r])
                {
                    totalViews++;
                    Entity ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    Extents3d ext;
                    try { ext = ent.GeometricExtents; }
                    catch
                    {
                        sb.AppendLine($"  View '{blockName}': KHÔNG đọc được extents (bỏ qua check overlap)");
                        continue;
                    }

                    bool overflowLeft = ext.MinPoint.X < cell.left - TOL;
                    bool overflowRight = ext.MaxPoint.X > cell.right + TOL;
                    bool overflowBottom = ext.MinPoint.Y < cell.bottom - TOL;
                    bool overflowTop = ext.MaxPoint.Y > cell.top + TOL;
                    bool overlap = overflowLeft || overflowRight || overflowBottom || overflowTop;
                    if (overlap) overlapCount++;

                    string status = overlap
                        ? $"⚠ OVERLAP (L={overflowLeft} R={overflowRight} B={overflowBottom} T={overflowTop})"
                        : "OK";
                    double vw = ext.MaxPoint.X - ext.MinPoint.X;
                    double vh = ext.MaxPoint.Y - ext.MinPoint.Y;
                    viewMetrics.Add((blockName, vw, vh, id));
                    sb.AppendLine($"  View '{blockName}': size {vw:F1} x {vh:F1} mm | extents X[{ext.MinPoint.X:F2}, {ext.MaxPoint.X:F2}]  Y[{ext.MinPoint.Y:F2}, {ext.MaxPoint.Y:F2}]  -> {status}");
                }
                sb.AppendLine();
            }

            var oversizedViews = new List<string>();
            int oversizedCount = AppendSizeAudit(tr, sb, viewMetrics, refHeight, rowHeights, tableWidth, top - bottom, oversizedViews);

            sb.AppendLine("=== Summary ===");
            sb.AppendLine($"Total rows: {rows.Count}");
            sb.AppendLine($"Total views placed: {totalViews}");
            sb.AppendLine($"Views with overlap into grid lines: {overlapCount}");
            sb.AppendLine($"Oversized views (block extents far above median): {oversizedCount}");

            // Tóm tắt ra plugin.log để tra nhanh mà không phải mở file .txt.
            FileLogger.Log(LOG_PREFIX,
                $"FITTING TABLE: {rows.Count} hàng, {totalViews} view | bảng {tableWidth:F0} x {(top - bottom):F0} mm | " +
                $"row height min={rowHeights.Min():F0} max={rowHeights.Max():F0} (median view height={refHeight:F0}) | " +
                $"overlap={overlapCount} | OVERSIZED={oversizedCount}");

            string reportPath = Path.Combine(_libraryFolderPath, "FittingTableDiagnostics.txt");
            try
            {
                if (!Directory.Exists(_libraryFolderPath)) Directory.CreateDirectory(_libraryFolderPath);
                File.WriteAllText(reportPath, sb.ToString());
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} Không ghi được diagnostic report: {ex.Message}");
            }

            return new FittingTableInsertResult
            {
                ReportPath = reportPath,
                OversizedViews = oversizedViews,
                TableWidth = tableWidth,
                TableHeight = top - bottom,

                // Góc trên-trái THẬT của phần bảng (đã trừ dải Title phía trên) — dùng để zoom tới
                // đúng bảng vừa vẽ trước khi hỏi điểm chèn của bảng kế tiếp.
                InsertX = left,
                InsertY = top,

                InsertPointX = insertPoint.X,
                InsertPointY = insertPoint.Y,
                InsertPointZ = insertPoint.Z
            };
        }
    }
}
