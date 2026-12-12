using System.Runtime.Versioning;
using RadimHub.Backup.V2;
using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Backup;

internal enum LocalOutcome { Skipped, Verified, Warning, Failed, Cancelled, Uncertain, NeedsDecision }
internal sealed record LocalRun(Guid Plan, LocalOutcome Outcome, ManagedArtifact? Artifact = null);

public sealed partial class AutomaticBackups
{
    private void CheckSelection(ManagedPlan plan)
    {
        ValidatePlan(plan);
        var selected = engine.Registry.Select(plan.Components).OrderBy(a => a.Id, StringComparer.Ordinal).ToArray();
        Require(selected.Select(a => a.Id).SequenceEqual(plan.Components) &&
            selected.Select(a => a.PayloadVersion).SequenceEqual(plan.Versions) &&
            selected.All(a => a.Id != BackupComponentIds.XmlFeedExplorer &&
                (a.CaptureFiles == null || plan.Mode != ManagedMode.Configuration)));
    }

    [SupportedOSPlatform("windows")]
    internal ManagedIndex ConfigureManaged(Guid profile, long revision, ManagedPlan policy)
    {
        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        using var gate = engine.EnterLocalBackup();
        var state = LoadIndex(profile);
        Require(state.Revision == revision && state.Capture == null && state.Deleting == null);
        var plan = Decode<ManagedPlan>(Encode(policy));
        CheckSelection(plan);
        var old = state.Plans.SingleOrDefault(p => p.Policy.Id == plan.Id);
        Require(plan.Revision == checked((old?.Policy.Revision ?? 0) + 1));
        var progress = new PlanProgress(plan, old?.Attempt, old?.Policy.Scope == plan.Scope ? old.Verified : null, null, 0, false);
        return Save(state, Update(state, progress));
    }

    private static ManagedIndex Update(ManagedIndex state, PlanProgress progress) =>
        state with { Plans = [.. state.Plans.Where(p => p.Policy.Id != progress.Policy.Id), progress] };

    // A plan is blocked while one of its operations is unresolved and nobody has decided to keep it aside.
    internal static bool Blocked(ManagedIndex state, Guid plan) => state.Open.Any(u => u.Plan == plan && !u.Acknowledged);

    // R13-B: an interrupted capture is closed only by its own durable evidence (BackupFiles.RecoverUnpublishedAsync).
    // Proven non-publication counts as one failed attempt; anything unproven is isolated, keeps its reserved bytes and
    // blocks only its own plan. Cancellation during recovery changes nothing.
    [SupportedOSPlatform("windows")]
    internal async Task<LocalRun> RecoverCaptureAsync(Guid profile, CancellationToken token = default)
    {
        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        using var gate = engine.EnterLocalBackup();
        var state = LoadIndex(profile);
        if (state.Capture is not { } capture) return new(Guid.Empty, LocalOutcome.Skipped);
        var result = await BackupFiles.RecoverUnpublishedAsync(_directory, capture.Operation,
            ManagedArtifact.NameOf(capture.Operation), engine.Registry, token).ConfigureAwait(false);
        if (token.IsCancellationRequested || result.State == V2PublicationState.Cancelled)
            return new(capture.Plan, LocalOutcome.Cancelled);
        if (result.State == V2PublicationState.Verified)
            return await RecordAsync(state, capture.Operation, capture.Plan, capture.Started, result,
                s => s with { Capture = null }).ConfigureAwait(false);
        var progress = state.Plans.Single(p => p.Policy.Id == capture.Plan);
        if (result.State is V2PublicationState.NotPerformed or V2PublicationState.Unused)
        {
            Save(state, Update(state, Interrupted(progress, capture.Operation, Reason(result.State))) with { Capture = null });
            return new(capture.Plan, LocalOutcome.Failed);
        }
        var open = new UnresolvedOperation(UnresolvedOperation.Capture, capture.Operation, capture.Plan, capture.PolicyRevision,
            capture.Scope, engine.Time.GetUtcNow(), "unproven-publication", capture.Limit ?? progress.Policy.Maximum, null, false);
        Save(state, state.WithOpen([.. state.Open, open]) with { Capture = null });
        return new(capture.Plan, LocalOutcome.NeedsDecision);
    }

    private static string Reason(V2PublicationState state) => state == V2PublicationState.Unused ? "closed-unused" : "not-performed";

    private PlanProgress Interrupted(PlanProgress progress, Guid operation, string reason)
    {
        var now = engine.Time.GetUtcNow();
        int failures = Math.Min(4, progress.Failures + 1);
        return progress with { Failures = failures, NeedsDecision = progress.NeedsDecision || failures >= 4,
            Retry = RetryAt(now, failures), Interrupted = new(operation, reason, now) };
    }

    internal enum ManagedDecision { Reconcile, Retain }

    // R13-B/C: the only ways out of an unresolved operation. Both are bound to the observed revision and operation.
    // Reconcile looks at the evidence again and acts only on proof. Retain keeps the operation, its files and its
    // reserved bytes exactly as they are and merely lets its plan continue; it never deletes, clears or forgets.
    [SupportedOSPlatform("windows")]
    internal async Task<LocalRun> DecideManagedAsync(Guid profile, long revision, Guid operation, ManagedDecision decision,
        CancellationToken token = default)
    {
        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        using var gate = engine.EnterLocalBackup();
        var state = LoadIndex(profile);
        Require(state.Revision == revision && state.Capture == null && state.Deleting == null && Enum.IsDefined(decision));
        var open = state.Open.SingleOrDefault(u => u.Operation == operation) ??
            throw new InvalidDataException("No such unresolved managed operation.");
        var rest = state.Open.Where(u => u.Operation != operation);
        if (decision == ManagedDecision.Retain)
        {
            Require(!open.Acknowledged);
            Save(state, state.WithOpen([.. rest, open with { Acknowledged = true }]));
            return new(open.Plan, LocalOutcome.NeedsDecision);
        }
        if (open.Kind == UnresolvedOperation.Removal)
            return await ReconcileRemovalAsync(state, open, token).ConfigureAwait(false);
        var result = await BackupFiles.RecoverUnpublishedAsync(_directory, operation, ManagedArtifact.NameOf(operation),
            engine.Registry, token).ConfigureAwait(false);
        if (token.IsCancellationRequested || result.State == V2PublicationState.Cancelled)
            return new(open.Plan, LocalOutcome.Cancelled);
        var progress = state.Plans.Single(p => p.Policy.Id == open.Plan);
        if (result.State == V2PublicationState.Verified && progress.Policy.Revision == open.PolicyRevision &&
            progress.Policy.Scope == open.Scope)
            return await RecordAsync(state, operation, open.Plan, open.Since, result, s => s.WithOpen(rest)).ConfigureAwait(false);
        if (result.State is V2PublicationState.NotPerformed or V2PublicationState.Unused)
        {
            Save(state, Update(state.WithOpen(rest), Interrupted(progress, operation, Reason(result.State))));
            return new(open.Plan, LocalOutcome.Failed);
        }
        return new(open.Plan, LocalOutcome.NeedsDecision);
    }

    [SupportedOSPlatform("windows")]
    internal async Task<LocalRun> CaptureManagedAsync(Guid profile, Guid id, long policyRevision,
        CancellationToken token = default, bool runNow = false)
    {
        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        using var gate = engine.EnterLocalBackup();
        var state = LoadIndex(profile);
        if (state.Capture != null || state.Deleting != null) return new(id, LocalOutcome.Uncertain);
        var progress = state.Plans.Single(p => p.Policy.Id == id);
        var plan = progress.Policy;
        Require(plan.Revision == policyRevision);
        CheckSelection(plan);
        var now = engine.Time.GetUtcNow();
        if (Blocked(state, id)) return new(id, LocalOutcome.NeedsDecision);
        if (!Due(progress, now, runNow)) return new(id, LocalOutcome.Skipped);
        token.ThrowIfCancellationRequested();
        try
        {
            Require(state.Backups.Length < MaximumItems && Pack(state).Length < MaximumBytes - 512 * 1024);
            Capacity(_directory, checked(plan.Maximum + 3L * MaximumBytes));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            // Metadata itself may have no safe space. No reservation or capture has happened.
            try { Capacity(_directory, 3L * MaximumBytes); }
            catch (IOException) { return new(id, LocalOutcome.NeedsDecision); }
            Save(state, Update(state, progress with { NeedsDecision = true }));
            return new(id, LocalOutcome.NeedsDecision);
        }
        var capture = new ReservedCapture(Guid.NewGuid(), id, policyRevision, plan.Scope, now);
        progress = progress with { Attempt = now, Retry = null };
        state = Save(state, Update(state, progress) with { Capture = capture });
        Checkpoint?.Invoke(ManagedPoint.Reserved);
        string path = Path.Combine(_directory, ManagedArtifact.NameOf(capture.Operation));
        var result = await BackupFiles.PublishV2Async(path, capture.Operation, engine.Registry, async (output, ct) =>
        {
            using var bounded = new BoundedArchive(output, plan.Maximum);
            var manifest = await engine.WriteV2CandidateAsync(bounded, plan.Components, ct, scheduled: plan.Mode).ConfigureAwait(false);
            Require(manifest.Warnings.Length <= 256);
        }, token, p => Checkpoint?.Invoke(p switch
        {
            V2PublicationPoint.Created => ManagedPoint.StagingCreated,
            V2PublicationPoint.Staged => ManagedPoint.StagingRecorded,
            V2PublicationPoint.Intent => ManagedPoint.PublicationReady,
            V2PublicationPoint.Renamed => ManagedPoint.PublicationRenamed,
            _ => ManagedPoint.PublicationStep
        })).ConfigureAwait(false);
        if (result.State == V2PublicationState.Verified)
        {
            Checkpoint?.Invoke(ManagedPoint.Published);
            return await RecordAsync(state, capture.Operation, id, capture.Started, result, s => s with { Capture = null })
                .ConfigureAwait(false);
        }
        if (result.State is not (V2PublicationState.Failed or V2PublicationState.Cancelled) || result.Receipt != null)
            return new(id, LocalOutcome.Uncertain);
        int failures = progress.Failures + 1;
        var failed = progress with { Failures = failures, NeedsDecision = failures >= 4,
            Retry = RetryAt(engine.Time.GetUtcNow(), failures) };
        Save(state, Update(state, failed) with { Capture = null });
        return new(id, result.State == V2PublicationState.Cancelled ? LocalOutcome.Cancelled : LocalOutcome.Failed);
    }

    internal static DateTimeOffset? RetryAt(DateTimeOffset now, int attempts) =>
        attempts >= 4 ? null : now.AddMinutes(15 << (attempts - 1));

    internal static bool Due(PlanProgress p, DateTimeOffset now, bool runNow = false) =>
        p.Policy.Enabled && !p.NeedsDecision && p.Failures < 4 && !(p.Attempt > now || p.Retry > now || p.Verified > now) &&
        (runNow || p.Verified == null || now - p.Verified >= TimeSpan.FromHours(p.Policy.Hours));

    private async Task<LocalRun> RecordAsync(ManagedIndex state, Guid operation, Guid planId, DateTimeOffset started,
        V2PublicationResult result, Func<ManagedIndex, ManagedIndex> settle)
    {
        var progress = state.Plans.Single(p => p.Policy.Id == planId);
        var plan = progress.Policy;
        CheckSelection(plan);
        var proof = result.Receipt!;
        var archive = result.Archive!;
        Require(proof.Completed && proof.Operation == operation && proof.FileName == ManagedArtifact.NameOf(operation) &&
            archive.Kind == BackupKind.Scheduled && archive.Scope == plan.Mode.ToString().ToLowerInvariant() &&
            proof.Length <= plan.Maximum && archive.BackupId == proof.BackupId &&
            archive.Components.OrderBy(c => c.Id, StringComparer.Ordinal).Select(c => (c.Id, c.PayloadVersion))
                .SequenceEqual(plan.Components.Zip(plan.Versions)));
        var now = engine.Time.GetUtcNow();
        Require(now >= started);
        var item = new ManagedArtifact(proof.BackupId, 2, proof.Length, proof.Sha256, proof.Identity, false, plan.Id,
            plan.Scope, now, proof, Proofs(archive), [.. archive.Warnings], plan.Destination is { } dest
                ? new Mirror(Guid.NewGuid(), MirrorState.Pending, 0, null, dest, null) : null);
        using var stable = await VerifiedLease(item, CancellationToken.None).ConfigureAwait(false);
        bool accept = item.Complete || (plan.AllowIncomplete &&
            item.Payloads.All(p => p.Status == BackupComponentStatus.Supported) && item.Warnings.Length != 0 &&
            item.Warnings.All(w => w.ComponentId == BackupComponentIds.Kalendar && w.Code == "calendar.layout.unreadable" &&
                w.TargetId == "kalendar.workspace"));
        var done = progress with { Verified = accept ? now : progress.Verified, Failures = 0, Retry = null, NeedsDecision = !accept };
        Checkpoint?.Invoke(ManagedPoint.Recording);
        Save(state, Update(settle(state), done) with { Backups = [.. state.Backups, item] });
        Checkpoint?.Invoke(ManagedPoint.Recorded);
        return new(plan.Id, !accept ? LocalOutcome.NeedsDecision : item.Complete ? LocalOutcome.Verified : LocalOutcome.Warning, item);
    }

    [SupportedOSPlatform("windows")]
    internal async Task<IReadOnlyList<LocalRun>> RunManagedAsync(Guid profile, Guid? runNow, CancellationToken token)
    {
        var runs = new List<LocalRun>();
        var state = InspectManaged(profile);
        if (state.Deleting != null) return [new(Guid.Empty, LocalOutcome.Uncertain)];
        if (state.Capture is { } pending)
        {
            LocalRun recovery;
            try { recovery = await RecoverCaptureAsync(profile, token).ConfigureAwait(false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {
                recovery = new(pending.Plan, LocalOutcome.Uncertain);
            }
            runs.Add(recovery);
            if (recovery.Outcome is LocalOutcome.Uncertain or LocalOutcome.Cancelled) return runs;
            state = InspectManaged(profile);
        }
        foreach (var progress in state.Plans.OrderBy(p => p.Policy.Mode != ManagedMode.Configuration).ThenBy(p => p.Policy.Id))
        {
            var policy = progress.Policy;
            if (runs.Any(r => r.Plan == policy.Id) || (runNow != null && runNow != policy.Id) || Blocked(state, policy.Id) ||
                !Due(progress, engine.Time.GetUtcNow(), runNow.HasValue)) continue;
            try
            {
                var result = await CaptureManagedAsync(profile, policy.Id, policy.Revision, token, runNow.HasValue).ConfigureAwait(false);
                runs.Add(result);
                if (result.Outcome == LocalOutcome.Uncertain) break;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                runs.Add(new(policy.Id, LocalOutcome.Cancelled));
                break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {
                runs.Add(new(policy.Id, LocalOutcome.Uncertain));
                break;
            }
        }
        return runs;
    }
}
