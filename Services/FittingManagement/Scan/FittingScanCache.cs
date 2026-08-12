using System;
using System.Diagnostics;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Services.FittingManagement.Scan
{
    /// <summary>
    /// Giữ kết quả Scan Fitting Table GẦN NHẤT trong RAM, sống ngoài vòng đời của palette/cửa sổ
    /// nên đóng/mở lại tab không phải scan lại.
    ///
    /// Khác <see cref="BomScanCache"/> ở chỗ CHỈ giữ 1 kết quả (không gộp nhiều bản vẽ): sau pivot,
    /// database chính là bản vẽ đang mở, nên gộp dữ liệu nhiều bản vẽ là sai về mặt nghiệp vụ.
    /// Đổi bản vẽ ⇒ cache của bản vẽ cũ bị bỏ, buộc scan lại.
    ///
    /// Đây chỉ là cache hiển thị — nguồn gốc luôn là NOD trong bản vẽ. Mất cache không mất dữ liệu.
    /// </summary>
    public static class FittingScanCache
    {
        private const string LOG_PREFIX = "[FittingScanCache]";

        private static string _drawingKey;
        private static FittingScanResult _result;

        /// <summary>Kết quả scan đang giữ, hoặc null nếu chưa scan / đã đổi bản vẽ.</summary>
        public static FittingScanResult Current => _result;

        /// <summary>true nếu đang có kết quả hợp lệ cho <paramref name="drawingKey"/>.</summary>
        public static bool HasResultFor(string drawingKey) =>
            _result != null && string.Equals(_drawingKey, drawingKey, StringComparison.OrdinalIgnoreCase);

        /// <summary>Lưu kết quả scan cho 1 bản vẽ, thay thế kết quả cũ.</summary>
        public static void Set(string drawingKey, FittingScanResult result)
        {
            _drawingKey = drawingKey;
            _result = result;
            Debug.WriteLine($"{LOG_PREFIX} Đã lưu kết quả scan cho '{drawingKey}' — " +
                            $"{result?.Groups?.Count ?? 0} fitting.");
        }

        /// <summary>Xoá cache — gọi khi dữ liệu vừa bị thay đổi ngoài luồng scan (import, xoá block...).</summary>
        public static void Invalidate()
        {
            if (_result == null) return;
            _drawingKey = null;
            _result = null;
            Debug.WriteLine($"{LOG_PREFIX} Cache đã bị xoá — lần hiển thị tới sẽ scan lại.");
        }
    }
}
