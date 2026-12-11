using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace BackupV2;

internal readonly record struct FileIdentity(uint Volume, ulong Id);

internal static class WindowsHandle
{
    private const uint ReadWriteDelete = 0xc0010000;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint BackupSemantics = 0x02000000;

    public static FileStream CreateForRename(string path) => new(Open(path, ReadWriteDelete, FileShare.Read,
        FileMode.CreateNew, OpenReparsePoint), FileAccess.ReadWrite, bufferSize: 1);

    public static SafeFileHandle HoldDirectory(string path)
    {
        var handle = Open(path, 0x80, FileShare.ReadWrite, FileMode.Open, BackupSemantics | OpenReparsePoint);
        try { Inspect(handle, path, directory: true); return handle; }
        catch { handle.Dispose(); throw; }
    }

    public static FileIdentity Inspect(SafeFileHandle handle, string expectedPath, bool directory = false)
    {
        if (!GetFileInformationByHandle(handle, out var info))
            throw LastError("Query identity");
        var attributes = (FileAttributes)info.Attributes;
        if (attributes.HasFlag(FileAttributes.ReparsePoint) || attributes.HasFlag(FileAttributes.Directory) != directory
            || (!directory && info.Links != 1))
            throw new IOException("Unexpected file type, reparse point or additional links.");
        var path = new StringBuilder(32768);
        uint size = GetFinalPathNameByHandle(handle, path, (uint)path.Capacity, 0);
        if (size == 0 || size >= path.Capacity)
            throw LastError("Query final path");
        if (!string.Equals(path.ToString(), @"\\?\" + Path.GetFullPath(expectedPath), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Opened handle resolves to a different path.");
        return new(info.Volume, ((ulong)info.IndexHigh << 32) | info.IndexLow);
    }

    public static void RenameNew(SafeFileHandle handle, string destination)
    {
        byte[] name = Encoding.Unicode.GetBytes(Path.GetFullPath(destination));
        int lengthOffset = IntPtr.Size * 2;
        byte[] rename = new byte[lengthOffset + sizeof(int) + name.Length + 2];
        // ReplaceIfExists is zero. RootDirectory is null for a full path.
        BinaryPrimitives.WriteInt32LittleEndian(rename.AsSpan(lengthOffset), name.Length);
        name.CopyTo(rename, lengthOffset + sizeof(int));
        if (!SetFileInformationByHandle(handle, 3, rename, (uint)rename.Length))
            throw LastError("Publish without replacement");
    }

    public static void DeleteOwned(string path, FileIdentity identity)
    {
        using var handle = Open(path, 0x80010000, FileShare.Read, FileMode.Open, OpenReparsePoint);
        if (Inspect(handle, path) != identity)
            throw new IOException("Cleanup refused a different file identity.");
        if (!SetFileInformationByHandle(handle, 4, [1], 1))
            throw LastError("Delete owned publication");
    }

    private static SafeFileHandle Open(string path, uint access, FileShare share, FileMode mode, uint flags)
    {
        var handle = CreateFile(path, access, share, IntPtr.Zero, mode, flags, IntPtr.Zero);
        if (!handle.IsInvalid)
            return handle;
        var error = LastError("Open owned path");
        handle.Dispose();
        throw error;
    }

    private static IOException LastError(string operation) => new(operation, new Win32Exception(Marshal.GetLastWin32Error()));

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfo
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, FileShare share, IntPtr security,
        FileMode mode, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInfo info);
    [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle handle, StringBuilder path, uint size, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int type, byte[] bytes, uint size);
}
