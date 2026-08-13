using System;
using System.Diagnostics;
using AcadError = Autodesk.AutoCAD.Runtime.Exception;
using ErrorStatus = Autodesk.AutoCAD.Runtime.ErrorStatus;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Đổi exception thành câu user hiểu được (CLAUDE.md §8: tầng View hiển thị thông báo thân
    /// thiện, không ném mã lỗi thô ra màn hình).
    ///
    /// Lý do tồn tại: AutoCAD ném <see cref="AcadError"/> có <c>Message</c> đúng bằng tên hằng số,
    /// ví dụ <c>"eLockViolation"</c>. Bật nguyên chuỗi đó lên hộp thoại thì user không biết chuyện
    /// gì xảy ra, cũng chẳng biết phải làm gì tiếp.
    ///
    /// Chi tiết kỹ thuật KHÔNG mất đi — vẫn ghi đủ vào Debug log cho lập trình viên.
    /// </summary>
    public static class FittingErrorText
    {
        private const string LOG_PREFIX = "[FittingErrorText]";

        /// <summary>
        /// Câu mô tả dành cho user. Ghi nguyên văn exception vào log rồi trả về lời giải thích
        /// kèm hướng xử lý.
        /// </summary>
        public static string Describe(Exception ex)
        {
            if (ex == null) return "An unknown error occurred.";

            Debug.WriteLine($"{LOG_PREFIX} {ex.GetType().Name}: {ex.Message}");
            Debug.WriteLine($"{LOG_PREFIX} Stack trace:\n{ex.StackTrace}");

            if (ex is AcadError acadEx) return DescribeAcad(acadEx);

            if (ex is System.IO.IOException)
                return "Could not read or write the file: " + ex.Message +
                       "\n\nCheck whether it is open in another program.";

            if (ex is UnauthorizedAccessException)
                return "No permission to write to the target folder.\n\n" + ex.Message;

            return ex.Message;
        }

        /// <summary>
        /// Dịch mã lỗi của AutoCAD. Chỉ liệt kê những mã tool này thực sự có thể gặp — thêm mã
        /// chưa từng gặp chỉ làm bảng phình ra mà không giúp được ai.
        /// </summary>
        private static string DescribeAcad(AcadError ex)
        {
            switch (ex.ErrorStatus)
            {
                case ErrorStatus.LockViolation:
                    return "AutoCAD is busy, so the drawing could not be written to.\n\n" +
                           "This usually means a command is still running. Press Esc a few times " +
                           "to end it, then try again.";

                case ErrorStatus.NotOpenForWrite:
                    return "Internal error: tried to write to an object opened read-only.\n\n" +
                           "This is a bug in the tool, not something you did wrong. Please report it " +
                           "together with the steps you just took.";

                case ErrorStatus.NoDocument:
                    return "No drawing is open.";

                case ErrorStatus.KeyNotFound:
                case ErrorStatus.NullObjectId:
                    return "The object could not be found.\n\n" +
                           "It may have been erased or renamed. Press Scan to reload, then try again.";

                case ErrorStatus.WasErased:
                    return "That object has been erased from the drawing.\n\nPress Scan to reload the list.";

                case ErrorStatus.FileAccessErr:
                case ErrorStatus.FileNotFound:
                    return "A required file could not be opened.\n\n" + ex.Message;

                default:
                    // Vẫn nêu mã gốc để lập trình viên tra được, nhưng kèm câu giải thích.
                    return $"AutoCAD refused this operation (error code: {ex.ErrorStatus}).\n\n" +
                           "Try pressing Esc to end any running command, then repeat. If it keeps " +
                           "failing, please report the error code above.";
            }
        }

        /// <summary>
        /// Bản RÚT GỌN một dòng, dùng cho thanh trạng thái của palette (không xuống dòng).
        /// </summary>
        public static string DescribeShort(Exception ex)
        {
            string full = Describe(ex);
            int cut = full.IndexOf('\n');
            return cut > 0 ? full.Substring(0, cut).Trim() : full;
        }
    }
}
