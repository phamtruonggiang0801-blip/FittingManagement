using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Newtonsoft.Json;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// [TẠM THỜI — verify/import bảng cũ] Quét 1 bảng fitting đã có sẵn trong bản vẽ (từ dự án cũ) và
    /// xuất toàn bộ nội dung + kết cấu ra JSON để review. Hỗ trợ 2 dạng bảng:
    ///   - AutoCAD Table entity → đọc thẳng rows/cols/cells.
    ///   - Bảng vẽ tay (lưới line + text/mtext) → dump toàn bộ text kèm toạ độ để tái dựng cấu trúc.
    /// File/partial này sẽ được GỠ khỏi tool sau khi hoàn tất chức năng import (giữ tool sạch).
    /// </summary>
    public partial class FittingManagementService
    {
        public string ScanFittingTableToJson()
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu ScanFittingTableToJson...");

            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) throw new InvalidOperationException("Không có drawing nào đang mở.");
            Editor ed = doc.Editor;
            Database db = doc.Database;

            var pso = new PromptSelectionOptions
            {
                MessageForAdding = "\nSelect the fitting table — click the AutoCAD Table, or window the whole table (lines + text): "
            };
            PromptSelectionResult psr = ed.GetSelection(pso);
            if (psr.Status != PromptStatus.OK)
            {
                Debug.WriteLine($"{LOG_PREFIX} ScanFittingTableToJson: user huỷ chọn.");
                return null;
            }

            var tables = new List<object>();
            var texts = new List<object>();
            var typeCounts = new Dictionary<string, int>();

            using (DocumentLock dl = doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                try
                {
                    foreach (ObjectId id in psr.Value.GetObjectIds())
                    {
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;

                        string tn = ent.GetType().Name;
                        typeCounts[tn] = typeCounts.TryGetValue(tn, out int c) ? c + 1 : 1;

                        if (ent is Table tbl)
                        {
                            tables.Add(ReadTableEntity(tbl));
                        }
                        else if (ent is MText mt)
                        {
                            texts.Add(new
                            {
                                type = "MText",
                                text = mt.Text,
                                x = Round(mt.Location.X),
                                y = Round(mt.Location.Y),
                                layer = mt.Layer,
                                height = Round(mt.TextHeight)
                            });
                        }
                        else if (ent is DBText dt)
                        {
                            texts.Add(new
                            {
                                type = "DBText",
                                text = dt.TextString,
                                x = Round(dt.Position.X),
                                y = Round(dt.Position.Y),
                                layer = dt.Layer,
                                height = Round(dt.Height)
                            });
                        }
                    }
                    tr.Commit();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"{LOG_PREFIX} Transaction ABORT (ScanFittingTableToJson): {ex.Message}");
                    throw;
                }
            }

            var result = new
            {
                scannedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                drawing = doc.Name,
                selectionCount = psr.Value.Count,
                entityTypeCounts = typeCounts,
                tableCount = tables.Count,
                tables,
                textCount = texts.Count,
                // Text sắp theo hàng (y giảm dần) rồi cột (x tăng dần) để dễ đọc lại cấu trúc bảng vẽ tay.
                texts
            };

            string json = JsonConvert.SerializeObject(result, Formatting.Indented);
            Debug.WriteLine($"{LOG_PREFIX} ScanFittingTableToJson XONG — {tables.Count} table, {texts.Count} text.");
            return json;
        }

        /// <summary>Đọc 1 AutoCAD Table entity → object {rows, cols, position, cells[]}.</summary>
        private object ReadTableEntity(Table tbl)
        {
            // Dùng Rows.Count / Columns.Count — NumRows/NumColumns đã obsolete từ AutoCAD 2010 API.
            int rows = tbl.Rows.Count;
            int cols = tbl.Columns.Count;
            var cells = new List<object>();

            for (int r = 0; r < rows; r++)
            {
                for (int col = 0; col < cols; col++)
                {
                    string text = "";
                    try { text = tbl.Cells[r, col].TextString ?? ""; }
                    catch { /* ô rỗng / merged / không đọc được — để trống */ }

                    cells.Add(new { row = r, col = col, text });
                }
            }

            return new
            {
                rows,
                cols,
                position = new { x = Round(tbl.Position.X), y = Round(tbl.Position.Y) },
                cells
            };
        }

        private static double Round(double v) => Math.Round(v, 3);

        // =========================================================================================
        // [TẠM — Pha 2] Quét bảng fitting cũ (vẽ tay: MText theo lưới) → tái dựng hàng → GẮN attribute
        // vào block trong bản vẽ (match theo CAS trong tên block). Chỉ ghi attribute, KHÔNG đụng catalog.
        //   Ánh xạ cột → tag:  Part ID→PART_NUMBER · XClass→TITLE · Description→DESCRIPTION ·
        //                      Pos Num→POS_NUM · tiêu đề PANEL→BOM_TYPE=EQUIPMENT / HULL→HULL.
        //   Khoá match: Vault Name (CAS-xxxxxxx) ↔ tên block chứa CAS đó.
        // =========================================================================================
        private class TextCell { public string Text; public double X; public double Y; public string Layer; }

        private class TableBlockDef
        {
            public readonly Dictionary<string, double> Columns = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            public double MinX = double.MaxValue, MaxX = double.MinValue;
            public string BomType = "";
            // y (đã round) -> (tên cột -> giá trị)
            public readonly Dictionary<double, Dictionary<string, string>> Rows = new Dictionary<double, Dictionary<string, string>>();
            public void AddCell(double y, string col, string val)
            {
                if (!Rows.TryGetValue(y, out var d)) { d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); Rows[y] = d; }
                d[col] = val;
            }
        }

        public string AttachLegacyTableToBlocks()
        {
            Debug.WriteLine($"{LOG_PREFIX} Bắt đầu AttachLegacyTableToBlocks...");

            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) throw new InvalidOperationException("Không có drawing nào đang mở.");
            Editor ed = doc.Editor;
            Database db = doc.Database;

            var pso = new PromptSelectionOptions
            {
                MessageForAdding = "\nWindow-select the whole legacy fitting table (header row + data rows): "
            };
            PromptSelectionResult psr = ed.GetSelection(pso);
            if (psr.Status != PromptStatus.OK) return null;

            // CAS -> CatalogItem (dữ liệu từ bảng). BlockName resolve theo tên block THẬT trong drawing.
            var casToItem = new Dictionary<string, CatalogItem>(StringComparer.OrdinalIgnoreCase);

            using (var tr = db.TransactionManager.StartTransaction())
            {
                try
                {
                    // ---------- PARSE bảng (MText theo lưới) ----------
                    var texts = new List<TextCell>();
                    foreach (ObjectId id in psr.Value.GetObjectIds())
                    {
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent is MText mt) texts.Add(new TextCell { Text = (mt.Text ?? "").Trim(), X = mt.Location.X, Y = mt.Location.Y, Layer = mt.Layer });
                        else if (ent is DBText dt) texts.Add(new TextCell { Text = (dt.TextString ?? "").Trim(), X = dt.Position.X, Y = dt.Position.Y, Layer = dt.Layer });
                    }

                    var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                        { "Views", "Vault Name", "Part ID", "XClass", "Description", "Pos Num" };
                    var headerCells = texts.Where(t => labels.Contains(t.Text)).ToList();
                    var titleCells = texts.Where(t => t.Text.StartsWith("FITTING IN", StringComparison.OrdinalIgnoreCase)).ToList();
                    if (headerCells.Count == 0)
                        throw new InvalidOperationException("Không thấy dòng header (Vault Name / Part ID / Pos Num...) trong vùng chọn. Hãy quét (window) đủ cả header + các dòng.");

                    var blocks = BuildTableBlocks(headerCells, titleCells);

                    const double xTol = 1500;
                    foreach (var t in texts)
                    {
                        if (string.IsNullOrWhiteSpace(t.Text)) continue;
                        if (labels.Contains(t.Text)) continue;
                        if (t.Text.StartsWith("FITTING IN", StringComparison.OrdinalIgnoreCase)) continue;

                        var blk = blocks.FirstOrDefault(b => t.X >= b.MinX - 2000 && t.X <= b.MaxX + 2000);
                        if (blk == null) continue;

                        string colName = null; double best = double.MaxValue;
                        foreach (var c in blk.Columns)
                        {
                            double d = Math.Abs(t.X - c.Value);
                            if (d < best) { best = d; colName = c.Key; }
                        }
                        if (colName == null || best > xTol) continue;
                        blk.AddCell(Math.Round(t.Y, 1), colName, t.Text);
                    }

                    foreach (var blk in blocks)
                    {
                        foreach (var row in blk.Rows.Values)
                        {
                            row.TryGetValue("Vault Name", out string vault);
                            if (string.IsNullOrWhiteSpace(vault)) continue;
                            var m = Regex.Match(vault, @"(?i)CAS-\d{7}");
                            if (!m.Success) continue;
                            string cas = m.Value.ToUpper();

                            row.TryGetValue("Part ID", out string pid);
                            row.TryGetValue("XClass", out string xc);
                            row.TryGetValue("Description", out string ds);
                            row.TryGetValue("Pos Num", out string pn);

                            // CatalogItem giống fitting import from Inventor: đủ bộ attribute chuẩn
                            // (field bảng không có -> để mặc định rỗng/"0"/"pcs" như block Inventor).
                            casToItem[cas] = new CatalogItem
                            {
                                EntityType = "Block",
                                Source = "CAD-Legacy",
                                PartNumber = (pid ?? "").Trim(),   // Part ID (400xxx) -> PART_NUMBER
                                Title = (xc ?? "").Trim(),          // XClass -> TITLE
                                Description = (ds ?? "").Trim(),
                                ProjectPosNum = (pn ?? "").Trim(),  // Pos Num -> POS_NUM
                                BomType = blk.BomType,              // PANEL->EQUIPMENT / HULL->HULL
                                UoM = "pcs",
                                Mass = "0"
                            };
                        }
                    }

                    if (casToItem.Count == 0)
                        throw new InvalidOperationException("Không tái dựng được hàng fitting nào (thiếu cột Vault Name/CAS).");

                    // ---------- Resolve CAS -> tên block THẬT trong drawing (khớp BlockName cho Sync) ----------
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var casToNames = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                    foreach (ObjectId btrId in bt)
                    {
                        var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                        if (btr.IsLayout || btr.IsAnonymous) continue;
                        var m = Regex.Match(btr.Name ?? "", @"(?i)CAS-\d{7}");
                        if (!m.Success) continue;
                        string cas = m.Value.ToUpper();
                        if (!casToItem.ContainsKey(cas)) continue;
                        if (!casToNames.TryGetValue(cas, out var list)) { list = new List<string>(); casToNames[cas] = list; }
                        if (!list.Contains(btr.Name)) list.Add(btr.Name);
                    }
                    foreach (var kv in casToNames)
                        casToItem[kv.Key].BlockName = string.Join(";", kv.Value);

                    tr.Commit();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"{LOG_PREFIX} Transaction ABORT (parse AttachLegacyTableToBlocks): {ex.Message}");
                    throw;
                }
            }

            var itemsWithBlock = casToItem.Values.Where(i => !string.IsNullOrEmpty(i.BlockName)).ToList();
            var casNoBlock = casToItem.Where(kv => string.IsNullOrEmpty(kv.Value.BlockName))
                                      .Select(kv => kv.Key).OrderBy(x => x).ToList();

            // ---------- WRITE: dùng CHÍNH pipeline "Sync to Drawing" (EmbedCatalogProperties +
            // SyncAttributeReferences) => block nhận ĐỦ bộ attribute chuẩn GIỐNG import from Inventor. ----------
            PushUpdateResult result = itemsWithBlock.Count > 0
                ? SyncPropertiesFromCatalogToDrawing(itemsWithBlock)
                : new PushUpdateResult();

            var sb = new StringBuilder();
            sb.AppendLine("Legacy fitting table → block attributes (Inventor-style, full standard set)");
            sb.AppendLine();
            sb.AppendLine($"✓ Parsed fitting rows (unique CAS): {casToItem.Count}");
            sb.AppendLine($"✓ CAS matched to a block in drawing: {itemsWithBlock.Count}");
            sb.AppendLine($"✓ Attribute references written (defs + instances): {result.SuccessCount}");
            sb.AppendLine($"⚠ CAS with NO block in drawing: {casNoBlock.Count}");
            if (casNoBlock.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("── No block with this CAS ──");
                foreach (var c in casNoBlock.Take(25)) sb.AppendLine("  • " + c);
                if (casNoBlock.Count > 25) sb.AppendLine($"  ... +{casNoBlock.Count - 25} more");
            }
            if (result.NotFoundInDrawing != null && result.NotFoundInDrawing.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine($"⚠ Block defined but no INSERT instance: {result.NotFoundInDrawing.Count}");
                foreach (var n in result.NotFoundInDrawing.Take(15)) sb.AppendLine("  • " + n);
            }
            if (result.Errors != null && result.Errors.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("── Errors ──");
                foreach (var er in result.Errors.Take(10)) sb.AppendLine("  " + er);
            }

            Debug.WriteLine($"{LOG_PREFIX} AttachLegacyTableToBlocks XONG — rows={casToItem.Count}, matched={itemsWithBlock.Count}, written={result.SuccessCount}.");
            return sb.ToString();
        }

        /// <summary>Gom header cells thành các khối bảng (cách nhau theo trục X); gán BomType từ tiêu đề.</summary>
        private List<TableBlockDef> BuildTableBlocks(List<TextCell> headers, List<TextCell> titles)
        {
            var blocks = new List<TableBlockDef>();
            var sorted = headers.OrderBy(h => h.X).ToList();
            TableBlockDef cur = null;
            double prevX = double.MinValue;

            foreach (var h in sorted)
            {
                if (cur == null || h.X - prevX > 10000)
                {
                    cur = new TableBlockDef();
                    blocks.Add(cur);
                }
                cur.Columns[h.Text] = h.X;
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
            return blocks;
        }
    }
}
