using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Nơi chia sẻ dữ liệu Detail giữa tab **Detail Manager** (bên ghi) và tab **Export BOM** (bên đọc).
    ///
    /// Giữ 2 thứ, theo TỪNG bản vẽ:
    ///   1. **Danh sách khai báo** — tên Detail hợp lệ của bản vẽ, do user quét ở Detail Manager. Bước
    ///      scan BOM dùng làm **bộ lọc**: nhãn đọc được mà không có trong danh sách thì KHÔNG phải
    ///      Detail (vd nhãn view "DETAIL EIL 4"). Danh sách RỖNG = chưa khai báo ⇒ **không lọc gì cả**,
    ///      giữ nguyên hành vi cũ — không được biến việc quên bấm "Get Detail" thành cổng chặn im lặng
    ///      làm cả BOM ra rỗng (đúng bài học số 1 ở đầu SESSION_LOG).
    ///   2. **Xung đột miền** của lần scan gần nhất — miền chứa ≥2 Detail vì thiếu vạch ngăn.
    ///
    /// RAM-only, sống theo phiên AutoCAD (giống <c>BomScanCache</c>): khai báo đọc lại từ bản vẽ rất
    /// nhanh nên không cần bền hoá.
    /// </summary>
    public static class FittingDetailRegistry
    {
        private const string LOG_PREFIX = "[FittingDetailRegistry]";

        private static readonly Dictionary<string, List<DetailDeclaration>> _declared =
            new Dictionary<string, List<DetailDeclaration>>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, List<DetailRegionConflict>> _conflicts =
            new Dictionary<string, List<DetailRegionConflict>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Khoá theo tên bản vẽ; null nếu không có bản vẽ nào đang mở.</summary>
        private static string KeyOf(Document doc) => doc?.Name;

        /// <summary>Bản vẽ đang hoạt động.</summary>
        private static Document ActiveDoc =>
            Application.DocumentManager == null ? null : Application.DocumentManager.MdiActiveDocument;

        #region Danh sách khai báo
        /// <summary>Ghi lại danh sách Detail user vừa quét ở tab Detail Manager.</summary>
        public static void SetDeclared(Document doc, IEnumerable<DetailDeclaration> declarations)
        {
            string key = KeyOf(doc);
            if (key == null) return;

            var list = (declarations ?? Enumerable.Empty<DetailDeclaration>()).ToList();
            _declared[key] = list;

            Debug.WriteLine($"{LOG_PREFIX} Lưu {list.Count} Detail khai báo cho '{key}'.");
        }

        /// <summary>Danh sách khai báo của bản vẽ đang mở (luôn khác null, có thể rỗng).</summary>
        public static List<DetailDeclaration> GetDeclared()
        {
            string key = KeyOf(ActiveDoc);
            List<DetailDeclaration> list;
            return key != null && _declared.TryGetValue(key, out list) ? list : new List<DetailDeclaration>();
        }

        /// <summary>
        /// Tập tên Detail hợp lệ để lọc. **Rỗng nghĩa là KHÔNG lọc** — nơi gọi phải kiểm
        /// <c>Count == 0</c> trước khi dùng, đừng loại sạch dữ liệu khi user chưa khai báo.
        /// </summary>
        public static HashSet<string> GetDeclaredNames()
        {
            return new HashSet<string>(
                GetDeclared().Select(d => d.Name).Where(n => !string.IsNullOrEmpty(n)),
                StringComparer.OrdinalIgnoreCase);
        }
        #endregion

        #region Project / Item
        // Nhập ở tab Detail Manager, dùng ở tab Export BOM khi ghi db_<project>_<drawing>.json.
        private static readonly Dictionary<string, Tuple<string, string>> _projectInfo =
            new Dictionary<string, Tuple<string, string>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Ghi tên Project + Item (T/Z) user nhập ở tab Detail Manager.</summary>
        public static void SetProjectInfo(Document doc, string projectName, string itemName)
        {
            string key = KeyOf(doc);
            if (key == null) return;

            _projectInfo[key] = Tuple.Create(projectName ?? "", itemName ?? "");
            Debug.WriteLine($"{LOG_PREFIX} Project='{projectName}' Item='{itemName}' cho '{key}'.");
        }

        /// <summary>Tên Project của bản vẽ đang mở (rỗng nếu chưa nhập).</summary>
        public static string GetProjectName()
        {
            string key = KeyOf(ActiveDoc);
            Tuple<string, string> v;
            return key != null && _projectInfo.TryGetValue(key, out v) ? v.Item1 : "";
        }

        /// <summary>Mã Item ("T"/"Z") của bản vẽ đang mở (rỗng nếu chưa nhập).</summary>
        public static string GetItemName()
        {
            string key = KeyOf(ActiveDoc);
            Tuple<string, string> v;
            return key != null && _projectInfo.TryGetValue(key, out v) ? v.Item2 : "";
        }
        #endregion

        #region Panel/Detail đang chọn trên palette
        // Tab Export BOM ghi mỗi khi user đổi dropdown; luồng đánh balloon đọc để đối chiếu với
        // container suy ra từ hình học (user chốt 2026-08-14N: *"kiểm tra dropdown list có đúng panel
        // đó hay không, nếu không cảnh báo để người dùng chọn panel đó"*).
        private static readonly Dictionary<string, string> _selectedContainer =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Ghi lại Panel/Detail đang chọn ở tab Export BOM.</summary>
        public static void SetSelectedContainer(Document doc, string containerName)
        {
            string key = KeyOf(doc);
            if (key == null) return;
            _selectedContainer[key] = containerName ?? "";
        }

        /// <summary>Panel/Detail đang chọn của bản vẽ đang mở; rỗng = chưa chọn gì.</summary>
        public static string GetSelectedContainer()
        {
            string key = KeyOf(ActiveDoc);
            string v;
            return key != null && _selectedContainer.TryGetValue(key, out v) ? v : "";
        }
        #endregion

        #region Xung đột miền
        /// <summary>Xoá xung đột của bản vẽ trước khi bắt đầu một lần scan mới.</summary>
        public static void ClearConflicts(Document doc)
        {
            string key = KeyOf(doc);
            if (key != null) _conflicts.Remove(key);
        }

        /// <summary>Ghi nhận một miền chứa nhiều Detail.</summary>
        public static void AddConflict(Document doc, DetailRegionConflict conflict)
        {
            string key = KeyOf(doc);
            if (key == null || conflict == null) return;

            List<DetailRegionConflict> list;
            if (!_conflicts.TryGetValue(key, out list))
            {
                list = new List<DetailRegionConflict>();
                _conflicts[key] = list;
            }
            list.Add(conflict);

            Debug.WriteLine($"{LOG_PREFIX} Xung đột miền: {conflict}");
        }

        /// <summary>Xung đột của lần scan gần nhất trên bản vẽ đang mở (luôn khác null).</summary>
        public static List<DetailRegionConflict> GetConflicts()
        {
            string key = KeyOf(ActiveDoc);
            List<DetailRegionConflict> list;
            return key != null && _conflicts.TryGetValue(key, out list) ? list : new List<DetailRegionConflict>();
        }
        #endregion
    }
}
