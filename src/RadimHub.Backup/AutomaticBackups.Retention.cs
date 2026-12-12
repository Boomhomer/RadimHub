using System.Runtime.Versioning;
using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Backup;

public sealed partial class AutomaticBackups
{
    private sealed record Deleted(Guid Profile, Guid Operation, long Revision, Guid Id, LocalBackupIdentity Identity,
        long Size, string Digest, string IntentHash);

    private static Deleted ProofOfRemoval(ManagedIndex pending, ManagedArtifact item) =>
        new(pending.Profile, pending.Deleting!.Operation, pending.Revision, item.Id, item.Identity, item.Size,
            item.Sha256, Hash(Pack(pending)));

    private void CheckReceipt(ManagedArtifact item)
    {
        var proof = item.Receipt!;
        Require(BackupFiles.ReadReceipt(_directory, proof.Operation, true) == proof &&
            BackupFiles.ReadReceipt(_directory, proof.Operation, false) == proof with { Completed = false });
    }

    [SupportedOSPlatform("windows")]
    private async Task CheckQualified(ManagedArtifact item, ManagedPlan plan, FileStream file,
        IManagedCoverage coverage, CancellationToken token)
    {
        CheckSelection(plan);
        CheckReceipt(item);
        var archive = await VerifyArtifact(file, Path.Combine(_directory, item.Name), item, token).ConfigureAwait(false);
        Require(item.Scope == plan.Scope && archive.Scope == plan.Mode.ToString().ToLowerInvariant() &&
            !archive.IsIncomplete && (coverage is Persisted durable ? durable.Matches(item) : coverage.Covers(item)) &&
            item.Payloads.OrderBy(p => p.Id, StringComparer.Ordinal).Select(p => (p.Id, p.Version))
                .SequenceEqual(plan.Components.Zip(plan.Versions)));
    }

    [SupportedOSPlatform("windows")]
    internal async Task<RetentionStatus> RetainManagedAsync(Guid profile, long revision, IManagedCoverage coverage,
        CancellationToken token = default, IReadOnlySet<Guid>? authorized = null)
    {
        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        using var gate = engine.EnterLocalBackup() ?? throw new InvalidOperationException("Restore coordination required.");
        for (int step = 0; step <= MaximumItems; step++)
        {
            var state = LoadIndex(profile);
            if (state.Revision != revision || state.Capture != null || state.Deleting != null) return RetentionStatus.Blocked;
            var verified = state.Backups.Where(coverage.Covers).Select(b => b.Id).ToHashSet();
            var proposal = ManagedRetention.Plan(state, verified);
            if (proposal.Status != RetentionStatus.Ready) return proposal.Status;
            var row = proposal.Rows.First(r => r.Remove);
            var target = row.Artifact;
            if (authorized != null && !authorized.Contains(target.Id)) return RetentionStatus.Blocked;
            var policy = state.Plans.Single(p => p.Policy.Id == target.Plan).Policy;
            // HOTFIX-Q04: the same authority as the plan. The replacement is the newest item by reservation order and the
            // target must be provably older; a wall-clock time never decides which of the two survives.
            var keep = ManagedRetention.Keep(state, policy) ?? throw new InvalidDataException("No replacement.");
            Require(keep.Id != target.Id && verified.Contains(keep.Id) && policy.Revision == row.PolicyRevision &&
                ManagedRetention.Replaceable(target, policy, ManagedRetention.Held(state)) &&
                target.Sequence is long older && keep.Sequence is long newer && older < newer);
            string path = Path.Combine(_directory, target.Name);
            using var replacement = BackupContentReader.OpenStableFile(Path.Combine(_directory, keep.Name));
            await CheckQualified(keep, policy, replacement, coverage, token).ConfigureAwait(false);
            ManagedIndex pending;
            using (var handle = LocalBackupFile.OpenForRename(path, false))
            using (var file = new FileStream(handle, FileAccess.Read))
            {
                await CheckQualified(target, policy, file, coverage, token).ConfigureAwait(false);
                Capacity(_directory, 5L * MaximumBytes);
                var intent = new Removal(target.Id, Guid.NewGuid(), revision, row.Reason);
                Checkpoint?.Invoke(ManagedPoint.BeforeRemoval);
                token.ThrowIfCancellationRequested();
                pending = Save(state, state with { Deleting = intent });
                Checkpoint?.Invoke(ManagedPoint.RemovalIntent);
                using var check = new PrivateBackupDirectory(_directory);
                Require(Hash(Pack(LoadIndex(profile))) == Hash(Pack(pending)));
                if (coverage is Persisted durable) Require(durable.Matches(target) && durable.Matches(keep));
                CheckReceipt(target);
                CheckReceipt(keep);
                Require(LocalBackupFile.Identify(replacement.SafeFileHandle, Path.Combine(_directory, keep.Name)) == keep.Identity);
                Capacity(_directory, 3L * MaximumBytes);
                token.ThrowIfCancellationRequested();
                LocalBackupFile.DeleteOwned(handle, path, target.Identity);
            }
            Checkpoint?.Invoke(ManagedPoint.Removed);
            Require(!Exists(path));
            WriteNew(Part($"{pending.Deleting!.Operation:N}.removed"), _ => Encode(ProofOfRemoval(pending, target)));
            Checkpoint?.Invoke(ManagedPoint.RemovalProved);
            revision = (await FinishRemoval(pending, CancellationToken.None).ConfigureAwait(false)).Revision;
            Checkpoint?.Invoke(ManagedPoint.RemovalCommitted);
        }
        throw new InvalidDataException("Retention step bound.");
    }

    [SupportedOSPlatform("windows")]
    internal async Task<RetentionStatus> RecoverRemovalAsync(Guid profile, CancellationToken token = default)
    {
        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        using var gate = engine.EnterLocalBackup() ?? throw new InvalidOperationException("Restore coordination required.");
        var state = LoadIndex(profile);
        if (state.Deleting is not { } intent) return RetentionStatus.NotRequested;
        try
        {
            var item = state.Backups.Single(b => b.Id == intent.Id);
            if (!Exists(Path.Combine(_directory, item.Name)) && !Exists(Part($"{intent.Operation:N}.removed")))
            {
                // R13-C: the object is gone but nothing proves this removal took it. No proof is made up after the fact
                // and the item is not dropped: it stays recorded, protected and counted, awaiting an explicit decision.
                CheckReceipt(item);
                var plan = state.Plans.Single(p => p.Policy.Id == item.Plan).Policy;
                var open = new UnresolvedOperation(UnresolvedOperation.Removal, intent.Operation, plan.Id, plan.Revision,
                    item.Scope!, engine.Time.GetUtcNow(), "unproven-" + intent.Reason, 0, item.Id, false);
                Save(state, state.WithOpen([.. state.Open, open]) with { Deleting = null });
                return RetentionStatus.NeedsDecision;
            }
            await FinishRemoval(state, token).ConfigureAwait(false);
            return RetentionStatus.Blocked; // Re-plan only with fresh restore coverage.
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return RetentionStatus.Uncertain;
        }
    }

    // Reconcile of an unresolved removal: only the original object, verified against its receipt, closes it.
    private async Task<LocalRun> ReconcileRemovalAsync(ManagedIndex state, UnresolvedOperation open, CancellationToken token)
    {
        var item = state.Backups.Single(b => b.Id == open.Artifact);
        if (!Exists(Path.Combine(_directory, item.Name))) return new(open.Plan, LocalOutcome.NeedsDecision);
        CheckReceipt(item);
        using (await VerifiedLease(item, token).ConfigureAwait(false))
            Save(state, state.WithOpen(state.Open.Where(u => u.Operation != open.Operation)));
        return new(open.Plan, LocalOutcome.Verified, item);
    }

    private async Task<ManagedIndex> FinishRemoval(ManagedIndex state, CancellationToken token)
    {
        var intent = state.Deleting!;
        var item = state.Backups.Single(b => b.Id == intent.Id);
        string proof = Part($"{intent.Operation:N}.removed");
        CheckReceipt(item);
        if (Exists(Path.Combine(_directory, item.Name)))
        {
            Require(!Exists(proof));
            using var file = await VerifiedLease(item, token).ConfigureAwait(false);
            return Save(state, state with { Deleting = null });
        }
        Require(Decode<Deleted>(ReadEvidence(proof, 4096).Bytes) == ProofOfRemoval(state, item));
        Require(!Exists(Path.Combine(_directory, item.Name)));
        return Save(state, state with { Deleting = null, Backups = state.Backups.Where(b => b.Id != item.Id).ToArray() });
    }
}
