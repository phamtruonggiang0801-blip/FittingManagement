using System;
using System.Collections.Generic;
using System.Diagnostics;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement.Import;
using Exception = System.Exception;

namespace MCG_FittingManagement.Commands.FittingManagement
{
    /// <summary>
    /// "Add from CAD" theo kiến trúc mới: pick block trên bản vẽ → ghi <see cref="FittingRecord"/>
    /// vào NOD catalog + Xrecord trên block (KHÔNG còn ghi FittingCatalog.json).
    ///
    /// Tái dùng <c>PickFeaturesFromCad()</c> sẵn có để đọc thuộc tính block — phần đó đã chạy ổn
    /// định, viết lại chỉ tạo thêm rủi ro. Command KHÔNG chứa logic, chỉ điều phối (CLAUDE.md §6).
    /// </summary>
    public class FittingAddFromCadCommand
    {
        private const string LOG_PREFIX = "[FittingAddFromCadCommand]";

        [CommandMethod("MCG_AddFittingFromCad", CommandFlags.Modal)]
        public void AddFittingFromCad()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;

            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu lệnh MCG_AddFittingFromCad...");

            try
            {
                var pickService = new FittingManagementService();
                List<CatalogItem> picked = pickService.PickFeaturesFromCad();

                if (picked == null || picked.Count == 0)
                {
                    ed.WriteMessage("\nKhông có đối tượng nào được thêm.");
                    return;
                }

                // Tra Vault theo mã CAS trong tên block để điền Part Number / Title / Description...
                // BẮT BUỘC phải có bước này: PickFeaturesFromCad chỉ đọc được attribute CÓ SẴN trên
                // block, mà block trong bản vẽ thực tế thường KHÔNG mang sẵn PART_NUMBER — bỏ bước
                // này thì mọi cột ngoài File Name đều trống.
                // Vault hỏng/không thấy CAS ⇒ trả 0 và vẫn đi tiếp, KHÔNG chặn luồng Add from CAD.
                int enriched = 0;
                try
                {
                    enriched = pickService.EnrichItemsFromVault(picked);
                }
                catch (Exception vex)
                {
                    Debug.WriteLine($"{LOG_PREFIX} Tra Vault lỗi (bỏ qua): {vex.Message}");
                    ed.WriteMessage($"\nCảnh báo: không tra được Vault ({vex.Message}). Dữ liệu có thể thiếu.");
                }

                IFittingRecordWriter writer = new FittingRecordWriter();
                int written = writer.Write(doc.Database, picked);

                ed.WriteMessage($"\nĐã thêm {written} view block vào catalog của bản vẽ " +
                                $"({enriched} item lấy được dữ liệu từ Vault).");
                ed.WriteMessage("\nDùng Scan Fitting Table trên palette để xem, hoặc tab Properties để soi dữ liệu.");

                Debug.WriteLine($"{LOG_PREFIX} Lệnh hoàn thành THÀNH CÔNG — {written} record, {enriched} enriched.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {ex.Message}");
                ed.WriteMessage($"\nLỗi: {ex.Message}");
            }
        }
    }
}
