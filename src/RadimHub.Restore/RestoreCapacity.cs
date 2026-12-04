using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace RadimHub.Restore;

/// <summary>Bytes a restore needs on the volume holding <see cref="Path"/> (an existing or future local path).</summary>
public sealed record CapacityDemand(string Path, long Bytes);

/// <summary>
/// Optional capacity contract of a target (SPB-07D.4.3). <see cref="IRestoreTarget.Preflight"/> returns the bytes the
/// target needs in the recovery root (its recovery copy). <see cref="DataDemands"/> names what the application needs on
/// the volumes of the live data: WAL growth, temporary files and the publication of the candidate. The coordinator adds
/// all demands per physical volume, so data and recovery copies on one volume are summed and separate volumes are
/// checked separately.
/// </summary>
public interface IRestoreCapacity
{
    IReadOnlyList<CapacityDemand> DataDemands(ReadOnlyMemory<byte> candidate);
}

/// <summary>Physical volume and free bytes of a local path.</summary>
public readonly record struct RestoreVolume(string Key, long Free);

[SupportedOSPlatform("windows")]
public static class RestoreVolumes
{
    /// <summary>
    /// The volume of the nearest existing ancestor of <paramref name="path"/>, identified by its volume GUID path so a
    /// folder mount point counts as its own volume, and the bytes available to the caller (quota aware).
    /// </summary>
    public static RestoreVolume Of(string path)
    {
        string existing = System.IO.Path.GetFullPath(path);
        while (!Directory.Exists(existing) && !File.Exists(existing))
            existing = System.IO.Path.GetDirectoryName(existing) ?? throw new DirectoryNotFoundException("Svazek cesty neexistuje.");
        var mount = new StringBuilder(1024);
        if (!GetVolumePathNameW(existing, mount, mount.Capacity)) throw new IOException("Svazek cesty nelze určit.");
        string root = mount.ToString();
        var name = new StringBuilder(1024);
        string key = GetVolumeNameForVolumeMountPointW(root, name, name.Capacity) ? name.ToString() : root;
        if (!GetDiskFreeSpaceExW(root, out ulong available, out _, out _)) throw new IOException("Volné místo svazku nelze zjistit.");
        return new(key.ToUpperInvariant(), available > long.MaxValue ? long.MaxValue : (long)available);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumePathNameW(string fileName, StringBuilder volumePath, int length);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumeNameForVolumeMountPointW(string mountPoint, StringBuilder volumeName, int length);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceExW(string directory, out ulong available, out ulong total, out ulong free);
}

/// <summary>Writes a recovery copy of exact bytes: a new file, written through and flushed before it is reported.</summary>
public static class RecoveryCopyFile
{
    public static void Write(string path, ReadOnlySpan<byte> bytes)
    {
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
        output.Write(bytes);
        output.Flush(flushToDisk: true);
    }
}
