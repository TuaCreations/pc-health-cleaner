using System.IO;
using System.Runtime.InteropServices;
using PcHealth.Core;

namespace PcHealth.App;

/// <summary>
/// Sends files to the Recycle Bin using the Windows shell, so anything removed
/// by mistake can be restored from the Recycle Bin.
/// </summary>
public sealed class RecycleBinRemover : IFileRemover
{
    public string Mode => "RecycleBin";

    public void Remove(string path)
    {
        var op = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE,
            // The shell expects a double-null-terminated list of paths.
            pFrom = path + "\0\0",
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_SILENT,
        };

        int result = SHFileOperation(ref op);
        if (result != 0 || op.fAnyOperationsAborted)
        {
            // Most often the file is in use by another program.
            throw new IOException($"Windows could not move the file to the Recycle Bin (code 0x{result:X}).");
        }
    }

    private const uint FO_DELETE = 0x0003;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOERRORUI = 0x0400;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        [MarshalAs(UnmanagedType.LPWStr)] public string pFrom;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);
}
