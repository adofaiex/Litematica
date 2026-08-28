using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Litematica
{
    /// <summary>
    /// Minimal Windows IFileDialog wrapper for import/export. Returns null on
    /// any failure (including non-Windows platforms).
    /// </summary>
    internal static class LmFileDialog
    {
        public static string? ShowOpenFileDialog(string title, string filter, string initialDirectory)
        {
            try
            {
                if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return null;
                var dialog = (IFileOpenDialog)new FileOpenDialog();
                try
                {
                    if (!string.IsNullOrEmpty(title)) dialog.SetTitle(title);
                    SetFolder((IFileDialogCommon)dialog, initialDirectory);
                    SetFileTypes((IFileDialogCommon)dialog, filter);
                    if (dialog.Show(IntPtr.Zero) != 0) return null;
                    dialog.GetResult(out var item);
                    item.GetDisplayName(SIGDN.FILESYSPATH, out var pszFilePath);
                    var path = Marshal.PtrToStringUni(pszFilePath);
                    Marshal.FreeCoTaskMem(pszFilePath);
                    Marshal.ReleaseComObject(item);
                    return path;
                }
                finally { Marshal.ReleaseComObject(dialog); }
            }
            catch { return null; }
        }

        public static string? ShowSaveFileDialog(string title, string filter, string initialDirectory, string defaultFileName)
        {
            try
            {
                if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return null;
                var dialog = (IFileSaveDialog)new FileSaveDialog();
                try
                {
                    if (!string.IsNullOrEmpty(title)) dialog.SetTitle(title);
                    if (!string.IsNullOrEmpty(defaultFileName)) dialog.SetFileName(defaultFileName);
                    SetFolder((IFileDialogCommon)dialog, initialDirectory);
                    SetFileTypes((IFileDialogCommon)dialog, filter);
                    if (dialog.Show(IntPtr.Zero) != 0) return null;
                    dialog.GetResult(out var item);
                    item.GetDisplayName(SIGDN.FILESYSPATH, out var pszFilePath);
                    var path = Marshal.PtrToStringUni(pszFilePath);
                    Marshal.FreeCoTaskMem(pszFilePath);
                    Marshal.ReleaseComObject(item);
                    return path;
                }
                finally { Marshal.ReleaseComObject(dialog); }
            }
            catch { return null; }
        }

        private static void SetFolder(IFileDialogCommon dialog, string initialDirectory)
        {
            if (string.IsNullOrEmpty(initialDirectory)) return;
            var iid = IID_IShellItem;
            if (SHCreateItemFromParsingName(initialDirectory, IntPtr.Zero, ref iid, out var item) == 0)
            {
                dialog.SetFolder(item);
                Marshal.ReleaseComObject(item);
            }
        }

        private static void SetFileTypes(IFileDialogCommon dialog, string filter)
        {
            var specs = ParseFilter(filter);
            if (specs.Length > 0)
                dialog.SetFileTypes((uint)specs.Length, specs);
        }

        private static COMDLG_FILTERSPEC[] ParseFilter(string filter)
        {
            if (string.IsNullOrEmpty(filter)) return Array.Empty<COMDLG_FILTERSPEC>();
            var parts = filter.Split('|');
            if (parts.Length % 2 != 0) return Array.Empty<COMDLG_FILTERSPEC>();
            var specs = new COMDLG_FILTERSPEC[parts.Length / 2];
            for (var i = 0; i < specs.Length; i++)
            {
                specs[i].pszName = parts[i * 2];
                specs[i].pszSpec = parts[i * 2 + 1];
            }
            return specs;
        }

        #region COM interfaces

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct COMDLG_FILTERSPEC
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string pszName;
            [MarshalAs(UnmanagedType.LPWStr)] public string pszSpec;
        }

        private enum SIGDN : uint { FILESYSPATH = 0x80058000 }

        // Shared vtable prefix of IFileDialog. Casting the concrete dialog to this
        // interface is safe because both kinds start with the same IUnknown + IFileDialog slots.
        [ComImport]
        [Guid("42f85136-db7e-439c-85f1-e4075d135fc8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileDialogCommon
        {
            [MethodImpl(MethodImplOptions.InternalCall, MethodCodeType = MethodCodeType.Runtime)]
            [PreserveSig] uint Show(IntPtr hwndOwner);
            void SetFileTypes(uint cFileTypes, [MarshalAs(UnmanagedType.LPArray)] COMDLG_FILTERSPEC[] rgFilterSpec);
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
            void SetFileName(string pszName);
            void GetFileName(out string pszName);
            void SetTitle(string pszTitle);
            void SetOkButtonLabel(string pszText);
            void SetFileNameLabel(string pszLabel);
            void GetResult(out IShellItem ppsi);
        }

        [ComImport]
        [Guid("42f85136-db7e-439c-85f1-e4075d135fc8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOpenDialog : IFileDialogCommon
        {
        }

        [ComImport]
        [Guid("84bccd23-5fde-4cdb-aea4-af64b83d78ab")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileSaveDialog : IFileDialogCommon
        {
            void SetSaveAsItem(IShellItem psi);
            void SetProperties(IntPtr pStore);
            void SetCollectedProperties(IntPtr pList, int fAppendDefault);
            void GetProperties(out IntPtr ppStore);
            void ApplyProperties(IShellItem psi, IntPtr pStore, IntPtr hwnd, IntPtr pSink);
        }

        [ComImport]
        [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(SIGDN sigdnName, out IntPtr ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IShellItem psi, uint hint, out int piOrder);
        }

        [ComImport]
        [Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialog { }

        [ComImport]
        [Guid("C0B4E2F3-BA21-4773-8DBA-335EC946EB8B")]
        private class FileSaveDialog { }

        private static readonly Guid IID_IShellItem = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern int SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            ref Guid riid,
            [MarshalAs(UnmanagedType.Interface, IidParameterIndex = 2)] out IShellItem ppv);

        #endregion
    }
}
