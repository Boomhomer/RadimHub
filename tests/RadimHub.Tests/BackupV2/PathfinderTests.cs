using RadimHub.Shell.BackupV2;
using System.Diagnostics;
using System.Security.Cryptography;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Restore;

// INT-6: the located Pathfinder target lives in the Rozcestník module (RozcestnikTransfer.LocatedRestore) and is registered
// only in the target registry of the internal synthetic composition. These tests go through that composition's own planner,
// coordinator and recovery lifecycle; no bridge remains in the test host.
internal static partial class BackupLab
{
    private static async Task PathfinderTests(bool child)
    {
        foreach (var mode in new[] { RestoreMode.Replace, RestoreMode.Merge })
        foreach (string test in new[] { "rollback", "commit", "identity", "revision", "lock", "open", "mutex", "missing" })
        {
            using var lab = Lab.Create();
            string source = Path.Combine(lab.Source, "links.json");
            string target = Path.Combine(lab.Target, "links.json");
            RozcestnikIntegrationTests.CreateFile(source);
            var original = File.ReadAllBytes(source);
            File.WriteAllText(target, System.Text.Encoding.UTF8.GetString(original).Replace("calc.exe", "other.exe"));
            original = File.ReadAllBytes(target);
            Reject(() => lab.RequireTarget(source));
            string[] ids = [BackupComponentIds.Rozcestnik];
            var selection = lab.InspectSelection(ids);
            Require((await lab.Publish(selection, true, null)).State == V2PublicationState.Verified, "export");
            await lab.Verify(selection.File, default);
            RestoreResolution[] choices;
            await using (var draft = await lab.Preview(selection.File, ids, mode, false, []))
                choices = draft.LegacyProjection.Preview.SelectMany(t => t.Conflicts)
                    .Select(c => new RestoreResolution(c.Key, RestoreChoice.UseIncoming)).ToArray();
            await using var plan = await lab.Preview(selection.File, ids, mode, false, choices);
            Require(!plan.Incomplete && plan.Omitted.Count == 0 && plan.UnknownCapacity.Count == 0 && plan.Capacity.Count > 0 &&
                plan.LegacyProjection.Preview.All(t => t.Conflicts.Count == 0) &&
                plan.LegacyProjection.Steps.All(s => V2Context.Locatable(s.Target)), "located plan " + mode);
            Reject(() => lab.Apply(plan, "stale", default));
            if (test == "identity")
            {
                File.Move(target, target + ".old");
                File.WriteAllBytes(target, original);
            }
            if (test == "revision") File.AppendAllText(target, " ");
            if (test == "missing")
            {
                // Fail closed: neither a new preview nor the confirmed plan treats a missing document as an empty store.
                File.Move(target, target + ".old");
                Reject(() => lab.Apply(plan, plan.ConfirmationHash, default));
                await plan.DisposeAsync();
                try { await using var none = await lab.Preview(selection.File, ids, mode, false, choices); throw new Exception("missing preview"); }
                catch (InvalidDataException) { }
                Require(!File.Exists(target) && !lab.Work.Blocked, "missing created");
                continue;
            }
            if (test is "identity" or "revision" or "lock" or "open" or "mutex")
            {
                var before = File.ReadAllBytes(target);
                using (Hold(test, target))
                    Reject(() => lab.Apply(plan, plan.ConfirmationHash, default));
                Require(before.SequenceEqual(File.ReadAllBytes(target)) && !lab.Work.Blocked, test);
                continue;
            }
            lab.Coordinator.Checkpoint = (point, _) =>
            {
                if (point != RestorePoint.AfterApply) return;
                if (child)
                {
                    Console.WriteLine(Path.GetFileName(lab.Root) + "|" + Convert.ToHexString(SHA256.HashData(original)));
                    Console.Out.Flush();
                    Environment.Exit(73);
                }
                if (test == "rollback") throw new IOException("synthetic rollback");
            };
            var outcome = lab.Apply(plan, plan.ConfirmationHash, default).Transaction;
            Require(outcome.Outcome == (test == "commit" ? RestoreOutcome.Committed : RestoreOutcome.RolledBack),
                mode + " " + test + " " + outcome.Outcome);
            Require(test == "commit" ? File.ReadAllText(target).Contains("calc.exe", StringComparison.Ordinal)
                : File.ReadAllBytes(target).SequenceEqual(original), test);
        }
        Require(!child, "missing interruption");
        PathfinderPlans();
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { PathfinderEditor(); completion.SetResult(); }
            catch (Exception ex) { completion.SetException(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(60));
        await PathfinderRestart();
    }

    private static void PathfinderEditor()
    {
        using var lab = Lab.Create();
        string source = Path.Combine(lab.Source, "links.json");
        string target = Path.Combine(lab.Target, "links.json");
        string sentinel = Path.Combine(lab.Source, "reference.txt");
        File.WriteAllText(sentinel, "external");
        File.WriteAllText(source, File.ReadAllText(source).Replace("calc.exe", sentinel.Replace("\\", "\\\\")));
        string[] ids = [BackupComponentIds.Rozcestnik];
        var selection = lab.InspectSelection(ids);
        Require(lab.Publish(selection, true, null).GetAwaiter().GetResult().State == V2PublicationState.Verified, "publish editor");
        var gate = new RestoreGate(lab.Recovery);
        using var module = new RozcestnikModule(target, gate.EnterWriter);
        module.Initialize(new(lab.Target, lab.Tasks, default));
        SynchronizationContext.SetSynchronizationContext(null);
        var editors = new RadimHub.Shell.ShellRestoreEditors(
            [new(ids[0], false, "Pathfinder", () => module.TryFreezeForRestore() is { } held ? (held, Task.CompletedTask) : null)],
            () => Task.FromResult(false));
        foreach (bool freeze in new[] { false, true })
        {
            var plan = lab.Preview(selection.File, ids, RestoreMode.Replace, false, []).GetAwaiter().GetResult();
            try
            {
                var bound = module.LocatedTarget();
                Require(plan.LegacyProjection.Steps.Single().Target.StorageIdentity == bound.StorageIdentity &&
                    ((IReadOnlyPreviewCapacity)bound).LivePath == target, "editor location");
                if (!freeze) Reject(() => lab.Apply(plan, plan.ConfirmationHash, default));
                else
                {
                    using var frozen = editors.TryFreeze(ids) ?? throw new Exception("freeze");
                    frozen.Drained.GetAwaiter().GetResult();
                    Require(lab.Apply(plan, plan.ConfirmationHash, default).Transaction.Outcome == RestoreOutcome.Committed,
                        "frozen transaction");
                }
            }
            finally { plan.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
        }
        Require(File.ReadAllText(target).Contains("reference.txt") && File.ReadAllText(sentinel) == "external", "reference");
        module.ShutdownAsync(default).GetAwaiter().GetResult();
        Console.WriteLine("Pathfinder editor freeze and external reference PASS");
    }

    // FIN-1: the file identity belongs to the plan that saw it. A second preview over a swapped file with the same content
    // (same revision, other identity) must not re-bind the first, confirmed plan; an equal copy of a plan's revision is not a
    // plan. Before FIN-1 the binding was keyed by revision value and the second preview made the first plan applicable.
    private static void PathfinderPlans()
    {
        using var lab = Lab.Create();
        string source = Path.Combine(lab.Source, "links.json"), target = Path.Combine(lab.Target, "links.json");
        File.WriteAllText(target, File.ReadAllText(source).Replace("calc.exe", "other.exe"));
        string backup = Path.Combine(lab.Stage, "plans-" + Guid.NewGuid().ToString("N") + ".json");
        new BackupEngine(new BackupRegistry([RozcestnikTransfer.Backup(source)])).ExportManualAsync(backup).GetAwaiter().GetResult();
        byte[] bytes = File.ReadAllBytes(backup);
        var located = RozcestnikTransfer.LocatedRestore(target);
        var planner = new RestorePlanner(new BackupEngine(new BackupRegistry([RozcestnikTransfer.Backup(target)])), [located]);
        var gate = new RestoreGate(Path.Combine(lab.Stage, "gate-" + Guid.NewGuid().ToString("N")));
        var coordinator = new RestoreCoordinator(gate, planner);
        var first = planner.Preview(bytes, [BackupComponentIds.Rozcestnik], RestoreMode.Replace);
        byte[] content = File.ReadAllBytes(target);
        File.Move(target, target + ".swapped");
        File.WriteAllBytes(target, content);
        var second = planner.Preview(bytes, [BackupComponentIds.Rozcestnik], RestoreMode.Replace);
        RestoreOutcome? stale;
        try { stale = coordinator.Apply(first, first.ConfirmationHash).Outcome; }
        catch (RestorePlanChangedException) { stale = null; }
        Require(stale != RestoreOutcome.Committed && File.ReadAllBytes(target).SequenceEqual(content), "earlier plan re-bound " + stale);
        RestoreGate.RequireNoPendingRecovery(gate.Root);
        var copy = second.Steps[0].Preview.Original with { };
        Require(copy == second.Steps[0].Preview.Original && !ReferenceEquals(copy, second.Steps[0].Preview.Original), "copy");
        var capacity = (IReadOnlyPreviewCapacity)located;
        _ = capacity.EstimatePreviewSpace(second.Steps[0].Preview.Candidate, second.Steps[0].Preview.Original, gate.Root);
        bool refused = false;
        try { capacity.EstimatePreviewSpace(second.Steps[0].Preview.Candidate, copy, gate.Root); }
        catch (RestorePlanChangedException) { refused = true; }
        Require(refused, "equal copy accepted as a plan");
        var fresh = coordinator.Apply(second, second.ConfirmationHash).Outcome;
        Require(fresh == RestoreOutcome.Committed && File.ReadAllText(target).Contains("calc.exe", StringComparison.Ordinal),
            "second plan " + fresh);
        Console.WriteLine("PATHFINDER PLANS PASS stale=" + (stale?.ToString() ?? "refused") + " second=" + fresh);
    }

    // "lock": a file handle without sharing; "open": an unfrozen Pathfinder session of this process; "mutex": the instance
    // mutex owned by another thread, as by another holder. Each refuses the transaction before any change.
    private static IDisposable? Hold(string test, string target)
    {
        string name = RozcestnikLocation.Of(target).MutexName;
        switch (test)
        {
            case "lock": return File.Open(target, FileMode.Open, FileAccess.Read, FileShare.None);
            case "open":
                RozcestnikLease.Open(name);
                return new Release(() => RozcestnikLease.Close(name));
            case "mutex":
                var held = new ManualResetEventSlim();
                var done = new ManualResetEventSlim();
                var thread = new Thread(() =>
                {
                    using var mutex = new Mutex(true, name);
                    held.Set();
                    done.Wait();
                    mutex.ReleaseMutex();
                });
                thread.Start();
                held.Wait();
                return new Release(() => { done.Set(); thread.Join(); });
            default: return null;
        }
    }

    private sealed class Release(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    private static async Task PathfinderRestart()
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
        };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(BackupLab).Assembly.Location);
        start.ArgumentList.Add("--backup-v2-lab");
        start.ArgumentList.Add("pathfinder-child");
        using var child = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await child.WaitForExitAsync(timeout.Token);
        var parts = (await child.StandardOutput.ReadToEndAsync()).Trim().Split('|');
        Require(child.ExitCode == 73 && parts.Length == 2 && parts[0].StartsWith("v2int-", StringComparison.Ordinal) &&
            Guid.TryParseExact(parts[0]["v2int-".Length..], "N", out _), "restart marker");
        string root = Path.Combine(Lab.Output, parts[0]);
        using (var anchor = new PrivateBackupDirectory(root))
        using (var data = new PrivateBackupDirectory(Path.Combine(root, "target")))
        using (var recovery = new PrivateBackupDirectory(Path.Combine(root, "recovery")))
        {
            string path = Path.Combine(data.Path, "links.json");
            var planner = new RestorePlanner(new BackupEngine(new([RozcestnikTransfer.Backup(path)])), [RozcestnikTransfer.Restore(path)]);
            // A restart without the located target must not attempt rollback with unknown store capacity.
            var blocked = new RestoreCoordinator(new RestoreGate(recovery.Path), planner).Recover();
            Require(blocked is { Outcome: RestoreOutcome.Blocked, Failure: InvalidDataException }, "unqualified restart");
        }
        // The same composition restarts with its registered located target and rolls back first.
        using (var resumed = V2Context.Resume(Lab.Grant, parts[0]))
            Require(resumed.Startup.Outcome == RestoreOutcome.RolledBack && !resumed.Work.Blocked &&
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(resumed.Target, "links.json")))) == parts[1],
                "restart " + resumed.Startup.Outcome);
        using (var again = V2Context.Resume(Lab.Grant, parts[0]))
            Require(again.Startup.Outcome == RestoreOutcome.Clean, "second start");
    }
}
