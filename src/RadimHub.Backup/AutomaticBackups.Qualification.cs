using System.Runtime.Versioning;
using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Backup;

public sealed partial class AutomaticBackups
{
    [SupportedOSPlatform("windows")]
    internal ManagedIndex RevokeQualification(Guid profile, long revision, Guid id, Guid operation)
    {
        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        using var gate = engine.EnterLocalBackup() ?? throw new InvalidOperationException();
        var state = LoadIndex(profile);
        Require(state.Revision == revision && state.Capture == null && state.Deleting == null);
        var item = state.Backups.Single(b => b.Id == id);
        var proof = item.Qualification ?? throw new InvalidDataException();
        Require(proof.Operation == operation && !proof.Revoked);
        return Save(state, Change(state, item with { Qualification = proof with { Revoked = true } }));
    }

    [SupportedOSPlatform("windows")]
    internal IManagedCoverage PersistedCoverage(Guid profile, string environment) =>
        new Persisted(this, profile, environment);

    [SupportedOSPlatform("windows")]
    private sealed class Persisted(AutomaticBackups owner, Guid profile, string environment) : IManagedCoverage
    {
        internal bool Matches(ManagedArtifact item)
        {
            if (item.Qualification is not { Revoked: false } proof || proof.Profile != profile) return false;
            var state = owner.LoadIndex(profile);
            var active = state.Backups.SingleOrDefault(b => b.Id == item.Id);
            var progress = state.Plans.SingleOrDefault(p => p.Policy.Id == item.Plan);
            if (progress == null || active == null || active.Qualification != proof || state.Root != proof.Root ||
                progress.Policy.Components is not [BackupComponentIds.Shell] || RestoreProof.Bind(active) != proof.Binding)
                return false;
            owner.CheckSelection(progress.Policy);
            var now = owner.CurrentTime();
            return ClockRange(now) && !ClockAnomaly(progress, now) && proof.Applies(item, progress.Policy, environment, now);
        }

        public bool Covers(ManagedArtifact item)
        {
            try
            {
                if (!Matches(item)) return false;
                owner.CheckReceipt(item);
                using var stable = owner.VerifiedLease(item, CancellationToken.None).GetAwaiter().GetResult();
                return Matches(item);
            }
            catch (Exception ex) when (Operational(ex)) { return false; }
        }
    }

    private DateTimeOffset CurrentTime() => engine.Time.GetUtcNow();

    [SupportedOSPlatform("windows")]
    internal async Task<ManagedIndex> RecordQualificationAsync(Guid profile, long revision, Guid id, Guid operation,
        string binding, string environment, string result, CancellationToken token)
    {
        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        using var gate = engine.EnterLocalBackup() ?? throw new InvalidOperationException();
        var state = LoadIndex(profile);
        Require(state.Revision == revision && state.Capture == null && state.Deleting == null);
        var item = state.Backups.Single(b => b.Id == id);
        var progress = state.Plans.Single(p => p.Policy.Id == item.Plan);
        CheckSelection(progress.Policy);
        Require(progress.Policy.Components is [BackupComponentIds.Shell] && item.Complete && item.Sequence != null &&
            item.HistoricalRevision == null && item.Scope == progress.Policy.Scope && item.CapturedUtc != null &&
            !ManagedRetention.Held(state).Contains(item.Id) && RestoreProof.Bind(item) == binding);
        CheckReceipt(item);
        using var source = await VerifiedLease(item, token).ConfigureAwait(false);
        var now = engine.Time.GetUtcNow();
        var proof = new RestoreProof(1, RestoreProof.Replace, profile, state.Root, revision, progress.Policy.Revision,
            operation, now, binding, environment, result, false);
        Require(ClockRange(now) && !ClockAnomaly(progress, now) && proof.Applies(item, progress.Policy, environment, now));
        Checkpoint?.Invoke(ManagedPoint.BeforeQualification);
        token.ThrowIfCancellationRequested();
        var saved = Save(state, Change(state, item with { Qualification = proof }));
        Require(saved.Backups.Single(b => b.Id == id).Qualification == proof);
        Checkpoint?.Invoke(ManagedPoint.QualificationSaved);
        return saved;
    }
}
