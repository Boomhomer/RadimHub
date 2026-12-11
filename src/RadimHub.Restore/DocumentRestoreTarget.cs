using System.Text;
using RadimHub.Storage;

namespace RadimHub.Restore;

/// <summary>
/// Production restore participant for one owner-validated document published through
/// <see cref="DocumentFile"/>. Plan and ReadRevision never create files or directories.
/// Every cooperating writer of the document must hold RestoreGate for its whole operation;
/// the target then only re-checks content revisions before publication and rollback.
/// Each operation first refuses redirected, offline or unsupported locations of the document,
/// its write-lock sidecar and ancestors (<see cref="LocalStoragePath"/>).
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public abstract class DocumentRestoreTarget : IRestoreTarget, IReadOnlyPreviewCapacity
{
    private readonly DocumentFile _file;

    protected DocumentRestoreTarget(string componentId, string targetId, string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(componentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetId);
        ComponentId = componentId;
        TargetId = targetId;
        _file = new(filePath);
        StorageIdentity = Integrity.Hash(Encoding.UTF8.GetBytes(_file.FilePath.ToUpperInvariant()));
    }

    public string ComponentId { get; }
    public string TargetId { get; }
    public string StorageIdentity { get; }
    public string FilePath => _file.FilePath;

    public abstract TargetPreview Plan(Backup.BackupComponent input, RestoreMode mode,
        IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths);

    /// <summary>Owner validation of a candidate before publication. Throw InvalidDataException when invalid.</summary>
    protected abstract void ValidateCandidate(ReadOnlySpan<byte> candidate);

    /// <summary>Read-only snapshot of the current bytes, or null when the document does not exist.</summary>
    protected (RestoreRevision Revision, byte[]? Bytes) ReadCurrent()
    {
        RequireLocation();
        var snapshot = _file.Read();
        return (Revision(snapshot.Bytes), snapshot.Bytes);
    }

    public RestoreRevision ReadRevision() => ReadCurrent().Revision;

    IReadOnlyList<PreviewSpaceDemand> IReadOnlyPreviewCapacity.EstimatePreviewSpace(ReadOnlyMemory<byte> candidate,
        RestoreRevision original, string recoveryRoot)
    {
        var (revision, bytes) = ReadCurrent();
        if (revision != original) throw new RestorePlanChangedException();
        long length = bytes?.LongLength ?? 0;
        return
        [
            new(FilePath, length, PreviewSpaceKind.Original, AlreadyAllocated: true),
            new(recoveryRoot, length, PreviewSpaceKind.Protection),
            new(FilePath, 2L * candidate.Length, PreviewSpaceKind.Publication)
        ];
    }

    public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) =>
        new(true, Integrity.Hash(candidate.Span));

    public long Preflight(ReadOnlyMemory<byte> candidate)
    {
        ValidateCandidate(candidate.Span);
        RequireLocation();
        var current = _file.Read();
        string directory = Path.GetDirectoryName(FilePath) ?? throw new IOException("Dokument nemá nadřazenou složku.");
        string existing = directory;
        while (!Directory.Exists(existing))
            existing = Path.GetDirectoryName(existing) ?? throw new DirectoryNotFoundException("Cílový svazek dokumentu neexistuje.");
        long required = checked((current.Bytes?.LongLength ?? 0L) + 2L * candidate.Length);
        if (new DriveInfo(Path.GetPathRoot(existing)!).AvailableFreeSpace < required)
            throw new IOException("Na cílovém svazku není dost místa pro obnovu dokumentu.");
        if (existing == directory)
        {
            string probe = Path.Combine(directory, $".restore-probe-{Guid.NewGuid():N}");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose)) { }
        }
        if (current.Bytes is not null)
            using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) { }
        return required;
    }

    public void CreateRecoveryCopy(string path)
    {
        RequireLocation();
        var current = _file.Read();
        if (current.Bytes is null) throw new IOException("Původní dokument mezitím zmizel.");
        RecoveryCopyFile.Write(path, current.Bytes);
    }

    public void VerifyRecoveryCopy(string path, RestoreRevision original) =>
        Require(Revision(File.ReadAllBytes(path)), original);

    public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId)
    {
        ValidateCandidate(candidate.Span);
        RequireLocation();
        var current = _file.Read();
        Require(Revision(current.Bytes), original);
        _file.Write(current.Revision, candidate.Span);
    }

    public void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original)
    {
        RequireLocation();
        var current = _file.Read();
        Require(Revision(current.Bytes), expected);
        if (copy is null)
        {
            if (original.Exists) throw new IOException("Chybí bezpečnostní kopie existujícího dokumentu.");
            File.Delete(FilePath); // The document did not exist before; all writers hold the gate.
            return;
        }
        byte[] bytes = copy.ReadAllBytes();
        Require(Revision(bytes), original);
        _file.Write(current.Revision, bytes);
    }

    private void RequireLocation() => LocalStoragePath.Require(FilePath, ".write.lock");

    private static RestoreRevision Revision(byte[]? bytes) =>
        bytes is null ? RestoreRevision.Missing : new(true, Integrity.Hash(bytes));

    private static void Require(RestoreRevision actual, RestoreRevision expected)
    {
        if (actual != expected) throw new IOException("Dokument se změnil mimo řízenou obnovu.");
    }
}
