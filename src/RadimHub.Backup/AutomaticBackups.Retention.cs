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

    private async Task CheckQualified(ManagedArtifact item, ManagedPlan plan, FileStream file,
        IManagedCoverage coverage, CancellationToken token)
    {
        CheckSelection(plan);
        CheckReceipt(item);
        var archive = await VerifyArtifact(file, Path.Combine(_directory, item.Name), item, token).ConfigureAwait(false);
        Require(item.Scope == plan.Scope && archive.Scope == plan.Mode.ToString().ToLowerInvariant() &&
            !archive.IsIncomplete && coverage.Covers(item) &&
            item.Payloads.OrderBy(p => p.Id, StringComparer.Ordinal).Select(p => (p.Id, p.Version))
                .SequenceEqual(plan.Components.Zip(plan.Versions)));
    }

    [SupportedOSPlatform("windows")]
    internal async Task<RetentionStatus> RetainManagedAsync(Guid profile, long revision, IManagedCoverage coverage,
        CancellationToken token = default)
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
            var policy = state.Plans.Single(p => p.Policy.Id == target.Plan).Policy;
            var keep = proposal.Rows.Last(r => r.Artifact.Plan == target.Plan && verified.Contains(r.Artifact.Id) &&
                r.Artifact.Scope == policy.Scope && r.Artifact.Complete).Artifact;
            Require(keep.Id != target.Id && policy.Revision == row.PolicyRevision);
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
        if (state.Deleting == null) return RetentionStatus.NotRequested;
        try
        {
            await FinishRemoval(state, token).ConfigureAwait(false);
            return RetentionStatus.Blocked; // Re-plan only with fresh restore coverage.
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return RetentionStatus.Uncertain;
        }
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
