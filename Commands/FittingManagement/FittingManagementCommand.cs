using System.Diagnostics;
using Autodesk.AutoCAD.Runtime;
using MCG_FittingManagement.Commands; // Gọi đến PaletteManager của hệ thống

namespace MCG_FittingManagement.Commands.FittingManagement
{
    /// <summary>
    /// Đăng ký 1 lệnh duy nhất để gọi toàn bộ giao diện Fitting Tools.
    /// Toàn bộ thao tác nghiệp vụ sẽ được điều khiển qua các Button trên giao diện.
    /// </summary>
    public class FittingManagementCommand
    {
        private const string LOG_PREFIX = "[FittingCommand]";

        // Kỹ sư chỉ cần gõ lệnh này để mở UI
        [CommandMethod("MCG_Fitting", CommandFlags.Modal)]
        public void ShowFittingTools()
        {
            Debug.WriteLine($"{LOG_PREFIX} Kích hoạt lệnh MCG_Fitting...");

            // Gọi Singleton PaletteManager để bật giao diện (3 tab: Fitting Table / Fitting Handle / Block Utilities)
            PaletteManager.Instance.Show();
        }
    }
}