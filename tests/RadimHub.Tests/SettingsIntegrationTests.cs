using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Profiles;
using RadimHub.Restore;
using RadimHub.Shell.UI;
using RadimHub.Storage;
using TestPayload = ShellUiTests.TestPayload;
using TestTarget = ShellUiTests.TestTarget;

internal static class SettingsIntegrationTests
{
    internal static void Register(Action<string, Action> run)
    {
        run("SPB-07A: new component with typed settings and profiles", Registration);
        run("SPB-07A: duplicate components, families and restore targets", Duplicates);
        run("SPB-07A: startup recovery before the first editor and job", Startup);
        run("SPB-07A: blocked startup rejects editors and writes", Blocked);
        run("SPB-07D.4.6.1: startup defers a locked copy and allows recovery retry", DeferredStartup);
        RunAsync("SPB-07A: dirty draft veto and draining only affected tasks", DraftsAndTasks);
        RunAsync("SPB-07A: controlled restart suppresses stale close writes", Restart);
        RunAsync("SPB-07A: actual restore result and terminal task accounting", Presentation);
        RunAsync("SPB-07E.4: a restore that was not applied releases editors after admission and writers resume", ReleaseOrder);
        run("SPB-07A: schedule persistence, validation and local consent", Schedule);
        RunAsync("SPB-V2-06 managed scheduler and restore gate", ManagedSchedule);
        RunAsync("SPB-V2-06 mixed migration, mirror and qualified retention", ManagedFlow);
        run("SPB-07A: protected recovery points, staging and foreign evidence", Artifacts);
        run("SPB-07A: incomplete registration cannot enable production restore", Incomplete);
        run("SPB-07D.3.1: optional component planner reaches the recovery lifecycle", ComponentPlanning);

        void RunAsync(string title, Func<Task> test) =>
            run(title, () => Task.Run(test).WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult());
    }

    private static void Registration()
    {
        using var fixture = new Fixture();
        var data = fixture.Registry.Get("fAke");
        var settings = data.Settings<Options>();
        Check(settings.Read() == new Options(3));
        Throws<InvalidOperationException>(() => data.Settings<string>());
        var store = data.OpenProfiles<Options>(fixture.Paths.Root, "PRESET");
        Throws<InvalidDataException>(() => store.Create("invalid", new(0)));
        var profile = store.Create("valid", new(5));
        Check(data.OpenProfiles<Options>(fixture.Paths.Root, "preset").BeginDraft(profile.Id).Value == new Options(5));
        Check(fixture.Registry.Backups.DefaultSelection.SequenceEqual(["Fake"]));
        Throws<InvalidOperationException>(() => data.AddProfile(Family()));
    }

    private static void Duplicates()
    {
        using var fixture = new Fixture();
        Throws<ArgumentException>(() => new ComponentRegistry([new Provider("Fake"), new Provider("fake")]));
        Throws<ArgumentException>(() => new ComponentRegistry([new Provider("Fake", data =>
        {
            data.AddProfile(Family());
            data.AddProfile(Family());
        })]));
        Throws<ArgumentException>(() => new ComponentRegistry([new Provider("Fake", data =>
        {
            data.AddRestore(fixture.Target);
            data.AddRestore(fixture.Target);
        })]));
    }

    private static void ComponentPlanning()
    {
        using var fixture = new Fixture(componentPlanning: true);
        var planner = fixture.ComponentPlanner!;
        Check(fixture.Plan().CanApply && planner.Calls == 1 && !fixture.Lifecycle.CanRestore);
        Throws<InvalidOperationException>(() => fixture.Registry.Get("Fake").AddRestorePlanner(planner));
        Throws<ArgumentException>(() => new ComponentRegistry([new Provider("Other", data => data.AddRestorePlanner(planner))]));
        Throws<ArgumentException>(() => new ComponentRegistry([new Provider("Fake", data =>
        {
            data.AddRestorePlanner(planner);
            data.AddRestorePlanner(planner);
        })]));
    }

    private static void Startup()
    {
        using var fixture = new Fixture();
        var seed = new RestoreCoordinator(fixture.Gate, fixture.Lifecycle.Planner);
        var plan = fixture.Plan();
        var committed = seed.Apply(plan, plan.ConfirmationHash);
        Check(committed.Outcome == RestoreOutcome.Committed);
        string id = committed.OperationId!.Value.ToString("N");
        string pending = Path.Combine(fixture.Root, "pending");
        Directory.Move(Path.Combine(fixture.Root, "completed-" + id), pending);
        File.WriteAllText(Path.Combine(fixture.Root, "active"), id);
        var startup = RecoveryStartup.Start(fixture.Lifecycle, () =>
        {
            Check(!Directory.Exists(pending) && !File.Exists(Path.Combine(fixture.Root, "active")));
            Check(fixture.Target.Items.Single().Value == "restored");
            return new LaunchModule(() => fixture.Tasks.Start("Fake", "after recovery", (_, _) => Task.CompletedTask));
        });
        Check(startup.Result.Outcome == RestoreOutcome.Committed && startup.Host is not null);
        using var module = startup.Host!;
        using var host = new ModuleHost([module], fixture.Paths, fixture.Tasks);
        host.Open("Fake");
        host.ShutdownAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
        fixture.Tasks.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
        Check(module.Initialized);
    }

    private static void Blocked()
    {
        using var fixture = new Fixture();
        Throws<IOException>(() => fixture.Lifecycle.EnterWriter());
        Directory.CreateDirectory(Path.Combine(fixture.Root, "pending"));
        var startup = RecoveryStartup.Start<object>(fixture.Lifecycle, () => throw new Exception("Editor opened before recovery"));
        Check(startup.Result.Outcome == RestoreOutcome.Blocked && startup.Host is null);
        Throws<IOException>(() => fixture.Lifecycle.EnterWriter());
        Throws<IOException>(() => fixture.Gate.EnterWriter());
        Check(fixture.Target.Items.Single().Value == "before");
    }

    private static void DeferredStartup()
    {
        using var fixture = new Fixture();
        var plan = fixture.Plan();
        var applied = new RestoreCoordinator(fixture.Gate, fixture.Lifecycle.Planner).Apply(plan, plan.ConfirmationHash);
        Check(applied.Outcome == RestoreOutcome.Committed);
        Guid operation = applied.OperationId!.Value;
        Directory.Move(Path.Combine(fixture.Root, $"completed-{operation:N}"), fixture.Gate.Pending);
        var journal = RestoreJournal.Read(fixture.Gate.Pending);
        (journal with { State = JournalState.Prepared }).Write(fixture.Gate.Pending);
        RestoreJournal.WriteMarker(fixture.Gate.Active, operation);
        using (new FileStream(RestoreJournal.CopyPath(fixture.Gate.Pending, 0), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var first = RecoveryStartup.Start<object>(fixture.Lifecycle, () => throw new InvalidOperationException("Editor opened before recovery"));
            Check(first.Result.Outcome == RestoreOutcome.Deferred && first.Host is null);
            Check(!fixture.Lifecycle.CanRestore && RestoreJournal.Read(fixture.Gate.Pending).State == JournalState.Prepared);
            Throws<IOException>(() => fixture.Lifecycle.EnterWriter());
            Throws<IOException>(() => fixture.Gate.EnterWriter());
        }
        var second = RecoveryStartup.Start(fixture.Lifecycle, () => new object());
        Check(second.Result.Outcome == RestoreOutcome.RolledBack && second.Host is not null);
        Check(fixture.Target.Items.Single().Value == "before" && fixture.Lifecycle.CanRestore);
        using var writer = fixture.Lifecycle.EnterWriter();
    }

    private static async Task DraftsAndTasks()
    {
        using var fixture = new Fixture();
        fixture.Start();
        var editors = new Editors { Draft = "unsaved" };
        var plan = fixture.Plan();
        var canceled = NewSignal();
        var started = NewSignal();
        var release = NewSignal();
        Guid affected = fixture.Tasks.Start("Fake", "affected", async (token, _) =>
        {
            using var subscription = token.Register(() => canceled.TrySetResult());
            started.SetResult();
            await release.Task;
        });
        var unrelatedRelease = NewSignal();
        Guid unrelated = fixture.Tasks.Start("Other", "unaffected", (_, _) => unrelatedRelease.Task);
        try
        {
            await started.Task;
            await ThrowsAsync<OperationCanceledException>(() => fixture.Apply(plan, editors));
            Check(editors.Draft == "unsaved" && !canceled.Task.IsCompleted && fixture.Lifecycle.CanRestore);

            editors.AllowFreeze = true;
            using var cancellation = new CancellationTokenSource();
            Task<RestoreResult> attempt = fixture.Apply(plan, editors, cancellation.Token);
            await canceled.Task;
            Check(editors.Frozen && !attempt.IsCompleted && !fixture.Lifecycle.CanRestore);
            Throws<IOException>(() => fixture.Lifecycle.EnterWriter());
            Throws<InvalidOperationException>(() => fixture.Tasks.Start("fake", "new", (_, _) => Task.CompletedTask));
            Check(fixture.Tasks.Snapshot.Single(item => item.Id == unrelated).State == WorkState.Running);
            Check(fixture.Target.Items.Single().Value == "before");
            cancellation.Cancel();
            Check(!attempt.IsCompleted && editors.Frozen && !fixture.Lifecycle.CanRestore);
            release.SetResult();
            await ThrowsAsync<OperationCanceledException>(() => attempt);
            Check(!editors.Frozen && fixture.Target.Items.Single().Value == "before");
            var result = await fixture.Apply(plan, editors);
            Check(result.Outcome == RestoreOutcome.Committed && editors.Draft == "unsaved");
            Check(fixture.Tasks.Snapshot.Single(item => item.Id == affected).State == WorkState.Canceled);
            Check(fixture.Tasks.Snapshot.Single(item => item.Id == unrelated).State == WorkState.Running);
            await fixture.Lifecycle.CloseForRestartAsync();
        }
        finally { release.TrySetResult(); unrelatedRelease.TrySetResult(); }
    }

    private static async Task Restart()
    {
        using var fixture = new Fixture();
        fixture.Start();
        int staleWrites = 0;
        var editors = new Editors
        {
            AllowFreeze = true,
            Close = () =>
            {
                try
                {
                    using var lease = fixture.Lifecycle.EnterWriter();
                    staleWrites++;
                    fixture.Target.Seed([fixture.Before]);
                }
                catch (IOException) { }
            }
        };
        var result = await fixture.Apply(fixture.Plan(), editors);
        Check(result.Outcome == RestoreOutcome.Committed && editors.Frozen && editors.CloseCalls == 0);
        editors.AcceptClose = false;
        Check(!await fixture.Lifecycle.CloseForRestartAsync() && editors.Frozen);
        editors.AcceptClose = true;
        Check(await fixture.Lifecycle.CloseForRestartAsync() && !editors.Frozen && editors.CloseCalls == 2);
        Check(staleWrites == 0 && !fixture.Lifecycle.CanRestore);
        Check(fixture.Target.Items.Single().Value == "restored");
        using var next = new TaskService();
        var restart = new RecoveryLifecycle(fixture.Gate, fixture.Registry, ["Fake"], next, true);
        Check(RecoveryStartup.Start(restart, () => new object()).Result.Outcome == RestoreOutcome.Clean);
        using var writer = restart.EnterWriter();
    }

    private static async Task Presentation()
    {
        using var service = new TaskService();
        var work = new SettingsWork(service);
        using var releaseCallback = new ManualResetEventSlim();
        var callbackStarted = NewSignal();
        var running = NewSignal();
        var returnResult = NewSignal();
        var returned = NewSignal();
        Task<RestoreResult> job = work.Run<RestoreResult>("commit", async token =>
        {
            var registration = token.Register(() => { callbackStarted.SetResult(); releaseCallback.Wait(); });
            running.SetResult();
            await returnResult.Task;
            // Unregister without waiting. The service must still wait for the in-flight callback.
            registration.Unregister();
            returned.SetResult();
            return new(RestoreOutcome.Committed);
        }, RestorePresentation.Outcome);
        try
        {
            await running.Task;
            work.Cancel();
            await callbackStarted.Task;
            returnResult.SetResult();
            await returned.Task;
            Guid id = service.Snapshot.Single().Id;
            Check(service.Snapshot.Single().State == WorkState.Running);
            Check(!job.IsCompleted && work.Busy && !service.IsQuiescent);
            await ThrowsAsync<InvalidOperationException>(() => work.Run("next", _ => Task.FromResult(0)));
            Check(service.GetDetail(id) is null);
        }
        finally { releaseCallback.Set(); returnResult.TrySetResult(); }
        await job;
        Check(!work.Busy);
        var committed = service.Snapshot.Single();
        Check(committed.State == WorkState.Completed &&
            service.GetDetail(committed.Id) == RestorePresentation.Outcome(new(RestoreOutcome.Committed)).Detail);
        foreach (var (result, state, prefix) in new[]
        {
            (new RestoreResult(RestoreOutcome.RolledBack, Failure: new IOException()), WorkState.Failed, "RolledBack"),
            (new RestoreResult(RestoreOutcome.Blocked), WorkState.Failed, "Blocked"),
            (new RestoreResult(RestoreOutcome.Deferred), WorkState.Failed, "Zotavení je dočasně nedostupné"),
            (new RestoreResult(RestoreOutcome.RolledBack, Failure: new OperationCanceledException()), WorkState.Canceled, "RolledBack")
        })
        {
            await work.Run(prefix, _ => Task.FromResult(result), RestorePresentation.Outcome);
            var info = service.Snapshot.Last();
            Check(info.State == state && service.GetDetail(info.Id)!.StartsWith(prefix, StringComparison.Ordinal));
        }
        await ThrowsAsync<OperationCanceledException>(() => work.Run<RestoreResult>("cancel",
            _ => throw new OperationCanceledException(), RestorePresentation.Outcome, canceled: RestorePresentation.Canceled));
        Check(service.Snapshot.Last().State == WorkState.Canceled && service.GetDetail(service.Snapshot.Last().Id) == RestorePresentation.Canceled.Detail);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 3, 29, 0, 30, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ManagedTarget(string path) : DocumentRestoreTarget("Fake", "fake", path)
    {
        public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
            PathRemapper paths) => new(ReadCurrent().Revision, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(input.Payload), [], []);

        protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) =>
            Check(System.Text.Json.JsonSerializer.Deserialize<TestPayload>(candidate, System.Text.Json.JsonSerializerOptions.Web)!
                .Items.Single().Value == "restored");

        internal void Verify() => ValidateCandidate(File.ReadAllBytes(FilePath));
    }

    private static System.Security.AccessControl.DirectorySecurity ManagedAcl()
    {
        using var user = System.Security.Principal.WindowsIdentity.GetCurrent();
        var acl = new System.Security.AccessControl.DirectorySecurity();
        acl.SetOwner(user.User!);
        acl.SetAccessRuleProtection(true, false);
        acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(user.User!,
            System.Security.AccessControl.FileSystemRights.FullControl,
            System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
            System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow));
        return acl;
    }

    private static async Task ManagedSchedule()
    {
        using var fixture = new Fixture();
        fixture.Start();
        var clock = new Clock();
        var registry = fixture.Registry.Backups;
        var acl = ManagedAcl();
        string path = Path.Combine(fixture.Paths.Root, "managed");
        new DirectoryInfo(path).Create(acl);
        var owner = new AutomaticBackups(new BackupEngine(registry, clock, fixture.Gate.EnterWriter), path);
        Guid profile = Guid.NewGuid(), configuration = Guid.NewGuid(), complete = Guid.NewGuid();
        var state = owner.MigrateManaged(profile, true);
        async Task<IReadOnlyList<LocalRun>> Run(Guid? now = null) =>
            (await RadimHub.Shell.ShellBackupScheduler.CheckManagedAsync(owner, profile, fixture.Tasks, () => true, now)).Local;
        var plan = BackupScheduleStore.ManagedPolicy(registry, configuration, 1, ManagedMode.Configuration, ["Fake"], true);
        state = owner.ConfigureManaged(profile, state.Revision, plan);
        Check((await Run()).Count == 0);
        Throws<InvalidDataException>(() => BackupScheduleStore.ManagedPolicy(registry, configuration, 1,
            ManagedMode.Configuration, ["Fake"], false));
        state = owner.ConfigureManaged(profile, state.Revision, BackupScheduleStore.ManagedPolicy(registry, complete, 1,
            ManagedMode.Complete, ["Fake"], true, true));
        owner.ConfigureManaged(profile, state.Revision, plan with { Enabled = true, Revision = 2 });
        var first = await Run();
        Check(first.Select(r => r.Plan).SequenceEqual([configuration, complete]) && first.All(r => r.Outcome == LocalOutcome.Verified));
        clock.Now = clock.Now.AddHours(23);
        Check((await Run()).Count == 0);
        clock.Now = clock.Now.AddHours(1);
        Check((await Run()).Single().Plan == configuration);
        clock.Now = clock.Now.AddDays(-2);
        // R13-D3: a clock moved back is reported as a decision, never skipped silently.
        Check((await Run()).All(r => r is { Outcome: LocalOutcome.NeedsDecision, Reason: "clock" }) && (await Run()).Count == 2);
        clock.Now = clock.Now.AddDays(300);
        Check((await Run()).Count == 2 && (await Run()).Count == 0);
        Check((await Run(complete)).Single().Outcome == LocalOutcome.Verified);
        owner.Available = _ => 2L << 30;
        Check((await Run(configuration)).Single().Outcome == LocalOutcome.NeedsDecision);
        owner.Available = _ => (2L << 30) + (32L << 20);
        Check((await Run(configuration)).Single().Outcome == LocalOutcome.NeedsDecision);
        Check(owner.InspectManaged(profile).Plans.Single(p => p.Policy.Id == configuration).NeedsDecision);
        var blocked = await RadimHub.Shell.ShellBackupScheduler.CheckManagedAsync(owner, profile, fixture.Tasks, () => true);
        Check(blocked.Local.Count == 0 && blocked.BlockedPlans.SequenceEqual([configuration]));
        Check(owner.InspectManaged(profile).Backups.Length == 6);
        Check(!File.Exists(Path.Combine(fixture.Paths.ShellDirectory, "backup-schedule.json")));
    }

    private static async Task ManagedFlow()
    {
        using var fixture = new Fixture();
        fixture.Start();
        var registry = fixture.Registry.Backups;
        var acl = ManagedAcl();
        string path = Path.Combine(fixture.Paths.Root, "managed");
        new DirectoryInfo(path).Create(acl);
        var captureGate = new RestoreGate(fixture.Root) { WriterWait = TimeSpan.Zero };
        var owner = new AutomaticBackups(new BackupEngine(registry, TimeProvider.System, captureGate.EnterWriter), path);
        Guid profile = Guid.NewGuid();
        var legacy = (await owner.RunIfDueAsync(new() { Enabled = true })).Local!;
        owner.SetPinned(legacy.BackupId, true);
        var original = owner.MigrateManaged(profile).Backups.Single();
        Check(original.Pinned && original.Format == 1);
        var stage = Path.Combine(fixture.Paths.Root, "stage");
        var external = Path.Combine(fixture.Paths.Root, "external");
        new DirectoryInfo(stage).Create(acl);
        new DirectoryInfo(external).Create(acl);
        var custom = BackupScheduleStore.ManagedPolicy(registry, Guid.NewGuid(), 1, ManagedMode.Custom, ["Fake"],
            true, true, custom: (1, 1, 1L << 30), destination: AutomaticBackups.DirectoryIdentity(external));
        owner.ConfigureManaged(profile, owner.InspectManaged(profile).Revision, custom);
        using (fixture.Gate.EnterExclusive())
            Throws<IOException>(() => owner.PinManaged(profile, 2, original.Id, false));
        Check(owner.InspectManaged(profile).Revision == 2);
        var proof = new ManagedCoverage();
        // R13-E: qualification only inside a workspace it creates, disjoint from the live root and the managed profile.

        for (int i = 0; i < 2; i++)
        {
            // R13-D1: the second copy over Count=1 needs coverage that already proves the first one.
            var result = await RadimHub.Shell.ShellBackupScheduler.CheckManagedAsync(owner, profile, fixture.Tasks,
                () => true, custom.Id, coverage: proof, destination: _ => external);
            var item = result.Local.Single().Artifact!;
            Check(result.External.Single().Outcome == MirrorState.Verified);
            using var workspace = QualificationWorkspace.CreateSynthetic(owner, profile, captureGate, Path.GetDirectoryName(fixture.Paths.Root)!);
            var gate = new RestoreGate(workspace.Recovery);
            var isolated = new ManagedTarget(Path.Combine(workspace.Targets, "isolated.json"));
            var planner = new RestorePlanner(new BackupEngine(registry), [isolated]);
            workspace.SeedTarget(isolated.FilePath, "{}"u8);
            await using var preview = await planner.PreviewV2Async(Path.Combine(path, item.Name), workspace.Staging, gate.Root, ["Fake"], RestoreMode.Replace);
            proof.Qualify(new RestoreCoordinator(gate, planner), preview, workspace);
            isolated.Verify();
        }
        var maintenance = await RadimHub.Shell.ShellBackupScheduler.CheckManagedAsync(owner, profile, fixture.Tasks,
            () => true, coverage: proof);
        Check(maintenance.Retention == RetentionStatus.Satisfied && maintenance.Local.Count == 0 &&
            owner.InspectManaged(profile).Backups.Count(b => b.Plan == custom.Id) == 1 &&
            Directory.GetFiles(external, "*.rhbackup").Length == 2);
        using var stable = await owner.OpenManagedAsync(profile, legacy.BackupId);
        Check(stable.Length == original.Size && owner.InspectManaged(profile).Backups.Single(b => b.Format == 1).Pinned);
        Check(!File.Exists(Path.Combine(fixture.Paths.ShellDirectory, "backup-schedule.json")));
    }

    private static void Schedule()
    {
        using var fixture = new Fixture();
        var store = new BackupScheduleStore(fixture.Paths);
        var fallback = store.Load();
        var defaults = fallback.Resolve(fixture.Registry.Backups);
        Check(!defaults.Schedule.Enabled && defaults.Schedule.Retention == 10 && defaults.Schedule.Cadence == TimeSpan.FromDays(1));
        Check(defaults.Selection.SequenceEqual(["Fake"]));
        var portable = new SchedulePreferences { Enabled = true, IntervalDays = 2, Retention = 15,
            ExternalDirectory = @"\\example.test\share\backup", Components = ["Future", "fake"] };
        var saved = store.SaveLocal(fallback, portable, confirmExternal: true);
        Check(store.Load().Resolve(fixture.Registry.Backups).Schedule.ExternalDirectory == portable.ExternalDirectory);
        Throws<DocumentChangedException>(() => store.SaveLocal(fallback, portable));
        Throws<ArgumentException>(() => store.SaveLocal(saved, portable with { Retention = 0 }));
        Throws<ArgumentException>(() => store.SaveLocal(saved, portable with { Components = ["Foo", "foo"] }));
        Throws<ArgumentException>(() => store.SaveLocal(saved, portable with { ExternalDirectory = "relative" }));
        var restored = store.SaveRestored(saved, portable);
        var effective = store.Load().Resolve(fixture.Registry.Backups);
        Check(!restored.ExternalConfirmed && restored.Preferences.ExternalDirectory == portable.ExternalDirectory);
        Check(effective.Schedule.Enabled && effective.Schedule.ExternalDirectory is null && effective.Selection.SequenceEqual(["Fake"]));
        Check(!store.SaveRestored(restored, portable with { Components = ["Future"] }).Resolve(fixture.Registry.Backups).Schedule.Enabled);
        string path = Path.Combine(fixture.Paths.ShellDirectory, "backup-schedule.json");
        File.WriteAllText(path, """{"version":2,"preferences":{},"externalConfirmed":false}""");
        Throws<InvalidDataException>(() => store.Load());
        File.WriteAllText(path, """{"version":1,"version":1,"preferences":{},"externalConfirmed":false}""");
        Throws<InvalidDataException>(() => store.Load());
    }

    private static void Artifacts()
    {
        using var fixture = new Fixture();
        var plan = fixture.Plan();
        var result = new RestoreCoordinator(fixture.Gate, fixture.Lifecycle.Planner).Apply(plan, plan.ConfirmationHash);
        string complete = $"completed-{result.OperationId:N}", staging = $"staging-{Guid.NewGuid():N}";
        Directory.CreateDirectory(Path.Combine(fixture.Root, staging));
        Directory.CreateDirectory(Path.Combine(fixture.Root, "completed-fake"));
        var items = RecoveryArtifacts.Inspect(fixture.Gate).ToDictionary(item => item.Name, item => item.Kind);
        Check(items[complete] == RecoveryArtifactKind.Completed && items[staging] == RecoveryArtifactKind.Staging);
        Check(items["completed-fake"] == RecoveryArtifactKind.Unclassified);
        string copy = Path.Combine(fixture.Root, complete, "original-000.bin");
        File.AppendAllText(copy, "foreign edit");
        Check(RecoveryArtifacts.Inspect(fixture.Gate).Single(item => item.Name == complete).Kind == RecoveryArtifactKind.Unclassified);
        Directory.CreateDirectory(Path.Combine(fixture.Root, "pending"));
        Check(new RestoreCoordinator(fixture.Gate, fixture.Lifecycle.Planner).Recover().Outcome == RestoreOutcome.Blocked);
        items = RecoveryArtifacts.Inspect(fixture.Gate).ToDictionary(item => item.Name, item => item.Kind);
        Check(items["pending"] == RecoveryArtifactKind.ActiveEvidence && items[staging] == RecoveryArtifactKind.Unclassified);
        Check(Directory.Exists(Path.Combine(fixture.Root, staging)) && File.Exists(copy));
    }

    private static void Incomplete()
    {
        using var fixture = new Fixture();
        var incomplete = new RecoveryLifecycle(fixture.Gate, fixture.Registry, ["Fake", "Missing"], fixture.Tasks, true);
        Check(RecoveryStartup.Start(incomplete, () => new object()).Result.Outcome == RestoreOutcome.Clean);
        Check(!incomplete.CanRestore);
        Throws<InvalidOperationException>(() => incomplete.ApplyAsync(fixture.Plan(), fixture.Plan().ConfirmationHash, new Editors(),
            TimeSpan.Zero).GetAwaiter().GetResult());
        var inactive = new RecoveryLifecycle(fixture.Gate, fixture.Registry, ["Fake"], fixture.Tasks);
        Check(RecoveryStartup.Start(inactive, () => new object()).Result.Outcome == RestoreOutcome.Clean && !inactive.CanRestore);
        var withoutRoot = new HubPaths(Path.Combine(fixture.Paths.Root, "inactive"));
        RecoveryStartup.CheckInactiveProduction(withoutRoot);
        Check(!Directory.Exists(withoutRoot.Root));
        Directory.CreateDirectory(Path.Combine(fixture.Root, "pending"));
        Throws<IOException>(() => RecoveryStartup.CheckInactiveProduction(fixture.Paths));
        Check(Directory.Exists(Path.Combine(fixture.Root, "pending")));
    }

    private static ProfileFamily<Options> Family() => new("Fake", "preset", 1, Validate);
    private static void Validate(Options value) { if (value.Level < 1) throw new InvalidDataException("Invalid level."); }
    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static void Check(bool condition) { if (!condition) throw new InvalidOperationException("Integration assertion failed."); }
    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
    private static async Task ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    public sealed record Options(int Level);
    private sealed class Provider(string id, Action<ComponentData>? register = null) : IComponentDataProvider
    {
        public string ComponentId => id;
        public void Register(ComponentData registration) => register?.Invoke(registration);
    }

    private sealed class TestComponentPlanner(TestTarget target) : IComponentRestorePlanner
    {
        public string ComponentId => target.ComponentId;
        public int Calls { get; private set; }

        public ComponentRestorePlan Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
            PathRemapper paths)
        {
            Calls++;
            var projection = target.Plan(input, mode, resolutions, paths);
            return new([new(target.TargetId, projection.Original, [.. projection.Candidate], [.. projection.Changes],
                [.. projection.Conflicts])]);
        }
    }

    private sealed class Fixture : IDisposable
    {
        private static string ResolveWorkParent()
        {
            string? configured = Environment.GetEnvironmentVariable("RADIMHUB_SETTINGS_INTEGRATION_TEST_ROOT")
                ?? Environment.GetEnvironmentVariable("RADIMHUB_TEST_WORKDIR");
            if (!string.IsNullOrWhiteSpace(configured))
            {
                Directory.CreateDirectory(configured);
                return configured;
            }
            // Prefer the test binary's volume if %TEMP% is below the 4 GiB safety margin needed by Backup V2 ManagedMode tests.
            string temp = Path.GetTempPath();
            try
            {
                if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(temp))!).AvailableFreeSpace >= 4L * 1024 * 1024 * 1024)
                    return temp;
            }
            catch { }
            string fallback = Path.Combine(AppContext.BaseDirectory, "_settings_int_work");
            Directory.CreateDirectory(fallback);
            return fallback;
        }

        private static string CreateOwnedRunRoot()
        {
            string parent = ResolveWorkParent();
            string runRoot = Path.Combine(parent, "rh07a-run-" + Guid.NewGuid().ToString("N"));
            RestoreGate.EnsurePrivateRoot(runRoot);
            return runRoot;
        }

        private readonly string _runRoot;
        public HubPaths Paths { get; }
        public TaskService Tasks { get; } = new();
        public RestoreItem Before { get; } = new(Guid.NewGuid(), "fixture", "before", null, []);
        public string Root => RecoveryStartup.LocalRoot(Paths);
        public RestoreGate Gate { get; }
        public TestTarget Target { get; }
        public ComponentRegistry Registry { get; }
        public RecoveryLifecycle Lifecycle { get; }
        public TestComponentPlanner? ComponentPlanner { get; }
        private readonly byte[] _input;

        public Fixture(bool componentPlanning = false)
        {
            _runRoot = CreateOwnedRunRoot();
            Paths = new(Path.Combine(_runRoot, "profile"));
            Directory.CreateDirectory(Paths.Root);
            Gate = new(Root);
            Target = new(Path.Combine(Paths.Root, "model.json"));
            Target.Seed([Before]);
            if (componentPlanning) ComponentPlanner = new(Target);
            Registry = new([new Provider("Fake", data =>
            {
                data.AddSettings(new ComponentSettings<Options>(() => new(3), Validate));
                data.AddProfile(Family());
                data.AddBackup(BackupAdapter.Create("Fake", 1, _ =>
                    ValueTask.FromResult(new TestPayload([Before with { Value = "restored" }]))));
                data.AddRestore(Target);
                if (ComponentPlanner is not null) data.AddRestorePlanner(ComponentPlanner);
            })]);
            Lifecycle = new(Gate, Registry, ["Fake"], Tasks, true);
            string input = Path.Combine(Paths.Root, "input.json");
            new BackupEngine(Registry.Backups).ExportManualAsync(input).GetAwaiter().GetResult();
            _input = File.ReadAllBytes(input);
        }

        public void Start() => Check(RecoveryStartup.Start(Lifecycle, () => new object()).Result.Outcome == RestoreOutcome.Clean);
        public RestorePlan Plan() => Lifecycle.Planner.Preview(_input, ["Fake"], RestoreMode.Replace);
        public Task<RestoreResult> Apply(RestorePlan plan, Editors editors, CancellationToken token = default) =>
            Lifecycle.ApplyAsync(plan, plan.ConfirmationHash, editors, TimeSpan.FromSeconds(5), token);
        public void Dispose()
        {
            Tasks.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
            Tasks.Dispose();
            Directory.Delete(_runRoot, recursive: true);
        }
    }

    private sealed class Editors : IRestoreEditors, IRestoreEditorFreeze
    {
        public string? Draft { get; init; }
        public bool Frozen { get; private set; }
        public bool AllowFreeze { get; set; }
        public Action? Close { get; init; }
        public bool AcceptClose { get; set; } = true;
        public int CloseCalls { get; private set; }
        public IRestoreEditorFreeze? TryFreeze(IReadOnlyCollection<string> componentIds)
        {
            Check(componentIds.SequenceEqual(["Fake"]));
            if (!AllowFreeze) return null;
            Frozen = true;
            OnFreeze?.Invoke();
            return this;
        }
        public Task<bool> CloseWithoutSavingAsync()
        {
            CloseCalls++;
            Close?.Invoke();
            return Task.FromResult(AcceptClose);
        }
        public Action? OnFreeze { get; init; }
        public Action? Released { get; init; }
        public void Dispose()
        {
            Frozen = false;
            Released?.Invoke();
        }
    }

    // SPB-07E.4: a restore that was not applied releases the editors only after task admission resumed and the restore
    // state lets writers in, so a reopening module or a new instance never meets a writer block that is about to end.
    private static async Task ReleaseOrder()
    {
        using var fixture = new Fixture();
        fixture.Start();
        using var cancellation = new CancellationTokenSource();
        bool wrote = false, admitted = false;
        var editors = new Editors
        {
            AllowFreeze = true,
            OnFreeze = cancellation.Cancel,
            Released = () =>
            {
                using (fixture.Lifecycle.EnterWriter()) wrote = true;
                fixture.Tasks.Start("Fake", "reopened", (_, _) => Task.CompletedTask);
                admitted = true;
            }
        };
        await ThrowsAsync<OperationCanceledException>(() => fixture.Apply(fixture.Plan(), editors, cancellation.Token));
        Check(wrote && admitted && !editors.Frozen && fixture.Lifecycle.CanRestore);
        Check(fixture.Target.Items.Single().Value == "before");
    }

    private sealed class LaunchModule(Action initialize) : IModule
    {
        public bool Initialized { get; private set; }
        public ModuleInfo Info { get; } = new("Fake", "Fixture", "", "F", "1.0.0", ModuleApi.Version);
        public UserControl Screen { get; } = new();
        public void Initialize(ModuleContext context) { Initialized = true; initialize(); }
        public Task ShutdownAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void ApplyTheme(HubTheme theme) { }
        public void Dispose() => Screen.Dispose();
    }
}
