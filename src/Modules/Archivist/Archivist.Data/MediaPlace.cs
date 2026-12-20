using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using RadimHub.Restore;

namespace RadimHub.Archivist;

/// <summary>Test seams of the media backup: the clock, the file system of a drive, the free space and a callback before each step that can fail, the setting of a time.</summary>
/// <param name="MostHeld">How many objects one backup holds open at once. An open file costs the system a few kB.</param>
internal sealed record MediaHooks(Action<string, string>? Step = null, Func<DateTime>? Now = null, Func<string, string>? Format = null, Func<string, long?>? Free = null, Action<SafeFileHandle, DateTime>? SetTime = null, int MostHeld = 60_000)
{
    internal static readonly MediaHooks None = new();
    internal DateTime UtcNow => Now?.Invoke() ?? DateTime.UtcNow;
    internal void At(string step, string path) => Step?.Invoke(step, path);

    /// <summary>Puts the time of the content back. False when the drive did not keep exactly this one; the content is right whatever becomes of it.</summary>
    internal bool KeepTime(SafeFileHandle file, DateTime utc)
    {
        long wanted = utc.ToFileTimeUtc();
        if (FileHandle.Facts(file).Modified == wanted) return true;
        try { if (SetTime != null) SetTime(file, utc); else File.SetLastWriteTimeUtc(file, utc); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException) { }
        return FileHandle.Facts(file).Modified == wanted;
    }
}

/// <summary>
/// AR-07B: where the folders of a media backup may lie. The originals and the restored files are on local fixed drives under
/// the rules of <see cref="MediaRoot"/>; the repository may also be on a removable drive or on a network path. Folders are
/// compared by their text and by the identity that the file system gives them, so one place under two names is recognised.
/// </summary>
internal static class MediaPlace
{
    /// <summary>The one form of the path of a repository. A letter of a network drive is replaced by its network path; a link on the way is refused.</summary>
    internal static string Repository(string folder)
    {
        if (!Path.IsPathFullyQualified(folder) || folder.StartsWith(@"\\?\", StringComparison.Ordinal) || folder.StartsWith(@"\\.\", StringComparison.Ordinal)) throw new PathRefusedException("root");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (!full.StartsWith(@"\\", StringComparison.Ordinal))
            switch (new DriveInfo(full[..1]).DriveType)
            {
                case DriveType.Fixed:
                    try { LocalStoragePath.Require(Path.Combine(full, "x")); } catch (IOException) { throw new PathRefusedException("root"); }
                    break;
                case DriveType.Removable: break;
                case DriveType.Network: full = Path.TrimEndingDirectorySeparator(FileHandle.FinalPath(full)); break;
                case DriveType.NoRootDirectory: throw new FileNotFoundException("Disk není připojený.");
                default: throw new PathRefusedException("root");
            }
        for (string? above = full; above != null; above = Path.GetDirectoryName(above))
            try { if ((File.GetAttributes(above) & FileAttributes.ReparsePoint) != 0) throw new PathRefusedException("link"); }
            catch (UnauthorizedAccessException) when (above != full) { } // a parent that cannot be asked; the folder itself is still compared by its handle
        return full;
    }

    /// <summary>A new place for restored files: an existing folder on a local fixed drive without a link on the way.</summary>
    internal static string Target(string folder)
    {
        using var opened = MediaRoot.Open(folder);
        return opened.FullPath;
    }

    /// <summary>The second folder is the first one or lies in it.</summary>
    internal static bool Holds(string outer, string inner)
    {
        (outer, inner) = (outer.TrimEnd('\\'), inner.TrimEnd('\\'));
        return inner.StartsWith(outer, StringComparison.OrdinalIgnoreCase) && (inner.Length == outer.Length || inner[outer.Length] == '\\');
    }

    /// <summary>One of the folders lies in the other, by the text or by the identity of any folder above.</summary>
    internal static bool Overlap(string a, string b)
    {
        if (Holds(a, b) || Holds(b, a)) return true;
        var (first, second) = (Above(a), Above(b));
        return first.Count > 0 && second.Count > 0 && (second.Contains(first[0]) || first.Contains(second[0]));
    }

    /// <summary>The identity of the folder and then of every folder above it that can be asked. A folder that does not exist is left out.</summary>
    internal static List<(uint, ulong)> Above(string folder)
    {
        var result = new List<(uint, ulong)>();
        for (string? above = folder; above != null; above = Path.GetDirectoryName(above))
            try { result.Add(FileHandle.FolderIdentity(above)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { if (above == folder) return []; }
        return result;
    }

    /// <summary>
    /// Something is gone only when the folder that should hold it answers, is still the same one, and says so. A drive or a
    /// network that does not answer, or another disk under the same letter, proves nothing.
    /// </summary>
    internal static bool IsGone(string path, string holder, (uint, ulong) identity, MediaHooks hooks)
    {
        try
        {
            hooks.At("isGone", path);
            return FileHandle.FolderIdentity(holder) == identity && FileHandle.Look(path) == Standing.Missing && FileHandle.FolderIdentity(holder) == identity;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The whole data folder of the application, which the module knows only by its own part of it.</summary>
    internal static string Profile(string moduleDirectory) =>
        Path.GetDirectoryName(moduleDirectory) is { } modules && Path.GetFileName(modules).Equals("Modules", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(modules) is { } root ? root : moduleDirectory;

    /// <summary>The free space for this user, also on a network path. Null when nobody says.</summary>
    internal static long? Free(string folder, MediaHooks hooks)
    {
        if (hooks.Free != null) return hooks.Free(folder);
        return GetDiskFreeSpaceExW(folder.EndsWith('\\') ? folder : folder + '\\', out ulong free, out _, out _) ? (long)Math.Min(free, long.MaxValue) : null;
    }

    /// <summary>Null for a drive whose times are not precise enough for the index, see <see cref="MediaIndex"/>.</summary>
    internal static bool HasExactTimes(string root, MediaHooks hooks)
    {
        try { return (hooks.Format?.Invoke(root) ?? new DriveInfo(root[..1]).DriveFormat) is "NTFS" or "ReFS"; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    /// <summary>A failure of the disk or of the network in words of the operation. Nothing of the message of the system is repeated.</summary>
    internal static MigrationException Failure(Exception error, string what) => (error.HResult & 0xFFFF) switch
    {
        39 or 112 when error is IOException => new("noSpace", $"{what}: došlo místo na disku.", error),
        _ when error is UnauthorizedAccessException => new("accessDenied", $"{what}: přístup byl odepřen.", error),
        _ when error is PathRefusedException => new("pathRefused", $"{what}: cesta vede přes odkaz nebo se změnila.", error),
        32 or 33 when error is IOException => new("busy", $"{what}: soubor používá jiný program.", error),
        _ => new("unavailable", $"{what}: disk nebo síť neodpovídá, nebo soubor chybí.", error)
    };

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceExW(string folder, out ulong free, out ulong total, out ulong all);
}
