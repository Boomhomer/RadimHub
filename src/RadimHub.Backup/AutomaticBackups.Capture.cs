using System.Runtime.Versioning;
using RadimHub.Backup.V2;
using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Backup;

internal enum LocalOutcome { Skipped, Verified, Warning, Failed, Cancelled, Uncertain, NeedsDecision, Busy }
// Reason names why a run needs a decision without persisting it: budget, count-limit or clock (R13-D).
internal sealed record LocalRun(Guid Plan, LocalOutcome Outcome, ManagedArtifact? Artifact = null, string? Reason = null);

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
                s => s with { Capture = null }, capture.Limit, capture.Sequence).ConfigureAwait(false);
        var progress = state.Plans.Single(p => p.Policy.Id == capture.Plan);
        if (result.State is V2PublicationState.NotPerformed or V2PublicationState.Unused)
        {
            Save(state, Update(state, Interrupted(progress, capture.Operation, Reason(result.State))) with { Capture = null });
            return new(capture.Plan, LocalOutcome.Failed);
        }
        return Isolate(state, capture, "unproven-publication");
    }

    private LocalRun Isolate(ManagedIndex state, ReservedCapture capture, string reason)
    {
        var policy = state.Plans.Single(p => p.Policy.Id == capture.Plan).Policy;
        var intent = IntentFor(capture.Operation);
        if (capture.Limit is not long limit || intent?.Length > limit) intent = null;
        var open = new UnresolvedOperation(UnresolvedOperation.Capture, capture.Operation, capture.Plan,
            capture.PolicyRevision, capture.Scope, capture.Started, reason,
            intent?.Length ?? capture.Limit ?? policy.Maximum, null, false, capture.Sequence, capture.Limit, intent);
        Save(state, state.WithOpen([.. state.Open, open]) with { Capture = null });
        return new(capture.Plan, LocalOutcome.NeedsDecision, Reason: reason);
    }

    private V2Receipt? IntentFor(Guid operation)
    {
        try { return BackupFiles.PublishingIntent(_directory, operation); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        { return null; }
    }

    // Historical open entries may have been accounted for as just one byte.
    private static bool UnknownReservation(ManagedIndex state) =>
        state.Open.Any(u => u.Kind == UnresolvedOperation.Capture && u.Bound == null);

    // R13-D1: the bytes a new capture of this plan may write. Plan and profile ceilings are shared real limits, not
    // reservations: recorded items and every unresolved capture count against them; the archive maximum caps the rest.
    internal static long CaptureLimit(ManagedIndex state, ManagedPlan plan)
    {
        long reservedAll = 0, reservedPlan = 0, total = 0, planBytes = 0;
        foreach (var u in state.Open.Where(u => u.Kind == UnresolvedOperation.Capture))
        {
            reservedAll = checked(reservedAll + u.Reserved);
            if (u.Plan == plan.Id) reservedPlan = checked(reservedPlan + u.Reserved);
        }
        foreach (var b in state.Backups)
        {
            total = checked(total + b.Size);
            if (b.Plan == plan.Id) planBytes = checked(planBytes + b.Size);
        }
        long planRoom = checked(plan.Bytes - planBytes - reservedPlan);
        long profileRoom = checked(TotalBudget - total - reservedAll);
        return Math.Max(0, Math.Min(plan.Maximum, Math.Min(planRoom, profileRoom)));
    }

    // R13-D1: Count is exceeded by at most one transitional item, and only when existing evidence already proves that
    // retention can remove an older item once the new one is qualified. Hope is not proof: no coverage, no rollover.
    internal static bool CountAllows(ManagedIndex state, PlanProgress progress, IManagedCoverage? coverage)
    {
        var plan = progress.Policy;
        var held = ManagedRetention.Held(state);
        var items = state.Backups.Where(b => b.Plan == plan.Id && !b.Pinned).ToArray();
        if (items.Length < plan.Count) return true;
        if (items.Length > plan.Count || coverage == null) return false;
        // HOTFIX-Q04: only an item retention itself may remove (numbered, so provably older than the new capture).
        return items.Any(b => ManagedRetention.Replaceable(b, plan, held) && coverage.Covers(b));
    }

    // R13-D3: a recorded time further ahead than a small correction means the clock moved back. Nothing is rewritten.
    internal static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(5);
    // The writer refuses the default timestamp. Even the longest cooldown must fit before admission.
    private static bool ClockRange(DateTimeOffset now) => now.Offset == TimeSpan.Zero &&
        now != default && DateTimeOffset.MaxValue - now >= HoldMaximum;

    internal static bool ClockAnomaly(PlanProgress p, DateTimeOffset now) =>
        !ClockRange(now) || p.Verified - now > ClockTolerance || p.Attempt - now > ClockTolerance ||
        p.Retry - now > TimeSpan.FromMinutes(60) + ClockTolerance || p.Hold?.Until - now > HoldMaximum + ClockTolerance;

    // HOTFIX-Q04 (SPB-Q04-F01): the bounded wait after the writer reached the ceiling.
    internal static readonly TimeSpan HoldMaximum = TimeSpan.FromHours(24);
    internal static BudgetHold HoldAfter(PlanProgress p, DateTimeOffset now, long limit)
    {
        Require(ClockRange(now));
        int count = Math.Min(6, (p.Hold?.Count ?? 0) + 1);
        var delay = TimeSpan.FromMinutes(60 << (count - 1));
        return new(now + (delay < HoldMaximum ? delay : HoldMaximum), limit, count);
    }

    // Held back only while nothing relevant changed: same plan revision (a change clears the hold) and no more room.
    internal static bool Cooling(ManagedIndex state, PlanProgress p, DateTimeOffset now) =>
        p.Hold is { } hold && now < hold.Until && CaptureLimit(state, p.Policy) <= hold.Limit;

    private static string Reason(V2PublicationState state) => state == V2PublicationState.Unused ? "closed-unused" : "not-performed";

    private PlanProgress Interrupted(PlanProgress progress, Guid operation, string reason)
    {
        var now = engine.Time.GetUtcNow();
        if (!ClockRange(now)) return progress with { NeedsDecision = true, Retry = null };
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
            if (open.Acknowledged) return new(open.Plan, LocalOutcome.NeedsDecision, Reason: open.Reason);
            Save(state, state.WithOpen([.. rest, open with { Acknowledged = true }]));
            return new(open.Plan, LocalOutcome.NeedsDecision);
        }
        if (open.Kind == UnresolvedOperation.Removal)
            return await ReconcileRemovalAsync(state, open, token).ConfigureAwait(false);
        if (open.Bound == null) return new(open.Plan, LocalOutcome.NeedsDecision, Reason: "unknown-reservation");
        if (open.Intent != null && IntentFor(operation) != open.Intent)
            return new(open.Plan, LocalOutcome.NeedsDecision, Reason: "publication-evidence");
        var result = await BackupFiles.RecoverUnpublishedAsync(_directory, operation, ManagedArtifact.NameOf(operation),
            engine.Registry, token).ConfigureAwait(false);
        if (token.IsCancellationRequested || result.State == V2PublicationState.Cancelled)
            return new(open.Plan, LocalOutcome.Cancelled);
        // BFX7-F01: NotPerformed is the same durable proof RecoverCaptureAsync accepts (no intent, ready, publishing,
        // complete or decision record, nothing at the final name, staging absent or removed here by its staged identity).
        // With no intent recorded for the operation either, nothing was published: release exactly this operation and its
        // reservation. Plan progress, cadence, failures and Sequence stay as they are (the number remains consumed);
        // historical revision and scope only matter when a record would be accepted, so they are not consulted here.
        // A repeat after an interrupted Reconcile finds the staging gone and decides the same way.
        if (result.State == V2PublicationState.NotPerformed && open.Intent == null)
        {
            Save(state, state.WithOpen(rest));
            return new(open.Plan, LocalOutcome.Failed, Reason: "not-performed");
        }
        // RV-BFX-01: the same holds for Unused, the FIX-C closure from the operation's own ready record (closing and closed
        // records, nothing at the final name, no publishing or complete record, staging removed by its intent identity).
        // Without a recorded intent it was isolated before publishing began, so nothing can be accepted from it.
        if (result.State == V2PublicationState.Unused && open.Intent == null)
        {
            Save(state, state.WithOpen(rest));
            return new(open.Plan, LocalOutcome.Failed);
        }
        var progress = state.Plans.Single(p => p.Policy.Id == open.Plan);
        bool historical = progress.Policy.Revision != open.PolicyRevision;
        if (progress.Policy.Scope != open.Scope)
            return new(open.Plan, LocalOutcome.NeedsDecision, Reason: "historical-scope");
        if (historical && (open.PolicyRevision > progress.Policy.Revision || open.Intent == null || open.Sequence == null))
            return new(open.Plan, LocalOutcome.NeedsDecision, Reason: "historical-proof");
        // RUBY-BFX-01: an isolated publication is accepted only within the plan's Count, at the current revision as well
        // (a later capture may have filled it meanwhile). Without coverage nothing may be replaced, so without room the
        // archive, its evidence and its reservation stay as they are until room is released explicitly.
        if ((historical || result.State == V2PublicationState.Verified) && !CountAllows(state, progress, null))
            return new(open.Plan, LocalOutcome.NeedsDecision, Reason: historical ? "historical-count" : "count-limit");
        if (result.State == V2PublicationState.Verified)
            return await RecordAsync(state, operation, open.Plan, open.Since, result, s => s.WithOpen(rest), open.Bound, open.Sequence)
                .ConfigureAwait(false);
        return new(open.Plan, LocalOutcome.NeedsDecision);
    }

    [SupportedOSPlatform("windows")]
    internal async Task<LocalRun> CaptureManagedAsync(Guid profile, Guid id, long policyRevision,
        CancellationToken token = default, bool runNow = false, IManagedCoverage? coverage = null, long? clockDecision = null)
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
        if (!ClockRange(now)) return new(id, LocalOutcome.NeedsDecision, Reason: "clock-range");
        if (UnknownReservation(state)) return new(id, LocalOutcome.NeedsDecision, Reason: "unknown-reservation");
        if (Blocked(state, id)) return new(id, LocalOutcome.NeedsDecision);
        if (clockDecision is { } observed)
            // R13-D3: one controlled capture, bound to the observed revision and only while the anomaly exists.
            Require(state.Revision == observed && ClockAnomaly(progress, now) && plan.Enabled &&
                !progress.NeedsDecision && progress.Failures < 4);
        else if (ClockAnomaly(progress, now)) return new(id, LocalOutcome.NeedsDecision, Reason: "clock");
        else if (!Due(progress, now, runNow)) return new(id, LocalOutcome.Skipped);
        // No I/O and no evidence change while the plan waits after a reached ceiling; never reported as a success.
        else if (!runNow && Cooling(state, progress, now)) return new(id, LocalOutcome.NeedsDecision, Reason: "budget");
        if (!CountAllows(state, progress, coverage)) return new(id, LocalOutcome.NeedsDecision, Reason: "count-limit");
        long limit = CaptureLimit(state, plan);
        if (limit <= 0) return new(id, LocalOutcome.NeedsDecision, Reason: "budget");
        token.ThrowIfCancellationRequested();
        try
        {
            Require(state.Backups.Length < MaximumItems && Pack(state).Length < MaximumBytes - 512 * 1024);
            Capacity(_directory, checked(limit + 3L * MaximumBytes));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            // Metadata itself may have no safe space. No reservation or capture has happened.
            // CLOSE (FIN-7): the reason is reported only; the hold itself is unchanged.
            try { Capacity(_directory, 3L * MaximumBytes); }
            catch (IOException) { return new(id, LocalOutcome.NeedsDecision, Reason: "capacity"); }
            Save(state, Update(state, progress with { NeedsDecision = true }));
            return new(id, LocalOutcome.NeedsDecision, Reason: "capacity");
        }
        // HOTFIX-Q04: the reservation order, assigned once here under automatic.lock and never derived from a clock.
        Require(state.LastSequence is not long.MaxValue);
        long sequence = (state.LastSequence ?? 0) + 1;
        var capture = new ReservedCapture(Guid.NewGuid(), id, policyRevision, plan.Scope, now, limit, sequence);
        progress = progress with { Attempt = now, Retry = null };
        state = Save(state, Update(state, progress) with { Capture = capture, LastSequence = sequence });
        Checkpoint?.Invoke(ManagedPoint.Reserved);
        string path = Path.Combine(_directory, ManagedArtifact.NameOf(capture.Operation));
        bool exceeded = false, otherLimit = false;
        var result = await BackupFiles.PublishV2Async(path, capture.Operation, engine.Registry, async (output, ct) =>
        {
            using var bounded = new BoundedArchive(output, limit);
            try
            {
                var manifest = await engine.WriteV2CandidateAsync(bounded, plan.Components, ct, scheduled: plan.Mode).ConfigureAwait(false);
                Require(manifest.Warnings.Length <= 256);
            }
            catch (BackupReadException error) when (error.Issue == BackupReadIssue.Limit)
            {
                exceeded = bounded.Exceeded;
                otherLimit = !exceeded;
                throw;
            }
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
            return await RecordAsync(state, capture.Operation, id, capture.Started, result, s => s with { Capture = null }, capture.Limit,
                capture.Sequence).ConfigureAwait(false);
        }
        if (result.State == V2PublicationState.Uncertain && token.IsCancellationRequested)
        {
            // R13-D2: cancelled after the intent. Close it now from its own evidence; after a rename evidence decides.
            var closed = await BackupFiles.RecoverUnpublishedAsync(_directory, capture.Operation,
                ManagedArtifact.NameOf(capture.Operation), engine.Registry, CancellationToken.None).ConfigureAwait(false);
            if (closed.State == V2PublicationState.Verified)
                return await RecordAsync(state, capture.Operation, id, capture.Started, closed, s => s with { Capture = null }, capture.Limit,
                    capture.Sequence).ConfigureAwait(false);
            if (closed.State is not (V2PublicationState.NotPerformed or V2PublicationState.Unused))
                return new(id, LocalOutcome.Uncertain);
            result = new(capture.Operation, V2PublicationState.Cancelled);
        }
        if (result.State is not (V2PublicationState.Failed or V2PublicationState.Cancelled) || result.Receipt != null)
            return new(id, LocalOutcome.Uncertain);
        var at = engine.Time.GetUtcNow();
        if (!ClockRange(at))
        {
            Save(state, Update(state, progress with { NeedsDecision = true }) with { Capture = null });
            return new(id, LocalOutcome.NeedsDecision, Reason: "clock-range");
        }
        if (result.State == V2PublicationState.Cancelled || exceeded)
        {
            // A cancellation or a reached ceiling is no failure of the plan: no count and no retry back-off. A reached
            // ceiling holds the unchanged plan back instead (SPB-Q04-F01), so it does not rewrite the same bytes every tick.
            string reason = exceeded ? "budget" : "cancelled";
            Save(state, Update(state, progress with { Interrupted = new(capture.Operation, reason, at),
                Hold = exceeded ? HoldAfter(progress, at, limit) : progress.Hold }) with { Capture = null });
            return exceeded ? new(id, LocalOutcome.NeedsDecision, Reason: "budget") : new(id, LocalOutcome.Cancelled);
        }
        int failures = progress.Failures + 1;
        var failed = progress with { Failures = failures, NeedsDecision = failures >= 4,
            Retry = RetryAt(at, failures) };
        Save(state, Update(state, failed) with { Capture = null });
        return new(id, LocalOutcome.Failed, Reason: otherLimit ? "content-limit" : null);
    }

    internal static DateTimeOffset? RetryAt(DateTimeOffset now, int attempts)
    {
        if (attempts >= 4) return null;
        Require(ClockRange(now) && attempts >= 1);
        return now.AddMinutes(15 << (attempts - 1));
    }

    internal static bool Due(PlanProgress p, DateTimeOffset now, bool runNow = false) =>
        p.Policy.Enabled && !p.NeedsDecision && p.Failures < 4 && !(p.Attempt > now || p.Retry > now || p.Verified > now) &&
        (runNow || p.Verified == null || now - p.Verified >= TimeSpan.FromHours(p.Policy.Hours));

    private async Task<LocalRun> RecordAsync(ManagedIndex state, Guid operation, Guid planId, DateTimeOffset started,
        V2PublicationResult result, Func<ManagedIndex, ManagedIndex> settle, long? bound = null, long? sequence = null)
    {
        var progress = state.Plans.Single(p => p.Policy.Id == planId);
        var plan = progress.Policy;
        CheckSelection(plan);
        var proof = result.Receipt!;
        var archive = result.Archive!;
        var remaining = settle(state);
        var pending = state.Open.SingleOrDefault(u => u.Operation == operation);
        LocalRun Hold(string reason) => state.Capture is { } active
            ? Isolate(state, active, reason)
            : new(planId, LocalOutcome.NeedsDecision, Reason: reason);
        if (bound == null || UnknownReservation(remaining))
            return Hold("unknown-reservation");
        if (proof.Length > bound || proof.Length > CaptureLimit(remaining, plan))
            return Hold("reservation-budget");
        if (IntentFor(operation) != proof with { Completed = false } ||
            (pending?.Intent is { } intent && intent != proof with { Completed = false }) ||
            state.Backups.Any(b => b.Id == proof.BackupId || b.Identity == proof.Identity))
            return Hold("publication-evidence");
        Require(proof.Completed && proof.Operation == operation && proof.FileName == ManagedArtifact.NameOf(operation) &&
            archive.Kind == BackupKind.Scheduled && archive.Scope == plan.Mode.ToString().ToLowerInvariant() &&
            proof.Length <= Math.Min(plan.Maximum, bound ?? long.MaxValue) && archive.BackupId == proof.BackupId &&
            archive.Components.OrderBy(c => c.Id, StringComparer.Ordinal).Select(c => (c.Id, c.PayloadVersion))
                .SequenceEqual(plan.Components.Zip(plan.Versions)));
        var now = engine.Time.GetUtcNow();
        // RV-BFX-02: a manifest time before the start only shows that the clock stepped back during the capture; it is held
        // there. The explicit Reconcile of the isolated operation may record it once the clock is no longer behind the
        // start: the archive is bound by its own intent, its time stays the manifest's and its age is its Sequence.
        if (!ClockRange(now) || now < started || now < archive.CreatedUtc || (pending == null && archive.CreatedUtc < started))
            return Hold("clock-during-publication");
        long? priorRevision = pending != null && pending.PolicyRevision != plan.Revision ? pending.PolicyRevision : null;
        var item = new ManagedArtifact(proof.BackupId, 2, proof.Length, proof.Sha256, proof.Identity, false, plan.Id,
            plan.Scope, now, proof, Proofs(archive), [.. archive.Warnings], priorRevision == null && plan.Destination is { } dest
                ? new Mirror(Guid.NewGuid(), MirrorState.Pending, 0, null, dest, null) : null, sequence, archive.CreatedUtc, priorRevision);
        using var stable = await VerifiedLease(item, CancellationToken.None).ConfigureAwait(false);
        CheckReceipt(item);
        bool accept = item.Complete || (plan.AllowIncomplete &&
            item.Payloads.All(p => p.Status == BackupComponentStatus.Supported) && item.Warnings.Length != 0 &&
            item.Warnings.All(w => w.ComponentId == BackupComponentIds.Kalendar && w.Code == "calendar.layout.unreadable" &&
                w.TargetId == "kalendar.workspace"));
        var done = progress with { Verified = accept ? now : progress.Verified, Failures = 0, Retry = null, NeedsDecision = !accept,
            Hold = null };
        // Reconciliation settles the old receipt only. Scheduling belongs to the current plan.
        if (pending != null) done = progress;
        Checkpoint?.Invoke(ManagedPoint.Recording);
        var finished = engine.Time.GetUtcNow();
        if (!ClockRange(finished) || finished < now) return Hold("clock-during-publication");
        Save(state, Update(remaining, done) with { Backups = [.. state.Backups, item] });
        Checkpoint?.Invoke(ManagedPoint.Recorded);
        return new(plan.Id, !accept ? LocalOutcome.NeedsDecision : item.Complete ? LocalOutcome.Verified : LocalOutcome.Warning, item);
    }

    [SupportedOSPlatform("windows")]
    internal async Task<IReadOnlyList<LocalRun>> RunManagedAsync(Guid profile, Guid? runNow, CancellationToken token,
        IManagedCoverage? coverage = null)
    {
        var runs = new List<LocalRun>();
        var state = InspectManaged(profile);
        if (state.Deleting != null) return [new(Guid.Empty, LocalOutcome.Uncertain)];
        if (state.Capture is { } pending)
        {
            LocalRun recovery;
            try { recovery = await RecoverCaptureAsync(profile, token).ConfigureAwait(false); }
            catch (ManagedBusyException) { return [new(pending.Plan, LocalOutcome.Busy)]; }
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
            if (runs.Any(r => r.Plan == policy.Id) || (runNow != null && runNow != policy.Id) || Blocked(state, policy.Id)) continue;
            var current = engine.Time.GetUtcNow();
            if (policy.Enabled && ClockAnomaly(progress, current))
            {
                // Reported, never skipped silently and never bypassed by run-now.
                runs.Add(new(policy.Id, LocalOutcome.NeedsDecision, Reason: ClockRange(current) ? "clock" : "clock-range"));
                continue;
            }
            if (!Due(progress, current, runNow.HasValue)) continue;
            try
            {
                var result = await CaptureManagedAsync(profile, policy.Id, policy.Revision, token, runNow.HasValue, coverage)
                    .ConfigureAwait(false);
                runs.Add(result);
                if (result.Outcome == LocalOutcome.Uncertain) break;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                runs.Add(new(policy.Id, LocalOutcome.Cancelled));
                break;
            }
            catch (ManagedBusyException)
            {
                runs.Add(new(policy.Id, LocalOutcome.Busy));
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
