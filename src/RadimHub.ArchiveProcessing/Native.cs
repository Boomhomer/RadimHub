using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace RadimHub.ArchiveProcessing;

// Local NTFS only. Based on LocalBackupFile's no-follow, identity and handle rename patterns.
internal static partial class Native
{
    internal readonly record struct Identity(uint Volume, ulong Index);
    [StructLayout(LayoutKind.Sequential)]
    private struct Info
    {
        internal FileAttributes Attributes;
        internal System.Runtime.InteropServices.ComTypes.FILETIME Created, Access, Written;
        internal uint Volume, High, Low, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
        nint security, FileMode disposition, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle h, out Info info);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle h, StringBuilder path, uint length, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool SetFileInformationByHandle(SafeFileHandle h, int kind, byte[] info, uint size);
    internal static IOException Error(string path) => new($"{path} (Win32 {Marshal.GetLastWin32Error()})", new Win32Exception(Marshal.GetLastWin32Error()));

    internal static Identity Identify(SafeFileHandle h, string path, bool directory, bool single = false)
    {
        if (!GetFileInformationByHandle(h,out var info)) throw Error(path);
        Require((info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) ==
            (directory ? FileAttributes.Directory : 0) && (!single || info.Links == 1), path, Problem.Conflict);
        var actual = new StringBuilder(path.Length+16);
        uint n = GetFinalPathNameByHandleW(h,actual,(uint)actual.Capacity,0);
        Require(n > 0 && n < actual.Capacity && string.Equals(actual.ToString(), @"\\?\" + path,
            StringComparison.OrdinalIgnoreCase), path, Problem.Conflict);
        return new(info.Volume, ((ulong)info.IndexHigh << 32) | info.IndexLow);
    }

    internal static SafeFileHandle Open(string path, uint access, bool directory, FileMode mode = FileMode.Open)
    {
        var h = CreateFileW(@"\\?\" + path, access, directory ? FileShare.ReadWrite : FileShare.Read, 0, mode, 0x02200000, 0);
        try
        {
            if (h.IsInvalid) throw Error(path);
            Identify(h,path,directory);
            return h;
        }
        catch { h.Dispose(); throw; }
    }

    internal static FileStream OpenRead(string path) => new(Open(path,0x80000000,false),FileAccess.Read,65536);

    internal sealed class Chain : IDisposable
    {
        private readonly Stack<SafeFileHandle> held = new();
        internal Identity Id { get; private set; }
        internal void Pin(string directory)
        {
            var h = Open(directory,0x81,true);
            held.Push(h);
            Id = Identify(h,directory,true);
        }
        public void Dispose()
        {
            while (held.TryPop(out var h)) h.Dispose();
        }
    }

    internal static Chain HoldParent(string path)
    {
        var chain = new Chain();
        try
        {
            string root = Path.GetPathRoot(path)!;
            var drive = new DriveInfo(root);
            Require(drive.DriveType == DriveType.Fixed && drive.DriveFormat == "NTFS", root, Problem.Unsupported);
            string parent = Path.GetDirectoryName(path)!;
            string current = root;
            chain.Pin(root);
            foreach (string part in parent[root.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current,part);
                chain.Pin(current);
            }
            return chain;
        }
        catch { chain.Dispose(); throw; }
    }

    internal static void Rename(SafeFileHandle h, string destination)
    {
        byte[] name = Encoding.Unicode.GetBytes(destination);
        int p = IntPtr.Size * 2;
        byte[] data = new byte[p+6+name.Length];
        BitConverter.TryWriteBytes(data.AsSpan(p),name.Length);
        name.CopyTo(data,p+4);
        if (!SetFileInformationByHandle(h,3,data,(uint)data.Length)) throw Error(destination);
    }

    internal static void Delete(SafeFileHandle h)
    {
        if (!SetFileInformationByHandle(h,4,[1],1)) throw Error("Cleanup");
    }
}
