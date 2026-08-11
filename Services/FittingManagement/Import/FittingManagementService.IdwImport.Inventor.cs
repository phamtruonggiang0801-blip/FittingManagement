using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Newtonsoft.Json;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// IDW Import — phần Inventor COM lifecycle: acquire/release Inventor instance + xử lý 1 file IDW
    /// (mở doc, lấy referenced model, gọi extract metadata/views, export DWG, lưu JSON, đóng doc).
    /// </summary>
    public partial class FittingManagementService
    {
        /// <summary>
        /// Kết nối hoặc khởi tạo Inventor COM Application.
        /// </summary>
        private dynamic AcquireInventorInstance(out bool weStarted)
        {
            weStarted = false;
            dynamic invApp;

            try
            {
                // Thử kết nối instance đang chạy
                invApp = Marshal.GetActiveObject("Inventor.Application");
                FileLogger.Log(LOG_PREFIX, "Đã kết nối Inventor instance đang chạy.");
            }
            catch
            {
                // Inventor chưa chạy — khởi tạo mới
                Type invType = Type.GetTypeFromProgID("Inventor.Application");
                if (invType == null)
                {
                    FileLogger.Log(LOG_PREFIX, "LỖI: Inventor chưa được cài đặt trên máy.");
                    throw new InvalidOperationException(
                        "Inventor chưa được cài đặt trên máy này. Vui lòng cài Inventor để sử dụng tính năng Import IDW.");
                }

                invApp = Activator.CreateInstance(invType);
                invApp.Visible = false;
                weStarted = true;
                FileLogger.Log(LOG_PREFIX, "Đã khởi tạo Inventor instance mới (background).");
            }

            // Giảm cơ hội Inventor popup dialog modal (huỷ warning/prompt khi open/save)
            // — dùng try/catch vì một vài build Inventor không expose property này.
            try { invApp.SilentOperation = true; }
            catch (System.Exception ex)
            {
                FileLogger.Log(LOG_PREFIX, $"SilentOperation không khả dụng: {ex.Message}");
            }

            return invApp;
        }

        /// <summary>
        /// Giải phóng Inventor COM objects an toàn.
        /// </summary>
        private void ReleaseInventorInstance(dynamic invApp, bool weStarted)
        {
            if (invApp == null) return;

            try
            {
                if (weStarted)
                {
                    invApp.Quit();
                    FileLogger.Log(LOG_PREFIX, "Đã tắt Inventor instance.");
                }
                Marshal.ReleaseComObject(invApp);
            }
            catch (COMException comEx) when (
                comEx.HResult == unchecked((int)0x80010114) ||    // "The requested object does not exist"
                comEx.HResult == unchecked((int)0x800706BA))       // "The RPC server is unavailable"
            {
                // Benign — Inventor.exe đã quit trước khi ta release được ref.
                FileLogger.Log(LOG_PREFIX, $"Inventor COM đã tự giải phóng (Inventor.exe đã thoát, benign 0x{comEx.HResult:X8}).");
            }
            catch (System.Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, "giải phóng Inventor COM", ex);
            }
        }

        /// <summary>
        /// Xử lý 1 file IDW: trích xuất metadata, export DWG, lưu JSON,
        /// trả về gói <see cref="ExtractedIdw"/> để phase split-view dùng tiếp.
        /// </summary>
        private ExtractedIdw ProcessSingleIdwFile(dynamic invApp, string idwPath)
        {
            FileLogger.Log(LOG_PREFIX, $"Đang xử lý: {Path.GetFileName(idwPath)}...");

            string baseName = Path.GetFileNameWithoutExtension(idwPath);
            string dwgOutputPath = Path.Combine(_libraryFolderPath, baseName + ".dwg");
            string jsonOutputPath = Path.Combine(_libraryFolderPath, baseName + ".json");

            FittingMetadata metadata = null;
            dynamic drawingDoc = null;
            // Model .ipt/.iam do GetReferencedModel TỰ MỞ (khi bản vẽ không nạp sẵn model) — phải đóng
            // lại ở finally, nếu không Inventor giữ document mở tích luỹ sau mỗi lần import.
            var openedModelDocs = new List<dynamic>();
            try
            {
                // Mở IDW background (OpenVisible=false — nhanh hơn, không render UI).
                // drawingDoc.SaveAs() vẫn export DWG được mà không cần view on-screen.
                FileLogger.Log(LOG_PREFIX, $"  Bước 1/4: Đang mở file IDW (OpenVisible=false)...");
                drawingDoc = invApp.Documents.Open(idwPath, false);

                // Trích xuất iProperties từ Referenced Model (IPT/IAM) — chỗ chứa PN/Mass thật.
                // Drawing iProperties thường rỗng — chỉ fallback khi không tìm thấy model ref.
                FileLogger.Log(LOG_PREFIX, $"  Bước 2/4: Đang trích xuất iProperties từ model...");
                dynamic modelDoc = GetReferencedModel(invApp, drawingDoc, idwPath, openedModelDocs);
                if (modelDoc != null)
                    FileLogger.Log(LOG_PREFIX, "    Đã tìm thấy Referenced Model.");
                else
                    FileLogger.Log(LOG_PREFIX,
                        "    CẢNH BÁO: Không tìm thấy model (.ipt/.iam) — fallback đọc iProperties của chính bản vẽ. " +
                        "Part Number ra sẽ là của .idw, KHÔNG phải của chi tiết.");
                metadata = ExtractIProperties(modelDoc ?? drawingDoc);
                // Đánh dấu để pipeline biết property đang là của BẢN VẼ, cần tra lại model trên Vault.
                metadata.ModelNotResolved = (modelDoc == null);

                // Trích xuất drawing views — áp dụng view scale để ra tọa độ model mm
                FileLogger.Log(LOG_PREFIX, $"  Bước 3/4: Đang trích xuất Drawing Views...");
                metadata.Views = ExtractDrawingViews(drawingDoc);

                // Export DWG
                FileLogger.Log(LOG_PREFIX, $"  Bước 4/4: Đang export DWG tới {dwgOutputPath}...");
                ExportIdwToDwg(invApp, drawingDoc, dwgOutputPath);

                // Lưu metadata ra JSON (audit trail + tương thích với external tool)
                string json = JsonConvert.SerializeObject(metadata, Formatting.Indented);
                File.WriteAllText(jsonOutputPath, json);
                FileLogger.Log(LOG_PREFIX, $"  Đã lưu JSON: {jsonOutputPath}");
            }
            finally
            {
                // Đóng các model TỰ MỞ TRƯỚC drawing — đóng drawing trước có thể kéo theo unload model
                // và Close() sau đó gọi lên ref đã chết.
                foreach (dynamic modelDoc in openedModelDocs)
                {
                    try
                    {
                        modelDoc.Close(true);   // true = skip save
                        Marshal.ReleaseComObject(modelDoc);
                    }
                    catch (System.Exception ex)
                    {
                        FileLogger.LogException(LOG_PREFIX, "đóng model tự mở (non-fatal)", ex);
                    }
                }
                openedModelDocs.Clear();

                // Đóng document không lưu
                if (drawingDoc != null)
                {
                    try
                    {
                        drawingDoc.Close(true); // true = skip save
                        Marshal.ReleaseComObject(drawingDoc);
                    }
                    catch (COMException comEx) when (
                        comEx.HResult == unchecked((int)0x80010114) ||    // "The requested object does not exist"
                        comEx.HResult == unchecked((int)0x800706BA))       // "The RPC server is unavailable"
                    {
                        // Benign — Inventor tự unload document sau SaveAs; Close() gọi lên ref đã chết.
                        FileLogger.Log(LOG_PREFIX, $"  IDW document đã tự unload (benign COM 0x{comEx.HResult:X8}).");
                    }
                    catch (System.Exception ex)
                    {
                        FileLogger.LogException(LOG_PREFIX, "đóng IDW", ex);
                    }
                }
            }

            return new ExtractedIdw
            {
                SourceIdwName = Path.GetFileName(idwPath),
                DwgPath = dwgOutputPath,
                Metadata = metadata
            };
        }

        /// <summary>Đuôi file model — nơi chứa Part Number / Mass thật (bản vẽ .idw thì không).</summary>
        private static readonly string[] ModelExtensions = { ".ipt", ".iam" };

        /// <summary>
        /// Tìm model (IPT/IAM) của bản vẽ để đọc iProperties.
        /// Thử LẦN LƯỢT 4 đường vì `ReferencedDocument` chỉ trả về document ĐANG ĐƯỢC NẠP — mở .idw
        /// local mà model không nằm trong workspace/project của Inventor thì nó luôn null, và trước đây
        /// tool im lặng rơi về đọc iProperties của chính .idw (ra Part Number của bản vẽ, không phải
        /// của chi tiết — đúng lỗi user gặp).
        ///   1. `drawingDoc.ReferencedDocuments` — model đã nạp sẵn.
        ///   2. `view.ReferencedDocumentDescriptor.ReferencedDocument` — cách cũ, giữ lại.
        ///   3. Đường dẫn model lấy từ `ReferencedFileDescriptor.FullFileName` rồi TỰ MỞ.
        ///   4. File model CÙNG TÊN nằm cạnh .idw (CAS-xxxxxxx.ipt / .iam) rồi tự mở.
        /// Document nào hàm này TỰ MỞ sẽ được thêm vào <paramref name="openedByUs"/> để caller đóng lại.
        /// </summary>
        private dynamic GetReferencedModel(dynamic invApp, dynamic drawingDoc, string idwPath, List<dynamic> openedByUs)
        {
            // --- 1. Model đã nạp sẵn cùng drawing ---
            try
            {
                foreach (dynamic refDoc in drawingDoc.ReferencedDocuments)
                {
                    if (refDoc == null) continue;
                    string full = SafeFullFileName(refDoc);
                    if (IsModelFile(full))
                    {
                        FileLogger.Log(LOG_PREFIX, $"    Model: lấy từ ReferencedDocuments — {Path.GetFileName(full)}");
                        return refDoc;
                    }
                }
            }
            catch (System.Exception ex) { FileLogger.LogException(LOG_PREFIX, "GetReferencedModel/ReferencedDocuments (non-fatal)", ex); }

            // --- 2. Theo từng drawing view (cách cũ) ---
            try
            {
                foreach (dynamic sheet in drawingDoc.Sheets)
                {
                    foreach (dynamic view in sheet.DrawingViews)
                    {
                        try
                        {
                            dynamic descriptor = view.ReferencedDocumentDescriptor;
                            if (descriptor == null) continue;
                            dynamic refDoc = descriptor.ReferencedDocument;
                            if (refDoc != null)
                            {
                                FileLogger.Log(LOG_PREFIX, $"    Model: lấy từ DrawingView — {Path.GetFileName(SafeFullFileName(refDoc))}");
                                return refDoc;
                            }
                        }
                        catch { /* view không có ref doc — next */ }
                    }
                }
            }
            catch (System.Exception ex) { FileLogger.LogException(LOG_PREFIX, "GetReferencedModel/DrawingViews (non-fatal)", ex); }

            // --- 3. Có đường dẫn model nhưng chưa nạp → tự mở ---
            try
            {
                foreach (dynamic sheet in drawingDoc.Sheets)
                {
                    foreach (dynamic view in sheet.DrawingViews)
                    {
                        string modelPath = null;
                        try { modelPath = view.ReferencedDocumentDescriptor.ReferencedFileDescriptor.FullFileName as string; }
                        catch { }

                        if (!IsModelFile(modelPath) || !File.Exists(modelPath)) continue;

                        dynamic opened = TryOpenModel(invApp, modelPath, openedByUs);
                        if (opened != null)
                        {
                            FileLogger.Log(LOG_PREFIX, $"    Model: tự mở theo đường dẫn trong bản vẽ — {Path.GetFileName(modelPath)}");
                            return opened;
                        }
                    }
                }
            }
            catch (System.Exception ex) { FileLogger.LogException(LOG_PREFIX, "GetReferencedModel/FileDescriptor (non-fatal)", ex); }

            // --- 4. Model CÙNG TÊN nằm cạnh .idw ---
            try
            {
                string dir = Path.GetDirectoryName(idwPath);
                string baseName = Path.GetFileNameWithoutExtension(idwPath);
                foreach (string ext in ModelExtensions)
                {
                    string candidate = Path.Combine(dir ?? "", baseName + ext);
                    if (!File.Exists(candidate)) continue;

                    dynamic opened = TryOpenModel(invApp, candidate, openedByUs);
                    if (opened != null)
                    {
                        FileLogger.Log(LOG_PREFIX, $"    Model: dùng file CÙNG TÊN cạnh bản vẽ — {Path.GetFileName(candidate)}");
                        return opened;
                    }
                }
            }
            catch (System.Exception ex) { FileLogger.LogException(LOG_PREFIX, "GetReferencedModel/SameName (non-fatal)", ex); }

            return null;
        }

        /// <summary>Mở 1 model file ẩn; ghi vào <paramref name="openedByUs"/> để caller đóng lại. Null nếu mở lỗi.</summary>
        private dynamic TryOpenModel(dynamic invApp, string modelPath, List<dynamic> openedByUs)
        {
            try
            {
                dynamic doc = invApp.Documents.Open(modelPath, false);   // false = không hiện cửa sổ
                if (doc != null) openedByUs?.Add(doc);
                return doc;
            }
            catch (System.Exception ex)
            {
                FileLogger.LogException(LOG_PREFIX, $"TryOpenModel '{Path.GetFileName(modelPath)}' (non-fatal)", ex);
                return null;
            }
        }

        /// <summary>FullFileName của document, rỗng nếu không đọc được (document đã chết/chưa lưu).</summary>
        private static string SafeFullFileName(dynamic doc)
        {
            try { return doc.FullFileName as string ?? ""; }
            catch { return ""; }
        }

        private static bool IsModelFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            foreach (string ext in ModelExtensions)
                if (path.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
