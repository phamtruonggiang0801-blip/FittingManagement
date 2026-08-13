using System;
using System.Collections.Generic;
using System.Diagnostics;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;
using Exception = System.Exception;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MCG_FittingManagement.Commands.FittingManagement
{
    /// <summary>
    /// Vẽ Fitting Table ra bản vẽ theo yêu cầu đang chờ trong <see cref="FittingInsertRequest"/>.
    ///
    /// Tồn tại để đưa phần HỎI TƯƠNG TÁC của <c>InsertFittingTable</c> (chọn bảng cũ, chọn điểm
    /// chèn) về đúng ngữ cảnh lệnh AutoCAD — gọi thẳng từ nút trên palette thì prompt bị huỷ giữa
    /// chừng. Xem ghi chú ở <see cref="FittingInsertRequest"/>.
    ///
    /// Command KHÔNG chứa logic, chỉ điều phối (CLAUDE.md §6).
    /// </summary>
    public class FittingInsertTableCommand
    {
        private const string LOG_PREFIX = "[FittingInsertTableCommand]";

        [CommandMethod("MCG_InsertFittingTable", CommandFlags.Modal)]
        public void InsertFittingTable()
        {
            Document doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;

            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu lệnh MCG_InsertFittingTable...");

            if (!FittingInsertRequest.TryTake(out List<FittingInsertBatch> batches))
            {
                ed.WriteMessage("\nNo pending table request. " +
                                "Use the Insert button on the Fitting Management palette.");
                return;
            }

            // CHỈ HỎI ĐIỂM CHÈN MỘT LẦN (user chốt). Bảng đầu hỏi như thường; các bảng sau tự xếp
            // sang phải, cách bảng trước đúng FittingManagementService.TABLE_GAP.
            // Bắt pick lại cho từng bảng vừa phiền vừa dễ đặt lệch hàng nhau.
            var service = new FittingManagementService();
            int drawn = 0;

            Point3d? nextPoint = null;   // null = bảng đầu, để hàm vẽ tự hỏi
            FittingTableInsertResult last = null;

            foreach (FittingInsertBatch batch in batches)
            {
                if (batch?.Items == null || batch.Items.Count == 0) continue;

                if (batches.Count > 1)
                    ed.WriteMessage($"\n--- Table {drawn + 1} of {batches.Count}: {batch.Title} ---");

                try
                {
                    FittingTableInsertResult res = service.InsertFittingTable(batch.Items, batch.Title, nextPoint);

                    // User bấm ESC ở bảng đầu ⇒ dừng hẳn, đừng vẽ những bảng còn lại ở đâu đó.
                    if (res == null)
                    {
                        ed.WriteMessage("\nCancelled.");
                        break;
                    }

                    drawn++;
                    last = res;

                    // Điểm chèn bảng kế: sát mép phải bảng vừa vẽ + khe hở, CÙNG cao độ để hai
                    // bảng thẳng hàng đỉnh.
                    nextPoint = new Point3d(
                        res.InsertPointX + res.TableWidth + FittingManagementService.TABLE_GAP,
                        res.InsertPointY,
                        res.InsertPointZ);
                }
                catch (Exception ex)
                {
                    // Một bảng hỏng KHÔNG được chặn bảng còn lại — bảng trước đã nằm trên bản vẽ,
                    // bắt làm lại từ đầu là mất công vô ích.
                    Debug.WriteLine($"{LOG_PREFIX} LỖI khi vẽ bảng '{batch.Title}': {ex.Message}");
                    Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                    ed.WriteMessage($"\nCould not draw table '{batch.Title}': {FittingErrorText.Describe(ex)}");
                }
            }

            // Vẽ xong TẤT CẢ mới zoom — zoom giữa chừng không còn ý nghĩa vì user đâu phải pick nữa.
            if (last != null && last.HasBounds) ZoomToAll(ed, batches.Count, last);

            Debug.WriteLine($"{LOG_PREFIX} Lệnh hoàn thành — vẽ {drawn}/{batches.Count} bảng.");
        }

        /// <summary>
        /// Đưa khung nhìn bao TRỌN các bảng vừa vẽ.
        ///
        /// <paramref name="last"/> là bảng CUỐI (nằm phải nhất), nên mép trái của cả cụm lùi về
        /// bên trái đúng <c>(số bảng − 1) × (bề rộng + khe hở)</c> — ước lượng đủ tốt vì các bảng
        /// vẽ ra sát nhau theo đúng công thức ở trên.
        ///
        /// Dùng khung VUÔNG theo cạnh lớn: tỉ lệ khung nhìn do viewport quyết định, đặt rộng/cao
        /// riêng thì AutoCAD tự co một chiều và bảng bị cắt mất (đã vấp ở FittingLocatorService).
        /// </summary>
        private static void ZoomToAll(Editor ed, int tableCount, FittingTableInsertResult last)
        {
            const double PADDING = 1.15;

            try
            {
                int extra = Math.Max(0, tableCount - 1);
                double totalWidth = last.TableWidth + extra * (last.TableWidth + FittingManagementService.TABLE_GAP);
                double size = Math.Max(totalWidth, last.TableHeight) * PADDING;

                var center = new Point2d(
                    last.InsertX + last.TableWidth - totalWidth / 2.0,
                    last.InsertY - last.TableHeight / 2.0);

                using (ViewTableRecord view = ed.GetCurrentView())
                {
                    view.CenterPoint = center;
                    view.Width = size;
                    view.Height = size;
                    ed.SetCurrentView(view);
                }

                ed.Regen();
                ed.UpdateScreen();
            }
            catch (Exception ex)
            {
                // Zoom hỏng KHÔNG phải lỗi đáng báo — bảng đã nằm trên bản vẽ rồi.
                Debug.WriteLine($"{LOG_PREFIX} Không zoom tới bảng vừa vẽ: {ex.Message}");
            }
        }
    }
}
