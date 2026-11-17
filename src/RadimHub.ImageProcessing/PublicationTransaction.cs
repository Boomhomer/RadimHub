using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.ImageProcessing;

// Explicit overwrite needs namespace isolation, not a check-then-replace window.
// TxF is optional OS functionality: unavailable means a safe refusal, never fallback.
internal sealed class PublicationTransaction : IDisposable
{
    private readonly SafeFileHandle _handle;
    private bool _committed;
    internal PublicationTransaction()
    {
        _handle = CreateTransaction(IntPtr.Zero, IntPtr.Zero, 0, 0, 0, 0, "RadimHub atomic image publication");
        if (_handle.IsInvalid)
        { int error = Marshal.GetLastWin32Error(); _handle.Dispose(); throw new ProcessingFailure(ImageErrorCode.UnsupportedFeature,
            "Bezpečný overwrite vyžaduje dostupné transakce NTFS (TxF); nebyl použit nebezpečný fallback.", WindowsFileSafety.Io(error).Message); }
    }
    internal SafeFileHandle Open(string path, uint access, uint disposition, uint flags)
    {
        var file = CreateFileTransactedW(path, access, 7, IntPtr.Zero, disposition, flags, IntPtr.Zero, _handle, IntPtr.Zero, IntPtr.Zero);
        if (file.IsInvalid) { int error = Marshal.GetLastWin32Error(); file.Dispose(); throw WindowsFileSafety.Io(error); }
        return file;
    }
    internal void Commit()
    {
        if (!CommitTransaction(_handle)) throw WindowsFileSafety.Io(Marshal.GetLastWin32Error());
        _committed = true;
    }
    public void Dispose()
    {
        try { if (!_committed && !RollbackTransaction(_handle)) throw WindowsFileSafety.Io(Marshal.GetLastWin32Error()); }
        finally { _handle.Dispose(); }
    }
    [DllImport("KtmW32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateTransaction(IntPtr attributes, IntPtr unitOfWork, uint options, uint isolation, uint isolationFlags, uint timeout, string description);
    [DllImport("KtmW32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CommitTransaction(SafeFileHandle transaction);
    [DllImport("KtmW32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool RollbackTransaction(SafeFileHandle transaction);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileTransactedW(string path, uint access, uint share, IntPtr attributes, uint disposition,
        uint flags, IntPtr template, SafeFileHandle transaction, IntPtr miniVersion, IntPtr extended);
}
