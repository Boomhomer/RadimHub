using System.Runtime.Versioning;
using System.Text.Json;
using RadimHub.Backup.V2;

namespace RadimHub.Backup;

internal sealed record BinaryBackupFile(string Id, string FileName, long Length, LocalBackupIdentity Identity, string Sha256, bool Deflate);

/// <summary>
/// A single published component revision. The provider hands over an owned domain read lease and the revision's
/// file identities and digests (recorded when the revision was published). The writer borrows each file once.
/// </summary>
internal sealed class BinaryBackupSnapshot : IDisposable
{
    private readonly IDisposable _directory;
    private readonly string _path;
    private readonly IDisposable _revisionLease;
    private readonly Func<bool> _revisionCurrent;
    public JsonElement Payload { get; }
    public IReadOnlyList<BackupCaptureWarning> Warnings { get; }
    public IReadOnlyList<V2FileSource> Files { get; }

    [SupportedOSPlatform("windows")]
    private BinaryBackupSnapshot(string root, JsonElement payload, IReadOnlyCollection<BinaryBackupFile> files,
        IReadOnlyList<BackupCaptureWarning> warnings, IDisposable revisionLease, Func<bool> revisionCurrent)
    {
        if (files.Count >= Budgets.Internal.DataEntries || warnings.Count > 1024)
            throw new BackupReadException(BackupReadIssue.Limit, "Binary snapshot entry or warning budget.");
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long remaining = Budgets.Internal.ExpandedBytes;
        foreach (var file in files)
        {
            if (!BackupAdapter.IsComponentId(file.Id) || !ids.Add(file.Id) ||
                !IsPlainName(file.FileName) || !names.Add(file.FileName) || file.Identity.FileIndex == 0 ||
                file.Sha256 is not { Length: 64 } || !file.Sha256.All(char.IsAsciiHexDigitLower))
                throw new BackupReadException(BackupReadIssue.Structure, "Invalid binary snapshot declaration.");
            if (file.Length < 0 || file.Length > remaining)
                throw new BackupReadException(BackupReadIssue.Limit, "Binary snapshot byte budget.");
            remaining -= file.Length;
        }

        Payload = payload.Clone();
        Warnings = Array.AsReadOnly(warnings.ToArray());
        Files = Array.AsReadOnly(files.Select(file =>
            new V2FileSource(file.Id, new(file.Length, () => Open(file), file.Deflate, file.Sha256))).ToArray());
        _revisionLease = revisionLease;
        _revisionCurrent = revisionCurrent;
        RequireCurrent();
        var directory = new PrivateBackupDirectory(root);
        _directory = directory;
        _path = directory.Path;
    }

    // Ownership of revisionLease transfers on entry, including failures.
    internal static BinaryBackupSnapshot Create(string root, JsonElement payload, IReadOnlyCollection<BinaryBackupFile> files,
        IReadOnlyList<BackupCaptureWarning> warnings, IDisposable revisionLease, Func<bool> revisionCurrent)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("Binary backup capture requires local Windows NTFS.");
            return new(root, payload, files, warnings, revisionLease, revisionCurrent);
        }
        catch { revisionLease.Dispose(); throw; }
    }

    internal void RequireCurrent()
    {
        if (!_revisionCurrent())
            throw new BackupReadException(BackupReadIssue.Integrity, "The published component revision changed.");
    }

    private Stream Open(BinaryBackupFile file)
    {
        RequireCurrent();
        string path = Path.Combine(_path, file.FileName);
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        try
        {
            if (LocalBackupFile.Identify(stream.SafeFileHandle, path) != file.Identity || stream.Length != file.Length)
                throw new BackupReadException(BackupReadIssue.Integrity, "The published binary file changed identity or length.");
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }

    internal static bool IsPlainName(string? name) => name is { Length: > 0 and <= 128 } &&
        char.IsAsciiLetterOrDigit(name[0]) && !name.EndsWith('.') &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-') && !Reserved(name);

    internal static bool Reserved(string name)
    {
        string stem = name.Split('.', 2)[0].TrimEnd(' ').ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" or "CLOCK$" ||
            stem.Length == 4 && stem[..3] is "COM" or "LPT" && "0123456789¹²³".Contains(stem[3]);
    }

    public void Dispose()
    {
        try { _directory.Dispose(); }
        finally { _revisionLease.Dispose(); }
    }
}
