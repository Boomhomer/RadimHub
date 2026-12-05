using RadimHub.Backup;

namespace RadimHub.Restore;

public enum RestoreMode { Replace, Merge }
public enum RestoreChangeKind { Added, Changed, Removed, Preserved }
public enum RestoreConflictKind { Identity, Name, Reference, Path }
public enum RestoreChoice { KeepLocal, UseIncoming, RenameIncoming, CopyIncoming, RetargetReference, RemapItemPath }

public sealed record RestoreChange(Guid ItemId, RestoreChangeKind Kind, string? BeforeName, string? AfterName);
public sealed record ConflictKey(string TargetId, Guid ItemId, RestoreConflictKind Kind, Guid? RelatedId = null);
public sealed record RestoreConflict(ConflictKey Key, string Description);
public sealed record RestoreResolution(ConflictKey Key, RestoreChoice Choice, string? Name = null, Guid? Id = null,
    WindowsAbsolutePath? Path = null);

public sealed record RestoreRevision(bool Exists, string Stamp)
{
    public static RestoreRevision Missing { get; } = new(false, "");
    internal static bool IsValid(RestoreRevision? revision) =>
        revision is { Exists: true, Stamp.Length: > 0 and <= 256 } || revision == Missing;
}

public sealed record TargetPreview(RestoreRevision Original, byte[] Candidate,
    IReadOnlyList<RestoreChange> Changes, IReadOnlyList<RestoreConflict> Conflicts,
    IReadOnlyList<RestorePreviewSection>? Sections = null);

/// <summary>
/// Binds a restore participant to a locally registered store. Plan and ReadRevision are read-only.
/// Mutation methods run under RestoreGate and must check the expected revision at publication.
/// A SQLite participant includes a transaction-local operation marker in the expected revision.
/// </summary>
public interface IRestoreTarget
{
    string ComponentId { get; }
    string TargetId { get; }
    string StorageIdentity { get; }
    TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths);
    RestoreRevision ReadRevision();
    RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId);

    // Coordinator locks come before RestoreGate. A transactional participant receives the revisions
    // already bound by the preview and then by the recovery journal.
    IDisposable? AcquireCoordination(RestoreRevision original) => null;
    IDisposable? AcquireApplyCoordination(ReadOnlyMemory<byte> candidate, RestoreRevision original) => AcquireCoordination(original);
    IDisposable? AcquireRecoveryCoordination(RestoreRevision original, RestoreRevision expected) => AcquireCoordination(original);
    /// <summary>Recognizes store-specific transient errors that are safe to retry after full recovery validation.</summary>
    bool IsTransientRecoveryError(Exception error) => false;
    RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId, CancellationToken token) =>
        ExpectedRevision(candidate, operationId);

    // Checks target permissions and target volume capacity without changing active data.
    // Returns a conservative byte estimate for temporary workspace and recovery copy.
    long Preflight(ReadOnlyMemory<byte> candidate);
    void CreateRecoveryCopy(string path);
    void VerifyRecoveryCopy(string path, RestoreRevision original);
    void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId);
    void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, RestoreRevision expected, Guid operationId, CancellationToken token) =>
        Apply(candidate, original, operationId);
    void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original);
    /// <summary>Checks additional live evidence before the coordinator writes to any target.</summary>
    void VerifyRollbackTarget(RestoreRevision expected, RestoreRevision original, Guid operationId) { }
    /// <summary>Read-only checks for stores whose revision does not cover every restored value.</summary>
    void VerifyRestoredOriginal(VerifiedRecoveryCopy copy, RestoreRevision original) { }
    /// <summary>Checks preserved evidence when an interrupted rollback has already returned a store to absence.</summary>
    void VerifyRestoredAbsence(RestoreRevision expected, Guid operationId) { }
}
