using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.Modules.ImageConverter;

/// <summary>
/// A file Prism itself created in its managed download store (IC-E6.1): its path and its identity when it was created (volume
/// serial number, file ID, length) and, from IC-E6.2, the SHA-256 of its content. Only a file whose identity and content still
/// match may ever be removed; a file in the store without such a record, with another identity or content, or recorded
/// without sufficient proof (no digest, an invalid or zero file ID) is not removed and is left alone.
/// </summary>
internal sealed record ManagedFile(string Path, string Volume, string FileId, long Bytes)
{
    /// <summary>Lowercase hex SHA-256 of the content when Prism created the file; null in records of format 2.</summary>
    public string? Sha256 { get; init; }

    /// <summary>The record carries every proof a removal needs: a volume, a nonzero file ID and a content digest.</summary>
    internal bool Proven => uint.TryParse(Volume, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _) &&
        ulong.TryParse(FileId, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong id) && id != 0 &&
        Bytes >= 0 && Sha256 is { Length: 64 } digest && digest.All(Uri.IsHexDigit);
}

/// <summary>
/// IC-E6.1: coordinates removing managed files with the work of the workspace that may need them. An import, a download or a
/// rename holds the gate while it runs; every change of the list moves the version on. A file is removed only while nothing
/// holds the gate and the list is still the version the cleanup was computed from; one removal at a time runs under the lock,
/// so work that starts meanwhile waits for that single removal and every later one is refused. Time is never used instead.
/// </summary>
internal sealed class PrismCleanupGate
{
    private readonly object _lock = new();
    private int _holds;
    private long _version;

    internal long Version { get { lock (_lock) return _version; } }
    internal bool Held { get { lock (_lock) return _holds > 0; } }

    /// <summary>The list changed: a cleanup computed from an earlier version removes nothing more.</summary>
    internal void Changed() { lock (_lock) _version++; }

    internal IDisposable Hold()
    {
        lock (_lock) { _holds++; _version++; }
        return new Release(this);
    }

    /// <summary>Runs one removal when the list is still <paramref name="version"/> and nothing holds the gate; otherwise null.</summary>
    internal ManagedResult? Run(long version, Func<ManagedResult> removal)
    {
        lock (_lock) return _holds == 0 && _version == version ? removal() : null;
    }

    private sealed class Release(PrismCleanupGate gate) : IDisposable
    {
        private int _done;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) != 0) return;
            lock (gate._lock) { gate._holds--; gate._version++; }
        }
    }
}

internal sealed record PrismDownloadCleanup(int Removed, int Kept, IReadOnlyList<string> Forgotten, IReadOnlyList<string> Problems, bool Aborted = false);

/// <summary>
/// IC-E6 / IC-E6.1: the life cycle of the managed store <c>downloads\</c> of downloaded sources (IC-E5). Only files recorded
/// as Prism's own (<see cref="ManagedFile"/>) that the published list no longer refers to are removed, each through its own
/// handle after its identity, its single link and its real path inside the store were verified; links and junctions on the
/// way are never followed. Anything else in the store stays: unknown files, files with another identity, files in use.
/// </summary>
internal static class PrismDownloadStore
{
    internal static PrismDownloadCleanup Clean(string dataDirectory, WorklistDocument document, IEnumerable<string> keep, PrismCleanupGate gate, long version)
    {
        string root = PrismUrlImport.Root(dataDirectory);
        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in document.Items.SelectMany(i => (i.Result?.Outputs ?? []).Append(i.Path)).Concat(keep))
        {
            try { referenced.Add(Path.GetFullPath(path)); }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { }
        }
        var forgotten = new List<string>();
        var problems = new List<string>();
        var remaining = new List<string>();
        int removed = 0, kept = 0;
        foreach (var file in document.Managed)
        {
            if (referenced.Contains(file.Path)) { kept++; remaining.Add(file.Path); continue; }
            var outcome = gate.Run(version, () => ManagedFiles.Delete(root, file));
            if (outcome is null) return new(removed, document.Managed.Count - removed, forgotten, problems, Aborted: true);
            switch (outcome.Value.Kind)
            {
                case ManagedOutcome.Removed: removed++; forgotten.Add(file.Path); break;
                case ManagedOutcome.Gone: forgotten.Add(file.Path); break;
                case ManagedOutcome.Foreign: kept++; forgotten.Add(file.Path); problems.Add(Path.GetFileName(file.Path) + ": " + outcome.Value.Reason); break;
                default: kept++; remaining.Add(file.Path); problems.Add(Path.GetFileName(file.Path) + ": " + outcome.Value.Reason); break;
            }
        }
        foreach (string folder in document.ManagedFolders)
        {
            string prefix = folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (remaining.Concat(referenced).Any(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) continue;
            var outcome = gate.Run(version, () => ManagedFiles.DeleteFolder(root, folder));
            if (outcome is null) return new(removed, kept, forgotten, problems, Aborted: true);
            if (outcome.Value.Kind is ManagedOutcome.Removed or ManagedOutcome.Gone or ManagedOutcome.Foreign) forgotten.Add(folder);
        }
        return new(removed, kept, forgotten, problems);
    }
}

internal enum ManagedOutcome { Removed, Gone, Foreign, Kept }
internal readonly record struct ManagedResult(ManagedOutcome Kind, string? Reason = null);

/// <summary>
/// IC-E6.1 / IC-E6.2: identity and removal of Prism's own files in its managed store through Windows handles (after the
/// pattern of the backup's LocalBackupFile). The handle is opened without following a reparse point and without write or
/// delete sharing; the file must be a regular file with one link whose real (final) path is the expected path inside the
/// store, with no link or junction on the way from the store, whose volume, nonzero file ID and length match the record and
/// whose content, read through that same handle, has the recorded SHA-256. It is then removed through that same handle, so
/// nothing can be swapped or changed in between.
/// </summary>
internal static class ManagedFiles
{
    private const uint GenericRead = 0x80000000, DeleteAccess = 0x00010000, ReadAttributes = 0x80, ShareRead = 1, OpenExisting = 3, OpenReparsePoint = 0x00200000;
    private const int FileDispositionInfo = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint Attributes, CreationLow, CreationHigh, AccessLow, AccessHigh, WriteLow, WriteHigh;
        public uint VolumeSerialNumber, SizeHigh, SizeLow, NumberOfLinks, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation information);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, [Out] char[] path, uint length, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, ref byte deleteFile, uint size);

    /// <summary>The identity of a file Prism has just created in its store, or null when it cannot be proven to be one.</summary>
    internal static ManagedFile? Identify(string root, string path)
    {
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        if (!Inside(root, full) || Redirected(root, full)) return null;
        using var handle = CreateFileW(full, GenericRead | ReadAttributes, ShareRead, 0, OpenExisting, OpenReparsePoint, 0);
        if (handle.IsInvalid || Facts(handle, full) is not { } facts) return null;
        try
        {
            using var stream = new FileStream(handle, FileAccess.Read);
            if (stream.Length != facts.Bytes) return null;
            return new(full, facts.Volume, facts.FileId, facts.Bytes) { Sha256 = Convert.ToHexStringLower(SHA256.HashData(stream)) };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    internal static ManagedResult Delete(string root, ManagedFile file)
    {
        string full = file.Path;
        if (!Inside(root, full)) return new(ManagedOutcome.Foreign, "leží mimo spravovanou složku");
        // A record without every proof (format 2 without a digest, an invalid or zero file ID) never permits a removal.
        if (!file.Proven) return new(ManagedOutcome.Foreign, "záznam nemá dostatečný důkaz vlastnictví, soubor zůstává");
        if (Redirected(root, full)) return new(ManagedOutcome.Kept, "cesta vede přes odkaz");
        using var handle = CreateFileW(full, GenericRead | DeleteAccess | ReadAttributes, ShareRead, 0, OpenExisting, OpenReparsePoint, 0);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            return error is 2 or 3 ? new(ManagedOutcome.Gone) : new(ManagedOutcome.Kept, new Win32Exception(error).Message);
        }
        if (Facts(handle, full) is not { } facts) return new(ManagedOutcome.Foreign, "není to běžný soubor Prismu na očekávaném místě");
        if (!string.Equals(facts.Volume, file.Volume, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(facts.FileId, file.FileId, StringComparison.OrdinalIgnoreCase) || facts.Bytes != file.Bytes)
            return new(ManagedOutcome.Foreign, "soubor má jinou identitu, než jakou Prism zaznamenal");
        try
        {
            // The content is read through the protected handle itself: nobody can write it until the handle closes.
            using var stream = new FileStream(handle, FileAccess.Read);
            if (stream.Length != file.Bytes ||
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(stream), Convert.FromHexString(file.Sha256!)))
                return new(ManagedOutcome.Foreign, "obsah souboru se od stažení změnil");
            byte delete = 1;
            return SetFileInformationByHandle(handle, FileDispositionInfo, ref delete, 1) ? new(ManagedOutcome.Removed)
                : new(ManagedOutcome.Kept, new Win32Exception(Marshal.GetLastWin32Error()).Message);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new(ManagedOutcome.Kept, error.Message);
        }
    }

    /// <summary>Removes an empty folder Prism created; a folder with content, a link or a redirected path stays.</summary>
    internal static ManagedResult DeleteFolder(string root, string folder)
    {
        try
        {
            string full = Path.GetFullPath(folder);
            if (!Inside(root, full)) return new(ManagedOutcome.Foreign, "leží mimo spravovanou složku");
            var info = new DirectoryInfo(full);
            if (!info.Exists) return new(ManagedOutcome.Gone);
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint) || Redirected(root, full)) return new(ManagedOutcome.Foreign, "složka je odkaz");
            if (info.EnumerateFileSystemInfos().Any()) return new(ManagedOutcome.Kept, "složka není prázdná");
            info.Delete(recursive: false);
            return new(ManagedOutcome.Removed);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            return new(ManagedOutcome.Kept, error.Message);
        }
    }

    private static (string Volume, string FileId, long Bytes)? Facts(SafeFileHandle handle, string expected)
    {
        if (!GetFileInformationByHandle(handle, out var info)) return null;
        // A regular file with one name: no folder, no link, no hard link another name of the user could share.
        if ((info.Attributes & (0x10 | 0x400)) != 0 || info.NumberOfLinks != 1) return null;
        // A volume without file IDs proves nothing about identity.
        if (info.IndexHigh == 0 && info.IndexLow == 0) return null;
        if (!string.Equals(FinalPath(handle), expected, StringComparison.OrdinalIgnoreCase)) return null;
        return (info.VolumeSerialNumber.ToString("X8", CultureInfo.InvariantCulture),
            (((ulong)info.IndexHigh << 32) | info.IndexLow).ToString("X16", CultureInfo.InvariantCulture),
            (long)(((ulong)info.SizeHigh << 32) | info.SizeLow));
    }

    private static string? FinalPath(SafeFileHandle handle)
    {
        var buffer = new char[32_768];
        uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        if (length == 0 || length >= buffer.Length) return null;
        string path = new(buffer, 0, (int)length);
        if (path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal)) return @"\\" + path[8..];
        return path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;
    }

    private static bool Inside(string root, string full) =>
        full.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>A link or junction on the way from the store (inclusive) down to the parent of <paramref name="full"/>.</summary>
    private static bool Redirected(string root, string full)
    {
        string store = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        try
        {
            for (string? directory = Path.GetDirectoryName(full); directory is not null && directory.Length >= store.Length;
                directory = Path.GetDirectoryName(directory))
            {
                if (!Directory.Exists(directory)) return false;
                if (File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint)) return true;
            }
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return true; }
    }
}
