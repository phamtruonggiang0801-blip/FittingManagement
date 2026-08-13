using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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

                bool isCluster = batch.Mode == FittingInsertMode.Cluster;
                string label = isCluster ? "Fitting" : "Table";

                if (batches.Count > 1)
                    ed.WriteMessage($"\n--- {label} {drawn + 1} of {batches.Count}: {batch.Title} ---");

                try
                {
                    // Cluster KHÔNG nhận điểm chèn dựng sẵn — user chốt: hỏi điểm chèn RIÊNG cho
                    // từng fitting, không nối chuỗi như bảng Hull→Panel.
                    FittingTableInsertResult res = isCluster
                        ? service.InsertFittingCluster(batch.Items)
                        : service.InsertFittingTable(batch.Items, batch.Title, nextPoint);

                    // User bấm ESC ⇒ dừng hẳn, đừng vẽ/chèn những batch còn lại ở đâu đó.
                    if (res == null)
                    {
                        ed.WriteMessage("\nCancelled.");
                        break;
                    }

                    drawn++;
                    last = res;

                    // Ép AutoCAD vẽ ra màn hình NGAY sau mỗi batch — không đợi cả lệnh xong. Trước
                    // đây thiếu dòng này nên khi Insert nhiều cụm/bảng, không gì hiện ra cho tới khi
                    // user pick xong ĐIỂM CUỐI CÙNG (bug đã báo — tưởng lệnh treo, chỉ là màn hình
                    // chưa được yêu cầu vẽ lại giữa hai lần GetPoint liên tiếp trong cùng 1 command).
                    ed.UpdateScreen();

                    // Chuỗi điểm chèn tự động (bảng kế sát mép phải, cùng cao độ) CHỈ áp dụng cho
                    // bảng — cụm rời luôn hỏi điểm chèn độc lập nên không có gì để nối chuỗi.
                    if (!isCluster)
                    {
                        nextPoint = new Point3d(
                            res.InsertPointX + res.TableWidth + FittingManagementService.TABLE_GAP,
                            res.InsertPointY,
                            res.InsertPointZ);
                    }
                }
                catch (Exception ex)
                {
                    // Một batch hỏng KHÔNG được chặn batch còn lại — thứ trước đã nằm trên bản vẽ,
                    // bắt làm lại từ đầu là mất công vô ích.
                    Debug.WriteLine($"{LOG_PREFIX} LỖI khi chèn '{batch.Title}': {ex.Message}");
                    Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                    ed.WriteMessage($"\nCould not insert '{batch.Title}': {FittingErrorText.Describe(ex)}");
                }
            }

            // Vẽ/chèn xong TẤT CẢ mới zoom — zoom giữa chừng không còn ý nghĩa vì user đâu phải
            // pick nữa. Cluster không có công thức bố cục chung (mỗi cái ở một chỗ user tự chọn)
            // nên chỉ zoom tới cái CUỐI CÙNG; bảng thì zoom bao trọn cả chuỗi như trước.
            if (last != null && last.HasBounds)
            {
                bool allClusters = batches.All(b => b.Mode == FittingInsertMode.Cluster);
                if (allClusters) ZoomToOne(ed, last);
                else ZoomToAll(ed, batches.Count, last);
            }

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
        /// <summary>Đưa khung nhìn về ĐÚNG MỘT cụm/bảng vừa chèn — dùng cho chuỗi toàn Cluster.</summary>
        private static void ZoomToOne(Editor ed, FittingTableInsertResult res)
        {
            const double PADDING = 1.3;

            try
            {
                double size = Math.Max(res.TableWidth, res.TableHeight) * PADDING;
                var center = new Point2d(
                    res.InsertX + res.TableWidth / 2.0,
                    res.InsertY - res.TableHeight / 2.0);

                using (ViewTableRecord view = ed.GetCurrentView())
                {
                    view.CenterPoint = center;
                    view.Width = size;
                    view.Height = size;
                    ed.SetCurrentView(view);
                }

                // KHÔNG gọi ed.Regen() — Regen tính lại toàn bộ display list của CẢ bản vẽ (mọi
                // entity, không riêng bảng vừa vẽ), cực chậm trên bản vẽ nặng (bug đã báo). Đổi
                // viewport bằng SetCurrentView() rồi UpdateScreen() là đủ để hiện đúng khung nhìn
                // mới — entity vừa vẽ/xoá đã tự có trong display list ngay khi transaction commit,
                // không cần Regen mới hiện ra.
                ed.UpdateScreen();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} Không zoom tới cụm vừa chèn: {ex.Message}");
            }
        }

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

                // KHÔNG gọi ed.Regen() — Regen tính lại toàn bộ display list của CẢ bản vẽ (mọi
                // entity, không riêng bảng vừa vẽ), cực chậm trên bản vẽ nặng (bug đã báo). Đổi
                // viewport bằng SetCurrentView() rồi UpdateScreen() là đủ để hiện đúng khung nhìn
                // mới — entity vừa vẽ/xoá đã tự có trong display list ngay khi transaction commit,
                // không cần Regen mới hiện ra.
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
