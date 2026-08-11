using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MCG_FittingManagement.Utilities
{
    /// <summary>
    /// Hộp thoại chọn THƯ MỤC kiểu Explorer (có ô Search, thanh địa chỉ gõ/dán đường dẫn, Quick access)
    /// — dùng <c>IFileOpenDialog</c> của Windows với cờ <c>FOS_PICKFOLDERS</c>.
    /// Thay cho <c>System.Windows.Forms.FolderBrowserDialog</c>: cái đó chỉ có cây thư mục, không tìm
    /// kiếm được, không gõ được đường dẫn — rất chậm khi Project Folder nằm sâu.
    /// Không cần thêm thư viện ngoài; nếu COM lỗi (Windows quá cũ) thì tự rơi về FolderBrowserDialog.
    /// </summary>
    public static class FolderPickerDialog
    {
        private const string LOG_PREFIX = "[FolderPickerDialog]";

        /// <summary>
        /// Mở hộp thoại chọn thư mục. Trả về đường dẫn đã chọn, hoặc null nếu user hủy.
        /// </summary>
        /// <param name="title">Tiêu đề hộp thoại.</param>
        /// <param name="initialFolder">Thư mục mở sẵn ban đầu (null/rỗng = mặc định của Windows).</param>
        /// <param name="owner">HWND cửa sổ cha để hộp thoại modal đúng chỗ; IntPtr.Zero nếu không có.</param>
        public static string Pick(string title, string initialFolder = null, IntPtr owner = default(IntPtr))
        {
            try
            {
                return PickWithComDialog(title, initialFolder, owner);
            }
            catch (Exception ex)
            {
                // Không để lỗi hộp thoại chặn công việc của user — rơi về hộp thoại cũ.
                Debug.WriteLine($"{LOG_PREFIX} IFileOpenDialog lỗi, dùng FolderBrowserDialog: {ex.Message}");
                return PickWithLegacyDialog(title, initialFolder);
            }
        }

        #region Explorer-style dialog (IFileOpenDialog)
        private static string PickWithComDialog(string title, string initialFolder, IntPtr owner)
        {
            var dialog = (IFileOpenDialog)new FileOpenDialogRcw();
            try
            {
                dialog.GetOptions(out uint options);
                // PICKFOLDERS: chọn thư mục thay vì file. FORCEFILESYSTEM: loại thư mục ảo (Libraries...)
                // để đường dẫn trả về luôn là đường dẫn thật dùng được.
                dialog.SetOptions(options | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM);

                if (!string.IsNullOrEmpty(title)) dialog.SetTitle(title);

                // Không có cửa sổ cha thì lấy cửa sổ chính của AutoCAD: hộp thoại modal không chủ dễ
                // hiện SAU LƯNG AutoCAD, user tưởng phần mềm treo.
                if (owner == IntPtr.Zero)
                {
                    try { owner = Process.GetCurrentProcess().MainWindowHandle; }
                    catch (Exception ex) { Debug.WriteLine($"{LOG_PREFIX} Không lấy được HWND chính: {ex.Message}"); }
                }

                if (!string.IsNullOrEmpty(initialFolder) && System.IO.Directory.Exists(initialFolder))
                {
                    try
                    {
                        SHCreateItemFromParsingName(initialFolder, IntPtr.Zero, typeof(IShellItem).GUID, out IShellItem startItem);
                        if (startItem != null) dialog.SetFolder(startItem);
                    }
                    catch (Exception ex)
                    {
                        // Mở sẵn thư mục chỉ là tiện ích — hỏng thì vẫn mở hộp thoại bình thường.
                        Debug.WriteLine($"{LOG_PREFIX} Không set được thư mục ban đầu: {ex.Message}");
                    }
                }

                int hr = dialog.Show(owner);
                if (hr == HRESULT_CANCELLED) return null;      // user bấm Cancel / đóng cửa sổ
                if (hr != 0) Marshal.ThrowExceptionForHR(hr);

                dialog.GetResult(out IShellItem item);
                item.GetDisplayName(SIGDN_FILESYSPATH, out string path);
                return path;
            }
            finally
            {
                Marshal.ReleaseComObject(dialog);
            }
        }
        #endregion

        #region Fallback
        private static string PickWithLegacyDialog(string title, string initialFolder)
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = title,
                ShowNewFolderButton = true,
                SelectedPath = string.IsNullOrEmpty(initialFolder) ? "" : initialFolder
            })
            {
                return dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dlg.SelectedPath : null;
            }
        }
        #endregion

        #region COM interop
        // HRESULT khi user hủy: HRESULT_FROM_WIN32(ERROR_CANCELLED)
        private const int HRESULT_CANCELLED = unchecked((int)0x800704C7);

        private const uint FOS_PICKFOLDERS = 0x00000020;
        private const uint FOS_FORCEFILESYSTEM = 0x00000040;
        private const uint SIGDN_FILESYSPATH = 0x80058000;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr pbc,
            [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItem shellItem);

        /// <summary>CLSID_FileOpenDialog — lớp COM thật của hộp thoại.</summary>
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7"), ClassInterface(ClassInterfaceType.None)]
        private class FileOpenDialogRcw { }

        /// <summary>
        /// IFileOpenDialog — PHẢI khai báo đủ và ĐÚNG THỨ TỰ toàn bộ method kế thừa từ IModalWindow và
        /// IFileDialog, vì COM gọi theo vị trí trong vtable. Thiếu hoặc đảo thứ tự 1 method là gọi nhầm
        /// hàm → crash AutoCAD. Method nào không dùng vẫn phải giữ chỗ.
        /// </summary>
        [ComImport, Guid("d57c7288-d4ad-4768-be02-9d969532d960"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOpenDialog
        {
            // --- IModalWindow ---
            [PreserveSig] int Show(IntPtr parent);

            // --- IFileDialog ---
            void SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);
            void SetFileTypeIndex(uint iFileType);
            void GetFileTypeIndex(out uint piFileType);
            void Advise(IntPtr pfde, out uint pdwCookie);
            void Unadvise(uint dwCookie);
            void SetOptions(uint fos);
            void GetOptions(out uint pfos);
            void SetDefaultFolder(IShellItem psi);
            void SetFolder(IShellItem psi);
            void GetFolder(out IShellItem ppsi);
            void GetCurrentSelection(out IShellItem ppsi);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
            void GetResult(out IShellItem ppsi);
            void AddPlace(IShellItem psi, int alignment);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);
            void Close(int hr);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
            void SetFilter(IntPtr pFilter);

            // --- IFileOpenDialog ---
            void GetResults(out IntPtr ppenum);
            void GetSelectedItems(out IntPtr ppsai);
        }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IShellItem psi, uint hint, out int piOrder);
        }
        #endregion
    }
}
