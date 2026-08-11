using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// Import from Drawing — tái sử dụng fitting từ bản vẽ dự án CŨ: chọn 1 file .dwg, tự dò bảng
    /// fitting table vẽ trong đó, dựng lại từng hàng rồi ghi vào FittingCatalog.json của project đang
    /// active (kèm wblock block .dwg ra project folder).
    ///
    /// Vì sao KHÔNG dùng lại parser trong <c>FittingManagementService.TableScan.cs</c>: file đó được đánh
    /// dấu tạm thời và sẽ bị gỡ; ngoài ra nó bắt user quét chọn vùng bảng trong bản vẽ ĐANG MỞ, còn ở đây
    /// phải đọc file .dwg đóng (side database) nên không có selection tương tác. Parser dưới đây tự chứa
    /// và khớp header khoan dung hơn (bỏ qua hoa/thường, dấu chấm, khoảng trắng).
    ///
    /// Quy tắc đã chốt với user:
    ///   - ProjectPosNum KHÔNG import (POS thuộc về từng dự án) — import xong dùng Auto-Assign Pos.
    ///   - Trùng BlockName với item đã có trong project → GIỮ bản hiện có, bỏ qua.
    ///   - Hàng không tìm thấy block trong bản vẽ nguồn → vẫn import metadata, đánh dấu để user biết.
    /// </summary>
    public partial class FittingManagementService
    {
        #region Fields
        /// <summary>Tên cột chuẩn sau khi chuẩn hoá header — khoá dùng để đọc giá trị từng hàng.</summary>
        private const string COL_VAULT = "Vault Name";
        private const string COL_PART = "Part ID";
        private const string COL_XCLASS = "XClass";
        private const string COL_DESC = "Description";
        private const string COL_POS = "Pos Num";
        private const string COL_VIEWS = "Views";
        private const string COL_WEIGHT = "Weight";
        private const string COL_DESIGNER = "Designer";

        /// <summary>Header chuẩn hoá (bỏ hoa/thường, dấu chấm, gạch, khoảng trắng) → tên cột chuẩn.</summary>
        private static readonly Dictionary<string, string> HeaderAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["VAULTNAME"] = COL_VAULT,
            ["FILENAME"] = COL_VAULT,
            ["PARTID"] = COL_PART,
            ["PARTCOMPLETEID"] = COL_PART,
            ["PARTNUMBER"] = COL_PART,
            ["XCLASS"] = COL_XCLASS,
            ["NAME"] = COL_XCLASS,
            ["DESCRIPTION"] = COL_DESC,
            ["POSNUM"] = COL_POS,
            ["POS"] = COL_POS,
            ["VIEWS"] = COL_VIEWS,
            ["VIEW"] = COL_VIEWS,
            // 2 cột cuối của bảng do CHÍNH TOOL sinh ra. Không khai ở đây thì chữ "WEIGHT"/"DESIGNER" của
            // dòng header bị coi là DỮ LIỆU, và giá trị cột Weight ("0 kg") gán tràn sang cột Description.
            // Ta không đọc giá trị 2 cột này, chỉ cần nhận diện để chúng có cột riêng mà "trú".
            ["WEIGHT"] = COL_WEIGHT,
            ["MASS"] = COL_WEIGHT,
            ["DESIGNER"] = COL_DESIGNER,
            ["ORIGINATOR"] = COL_DESIGNER
        };

        /// <summary>
        /// 1 text cell trong bảng — toạ độ đã quy về WCS. Giữ CẢ khung bao ngang (MinX/MaxX) chứ không chỉ
        /// điểm neo: header thường canh GIỮA ô còn dữ liệu canh TRÁI, nên so theo điểm neo sẽ gán lệch cột.
        /// </summary>
        private class ImportTextCell
        {
            public string Text;
            public double X;      // điểm neo (Location/Position)
            public double Y;
            public double MinX;   // khung bao ngang thật của chữ
            public double MaxX;
            public double CenterX => (MinX + MaxX) / 2;
        }

        /// <summary>1 cột của bảng — tên chuẩn + khung bao ngang của Ô HEADER.</summary>
        private class ImportColumn
        {
            public string Name;
            public double MinX;
            public double MaxX;
            public double CenterX => (MinX + MaxX) / 2;
        }

        /// <summary>1 khối bảng (bản vẽ có thể chứa nhiều bảng cạnh nhau theo trục X).</summary>
        private class ImportTableBlock
        {
            public readonly List<ImportColumn> Cols = new List<ImportColumn>();
            public readonly Dictionary<string, double> Columns = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            public double MinX = double.MaxValue;
            public double MaxX = double.MinValue;
            public string BomType = "";
            /// <summary>y (đã round) → (tên cột chuẩn → giá trị)</summary>
            public readonly Dictionary<double, Dictionary<string, string>> Rows = new Dictionary<double, Dictionary<string, string>>();

            public void AddCell(double y, string col, string val)
            {
                if (!Rows.TryGetValue(y, out var d))
                {
                    d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    Rows[y] = d;
                }
                d[col] = val;
            }
        }
        #endregion

        #region Public Methods
        /// <summary>
        /// Quét 1 file .dwg, dò bảng fitting table trong đó và trả về danh sách hàng đọc được.
        /// KHÔNG ghi gì vào catalog — chỉ đọc, để user xem trước rồi mới chọn import.
        /// Nếu <paramref name="dwgPath"/> trùng bản vẽ đang mở thì dùng luôn database sống (tránh
        /// ReadDwgFile trên file đang bị AutoCAD khoá).
        /// </summary>
        public List<ImportedFittingRow> ScanFittingTableFromDrawing(string dwgPath)
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu ScanFittingTableFromDrawing: {dwgPath}");
            FileLogger.Log(LOG_PREFIX, $"=== IMPORT FROM DRAWING: quét bảng trong '{dwgPath}' ===");

            if (string.IsNullOrWhiteSpace(dwgPath) || !File.Exists(dwgPath))
                throw new FileNotFoundException("Drawing file not found.", dwgPath);

            try
            {
                Database liveDb = GetOpenDocumentDatabase(dwgPath);
                List<ImportedFittingRow> rows;

                if (liveDb != null)
                {
                    Debug.WriteLine($"{LOG_PREFIX} File đang mở trong AutoCAD — dùng database sống.");
                    rows = ScanTableFromDatabase(liveDb);
                }
                else
                {
                    using (var sideDb = new Database(false, true))
                    {
                        sideDb.ReadDwgFile(dwgPath, FileShare.Read, allowCPConversion: true, password: "");
                        rows = ScanTableFromDatabase(sideDb);
                    }
                }

                MarkRowsAlreadyInProject(rows);

                FileLogger.Log(LOG_PREFIX,
                    $"IMPORT FROM DRAWING: đọc được {rows.Count} fitting; " +
                    $"{rows.Count(r => r.AlreadyInProject)} đã có trong project, " +
                    $"{rows.Count(r => r.BlockCount == 0)} thiếu block.");
                Debug.WriteLine($"{LOG_PREFIX} ScanFittingTableFromDrawing THÀNH CÔNG — {rows.Count} hàng.");
                return rows;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI ScanFittingTableFromDrawing: {ex.Message}");
                Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                throw;
            }
        }

        /// <summary>
        /// Import các hàng đã chọn vào project đang active: wblock từng block từ bản vẽ nguồn ra
        /// project folder (đặt tên &lt;BlockName&gt;.dwg) rồi merge metadata vào FittingCatalog.json.
        /// Hàng đã có trong project (theo BlockName) được BỎ QUA, không ghi đè.
        /// </summary>
        public ImportResult ImportFittingsFromDrawing(string dwgPath, IList<ImportedFittingRow> rows,
                                                     Func<int, int, string, bool> onProgress = null)
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu ImportFittingsFromDrawing ({rows?.Count ?? 0} hàng)...");
            var result = new ImportResult();
            if (rows == null || rows.Count == 0) return result;

            try
            {
                EnsureActiveProjectFolder();
                if (!Directory.Exists(_libraryFolderPath)) Directory.CreateDirectory(_libraryFolderPath);

                // Khoá BlockName đã có trong catalog — dùng để bỏ qua, KHÔNG ghi đè.
                var existingBlockNames = new HashSet<string>(
                    CatalogJsonStore.Read<CatalogItem>(MasterCatalogPath)
                        .Select(c => c.BlockName).Where(n => !string.IsNullOrEmpty(n)),
                    StringComparer.OrdinalIgnoreCase);

                var toMerge = new List<CatalogItem>();
                int skipped = 0, dwgExported = 0;

                Database liveDb = GetOpenDocumentDatabase(dwgPath);
                if (liveDb != null)
                {
                    BuildCatalogItems(liveDb, rows, existingBlockNames, toMerge, ref skipped, ref dwgExported, result, onProgress);
                }
                else
                {
                    using (var sideDb = new Database(false, true))
                    {
                        sideDb.ReadDwgFile(dwgPath, FileShare.Read, allowCPConversion: true, password: "");
                        BuildCatalogItems(sideDb, rows, existingBlockNames, toMerge, ref skipped, ref dwgExported, result, onProgress);
                    }
                }

                if (toMerge.Count > 0) CatalogJsonStore.MergeItems(MasterCatalogPath, toMerge);

                result.SuccessCount = toMerge.Count;
                result.FailCount = skipped;

                FileLogger.Log(LOG_PREFIX,
                    $"IMPORT FROM DRAWING XONG: ghi {toMerge.Count} item vào catalog, " +
                    $"{dwgExported} file .dwg đã wblock, {skipped} bỏ qua (đã có trong project).");
                Debug.WriteLine($"{LOG_PREFIX} ImportFittingsFromDrawing THÀNH CÔNG.");
                return result;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI ImportFittingsFromDrawing: {ex.Message}");
                Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");
                throw;
            }
        }
        #endregion

        #region Private Methods — ghi catalog
        /// <summary>
        /// Dựng CatalogItem cho từng view block của từng hàng được chọn; wblock block ra project folder.
        /// 1 view = 1 CatalogItem (đúng cấu trúc catalog hiện tại: nhiều view cùng PartNumber).
        /// </summary>
        private void BuildCatalogItems(Database sourceDb, IList<ImportedFittingRow> rows,
                                       HashSet<string> existingBlockNames, List<CatalogItem> toMerge,
                                       ref int skipped, ref int dwgExported, ImportResult result,
                                       Func<int, int, string, bool> onProgress)
        {
            // Wblock đòi database nguồn phải là WorkingDatabase — với side database (file .dwg đóng)
            // thì phải tự trỏ sang, xong trả lại nguyên trạng. Không làm bước này thì Wblock ném lỗi
            // eNotApplicable / eWrongDatabase và toàn bộ block sẽ không xuất được.
            Database previousWorkingDb = HostApplicationServices.WorkingDatabase;
            bool swapped = !ReferenceEquals(previousWorkingDb, sourceDb);
            if (swapped) HostApplicationServices.WorkingDatabase = sourceDb;

            try
            {
                BuildCatalogItemsCore(sourceDb, rows, existingBlockNames, toMerge, ref skipped, ref dwgExported, result, onProgress);
            }
            finally
            {
                if (swapped) HostApplicationServices.WorkingDatabase = previousWorkingDb;
            }
        }

        /// <summary>Phần lõi của <see cref="BuildCatalogItems"/> — chạy khi WorkingDatabase đã đúng.</summary>
        private void BuildCatalogItemsCore(Database sourceDb, IList<ImportedFittingRow> rows,
                                           HashSet<string> existingBlockNames, List<CatalogItem> toMerge,
                                           ref int skipped, ref int dwgExported, ImportResult result,
                                           Func<int, int, string, bool> onProgress)
        {
            // Tổng số block sẽ xử lý — để báo tiến độ "x/y". Wblock + SaveAs mỗi block tốn hàng trăm ms
            // nên với danh sách lớn PHẢI có tiến độ, nếu không cửa sổ đứng im và trông như treo máy.
            int total = rows.Where(r => r != null && r.Selected).Sum(r => r.CatalogBlockNames.Count());
            int done = 0;
            bool cancelled = false;

            using (var tr = sourceDb.TransactionManager.StartTransaction())
            {
                try
                {
                    var bt = (BlockTable)tr.GetObject(sourceDb.BlockTableId, OpenMode.ForRead);
                    string createdDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm");

                    foreach (var row in rows.Where(r => r != null && r.Selected))
                    {
                        if (cancelled) break;
                        foreach (string blockName in row.CatalogBlockNames)
                        {
                            // Báo tiến độ TRƯỚC khi làm việc nặng — user thấy đang xử lý cái nào và
                            // có thể bấm huỷ; huỷ giữa chừng vẫn GIỮ phần đã import (không rollback).
                            done++;
                            if (onProgress != null && !onProgress(done, total, blockName))
                            {
                                cancelled = true;
                                FileLogger.Log(LOG_PREFIX, $"IMPORT FROM DRAWING: user HUỶ sau {done - 1}/{total} block.");
                                break;
                            }

                            if (existingBlockNames.Contains(blockName)) { skipped++; continue; }

                            var item = new CatalogItem
                            {
                                BlockName = blockName,
                                PartNumber = row.PartNumber ?? "",
                                Title = row.Title ?? "",
                                Description = row.Description ?? "",
                                BomType = row.BomType ?? "",
                                // POS KHÔNG import — số vị trí thuộc về từng dự án (quyết định của user).
                                ProjectPosNum = "",
                                EntityType = "Block",
                                Source = "CAD-Drawing",
                                UoM = "pcs",
                                Mass = "0",
                                CreatedDate = createdDate
                            };

                            // Wblock block ra project folder để fitting dùng được ngay (Insert to CAD).
                            if (row.BlockCount > 0 && bt.Has(blockName))
                            {
                                string dest = Path.Combine(_libraryFolderPath, SanitizeFileName(blockName) + ".dwg");
                                if (TryExportBlock(sourceDb, bt[blockName], dest, result, blockName))
                                {
                                    item.FilePath = dest;
                                    dwgExported++;
                                }
                            }

                            toMerge.Add(item);
                            existingBlockNames.Add(blockName);   // chặn trùng ngay trong cùng 1 lần import
                        }
                    }
                    tr.Commit();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"{LOG_PREFIX} Transaction ABORT (BuildCatalogItems): {ex.Message}");
                    throw;
                }
            }
        }

        /// <summary>Wblock 1 block definition ra file .dwg. Lỗi 1 block KHÔNG làm hỏng cả batch.</summary>
        private bool TryExportBlock(Database sourceDb, ObjectId btrId, string destPath, ImportResult result, string blockName)
        {
            try
            {
                using (Database exportDb = sourceDb.Wblock(btrId))
                {
                    exportDb.Insunits = UnitsValue.Millimeters;

                    // Dọn block không được tham chiếu NGAY TỪ GỐC: file .dwg nhẹ hơn, và mỗi lần
                    // Insert Fitting Table nạp lại sẽ clone ít block hơn (đỡ "Duplicate definition..."
                    // và đỡ tốn thời gian — đo được ~780 ms/view khi file mang 362 block).
                    int purged = FittingBlockUtility.PurgeUnreferencedBlocks(exportDb);
                    int unreachable = FittingBlockUtility.RemoveUnreachableAcmBlocks(exportDb);
                    FileLogger.Log(LOG_PREFIX,
                        $"EXPORT '{blockName}': purge {purged} + gỡ {unreachable} block AM không dùng tới trước khi lưu .dwg.");

                    if (File.Exists(destPath)) File.Delete(destPath);
                    exportDb.SaveAs(destPath, DwgVersion.Current);
                }
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI wblock '{blockName}': {ex.Message}");
                result.AddError(blockName, "không wblock được: " + ex.Message);
                return false;
            }
        }

        /// <summary>Bỏ ký tự không hợp lệ cho tên file Windows khỏi tên block.</summary>
        private static string SanitizeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim();
        }

        /// <summary>
        /// Đường dẫn .dwg theo QUY ƯỚC của 1 block trong Project Folder đang active:
        /// <c>&lt;Project Folder&gt;\&lt;BlockName&gt;.dwg</c>. Dùng khi <see cref="CatalogItem.FilePath"/>
        /// rỗng — catalog thêm bằng "Add from CAD" hàng loạt (trước bản vá) không lưu FilePath.
        /// </summary>
        public string GetDefaultBlockFilePath(string blockName)
        {
            if (string.IsNullOrWhiteSpace(blockName)) return null;
            string folder = ActiveProjectContext.Instance.ProjectFolderPath;
            return string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, SanitizeFileName(blockName) + ".dwg");
        }

        /// <summary>
        /// Đường dẫn .dwg dùng được của 1 item: ưu tiên <see cref="CatalogItem.FilePath"/> đã lưu,
        /// rỗng thì rơi về quy ước <see cref="GetDefaultBlockFilePath"/>.
        /// </summary>
        public string ResolveBlockFilePath(CatalogItem item)
        {
            if (item == null) return null;
            return !string.IsNullOrWhiteSpace(item.FilePath) ? item.FilePath : GetDefaultBlockFilePath(item.BlockName);
        }
        #endregion

        #region Private Methods — đọc bảng
        /// <summary>Database của bản vẽ đang mở nếu đường dẫn trùng; null nếu file không được mở.</summary>
        private Database GetOpenDocumentDatabase(string dwgPath)
        {
            try
            {
                foreach (Document doc in Application.DocumentManager)
                {
                    if (string.IsNullOrEmpty(doc.Name)) continue;
                    if (string.Equals(Path.GetFullPath(doc.Name), Path.GetFullPath(dwgPath), StringComparison.OrdinalIgnoreCase))
                        return doc.Database;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} GetOpenDocumentDatabase bỏ qua lỗi: {ex.Message}");
            }
            return null;
        }

        /// <summary>Đọc bảng trong 1 database → danh sách hàng fitting (chưa đối chiếu project).</summary>
        private List<ImportedFittingRow> ScanTableFromDatabase(Database db)
        {
            var rows = new List<ImportedFittingRow>();

            using (var tr = db.TransactionManager.StartTransaction())
            {
                try
                {
                    var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);

                    // HAI PHA để không treo máy trên bản vẽ lớn:
                    //   Pha 1 — chỉ text TOP-LEVEL (rẻ, và bảng fitting thường nằm thẳng ở model space).
                    //   Pha 2 — chỉ chạy khi pha 1 không thấy bảng: mới đệ quy vào trong block.
                    // Trước đây luôn đệ quy ngay từ đầu: mỗi INSERT lại duyệt lại TOÀN BỘ định nghĩa
                    // block của nó, bản vẽ 1000+ block lồng 3 cấp là bùng nổ tổ hợp → treo.
                    var sw = Stopwatch.StartNew();
                    var texts = new List<ImportTextCell>();
                    CollectTopLevelTexts(tr, ms, texts);
                    var blocks = BuildImportTableBlocks(texts);
                    FileLogger.Log(LOG_PREFIX,
                        $"IMPORT FROM DRAWING pha 1 (top-level): {texts.Count} text, {blocks.Count} bảng hợp lệ — {sw.ElapsedMilliseconds} ms.");

                    if (blocks.Count == 0)
                    {
                        sw.Restart();
                        texts = new List<ImportTextCell>();
                        CollectTexts(tr, ms, Matrix3d.Identity, 0, texts, new HashSet<ObjectId>());
                        blocks = BuildImportTableBlocks(texts);
                        FileLogger.Log(LOG_PREFIX,
                            $"IMPORT FROM DRAWING pha 2 (đệ quy trong block): {texts.Count} text, {blocks.Count} bảng hợp lệ — {sw.ElapsedMilliseconds} ms.");
                    }

                    if (blocks.Count == 0)
                        throw new InvalidOperationException(
                            "No fitting table found in this drawing.\n\n" +
                            "The table must have a header row with the columns: Vault Name, Part ID, XClass, Description, Pos Num.");

                    FillTableRows(texts, blocks);

                    // CAS → hàng (gộp nếu cùng CAS xuất hiện ở nhiều bảng).
                    var byCas = new Dictionary<string, ImportedFittingRow>(StringComparer.OrdinalIgnoreCase);
                    int rowsNoVault = 0, rowsNoCas = 0;
                    var sampleRows = new List<string>();

                    foreach (var blk in blocks)
                    {
                        FileLogger.Log(LOG_PREFIX, $"IMPORT FROM DRAWING: khối bảng dựng được {blk.Rows.Count} hàng (theo toạ độ Y).");

                        foreach (var cells in blk.Rows.Values)
                        {
                            // [DIAG] 5 hàng đầu: in nguyên cặp cột→giá trị. Cần vì đã gặp ca bảng nhận
                            // diện đúng 6 cột, gom đủ 59 text, mà vẫn ra 0 fitting — phải nhìn tận mắt
                            // text rơi vào cột nào mới biết hỏng ở đâu.
                            if (sampleRows.Count < 5)
                                sampleRows.Add("{" + string.Join(", ", cells.Select(kv => $"{kv.Key}='{kv.Value}'")) + "}");

                            cells.TryGetValue(COL_VAULT, out string vault);
                            if (string.IsNullOrWhiteSpace(vault)) { rowsNoVault++; continue; }
                            var m = Regex.Match(vault, @"(?i)CAS-\d{7}");
                            if (!m.Success) { rowsNoCas++; continue; }
                            string cas = m.Value.ToUpper();
                            if (byCas.ContainsKey(cas)) continue;

                            cells.TryGetValue(COL_PART, out string pid);
                            cells.TryGetValue(COL_XCLASS, out string xc);
                            cells.TryGetValue(COL_DESC, out string ds);
                            cells.TryGetValue(COL_POS, out string pn);

                            byCas[cas] = new ImportedFittingRow
                            {
                                Cas = cas,
                                PartNumber = (pid ?? "").Trim(),
                                Title = (xc ?? "").Trim(),
                                Description = (ds ?? "").Trim(),
                                SourcePosNum = (pn ?? "").Trim(),
                                BomType = blk.BomType
                            };
                        }
                    }

                    FileLogger.Log(LOG_PREFIX,
                        $"IMPORT FROM DRAWING: {byCas.Count} fitting rút được | {rowsNoVault} hàng KHÔNG có cột Vault Name | " +
                        $"{rowsNoCas} hàng có Vault Name nhưng KHÔNG khớp mẫu CAS-xxxxxxx.\n" +
                        $"  5 hàng đầu: " + (sampleRows.Count == 0 ? "(không dựng được hàng nào)" : string.Join("  ", sampleRows)));

                    // Nối CAS với các block THẬT trong bản vẽ nguồn (mỗi view = 1 block riêng).
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    foreach (ObjectId btrId in bt)
                    {
                        var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                        if (btr.IsLayout || btr.IsAnonymous) continue;

                        var m = Regex.Match(btr.Name ?? "", @"(?i)CAS-\d{7}");
                        if (!m.Success) continue;
                        if (byCas.TryGetValue(m.Value.ToUpper(), out var row) && !row.BlockNames.Contains(btr.Name))
                            row.BlockNames.Add(btr.Name);
                    }

                    rows = byCas.Values.OrderBy(r => r.Cas).ToList();
                    tr.Commit();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"{LOG_PREFIX} Transaction ABORT (ScanTableFromDatabase): {ex.Message}");
                    throw;
                }
            }
            return rows;
        }

        /// <summary>Gom text NGAY trong 1 BlockTableRecord, không đệ quy — pha 1, rẻ.</summary>
        private void CollectTopLevelTexts(Transaction tr, BlockTableRecord btr, List<ImportTextCell> output)
        {
            foreach (ObjectId id in btr)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent is MText mt)
                    output.Add(MakeCell((mt.Text ?? "").Trim(), mt.Location.X, mt.Location.Y, ent, Matrix3d.Identity));
                else if (ent is DBText dt)
                    output.Add(MakeCell((dt.TextString ?? "").Trim(), dt.Position.X, dt.Position.Y, ent, Matrix3d.Identity));
            }
        }

        /// <summary>
        /// Dựng 1 <see cref="ImportTextCell"/> kèm khung bao ngang THẬT của chữ (lấy từ GeometricExtents).
        /// Chữ rỗng / không đọc được extents → dùng chính điểm neo làm khung bao 0 bề rộng.
        /// </summary>
        private static ImportTextCell MakeCell(string text, double anchorX, double anchorY, Entity ent, Matrix3d toWorld)
        {
            double minX = anchorX, maxX = anchorX;
            try
            {
                Extents3d e = ent.GeometricExtents;
                Point3d p1 = e.MinPoint.TransformBy(toWorld);
                Point3d p2 = e.MaxPoint.TransformBy(toWorld);
                minX = Math.Min(p1.X, p2.X);
                maxX = Math.Max(p1.X, p2.X);
            }
            catch { /* MText rỗng thường ném ở đây — giữ nguyên khung bao theo điểm neo */ }

            return new ImportTextCell { Text = text, X = anchorX, Y = anchorY, MinX = minX, MaxX = maxX };
        }

        /// <summary>
        /// Gom text (MText/DBText) trong 1 BlockTableRecord, đệ quy vào block con và quy toạ độ về WCS —
        /// pha 2, chỉ chạy khi text top-level không có bảng nào.
        /// Hai chốt chặn để không treo trên bản vẽ lớn:
        ///   - <paramref name="visitedDefs"/>: mỗi ĐỊNH NGHĨA block chỉ duyệt 1 lần, dù được chèn bao
        ///     nhiêu instance. Không có chốt này thì 1 block chèn 50 lần sẽ duyệt lại nội dung 50 lần.
        ///   - Bỏ qua block fitting (tên có CAS-xxxxxxx) và khung A1/CAS_HEAD: chắc chắn không chứa bảng,
        ///     mà lại là loại đông nhất và nặng nhất trong bản vẽ.
        /// Đánh đổi: bảng xuất hiện ở nhiều instance chỉ đọc được 1 lần — đủ dùng vì ta chỉ cần nội dung.
        /// </summary>
        private void CollectTexts(Transaction tr, BlockTableRecord btr, Matrix3d toWorld, int depth,
                                  List<ImportTextCell> output, HashSet<ObjectId> visitedDefs)
        {
            const int MAX_DEPTH = 3;
            if (depth > MAX_DEPTH) return;

            foreach (ObjectId id in btr)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) continue;

                if (ent is MText mt)
                {
                    Point3d p = mt.Location.TransformBy(toWorld);
                    output.Add(MakeCell((mt.Text ?? "").Trim(), p.X, p.Y, ent, toWorld));
                }
                else if (ent is DBText dt)
                {
                    Point3d p = dt.Position.TransformBy(toWorld);
                    output.Add(MakeCell((dt.TextString ?? "").Trim(), p.X, p.Y, ent, toWorld));
                }
                else if (ent is BlockReference br)
                {
                    var childBtr = tr.GetObject(br.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                    if (childBtr == null) continue;
                    if (IsNeverTableContainer(childBtr.Name)) continue;
                    if (!visitedDefs.Add(br.BlockTableRecord)) continue;

                    CollectTexts(tr, childBtr, toWorld * br.BlockTransform, depth + 1, output, visitedDefs);
                }
            }
        }

        /// <summary>Block chắc chắn không chứa bảng fitting: bản thân fitting (CAS-xxxxxxx), khung A1, đầu bảng CAS.</summary>
        private static bool IsNeverTableContainer(string blockName)
        {
            if (string.IsNullOrEmpty(blockName)) return false;
            if (blockName.Equals("A1", StringComparison.OrdinalIgnoreCase)) return true;
            if (blockName.Equals("CAS_HEAD", StringComparison.OrdinalIgnoreCase)) return true;
            return Regex.IsMatch(blockName, @"(?i)CAS-\d{7}");
        }

        /// <summary>Chuẩn hoá header: bỏ hoa/thường, khoảng trắng, dấu chấm/gạch → tra <see cref="HeaderAliases"/>.</summary>
        private static string CanonicalHeader(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string key = Regex.Replace(raw, @"[\s\.\-_:]", "").ToUpperInvariant();
            return HeaderAliases.TryGetValue(key, out string canonical) ? canonical : null;
        }

        /// <summary>
        /// Gom các ô header thành khối bảng (bản vẽ có thể có nhiều bảng cạnh nhau theo trục X);
        /// gán BomType từ tiêu đề "FITTING IN HULL" / "... PANEL" gần khối đó.
        /// Chỉ nhận khối có ĐỦ 2 cột tối thiểu Vault Name + Part ID — tránh nhận nhầm 1 chữ "Description"
        /// lạc trong bản vẽ thành một bảng rỗng.
        /// </summary>
        private List<ImportTableBlock> BuildImportTableBlocks(List<ImportTextCell> texts)
        {
            var headers = texts.Where(t => CanonicalHeader(t.Text) != null).OrderBy(t => t.X).ToList();
            var titles = texts.Where(t => t.Text.IndexOf("FITTING IN", StringComparison.OrdinalIgnoreCase) >= 0).ToList();

            var blocks = new List<ImportTableBlock>();
            ImportTableBlock cur = null;
            double prevX = double.MinValue;

            foreach (var h in headers)
            {
                if (cur == null || h.X - prevX > 10000)
                {
                    cur = new ImportTableBlock();
                    blocks.Add(cur);
                }
                string canonical = CanonicalHeader(h.Text);
                cur.Columns[canonical] = h.X;
                cur.Cols.Add(new ImportColumn { Name = canonical, MinX = h.MinX, MaxX = h.MaxX });
                cur.MinX = Math.Min(cur.MinX, h.X);
                cur.MaxX = Math.Max(cur.MaxX, h.X);
                prevX = h.X;
            }

            foreach (var b in blocks)
            {
                var title = titles.FirstOrDefault(t => t.X >= b.MinX - 3000 && t.X <= b.MaxX + 3000);
                string tt = title?.Text ?? "";
                b.BomType = tt.IndexOf("HULL", StringComparison.OrdinalIgnoreCase) >= 0 ? "HULL"
                          : tt.IndexOf("PANEL", StringComparison.OrdinalIgnoreCase) >= 0 ? "EQUIPMENT"
                          : "";
            }

            var valid = blocks.Where(b => b.Columns.ContainsKey(COL_VAULT) && b.Columns.ContainsKey(COL_PART)).ToList();
            FileLogger.Log(LOG_PREFIX,
                $"IMPORT FROM DRAWING: {headers.Count} ô header → {blocks.Count} khối bảng, {valid.Count} khối hợp lệ " +
                $"(cột: {string.Join(" | ", valid.Select(b => string.Join(",", b.Columns.Keys)))}).");
            return valid;
        }

        /// <summary>
        /// Gán từng text vào đúng cột rồi gom theo Y thành hàng.
        /// Ưu tiên GIAO NHAU của khung bao ngang (text ∩ header), chỉ khi không giao với cột nào mới rơi
        /// về so tâm gần nhất. Lý do: bảng do tool sinh ra canh header GIỮA ô nhưng dữ liệu canh TRÁI ô —
        /// so theo điểm neo/tâm thì text nằm sát mép trái ô rộng lại gần tâm header cột TRƯỚC hơn tâm
        /// header cột của chính nó, làm cả bảng lệch sang trái 1 cột (đã gặp thật: giá trị Vault Name rơi
        /// vào cột Pos Num). Xét theo giao nhau thì kiểu canh lề không còn ảnh hưởng.
        /// </summary>
        private void FillTableRows(List<ImportTextCell> texts, List<ImportTableBlock> blocks)
        {
            const double X_TOL = 1500;

            foreach (var t in texts)
            {
                if (string.IsNullOrWhiteSpace(t.Text)) continue;
                if (CanonicalHeader(t.Text) != null) continue;                                   // chính là header
                if (t.Text.IndexOf("FITTING IN", StringComparison.OrdinalIgnoreCase) >= 0) continue;  // tiêu đề bảng

                var blk = blocks.FirstOrDefault(b => t.X >= b.MinX - 2000 && t.X <= b.MaxX + 2000);
                if (blk == null || blk.Cols.Count == 0) continue;

                // 1) Cột có khung bao giao với text nhiều nhất.
                ImportColumn chosen = null;
                double bestOverlap = 0;
                foreach (var c in blk.Cols)
                {
                    double overlap = Math.Min(t.MaxX, c.MaxX) - Math.Max(t.MinX, c.MinX);
                    if (overlap > bestOverlap) { bestOverlap = overlap; chosen = c; }
                }

                // 2) Không giao cột nào (ô hẹp, chữ ngắn lệch hẳn) → so tâm gần nhất.
                if (chosen == null)
                {
                    double best = double.MaxValue;
                    foreach (var c in blk.Cols)
                    {
                        double d = Math.Abs(t.CenterX - c.CenterX);
                        if (d < best) { best = d; chosen = c; }
                    }
                    if (chosen == null || best > X_TOL) continue;
                }

                blk.AddCell(Math.Round(t.Y, 1), chosen.Name, t.Text);
            }
        }

        /// <summary>Đánh dấu hàng đã có trong project đang active — khớp theo BlockName, hoặc theo CAS.</summary>
        private void MarkRowsAlreadyInProject(List<ImportedFittingRow> rows)
        {
            var ctx = ActiveProjectContext.Instance;
            if (!ctx.HasActiveProject) return;

            var catalog = CatalogJsonStore.Read<CatalogItem>(ctx.CatalogFilePath);
            var existingNames = new HashSet<string>(
                catalog.Select(c => c.BlockName).Where(n => !string.IsNullOrEmpty(n)), StringComparer.OrdinalIgnoreCase);
            var existingCas = new HashSet<string>(
                catalog.Select(c => Regex.Match(c.BlockName ?? "", @"(?i)CAS-\d{7}"))
                       .Where(m => m.Success).Select(m => m.Value.ToUpper()), StringComparer.OrdinalIgnoreCase);

            foreach (var row in rows)
            {
                bool exists = existingCas.Contains(row.Cas ?? "")
                              || row.BlockNames.Any(existingNames.Contains);
                row.AlreadyInProject = exists;
                // Mặc định KHÔNG tick hàng đã có — user vẫn tick lại được nếu muốn (vẫn sẽ bị bỏ qua khi ghi).
                row.Selected = !exists;
            }
        }
        #endregion
    }
}
