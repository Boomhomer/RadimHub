using System.Runtime.Versioning;
using System.Text;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using static RadimHub.Backup.AutomaticEvidence;

// HOTFIX-Q04 (SPB-Q04-F01): after the writer reached a ceiling the unchanged plan waits instead of rewriting the
// same bytes every 15-minute tick. Simulated clock, counted adapter calls, small fixtures on private NTFS folders.
internal static partial class ManagedTests
{
    private sealed class Calls { internal int Count; internal bool Broken; }

    [SupportedOSPlatform("windows")]
    private static AutomaticBackups HoldOwner(string path, Clock clock, Calls calls) =>
        new(new BackupEngine(new([BackupAdapter.Create<object>("Fixture", 1, _ =>
        {
            calls.Count++;
            if (calls.Broken) throw new IOException("transient");
            return ValueTask.FromResult<object>(new { value = "new" });
        })]), clock), path);

    internal static async Task BudgetHolds(string root)
    {
        HoldRules();
        if (!OperatingSystem.IsWindows()) return;
        long size = await ArchiveSize(root);
        await HoldTicks(root, size);
        await HoldEscapes(root, size);
        await HoldFailures(root, size);
        await HoldLimits(root, size);
    }

    [SupportedOSPlatform("windows")]
    private static async Task<long> ArchiveSize(string root)
    {
        var (probe, _, _) = Fresh(root, Policy with { Count = 50 });
        return (await probe.RunManagedAsync(Profile, null, default)).Single().Artifact!.Size;
    }

    [SupportedOSPlatform("windows")]
    private static (AutomaticBackups Owner, string Path, Clock Clock, Calls Calls) Held(string root, ManagedPlan policy)
    {
        var clock = new Clock();
        var calls = new Calls();
        string path = Private(root);
        var owner = HoldOwner(path, clock, calls);
        owner.MigrateManaged(Profile, true);
        owner.ConfigureManaged(Profile, 1, policy);
        return (owner, path, clock, calls);
    }

    private static string[] Listing(string path) => [.. Directory.GetFiles(path).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];

    // Pure rules: escalation, the exact edges of the wait and of the room, the clock bound and the evidence.
    private static void HoldRules()
    {
        var t = new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero);
        var p = new PlanProgress(Policy, t, null, null, 0, false);
        int[] minutes = [60, 120, 240, 480, 960, 1440, 1440, 1440];
        for (int i = 0; i < minutes.Length; i++)
        {
            p = p with { Hold = AutomaticBackups.HoldAfter(p, t, 10) };
            Require(p.Hold is { } h && h.Until == t.AddMinutes(minutes[i]) && h.Count == Math.Min(6, i + 1) && h.Limit == 10);
        }
        var state = new ManagedIndex(2, Profile, new(1, 1), new(1, 2), Guid.NewGuid(), 1, null, [], [p], null, null);
        long room = AutomaticBackups.CaptureLimit(state, Policy);
        Require(room == Policy.Bytes);
        var hold = new BudgetHold(t.AddMinutes(60), room, 1);
        var held = p with { Hold = hold };
        // The wait ends exactly at Until; the same room keeps it, one more byte of room ends it.
        Require(AutomaticBackups.Cooling(state, held, hold.Until.AddTicks(-1)) && !AutomaticBackups.Cooling(state, held, hold.Until) &&
            !AutomaticBackups.Cooling(state, held with { Hold = hold with { Limit = room - 1 } }, t) &&
            AutomaticBackups.Cooling(state, held with { Hold = hold with { Limit = room + 1 } }, t) &&
            !AutomaticBackups.Cooling(state, p with { Hold = null }, t));
        // Room released elsewhere (an unresolved reservation closed) is a relevant change; a smaller room is not.
        var open = new UnresolvedOperation(UnresolvedOperation.Capture, Guid.NewGuid(), Policy.Id, 1, Policy.Scope, t,
            "unproven-publication", Budgets.GiB / 2, null, true);
        var reserved = state.WithOpen([open]);
        long tight = AutomaticBackups.CaptureLimit(reserved, Policy);
        var tightHeld = p with { Hold = hold with { Limit = tight } };
        Require(tight == Policy.Bytes - Budgets.GiB / 2 && AutomaticBackups.Cooling(reserved, tightHeld, t) &&
            !AutomaticBackups.Cooling(state, tightHeld, t));
        // A wait further ahead than the longest one plus the tolerance is a clock anomaly, never a silent block.
        var bound = t + AutomaticBackups.HoldMaximum + AutomaticBackups.ClockTolerance;
        var plain = new PlanProgress(Policy, null, null, null, 0, false);
        Require(!AutomaticBackups.ClockAnomaly(plain with { Hold = hold with { Until = bound } }, t) &&
            AutomaticBackups.ClockAnomaly(plain with { Hold = hold with { Until = bound.AddTicks(1) } }, t));
        // Evidence: optional, written only when present, validated, rejected when malformed.
        Require(!Encoding.UTF8.GetString(Pack(state with { Plans = [p with { Hold = null }] })).Contains("\"hold\"", StringComparison.Ordinal));
        Require(Unpack(Pack(state with { Plans = [held] })).Plans.Single().Hold == hold);
        foreach (var bad in new[] { hold with { Limit = 0 }, hold with { Limit = -1 }, hold with { Count = 0 }, hold with { Count = 7 },
            hold with { Until = new DateTimeOffset(hold.Until.DateTime, TimeSpan.FromHours(1)) },
            hold with { Limit = Budgets.Internal.ArchiveBytes + 1 } })
            Reject(() => Pack(state with { Plans = [p with { Hold = bad }] }));
    }

    // The F01 scenario: 16 ticks of 15 minutes with an unchanged plan, a restart in the middle and the exact edge.
    [SupportedOSPlatform("windows")]
    private static async Task HoldTicks(string root, long size)
    {
        var (owner, path, clock, calls) = Held(root, Policy with { Count = 50, Bytes = size / 2 });
        string index = Path.Combine(path, "automatic-state.json");
        var start = clock.Now;
        var writes = new List<int>();
        for (int tick = 0; tick < 16; tick++)
        {
            clock.Now = start.AddMinutes(15 * tick);
            if (tick == 5) owner = HoldOwner(path, clock, calls); // a restart: a new owner over the same evidence
            int before = calls.Count;
            byte[] seen = File.ReadAllBytes(index);
            string[] files = Listing(path);
            var run = (await owner.RunManagedAsync(Profile, null, default)).Single();
            var plan = owner.InspectManaged(Profile).Plans.Single();
            Require(run is { Outcome: LocalOutcome.NeedsDecision, Reason: "budget" } &&
                plan is { Failures: 0, Retry: null, NeedsDecision: false, Interrupted.Reason: "budget" } &&
                Directory.GetFiles(path, "*.rhbackup").Length == 0 && Directory.GetFiles(path, ".radimhub-v2-*.archive").Length == 0);
            if (calls.Count != before) writes.Add(tick);
            else Require(File.ReadAllBytes(index).SequenceEqual(seen) && Listing(path).SequenceEqual(files));
        }
        int per = calls.Count / 3;
        var hold = owner.InspectManaged(Profile).Plans.Single().Hold!;
        Require(per > 0 && calls.Count == 3 * per && writes.SequenceEqual([0, 4, 12]) &&
            hold == new BudgetHold(start.AddMinutes(180 + 240), size / 2, 3));
        // The exact edge after a restart: one tick before Until nothing happens, at Until the next attempt runs.
        owner = HoldOwner(path, clock, calls);
        clock.Now = hold.Until.AddTicks(-1);
        Require((await owner.RunManagedAsync(Profile, null, default)).Single().Reason == "budget" && calls.Count == 3 * per);
        clock.Now = hold.Until;
        Require((await owner.RunManagedAsync(Profile, null, default)).Single().Reason == "budget" && calls.Count == 4 * per &&
            owner.InspectManaged(Profile).Plans.Single().Hold == new BudgetHold(hold.Until.AddMinutes(480), size / 2, 4));
        // An explicit run-now is not held back, but the writer ceiling still applies to it.
        clock.Now = clock.Now.AddMinutes(15);
        Require((await owner.RunManagedAsync(Profile, PlanId, default)).Single() is { Outcome: LocalOutcome.NeedsDecision, Reason: "budget" } &&
            calls.Count == 5 * per && Directory.GetFiles(path, "*.rhbackup").Length == 0 &&
            owner.InspectManaged(Profile).Plans.Single().Hold!.Count == 5);
        // Nor does run-now pass the free-space reserve: refused before any adapter call or evidence change.
        byte[] before2 = File.ReadAllBytes(index);
        owner.Available = _ => 0;
        Require((await owner.RunManagedAsync(Profile, PlanId, default)).Single().Outcome == LocalOutcome.NeedsDecision &&
            calls.Count == 5 * per && File.ReadAllBytes(index).SequenceEqual(before2));
        owner = HoldOwner(path, clock, calls);
        // A clock moved back far: reported as a clock decision, never a silent block; the approved capture starts a new
        // wait from the corrected time.
        clock.Now = clock.Now.AddDays(-2);
        var observed = owner.InspectManaged(Profile).Revision;
        Require((await owner.RunManagedAsync(Profile, null, default)).Single() is { Outcome: LocalOutcome.NeedsDecision, Reason: "clock" } &&
            calls.Count == 5 * per);
        Require((await owner.CaptureManagedAsync(Profile, PlanId, 1, clockDecision: observed)).Reason == "budget" && calls.Count == 6 * per);
        var corrected = owner.InspectManaged(Profile).Plans.Single();
        Require(corrected.Hold == new BudgetHold(clock.Now.AddHours(24), size / 2, 6) && !AutomaticBackups.ClockAnomaly(corrected, clock.Now));
        clock.Now = clock.Now.AddMinutes(15);
        Require((await owner.RunManagedAsync(Profile, null, default)).Single().Reason == "budget" && calls.Count == 6 * per);
    }

    // What ends the wait early: a plan change; and what it never blocks: another plan, cancellations.
    [SupportedOSPlatform("windows")]
    private static async Task HoldEscapes(string root, long size)
    {
        var (owner, path, clock, calls) = Held(root, Policy with { Count = 50, Bytes = size / 2 });
        var other = Policy with { Id = Guid.NewGuid(), Count = 50 };
        owner.ConfigureManaged(Profile, owner.InspectManaged(Profile).Revision, other);
        var first = await owner.RunManagedAsync(Profile, null, default);
        Require(first.Single(r => r.Plan == PlanId).Reason == "budget" && first.Single(r => r.Plan == other.Id).Outcome == LocalOutcome.Verified);
        int after = calls.Count;
        clock.Now = clock.Now.AddMinutes(15);
        Require((await owner.RunManagedAsync(Profile, null, default)).Single() is { Reason: "budget" } r1 && r1.Plan == PlanId && calls.Count == after);
        // The other plan keeps its own schedule while this one waits.
        clock.Now = clock.Now.AddMinutes(45);
        var hour = await owner.RunManagedAsync(Profile, null, default);
        Require(hour.Single(r => r.Plan == other.Id).Outcome == LocalOutcome.Verified &&
            owner.InspectManaged(Profile).Backups.Count(b => b.Plan == other.Id) == 2);
        // A plan change is a relevant change: the wait is gone and the next tick captures.
        clock.Now = clock.Now.AddMinutes(15);
        var state = owner.InspectManaged(Profile);
        Require(state.Plans.Single(p => p.Policy.Id == PlanId).Hold != null);
        owner.ConfigureManaged(Profile, state.Revision, Policy with { Revision = 2, Count = 50, Bytes = 3 * size });
        Require(owner.InspectManaged(Profile).Plans.Single(p => p.Policy.Id == PlanId).Hold == null);
        var changed = await owner.RunManagedAsync(Profile, null, default);
        Require(changed.Single(r => r.Plan == PlanId).Outcome == LocalOutcome.Verified &&
            owner.InspectManaged(Profile).Plans.Single(p => p.Policy.Id == PlanId).Hold == null);

        // Repeated cancellations: no failure, no retry back-off, no wait.
        var (c, cpath, _, ccalls) = Held(root, Policy with { Count = 50 });
        for (int i = 0; i < 3; i++)
        {
            using var cancel = new CancellationTokenSource();
            c.Checkpoint = p => { if (p == ManagedPoint.StagingRecorded) cancel.Cancel(); };
            Require((await c.RunManagedAsync(Profile, PlanId, cancel.Token)).Single().Outcome == LocalOutcome.Cancelled);
            c.Checkpoint = null;
            Require(c.InspectManaged(Profile).Plans.Single() is { Failures: 0, Retry: null, NeedsDecision: false, Hold: null,
                Interrupted.Reason: "cancelled" });
        }
        Require((await c.RunManagedAsync(Profile, PlanId, default)).Single().Outcome == LocalOutcome.Verified &&
            Directory.GetFiles(cpath, "*.rhbackup").Length == 1 && ccalls.Count > 0);
    }

    // Real failures after a wait keep their own 15/30/60 back-off and stop after four; the wait does not alter them.
    [SupportedOSPlatform("windows")]
    private static async Task HoldFailures(string root, long size)
    {
        var (owner, _, clock, calls) = Held(root, Policy with { Count = 50, Bytes = size / 2 });
        Require((await owner.RunManagedAsync(Profile, null, default)).Single().Reason == "budget");
        var hold = owner.InspectManaged(Profile).Plans.Single().Hold!;
        calls.Broken = true;
        clock.Now = hold.Until;
        for (int failures = 1; failures <= 4; failures++)
        {
            Require((await owner.RunManagedAsync(Profile, null, default)).Single().Outcome == LocalOutcome.Failed);
            var plan = owner.InspectManaged(Profile).Plans.Single();
            Require(plan.Failures == failures && plan.Retry == AutomaticBackups.RetryAt(clock.Now, failures) &&
                plan.NeedsDecision == (failures == 4) && plan.Hold == hold);
            if (plan.Retry is { } retry) clock.Now = retry;
        }
        int seen = calls.Count;
        clock.Now = clock.Now.AddHours(2);
        Require((await owner.RunManagedAsync(Profile, null, default)).Count == 0 && calls.Count == seen);
    }

    // Zero room is refused before any write and is not sticky; one byte of room is a real write that hits the ceiling.
    [SupportedOSPlatform("windows")]
    private static async Task HoldLimits(string root, long size)
    {
        var (owner, path, clock, calls) = Held(root, Policy with { Count = 50, Bytes = 3 * size });
        Require((await owner.RunManagedAsync(Profile, null, default)).Single().Outcome == LocalOutcome.Verified);
        long item = owner.InspectManaged(Profile).Backups.Single().Size;
        owner.ConfigureManaged(Profile, owner.InspectManaged(Profile).Revision, Policy with { Revision = 2, Count = 50, Bytes = item });
        string index = Path.Combine(path, "automatic-state.json");
        byte[] before = File.ReadAllBytes(index);
        int seen = calls.Count;
        foreach (var runNow in new Guid?[] { PlanId, null })
        {
            clock.Now = clock.Now.AddHours(1);
            Require((await owner.RunManagedAsync(Profile, runNow, default)).Single() is { Outcome: LocalOutcome.NeedsDecision, Reason: "budget" } &&
                calls.Count == seen && File.ReadAllBytes(index).SequenceEqual(before));
        }
        owner.ConfigureManaged(Profile, owner.InspectManaged(Profile).Revision, Policy with { Revision = 3, Count = 50, Bytes = item + 1 });
        Require((await owner.RunManagedAsync(Profile, null, default)).Single().Reason == "budget" && calls.Count > seen);
        var plan = owner.InspectManaged(Profile).Plans.Single();
        Require(plan.Hold == new BudgetHold(clock.Now.AddMinutes(60), 1, 1) && plan is { Failures: 0, Retry: null } &&
            Directory.GetFiles(path, "*.rhbackup").Length == 1 && Directory.GetFiles(path, ".radimhub-v2-*.archive").Length == 0);
    }
}
