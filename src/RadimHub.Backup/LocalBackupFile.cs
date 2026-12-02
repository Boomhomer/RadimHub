using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.Backup;

internal readonly record struct LocalBackupIdentity(uint Volume, ulong FileIndex);

internal static class LocalBackupFile
{
    private const uint ReadAndDelete = 0x80010000; // GENERIC_READ | DELETE
    private const uint OpenReparsePoint = 0x00200000;
    private const int FileDispositionInfo = 4;

    // Keep write and delete sharing disabled through verification and disposition.
    // If any identity or path evidence is unavailable, the caller leaves the file alone.
    internal static bool CheckAndMaybeDelete(string path, LocalBackupIdentity identity, int size, string digest, bool delete)
    {
        using var handle = CreateFileW(path, ReadAndDelete, FileShare.Read, 0, FileMode.Open, OpenReparsePoint, 0);
        if (handle.IsInvalid || Identify(handle, path) != identity) return false;
        using var stream = new FileStream(handle, FileAccess.Read);
        if (stream.Length != size || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(stream), Convert.FromHexString(digest)))
            return false;
        if (delete && !SetFileInformationByHandle(handle, FileDispositionInfo, [1], 1)) throw LastError();
        return true;
    }

    internal static LocalBackupIdentity Identify(SafeFileHandle handle, string expectedPath)
    {
        if (!GetFileInformationByHandle(handle, out var info)) throw LastError();
        if (info.LinkCount != 1 || (info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new IOException("Místní kopie musí být samostatný soubor.");
        var buffer = new StringBuilder(expectedPath.Length + 16);
        uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
        if (length == 0 || length >= buffer.Capacity ||
            !buffer.ToString().Equals(@"\\?\" + expectedPath, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Skutečná cesta místní kopie neodpovídá očekávanému cíli.");
        ulong fileIndex = ((ulong)info.IndexHigh << 32) | info.IndexLow;
        if (fileIndex == 0) throw new IOException("Svazek neposkytl identitu souboru.");
        return new(info.Volume, fileIndex);
    }

    private static IOException LastError() => new("Nepodařilo se ověřit nebo upravit místní kopii.", new Win32Exception(Marshal.GetLastWin32Error()));

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfo
    {
        public FileAttributes Attributes;
        public FILETIME Creation, Access, Write;
        public uint Volume, SizeHigh, SizeLow, LinkCount, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
        nint security, FileMode disposition, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInfo info);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, uint size, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int kind, byte[] information, uint size);
}
