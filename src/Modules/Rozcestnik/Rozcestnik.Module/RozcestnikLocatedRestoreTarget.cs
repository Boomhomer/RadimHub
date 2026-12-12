using System.Runtime.CompilerServices;
using RadimHub.Backup;
using RadimHub.Restore;

namespace RadimHub.Modules.Rozcestnik;

/// <summary>
/// SPB-V2-07B-INT-6: the Pathfinder restore target with a documented location (from the BFX-6 bridge). It keeps the
/// domain rules of <see cref="RozcestnikRestoreTarget"/> and adds what a transactional V2 restore needs:
/// <list type="bullet">
/// <item>The live document must exist. A missing document refuses the preview and the apply (fail closed) instead of
/// being read as an empty store.</item>
/// <item>The file identity (volume and file index) seen by a preview belongs to that very plan: <see cref="Plan"/> returns a
/// new revision instance and binds the identity to that instance (reference identity, not value equality). Apply requires the
/// same instance, identity and revision, so a file replaced by another one with the same content is refused, and a later
/// preview never re-binds an earlier confirmed plan (SPB-V2-07B-FIN-1). A revision that did not come from a preview of this
/// target, such as an equal copy, refuses the apply (fail closed).</item>
/// <item>The original mutex of the location coordinates the transaction; a holder in another process refuses it.</item>
/// <item>The preview capacity is reported for the live file, the protection copy and the publication.</item>
/// </list>
/// No production composition registers it; that needs its own review and approval.
/// </summary>
internal sealed class RozcestnikLocatedRestoreTarget : IRestoreTarget, IReadOnlyPreviewCapacity
{
    internal const string Missing = "Dokument Pathfinderu v cílovém umístění chybí nebo není dostupný. Obnova se neprovede.";
    private readonly RozcestnikLocation _location;
    private readonly RozcestnikRestoreTarget _target;
    private readonly ConditionalWeakTable<RestoreRevision, Bound> _plans = new();
    private sealed record Bound(LocalBackupIdentity Identity);

    internal RozcestnikLocatedRestoreTarget(string dataFile)
        : this(RozcestnikLocation.Of(!string.IsNullOrWhiteSpace(dataFile) ? dataFile : throw new ArgumentException(nameof(dataFile)))) { }

    internal RozcestnikLocatedRestoreTarget(RozcestnikLocation location)
    {
        _location = location;
        _target = new(_location);
    }

    public string LivePath => _location.FilePath;
    public string StorageIdentity => _target.StorageIdentity;
    public string ComponentId => _target.ComponentId;
    public string TargetId => _target.TargetId;

    private FileStream Open()
    {
        try { return BackupContentReader.OpenStableFile(LivePath); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { throw new InvalidDataException(Missing, e); }
    }

    public RestoreRevision ReadRevision()
    {
        using var file = Open();
        var identity = LocalBackupFile.Identify(file.SafeFileHandle, LivePath);
        var revision = _target.ReadRevision();
        // The identity must not change while the revision is read.
        using var again = Open();
        if (LocalBackupFile.Identify(again.SafeFileHandle, LivePath) != identity) throw new RestorePlanChangedException();
        // Reading never binds: only the revision instance returned by a preview carries an identity.
        return revision;
    }

    private long Verify(RestoreRevision original)
    {
        if (!_plans.TryGetValue(original, out var bound)) throw new RestorePlanChangedException();
        using var file = Open();
        if (LocalBackupFile.Identify(file.SafeFileHandle, LivePath) != bound.Identity || _target.ReadRevision() != original)
            throw new RestorePlanChangedException();
        return file.Length;
    }

    public IReadOnlyList<PreviewSpaceDemand> EstimatePreviewSpace(ReadOnlyMemory<byte> candidate, RestoreRevision original,
        string recoveryRoot)
    {
        long length = Verify(original);
        return [new(LivePath, length, PreviewSpaceKind.Original, true),
            new(recoveryRoot, length, PreviewSpaceKind.Protection),
            new(LivePath, checked(candidate.Length * 2L), PreviewSpaceKind.Publication)];
    }

    public IDisposable AcquireCoordination(RestoreRevision original) => RozcestnikLease.Acquire(_location.MutexName);

    // The planner takes the original revision from the plan itself; this instance is the binding of the plan.
    public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
        PathRemapper paths)
    {
        LocalBackupIdentity identity;
        using (var file = Open()) identity = LocalBackupFile.Identify(file.SafeFileHandle, LivePath);
        var preview = _target.Plan(input, mode, resolutions, paths);
        using (var again = Open())
            if (LocalBackupFile.Identify(again.SafeFileHandle, LivePath) != identity) throw new RestorePlanChangedException();
        var original = new RestoreRevision(preview.Original.Exists, preview.Original.Stamp);
        _plans.Add(original, new(identity));
        return preview with { Original = original };
    }

    public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) =>
        _target.ExpectedRevision(candidate, operationId);
    public long Preflight(ReadOnlyMemory<byte> candidate) => _target.Preflight(candidate);
    public void CreateRecoveryCopy(string path) => _target.CreateRecoveryCopy(path);
    public void VerifyRecoveryCopy(string path, RestoreRevision original) => _target.VerifyRecoveryCopy(path, original);

    public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId)
    {
        Verify(original);
        _target.Apply(candidate, original, operationId);
    }

    // Rollback and recovery after a restart do not need the preview identity: they return the verified original copy.
    public void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original) =>
        _target.RestoreOriginal(copy, expected, original);
}
