using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities;
using MCG_FittingManagement.Utilities.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement
{
    /// <summary>
    /// Dựng bảng ma trận (pivot) từ <see cref="BomFactRow"/> — dùng chung cho CẢ hai form export.
    ///
    /// **Vì sao MỘT hàm cho cả hai form** (user chốt 2026-08-14C: *"cứ gộp thôi"*): sau khi merge,
    /// dữ liệu là một fact table phẳng
    /// <c>project | item | kind | container | multiplier | partId | qty | pos</c>.
    /// Mọi form chỉ khác nhau ở chỗ LỌC theo <c>kind</c> và bày cột khác nhau:
    ///   • Form Hull      → lọc <c>kind=Detail</c>, mỗi Detail 1 cột Qty, thêm hàng <c>QTY of Det.</c>
    ///                      và cột <c>Total fitting</c> = Σ(qty × multiplier)
    ///   • Form Equipment → lọc <c>kind=Panel</c>, mỗi Panel 2 cột (Qty + Pos), thêm cột <c>No.</c>
    ///   • Tách (T)/(Z)   → chỉ là lọc thêm theo <c>item</c> rồi xuất thành 2 sheet
    /// Viết 2 nhánh dựng bảng riêng như <c>BomPreviewWindow</c> cũ là mời gọi hai bên lệch nhau.
    /// </summary>
    public static class BomPivotBuilder
    {
        /// <summary>Ô trống của form Hull ghi "-" (theo file mẫu fittings-in-hull-exported-data.md).</summary>
        private const string EMPTY_HULL_CELL = "-";

        /// <summary>
        /// Form **Fittings In Hull**:
        /// <code>
        /// (hàng 1)  |            | QTY of Det. | 9 | 7 | 1 | 4 | …
        /// (hàng 2)  POS. | Vault name | Part ID | X.Class | Description | Total fitting | Ref. | Det.1 | …
        /// </code>
        /// </summary>
        public static List<string[]> BuildHull(IEnumerable<BomFactRow> facts)
        {
            var rows = facts.Where(f => string.Equals(f.ContainerKind, BomContainerKind.Detail,
                                                      StringComparison.OrdinalIgnoreCase)).ToList();
            var sheet = new List<string[]>();
            if (rows.Count == 0) return sheet;

            // Cột Detail sắp theo SỐ rồi hậu tố: Det.2 trước Det.10, Det.3 trước Det.3m.
            List<string> details = rows.Select(r => r.ContainerName).Distinct(StringComparer.OrdinalIgnoreCase)
                                       .OrderBy(n => n, FittingDetailName.Comparer).ToList();

            // Multiplier lấy theo container; các dòng cùng container luôn mang cùng giá trị.
            var multiplier = details.ToDictionary(
                d => d,
                d => rows.First(r => Same(r.ContainerName, d)).Multiplier,
                StringComparer.OrdinalIgnoreCase);

            var fixedHeaders = new List<string>
            { "POS.", "Vault name", "Part ID", "X.Class", "Description", "Total fitting", "Ref." };

            // --- Hàng "QTY of Det." — nằm TRÊN hàng tiêu đề, canh vào đúng cột Detail ---
            var qtyRow = new string[fixedHeaders.Count + details.Count];
            qtyRow[fixedHeaders.Count - 2] = "QTY of Det.";
            for (int i = 0; i < details.Count; i++)
                qtyRow[fixedHeaders.Count + i] = multiplier[details[i]].ToString(CultureInfo.InvariantCulture);
            sheet.Add(qtyRow);

            sheet.Add(fixedHeaders.Concat(details).ToArray());

            foreach (FittingKey key in OrderedFittings(rows))
            {
                var mine = rows.Where(r => SameFitting(r, key)).ToList();
                BomFactRow rep = mine[0];

                var cells = new List<string>
                {
                    rep.Pos ?? "",                       // POS. — Hull dùng 1 giá trị chung cho cả dòng
                    rep.VaultName, rep.PartId, rep.XClass, rep.Description,
                    "",                                   // Total fitting — điền ngay dưới
                    ""                                    // Ref. — user chốt để trống
                };

                int total = 0;
                foreach (string d in details)
                {
                    int qty = mine.Where(r => Same(r.ContainerName, d)).Sum(r => r.Qty);
                    cells.Add(qty > 0 ? qty.ToString(CultureInfo.InvariantCulture) : EMPTY_HULL_CELL);
                    total += qty * multiplier[d];        // ⇦ công thức user xác nhận 2026-08-14C
                }
                cells[5] = total.ToString(CultureInfo.InvariantCulture);

                sheet.Add(cells.ToArray());
            }
            return sheet;
        }

        /// <summary>
        /// Form **Fittings In Panel/Equipment**:
        /// <code>
        /// Vault Name | Part ID | XClass | Description | No. | &lt;panel&gt; | Pos | &lt;panel&gt; | Pos | …
        /// </code>
        /// Cột <c>No.</c> là ORDER NUMBER (Position của fitting nhóm Panel bên Fitting Manager).
        /// Dòng vẫn hiện dù KHÔNG có mặt ở panel nào — khớp file mẫu, nơi có dòng qty rỗng hoàn toàn.
        /// </summary>
        public static List<string[]> BuildPanel(IEnumerable<BomFactRow> facts)
        {
            var rows = facts.Where(f => string.Equals(f.ContainerKind, BomContainerKind.Panel,
                                                      StringComparison.OrdinalIgnoreCase)).ToList();
            var sheet = new List<string[]>();
            if (rows.Count == 0) return sheet;

            List<string> panels = rows.Select(r => r.ContainerName).Distinct(StringComparer.OrdinalIgnoreCase)
                                      .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

            var header = new List<string> { "Vault Name", "Part ID", "XClass", "Description", "No." };
            foreach (string p in panels) { header.Add(p); header.Add("Pos"); }
            sheet.Add(header.ToArray());

            foreach (FittingKey key in OrderedFittings(rows))
            {
                var mine = rows.Where(r => SameFitting(r, key)).ToList();
                BomFactRow rep = mine[0];

                var cells = new List<string>
                {
                    rep.VaultName, rep.PartId, rep.XClass, rep.Description,
                    rep.OrderNo > 0 ? rep.OrderNo.ToString(CultureInfo.InvariantCulture) : ""
                };

                foreach (string p in panels)
                {
                    var inPanel = mine.Where(r => Same(r.ContainerName, p)).ToList();
                    int qty = inPanel.Sum(r => r.Qty);
                    cells.Add(qty > 0 ? qty.ToString(CultureInfo.InvariantCulture) : "");
                    cells.Add(qty > 0 ? (inPanel[0].Pos ?? "") : "");
                }
                sheet.Add(cells.ToArray());
            }
            return sheet;
        }

        /// <summary>Bảng fact thô — sheet "Data" để truy ngược số liệu khi nghi ngờ.</summary>
        public static List<string[]> BuildRawData(IEnumerable<BomFactRow> facts)
        {
            var sheet = new List<string[]>
            {
                new[] { "Project", "Item", "Kind", "Container", "QTY of Det.", "No.",
                        "Vault Name", "Part ID", "XClass", "Description", "Qty", "Pos", "Source File" }
            };

            foreach (BomFactRow f in facts
                .OrderBy(f => f.Item, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.ContainerKind, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.ContainerName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.OrderNo))
            {
                sheet.Add(new[]
                {
                    f.ProjectName, f.Item, f.ContainerKind, f.ContainerName,
                    f.Multiplier.ToString(CultureInfo.InvariantCulture),
                    f.OrderNo > 0 ? f.OrderNo.ToString(CultureInfo.InvariantCulture) : "",
                    f.VaultName, f.PartId, f.XClass, f.Description,
                    f.Qty.ToString(CultureInfo.InvariantCulture), f.Pos, f.SourceFile
                });
            }
            return sheet;
        }

        /// <summary>
        /// Dựng đủ bộ sheet cho một lần export. Có nhiều Item ("T", "Z") thì **tách sheet theo Item**
        /// — đúng dạng file Excel user đang dùng (<c>FittingInPanel (T)</c> / <c>FittingInPanel (Z)</c>).
        /// Merge vẫn gộp chung một tập dữ liệu; tách chỉ xảy ra ở BƯỚC NÀY.
        /// </summary>
        public static List<XlsxSheet> BuildWorkbook(List<BomFactRow> facts)
        {
            var sheets = new List<XlsxSheet>();

            List<string> items = facts.Select(f => f.Item ?? "").Distinct(StringComparer.OrdinalIgnoreCase)
                                      .OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
            bool splitByItem = items.Count > 1;

            foreach (string item in items)
            {
                var subset = splitByItem
                    ? facts.Where(f => string.Equals(f.Item ?? "", item, StringComparison.OrdinalIgnoreCase)).ToList()
                    : facts;
                string tag = splitByItem && !string.IsNullOrWhiteSpace(item) ? $" ({item})" : "";

                List<string[]> panel = BuildPanel(subset);
                if (panel.Count > 1) sheets.Add(new XlsxSheet { Name = "FittingInPanel" + tag, Rows = panel });

                List<string[]> hull = BuildHull(subset);
                if (hull.Count > 2) sheets.Add(new XlsxSheet { Name = "FittingInHull" + tag, Rows = hull });

                if (!splitByItem) break;   // chỉ 1 Item thì vòng lặp chạy đúng 1 lần
            }

            sheets.Add(new XlsxSheet { Name = "Data", Rows = BuildRawData(facts) });
            return sheets;
        }

        #region Sắp xếp fitting
        /// <summary>Khoá nhận dạng một fitting trên bảng — accessory tách khỏi fitting chính.</summary>
        private struct FittingKey
        {
            public string PartId;
            public string VaultName;
            public int OrderNo;
        }

        /// <summary>
        /// Thứ tự dòng = theo ORDER NUMBER tăng dần (chưa có thì xuống cuối, tie-break theo Vault Name).
        /// Cả 2 form dùng CHUNG thứ tự này nên hàng Hull và hàng Panel không bao giờ so le nhau.
        /// </summary>
        private static List<FittingKey> OrderedFittings(List<BomFactRow> rows)
        {
            // Gom bằng MỘT khoá chuỗi (đã hạ chữ thường) thay vì anonymous type + comparer riêng:
            // ngắn hơn và không dính bẫy "so sánh anonymous type bằng IEqualityComparer<object>".
            return rows
                .GroupBy(r => GroupKey(r.PartId, r.VaultName), StringComparer.Ordinal)
                .Select(g => new FittingKey
                {
                    PartId = g.First().PartId,
                    VaultName = g.First().VaultName,
                    OrderNo = g.Max(r => r.OrderNo)
                })
                .OrderBy(k => k.OrderNo > 0 ? k.OrderNo : int.MaxValue)
                .ThenBy(k => k.VaultName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(k => k.PartId, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>Khoá gom nhóm của một fitting. '' không xuất hiện trong Part ID/Vault Name.</summary>
        private static string GroupKey(string partId, string vaultName)
            => (partId ?? "").ToLowerInvariant() + "" + (vaultName ?? "").ToLowerInvariant();

        private static bool SameFitting(BomFactRow r, FittingKey k)
            => Same(r.PartId, k.PartId) && Same(r.VaultName, k.VaultName);

        private static bool Same(string a, string b)
            => string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);
        #endregion
    }
}
