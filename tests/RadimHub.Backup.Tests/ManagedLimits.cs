using System.Runtime.Versioning;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using static RadimHub.Backup.AutomaticEvidence;

// R13-D: shared budgets and Count rollover, cancellation classification and clock anomalies on small real NTFS fixtures.
internal static partial class ManagedTests
{
    private sealed class Coverage(Func<ManagedArtifact, bool> covers) : IManagedCoverage
    {
        public bool Covers(ManagedArtifact item) => covers(item);
    }

    internal static async Task Limits(string root)
    {
        if (!OperatingSystem.IsWindows()) return;
        BudgetArithmetic();
        await Historical(root);
        await Reservations(root);
        await CountRollover(root);
        await Ceilings(root);
        await Cancellation(root);
        await ClockJumps(root);
        await PublicationClock(root);
        await BusyAndFootprint(root);
    }

    // R13-F: a second live run loses with Busy and leaves the evidence byte-identical; diagnostics only report.
    [SupportedOSPlatform("windows")]
    private static async Task BusyAndFootprint(string root)
    {
        var (owner, path, _) = Fresh(root, Policy with { Count = 50 });
        string index = Path.Combine(path, "automatic-state.json");
        IReadOnlyList<LocalRun>? loser = null;
        ManagedBatch? check = null;
        owner.Checkpoint = p =>
        {
            if (p != ManagedPoint.Reserved) return;
            var seen = File.ReadAllBytes(index);
            loser = Owner(path).RunManagedAsync(Profile, null, default).GetAwaiter().GetResult();
            check = Owner(path).CheckManagedAsync(Profile, PlanId, default).GetAwaiter().GetResult();
            Require(File.ReadAllBytes(index).SequenceEqual(seen));
        };
        Require((await owner.RunManagedAsync(Profile, null, default)).Single().Outcome == LocalOutcome.Verified);
        owner.Checkpoint = null;
        Require(loser!.Single().Outcome == LocalOutcome.Busy && check!.Local.Single().Outcome == LocalOutcome.Busy &&
            check.Retention == RetentionStatus.NotRequested && owner.InspectManaged(Profile).Backups.Length == 1);
        Guid stray = Guid.NewGuid();
        string strayPath = Path.Combine(path, $".radimhub-v2-{stray:N}.archive");
        File.WriteAllText(strayPath, "stray");
        var footprint = owner.DescribeManaged(Profile);
        var state = owner.InspectManaged(Profile);
        Require(footprint.RecordedBytes == state.Backups.Sum(b => b.Size) && footprint.ReservedBytes == 0 &&
            footprint.Room == TotalBudget - footprint.RecordedBytes && footprint.SidecarFiles > 0 &&
            footprint.UnreferencedStaging.Single() == stray && footprint.BlockedTransfers.Length == 0 && File.Exists(strayPath));
    }

    [SupportedOSPlatform("windows")]
    private static (AutomaticBackups Owner, string Path, Clock Clock) Fresh(string root, ManagedPlan policy)
    {
        var clock = new Clock();
        string path = Private(root);
        var owner = Owner(path, clock);
        owner.MigrateManaged(Profile, true);
        owner.ConfigureManaged(Profile, 1, policy);
        return (owner, path, clock);
    }

    private static void BudgetArithmetic()
    {
        long gib = Budgets.GiB;
        var a = Policy with { Bytes = 30 * gib, Count = 50 };
        var b = a with { Id = Guid.NewGuid() };
        ManagedArtifact Item(ManagedPlan plan, long size)
        {
            Guid operation = Guid.NewGuid(), id = Guid.NewGuid();
            var receipt = new V2Receipt(1, operation, id, ManagedArtifact.NameOf(operation), new(1, (ulong)Random.Shared.NextInt64(10, long.MaxValue)),
                size, Hash(id.ToByteArray()), true);
            return new(id, 2, size, receipt.Sha256, receipt.Identity, false, plan.Id, plan.Scope, DateTimeOffset.UnixEpoch, receipt,
                [new("Fixture", 1, BackupComponentStatus.Supported)], [], null);
        }
        // Two plans of 30 GiB each are accepted as ceilings; together they still never exceed the shared 32 GiB.
        var state = new ManagedIndex(2, Profile, new(1, 1), new(1, 2), Guid.NewGuid(), 1, null,
            [Item(a, 10 * gib), Item(a, 10 * gib), Item(b, 10 * gib)],
            [new(a, null, null, null, 0, false), new(b, null, null, null, 0, false)], null, null);
        Require(AutomaticBackups.CaptureLimit(state, a) == 2 * gib && AutomaticBackups.CaptureLimit(state, b) == 2 * gib);
        var open = new UnresolvedOperation(UnresolvedOperation.Capture, Guid.NewGuid(), a.Id, 1, a.Scope, DateTimeOffset.UnixEpoch,
            "unproven-publication", gib, null, true);
        state = state.WithOpen([open]);
        Require(AutomaticBackups.CaptureLimit(state, a) == gib && AutomaticBackups.CaptureLimit(state, b) == gib);
        state = state with { Backups = [.. state.Backups, Item(b, gib)] };
        Require(AutomaticBackups.CaptureLimit(state, a) == 0 && AutomaticBackups.CaptureLimit(state, b) == 0);
        var exact = state.Backups.Last() with { Pinned = true };
        var pinned = state with { Backups = [.. state.Backups.SkipLast(1), exact with { Size = exact.Size - 1 }] };
        Require(AutomaticBackups.CaptureLimit(pinned, a) == 1);
        try
        {
            AutomaticBackups.CaptureLimit(state with { Backups = [exact, exact with { Size = long.MaxValue }] }, a);
            throw new Exception("overflow");
        }
        catch (OverflowException) { }
        var small = a with { Id = Guid.NewGuid(), Bytes = 3 * gib };
        state = new ManagedIndex(2, Profile, new(1, 1), new(1, 2), Guid.NewGuid(), 1, null, [Item(small, 2 * gib)],
            [new(small, null, null, null, 0, false)], null, null);
        Require(AutomaticBackups.CaptureLimit(state, small) == gib);
        // The writer ceiling is exact: the last permitted byte passes, one more fails as a limit.
        using var memory = new MemoryStream();
        using var bounded = new BoundedArchive(memory, 10);
        bounded.Write(new byte[10]);
        try { bounded.Write(new byte[1]); throw new Exception("Ceiling exceeded"); }
        catch (BackupReadException error) when (error.Issue == BackupReadIssue.Limit) { }
        var now = DateTimeOffset.UnixEpoch.AddYears(60);
        var progress = new PlanProgress(a, now, now, null, 0, false);
        Require(!AutomaticBackups.ClockAnomaly(progress, now.AddMinutes(-5)) && AutomaticBackups.ClockAnomaly(progress, now.AddMinutes(-6)) &&
            !AutomaticBackups.ClockAnomaly(progress with { Failures = 3, Retry = now.AddMinutes(65) }, now) &&
            AutomaticBackups.ClockAnomaly(progress with { Failures = 3, Retry = now.AddMinutes(66) }, now));
    }

    [SupportedOSPlatform("windows")]
    private static async Task CountRollover(string root)
    {
        var (owner, path, clock) = Fresh(root, Policy with { Count = 2 });
        var outcomes = new List<LocalRun>();
        for (int i = 0; i < 6; i++)
        {
            long before = owner.InspectManaged(Profile).Revision;
            var run = (await owner.RunManagedAsync(Profile, null, default)).Single();
            outcomes.Add(run);
            if (run.Outcome == LocalOutcome.NeedsDecision) Require(owner.InspectManaged(Profile).Revision == before);
            clock.Now = clock.Now.AddHours(1);
        }
        Require(outcomes.Take(2).All(r => r.Outcome == LocalOutcome.Verified) &&
            outcomes.Skip(2).All(r => r is { Outcome: LocalOutcome.NeedsDecision, Reason: "count-limit" }) &&
            owner.InspectManaged(Profile).Backups.Length == 2);
        // Coverage that proves nothing is no proof; proven coverage allows exactly one transitional item.
        Require((await owner.RunManagedAsync(Profile, PlanId, default, new Coverage(_ => false))).Single().Reason == "count-limit");
        Require((await owner.RunManagedAsync(Profile, PlanId, default, new Coverage(_ => true))).Single().Outcome == LocalOutcome.Verified);
        Require((await owner.RunManagedAsync(Profile, PlanId, default, new Coverage(_ => true))).Single().Reason == "count-limit");
        var state = owner.InspectManaged(Profile);
        Require(state.Backups.Length == 3 && Directory.GetFiles(path, "*.rhbackup").Length == 3);
        // A pinned item leaves the unpinned count; it is never what makes room.
        state = owner.PinManaged(Profile, state.Revision, state.Backups[0].Id, true);
        Require((await owner.RunManagedAsync(Profile, PlanId, default)).Single().Reason == "count-limit");
        Require((await owner.RunManagedAsync(Profile, PlanId, default, new Coverage(b => b.Id == state.Backups[0].Id)))
            .Single().Reason == "count-limit");
    }

    [SupportedOSPlatform("windows")]
    private static async Task Ceilings(string root)
    {
        var (probe, _, _) = Fresh(root, Policy with { Count = 50 });
        long size = (await probe.RunManagedAsync(Profile, null, default)).Single().Artifact!.Size;
        var (owner, path, clock) = Fresh(root, Policy with { Count = 50, Bytes = size / 2 });
        for (int i = 0; i < 5; i++)
        {
            Require((await owner.RunManagedAsync(Profile, PlanId, default)).Single() is { Outcome: LocalOutcome.NeedsDecision, Reason: "budget" });
            var plan = owner.InspectManaged(Profile).Plans.Single();
            Require(plan is { Failures: 0, Retry: null, NeedsDecision: false, Interrupted.Reason: "budget" } &&
                Directory.GetFiles(path, ".radimhub-v2-*.archive").Length == 0 && Directory.GetFiles(path, "*.rhbackup").Length == 0);
            clock.Now = clock.Now.AddHours(1);
        }
        owner.ConfigureManaged(Profile, owner.InspectManaged(Profile).Revision, Policy with { Revision = 2, Count = 50, Bytes = size + size / 2 });
        Require((await owner.RunManagedAsync(Profile, PlanId, default)).Single().Outcome == LocalOutcome.Verified);
        var item = owner.InspectManaged(Profile).Backups.Single();
        // The next capture has less room than one archive: it stops at the ceiling instead of growing past it.
        var next = (await owner.RunManagedAsync(Profile, PlanId, default)).Single();
        if (next.Reason != "budget") throw new Exception($"ceiling run: {next}");
        Require(next.Reason == "budget" &&
            Hash(Encode(owner.InspectManaged(Profile).Backups.Single())) == Hash(Encode(item)));
        owner.Available = _ => 0;
        Require((await owner.RunManagedAsync(Profile, PlanId, default)).Single().Outcome == LocalOutcome.NeedsDecision);
    }

    [SupportedOSPlatform("windows")]
    private static async Task Cancellation(string root)
    {
        foreach (var point in new[] { ManagedPoint.StagingRecorded, ManagedPoint.PublicationReady, ManagedPoint.PublicationRenamed })
        {
            var (owner, path, _) = Fresh(root, Policy with { Count = 50 });
            using var cancel = new CancellationTokenSource();
            owner.Checkpoint = p => { if (p == point) cancel.Cancel(); };
            var run = (await owner.RunManagedAsync(Profile, PlanId, cancel.Token)).Single();
            owner.Checkpoint = null;
            var state = owner.InspectManaged(Profile);
            var plan = state.Plans.Single();
            Require(state.Capture == null && state.Unresolved == null && plan.Failures == 0 && plan.Retry == null &&
                Directory.GetFiles(path, ".radimhub-v2-*.archive").Length == 0);
            if (point == ManagedPoint.PublicationRenamed)
                Require(run.Outcome == LocalOutcome.Verified && state.Backups.Length == 1);
            else
            {
                Require(run.Outcome == LocalOutcome.Cancelled && plan.Interrupted?.Reason == "cancelled" && state.Backups.Length == 0 &&
                    Directory.GetFiles(path, "*.rhbackup").Length == 0 &&
                    Directory.GetFiles(path, ".radimhub-v2-*.closed").Length == (point == ManagedPoint.PublicationReady ? 1 : 0));
                // No back-off after a cancellation: the next explicit run captures at once.
                Require((await owner.RunManagedAsync(Profile, PlanId, default)).Single().Outcome == LocalOutcome.Verified);
            }
        }
    }

    [SupportedOSPlatform("windows")]
    private static async Task ClockJumps(string root)
    {
        var (owner, path, clock) = Fresh(root, Policy with { Count = 50 });
        Require((await owner.RunManagedAsync(Profile, null, default)).Single().Outcome == LocalOutcome.Verified);
        var recorded = owner.InspectManaged(Profile);
        var start = clock.Now;
        clock.Now = start.AddMinutes(-3);
        Require((await owner.RunManagedAsync(Profile, PlanId, default)).Count == 0);
        clock.Now = start.AddDays(-365);
        foreach (var runNow in new Guid?[] { null, PlanId })
            Require((await owner.RunManagedAsync(Profile, runNow, default)).Single() is { Outcome: LocalOutcome.NeedsDecision, Reason: "clock" });
        Require((await owner.CaptureManagedAsync(Profile, PlanId, 1, runNow: true)).Reason == "clock");
        var batch = await owner.CheckManagedAsync(Profile, null, default);
        Require(batch.BlockedPlans.Single() == PlanId && Pack(owner.InspectManaged(Profile)).SequenceEqual(Pack(recorded)));
        Reject(() => owner.CaptureManagedAsync(Profile, PlanId, 1, clockDecision: recorded.Revision - 1).GetAwaiter().GetResult());
        var approved = await owner.CaptureManagedAsync(Profile, PlanId, 1, clockDecision: recorded.Revision);
        var after = owner.InspectManaged(Profile);
        Require(approved.Outcome == LocalOutcome.Verified && after.LastSuccessUtc == recorded.LastSuccessUtc &&
            Hash(Encode(after.Backups[0])) == Hash(Encode(recorded.Backups[0])) && after.Plans.Single().Verified == clock.Now);
        Reject(() => owner.CaptureManagedAsync(Profile, PlanId, 1, clockDecision: after.Revision).GetAwaiter().GetResult());
        clock.Now = start.AddDays(365);
        Require((await owner.RunManagedAsync(Profile, null, default)).Single().Outcome == LocalOutcome.Verified &&
            Directory.GetFiles(path, "*.rhbackup").Length == 3);
    }
}
