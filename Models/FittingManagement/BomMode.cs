namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>
    /// Chế độ bóc BOM: Equipment (ma trận theo panel) hoặc Hull (form theo template Excel).
    /// Đặt ở Models để tầng Services dùng được mà không phải using ngược lên Views.
    /// </summary>
    public enum BomMode { Equipment, Hull }
}
