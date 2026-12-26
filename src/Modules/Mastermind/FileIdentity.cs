using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.Mastermind;

/// <summary>Pozná tentýž fyzický soubor i pod jinou cestou (velikost písmen, krátký název, pevný odkaz).</summary>
internal static class FileIdentity
{
    public static bool Same(string first, string second)
    {
        if (Path.GetFullPath(first).Equals(Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase)) return true;
        try
        {
            using var a = Open(first);
            using var b = Open(second);
            return GetFileInformationByHandle(a, out var x) && GetFileInformationByHandle(b, out var y)
                && (x.IndexHigh | x.IndexLow) != 0
                && x.Volume == y.Volume && x.IndexHigh == y.IndexHigh && x.IndexLow == y.IndexLow;
        }
        catch (Exception e) when (MapFile.Expected(e)) { return false; }
    }

    private static SafeFileHandle Open(string path) =>
        File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    [StructLayout(LayoutKind.Sequential)]
    private struct Info
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out Info info);
}
