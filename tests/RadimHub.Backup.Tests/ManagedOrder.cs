using System.Runtime.Versioning;
using System.Text;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using static RadimHub.Backup.AutomaticEvidence;

// HOTFIX-Q04 (SPB-Q04-F02): retention age is the reservation order, never a wall-clock time.
internal static partial class ManagedTests
{
    private sealed class OrderGate : IDisposable { public void Dispose() { } }

    // Pure plan and evidence rules over fixtures (no files).
    private static void Order(ManagedIndex empty, Func<int, long, ManagedArtifact> make, DateTimeOffset time)
    {
        var policy = empty.Plans.Single().Policy;
        var all = new Func<ManagedArtifact[], HashSet<Guid>>(items => items.Select(b => b.Id).ToHashSet());
        RetentionProposal Plan(ManagedIndex state) => ManagedRetention.Plan(state, all(state.Backups));
        // Reservation order beats time in both directions: the newest by time is the oldest by order and goes first.
        var a = make(0, Budgets.GiB / 4) with { PublishedUtc = time.AddDays(365) };
        var b = make(1, Budgets.GiB / 4) with { PublishedUtc = time };
        var c = make(2, Budgets.GiB / 4) with { PublishedUtc = time.AddDays(-365) };
        var p = Plan(empty with { Backups = [c, b, a] });
        Require(p.Rows.Single(r => r.Remove).Artifact.Id == a.Id && p.Rows.Single(r => r.Reason == "last").Artifact.Id == c.Id);
        // Identical times decide nothing either.
        var same = new[] { a, b, c }.Select(x => x with { PublishedUtc = time }).ToArray();
        Require(Plan(empty with { Backups = same }).Rows.Single(r => r.Remove).Artifact.Id == a.Id);
        Require(ManagedRetention.Keep(empty with { Backups = same }, policy)!.Id == c.Id);
        // An incomplete newer item is not the replacement and the complete one before it is kept, not removed.
        var incomplete = c with { Warnings = [new("Fixture", "unknown.code")] };
        var withIncomplete = Plan(empty with { Backups = [a, b, incomplete] });
        Require(withIncomplete.Rows.Single(r => r.Artifact.Id == b.Id).Reason == "last" &&
            withIncomplete.Rows.Single(r => r.Artifact.Id == incomplete.Id).Reason == "incomplete");
        // A replacement without its own proof removes nothing, even if an older item is qualified.
        var unproven = ManagedRetention.Plan(empty with { Backups = [a, b, c] }, new HashSet<Guid> { a.Id, b.Id });
        Require(unproven.Rows.All(r => !r.Remove) && unproven.Status == RetentionStatus.Blocked);
        // Items reserved before numbering: protected and visible, never the replacement, never a Count rollover source.
        var oldA = a with { Sequence = null };
        var oldB = b with { Sequence = null };
        var legacy = Plan(empty with { Backups = [oldA, oldB, c] });
        Require(legacy.Rows.Where(r => r.Artifact.Sequence == null).All(r => r.Reason == "unordered" && !r.Remove) &&
            legacy.Status == RetentionStatus.Blocked && legacy.Rows.Single(r => r.Artifact.Id == c.Id).Reason == "last");
        var onlyOld = Plan(empty with { Backups = [oldA, oldB, c with { Sequence = null }] });
        Require(onlyOld.Rows.All(r => r.Reason == "unordered" && !r.Remove) && onlyOld.Status == RetentionStatus.Blocked &&
            ManagedRetention.Keep(empty with { Backups = [oldA, oldB] }, policy) == null);
        var countState = empty with { Backups = [oldA, oldB] };
        var cover = new Coverage(_ => true);
        Require(!AutomaticBackups.CountAllows(countState, countState.Plans.Single(), cover) &&
            AutomaticBackups.CountAllows(countState with { Backups = [oldA, b] }, countState.Plans.Single(), cover));
        // Cross-plan total: the globally oldest numbered candidate goes first, whatever its time.
        var second = policy with { Id = Guid.NewGuid(), Bytes = 30 * Budgets.GiB, Count = 10 };
        var big = Enumerable.Range(0, 4).Select(i => make(i, 9 * Budgets.GiB)).ToArray();
        var cross = empty with
        {
            Plans = [empty.Plans[0] with { Policy = policy with { Bytes = 30 * Budgets.GiB, Count = 10 } },
                empty.Plans[0] with { Policy = second }],
            Backups = [big[0] with { Plan = second.Id, PublishedUtc = time.AddDays(9) }, big[1], big[2], big[3] with { Plan = second.Id }]
        };
        Require(ManagedRetention.Plan(cross, all(cross.Backups)).Rows.Single(r => r.Remove) is { Reason: "total" } total &&
            total.Artifact.Id == big[0].Id);

        // Evidence: numbers are positive, unique, bounded by LastSequence and carried only where they belong.
        Require(Unpack(Pack(empty with { Backups = [a, b, c] })).Backups.Select(x => x.Sequence).SequenceEqual(new long?[] { 1, 2, 3 }));
        Reject(() => Pack(empty with { Backups = [a, b with { Sequence = 1 }] }));
        Reject(() => Pack(empty with { Backups = [a with { Sequence = 0 }] }));
        Reject(() => Pack(empty with { Backups = [a with { Sequence = -1 }] }));
        Reject(() => Pack(empty with { Backups = [a with { Sequence = 4097 }] }));
        Reject(() => Pack(empty with { Backups = [a], LastSequence = null }));
        Reject(() => Pack(empty with { LastSequence = 0 }));
        Require(Unpack(Pack(empty with { Backups = [a with { Sequence = long.MaxValue }], LastSequence = long.MaxValue })).LastSequence == long.MaxValue);
        var v1 = new ManagedArtifact(Guid.NewGuid(), 1, 10, Hash([1]), new(1, 77), false, null, null, null, null, [], [], null);
        Require(Unpack(Pack(empty with { Backups = [v1] })).Backups.Single().Sequence == null);
        Reject(() => Pack(empty with { Backups = [v1 with { Sequence = 9 }] }));
        var started = time;
        var progressed = empty.Plans[0] with { Attempt = started };
        var reserved = new ReservedCapture(Guid.NewGuid(), policy.Id, policy.Revision, policy.Scope, started, null, 7);
        var withCapture = empty with { Plans = [progressed], Capture = reserved, LastSequence = 7 };
        Require(Unpack(Pack(withCapture)).Capture!.Sequence == 7);
        Reject(() => Pack(withCapture with { LastSequence = 8 }));
        Reject(() => Pack(withCapture with { Capture = reserved with { Sequence = null } }));
        Require(Unpack(Pack(withCapture with { Capture = reserved with { Sequence = null }, LastSequence = null })).Capture!.Sequence == null);
        Reject(() => Pack(withCapture with { Backups = [a with { Sequence = 7 }] }));
        var isolated = new UnresolvedOperation(UnresolvedOperation.Capture, Guid.NewGuid(), policy.Id, 1, policy.Scope, time,
            "unproven-publication", 1, null, false, 3);
        Require(Unpack(Pack(empty with { Unresolved = [isolated] })).Open.Single().Sequence == 3);
        Reject(() => Pack(empty with { Backups = [a, b, c], Unresolved = [isolated] }));
        var removal = new UnresolvedOperation(UnresolvedOperation.Removal, Guid.NewGuid(), policy.Id, 1, policy.Scope, time,
            "unproven-count", 0, a.Id, false);
        Require(Unpack(Pack(empty with { Backups = [a], Unresolved = [removal] })).Open.Single().Sequence == null);
        Reject(() => Pack(empty with { Backups = [a], Unresolved = [removal with { Sequence = 2 }] }));
        // Documents written before HOTFIX-Q04 keep their canonical digest; an unknown member is rejected, not ignored.
        var before = empty with { LastSequence = null };
        Require(!Encoding.UTF8.GetString(Pack(before with { Backups = [oldA] })).Contains("equence", StringComparison.Ordinal));
        string json = Encoding.UTF8.GetString(Encode(before));
        Reject(() => Decode<ManagedIndex>(Encoding.UTF8.GetBytes(json.Insert(json.Length - 1, ",\"futureOrder\":1"))));
    }

    [SupportedOSPlatform("windows")]
    private static AutomaticBackups OrderedOwner(string path, Clock clock, Func<object> value) =>
        new(new BackupEngine(new([BackupAdapter.Create("Fixture", 1, _ => ValueTask.FromResult(value()))]), clock, () => new OrderGate()), path);

    internal static async Task ReservationOrder(string root)
    {
        if (!OperatingSystem.IsWindows()) return;
        await ClockOrder(root);
        await LateReconcile(root);
        await UnnumberedEvidence(root);
    }

    // The SPB-Q04-F02 scenario on real files: approved clock anomalies never make a new capture look older.
    [SupportedOSPlatform("windows")]
    private static async Task ClockOrder(string root)
    {
        var clock = new Clock();
        int n = 0;
        string path = Private(root);
        var owner = OrderedOwner(path, clock, () => new { value = "capture-" + ++n });
        var all = new Coverage(_ => true);
        owner.MigrateManaged(Profile, true);
        owner.ConfigureManaged(Profile, 1, Policy with { Count = 2, Hours = 1 });
        var t0 = clock.Now;
        var created = new List<ManagedArtifact> { (await owner.RunManagedAsync(Profile, null, default)).Single().Artifact! };
        clock.Now = t0.AddHours(1);
        created.Add((await owner.RunManagedAsync(Profile, null, default, all)).Single().Artifact!);

        void Check(string step)
        {
            var state = owner.InspectManaged(Profile);
            var expected = created.TakeLast(2).Select(x => x.Id).ToHashSet();
            var files = Directory.GetFiles(path, "*.rhbackup").Select(Path.GetFileName).Order().ToArray();
            bool ok = state.Backups.Select(b => b.Id).ToHashSet().SetEquals(expected) &&
                files.SequenceEqual(state.Backups.Select(b => b.Name).Order()) &&
                state.Backups.All(b => Hash(File.ReadAllBytes(Path.Combine(path, b.Name))) == b.Sha256) &&
                created.SkipLast(2).All(x => !File.Exists(Path.Combine(path, x.Name))) &&
                state.Backups.Select(b => b.Sequence).SequenceEqual(created.TakeLast(2).Select(x => x.Sequence)) &&
                state.LastSequence == created.Count;
            if (!ok) throw new Exception($"{step}: kept [{string.Join(",", state.Backups.Select(b => b.Sequence))}], files {files.Length}");
        }

        async Task Approve(DateTimeOffset at, string step)
        {
            clock.Now = at;
            Require((await owner.RunManagedAsync(Profile, null, default, all)).Single() is { Outcome: LocalOutcome.NeedsDecision, Reason: "clock" });
            var run = await owner.CaptureManagedAsync(Profile, PlanId, 1, default, false, all, owner.InspectManaged(Profile).Revision);
            Require(run.Outcome == LocalOutcome.Verified);
            created.Add(run.Artifact!);
            Require(await owner.RetainManagedAsync(Profile, owner.InspectManaged(Profile).Revision, all) == RetentionStatus.Satisfied);
            Check(step);
        }

        async Task Cycles(int count, string step)
        {
            for (int i = 0; i < count; i++)
            {
                clock.Now = clock.Now.AddHours(1);
                var batch = await owner.CheckManagedAsync(Profile, null, default, all);
                Require(batch.Local.Single().Outcome == LocalOutcome.Verified && batch.Retention == RetentionStatus.Satisfied);
                created.Add(batch.Local.Single().Artifact!);
                Check($"{step} cycle {i + 1}");
            }
        }

        await Approve(t0.AddHours(1).AddDays(-365), "approved -365 d");
        await Cycles(3, "after -365 d");
        await Approve(clock.Now.AddDays(-30), "second return -30 d");
        await Cycles(2, "after -30 d");
        // A restart (fresh owner over the same files) changes nothing about the order.
        owner = OrderedOwner(path, clock, () => new { value = "capture-" + ++n });
        clock.Now = clock.Now.AddDays(365);
        await Cycles(2, "+365 d after restart");
        Require(created.Select(x => x.Sequence).SequenceEqual(Enumerable.Range(1, created.Count).Select(i => (long?)i)));
    }

    // A late Reconcile of an older isolated capture keeps its original number and never displaces a newer capture.
    [SupportedOSPlatform("windows")]
    private static async Task LateReconcile(string root)
    {
        var clock = new Clock();
        string path = Private(root);
        var owner = OrderedOwner(path, clock, () => new { value = "late" });
        var all = new Coverage(_ => true);
        owner.MigrateManaged(Profile, true);
        // RUBY-BFX-01: Reconcile no longer accepts beyond Count, so the plan has room for both; a third capture fills it.
        owner.ConfigureManaged(Profile, 1, Policy with { Count = 2 });
        owner.Checkpoint = p => { if (p == ManagedPoint.PublicationRenamed) throw new IOException("synthetic stop after rename"); };
        Require((await owner.RunManagedAsync(Profile, null, default)).Single().Outcome == LocalOutcome.Uncertain);
        owner.Checkpoint = null;
        string older = Directory.GetFiles(path, "*.rhbackup").Single();
        using (new FileStream(older, FileMode.Open, FileAccess.Read, FileShare.None))
            Require((await owner.RunManagedAsync(Profile, null, default)).First().Outcome == LocalOutcome.NeedsDecision);
        var open = owner.InspectManaged(Profile).Open.Single();
        Require(open.Sequence == 1 && owner.InspectManaged(Profile).LastSequence == 1);
        await owner.DecideManagedAsync(Profile, owner.InspectManaged(Profile).Revision, open.Operation, AutomaticBackups.ManagedDecision.Retain);
        clock.Now = clock.Now.AddHours(2);
        var newer = (await owner.RunManagedAsync(Profile, null, default)).Single().Artifact!;
        Require(newer.Sequence == 2);
        clock.Now = clock.Now.AddHours(5);
        var late = await owner.DecideManagedAsync(Profile, owner.InspectManaged(Profile).Revision, open.Operation,
            AutomaticBackups.ManagedDecision.Reconcile);
        var state = owner.InspectManaged(Profile);
        var reconciled = state.Backups.Single(b => b.Receipt!.Operation == open.Operation);
        // Recorded later by the clock, still the older operation by order.
        Require(late.Outcome == LocalOutcome.Verified && reconciled.Sequence == 1 && state.LastSequence == 2 &&
            reconciled.PublishedUtc > newer.PublishedUtc && state.Open.Length == 0 && state.Backups.Length == 2);
        // A third capture replaces within Count: retention removes the lowest number, the late-recorded older operation.
        clock.Now = clock.Now.AddHours(2);
        var third = (await owner.RunManagedAsync(Profile, null, default, all)).Single().Artifact!;
        Require(third.Sequence == 3);
        Require(await owner.RetainManagedAsync(Profile, owner.InspectManaged(Profile).Revision, all) == RetentionStatus.Satisfied);
        var kept = owner.InspectManaged(Profile).Backups;
        Require(kept.Select(b => b.Id).Order().SequenceEqual(new[] { newer.Id, third.Id }.Order()) &&
            File.Exists(Path.Combine(path, newer.Name)) && !File.Exists(older));
        // Recovering twice or reconciling again adds neither an item nor a number.
        Require((await owner.RecoverCaptureAsync(Profile)).Outcome == LocalOutcome.Skipped && owner.InspectManaged(Profile).LastSequence == 3);
        Reject(() => owner.DecideManagedAsync(Profile, owner.InspectManaged(Profile).Revision, open.Operation,
            AutomaticBackups.ManagedDecision.Reconcile).GetAwaiter().GetResult());
    }

    // Evidence written before numbering: kept, visible and never removed automatically; overflow refuses capture.
    [SupportedOSPlatform("windows")]
    private static async Task UnnumberedEvidence(string root)
    {
        var clock = new Clock();
        string path = Private(root);
        var owner = OrderedOwner(path, clock, () => new { value = "old" });
        var all = new Coverage(_ => true);
        owner.MigrateManaged(Profile, true);
        owner.ConfigureManaged(Profile, 1, Policy with { Count = 2, Hours = 1 });
        for (int i = 0; i < 2; i++)
        {
            Require((await owner.RunManagedAsync(Profile, null, default)).Single().Outcome == LocalOutcome.Verified);
            clock.Now = clock.Now.AddHours(1);
        }
        string index = Path.Combine(path, "automatic-state.json");
        // Rewrite the same index file in place as a pre-HOTFIX document: identical items, no numbers anywhere.
        var numbered = owner.InspectManaged(Profile);
        var old = numbered with { Backups = numbered.Backups.Select(b => b with { Sequence = null }).ToArray(), LastSequence = null };
        File.WriteAllBytes(index, Pack(old));
        Require(!Encoding.UTF8.GetString(File.ReadAllBytes(index)).Contains("equence", StringComparison.Ordinal));
        var check = await owner.CheckManagedAsync(Profile, null, default, all);
        Require(check.Local.Single() is { Outcome: LocalOutcome.NeedsDecision, Reason: "count-limit" } &&
            Directory.GetFiles(path, "*.rhbackup").Length == 2 && owner.InspectManaged(Profile).LastSequence == null);
        var proposal = ManagedRetention.Plan(owner.InspectManaged(Profile), owner.InspectManaged(Profile).Backups.Select(b => b.Id).ToHashSet());
        Require(proposal.Rows.All(r => r.Reason == "unordered" && !r.Remove));
        // A larger Count lets numbering begin. Numbered items rotate among themselves (the newest is kept, the older numbered
        // one goes); the unnumbered items stay protected and keep counting against Count.
        owner.ConfigureManaged(Profile, owner.InspectManaged(Profile).Revision, Policy with { Revision = 2, Count = 3, Hours = 1 });
        clock.Now = clock.Now.AddHours(1);
        var first = (await owner.CheckManagedAsync(Profile, null, default, all)).Local.Single();
        Require(first.Outcome == LocalOutcome.Verified && first.Artifact!.Sequence == 1);
        clock.Now = clock.Now.AddHours(1);
        var rolled = await owner.CheckManagedAsync(Profile, null, default, all);
        var after = owner.InspectManaged(Profile);
        Require(rolled.Local.Single().Outcome == LocalOutcome.Verified && rolled.Retention == RetentionStatus.Satisfied &&
            after.Backups.Count(b => b.Sequence == null) == 2 && after.Backups.Single(b => b.Sequence != null).Sequence == 2 &&
            !File.Exists(Path.Combine(path, first.Artifact!.Name)) && Directory.GetFiles(path, "*.rhbackup").Length == 3);
        // The number space is bounded: at its end a capture is refused before any reservation or write.
        var full = after with { LastSequence = long.MaxValue };
        File.WriteAllBytes(index, Pack(full));
        owner.ConfigureManaged(Profile, full.Revision, Policy with { Revision = 3, Count = 50, Hours = 1 });
        var files = Directory.GetFiles(path).Order().ToArray();
        var refused = await owner.RunManagedAsync(Profile, PlanId, default);
        Require(refused.Single().Outcome == LocalOutcome.Uncertain && owner.InspectManaged(Profile).Capture == null &&
            owner.InspectManaged(Profile).LastSequence == long.MaxValue &&
            Directory.GetFiles(path).Where(f => !f.EndsWith("automatic-state.json")).Order()
                .SequenceEqual(files.Where(f => !f.EndsWith("automatic-state.json"))));
    }
}
