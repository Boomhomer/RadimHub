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

    [SupportedOSPlatform("windows")]
    internal async Task<LocalRun> RecoverCaptureAsync(Guid profile, CancellationToken token = default)
    {
        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        using var gate = engine.EnterLocalBackup();
        var state = LoadIndex(profile);
        if (state.Capture is not { } capture) return new(Guid.Empty, LocalOutcome.Skipped);
        var result = await BackupFiles.ReconcileV2Async(_directory, capture.Operation, engine.Registry, token).ConfigureAwait(false);
        if (result.State == V2PublicationState.Unused && result.Receipt?.FileName == ManagedArtifact.NameOf(capture.Operation))
        {
            var progress = state.Plans.Single(p => p.Policy.Id == capture.Plan);
            Save(state, Update(state, progress with { NeedsDecision = true }) with { Capture = null });
            return new(capture.Plan, LocalOutcome.NeedsDecision);
        }
        return result.State == V2PublicationState.Verified ? await RecordAsync(state, result).ConfigureAwait(false)
            : new(capture.Plan, LocalOutcome.Uncertain);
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
        }, token).ConfigureAwait(false);
        if (result.State == V2PublicationState.Verified)
        {
            Checkpoint?.Invoke(ManagedPoint.Published);
            return await RecordAsync(state, result).ConfigureAwait(false);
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

    private async Task<LocalRun> RecordAsync(ManagedIndex state, V2PublicationResult result)
    {
        var capture = state.Capture!;
        var progress = state.Plans.Single(p => p.Policy.Id == capture.Plan);
        var plan = progress.Policy;
        CheckSelection(plan);
        var proof = result.Receipt!;
        var archive = result.Archive!;
        Require(proof.Completed && proof.Operation == capture.Operation && proof.FileName == ManagedArtifact.NameOf(capture.Operation) &&
            archive.Kind == BackupKind.Scheduled && archive.Scope == plan.Mode.ToString().ToLowerInvariant() &&
            proof.Length <= plan.Maximum && archive.BackupId == proof.BackupId &&
            archive.Components.OrderBy(c => c.Id, StringComparer.Ordinal).Select(c => (c.Id, c.PayloadVersion))
                .SequenceEqual(plan.Components.Zip(plan.Versions)));
        var now = engine.Time.GetUtcNow();
        Require(now >= capture.Started);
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
        Save(state, Update(state, done) with { Capture = null, Backups = [.. state.Backups, item] });
        Checkpoint?.Invoke(ManagedPoint.Recorded);
        return new(plan.Id, !accept ? LocalOutcome.NeedsDecision : item.Complete ? LocalOutcome.Verified : LocalOutcome.Warning, item);
    }

    [SupportedOSPlatform("windows")]
    internal async Task<IReadOnlyList<LocalRun>> RunManagedAsync(Guid profile, Guid? runNow, CancellationToken token)
    {
        var runs = new List<LocalRun>();
        var state = InspectManaged(profile);
        if (state.Deleting != null) return [new(Guid.Empty, LocalOutcome.Uncertain)];
        if (state.Capture != null)
        {
            var recovery = await RecoverCaptureAsync(profile, token).ConfigureAwait(false);
            runs.Add(recovery);
            if (recovery.Outcome == LocalOutcome.Uncertain) return runs;
            state = InspectManaged(profile);
        }
        foreach (var progress in state.Plans.OrderBy(p => p.Policy.Mode != ManagedMode.Configuration).ThenBy(p => p.Policy.Id))
        {
            var policy = progress.Policy;
            if (runs.Any(r => r.Plan == policy.Id) || (runNow != null && runNow != policy.Id) ||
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
