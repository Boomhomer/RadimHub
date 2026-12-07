using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.ImageProcessing;

// Handles and identity queries are separate from per-operation qualification.
internal static class WindowsFileSafety
{
    internal const uint ReadAttributes = 0x80, Read = 0x80000000, Write = 0x40000000, Delete = 0x10000;
    internal const uint Backup = 0x02000000, Reparse = 0x00200000, Overlapped = 0x40000000;
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Identity(ulong Volume, ulong Low, ulong High);

    internal static SafeFileHandle Open(string path, uint access, uint sharing, uint disposition, uint flags)
    {
        var handle = CreateFileW(path, access, sharing, IntPtr.Zero, disposition, flags, IntPtr.Zero);
        if (handle.IsInvalid) { int error = Marshal.GetLastWin32Error(); handle.Dispose(); throw new IOException("CreateFile: " + path + "; " + new Win32Exception(error).Message, unchecked((int)(0x80070000u | (uint)error))); }
        return handle;
    }
    internal static Identity Id(SafeFileHandle handle)
    {
        if (!GetFileInformationByHandleEx(handle, 18, out var identity, 24))
        {
            int error = Marshal.GetLastWin32Error();
            if (error is 1 or 50 or 87) throw new ProcessingFailure(ImageErrorCode.UnsupportedFeature,
                "Úložiště neposkytuje použitelnou identitu pro bezpečné dávkové plánování.", "FileIdInfo: " + new Win32Exception(error).Message);
            throw new IOException("FileIdInfo: " + new Win32Exception(error).Message, unchecked((int)(0x80070000u | (uint)error)));
        }
        Validation.Require(identity.Low != 0 || identity.High != 0, ImageErrorCode.UnsupportedFeature, "Úložiště neposkytlo použitelnou 128bitovou identitu souboru.");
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
        return ReadFinalName(handle, 0);
    }
    internal static string NormalizeFinalName(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return @"\\" + path[8..];
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) && path.Length > 6 && path[5] == ':') return path[4..];
        throw new ProcessingFailure(ImageErrorCode.UnsupportedFeature, "Nepodporovaná podoba názvu otevřeného souboru.");
    }
    private static string ReadFinalName(SafeFileHandle handle, uint flags)
    {
        var buffer = new StringBuilder(32768);
        uint size = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, flags);
        if (size == 0 || size >= buffer.Capacity) throw Io(Marshal.GetLastWin32Error());
        return NormalizeFinalName(buffer.ToString());
    }
    internal static StorageFacts Describe(SafeFileHandle handle, bool directory = false)
    {
        uint protocol = 0, remoteFlags = 0; ushort major = 0, minor = 0, revision = 0;
        IntPtr remote = Marshal.AllocHGlobal(512);
        try
        {
            Marshal.Copy(new byte[512], 0, remote, 512);
            if (QueryBuffer(handle, 13, remote, 512))
            {
                protocol = unchecked((uint)Marshal.ReadInt32(remote, 4));
                major = unchecked((ushort)Marshal.ReadInt16(remote, 8)); minor = unchecked((ushort)Marshal.ReadInt16(remote, 10));
                revision = unchecked((ushort)Marshal.ReadInt16(remote, 12));
                remoteFlags = unchecked((uint)Marshal.ReadInt32(remote, 16));
            }
        }
        finally { Marshal.FreeHGlobal(remote); }
        bool normalized = true; string path;
        try { path = FinalPath(handle); }
        catch (IOException e) when ((e.HResult & 0xffff) == 5 && protocol != 0)
        { path = ReadFinalName(handle, 8); normalized = false; }
        bool unc = path.StartsWith(@"\\", StringComparison.Ordinal);
        var transport = !unc && protocol == 0 ? StorageTransport.Local : protocol == 0x20000 ? StorageTransport.Smb : StorageTransport.OtherRemote;
        string domain;
        if (transport == StorageTransport.Local)
        {
            var volume = new StringBuilder(32768);
            uint size = GetFinalPathNameByHandleW(handle, volume, (uint)volume.Capacity, 1);
            Validation.Require(size > 0 && size < volume.Capacity && volume.ToString().StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase),
                ImageErrorCode.UnsupportedFeature, "Nelze určit doménu identity místního svazku.");
            domain = "local:" + volume.ToString().Split('}')[0].ToUpperInvariant() + "}";
        }
        else domain = "remote:" + Path.GetPathRoot(path)!.TrimEnd('\\').ToUpperInvariant();
        var fs = new StringBuilder(64);
        string? fileSystem = GetVolumeInformationByHandleW(handle, null, 0, out _, out _, out _, fs, (uint)fs.Capacity) ? fs.ToString() : null;
        StorageCaseMode casing = !directory || !GetCaseInformation(handle, 23, out uint caseFlags, 4) ? StorageCaseMode.Unknown
            : (caseFlags & 1) == 0 ? StorageCaseMode.Insensitive : StorageCaseMode.Sensitive;
        return new(path, normalized, transport, domain, fileSystem, casing, protocol, major, minor, revision, remoteFlags);
    }
    internal static string ResolveMappedPath(string path)
    {
        string full;
        try { full = SafeFiles.FullPath(path); }
        catch (ProcessingFailure e) { throw new ProcessingFailure(e.Error.Code, e.Error.Message, "Cesta: " + path); }
        if (full.StartsWith(@"\\", StringComparison.Ordinal) || GetDriveTypeW(Path.GetPathRoot(full)!) != 4) return full;
        uint size = 4096;
        IntPtr data = Marshal.AllocHGlobal((int)size);
        try
        {
            int error = WNetGetUniversalNameW(full, 1, data, ref size);
            if (error == 234)
            {
                Validation.Require(size is > 0 and <= 131072, ImageErrorCode.ResourceLimit, "Neplatná délka síťové cesty.");
                data = Marshal.ReAllocHGlobal(data, (IntPtr)size);
                error = WNetGetUniversalNameW(full, 1, data, ref size);
            }
            if (error != 0) throw Io(error);
            return SafeFiles.FullPath(Marshal.PtrToStringUni(Marshal.ReadIntPtr(data))!);
        }
        finally { Marshal.FreeHGlobal(data); }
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
    [DllImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryBuffer(SafeFileHandle file, int kind, IntPtr buffer, uint size);
    [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
    private static extern int WNetGetUniversalNameW(string localPath, uint level, IntPtr buffer, ref uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetDriveTypeW(string root);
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
    // IC-B F-05: the identity of an open handle never changes, so it is read once per pinned directory. A repeated pin
    // still opens and fully describes the path again and compares it with this identity.
    private readonly Dictionary<string, StorageIdentity> _identities = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private readonly RemoteLabScope? _lab;
    private readonly bool _rejectReparse;
    internal DirectoryPins(RemoteLabScope? lab = null, bool rejectReparse = false)
    {
        _lab = lab;
        _rejectReparse = rejectReparse;
    }
    internal sealed record Pinned(SafeFileHandle Handle, string Canonical, StorageFacts Facts);
    internal Pinned Pin(string path, bool create = false, StorageUse use = StorageUse.ReadSource)
    {
        lock (_gate)
        {
            string full = WindowsFileSafety.ResolveMappedPath(path);
            string root = Path.GetPathRoot(full)!;
            string current = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
            PinNode(current, use);
            foreach (string segment in Path.GetRelativePath(root, full).Split(Path.DirectorySeparatorChar))
            {
                if (segment == ".") continue;
                string parent = current;
                current = Path.Combine(current, segment);
                if (create && !Directory.Exists(current))
                {
                    using var parentHandle = WindowsFileSafety.Open(parent, WindowsFileSafety.Read, 3, 3, WindowsFileSafety.Backup);
                    WindowsFileSafety.Describe(parentHandle, directory: true).Require(StorageUse.PublishNew, _lab);
                    Directory.CreateDirectory(current);
                }
                PinNode(current, use);
            }
            SafeFileHandle resolved = WindowsFileSafety.Open(full, WindowsFileSafety.Read, 3, 3, WindowsFileSafety.Backup);
            try
            {
                var facts = WindowsFileSafety.Describe(resolved, directory: true);
                string canonical = facts.Path;
                facts.Require(use, _lab);
                _ = facts.Identity(resolved);
                // Pin canonical ancestors too; a lexical junction may refer to a different tree.
                if (facts.Normalized && !string.Equals(full.TrimEnd('\\'), canonical.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) Pin(canonical, use: use);
                if (_pins.TryGetValue(full + "|resolved", out var existing))
                {
                    Validation.Require(_identities[full + "|resolved"] == facts.Identity(resolved), ImageErrorCode.UnsupportedFeature,
                        "Stejně porovnávané adresářové cesty označují různé objekty; plán nebyl deduplikován podle textu.");
                    return new(existing, canonical, facts);
                }
                _identities.Add(full + "|resolved", facts.Identity(resolved));
                _pins.Add(full + "|resolved", resolved); resolved = null!;
                return new(_pins[full + "|resolved"], canonical, facts);
            }
            finally { resolved?.Dispose(); }
        }
    }
    private void PinNode(string path, StorageUse use)
    {
        string key = path + "|" + use;
        if (_pins.ContainsKey(key)) return;
        // Directories need WRITE sharing for child creation/rename. Reparse nodes
        // themselves deny WRITE as well, blocking FSCTL_SET_REPARSE_POINT.
        bool reparse = (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        Validation.Require(!_rejectReparse || !reparse, ImageErrorCode.Collision, "Výstupní adresář obsahuje reparse odkaz.");
        var handle = WindowsFileSafety.Open(path, WindowsFileSafety.Read, reparse ? 1u : 3u, 3, WindowsFileSafety.Backup | WindowsFileSafety.Reparse);
        try
        {
            if (((WindowsFileSafety.Attributes(handle) & FileAttributes.ReparsePoint) != 0) != reparse)
                throw new ProcessingFailure(ImageErrorCode.Io, "Adresář byl při připínání zaměněn.");
            if (!reparse && use == StorageUse.PublishNew && !path.StartsWith(@"\\", StringComparison.Ordinal)) WindowsFileSafety.RequireCaseInsensitive(handle);
            _pins.Add(key, handle);
        }
        catch { handle.Dispose(); throw; }
    }
    public void Dispose() { foreach (var handle in _pins.Values.Reverse()) handle.Dispose(); _pins.Clear(); _identities.Clear(); }
}
