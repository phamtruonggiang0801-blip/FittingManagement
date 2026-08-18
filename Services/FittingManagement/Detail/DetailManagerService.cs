using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities;
using MCG_FittingManagement.Utilities.FittingManagement;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// Đọc DANH SÁCH KHAI BÁO Detail từ block do USER CHỌN trên bản vẽ.
    ///
    /// **Vì sao bắt chọn thay vì tự tìm theo tên (user chốt 2026-08-14G):** *"có thể block 'working
    /// details' sẽ không đúng tên như thế này, nên cho phép người dùng pick chọn block"*. Bản vẽ mẫu
    /// đặt tên <c>"V. Working Details"</c> nhưng không có gì bảo đảm bản vẽ khác cũng vậy — tự dò theo
    /// tên là kiểu "cổng chặn im lặng" đã mắc 2 lần trong dự án này (xem bài học đầu SESSION_LOG).
    /// Tên block vẫn được đọc ra để ghi log và hiện lên UI, nhưng KHÔNG dùng để lọc.
    ///
    /// **Nhãn nằm ở đâu:** đo trên <c>Test Working Detail.dxf</c> — 83 entity <c>TEXT</c> nằm TRỰC TIẾP
    /// trong định nghĩa block, layer <c>Mechanical-AM_1</c>, nội dung dạng <c>"%%UDET.3M"</c>
    /// (<c>%%U</c> = mã gạch chân, <see cref="FittingDetailName.Normalize"/> tự bỏ).
    ///
    /// **Ưu tiên con TRỰC TIẾP, chỉ đệ quy khi cần:** block khai báo còn chứa các block hình chiếu
    /// <c>V.Det.7 - Working</c>, <c>V.Det.34 - Working</c>… — đệ quy vào đó sẽ nhặt thêm nhãn của CHÍNH
    /// hình chiếu và **đếm trùng <c>QTY of Det.</c>**. Nên: đọc con trực tiếp trước; chỉ khi KHÔNG ra
    /// nhãn nào mới chui xuống sâu hơn (user có thể chọn block bọc ngoài), và báo rõ lên UI vì lúc đó
    /// số lượng có nguy cơ sai.
    /// </summary>
    public class DetailManagerService : IDetailManagerService
    {
        #region Fields
        private const string LOG_PREFIX = "[DetailManagerService]";

        /// <summary>Chuỗi gợi ý tên block nguồn — CHỈ để ghi log/nhắc user, KHÔNG dùng lọc.</summary>
        private const string EXPECTED_NAME_HINT = "workingdetails";

        /// <summary>Chặn danh sách chẩn đoán phình to trên bản vẽ nhiều chữ.</summary>
        private const int MAX_UNPARSED_REPORTED = 50;

        /// <summary>Giới hạn độ sâu khi phải đệ quy — chặn block lồng vòng.</summary>
        private const int MAX_NESTED_DEPTH = 6;
        #endregion

        #region Constructor
        /// <summary>Khởi tạo DetailManagerService</summary>
        public DetailManagerService()
        {
            Debug.WriteLine($"{LOG_PREFIX} Khởi tạo.");
        }
        #endregion

        #region Public Methods
        /// <summary>
        /// Hỏi user chọn block khai báo trên bản vẽ, gom mọi nhãn Detail bên trong rồi gom nhóm theo
        /// tên. <c>Quantity</c> = số lần nhãn xuất hiện (chính là <c>QTY of Det.</c>).
        /// </summary>
        public DetailScanResult ScanDeclaredDetails()
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu quét khai báo Detail...");
            var result = new DetailScanResult();

            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null)
                {
                    Debug.WriteLine($"{LOG_PREFIX} Không có bản vẽ nào đang mở.");
                    return result;
                }

                // Nhãn thô theo thứ tự đọc được — gom nhóm sau để giữ được RawLabel đại diện.
                var rawLabels = new List<string>();

                using (DocumentLock loc = doc.LockDocument())
                {
                    PromptSelectionResult selRes = PickSourceBlocks(doc.Editor);
                    if (selRes == null || selRes.Status != PromptStatus.OK)
                    {
                        result.Cancelled = true;
                        Debug.WriteLine($"{LOG_PREFIX} User huỷ chọn block.");
                        return result;
                    }

                    using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        try
                        {
                            foreach (SelectedObject so in selRes.Value)
                            {
                                var br = tr.GetObject(so.ObjectId, OpenMode.ForRead) as BlockReference;
                                if (br == null) continue;

                                result.SourceBlocks.Add(FittingBlockUtility.GetEffectiveName(tr, br));
                                CollectLabels(tr, br, rawLabels, result);
                            }

                            tr.Commit();
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"{LOG_PREFIX} Transaction ABORT: {ex.Message}");
                            throw;
                        }
                    }
                }

                result.TotalLabels = rawLabels.Count;
                result.Details = GroupByName(rawLabels);

                FileLogger.Log(LOG_PREFIX,
                    $"Nguồn user chọn: [{string.Join(", ", result.SourceBlocks)}]" +
                    (result.SourceBlocks.Any(LooksLikeExpectedName) ? "" : " (tên KHÔNG giống 'Working Details')") +
                    $" | {result.TotalLabels} nhãn → {result.Details.Count} Detail phân biệt" +
                    (result.UsedNestedFallback ? " | phải ĐỆ QUY xuống block lồng mới thấy nhãn" : "") +
                    (result.UnparsedLabels.Count > 0
                        ? $" | {result.UnparsedLabels.Count} chuỗi có 'det' nhưng KHÔNG đọc được tên"
                        : ""));

                Debug.WriteLine($"{LOG_PREFIX} Quét THÀNH CÔNG — {result.Details.Count} Detail.");
                return result;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {ex.Message}");
                Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                throw;
            }
        }
        #endregion

        #region Private Methods
        /// <summary>
        /// Hỏi user chọn block chứa khai báo Detail. Cho chọn NHIỀU block phòng khi bản vẽ tách khai
        /// báo ra vài cụm.
        ///
        /// Xoá vùng chọn ngầm trước khi hỏi: <c>GetSelection</c> mặc định ăn PICKFIRST, user lỡ còn
        /// chọn sẵn thứ gì đó là quét nhầm ngay mà không kịp thấy (đúng lỗi đã sửa ở tab Export BOM,
        /// session 2026-08-14D).
        /// </summary>
        private static PromptSelectionResult PickSourceBlocks(Editor ed)
        {
            ed.SetImpliedSelection(new ObjectId[0]);

            var pso = new PromptSelectionOptions
            {
                MessageForAdding = "\nSelect the block holding the Detail list (e.g. \"Working Details\"): "
            };
            TypedValue[] filter = { new TypedValue((int)DxfCode.Start, "INSERT") };

            return ed.GetSelection(pso, new SelectionFilter(filter));
        }

        /// <summary>Tên block có giống tên mong đợi không — CHỈ để ghi log, không dùng lọc.</summary>
        private static bool LooksLikeExpectedName(string blockName)
        {
            return FittingDetailName.Normalize(blockName).Contains(EXPECTED_NAME_HINT);
        }

        /// <summary>
        /// Đọc TEXT/MTEXT trong định nghĩa của <paramref name="blockRef"/>.
        ///
        /// Con TRỰC TIẾP trước — đó là nơi nhãn khai báo nằm, và không đụng tới nhãn của các block hình
        /// chiếu lồng bên trong (sẽ làm <c>QTY of Det.</c> đếm trùng). Chỉ khi con trực tiếp KHÔNG ra
        /// nhãn nào mới đệ quy sâu hơn — trường hợp user chọn block bọc ngoài — và đánh dấu
        /// <c>UsedNestedFallback</c> để UI cảnh báo.
        ///
        /// Chuỗi không ra tên Detail nhưng CÓ chứa "det" được ghi vào <c>UnparsedLabels</c> để user
        /// thấy — không loại bỏ trong im lặng.
        /// </summary>
        private static void CollectLabels(Transaction tr, BlockReference blockRef,
                                          List<string> rawLabels, DetailScanResult result)
        {
            int before = rawLabels.Count;

            ReadTexts(tr, blockRef.BlockTableRecord, rawLabels, result, 0, recurse: false,
                      visited: new HashSet<string>());

            if (rawLabels.Count > before) return;

            Debug.WriteLine($"{LOG_PREFIX} Con trực tiếp không có nhãn nào — thử đệ quy xuống block lồng.");
            ReadTexts(tr, blockRef.BlockTableRecord, rawLabels, result, 0, recurse: true,
                      visited: new HashSet<string>());

            if (rawLabels.Count > before) result.UsedNestedFallback = true;
        }

        /// <summary>Đọc TEXT/MTEXT của một định nghĩa block; <paramref name="recurse"/> thì chui cả block con.</summary>
        private static void ReadTexts(Transaction tr, ObjectId btrId, List<string> rawLabels,
                                      DetailScanResult result, int depth, bool recurse, HashSet<string> visited)
        {
            if (depth > MAX_NESTED_DEPTH) return;

            var btr = tr.GetObject(btrId, OpenMode.ForRead) as BlockTableRecord;
            if (btr == null || !visited.Add(btr.Name)) return;

            foreach (ObjectId id in btr)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) continue;

                if (recurse && ent is BlockReference nested)
                {
                    ReadTexts(tr, nested.BlockTableRecord, rawLabels, result, depth + 1, true, visited);
                    continue;
                }

                string content = ReadTextContent(ent);
                if (string.IsNullOrWhiteSpace(content)) continue;

                if (FittingDetailName.TryParse(content, out string _))
                {
                    rawLabels.Add(content);
                    continue;
                }

                if (FittingDetailName.Normalize(content).Contains("det") &&
                    result.UnparsedLabels.Count < MAX_UNPARSED_REPORTED)
                {
                    result.UnparsedLabels.Add(content);
                }
            }
        }

        /// <summary>Nội dung chữ của entity, rỗng nếu không phải TEXT/MTEXT.</summary>
        private static string ReadTextContent(Entity ent)
        {
            var dbText = ent as DBText;
            if (dbText != null) return dbText.TextString;

            var mText = ent as MText;
            return mText != null ? mText.Contents : null;
        }

        /// <summary>
        /// Gom nhãn thô theo tên Detail. <c>Quantity</c> = số lần xuất hiện = <c>QTY of Det.</c>
        /// của form Hull. Sắp theo SỐ rồi hậu tố (Det.2 trước Det.10; Det.3 trước Det.3m).
        /// </summary>
        private static List<DetailDeclaration> GroupByName(List<string> rawLabels)
        {
            return rawLabels
                .Select(raw => new { Raw = raw, Name = FittingDetailName.Parse(raw) })
                .Where(x => x.Name != null)
                .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => new DetailDeclaration
                {
                    Name = g.Key,
                    Quantity = g.Count(),
                    ScannedQuantity = g.Count(),
                    RawLabel = g.First().Raw
                })
                .OrderBy(d => d.Name, FittingDetailName.Comparer)
                .ToList();
        }
        #endregion
    }
}
