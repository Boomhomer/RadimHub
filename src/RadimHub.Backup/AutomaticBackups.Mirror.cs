using System.Runtime.Versioning;
using RadimHub.Backup.V2;
using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Backup;

internal sealed record MirrorRun(Guid BackupId, MirrorState Outcome);
internal sealed record ManagedBatch(IReadOnlyList<LocalRun> Local, RetentionStatus Retention, IReadOnlyList<MirrorRun> External)
{
    internal Guid[] BlockedPlans { get; init; } = [];
    internal Guid[] BlockedTransfers { get; init; } = [];
    // Typed decisions the profile is waiting for (R13-B/C); each names its operation, plan, reason and reserved bytes.
    internal UnresolvedOperation[] Unresolved { get; init; } = [];
}

public sealed partial class AutomaticBackups
{
    [SupportedOSPlatform("windows")]
    internal async Task<ManagedBatch> CheckManagedAsync(Guid profile, Guid? runNow, CancellationToken token,
        IManagedCoverage? coverage = null, Func<LocalBackupIdentity, string?>? destination = null)
    {
        var status = RetentionStatus.NotRequested;
        if (!ClockRange(engine.Time.GetUtcNow()))
        {
            LocalRun range = new(Guid.Empty, LocalOutcome.NeedsDecision, Reason: "clock-range");
            if (InspectManaged(profile).Capture == null) return new([range], status, []);
            try
            {
                var recovered = await RecoverCaptureAsync(profile, token).ConfigureAwait(false);
                return new([recovered, range], status, []) { Unresolved = InspectManaged(profile).Open };
            }
            catch (ManagedBusyException) { return new([new(Guid.Empty, LocalOutcome.Busy), range], status, []); }
        }
        if (InspectManaged(profile).Deleting != null)
        {
            // An unproven removal becomes an isolated decision (R13-C); the rest of the profile then carries on.
            try { status = await RecoverRemovalAsync(profile, token).ConfigureAwait(false); }
            catch (ManagedBusyException) { return new([new(Guid.Empty, LocalOutcome.Busy)], RetentionStatus.NotRequested, []); }
            if (status != RetentionStatus.NeedsDecision) return new([], status, []);
        }
        var runs = await RunManagedAsync(profile, runNow, token, coverage).ConfigureAwait(false);
        var transfers = new List<MirrorRun>();
        // R13-F: another live process owns the profile; this check stops without touching evidence.
        if (runs.Any(r => r.Outcome == LocalOutcome.Busy)) return new(runs, RetentionStatus.NotRequested, transfers);
        if (runs.Any(r => r.Outcome == LocalOutcome.Uncertain)) return new(runs, RetentionStatus.Blocked, transfers);
        try
        {
            if (coverage != null)
                status = await RetainManagedAsync(profile, InspectManaged(profile).Revision, coverage, token).ConfigureAwait(false);
        }
        catch (ManagedBusyException) { return new([.. runs, new(Guid.Empty, LocalOutcome.Busy)], RetentionStatus.NotRequested, transfers); }
        catch (Exception ex) when (Operational(ex)) { status = RetentionStatus.Failed; }
        try
        {
            var state = InspectManaged(profile);
            if (state.Deleting != null || state.Capture != null) return new(runs, RetentionStatus.Uncertain, transfers);
            foreach (var b in state.Backups.Where(b => b.External is { State: not (MirrorState.Verified or MirrorState.LocalOnly or MirrorState.NeedsDecision) })
                .Where(b => !(b.External!.RetryUtc > engine.Time.GetUtcNow())).OrderBy(b => b.PublishedUtc).ThenBy(b => b.Id).Take(16))
            {
                if (token.IsCancellationRequested) break;
                try
                {
                    var path = destination?.Invoke(b.External!.Destination);
                    var mirror = await TransferManagedAsync(profile, b.Id, path, token).ConfigureAwait(false);
                    transfers.Add(new(b.Id, mirror.State));
                }
                catch (Exception ex) when (Operational(ex)) { transfers.Add(new(b.Id, MirrorState.Uncertain)); }
            }
        }
        catch (Exception ex) when (Operational(ex)) { transfers.Add(new(Guid.Empty, MirrorState.Uncertain)); }
        try
        {
            var final = InspectManaged(profile);
            return new(runs, status, transfers)
            {
                BlockedPlans = final.Plans.Where(p => p.NeedsDecision || Blocked(final, p.Policy.Id) ||
                    (p.Policy.Enabled && ClockAnomaly(p, engine.Time.GetUtcNow()))).Select(p => p.Policy.Id).ToArray(),
                Unresolved = final.Open,
                BlockedTransfers = final.Backups.Where(b => b.External is { State: MirrorState.NeedsDecision, Acknowledged: false })
                    .Select(b => b.Id).ToArray()
            };
        }
        catch (Exception ex) when (Operational(ex)) { return new(runs, RetentionStatus.Uncertain, transfers); }
    }

    private static bool Operational(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException
        or OperationCanceledException or ArgumentException and not ArgumentNullException or System.Text.Json.JsonException;

    [SupportedOSPlatform("windows")]
    internal async Task<Mirror> TransferManagedAsync(Guid profile, Guid id, string? path, CancellationToken token)
    {
        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        using var gate = engine.EnterLocalBackup();
        var state = LoadIndex(profile);
        Require(state.Deleting == null && state.Capture == null);
        var item = state.Backups.Single(b => b.Id == id);
        var mirror = item.External ?? throw new InvalidDataException("Transfer was not requested.");
        var now = engine.Time.GetUtcNow();
        if (mirror.State is MirrorState.Verified or MirrorState.LocalOnly or MirrorState.NeedsDecision || mirror.RetryUtc > now) return mirror;
        Require(ClockRange(now));
        var policy = state.Plans.Single(p => p.Policy.Id == item.Plan);
        if (!policy.Policy.Enabled || policy.NeedsDecision || policy.Policy.Destination != mirror.Destination ||
            policy.Policy.Scope != item.Scope || mirror.Destination == state.Root)
            return Record(mirror with { State = MirrorState.NeedsDecision, RetryUtc = null });
        bool reconcile = mirror.State is MirrorState.Copying or MirrorState.Uncertain;
        int attempt = mirror.State == MirrorState.Copying ? mirror.Attempts : mirror.Attempts + 1;
        Require(attempt is >= 1 and <= 4);
        var active = mirror with { State = MirrorState.Copying, Attempts = attempt, RetryUtc = null };
        if (mirror != active) Record(active);
        Checkpoint?.Invoke(ManagedPoint.Copying);
        MirrorState outcome;
        V2Receipt? receipt = null;
        try
        {
            CheckReceipt(item);
            using var source = await VerifiedLease(item, token).ConfigureAwait(false);
            if (path == null) throw new IOException("Destination unavailable.");
            Require(BackupFiles.SupportedDestination(path, directory: true));
            using var external = new PrivateBackupDirectory(path);
            Require(DirectoryIdentity(external.Path) == mirror.Destination);
            Capacity(path, reconcile ? 16384 : checked(item.Size + 16384));
            var result = reconcile
                ? await BackupFiles.ReconcileV2Async(path, mirror.Operation, engine.Registry, token).ConfigureAwait(false)
                : await BackupFiles.CopyV2Async(_directory, item.Receipt!, Path.Combine(external.Path, item.Name),
                    mirror.Operation, engine.Registry, token).ConfigureAwait(false);
            outcome = result.State switch
            {
                V2PublicationState.Verified => MirrorState.Verified,
                V2PublicationState.Conflict => MirrorState.NeedsDecision,
                V2PublicationState.Failed when !reconcile => MirrorState.Failed,
                V2PublicationState.Cancelled when !reconcile && result.Receipt == null => MirrorState.Cancelled,
                _ => MirrorState.Uncertain
            };
            if (outcome == MirrorState.Verified)
            {
                var proof = result.Receipt!;
                Require(proof.Completed && proof.BackupId == item.Id && proof.Length == item.Size &&
                    proof.Sha256 == item.Sha256 && proof.Operation == mirror.Operation && proof.FileName == item.Name &&
                    proof.Identity.Volume == mirror.Destination.Volume && proof.Identity != item.Identity);
                receipt = proof;
            }
        }
        catch (OperationCanceledException) { outcome = reconcile ? MirrorState.Uncertain : MirrorState.Cancelled; }
        catch (IOException) { outcome = reconcile ? MirrorState.Uncertain : MirrorState.Failed; }
        catch (Exception ex) when (Operational(ex)) { outcome = MirrorState.NeedsDecision; }
        Checkpoint?.Invoke(ManagedPoint.Mirrored);
        var finished = engine.Time.GetUtcNow();
        if ((!ClockRange(finished) || attempt >= 4) && outcome != MirrorState.Verified) outcome = MirrorState.NeedsDecision;
        return Record(active with { State = outcome, Receipt = receipt, RetryUtc =
            outcome is MirrorState.NeedsDecision or MirrorState.Verified ? null : RetryAt(finished, attempt) });

        Mirror Record(Mirror value)
        {
            state = Save(state, Change(state, item with { External = value }));
            return value;
        }
    }
}
