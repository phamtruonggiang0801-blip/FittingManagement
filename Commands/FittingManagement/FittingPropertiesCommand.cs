using System;
using System.Collections.Generic;
using System.Diagnostics;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement.Properties;
using MCG_FittingManagement.Utilities.FittingManagement;
using MCG_FittingManagement.Views.FittingManagement;
using Exception = System.Exception;

namespace MCG_FittingManagement.Commands.FittingManagement
{
    /// <summary>
    /// Lệnh cho nút "Select Object" ở tab Properties: chọn 1 đối tượng → đọc toàn bộ properties,
    /// Xrecord và entry NOD của nó → đổ lên palette.
    /// Command KHÔNG chứa logic, chỉ điều phối pick + gọi Service (CLAUDE.md §6).
    /// </summary>
    public class FittingPropertiesCommand
    {
        private const string LOG_PREFIX = "[FittingPropertiesCommand]";

        [CommandMethod("MCG_GetFittingProperties", CommandFlags.Modal)]
        public void GetFittingProperties()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;

            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu lệnh MCG_GetFittingProperties...");

            try
            {
                var opts = new PromptEntityOptions("\nSelect an object to inspect: ");
                opts.AllowNone = false;
                PromptEntityResult res = ed.GetEntity(opts);

                if (res.Status != PromptStatus.OK)
                {
                    Debug.WriteLine($"{LOG_PREFIX} User huỷ chọn (status={res.Status}).");
                    return;
                }

                IFittingPropertiesService service = new FittingPropertiesService();
                List<PropertyEntry> rows = service.Inspect(doc.Database, res.ObjectId);

                // Đổ lên palette nếu tab Properties đang tồn tại; nếu palette chưa mở thì vẫn có
                // kết quả tóm tắt ở command line để không mất công chọn lại.
                PropertiesView.PushResult(rows);

                int warnings = rows.FindAll(r => r.IsWarning).Count;
                ed.WriteMessage($"\nRead {rows.Count} propert(ies).");
                if (warnings > 0)
                    ed.WriteMessage($"\n{warnings} WARNING(S) — see the \"RECONCILIATION\" section on the Properties tab.");

                Debug.WriteLine($"{LOG_PREFIX} Lệnh hoàn thành THÀNH CÔNG.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {FittingErrorText.Describe(ex)}");
                ed.WriteMessage($"\nError: {FittingErrorText.Describe(ex)}");
            }
        }
    }
}
