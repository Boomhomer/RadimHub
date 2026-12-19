using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;
using RadimHub.Restore;

[assembly: SupportedOSPlatform("windows")]

namespace RadimHub.Archivist;

/// <summary>A path that will not be used. The reason is a stable code; the path itself is not repeated.</summary>
public sealed class PathRefusedException(string reason) : IOException("Cesta byla odmítnuta: " + reason) { public string Reason { get; } = reason; }

/// <summary>
/// Read-only access below one folder chosen by the user. Every folder on the way is opened without following links and held
/// open without delete sharing until the file itself is open, so a checked folder cannot be renamed or exchanged for a link
/// in between. The opened file is then compared with the expected path by its handle, not by its name.
/// </summary>
public sealed class MediaRoot : IDisposable
{
    private const uint ReadDirectory = 0x81, ReadFile = 0x80000000, OpenReparsePoint = 0x00200000, BackupSemantics = 0x02000000, Sequential = 0x08000000;
    // Offline, recall on open, recall on data access: reading such a file would download it.
    private const uint NotLocal = 0x00001000 | 0x00040000 | 0x00400000;
    private readonly SafeFileHandle _root;

    private MediaRoot(string path, SafeFileHandle root) { FullPath = path; _root = root; }
    public string FullPath { get; }

    /// <summary>Only a folder on a local fixed drive with no link in any ancestor; anything else is refused.</summary>
    public static MediaRoot Open(string path)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        LocalStoragePath.Require(Path.Combine(full, "x"));
        return new(full, Directory(full));
    }

    public void Dispose() => _root.Dispose();

    public FileStream OpenRead(string relative)
    {
        if (RelativePath.Refusal(relative, out var segments) is { } refusal) throw new PathRefusedException(refusal);
        var held = new List<SafeFileHandle>();
        try
        {
            string current = FullPath;
            foreach (string part in segments[..^1]) held.Add(Directory(current = Path.Join(current, part)));
            string file = Path.Join(current, segments[^1]);
            var handle = Open(file, ReadFile, FileShare.Read, Sequential);
            try
            {
                var info = Information(handle);
                if ((info.Attributes & (uint)FileAttributes.ReparsePoint) != 0) throw new PathRefusedException("link");
                if ((info.Attributes & (uint)FileAttributes.Directory) != 0) throw new PathRefusedException("notAFile");
                if ((info.Attributes & NotLocal) != 0) throw new PathRefusedException("notLocal");
                RequirePath(handle, file);
                return new FileStream(handle, FileAccess.Read, 1 << 17);
            }
            catch { handle.Dispose(); throw; }
        }
        finally { foreach (var handle in held) handle.Dispose(); }
    }

    /// <summary>Opens a folder without following a link. While the handle lives, the folder cannot be renamed or removed.</summary>
    internal static SafeFileHandle Directory(string path)
    {
        var handle = Open(path, ReadDirectory, FileShare.ReadWrite, BackupSemantics);
        try
        {
            var info = Information(handle);
            if ((info.Attributes & (uint)FileAttributes.ReparsePoint) != 0) throw new PathRefusedException("link");
            if ((info.Attributes & (uint)FileAttributes.Directory) == 0) throw new PathRefusedException("notAFolder");
            RequirePath(handle, path);
            return handle;
        }
        catch { handle.Dispose(); throw; }
    }

    internal static (uint Volume, ulong File) Identity(SafeFileHandle handle)
    {
        var info = Information(handle);
        return (info.Volume, ((ulong)info.IndexHigh << 32) | info.IndexLow);
    }

    private static SafeFileHandle Open(string path, uint access, FileShare share, uint flags)
    {
        var handle = CreateFileW(@"\\?\" + path, access, share, 0, FileMode.Open, OpenReparsePoint | flags, 0);
        if (!handle.IsInvalid) return handle;
        int error = Marshal.GetLastWin32Error();
        handle.Dispose();
        throw error switch
        {
            2 or 3 => new FileNotFoundException("Soubor nebo složka neexistuje."),
            5 => new UnauthorizedAccessException("K souboru nebo složce není přístup."),
            _ => new IOException("Soubor nebo složku nelze otevřít.", new Win32Exception(error))
        };
    }

    // A short 8.3 name or any other alias ends elsewhere than the text says and is refused as well.
    private static void RequirePath(SafeFileHandle handle, string expected)
    {
        var buffer = new StringBuilder(expected.Length + 64);
        uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
        if (length == 0 || length >= buffer.Capacity || !buffer.ToString().Equals(@"\\?\" + expected, StringComparison.OrdinalIgnoreCase)) throw new PathRefusedException("alias");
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
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, uint length, uint flags);
}
