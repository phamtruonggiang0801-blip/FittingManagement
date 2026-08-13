using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Autodesk.AutoCAD.ApplicationServices;
using MCG_FittingManagement.Models.FittingManagement;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Trạng thái palette RIÊNG cho từng bản vẽ.
    ///
    /// Yêu cầu nghiệp vụ: "palette mở ở bản vẽ nào thì chỉ valid cho bản vẽ đó". Toàn plugin chỉ có
    /// MỘT PaletteSet và MỘT thể hiện của mỗi UserControl (CLAUDE.md §9 cấm tạo cái thứ hai), nên
    /// mọi field của View trên thực tế là biến toàn cục — đổi bản vẽ là thấy dữ liệu bản vẽ cũ.
    /// Lớp này tách phần dữ liệu đó ra theo từng <see cref="Document"/>.
    ///
    /// ⚠️ **Chỉ chứa DỮ LIỆU CỦA BẢN VẼ.** Thói quen làm việc (2 checkbox lọc, từ khoá tìm kiếm)
    /// cố ý để TOÀN CỤC: chúng không phải dữ liệu bản vẽ, bắt user tick lại mỗi lần đổi bản vẽ là
    /// phiền vô cớ.
    ///
    /// **Vòng đời:** state chết cùng bản vẽ (<see cref="Forget"/> gọi khi document đóng). Cố ý
    /// KHÔNG nhớ theo đường dẫn file: giữa hai lần mở, file có thể đã bị người khác sửa hoặc chính
    /// user Undo/Purge rồi đóng không lưu — khi đó cache cũ là SAI, đúng loại lỗi mà lớp này sinh
    /// ra để diệt.
    /// </summary>
    public sealed class FittingDocumentState
    {
        private const string LOG_PREFIX = "[FittingDocumentState]";

        #region Dữ liệu theo bản vẽ

        /// <summary>Kết quả Scan gần nhất CỦA BẢN VẼ NÀY. Null = chưa scan.</summary>
        public FittingScanResult ScanResult { get; set; }

        /// <summary>Màu Position của lần gán gần nhất, theo FittingGuid.</summary>
        public Dictionary<string, PositionChangeKind> Highlight { get; } =
            new Dictionary<string, PositionChangeKind>(StringComparer.Ordinal);

        /// <summary>Vị trí kế tiếp sẽ zoom tới, theo FittingGuid.</summary>
        public Dictionary<string, int> ZoomCursor { get; } =
            new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>BlockGuid của các view block vừa được ADD LẠI — dấu vàng trên nút zoom.</summary>
        public HashSet<string> ReAdded { get; } = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// User có muốn palette mở ở bản vẽ này không.
        ///
        /// Ghi lại Ý ĐỊNH CỦA USER, không phải trạng thái hiện thời của PaletteSet — khi tool tự ẩn
        /// palette lúc chuyển bản vẽ thì KHÔNG được đụng vào cờ này, nếu không đi một vòng rồi quay
        /// lại là palette tự mở dù user đã chủ động đóng nó.
        /// </summary>
        public bool PaletteVisible { get; set; }

        #endregion

        #region Sổ đăng ký theo Document

        // ConditionalWeakTable thay cho Dictionary: khoá được giữ YẾU, nên dù có sót lời gọi
        // Forget (AutoCAD không bắn event vì lý do nào đó) thì state vẫn được GC thu hồi cùng
        // Document — không rò rỉ bộ nhớ khi user mở hàng chục bản vẽ trong một phiên.
        private static readonly ConditionalWeakTable<Document, FittingDocumentState> _states =
            new ConditionalWeakTable<Document, FittingDocumentState>();

        // Dùng khi không có bản vẽ nào đang mở. Có nó thì mọi nơi gọi không phải kiểm null.
        private static readonly FittingDocumentState _detached = new FittingDocumentState();

        /// <summary>Bắn khi bản vẽ hoạt động đổi — View đăng ký để nạp lại theo bản vẽ mới.</summary>
        public static event Action ActiveDocumentChanged;

        /// <summary>
        /// State của <paramref name="doc"/>, tự tạo nếu chưa có.
        ///
        /// Khoá là ĐỐI TƯỢNG Document chứ không phải <c>Document.Name</c>: nhiều bản vẽ chưa lưu
        /// có thể trùng tên ("Drawing1.dwg"), và SAVEAS làm đổi tên giữa chừng — dùng tên làm khoá
        /// là lẫn state của hai bản vẽ vào nhau.
        /// </summary>
        public static FittingDocumentState For(Document doc)
        {
            if (doc == null) return _detached;
            return _states.GetValue(doc, _ => new FittingDocumentState());
        }

        /// <summary>
        /// State của bản vẽ đang hoạt động. KHÔNG BAO GIỜ null — không có bản vẽ nào mở thì trả về
        /// một state rời, để nơi gọi khỏi phải kiểm null ở mọi dòng.
        /// </summary>
        public static FittingDocumentState Current => For(AcadApp.DocumentManager?.MdiActiveDocument);

        /// <summary>Xoá state khi bản vẽ đóng — quyết định đã chốt: đóng bản vẽ là bắt đầu lại từ đầu.</summary>
        public static void Forget(Document doc)
        {
            if (doc == null) return;
            if (_states.Remove(doc))
                Debug.WriteLine($"{LOG_PREFIX} Đã xoá state của '{doc.Name}'.");
        }

        /// <summary>PaletteManager gọi sau khi đã chuyển palette sang bản vẽ mới.</summary>
        public static void NotifyActiveDocumentChanged()
        {
            Debug.WriteLine($"{LOG_PREFIX} Bản vẽ hoạt động đã đổi — báo cho các View nạp lại.");
            ActiveDocumentChanged?.Invoke();
        }

        #endregion
    }
}
