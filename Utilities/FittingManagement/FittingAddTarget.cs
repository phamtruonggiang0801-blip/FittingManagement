using System.Diagnostics;

namespace MCG_FittingManagement.Utilities.FittingManagement
{
    /// <summary>
    /// Nhóm BOM mà fitting mới sẽ được thêm vào — do hai checkbox **Fittings In Hull /
    /// Fittings In Panel** trên tab Fitting Manager quyết định.
    ///
    /// Phải là static holder vì lệnh <c>MCG_AddFittingFromCad</c> chạy qua
    /// <c>SendStringToExecute</c>, hoàn toàn tách khỏi View — không có đường nào truyền tham số
    /// trực tiếp. Cùng cách làm với <see cref="FittingReAddMarker"/> và
    /// <see cref="FittingDataChangedNotifier"/>.
    ///
    /// <see cref="Current"/> rỗng nghĩa là **chưa xác định** (user tick cả hai hoặc bỏ tick cả
    /// hai) ⇒ lệnh Add phải hỏi user, KHÔNG được tự chọn hộ. Đoán sai thì fitting rơi vào nhầm
    /// bảng BOM mà không ai biết.
    /// </summary>
    public static class FittingAddTarget
    {
        private const string LOG_PREFIX = "[FittingAddTarget]";

        /// <summary>
        /// <see cref="FittingBomType.Hull"/> | <see cref="FittingBomType.Equipment"/> | "" (chưa rõ).
        /// </summary>
        public static string Current { get; private set; } = "";

        /// <summary>View gọi mỗi khi bộ lọc đổi. Giá trị lạ bị quy về rỗng (= chưa rõ).</summary>
        public static void Set(string bomType)
        {
            string normalized = FittingBomType.Normalize(bomType);
            if (normalized == Current) return;

            Current = normalized;
            Debug.WriteLine($"{LOG_PREFIX} Nhóm đích cho fitting mới: " +
                            $"{(string.IsNullOrEmpty(Current) ? "(chưa xác định — sẽ hỏi user)" : Current)}.");
        }
    }
}
