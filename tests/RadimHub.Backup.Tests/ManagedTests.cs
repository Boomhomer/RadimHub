using System.Diagnostics;
using System.Runtime.Versioning;
using RadimHub.Backup;
using static RadimHub.Backup.AutomaticEvidence;

internal static partial class ManagedTests
{
    private static readonly Guid Profile = Guid.Parse("19a167fd-41ca-49a4-9747-95b46b83c990");
    private static AutomaticBackups Owner(string path, TimeProvider? clock = null) =>
        new(new BackupEngine(new([BackupAdapter.Create("Fixture", 1, _ => ValueTask.FromResult(new { value = "new" }))]), clock), path);

    private static void Reject(Action test)
    {
        try { test(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException) { return; }
        throw new Exception("Unsafe acceptance");
    }

    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now = new(2026, 10, 25, 0, 30, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    internal static async Task Schedule(string root)
    {
        if (!OperatingSystem.IsWindows()) return;
        await ScheduleWindows(root);
    }

    [SupportedOSPlatform("windows")]
    private static async Task ScheduleWindows(string root)
    {
        var clock = new Clock();
        int count = 0;
        var broken = BackupAdapter.Create<object>("Fixture", 1, _ =>
        {
            count++;
            throw new IOException("transient");
        });
        var owner = new AutomaticBackups(new BackupEngine(new([broken]), clock), Private(root));
        owner.MigrateManaged(Profile, true);
        owner.ConfigureManaged(Profile, 1, Policy);
        foreach (int delay in new[] { 15, 30, 60, 0 })
        {
            Require((await owner.RunManagedAsync(Profile, null, default)).Single().Outcome == LocalOutcome.Failed);
            var progress = owner.InspectManaged(Profile).Plans.Single();
            Require(progress.Verified == null && (delay == 0 ? progress.NeedsDecision : progress.Retry == clock.Now.AddMinutes(delay)));
            Require((await owner.RunManagedAsync(Profile, PlanId, default)).Count == 0);
            clock.Now = clock.Now.AddMinutes(delay);
        }
        Require(count == 4);
        string path = Private(root);
        owner = Owner(path, clock);
        owner.MigrateManaged(Profile, true);
        owner.ConfigureManaged(Profile, 1, Policy);
        Require((await owner.RunManagedAsync(Profile, null, new CancellationToken(true))).Single().Outcome == LocalOutcome.Cancelled);
        owner.Checkpoint = point =>
        {
            if (point == ManagedPoint.Reserved)
                for (int i = 0; i < 12; i++)
                    Reject(() => Owner(path).CaptureManagedAsync(Profile, PlanId, 1).GetAwaiter().GetResult());
        };
        Require((await owner.RunManagedAsync(Profile, null, default)).Single().Outcome == LocalOutcome.Verified);
        Require(owner.InspectManaged(Profile).Backups.Length == 1);
    }

    [SupportedOSPlatform("windows")]
    private static string Private(string root)
    {
        string path = Path.GetFullPath(Path.Combine(root, Guid.NewGuid().ToString("N")));
        V2PublicationTests.CreatePrivate(path);
        return path;
    }

    internal static async Task Run(string root)
    {
        if (!OperatingSystem.IsWindows()) return;
        await Migration(root);
        await Publication(root);
    }

    [SupportedOSPlatform("windows")]
    private static async Task Migration(string root)
    {
        foreach (var point in Enum.GetValues<ManagedPoint>().TakeWhile(p => p <= ManagedPoint.Confirmed))
        {
            string path = Private(root);
            var owner = Owner(path);
            var local = (await owner.RunIfDueAsync(new() { Enabled = true })).Local!;
            owner.SetPinned(local.BackupId, true);
            string manifest = Path.Combine(path, "automatic-state.json");
            var original = File.ReadAllBytes(manifest);
            var archive = File.ReadAllBytes(Path.Combine(path, $"radimhub-auto-{local.BackupId:N}.json"));
            await Restart(path, point);
            if (point is ManagedPoint.CopyFlushed or ManagedPoint.CopyVerified)
            {
                Require(File.ReadAllBytes(manifest).SequenceEqual(original));
                Reject(() => owner.MigrateManaged(Profile));
                continue;
            }
            Require(File.ReadAllBytes(Path.Combine(path, ".managed-pre-migration.json")).SequenceEqual(original));
            var state = owner.InspectManaged(Profile);
            var item = state.Backups.Single();
            Require(item.Pinned && item.Id == local.BackupId && !item.Complete && state.LastSuccessUtc != null &&
                item.Scope == null && File.ReadAllBytes(Path.Combine(path, item.Name)).SequenceEqual(archive));
            using var lease = await owner.OpenManagedAsync(Profile, item.Id);
            Reject(() => LocalBackupFile.OpenForRename(Path.Combine(path, item.Name), false).Dispose());
            Reject(() => owner.InspectManaged(Guid.NewGuid()));
            Reject(() => Pack(state with { Backups = [item, item] }));
            Reject(() => Pack(state with { Backups = [item with { Size = long.MaxValue }] }));
            Reject(() => Pack(state with { Version = 3 }));
            Reject(() => Unpack("{\"version\":2,\"version\":2}"u8.ToArray()));
            Reject(() => Bounds(new byte[MaximumBytes + 1]));
            owner.PinManaged(Profile, 1, item.Id, false);
            Reject(() => owner.PinManaged(Profile, 1, item.Id, true));
            Require(!owner.MigrateManaged(Profile).Backups.Single().Pinned);
            File.WriteAllText(manifest, "{}");
            Reject(() => owner.MigrateManaged(Profile));
            Require(File.ReadAllText(manifest) == "{}");
        }
        var fresh = Owner(Private(root));
        Reject(() => fresh.MigrateManaged(Profile));
        fresh.Available = _ => 0;
        Reject(() => fresh.MigrateManaged(Profile, true));
    }

    private static async Task Restart(string path, ManagedPoint point, bool rollback = false)
    {
        string marker = Path.Combine(path, ".managed-test-" + Profile.ToString("N"));
        File.WriteAllText(marker, point.ToString());
        foreach (string action in rollback ? new[] { "stop", "clock", "clock" } : new[] { "stop", "recover", "recover" })
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!)
            {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true
            };
            if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                start.ArgumentList.Add(typeof(ManagedTests).Assembly.Location);
            foreach (string arg in new[] { path, "--managed-child", point.ToString(), action }) start.ArgumentList.Add(arg);
            using var child = Process.Start(start)!;
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                string? result = await child.StandardOutput.ReadLineAsync(timeout.Token);
                if (result != action) throw new Exception($"{point} {action} failed: {result}");
                if (action == "stop") child.Kill();
                await child.WaitForExitAsync(timeout.Token);
                if (action != "stop") Require(child.ExitCode == 0);
            }
            finally { if (!child.HasExited) child.Kill(); }
        }
    }

    [SupportedOSPlatform("windows")]
    internal static async Task<int> Child(string path, ManagedPoint point, string action)
    {
        Require(File.ReadAllText(Path.Combine(path, ".managed-test-" + Profile.ToString("N"))) == point.ToString());
        var owner = Owner(path);
        // SPB-V2-08: a mirror destination on another volume is named by the parent; otherwise the private local folder.
        string named = Path.Combine(path, ".managed-destination");
        string destination = File.Exists(named) ? File.ReadAllText(named) : Path.Combine(path, "destination");
        if (action == "clock")
        {
            var prior = owner.InspectManaged(Profile);
            var start = prior.Capture?.Started ?? prior.Open.Single().Since;
            var recovery = Owner(path, new Clock { Now = start.AddDays(-365) });
            await recovery.RecoverCaptureAsync(Profile);
            var after = recovery.InspectManaged(Profile);
            Require(after.Capture == null && after.Open.Single() is
                { Sequence: 1, Reason: "clock-during-publication", Intent: not null } &&
                after.Revision == prior.Revision + (prior.Capture == null ? 0 : 1));
            Console.WriteLine(action);
            return 0;
        }
        if (action == "stop") owner.Checkpoint = current =>
        {
            if (point != current) return;
            Console.WriteLine("stop");
            Thread.Sleep(Timeout.Infinite);
        };
        if (point is ManagedPoint.BeforeMirrorDecision or ManagedPoint.MirrorDecided)
        {
            var coordinated = OrderedOwner(path, new Clock(), () => new { value = "new" });
            coordinated.Checkpoint = owner.Checkpoint;
            var state = coordinated.InspectManaged(Profile);
            var item = state.Backups.Single();
            var mirror = item.External!;
            if (action == "stop")
                await coordinated.DecideExternalAsync(Profile, state.Revision, item.Id, mirror.Operation,
                    mirror.Destination, destination, ExternalDecision.KeepLocalOnly);
            else Require(point == ManagedPoint.BeforeMirrorDecision ?
                mirror is { State: MirrorState.NeedsDecision, Decision: null } :
                mirror is { State: MirrorState.LocalOnly, Settled: true });
        }
        else if (point is ManagedPoint.Copying or ManagedPoint.Mirrored)
        {
            var state = owner.InspectManaged(Profile);
            var backup = state.Backups.Single();
            var mirror = await owner.TransferManagedAsync(Profile, backup.Id, destination, default);
            Require(mirror.State == (point == ManagedPoint.Copying ? MirrorState.Uncertain : MirrorState.Verified));
        }
        else if (point >= ManagedPoint.Reserved)
        {
            if (action == "stop") await owner.CaptureManagedAsync(Profile, PlanId, 1);
            else
            {
                var result = await owner.RecoverCaptureAsync(Profile);
                var state = owner.InspectManaged(Profile);
                var plan = state.Plans.Single();
                string staging = Directory.GetFiles(path, ".radimhub-v2-*.archive").SingleOrDefault() ?? "";
                if (point is ManagedPoint.Reserved or ManagedPoint.StagingRecorded or ManagedPoint.PublicationReady)
                    // Proven not published: closed once, counted once, nothing left behind, profile unblocked.
                    Require(result.Outcome is LocalOutcome.Failed or LocalOutcome.Skipped && state.Capture == null &&
                        state.Unresolved == null && state.Backups.Length == 1 && plan.Failures == 1 && plan.Retry != null &&
                        plan.Interrupted?.Reason == (point == ManagedPoint.PublicationReady ? "closed-unused" : "not-performed") &&
                        staging.Length == 0 && state.LastSequence == 1 && state.Backups.All(b => b.Sequence == null));
                else if (point == ManagedPoint.StagingCreated)
                    // A staging object without its staged record is never deleted by name: isolated decision.
                    Require(result.Outcome is LocalOutcome.NeedsDecision or LocalOutcome.Skipped && state.Capture == null &&
                        state.Open.Single() is { Kind: "capture", Reason: "unproven-publication", Acknowledged: false } open &&
                        open.Reserved >= 1 && open.Reserved <= Policy.Bytes && plan.Failures == 0 && AutomaticBackups.Blocked(state, PlanId) &&
                        staging.Length != 0 && state.Backups.Length == 1 && open.Sequence == 1 && state.LastSequence == 1);
                else Require(state.Revision == 4 && state.Backups.Length == 2 && state.Capture == null &&
                    state.Plans.Single().Verified == state.Backups.Last().PublishedUtc &&
                    // HOTFIX-Q04: the recovered item keeps the number reserved before the kill; nothing is renumbered twice.
                    state.Backups.Last().Sequence == 1 && state.LastSequence == 1 && state.Backups[0].Sequence == null);
            }
        }
        else if (action == "recover" && point is ManagedPoint.CopyFlushed or ManagedPoint.CopyVerified)
            Reject(() => owner.MigrateManaged(Profile));
        else Require(owner.MigrateManaged(Profile).Revision == 1);
        Console.WriteLine("recover");
        return 0;
    }
}
