using System.Collections.Generic;
using System.Diagnostics;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>Một bảng cần vẽ: danh sách view block + tiêu đề bảng.</summary>
    public class FittingInsertBatch
    {
        public List<CatalogItem> Items { get; set; } = new List<CatalogItem>();
        public string Title { get; set; }
    }

    /// <summary>
    /// Chuyển yêu cầu "vẽ Fitting Table" từ palette sang lệnh <c>MCG_InsertFittingTable</c>.
    ///
    /// **Vì sao phải đi vòng qua lệnh thay vì gọi thẳng service:**
    /// <c>InsertFittingTable</c> có hỏi tương tác trên dòng lệnh (<c>ed.GetEntity</c> chọn bảng cũ,
    /// <c>ed.GetPoint</c> chọn điểm chèn). Gọi từ event handler của WPF là chạy NGOÀI ngữ cảnh lệnh
    /// AutoCAD, các prompt đó bị huỷ ngay ⇒ triệu chứng "màn hình nháy rồi lệnh biến mất, phải bấm
    /// vài lần mới ăn". Đưa về lệnh qua <c>SendStringToExecute</c> thì prompt chạy đúng ngữ cảnh.
    ///
    /// **Vì sao là DANH SÁCH batch chứ không phải một:** Hull và Panel phải ra HAI bảng riêng,
    /// mỗi bảng một tiêu đề và một điểm chèn. Gộp chung một bảng là sai nghiệp vụ.
    ///
    /// Cùng cách làm với <see cref="FittingAddTarget"/> — lệnh và View không có đường tham chiếu
    /// tới nhau nên phải gửi qua chỗ static trung gian.
    /// </summary>
    public static class FittingInsertRequest
    {
        private const string LOG_PREFIX = "[FittingInsertRequest]";

        private static List<FittingInsertBatch> _batches;

        /// <summary>View đặt yêu cầu ngay trước khi bắn lệnh.</summary>
        public static void Set(List<FittingInsertBatch> batches)
        {
            _batches = batches;

            int views = 0;
            foreach (FittingInsertBatch b in batches ?? new List<FittingInsertBatch>())
                views += b.Items?.Count ?? 0;

            Debug.WriteLine($"{LOG_PREFIX} Đã đặt yêu cầu vẽ {batches?.Count ?? 0} bảng, tổng {views} view block.");
        }

        /// <summary>
        /// Lệnh lấy yêu cầu ra và XOÁ luôn (dùng một lần).
        /// Xoá ngay để user gõ lại <c>MCG_InsertFittingTable</c> bằng tay không vô tình vẽ lại lô cũ.
        /// Trả false nếu không có yêu cầu nào đang chờ.
        /// </summary>
        public static bool TryTake(out List<FittingInsertBatch> batches)
        {
            batches = _batches;
            _batches = null;

            return batches != null && batches.Count > 0;
        }
    }
}
