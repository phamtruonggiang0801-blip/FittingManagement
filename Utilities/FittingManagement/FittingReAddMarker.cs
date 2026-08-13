using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Ghi nhớ các view block vừa được ADD LẠI (block đã có sẵn trong catalog mà user vẫn chọn
    /// thêm lần nữa) để grid chấm dấu vàng ● ở cột ngoài cùng.
    ///
    /// Là trạng thái HIỂN THỊ TẠM, cố ý KHÔNG lưu xuống Xrecord/NOD: nó trả lời câu hỏi "lần thao
    /// tác vừa rồi tôi đã đụng vào dòng nào", không phải thuộc tính của fitting. Lưu xuống bản vẽ
    /// thì dấu vàng sẽ còn nguyên ở phiên làm việc sau — vô nghĩa.
    ///
    /// Vòng đời: Command đánh dấu sau khi ghi → grid tự nạp lại (qua notifier) và vẽ dấu →
    /// user bấm **Scan Fitting Table** thì <see cref="Clear"/> xoá sạch.
    ///
    /// Static vì bên đánh dấu (Command) và bên đọc (View) không có đường tham chiếu tới nhau,
    /// giống vai trò của <see cref="FittingDataChangedNotifier"/>.
    ///
    /// Dữ liệu thật nằm trong <see cref="FittingDocumentState"/> của BẢN VẼ ĐANG HOẠT ĐỘNG — lớp
    /// này chỉ là lối vào cho gọn. Cả bên đánh dấu (lệnh Add, chạy trên bản vẽ hiện tại) lẫn bên
    /// đọc (grid, vẽ bản vẽ hiện tại) đều thao tác trên đúng bản vẽ đó, nên "active document" luôn
    /// là ngữ cảnh đúng.
    /// </summary>
    public static class FittingReAddMarker
    {
        private const string LOG_PREFIX = "[FittingReAddMarker]";

        private static HashSet<string> Marks => FittingDocumentState.Current.ReAdded;

        /// <summary>Số view block đang được đánh dấu trên bản vẽ hiện tại.</summary>
        public static int Count => Marks.Count;

        /// <summary>Đánh dấu thêm — KHÔNG xoá dấu cũ, để 2 lần Add liên tiếp cùng hiện dấu.</summary>
        public static void Mark(IEnumerable<string> blockGuids)
        {
            if (blockGuids == null) return;

            HashSet<string> marks = Marks;
            foreach (string guid in blockGuids)
            {
                if (!string.IsNullOrEmpty(guid)) marks.Add(guid);
            }
            Debug.WriteLine($"{LOG_PREFIX} Đang đánh dấu {marks.Count} view block add lại.");
        }

        /// <summary>True nếu view block này vừa được add lại.</summary>
        public static bool IsMarked(string blockGuid) =>
            !string.IsNullOrEmpty(blockGuid) && Marks.Contains(blockGuid);

        /// <summary>Xoá toàn bộ dấu của bản vẽ hiện tại — gọi khi user chủ động bấm Scan.</summary>
        public static void Clear()
        {
            HashSet<string> marks = Marks;
            if (marks.Count == 0) return;
            marks.Clear();
            Debug.WriteLine($"{LOG_PREFIX} Đã xoá dấu add lại.");
        }
    }
}
