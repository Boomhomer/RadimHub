using System.Diagnostics;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Restore;
using RadimHub.Storage;

/// <summary>SPB-07B.2: production Shell provider on isolated synthetic roots.</summary>
internal static class ShellComponentTests
{
    internal static void Register(Action<string, Action> run)
    {
        run("SPB-07B Shell 1+3: replace round-trip of schema 1 and backup preferences without local consent", RoundTrip);
        run("SPB-07B Shell 2: group merge with explicit conflicts and read-only preview of a missing root", Merge);
        run("SPB-07B Shell 4: stale close writes are refused or retired silently", StaleClose);
        run("SPB-07B Shell: shared gate refuses settings and schedule writes without permanent block", GateBlocksWriters);
        RunAsync("SPB-07B Shell 5: restore controller does not wait for itself", SelfWait);
        run("SPB-07B paths: redirected, offline, UNC and SUBST stores are refused without change", PathGuard);
        run("RN-03.1 Shell: the home layout travels in payload v1, restores, merges with the theme and old payloads stay valid", HomeLayout);

        void RunAsync(string title, Func<Task> test) =>
            run(title, () => Task.Run(test).WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult());
    }

    private static readonly ShellSettings SourceSettings = new()
    { Theme = HubTheme.Light, X = 2200, Y = 40, Width = 1400, Height = 900, Maximized = true };
    private static readonly SchedulePreferences SourceSchedule = new()
    {
        Enabled = true, IntervalDays = 3, Retention = 7, ExternalDirectory = @"D:\Zalohy\RadimHub",
        Components = ["Shell", "Kalendar"]
    };

    private static void RoundTrip()
    {
        using var fixture = new Fixture();
        WriteSettings(fixture.Source, SourceSettings);
        WriteSchedule(fixture.Source, SourceSchedule, confirm: true);
        WriteSettings(fixture.Target, new ShellSettings());
        WriteSchedule(fixture.Target, new SchedulePreferences(), confirm: false);
        byte[] backup = fixture.Export(fixture.Source);
        Check(!System.Text.Encoding.UTF8.GetString(backup).Contains("confirm", StringComparison.OrdinalIgnoreCase),
            "Local consent must not be exported");

        var rule = new PathRule(new(@"D:\Zalohy"), new(@"E:\Backup"));
        var plan = fixture.Lifecycle.Planner.Preview(backup, [BackupComponentIds.Shell], RestoreMode.Replace, paths: [rule]);
        Check(plan.CanApply && plan.Preview.Count == 2, "Replace preview must cover both Shell stores");
        Check(fixture.Apply(plan).Outcome == RestoreOutcome.Committed, "Replace did not commit");

        Check(File.ReadAllBytes(Settings(fixture.Source)).AsSpan().SequenceEqual(File.ReadAllBytes(Settings(fixture.Target))),
            "settings.json schema 1 bytes differ after round-trip");
        var restored = new BackupScheduleStore(fixture.Target).Load();
        Check(restored.Preferences.Enabled && restored.Preferences.IntervalDays == 3 && restored.Preferences.Retention == 7 &&
            restored.Preferences.Components!.SequenceEqual(["Shell", "Kalendar"]), "Backup preferences were not restored");
        Check(restored.Preferences.ExternalDirectory == @"E:\Backup\RadimHub", "Typed external path was not remapped");
        Check(!restored.ExternalConfirmed && restored.Resolve(fixture.Registry.Backups).Schedule.ExternalDirectory is null,
            "Restored external target must require a new local confirmation");
    }

    private static void Merge()
    {
        using var fixture = new Fixture();
        var local = new ShellSettings { Theme = HubTheme.Dark, X = 10, Y = 20, Width = 1000, Height = 700 };
        WriteSettings(fixture.Target, local);
        WriteSchedule(fixture.Target, SourceSchedule, confirm: true);
        WriteSettings(fixture.Source, SourceSettings);
        WriteSchedule(fixture.Source, SourceSchedule, confirm: false);
        byte[] backup = fixture.Export(fixture.Source);

        var open = fixture.Preview(backup, RestoreMode.Merge);
        var conflicts = open.Preview.SelectMany(item => item.Conflicts).Select(item => item.Key.ItemId).ToArray();
        Check(!open.CanApply && conflicts.Length == 2 && conflicts.Contains(ShellTransfer.Appearance) &&
            conflicts.Contains(ShellTransfer.Window), "Different theme and window must be explicit conflicts");
        Check(open.Preview.Single(item => item.TargetId == ShellTransfer.ScheduleTargetId).Changes.Single().Kind ==
            RestoreChangeKind.Preserved, "Identical backup preferences must be preserved");

        var plan = fixture.Preview(backup, RestoreMode.Merge,
            new(new(ShellTransfer.SettingsTargetId, ShellTransfer.Appearance, RestoreConflictKind.Identity), RestoreChoice.UseIncoming),
            new(new(ShellTransfer.SettingsTargetId, ShellTransfer.Window, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        Check(plan.CanApply && fixture.Apply(plan).Outcome == RestoreOutcome.Committed, "Resolved merge did not commit");
        var merged = new ShellSettingsStore(fixture.Target.ShellDirectory).Load().Settings;
        Check(merged == local with { Theme = HubTheme.Light }, "Merge must take the theme and keep the local window");
        Check(new BackupScheduleStore(fixture.Target).Load().ExternalConfirmed, "Preserved preferences keep local consent");

        var empty = new HubPaths(Path.Combine(fixture.Root, "never-opened"));
        using var tasks = new TaskService();
        var planner = new RecoveryLifecycle(new RestoreGate(Path.Combine(fixture.Root, "Recovery-empty")),
            new ComponentRegistry([new ShellComponentProvider(empty)]), [BackupComponentIds.Shell], tasks).Planner;
        var added = planner.Preview(backup, [BackupComponentIds.Shell], RestoreMode.Merge);
        Check(added.CanApply && added.Preview.SelectMany(item => item.Changes).All(item => item.Kind == RestoreChangeKind.Added),
            "Missing local stores accept incoming groups without conflict");
        Check(!Directory.Exists(empty.Root), "Preview created the Shell data root");
        _ = ShellTransfer.Capture(empty);
        Check(!Directory.Exists(empty.Root), "Export created the Shell data root");
    }

    private static void StaleClose()
    {
        using var fixture = new Fixture();
        WriteSettings(fixture.Target, new ShellSettings());
        WriteSchedule(fixture.Target, new SchedulePreferences(), confirm: false);
        var stale = new ShellSettingsStore(fixture.Target.ShellDirectory, fixture.Gate.EnterWriter);
        ShellSettings editorView = stale.Load().Settings;
        var scheduleStore = new BackupScheduleStore(fixture.Target, fixture.Gate.EnterWriter);
        var staleSchedule = scheduleStore.Load();
        WriteSettings(fixture.Source, SourceSettings);
        WriteSchedule(fixture.Source, SourceSchedule, confirm: false);

        var plan = fixture.Preview(fixture.Export(fixture.Source), RestoreMode.Replace);
        Check(fixture.Apply(plan).Outcome == RestoreOutcome.Committed);
        byte[] settings = File.ReadAllBytes(Settings(fixture.Target));
        byte[] schedule = File.ReadAllBytes(Schedule(fixture.Target));

        Check(!stale.Save(editorView, out string? error) && error is not null, "Stale settings must be refused with a reason");
        Throws<DocumentChangedException>(() => scheduleStore.SaveLocal(staleSchedule, new SchedulePreferences()));
        var retired = new ShellSettingsStore(fixture.Target.ShellDirectory);
        retired.Load();
        retired.Retire();
        Check(!retired.Save(editorView, out string? silent) && silent is null, "Retired store must decline silently");
        Check(File.ReadAllBytes(Settings(fixture.Target)).AsSpan().SequenceEqual(settings) &&
            File.ReadAllBytes(Schedule(fixture.Target)).AsSpan().SequenceEqual(schedule), "Restored Shell data changed");
    }

    private static void GateBlocksWriters()
    {
        using var fixture = new Fixture();
        // Writers share the gate (SPB-07E.2); a held exclusive phase refuses them after a short wait.
        var writers = new RestoreGate(RecoveryStartup.LocalRoot(fixture.Target)) { WriterWait = TimeSpan.FromMilliseconds(200) };
        var settings = new ShellSettingsStore(fixture.Target.ShellDirectory, writers.EnterWriter);
        settings.Load();
        var schedule = new BackupScheduleStore(fixture.Target, writers.EnterWriter);
        Check(settings.Save(new ShellSettings(), out _), "Unblocked settings save failed");
        var snapshot = schedule.SaveLocal(schedule.Load(), new SchedulePreferences());
        byte[] before = File.ReadAllBytes(Settings(fixture.Target));
        using (fixture.Gate.EnterExclusive())
        {
            Check(!settings.Save(SourceSettings, out string? error) && error!.Contains("obnovou", StringComparison.Ordinal),
                "Settings save must fail while the gate is held");
            Throws<IOException>(() => schedule.SaveLocal(snapshot, SourceSchedule));
            Check(File.ReadAllBytes(Settings(fixture.Target)).AsSpan().SequenceEqual(before));
        }
        Check(settings.Save(SourceSettings, out _), "Settings save after release failed");
        schedule.SaveLocal(snapshot, SourceSchedule);
    }

    private static async Task SelfWait()
    {
        using var fixture = new Fixture();
        WriteSettings(fixture.Target, new ShellSettings());
        WriteSettings(fixture.Source, SourceSettings);
        WriteSchedule(fixture.Source, SourceSchedule, confirm: false);
        Check(RecoveryStartup.Start(fixture.Lifecycle, () => new object()).Result.Outcome == RestoreOutcome.Clean);
        var plan = fixture.Preview(fixture.Export(fixture.Source), RestoreMode.Replace);
        var editors = new Editors();
        byte[] before = File.ReadAllBytes(Settings(fixture.Target));

        // The former owner "Shell" pauses the controller itself and can only time out.
        Guid shellWork = StartShellWork(fixture.Tasks);
        Exception? selfWait = null;
        Guid wrong = fixture.Tasks.StartTracked(BackupComponentIds.Shell, "controller as Shell", async (token, _) =>
        {
            try { await fixture.Lifecycle.ApplyAsync(plan, plan.ConfirmationHash, editors, TimeSpan.FromMilliseconds(500), token); }
            catch (Exception error) { selfWait = error; }
            return new(WorkState.Completed, "done");
        });
        await fixture.Tasks.WaitForCompletionAsync(wrong);
        await fixture.Tasks.WaitForCompletionAsync(shellWork);
        Check(selfWait is TimeoutException && File.ReadAllBytes(Settings(fixture.Target)).AsSpan().SequenceEqual(before),
            "Test precondition: a Shell-owned controller must time out without change");
        Check(fixture.Lifecycle.CanRestore && !editors.Frozen, "Failed attempt must release the freeze and pause");

        shellWork = StartShellWork(fixture.Tasks);
        RestoreResult? result = null;
        Guid control = fixture.Tasks.StartTracked(RecoveryLifecycle.ControlOwnerId, "Obnovení zálohy", async (token, _) =>
        {
            result = await fixture.Lifecycle.ApplyAsync(plan, plan.ConfirmationHash, editors, TimeSpan.FromSeconds(10), token);
            return RestorePresentation.Outcome(result);
        });
        await fixture.Tasks.WaitForCompletionAsync(control);
        Check(result?.Outcome == RestoreOutcome.Committed, "Controller outside the component ID space must commit");
        Check(fixture.Tasks.Snapshot.Single(item => item.Id == control).State == WorkState.Completed);
        Check(fixture.Tasks.Snapshot.Single(item => item.Id == shellWork).State == WorkState.Canceled, "Real Shell work must be drained");
        Throws<InvalidOperationException>(() => fixture.Tasks.Start(BackupComponentIds.Shell, "late", (_, _) => Task.CompletedTask));
        Check(new ShellSettingsStore(fixture.Target.ShellDirectory).Load().Settings == SourceSettings);
        Check(!ComponentRegistryAccepts(RecoveryLifecycle.ControlOwnerId), "Control owner must stay outside component IDs");
    }

    private static Guid StartShellWork(TaskService tasks) =>
        tasks.Start(BackupComponentIds.Shell, "scheduled backup", (token, _) => Task.Delay(Timeout.Infinite, token));

    private static bool ComponentRegistryAccepts(string id)
    {
        try { _ = new ComponentRegistry([new NamedProvider(id)]); return true; }
        catch (ArgumentException) { return false; }
    }

    private static void PathGuard()
    {
        using var fixture = new Fixture();
        WriteSettings(fixture.Source, SourceSettings);
        WriteSchedule(fixture.Source, SourceSchedule, confirm: false);
        byte[] backup = fixture.Export(fixture.Source);
        WriteSettings(fixture.Target, new ShellSettings());
        string settings = Settings(fixture.Target);
        byte[] before = File.ReadAllBytes(settings);

        // Junction in an ancestor of the live store.
        string link = Path.Combine(fixture.Root, "link");
        Junction(link, fixture.Target.Root);
        try
        {
            var redirected = new HubPaths(link);
            Throws<IOException>(() => PreviewAt(fixture, redirected, backup));
            Throws<IOException>(() => ShellTransfer.Capture(redirected));
            Throws<IOException>(() => new BackupScheduleStore(redirected).Load());
        }
        finally { Directory.Delete(link); }

        // Junction in place of the write-lock sidecar.
        string sidecar = settings + ".write.lock";
        if (File.Exists(sidecar)) File.Delete(sidecar);
        Junction(sidecar, fixture.Root);
        try { Throws<IOException>(() => fixture.Preview(backup, RestoreMode.Replace)); }
        finally { Directory.Delete(sidecar); }

        // Offline document.
        File.SetAttributes(settings, FileAttributes.Offline);
        try { Throws<IOException>(() => fixture.Preview(backup, RestoreMode.Replace)); }
        finally { File.SetAttributes(settings, FileAttributes.Normal); }

        // UNC store is refused lexically without touching the network.
        var clock = Stopwatch.StartNew();
        Throws<IOException>(() => PreviewAt(fixture, new HubPaths(@"\\rh-unreachable-host.invalid\share\RadimHub"), backup));
        Throws<IOException>(() => PreviewAt(fixture, new HubPaths(@"\\?\" + fixture.Target.Root), backup));
        Check(clock.Elapsed < TimeSpan.FromSeconds(1), "UNC refusal must not wait for the network");

        // SUBST alias of a local folder.
        char? drive = Enumerable.Range('M', 'Z' - 'M' + 1).Select(c => (char)c)
            .Cast<char?>().FirstOrDefault(c => !Directory.Exists(c + @":\"));
        if (drive is char letter)
        {
            Subst(letter + ":", fixture.Target.Root);
            try { Throws<IOException>(() => PreviewAt(fixture, new HubPaths(letter + @":\"), backup)); }
            finally { Subst(letter + ":", "/d"); }
            Check(!Directory.Exists(letter + @":\"), "SUBST drive was not removed");
        }
        else throw new InvalidOperationException("No free drive letter for the SUBST check.");

        Check(File.ReadAllBytes(settings).AsSpan().SequenceEqual(before), "Guarded store changed");
        Check(fixture.Preview(backup, RestoreMode.Replace).CanApply, "Regular local store must stay usable");
    }

    private static void HomeLayout()
    {
        // Replace: a non-default layout is exported and restored byte for byte.
        using (var fixture = new Fixture())
        {
            var source = SourceSettings with
            {
                HomeLayout = HomeLayouts.EditorialWorkspace,
                Cards = new(HomeCardStyle.Watermark, HomeCardSize.Compact, 25, true),
                Appearance = new(true, 374, true, true, HomeTextSize.Large, true, true, HomeTextSize.Small, false, false, false)
            };
            WriteSettings(fixture.Source, source);
            WriteSettings(fixture.Target, new ShellSettings());
            byte[] backup = fixture.Export(fixture.Source);
            Check(System.Text.Encoding.UTF8.GetString(backup).Contains("\"editorial-workspace\"", StringComparison.Ordinal),
                "Layout missing in the payload");
            Check(ShellTransfer.Capture(fixture.Source).HomeLayout == HomeLayouts.EditorialWorkspace, "Capture lost the layout");
            var plan = fixture.Preview(backup, RestoreMode.Replace);
            Check(plan.CanApply && fixture.Apply(plan).Outcome == RestoreOutcome.Committed, "Replace with a layout did not commit");
            Check(new ShellSettingsStore(fixture.Target.ShellDirectory).Load().Settings == source, "Restored layout differs");
        }
        // Classic Grid is the default and is not written: such a backup is the same as one of an older build.
        using (var fixture = new Fixture())
        {
            WriteSettings(fixture.Source, SourceSettings with { HomeLayout = HomeLayouts.ClassicGrid });
            byte[] backup = fixture.Export(fixture.Source);
            Check(!System.Text.Encoding.UTF8.GetString(backup).Contains("homeLayout", StringComparison.OrdinalIgnoreCase),
                "Default layout must not be exported");
            Check(ShellTransfer.ToSettings(ShellTransfer.Capture(fixture.Source)) is { HomeLayout: null, Cards: null, Appearance: null },
                "Default appearance must stay implicit");
            // Merge: the layout belongs to the appearance group; a different layout is a conflict, taking it takes both.
            WriteSettings(fixture.Target, SourceSettings with { HomeLayout = HomeLayouts.ApplicationDock });
            var open = fixture.Preview(backup, RestoreMode.Merge);
            var conflicts = open.Preview.SelectMany(item => item.Conflicts).Select(item => item.Key.ItemId).ToArray();
            Check(!open.CanApply && conflicts.SequenceEqual([ShellTransfer.Appearance]), "A different layout must be an appearance conflict");
            var keep = fixture.Preview(backup, RestoreMode.Merge,
                new RestoreResolution(new(ShellTransfer.SettingsTargetId, ShellTransfer.Appearance, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
            Check(keep.CanApply && fixture.Apply(keep).Outcome == RestoreOutcome.Committed, "Merge keeping the local layout failed");
            Check(new ShellSettingsStore(fixture.Target.ShellDirectory).Load().Settings.HomeLayout == HomeLayouts.ApplicationDock,
                "Keeping the local appearance lost the layout");
        }
        // An unknown well-formed ID of a newer build is carried, not rewritten; a malformed one is refused.
        var future = new ShellSettings { HomeLayout = "focus-mode" };
        Check(ShellSettingsStore.Parse(ShellSettingsStore.Serialize(future)) == future, "Unknown layout ID was not kept");
        Check(HomeLayouts.Resolve("focus-mode") == HomeLayouts.ClassicGrid, "Unknown layout must show Classic Grid");
        foreach (string bad in new[] { "", "Classic-Grid", "1grid", "grid_layout", new string('a', 65) })
            Throws<InvalidDataException>(() => ShellSettingsStore.Validate(new ShellSettings { HomeLayout = bad }));
    }

    private static RestorePlan PreviewAt(Fixture fixture, HubPaths paths, byte[] backup)
    {
        using var tasks = new TaskService();
        return new RecoveryLifecycle(fixture.Gate, new ComponentRegistry([new ShellComponentProvider(paths)]),
            [BackupComponentIds.Shell], tasks).Planner.Preview(backup, [BackupComponentIds.Shell], RestoreMode.Replace);
    }

    internal static void Junction(string link, string target) => Command("cmd.exe", "/c", "mklink", "/J", link, target);
    private static void Subst(string drive, string argument) => Command("subst.exe", drive, argument);

    private static void Command(string file, params string[] arguments)
    {
        var start = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        if (!process.WaitForExit(10_000) || process.ExitCode != 0)
            throw new InvalidOperationException(file + " failed in the test fixture.");
    }

    private static string Settings(HubPaths paths) => Path.Combine(paths.ShellDirectory, ShellSettingsStore.FileName);
    private static string Schedule(HubPaths paths) => Path.Combine(paths.ShellDirectory, BackupScheduleStore.FileName);

    private static void WriteSettings(HubPaths paths, ShellSettings settings)
    {
        var store = new ShellSettingsStore(paths.ShellDirectory);
        Check(store.Load().CanSave && store.Save(settings, out _), "Seed settings failed");
    }

    private static void WriteSchedule(HubPaths paths, SchedulePreferences preferences, bool confirm)
    {
        var store = new BackupScheduleStore(paths);
        store.SaveLocal(store.Load(), preferences, confirm);
    }

    private static void Check(bool condition, string message = "Shell component assertion failed.")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private sealed class Fixture : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "rh07b-" + Guid.NewGuid().ToString("N"));
        public HubPaths Source { get; }
        public HubPaths Target { get; }
        public RestoreGate Gate { get; }
        public TaskService Tasks { get; } = new();
        public ComponentRegistry Registry { get; }
        public RecoveryLifecycle Lifecycle { get; }

        public Fixture()
        {
            Source = new(Path.Combine(Root, "source"));
            Target = new(Path.Combine(Root, "target"));
            Directory.CreateDirectory(Target.Root);
            Gate = new(RecoveryStartup.LocalRoot(Target));
            Registry = new([new ShellComponentProvider(Target)]);
            Lifecycle = new(Gate, Registry, [BackupComponentIds.Shell], Tasks, enableRestore: true);
        }

        public byte[] Export(HubPaths paths)
        {
            string path = Path.Combine(Root, $"backup-{Guid.NewGuid():N}.json");
            new BackupEngine(new ComponentRegistry([new ShellComponentProvider(paths)]).Backups).ExportManualAsync(path)
                .GetAwaiter().GetResult();
            return File.ReadAllBytes(path);
        }

        public RestorePlan Preview(byte[] backup, RestoreMode mode, params RestoreResolution[] resolutions) =>
            Lifecycle.Planner.Preview(backup, [BackupComponentIds.Shell], mode, resolutions);

        public RestoreResult Apply(RestorePlan plan) => new RestoreCoordinator(Gate, Lifecycle.Planner).Apply(plan, plan.ConfirmationHash);

        public void Dispose()
        {
            Tasks.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
            Tasks.Dispose();
            Directory.Delete(Root, recursive: true);
        }
    }

    private sealed class Editors : IRestoreEditors, IRestoreEditorFreeze
    {
        public bool Frozen { get; private set; }
        public IRestoreEditorFreeze? TryFreeze(IReadOnlyCollection<string> componentIds)
        {
            Check(componentIds.SequenceEqual([BackupComponentIds.Shell]), "Unexpected frozen components");
            Frozen = true;
            return this;
        }
        public Task<bool> CloseWithoutSavingAsync() => Task.FromResult(true);
        public void Dispose() => Frozen = false;
    }

    private sealed class NamedProvider(string id) : IComponentDataProvider
    {
        public string ComponentId => id;
        public void Register(ComponentData registration) { }
    }
}
