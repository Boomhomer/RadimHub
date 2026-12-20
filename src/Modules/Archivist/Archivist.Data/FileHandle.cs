using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

[assembly: SupportedOSPlatform("windows")]

namespace RadimHub.Archivist;

/// <summary>What an opened file says about itself. The times are in units of 100 ns since 1601 UTC, as the system keeps them.</summary>
/// <param name="Changed">The last change of the content or of any property. It moves also when a program puts the time of the content back; 0 when the file system has none.</param>
internal readonly record struct FileFacts(uint Volume, ulong File, long Length, long Modified, long Changed);

internal enum Standing { Missing, File, Folder, Link, Unknown }

/// <summary>
/// Opens files and folders without following links and compares every opened object with the path it was asked for. An owned
/// object is later renamed or deleted through its handle, so the operation cannot hit something else of the same name.
/// </summary>
internal static class FileHandle
{
    internal const uint Sequential = 0x08000000;
    private const uint Delete = 0x00010000, GenericRead = 0x80000000, GenericWrite = 0x40000000, ListFolder = 0x81, OpenReparsePoint = 0x00200000, BackupSemantics = 0x02000000;
    // Offline, recall on open, recall on data access: reading such a file would download it.
    private const uint NotLocal = 0x00001000 | 0x00040000 | 0x00400000;

    /// <summary>Opens a folder without following a link. While the handle lives, the folder cannot be renamed or removed by others.</summary>
    /// <param name="owned">The folder was created here: the handle may also rename and delete it.</param>
    internal static SafeFileHandle Folder(string path, bool owned = false)
    {
        var handle = Open(path, ListFolder | (owned ? Delete : 0), FileShare.ReadWrite, FileMode.Open, 0);
        try { RequireFolder(handle, path); return handle; }
        catch { handle.Dispose(); throw; }
    }

    /// <summary>An empty folder can be turned into a link even while it is held, so this is repeated before each use.</summary>
    internal static void RequireFolder(SafeFileHandle handle, string path)
    {
        var info = Information(handle);
        if ((info.Attributes & (uint)FileAttributes.ReparsePoint) != 0) throw new PathRefusedException("link");
        if ((info.Attributes & (uint)FileAttributes.Directory) == 0) throw new PathRefusedException("notAFolder");
        RequirePath(handle, path);
    }

    internal static SafeFileHandle Read(string path)
    {
        var handle = Open(path, GenericRead, FileShare.Read, FileMode.Open, Sequential);
        try { RequireFile(handle, path); return handle; }
        catch { handle.Dispose(); throw; }
    }

    /// <summary>A file that did not exist. Nobody else can open it before it is closed. Nothing was written into it yet.</summary>
    internal static SafeFileHandle Create(string path)
    {
        var handle = Open(path, GenericRead | GenericWrite | Delete, FileShare.None, FileMode.CreateNew, 0);
        try { RequireFile(handle, path); return handle; }
        catch { MarkDeleted(handle); handle.Dispose(); throw; }
    }

    /// <summary>For reading against writers; others may still rename or replace the file, which the reader then finds out by its identity.</summary>
    internal static SafeFileHandle ReadReplaceable(string path)
    {
        var handle = Open(path, GenericRead, FileShare.Read | FileShare.Delete, FileMode.Open, Sequential);
        try { RequireFile(handle, path); return handle; }
        catch { handle.Dispose(); throw; }
    }

    /// <summary>Opens or creates a lock file that nobody else can open at the same time. Its content is never touched.</summary>
    internal static SafeFileHandle Lock(string path)
    {
        var handle = Open(path, GenericRead | GenericWrite, FileShare.None, FileMode.OpenOrCreate, 0);
        try { RequireFile(handle, path); return handle; }
        catch { handle.Dispose(); throw; }
    }

    /// <summary>The identity of what stands under the name now. Only attributes are asked for, so a reader does not obstruct it.</summary>
    internal static (uint, ulong) IdentityOf(string path)
    {
        using var handle = Open(path, 0x80, FileShare.ReadWrite | FileShare.Delete, FileMode.Open, 0);
        RequireFile(handle, path);
        return Identity(handle);
    }

    /// <summary>Number of names. A file that was replaced while it is held open has one less, usually none.</summary>
    internal static uint Links(SafeFileHandle handle) => Information(handle).LinkCount;

    internal static string Sha256(SafeFileHandle handle)
    {
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        byte[] buffer = new byte[1 << 17];
        long offset = 0;
        for (int read; (read = RandomAccess.Read(handle, buffer, offset)) > 0; offset += read) hash.AppendData(buffer, 0, read);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>Deletes the very object with this identity. False when the name now belongs to something else.</summary>
    internal static bool Remove(string path, (uint, ulong) identity)
    {
        using var handle = Open(path, Delete | 0x80, FileShare.ReadWrite | FileShare.Delete, FileMode.Open, 0);
        return Identity(handle) == identity && MarkDeleted(handle);
    }

    internal static bool MarkDeleted(SafeFileHandle handle)
    {
        // With POSIX semantics the name disappears at once, even when a scanner still has the file open.
        byte[] flags = [0x13, 0, 0, 0];
        if (SetFileInformationByHandle(handle, 21, ref flags[0], flags.Length)) return true;
        byte yes = 1;
        return SetFileInformationByHandle(handle, 4, ref yes, 1);
    }

    /// <summary>Renames the opened object itself. An existing target is never replaced.</summary>
    internal static void Rename(SafeFileHandle handle, string target) => Rename(handle, target, 3, 0);

    /// <summary>
    /// Renames the opened object over an existing file in one step. POSIX semantics let the caller keep the replaced file open;
    /// a file system that does not know them refuses and nothing changes. A read-only target is refused as well.
    /// </summary>
    internal static void Replace(SafeFileHandle handle, string target) => Rename(handle, target, 22, 3);

    private static void Rename(SafeFileHandle handle, string target, int kind, uint flags)
    {
        // FILE_RENAME_INFO: flags, no root folder, length in bytes, name.
        byte[] name = Encoding.Unicode.GetBytes(Native(target)), info = new byte[24 + name.Length];
        BitConverter.GetBytes(flags).CopyTo(info, 0);
        BitConverter.GetBytes(name.Length).CopyTo(info, 16);
        name.CopyTo(info, 20);
        if (!SetFileInformationByHandle(handle, kind, ref info[0], info.Length)) throw Failure(Marshal.GetLastWin32Error());
    }

    internal static (uint Volume, ulong File) Identity(SafeFileHandle handle)
    {
        var info = Information(handle);
        return (info.Volume, ((ulong)info.IndexHigh << 32) | info.IndexLow);
    }

    /// <summary>The form for the system without its own changes and length limit. A network path \\server\share has a form of its own.</summary>
    internal static string Native(string path) => path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;

    // The root of a drive or of a share may come with or without its last backslash.
    private static bool Same(string final, string path) => final.TrimEnd('\\').Equals(Native(path).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>What the system calls the folder: a letter of a network drive becomes its \\server\share.</summary>
    internal static string FinalPath(string folder)
    {
        using var handle = Open(folder, 0x80, FileShare.ReadWrite | FileShare.Delete, FileMode.Open, 0);
        var buffer = new StringBuilder(32768);
        uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
        if (length == 0 || length >= buffer.Capacity) throw new PathRefusedException("alias");
        string final = buffer.ToString();
        return final.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + final[8..] : final[4..];
    }

    /// <summary>The identity of a folder without asking for its content and without following a link at its end.</summary>
    internal static (uint, ulong) FolderIdentity(string path)
    {
        using var handle = Open(path, 0x80, FileShare.ReadWrite | FileShare.Delete, FileMode.Open, 0);
        if ((Information(handle).Attributes & (uint)FileAttributes.Directory) == 0) throw new PathRefusedException("notAFolder");
        return Identity(handle);
    }

    /// <summary>An existing file to be renamed or deleted through the handle. Nobody writes it meanwhile.</summary>
    /// <param name="times">The handle may also set the times.</param>
    internal static SafeFileHandle Owned(string path, bool times = false)
    {
        var handle = Open(path, GenericRead | Delete | (times ? 0x100u : 0), FileShare.Read, FileMode.Open, Sequential);
        try { RequireFile(handle, path); return handle; }
        catch { handle.Dispose(); throw; }
    }

    /// <summary>A lock file that others may read, but not open for writing. The system or the server lets it go when the owner ends, whatever way.</summary>
    internal static SafeFileHandle OwnerLock(string path)
    {
        var handle = Open(path, GenericRead | GenericWrite, FileShare.Read, FileMode.OpenOrCreate, 0);
        try { RequireFile(handle, path); return handle; }
        catch { handle.Dispose(); throw; }
    }

    /// <summary>For reading what somebody else may be writing.</summary>
    internal static SafeFileHandle ReadShared(string path)
    {
        var handle = Open(path, GenericRead, FileShare.ReadWrite | FileShare.Delete, FileMode.Open, 0);
        try { RequireFile(handle, path); return handle; }
        catch { handle.Dispose(); throw; }
    }

    /// <summary>What stands under the name, without following a link. Missing is only what the system said is not there; any other failure is Unknown.</summary>
    internal static Standing Look(string path)
    {
        try { return LookStrictly(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return Standing.Unknown; }
    }

    /// <summary>The same, but not knowing is a failure with its cause.</summary>
    internal static Standing LookStrictly(string path)
    {
        try
        {
            using var handle = Open(path, 0x80, FileShare.ReadWrite | FileShare.Delete, FileMode.Open, 0);
            uint attributes = Information(handle).Attributes;
            return (attributes & (uint)FileAttributes.ReparsePoint) != 0 ? Standing.Link : (attributes & (uint)FileAttributes.Directory) != 0 ? Standing.Folder : Standing.File;
        }
        catch (FileNotFoundException) { return Standing.Missing; }
    }

    internal static FileFacts Facts(SafeFileHandle handle)
    {
        var info = Information(handle);
        byte[] basic = new byte[40];
        long changed = GetFileInformationByHandleEx(handle, 0, ref basic[0], basic.Length) ? BitConverter.ToInt64(basic, 24) : 0;
        return new(info.Volume, ((ulong)info.IndexHigh << 32) | info.IndexLow, ((long)info.SizeHigh << 32) | info.SizeLow, info.Write, changed);
    }

    private static SafeFileHandle Open(string path, uint access, FileShare share, FileMode mode, uint flags)
    {
        // A folder or a folder link is opened as well, so that it is refused for what it is and not as a missing permission.
        var handle = CreateFileW(Native(path), access, share, 0, mode, OpenReparsePoint | BackupSemantics | flags, 0);
        if (!handle.IsInvalid) return handle;
        int error = Marshal.GetLastWin32Error();
        handle.Dispose();
        throw Failure(error);
    }

    private static Exception Failure(int error) => error switch
    {
        2 or 3 => new FileNotFoundException("Soubor nebo složka neexistuje."),
        5 => new UnauthorizedAccessException("K souboru nebo složce není přístup."),
        _ => new IOException("Soubor nebo složku nelze použít: " + new Win32Exception(error).Message, unchecked((int)0x80070000) | error)
    };

    internal static void RequireFile(SafeFileHandle handle, string path)
    {
        var info = Information(handle);
        if ((info.Attributes & (uint)FileAttributes.ReparsePoint) != 0) throw new PathRefusedException("link");
        if ((info.Attributes & (uint)FileAttributes.Directory) != 0) throw new PathRefusedException("notAFile");
        if ((info.Attributes & NotLocal) != 0) throw new PathRefusedException("notLocal");
        RequirePath(handle, path);
    }

    /// <summary>Whether the opened object has this name now; null when the system does not say.</summary>
    internal static bool? IsAt(SafeFileHandle handle, string path)
    {
        var buffer = new StringBuilder(path.Length + 64);
        uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
        if (length == 0) return null;
        return length < buffer.Capacity && Same(buffer.ToString(), path);
    }

    // A short 8.3 name or any other alias ends elsewhere than the text says and is refused as well.
    private static void RequirePath(SafeFileHandle handle, string expected)
    {
        var buffer = new StringBuilder(expected.Length + 64);
        uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
        if (length == 0 || length >= buffer.Capacity || !Same(buffer.ToString(), expected)) throw new PathRefusedException("alias");
    }

    private static FileInformation Information(SafeFileHandle handle) =>
        GetFileInformationByHandle(handle, out var info) ? info : throw new IOException("Vlastnosti souboru nelze ověřit.", new Win32Exception(Marshal.GetLastWin32Error()));

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct FileInformation
    {
        public uint Attributes;
        public long Creation, Access, Write;
        public uint Volume, SizeHigh, SizeLow, LinkCount, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, nint security, FileMode disposition, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation info);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int kind, ref byte info, int length);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int kind, ref byte info, int length);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, uint length, uint flags);
}
