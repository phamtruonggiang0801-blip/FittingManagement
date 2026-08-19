using System;
using System.Collections.Generic;
using System.Linq;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>
    /// Build TreeView nodes + filter logic dùng cho Fitting Table window (catalog của Project Folder
    /// đang active — xem <see cref="MCG_FittingManagement.Services.FittingManagement.ActiveProjectContext"/>).
    /// </summary>
    public static class CatalogTreeBuilder
    {
        /// <summary>Build cây Categories: root "All" + group BomType → PartNumber (1 Sub Folder = đúng
        /// 1 PartNumber, sort theo CategorySortOrder — thứ tự hiển thị do user tự kéo-thả, KHÔNG PHẢI
        /// ProjectPosNum thật của BOM/bản vẽ).</summary>
        public static List<CategoryNode> Build(IList<CatalogItem> catalog, string allLabel = "All Fittings")
        {
            return Build(catalog, null, allLabel);
        }

        /// <summary>
        /// Build cây Categories có chèn thêm node "Recently" (ngay sau "All Fittings") nếu
        /// <paramref name="recentBlockNames"/> không rỗng — items giữ thứ tự mới nhất → cũ nhất,
        /// bỏ qua key không còn tồn tại trong catalog.
        /// </summary>
        public static List<CategoryNode> Build(IList<CatalogItem> catalog, IList<string> recentBlockNames, string allLabel = "All Fittings")
        {
            var roots = new List<CategoryNode>
            {
                new CategoryNode { CategoryName = allLabel, CountLabel = $"({catalog.Count})", Items = catalog.ToList(), Level = 0 }
            };

            // Chèn node "Recently" ngay sau "All Fittings"
            if (recentBlockNames != null && recentBlockNames.Count > 0)
            {
                var byBlockName = catalog
                    .Where(c => !string.IsNullOrWhiteSpace(c.BlockName))
                    .GroupBy(c => c.BlockName, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

                var recentItems = new List<CatalogItem>();
                foreach (var name in recentBlockNames)
                {
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    if (byBlockName.TryGetValue(name, out var item)) recentItems.Add(item);
                }

                if (recentItems.Count > 0)
                {
                    roots.Add(new CategoryNode
                    {
                        CategoryName = "Recently",
                        CountLabel = $"({recentItems.Count})",
                        Items = recentItems,
                        Level = 0
                    });
                }
            }

            var bomGroups = catalog.GroupBy(x =>
            {
                if (string.IsNullOrWhiteSpace(x.BomType)) return "Uncategorized (Legacy)";
                string type = x.BomType.ToUpperInvariant();
                if (type == "PANEL" || type == "EQUIPMENT") return "Fitting In Equipment";
                if (type == "DETAIL" || type == "HULL") return "Fitting In Hull";
                return "Uncategorized (Legacy)";
            }).OrderBy(g => g.Key);

            foreach (var bg in bomGroups)
            {
                var bomNode = new CategoryNode
                {
                    CategoryName = bg.Key,
                    CountLabel = $"({bg.Count()})",
                    Items = bg.ToList(),
                    Level = 1
                };

                // Sub Folder = ĐÚNG 1 PartNumber (không group theo Title nữa — 1 Title có thể chứa
                // nhiều PartNumber khác nhau, gây mập mờ khi kéo-thả sắp xếp thứ tự, xem yêu cầu user).
                // Sort theo CategorySortOrder (thứ tự HIỂN THỊ do user tự kéo-thả — KHÔNG PHẢI
                // ProjectPosNum, vì 1 PartNumber có thể có nhiều ProjectPosNum khác nhau ở Equipment).
                // Chưa từng sắp xếp (null) → xếp CUỐI, tie-break alphabet theo PartNumber.
                // Gom Sub Folder theo PartNumber (Part ID). Item CHƯA có Part ID (PartNumber rỗng, vd
                // block Add-from-CAD chưa nhập) → fallback gom theo BlockName (File Name) để vẫn hiện trong
                // cây, không bị biến mất.
                var catGroups = bg.Where(x => !string.IsNullOrWhiteSpace(x.PartNumber) || !string.IsNullOrWhiteSpace(x.BlockName))
                                  .GroupBy(x => !string.IsNullOrWhiteSpace(x.PartNumber) ? x.PartNumber : x.BlockName, StringComparer.OrdinalIgnoreCase)
                                  // Lấy số NHỎ NHẤT trong nhóm, không lấy g.First(): chỉ cần 1 view trong
                                  // fitting chưa có số là First() có thể rơi trúng nó → int.MaxValue → cả
                                  // fitting nhảy xuống cuối cây dù các view khác vẫn có số đúng.
                                  .OrderBy(g => g.Min(x => x.CategorySortOrder ?? int.MaxValue))
                                  .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase);
                foreach (var cg in catGroups)
                {
                    string groupKey = cg.Key;   // Part ID nếu có; else Block Name (File Name)
                    string title = cg.First().Title;
                    string displayTitle = string.IsNullOrWhiteSpace(title) ? "Uncategorized" : title.Trim();

                    // Số ở ĐẦU tên node để đọc theo cột dọc — thay cho việc dò cột bên grid (rối mắt).
                    // - Hull: dùng POS thật (mỗi fitting 1 POS duy nhất toàn dự án).
                    // - Equipment: POS khác nhau theo từng panel nên KHÔNG có 1 số chung để hiện; dùng
                    //   CategorySortOrder làm số thứ tự hiển thị (1, 2, 3... theo alphabet lúc add).
                    string posPrefix = "";
                    if (bg.Key == "Fitting In Hull")
                    {
                        var distinctPos = cg.Select(x => (x.ProjectPosNum ?? "").Trim())
                                            .Where(p => p.Length > 0).Distinct().ToList();
                        if (distinctPos.Count == 1) posPrefix = distinctPos[0] + " - ";
                    }
                    else
                    {
                        int? seq = cg.First().CategorySortOrder;
                        if (seq.HasValue) posPrefix = seq.Value.ToString("D3") + " - ";
                    }

                    // CategorySortOrder vẫn quyết định THỨ TỰ (nút ▲/▼), không hiện ra tên node.
                    var subNode = new CategoryNode
                    {
                        CategoryName = $"{posPrefix}{displayTitle} ({groupKey})",
                        Key = groupKey,
                        // Sub Folder = ĐÚNG 1 fitting; bên trong là các VIEW của fitting đó, không phải
                        // "fitting(s)" khác nhau — wording phải phản ánh đúng ý nghĩa này.
                        CountLabel = $"({cg.Count()} view(s))",
                        Items = cg.ToList(),
                        Level = 2,
                        Parent = bomNode
                    };

                    // Accessory hiện thành NHÁNH CON ngay dưới fitting cha: trước đây muốn biết fitting có
                    // accessory nào phải mở cửa sổ Sub-BOM từng cái, trên cây không có dấu hiệu gì.
                    // Level 3 nên KHÔNG dời được bằng ▲/▼ (GetMovableSelection chỉ nhận Level 2) — thứ tự
                    // accessory không phải thứ tự cần sắp.
                    var accessories = cg.SelectMany(x => x.Accessories ?? new List<AccessoryItem>())
                                        .GroupBy(a => a.PartId, StringComparer.OrdinalIgnoreCase)
                                        .Select(g => new { PartId = g.Key, Qty = g.Max(a => a.Quantity) })
                                        .OrderBy(a => a.PartId, StringComparer.OrdinalIgnoreCase)
                                        .ToList();

                    foreach (var acc in accessories)
                    {
                        // Lấy tên accessory từ catalog để đọc được, không chỉ trơ mã Part ID.
                        var accItem = catalog.FirstOrDefault(c =>
                            string.Equals(c.PartNumber, acc.PartId, StringComparison.OrdinalIgnoreCase));
                        string accName = accItem != null && !string.IsNullOrWhiteSpace(accItem.Title)
                            ? accItem.Title.Trim() : "Accessory";

                        subNode.Children.Add(new CategoryNode
                        {
                            CategoryName = $"↳ {accName} ({acc.PartId})",
                            Key = acc.PartId,
                            CountLabel = $"× {acc.Qty}",
                            // Click vào nhánh này thì grid hiện chính fitting accessory đó (nếu có trong
                            // catalog) để xem/sửa ngay, không phải đi tìm lại.
                            Items = accItem != null
                                ? catalog.Where(c => string.Equals(c.PartNumber, acc.PartId, StringComparison.OrdinalIgnoreCase)).ToList()
                                : new List<CatalogItem>(),
                            Level = 3,
                            Parent = subNode,
                            IsExpanded = false
                        });
                    }

                    if (accessories.Count > 0)
                    {
                        // Đếm ngay trên nhãn để nhìn lướt là biết fitting nào có accessory, khỏi phải bung
                        // từng nhánh; nhánh con mặc định ĐÓNG để cây không dài gấp đôi.
                        subNode.CountLabel = $"({cg.Count()} view(s), {accessories.Count} acc.)";
                        subNode.IsExpanded = false;
                    }

                    bomNode.Children.Add(subNode);
                }
                roots.Add(bomNode);
            }
            return roots;
        }

        /// <summary>Filter catalog theo chuỗi search (multi-keyword, case-insensitive, AND logic).</summary>
        public static List<CatalogItem> ApplySearch(IEnumerable<CatalogItem> source, string searchText)
        {
            if (source == null) return new List<CatalogItem>();
            if (string.IsNullOrWhiteSpace(searchText)) return source.ToList();

            string[] keywords = searchText.ToLowerInvariant()
                .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            return source.Where(i => keywords.All(kw =>
                (i.PartNumber != null && i.PartNumber.ToLowerInvariant().Contains(kw)) ||
                (i.BlockName != null && i.BlockName.ToLowerInvariant().Contains(kw)) ||
                (i.BlockName != null && i.BlockName.Replace('_', ' ').Replace('-', ' ').ToLowerInvariant().Contains(kw)) ||
                (i.Description != null && i.Description.ToLowerInvariant().Contains(kw)) ||
                (i.Title != null && i.Title.ToLowerInvariant().Contains(kw)) ||
                (i.Designer != null && i.Designer.ToLowerInvariant().Contains(kw)) ||
                (i.EntityType != null && i.EntityType.ToLowerInvariant().Contains(kw))
            )).ToList();
        }
    }
}
