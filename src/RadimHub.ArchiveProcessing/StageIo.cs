using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Runtime.Versioning;

namespace RadimHub.ArchiveProcessing;

internal static partial class Native
{
    [StructLayout(LayoutKind.Sequential)]
    private struct ObjectAttributes
    {
        internal int Length;
        internal nint Root, Name;
        internal uint Attributes;
        internal nint Security, Quality;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeName
    {
        internal ushort Length, Capacity;
        internal nint Data;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Status { internal nint Code, Information; }

    [DllImport("ntdll.dll")]
    private static extern int NtCreateFile(out SafeFileHandle handle, uint access, ref ObjectAttributes attributes,
        out Status status, nint allocation, uint fileAttributes, FileShare share, uint disposition,
        uint options, nint ea, uint eaLength);

    [DllImport("kernel32.dll",SetLastError=true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle h, int kind, out uint flags, uint size);

    internal static void RequireInsensitive(SafeFileHandle directory)
    {
        if (!GetFileInformationByHandleEx(directory,23,out uint flags,4)) throw Error("FileCaseSensitiveInfo");
        Require(flags == 0,"Case-sensitive target.",Problem.Unsupported);
    }

    [SupportedOSPlatform("windows")]
    private static byte[] PrivateAcl(bool readOnly = false)
    {
        using var id = WindowsIdentity.GetCurrent();
        var rights = readOnly ? "FRFX" : "FA";
        var sd = new RawSecurityDescriptor($"D:P(A;OICI;{rights};;;{id.User!.Value})");
        byte[] bytes = new byte[sd.BinaryLength];
        sd.GetBinaryForm(bytes,0);
        return bytes;
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetKernelObjectSecurity(SafeFileHandle h, uint info, byte[] descriptor);

    // Non-propagating, handle-only ACL change on owned objects. The owner retains WRITE_DAC.
    internal static void Protect(SafeFileHandle h, bool readOnly)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        if (!SetKernelObjectSecurity(h,4,PrivateAcl(readOnly))) throw Error("Stage ACL");
    }

    // FILE_CREATE (2) is the native equivalent of FileMode.CreateNew. A single child component, relative to a
    // pinned directory handle, avoids resolving a potentially changed ancestor again.
    internal static SafeFileHandle CreateChild(SafeFileHandle parent, string path, bool directory, bool privateRoot)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        string leaf = Path.GetFileName(path);
        Segment(leaf);
        ushort length = checked((ushort)(leaf.Length*2));
        var name = new UnicodeName { Data = Marshal.StringToHGlobalUni(leaf), Length = length, Capacity = length };
        var attrs = new ObjectAttributes { Length = Marshal.SizeOf<ObjectAttributes>(),
            Root = parent.DangerousGetHandle(), Name = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeName>()),
            Attributes = 0x1040 }; // OBJ_DONT_REPARSE | OBJ_CASE_INSENSITIVE
        try
        {
            Marshal.StructureToPtr(name,attrs.Name,false);
            if (privateRoot)
            {
                var sd = PrivateAcl();
                attrs.Security = Marshal.AllocHGlobal(sd.Length);
                Marshal.Copy(sd,0,attrs.Security,sd.Length);
            }
            int status = NtCreateFile(out var h,directory ? 0x00150181u : 0x00150183u,ref attrs,out _,0,0,FileShare.Read,
                2,0x00000020u | (directory ? 1u : 0x40u),0,0);
            GC.KeepAlive(parent);
            if (status < 0)
            {
                h?.Dispose();
                throw new ArchiveError(status == unchecked((int)0xc0000035) ? Problem.Conflict : Problem.Io,
                    $"{path} (NT {status:X8})");
            }
            return h;
        }
        finally
        {
            Marshal.FreeHGlobal(attrs.Security);
            Marshal.FreeHGlobal(attrs.Name);
            Marshal.FreeHGlobal(name.Data);
        }
    }
}
