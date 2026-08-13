using System;
using System.Diagnostics;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement.Scan;
using MCG_FittingManagement.Utilities.FittingManagement;
using Exception = System.Exception;

namespace MCG_FittingManagement.Commands.FittingManagement
{
    /// <summary>
    /// Lệnh chạy Scan Fitting Table từ command line — cùng service mà nút "Scan Fitting Table"
    /// trên tab Fitting Manager sẽ gọi (phase 5). Giữ lại sau khi có UI để chẩn đoán nhanh.
    /// Command KHÔNG chứa logic, chỉ gọi Service (CLAUDE.md §6).
    /// </summary>
    public class FittingScanCommand
    {
        private const string LOG_PREFIX = "[FittingScanCommand]";

        [CommandMethod("MCG_ScanFittingTable", CommandFlags.Modal)]
        public void ScanFittingTable()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu lệnh MCG_ScanFittingTable...");

            try
            {
                IFittingScanService service = new FittingScanService();
                FittingScanResult result = service.ScanActiveDocument();

                // Cache theo ĐÚNG bản vẽ vừa scan, không phải một ô toàn cục.
                FittingDocumentState.For(doc).ScanResult = result;

                ed.WriteMessage($"\n=== Scan Fitting Table ===");
                ed.WriteMessage($"\nFittings   : {result.Groups.Count}");
                ed.WriteMessage($"\nView blocks: {result.Records.Count}");
                if (result.ReconciledCount > 0)
                    ed.WriteMessage($"\nRegistered into the catalog: {result.ReconciledCount} block(s) from another drawing.");

                if (result.Groups.Count == 0)
                {
                    ed.WriteMessage("\nThis drawing has no fittings yet. Use Import from Inventor or Add from CAD.");
                }
                else
                {
                    foreach (FittingGroup g in result.Groups)
                    {
                        string pos = string.IsNullOrWhiteSpace(g.Position) ? "--" : g.Position;
                        ed.WriteMessage($"\n  [{pos}] {g.FileName}  |  {g.PartCompleteId}  |  {g.Name}" +
                                        $"  ({g.ViewCount} view: {g.ViewTypeSummary})");
                    }
                }

                Debug.WriteLine($"{LOG_PREFIX} Lệnh hoàn thành THÀNH CÔNG.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {ex.Message}");
                ed.WriteMessage($"\nLỗi khi scan: {ex.Message}");
            }
        }
    }
}
