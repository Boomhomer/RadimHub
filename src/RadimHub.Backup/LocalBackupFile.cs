using System.Buffers.Binary;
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
    private const uint ReadWriteAndDelete = 0xc0010000; // GENERIC_READ | GENERIC_WRITE | DELETE
    private const uint OpenReparsePoint = 0x00200000;
    private const uint BackupSemantics = 0x02000000;
    private const int FileRenameInfo = 3;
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

    internal static LocalBackupIdentity Identify(SafeFileHandle handle, string expectedPath, bool directory = false)
    {
        if (!GetFileInformationByHandle(handle, out var info)) throw LastError();
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0 ||
            ((info.Attributes & FileAttributes.Directory) != 0) != directory || (!directory && info.LinkCount != 1))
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

    internal static SafeFileHandle HoldDirectory(string path) => HoldDirectory(path, 0x80);

    // Attribute-only handles do not deny rename on Windows. Include directory read access
    // for the lifetime of an isolated qualification, without requesting write or delete.
    internal static SafeFileHandle HoldQualificationDirectory(string path) => HoldDirectory(path, 0x81);

    private static SafeFileHandle HoldDirectory(string path, uint access)
    {
        var handle = CreateFileW(path, access, FileShare.ReadWrite, 0, FileMode.Open, OpenReparsePoint | BackupSemantics, 0);
        try
        {
            if (handle.IsInvalid) throw LastError();
            _ = Identify(handle, path, directory: true);
            return handle;
        }
        catch { handle.Dispose(); throw; }
    }

    internal static FileStream CreateOwned(string path)
    {
        var handle = CreateFileW(path, ReadWriteAndDelete, FileShare.Read, 0, FileMode.CreateNew, OpenReparsePoint, 0);
        if (!handle.IsInvalid)
        {
            try { return new FileStream(handle, FileAccess.ReadWrite, 1); }
            catch { handle.Dispose(); throw; }
        }
        var error = LastError();
        handle.Dispose();
        throw error;
    }

    // A runtime exclusion lease, not persisted plan or recovery evidence. It is never deleted by opening it.
    internal static FileStream OpenExclusiveLease(string path)
    {
        var handle = CreateFileW(path, 0xc0000000, FileShare.None, 0, FileMode.OpenOrCreate, OpenReparsePoint, 0);
        try
        {
            if (handle.IsInvalid) throw LastError();
            _ = Identify(handle, path);
            return new FileStream(handle, FileAccess.Read, 1);
        }
        catch { handle.Dispose(); throw; }
    }

    internal static SafeFileHandle OpenForRename(string path, bool directory)
    {
        var handle = CreateFileW(path, ReadAndDelete, FileShare.Read, 0, FileMode.Open,
            OpenReparsePoint | (directory ? BackupSemantics : 0), 0);
        try
        {
            if (handle.IsInvalid) throw LastError();
            _ = Identify(handle, path, directory);
            return handle;
        }
        catch { handle.Dispose(); throw; }
    }

    internal static void RenameNew(SafeFileHandle handle, string destination)
    {
        byte[] name = Encoding.Unicode.GetBytes(destination);
        int lengthOffset = IntPtr.Size * 2;
        byte[] rename = new byte[lengthOffset + sizeof(int) + name.Length + 2];
        // The zeroed flags disable replacement; an absolute filename needs no RootDirectory handle.
        BinaryPrimitives.WriteInt32LittleEndian(rename.AsSpan(lengthOffset), name.Length);
        name.CopyTo(rename, lengthOffset + sizeof(int));
        if (!SetFileInformationByHandle(handle, FileRenameInfo, rename, (uint)rename.Length))
            throw LastError();
    }

    internal static void DeleteOwned(SafeFileHandle handle, string expectedPath, LocalBackupIdentity identity, bool directory = false)
    {
        if (Identify(handle, expectedPath, directory) != identity)
            throw new IOException("Identita pracovního souboru se změnila.");
        if (!SetFileInformationByHandle(handle, FileDispositionInfo, [1], 1)) throw LastError();
    }

    internal static void DeleteOwned(string path, LocalBackupIdentity identity)
    {
        using var handle = CreateFileW(path, ReadAndDelete, FileShare.Read, 0, FileMode.Open, OpenReparsePoint, 0);
        if (handle.IsInvalid) throw LastError();
        DeleteOwned(handle, path, identity);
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
