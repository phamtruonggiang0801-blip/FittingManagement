using System;
using System.Diagnostics;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Kênh báo "dữ liệu fitting vừa đổi" cho mọi UI đang mở — nền tảng của yêu cầu **binding 2
    /// chiều** giữa tab Fitting Manager và cửa sổ Fitting Database (spec mục 1).
    ///
    /// Sửa ở bên nào cũng đi qua <see cref="FittingCatalogStore"/>, store bắn sự kiện, các View đã
    /// đăng ký tự nạp lại. Nhờ vậy 2 UI không cần biết nhau, tránh phụ thuộc vòng.
    ///
    /// ⚠️ View ĐĂNG KÝ thì PHẢI HUỶ đăng ký khi đóng (event static giữ tham chiếu tới View ⇒ rò rỉ
    /// bộ nhớ và View chết vẫn bị gọi).
    /// </summary>
    public static class FittingDataChangedNotifier
    {
        private const string LOG_PREFIX = "[FittingDataChangedNotifier]";

        /// <summary>Bắn sau khi dữ liệu fitting của bản vẽ thay đổi.</summary>
        public static event Action Changed;

        private static int _suspendCount;
        private static bool _pendingWhileSuspended;

        /// <summary>
        /// Báo dữ liệu đã đổi. Nếu đang trong <see cref="Batch"/> thì gộp lại, chỉ bắn 1 lần khi
        /// kết thúc batch.
        /// </summary>
        public static void Notify()
        {
            if (_suspendCount > 0)
            {
                _pendingWhileSuspended = true;
                return;
            }
            Debug.WriteLine($"{LOG_PREFIX} Bắn sự kiện Changed.");
            Changed?.Invoke();
        }

        /// <summary>
        /// Gộp thông báo cho thao tác hàng loạt (import nhiều fitting, gán position cả nhóm...).
        /// Không có nó thì ghi N record sẽ bắn N sự kiện ⇒ UI nạp lại N lần, treo máy.
        ///
        /// <code>
        /// using (FittingDataChangedNotifier.Batch())
        /// {
        ///     foreach (var rec in records) FittingCatalogStore.Save(tr, db, btr, rec);
        /// } // ← chỉ bắn 1 sự kiện tại đây
        /// </code>
        /// </summary>
        public static IDisposable Batch() => new BatchScope();

        private sealed class BatchScope : IDisposable
        {
            private bool _disposed;

            public BatchScope()
            {
                _suspendCount++;
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;

                _suspendCount--;
                if (_suspendCount > 0 || !_pendingWhileSuspended) return;

                _pendingWhileSuspended = false;
                Debug.WriteLine($"{LOG_PREFIX} Kết thúc batch — bắn 1 sự kiện gộp.");
                Changed?.Invoke();
            }
        }
    }
}
