using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement.Import;
using MCG_FittingManagement.Services.FittingManagement.Position;
using MCG_FittingManagement.Services.FittingManagement.Scan;
using MCG_FittingManagement.Utilities.FittingManagement;
using Exception = System.Exception;
// File này dùng MessageBox (WPF) nên phải kéo cả System.Windows vào — mà 'Application' tồn tại ở
// CẢ System.Windows lẫn Autodesk.AutoCAD.ApplicationServices ⇒ CS0104. Đặt alias để chỉ rõ.
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using MessageBox = System.Windows.MessageBox;

namespace MCG_FittingManagement.Commands.FittingManagement
{
    /// <summary>
    /// "Add from CAD" theo kiến trúc mới: pick block trên bản vẽ → ghi <see cref="FittingRecord"/>
    /// vào NOD catalog + Xrecord trên block (KHÔNG còn ghi FittingCatalog.json).
    ///
    /// Tái dùng <c>PickFeaturesFromCad()</c> sẵn có để đọc thuộc tính block — phần đó đã chạy ổn
    /// định, viết lại chỉ tạo thêm rủi ro. Command KHÔNG chứa logic, chỉ điều phối (CLAUDE.md §6).
    ///
    /// Quy trình pick → PHÂN LOẠI → hỏi user → tra Vault → ghi. Bước phân loại là bắt buộc:
    /// tra Vault là thao tác mạng chậm, quét lại toàn bộ mỗi lần Add vừa lãng phí vừa ghi đè im
    /// lặng dữ liệu user đã có. Xem <see cref="IFittingRecordWriter.Classify"/>.
    /// </summary>
    public class FittingAddFromCadCommand
    {
        private const string LOG_PREFIX = "[FittingAddFromCadCommand]";

        [CommandMethod("MCG_AddFittingFromCad", CommandFlags.Modal)]
        public void AddFittingFromCad()
        {
            Document doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Editor ed = doc.Editor;

            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu lệnh MCG_AddFittingFromCad...");

            try
            {
                var pickService = new FittingManagementService();
                List<CatalogItem> picked = pickService.PickFeaturesFromCad();

                if (picked == null || picked.Count == 0)
                {
                    ed.WriteMessage("\nNothing was added.");
                    return;
                }

                IFittingRecordWriter writer = new FittingRecordWriter();
                FittingWriteScope scope = writer.Classify(doc.Database, picked);

                // Nhóm BOM đích do checkbox Hull/Panel trên palette quyết định. Phải chốt TRƯỚC
                // khi ghi, và huỷ nếu user không chọn — ghi fitting vào nhóm đoán bừa thì nó rơi
                // khỏi bảng BOM mà không ai biết.
                //
                // CHỈ hỏi khi thật sự cần: block mang sẵn dữ liệu (CarriedItems) đã có nhóm đi
                // theo Xrecord rồi, bắt user chọn lại vừa thừa vừa dễ đổi nhầm nhóm của nó.
                // Block mang sẵn nhóm BOM (Xrecord/attribute) thì KHÔNG hỏi và KHÔNG ghi đè nhóm của
                // nó — chỉ những block chưa có nhóm mới cần user chốt.
                var needBomType = scope.NewItems
                    .Concat(scope.ExistingItems)
                    .Concat(scope.CarriedItems.Where(i => string.IsNullOrWhiteSpace(i.BomType)))
                    .ToList();

                if (needBomType.Count > 0)
                {
                    string bomTarget = ResolveBomTarget();
                    if (string.IsNullOrEmpty(bomTarget))
                    {
                        ed.WriteMessage("\nCancelled — no group (Hull / Panel) chosen for the new fittings.");
                        return;
                    }

                    foreach (CatalogItem item in needBomType) item.BomType = bomTarget;
                }

                // ---- Hỏi user, dựa trên phân loại ----
                bool scanVaultForNew = AskScanVaultForNew(scope);

                ExistingChoice existingChoice = AskWhatToDoWithExisting(scope);
                if (existingChoice == ExistingChoice.CancelAll)
                {
                    ed.WriteMessage("\nCancelled — no fitting was added.");
                    return;
                }

                // ---- Dựng danh sách thực sự sẽ ghi ----
                // Mọi block chưa có trong Fitting Manager đều được ghi; chỉ khác ở chỗ có tra Vault
                // trước hay không — đúng 2 nhánh Yes/No của câu hỏi vừa rồi.
                var toWrite = new List<CatalogItem>(NotInCatalog(scope));
                var toEnrich = new List<CatalogItem>();

                if (scanVaultForNew) toEnrich.AddRange(NotInCatalog(scope));

                if (existingChoice == ExistingChoice.ReAddAndSync)
                {
                    toWrite.AddRange(scope.ExistingItems);
                    toEnrich.AddRange(scope.ExistingItems);
                }

                if (toWrite.Count == 0)
                {
                    ed.WriteMessage("\nNothing left to add — every block is already in the catalog.");
                    return;
                }

                // ---- Tra Vault ----
                // Vault hỏng/không thấy CAS ⇒ trả 0 và vẫn đi tiếp, KHÔNG chặn luồng Add from CAD.
                // PickFeaturesFromCad chỉ đọc attribute CÓ SẴN trên block, mà block thực tế thường
                // KHÔNG mang sẵn PART_NUMBER — bỏ bước này thì mọi cột ngoài File Name đều trống.
                int enriched = 0;
                if (toEnrich.Count > 0)
                {
                    try
                    {
                        enriched = pickService.EnrichItemsFromVault(toEnrich);
                    }
                    catch (Exception vex)
                    {
                        Debug.WriteLine($"{LOG_PREFIX} Tra Vault lỗi (bỏ qua): {vex.Message}");
                        ed.WriteMessage($"\nWarning: Vault lookup failed ({vex.Message}). Some data may be missing.");
                    }
                }

                // ---- Ghi ----
                FittingWriteResult result = writer.Write(doc.Database, toWrite);

                // Chấm dấu ● vàng cho dòng bị ghi đè. Đánh dấu SAU khi ghi, nhưng grid nạp lại
                // bằng sự kiện bắn ra TRONG lúc ghi ⇒ phải chủ động báo lại lần nữa bên dưới.
                if (result.ReAddedBlockGuids.Count > 0)
                {
                    FittingReAddMarker.Mark(result.ReAddedBlockGuids);
                    FittingDataChangedNotifier.Notify();
                }

                // ---- Auto-number fitting Panel MỚI THÊM còn thiếu Position (user chốt 2026-08-13) ----
                // CHỈ nhóm Panel/Equipment — Hull vẫn phải tự tay đánh số (spec gốc mục 4.2 chỉ nói
                // riêng Equipment; Hull không có yêu cầu này). onlyEmpty=true nên KHÔNG đụng tới
                // fitting Panel nào đã có Position từ trước, chỉ điền chỗ trống bắt đầu từ 001.
                //
                // Phải QUÉT LẠI ngay sau khi ghi để có FittingGroup đã gom nhóm mới nhất —
                // PlanAutoNumber nhận IList<FittingGroup>, không nhận CatalogItem thô.
                int autoNumbered = 0;
                try
                {
                    FittingScanResult freshScan = new FittingScanService().Scan(doc.Database);
                    List<FittingGroup> panelGroups = freshScan.Groups
                        .Where(g => FittingBomType.Normalize(g.BomType) == FittingBomType.Equipment)
                        .ToList();

                    PositionPlan autoPlan = new FittingPositionService()
                        .PlanAutoNumber(panelGroups, startFrom: 1, digits: 3, onlyEmpty: true);

                    if (autoPlan.IsValid && autoPlan.Changes.Count > 0)
                        autoNumbered = new FittingPositionService().Apply(doc.Database, autoPlan);
                }
                catch (Exception autoEx)
                {
                    // Chỉ là tiện ích phụ — lỗi ở đây KHÔNG được làm hỏng việc Add đã ghi thành công.
                    Debug.WriteLine($"{LOG_PREFIX} Auto-number Panel LỖI (bỏ qua): {autoEx.Message}");
                }

                string carried = scope.HasCarried
                    ? $", {scope.CarriedItems.Count} block(s) carried their data from another drawing"
                    : "";
                string autoNote = autoNumbered > 0 ? $", {autoNumbered} Panel fitting(s) auto-numbered from 001" : "";

                ed.WriteMessage($"\nAdded {result.Written} view block(s) to this drawing's catalog " +
                                $"({enriched} item(s) got data from Vault{carried}, " +
                                $"{result.ReAddedBlockGuids.Count} block(s) re-added{autoNote}).");
                ed.WriteMessage("\nPress Scan on the palette to see them, or use the Properties tab to inspect the data.");

                Debug.WriteLine($"{LOG_PREFIX} Lệnh hoàn thành THÀNH CÔNG — {result.Written} record, " +
                                $"{enriched} enriched, {result.ReAddedBlockGuids.Count} re-add.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {FittingErrorText.Describe(ex)}");
                Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                ed.WriteMessage($"\nError: {FittingErrorText.Describe(ex)}");
            }
        }

        #region Hỏi user

        /// <summary>
        /// Chốt nhóm BOM cho fitting mới.
        ///
        /// Tick ĐÚNG MỘT trong hai checkbox Hull/Panel ⇒ dùng luôn, không hỏi (đây là cách dùng
        /// thường ngày). Tick cả hai hoặc bỏ tick cả hai ⇒ không suy ra được ý user, phải hỏi.
        /// Trả rỗng nghĩa là user huỷ.
        /// </summary>
        private static string ResolveBomTarget()
        {
            string fromFilter = FittingAddTarget.Current;
            if (!string.IsNullOrEmpty(fromFilter)) return fromFilter;

            MessageBoxResult answer = MessageBox.Show(
                "Both filters are on (or neither is), so the group for the new fittings is unclear.\n\n" +
                "Which group should they go to?\n\n" +
                "[Yes]    Fittings In Hull\n" +
                "[No]     Fittings In Panel\n" +
                "[Cancel] Cancel, add nothing\n\n" +
                "Tip: tick only ONE of the two checkboxes on the palette and you will not be asked again.",
                "Which group?",
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question);

            switch (answer)
            {
                case MessageBoxResult.Yes: return FittingBomType.Hull;
                case MessageBoxResult.No: return FittingBomType.Equipment;
                default: return "";
            }
        }

        /// <summary>Lựa chọn của user với các block ĐÃ CÓ trong catalog.</summary>
        private enum ExistingChoice
        {
            /// <summary>Không có block nào đã tồn tại — không cần hỏi.</summary>
            Nothing,
            /// <summary>Add lại và đồng bộ dữ liệu Vault (ghi đè).</summary>
            ReAddAndSync,
            /// <summary>Bỏ qua các block đã có, chỉ thêm block mới.</summary>
            SkipExisting,
            /// <summary>Huỷ toàn bộ thao tác.</summary>
            CancelAll
        }

        /// <summary>
        /// Block CHƯA có trong Fitting Manager — hỏi có tra Vault không.
        ///
        /// Gộp <c>NewItems</c> (không có dữ liệu ở đâu cả) và <c>CarriedItems</c> (đã mang sẵn dữ
        /// liệu trong Xrecord hoặc attribute) vào MỘT câu hỏi: với user thì cả hai đều là "chưa có
        /// trong Fitting Manager", chia làm 2 hộp thoại chỉ gây rối (user chốt 2026-08-14K —
        /// *"chỉ còn 2 trường hợp"*).
        ///
        /// Nói rõ bao nhiêu block ĐÃ CÓ SẴN dữ liệu để user biết bấm [No] không có nghĩa là bảng
        /// sẽ trống — thông điệp cũ ghi "the data columns will be empty" là sai với nhóm này.
        /// </summary>
        private static bool AskScanVaultForNew(FittingWriteScope scope)
        {
            List<CatalogItem> pending = NotInCatalog(scope);
            if (pending.Count == 0) return false;

            int withData = scope.CarriedItems.Count;
            string dataNote = withData > 0
                ? $"\n{withData} of them already carry data on the block itself.\n"
                : "";

            MessageBoxResult answer = MessageBox.Show(
                $"{pending.Count} block(s) are NOT in the Fitting Manager yet:\n\n" +
                Preview(pending) + "\n" + dataNote + "\n" +
                "Look up Vault for Part Complete ID / Name / Description?\n\n" +
                "[Yes] Look up Vault\n" +
                "[No]  Add them now with whatever data they already have",
                "Not in the Fitting Manager yet",
                MessageBoxButton.YesNo, MessageBoxImage.Question);

            return answer == MessageBoxResult.Yes;
        }

        /// <summary>
        /// Block ĐÃ CÓ trong Fitting Manager — chỉ còn một câu: ghi đè hay không.
        /// </summary>
        private static ExistingChoice AskWhatToDoWithExisting(FittingWriteScope scope)
        {
            if (!scope.HasExisting) return ExistingChoice.Nothing;

            MessageBoxResult answer = MessageBox.Show(
                $"{scope.ExistingItems.Count} block(s) are ALREADY in the Fitting Manager:\n\n" +
                Preview(scope.ExistingItems) + "\n\n" +
                "Overwrite them?\n\n" +
                "[Yes]    Overwrite — re-read from Vault and replace the existing data\n" +
                "[No]     Leave them as they are, add only the rest\n" +
                "[Cancel] Cancel everything, add nothing",
                "Already in the Fitting Manager",
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question);

            switch (answer)
            {
                case MessageBoxResult.Yes: return ExistingChoice.ReAddAndSync;
                case MessageBoxResult.No: return ExistingChoice.SkipExisting;
                default: return ExistingChoice.CancelAll;
            }
        }

        /// <summary>Mọi block chưa có trong Fitting Manager — dù đã mang sẵn dữ liệu hay chưa.</summary>
        private static List<CatalogItem> NotInCatalog(FittingWriteScope scope)
            => scope.NewItems.Concat(scope.CarriedItems).ToList();

        /// <summary>
        /// Liệt kê tên block cho hộp thoại, cắt bớt khi quá dài — pick 50 block mà đổ hết ra
        /// thì hộp thoại cao quá màn hình, user không thấy nút bấm.
        /// </summary>
        private static string Preview(List<CatalogItem> items)
        {
            const int MAX_SHOWN = 8;

            List<string> names = items.Select(i => i.BlockName).Take(MAX_SHOWN).ToList();
            string text = "  • " + string.Join("\n  • ", names);

            int rest = items.Count - names.Count;
            return rest > 0 ? text + $"\n  … and {rest} more" : text;
        }

        #endregion
    }
}
