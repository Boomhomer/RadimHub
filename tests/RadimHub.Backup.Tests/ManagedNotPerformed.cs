using System.Diagnostics;
using System.Runtime.Versioning;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using static RadimHub.Backup.AutomaticEvidence;

// BFX7-F01: Reconcile closes an isolated capture only when its own durable evidence proves it was never published, and
// releases exactly that reservation. Real process termination of this suite's own child, small fixtures on private NTFS.
internal static partial class ManagedTests
{
    internal static async Task ReconcileNotPerformed(string root)
    {
        if (!OperatingSystem.IsWindows()) return;
        foreach (string scenario in new[] { "locked", "hardlink", "interrupted" }) await Closes(root, scenario);
        foreach (string scenario in new[] { "unstaged", "swapped", "final-name" }) await Keeps(root, scenario);
    }

    private static T AfterKill<T>(Func<T> action)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return action(); }
            catch (IOException) when (attempt < 40) { Thread.Sleep(50); }
        }
    }

    // Terminates this suite's own child process while it waits at the given publication point.
    [SupportedOSPlatform("windows")]
    private static async Task KillAt(string path, ManagedPoint point)
    {
        File.WriteAllText(Path.Combine(path, ".managed-test-" + Profile.ToString("N")), point.ToString());
        var start = new ProcessStartInfo(Environment.ProcessPath!) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(ManagedTests).Assembly.Location);
        foreach (string arg in new[] { path, "--managed-child", point.ToString(), "stop" }) start.ArgumentList.Add(arg);
        using var child = Process.Start(start)!;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            Require(await child.StandardOutput.ReadLineAsync(timeout.Token) == "stop");
            child.Kill();
            await child.WaitForExitAsync(timeout.Token);
        }
        finally { if (!child.HasExited) child.Kill(); }
    }

    // A crash after the staged record, an obstacle during recovery (isolation), a newer plan state, then the obstacle goes.
    [SupportedOSPlatform("windows")]
    private static async Task Closes(string root, string scenario)
    {
        // Without an intent the isolated operation keeps its whole bound, which is all the room of this plan.
        var (_, path, clock) = Fresh(root, Policy with { Count = 50, Bytes = Budgets.GiB / 2 });
        await KillAt(path, ManagedPoint.StagingRecorded);
        clock.Now = DateTimeOffset.UtcNow.AddMinutes(1); // the child used the real clock
        string index = Path.Combine(path, "automatic-state.json");
        string staging = Directory.GetFiles(path, ".radimhub-v2-*.archive").Single();
        string outside = Path.Combine(root, "outside-" + Guid.NewGuid().ToString("N"));
        FileStream? holder = scenario == "hardlink" ? null :
            AfterKill(() => new FileStream(staging, FileMode.Open, FileAccess.Read, FileShare.None));
        if (scenario == "hardlink") Require(AfterKill(() => CreateHardLink(outside, staging, IntPtr.Zero)));
        var owner = Owner(path, clock);
        try
        {
            Require((await owner.RecoverCaptureAsync(Profile)).Outcome == LocalOutcome.NeedsDecision);
            var state = owner.InspectManaged(Profile);
            var open = state.Open.Single();
            Require(state.Capture == null && open is { Kind: UnresolvedOperation.Capture, Intent: null, Sequence: 1, Acknowledged: false } &&
                open.Bound == Budgets.GiB / 2 && state.LastSequence == 1 && File.Exists(staging));
            // While the obstacle exists Reconcile proves nothing and changes nothing.
            byte[] held = File.ReadAllBytes(index);
            Require((await owner.DecideManagedAsync(Profile, state.Revision, open.Operation, AutomaticBackups.ManagedDecision.Reconcile))
                .Outcome == LocalOutcome.NeedsDecision && File.ReadAllBytes(index).SequenceEqual(held) && File.Exists(staging));
            // A newer plan state that the late decision must not touch: a reconfigured plan (the operation becomes
            // historical) and, after Retain, a later capture of that revision with the next number.
            if (scenario == "hardlink")
                owner.ConfigureManaged(Profile, state.Revision, Policy with { Revision = 2, Count = 50, Bytes = Budgets.GiB / 2 });
            else
            {
                await owner.DecideManagedAsync(Profile, state.Revision, open.Operation, AutomaticBackups.ManagedDecision.Retain);
                owner.ConfigureManaged(Profile, owner.InspectManaged(Profile).Revision, Policy with { Revision = 2, Count = 50, Bytes = Budgets.GiB });
                clock.Now = clock.Now.AddMinutes(5);
                Require((await owner.CaptureManagedAsync(Profile, PlanId, 2, runNow: true)) is { Outcome: LocalOutcome.Verified } newer &&
                    newer.Artifact!.Sequence == 2);
            }
        }
        finally { holder?.Dispose(); }
        if (scenario == "hardlink") File.Delete(outside);
        // An earlier Reconcile interrupted after removing its own staging and before saving leaves exactly this state.
        if (scenario == "interrupted") File.Delete(staging);
        var before = owner.InspectManaged(Profile);
        var operation = before.Open.Single().Operation;
        var plan = Hash(Encode(before.Plans.Single()));
        var items = Hash(Encode(before.Backups));
        long? last = before.LastSequence;
        var closed = await Owner(path, clock).DecideManagedAsync(Profile, before.Revision, operation, AutomaticBackups.ManagedDecision.Reconcile);
        var after = owner.InspectManaged(Profile);
        Require(closed is { Outcome: LocalOutcome.Failed, Reason: "not-performed" } && after.Open.Length == 0 && after.Capture == null &&
            !File.Exists(staging) && after.Revision == before.Revision + 1 && after.LastSequence == last &&
            Hash(Encode(after.Plans.Single())) == plan && Hash(Encode(after.Backups)) == items);
        // Idempotent: the same decision again, stale or current, is refused and changes nothing.
        byte[] settled = File.ReadAllBytes(index);
        Reject(() => owner.DecideManagedAsync(Profile, before.Revision, operation, AutomaticBackups.ManagedDecision.Reconcile).GetAwaiter().GetResult());
        Reject(() => owner.DecideManagedAsync(Profile, after.Revision, operation, AutomaticBackups.ManagedDecision.Reconcile).GetAwaiter().GetResult());
        Reject(() => owner.DecideManagedAsync(Profile, after.Revision, operation, AutomaticBackups.ManagedDecision.Retain).GetAwaiter().GetResult());
        Require(File.ReadAllBytes(index).SequenceEqual(settled));
        // The plan is free again and the consumed number is never reused.
        clock.Now = clock.Now.AddHours(2);
        var next = await Owner(path, clock).CaptureManagedAsync(Profile, PlanId, after.Plans.Single().Policy.Revision, runNow: true);
        Require(next.Outcome == LocalOutcome.Verified && next.Artifact!.Sequence == last + 1);
    }

    // Anything short of proof keeps the operation, its reservation and its files exactly as they are.
    [SupportedOSPlatform("windows")]
    private static async Task Keeps(string root, string scenario)
    {
        var (_, path, clock) = Fresh(root, Policy with { Count = 50 });
        await KillAt(path, scenario == "unstaged" ? ManagedPoint.StagingCreated : ManagedPoint.StagingRecorded);
        clock.Now = DateTimeOffset.UtcNow.AddMinutes(1);
        string index = Path.Combine(path, "automatic-state.json");
        string staging = Directory.GetFiles(path, ".radimhub-v2-*.archive").Single();
        var operation = Owner(path, clock).InspectManaged(Profile).Capture!.Operation;
        string final = Path.Combine(path, ManagedArtifact.NameOf(operation));
        if (scenario == "swapped")
        {
            AfterKill(() => { File.Delete(staging); return 0; });
            File.WriteAllText(staging, "foreign object under the same name");
        }
        var owner = Owner(path, clock);
        if (scenario == "final-name")
        {
            using (AfterKill(() => new FileStream(staging, FileMode.Open, FileAccess.Read, FileShare.None)))
                Require((await owner.RecoverCaptureAsync(Profile)).Outcome == LocalOutcome.NeedsDecision);
            File.WriteAllText(final, "foreign object at the final name");
        }
        else Require((await owner.RecoverCaptureAsync(Profile)).Outcome == LocalOutcome.NeedsDecision);
        var state = owner.InspectManaged(Profile);
        Require(state.Open.Single().Operation == operation && state.LastSequence == 1);
        byte[] evidence = File.ReadAllBytes(index);
        string[] files = [.. Directory.GetFiles(path).Select(f => Path.GetFileName(f) + ":" + Hash(File.ReadAllBytes(f))).Order(StringComparer.Ordinal)];
        for (int attempt = 0; attempt < 2; attempt++)
            Require((await Owner(path, clock).DecideManagedAsync(Profile, state.Revision, operation, AutomaticBackups.ManagedDecision.Reconcile))
                .Outcome == LocalOutcome.NeedsDecision);
        string[] now = [.. Directory.GetFiles(path).Select(f => Path.GetFileName(f) + ":" + Hash(File.ReadAllBytes(f))).Order(StringComparer.Ordinal)];
        Require(File.ReadAllBytes(index).SequenceEqual(evidence) && now.SequenceEqual(files) && File.Exists(staging) &&
            owner.InspectManaged(Profile).Open.Single().Operation == operation);
    }
}
