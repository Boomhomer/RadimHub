using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.ImageProcessing;

// Fail closed: C's namespace/share guarantees are supported on local NTFS only.
internal static class WindowsFileSafety
{
    internal const uint ReadAttributes = 0x80, Read = 0x80000000, Write = 0x40000000, Delete = 0x10000;
    internal const uint Backup = 0x02000000, Reparse = 0x00200000, Overlapped = 0x40000000;
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Identity(ulong Volume, ulong Low, ulong High);

    internal static SafeFileHandle Open(string path, uint access, uint sharing, uint disposition, uint flags)
    {
        var handle = CreateFileW(path, access, sharing, IntPtr.Zero, disposition, flags, IntPtr.Zero);
        if (handle.IsInvalid) { int error = Marshal.GetLastWin32Error(); handle.Dispose(); throw Io(error); }
        return handle;
    }
    internal static Identity Id(SafeFileHandle handle)
    {
        if (!GetFileInformationByHandleEx(handle, 18, out var identity, 24)) throw Io(Marshal.GetLastWin32Error());
        return identity;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct AttributeTag { internal uint Attributes; internal uint Tag; }
    internal static FileAttributes Attributes(SafeFileHandle handle)
    {
        if (!GetAttributeInformation(handle, 9, out var attributes, 8)) throw Io(Marshal.GetLastWin32Error());
        return (FileAttributes)attributes.Attributes;
    }
    internal static void RequireCaseInsensitive(SafeFileHandle directory)
    {
        if (!GetCaseInformation(directory, 23, out uint flags, 4)) throw Io(Marshal.GetLastWin32Error());
        Validation.Require((flags & 1) == 0, ImageErrorCode.UnsupportedFeature, "Dávka nepodporuje adresáře NTFS s rozlišováním velikosti písmen.");
    }
    internal static string FinalPath(SafeFileHandle handle)
    {
        var buffer = new StringBuilder(32768);
        uint size = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
        if (size == 0 || size >= buffer.Capacity) throw Io(Marshal.GetLastWin32Error());
        string path = buffer.ToString();
        Validation.Require(path.StartsWith(@"\\?\", StringComparison.Ordinal) && path.Length > 6 && path[5] == ':',
            ImageErrorCode.UnsupportedFeature, "Dávka vyžaduje místní NTFS, nikoli síťový souborový systém.");
        var fs = new StringBuilder(64);
        if (!GetVolumeInformationByHandleW(handle, null, 0, out _, out _, out _, fs, (uint)fs.Capacity))
            throw Io(Marshal.GetLastWin32Error());
        Validation.Require(fs.ToString() == "NTFS", ImageErrorCode.UnsupportedFeature, "Bezpečná dávková publikace vyžaduje NTFS.");
        return path[4..];
    }
    internal static IOException Io(int error) => new(new Win32Exception(error).Message, unchecked((int)(0x80070000u | (uint)error)));

    internal static int Rename(SafeFileHandle file, SafeFileHandle directory, string name, bool overwrite)
    {
        // x64 FILE_RENAME_INFO: BOOLEAN at 0, HANDLE at 8, DWORD at 16, WCHAR[] at 20.
        byte[] bytes = Encoding.Unicode.GetBytes(name);
        int size = 20 + bytes.Length + 2;
        IntPtr data = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.Copy(new byte[size], 0, data, size);
            Marshal.WriteInt32(data, overwrite ? 1 : 0);
            // Win32 accepts a fully qualified path with NULL RootDirectory.
            // Every canonical ancestor is pinned against rename/reparse mutation.
            Marshal.WriteIntPtr(data, 8, IntPtr.Zero);
            Marshal.WriteInt32(data, 16, bytes.Length);
            Marshal.Copy(bytes, 0, data + 20, bytes.Length);
            return SetFileInformationByHandle(file, 3, data, (uint)size) ? 0 : Marshal.GetLastWin32Error();
        }
        finally { Marshal.FreeHGlobal(data); GC.KeepAlive(directory); }
    }
    internal static void Discard(SafeFileHandle file)
    {
        IntPtr data = Marshal.AllocHGlobal(1);
        try
        {
            Marshal.WriteByte(data, 1);
            if (!SetFileInformationByHandle(file, 4, data, 1)) throw Io(Marshal.GetLastWin32Error());
        }
        finally { Marshal.FreeHGlobal(data); }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, out Identity identity, uint size);
    [DllImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetAttributeInformation(SafeFileHandle file, int kind, out AttributeTag attributes, uint size);
    [DllImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCaseInformation(SafeFileHandle file, int kind, out uint flags, uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder path, uint size, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumeInformationByHandleW(SafeFileHandle file, StringBuilder? volume, uint volumeSize,
        out uint serial, out uint maxComponent, out uint flags, StringBuilder fs, uint fsSize);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, IntPtr information, uint size);
}

internal sealed class DirectoryPins : IDisposable
{
    private readonly Dictionary<string, SafeFileHandle> _pins = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    internal (SafeFileHandle Handle, string Canonical) Pin(string path, bool create = false)
    {
        lock (_gate)
        {
            string full = Path.GetFullPath(path);
            string root = Path.GetPathRoot(full)!;
            string current = root;
            PinNode(current);
            foreach (string segment in Path.GetRelativePath(root, full).Split(Path.DirectorySeparatorChar))
            {
                if (segment == ".") continue;
                current = Path.Combine(current, segment);
                if (create && !Directory.Exists(current)) Directory.CreateDirectory(current);
                PinNode(current);
            }
            SafeFileHandle resolved = WindowsFileSafety.Open(full, WindowsFileSafety.Read, 3, 3, WindowsFileSafety.Backup);
            try
            {
                string canonical = WindowsFileSafety.FinalPath(resolved);
                WindowsFileSafety.RequireCaseInsensitive(resolved);
                // Pin canonical ancestors too; a lexical junction may refer to a different tree.
                if (!string.Equals(full.TrimEnd('\\'), canonical.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) Pin(canonical);
                if (_pins.TryGetValue(full + "|resolved", out var existing)) return (existing, canonical);
                _pins.Add(full + "|resolved", resolved); resolved = null!;
                return (_pins[full + "|resolved"], canonical);
            }
            finally { resolved?.Dispose(); }
        }
    }
    private void PinNode(string path)
    {
        if (_pins.ContainsKey(path)) return;
        // Directories need WRITE sharing for child creation/rename. Reparse nodes
        // themselves deny WRITE as well, blocking FSCTL_SET_REPARSE_POINT.
        bool reparse = (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        var handle = WindowsFileSafety.Open(path, WindowsFileSafety.Read, reparse ? 1u : 3u, 3, WindowsFileSafety.Backup | WindowsFileSafety.Reparse);
        try
        {
            if (((WindowsFileSafety.Attributes(handle) & FileAttributes.ReparsePoint) != 0) != reparse)
                throw new ProcessingFailure(ImageErrorCode.Io, "Adresář byl při připínání zaměněn.");
            if (!reparse) WindowsFileSafety.RequireCaseInsensitive(handle);
            _pins.Add(path, handle);
        }
        catch { handle.Dispose(); throw; }
    }
    public void Dispose() { foreach (var handle in _pins.Values.Reverse()) handle.Dispose(); _pins.Clear(); }
}
