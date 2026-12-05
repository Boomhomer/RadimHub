using System.Diagnostics;
using System.Reflection;
using Microsoft.Data.Sqlite;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static XmlRestoreFixture;
using FeedCatalog = RadimHub.XmlFeeds.FeedCatalog;

/// <summary>
/// SPB-07D.5.2: the lifecycle of XML Feed Explorer around a restore, in a real Shell with the module, a real v15 catalog with
/// history, the XML restore targets and <see cref="RecoveryLifecycle"/> with its coordinator. Runs on the UI thread.
/// </summary>
internal static partial class XmlRestorePlanTests
{
    internal static void RegisterLifecycle(Action<string, Action> run)
    {
        run("SPB-07D.5.2 freezing closes admission, drains every user of the stores and retires the old instance", FreezeDrains);
        run("SPB-07D.5.2 an open modal window refuses the freeze and changes nothing", ModalRefusesFreeze);
        run("SPB-07D.5.2 a committed restore keeps the module closed and its close saves nothing", CommittedStaysClosed);
        run("SPB-07D.5.2 a rolled-back restore opens a new instance over the original data", RolledBackReopens);
        run("SPB-07D.5.2 a blocked restore keeps the module closed", BlockedStaysClosed);
        run("SPB-07D.5.2 a drain over the limit refuses the restore and reopens after the old open ends", SlowDrainRefuses);
    }

    private const string ModuleId = "XmlFeedExplorer";

    private static void FreezeDrains()
    {
        using var env = new Env();
        _ = Local(env);
        string watched = Directory.CreateDirectory(Path.Combine(env.Root, "watched")).FullName;
        string watchedFile = Path.Combine(watched, "feed.xml");
        File.WriteAllText(watchedFile, "<feed/>");
        var watchedFeed = new RadimHub.XmlFeeds.Feed(Id(1301), "Sledovaný feed", [new(Id(1302), SourceKind.File, watchedFile)], []);
        var setup = new FeedCatalog(env.Target);
        setup.SaveFeed(watchedFeed);
        setup.SaveUpdatePolicy(watchedFeed.Id, new(new(IndexMode.Structural), UpdateTrigger.FileChanged, Automatic: true));
        SqliteConnection.ClearAllPools();

        using var host = new LifecycleHost(env);
        var old = host.Open();
        var scheduler = Member<UpdateScheduler>(old, "_scheduler");
        var watchers = Member<System.Collections.IDictionary>(scheduler, "watchers");
        Pump(() => watchers.Count > 0, "The scheduler did not watch the local source.");
        bool pinned = TryPin(host, old);

        // A change the user made just now: its delayed save is accepted work and completes before the drain.
        Click(old, "NavigateTasks");
        Assert(Member<System.Windows.Forms.Timer>(old, "_saveDelay").Enabled, "Navigation did not schedule a save.");
        int attempts = Attempts(env.Target);

        var freeze = host.Module.TryFreezeForRestore() ?? throw new InvalidOperationException("The freeze was refused.");
        Assert(VisibleText(old, ExplorerWorkspace.ClosedForRestore) && !Member<Panel>(old, "_page").Visible,
            "The closed state is not shown at once.");
        Pump(() => freeze.Drained.IsCompleted, "The drain did not finish.");
        Assert(freeze.Drained.IsCompletedSuccessfully, freeze.Drained.Exception?.ToString() ?? "The drain failed.");

        Assert(File.ReadAllText(Path.Combine(env.Target, "workspace.json")).Contains("\"section\":\"Tasks\"", StringComparison.Ordinal),
            "The pending save was lost instead of completed.");
        Assert(host.Tasks.Snapshot.All(job => job.ModuleId != ModuleId || job.State != WorkState.Running), "A module task still runs.");
        foreach (System.Collections.DictionaryEntry entry in watchers)
            Assert(!((FileSystemWatcher)entry.Value!).EnableRaisingEvents, "A source watcher still raises events.");
        File.WriteAllText(watchedFile, "<feed><changed/></feed>");
        Thread.Sleep(600);
        Application.DoEvents();
        SqliteConnection.ClearAllPools();
        Assert(Attempts(env.Target) == attempts, "A source change after the drain recorded an update.");
        Assert(Pins(env.Target) == 0, pinned ? "The search pin was not released." : "A pin remained.");
        using (XmlCatalogCoordination(env.Target)) { }
        foreach (string file in Directory.GetFiles(env.Target, "*", SearchOption.AllDirectories))
            using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }

        // Admission is closed and the old instance can neither read nor write its stores again.
        var operations = Member<object>(old, "_operations");
        var run = operations.GetType().GetMethod("Change")!;
        Assert(Throws(() => run.Invoke(operations, ["late", (Action<UpdateScheduler>)(_ => { })])) is OperationCanceledException,
            "The old instance accepted a new operation.");
        Assert(scheduler.Catalog.IsRetired && Failure(() => scheduler.Catalog.SaveGroup(new(Id(1303), "Pozdní"))) == "CatalogRetired",
            "The old catalog instance still writes.");
        byte[] workspace = File.ReadAllBytes(Path.Combine(env.Target, "workspace.json"));
        var settings = Member<object>(old, "_settings");
        Assert(settings.GetType().GetMethod("Save")!.Invoke(settings, [ExplorerSection.Library, null, null, null]) is null &&
            File.ReadAllBytes(Path.Combine(env.Target, "workspace.json")).SequenceEqual(workspace), "The old settings store still saves.");
        Assert(host.Shutdown() && File.ReadAllBytes(Path.Combine(env.Target, "workspace.json")).SequenceEqual(workspace),
            "Shutdown of the frozen module wrote its settings.");
        freeze.Dispose();
        Pump(() => true);
        Assert(ReferenceEquals(host.Module.Screen, old), "A module that is shutting down reopened.");
    }

    private static void ModalRefusesFreeze()
    {
        using var env = new Env();
        _ = Local(env);
        using var host = new LifecycleHost(env);
        var view = host.Open();
        string content = FeedCatalog.ContentHash(Snapshot(env.Target)), marker = Snapshot(env.Target).Marker!.ToString();
        byte[] workspace = File.ReadAllBytes(Path.Combine(env.Target, "workspace.json"));
        using var dialog = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-2000, -2000) };
        XmlFeedExplorerModule.XmlRestoreFreeze? refused = null;
        dialog.Shown += (_, _) =>
        {
            refused = host.Module.TryFreezeForRestore();
            dialog.Close();
        };
        dialog.ShowDialog(host.Shell);
        Assert(refused is null, "An open modal window did not refuse the freeze.");
        Assert(Member<UpdateScheduler?>(view, "_scheduler") is { Catalog.IsRetired: false } && !VisibleText(view, ExplorerWorkspace.ClosedForRestore),
            "The refusal changed the module.");
        Assert(FeedCatalog.ContentHash(Snapshot(env.Target)) == content && Snapshot(env.Target).Marker!.ToString() == marker &&
            File.ReadAllBytes(Path.Combine(env.Target, "workspace.json")).SequenceEqual(workspace), "The refusal changed the stores.");
        using var freeze = host.Module.TryFreezeForRestore();
        Assert(freeze is not null, "The freeze is refused after the dialog closed.");
    }

    private static void CommittedStaysClosed()
    {
        using var env = new Env();
        var (backup, _) = Local(env);
        using var host = new LifecycleHost(env);
        var old = host.Open();
        var lifecycle = host.Lifecycle();
        var plan = host.Plan(lifecycle, backup);
        int tasks = host.Tasks.Snapshot.Count(job => job.ModuleId == ModuleId);

        var result = host.Apply(lifecycle, plan);
        Assert(result.Outcome == RestoreOutcome.Committed, result.Failure?.ToString() ?? result.Outcome.ToString());
        Assert(Snapshot(env.Target).Marker?.Operation == result.OperationId, "The restore did not reach the catalog.");
        Pump(() => true);
        Assert(ReferenceEquals(host.Module.Screen, old) && VisibleText(old, ExplorerWorkspace.ClosedForRestore) &&
            Member<UpdateScheduler>(old, "_scheduler").Catalog.IsRetired, "The old instance did not stay closed.");
        Assert(host.Tasks.Snapshot.Count(job => job.ModuleId == ModuleId) == tasks, "The module started new work after the commit.");
        Assert(Throws(() => host.Tasks.Start(ModuleId, "late", (_, _) => Task.CompletedTask)) is InvalidOperationException,
            "Module tasks were resumed after the commit.");
        SqliteConnection.ClearAllPools();
        string[] restored = env.Files(env.Target);

        // The controlled close for the restart closes the Shell through the module's no-save path.
        var close = lifecycle.CloseForRestartAsync();
        Pump(() => close.IsCompleted, "The close for restart did not finish.");
        Assert(close.Result && host.Shell.IsDisposed, "The close for restart failed.");
        SqliteConnection.ClearAllPools();
        Assert(env.Files(env.Target).SequenceEqual(restored), "The old instance wrote after the committed restore.");

        // A new process opens the restored stores normally.
        using var next = new LifecycleHost(env);
        Assert(Member<UpdateScheduler>(next.Open(), "_scheduler").Catalog is { IsRetired: false }, "The restored catalog did not open.");
    }

    private static void RolledBackReopens()
    {
        using var env = new Env();
        var (backup, _) = Local(env);
        using var host = new LifecycleHost(env, workspace: target => new FailingTarget(target, failApply: true));
        var old = host.Open();
        var oldScheduler = Member<UpdateScheduler>(old, "_scheduler");
        var lifecycle = host.Lifecycle();
        var plan = host.Plan(lifecycle, backup);
        string content = FeedCatalog.ContentHash(Snapshot(env.Target));
        byte[] workspace = File.ReadAllBytes(Path.Combine(env.Target, "workspace.json"));
        int tasks = host.Tasks.Snapshot.Count(job => job.ModuleId == ModuleId);

        var result = host.Apply(lifecycle, plan);
        Assert(result.Outcome == RestoreOutcome.RolledBack, result.Failure?.ToString() ?? result.Outcome.ToString());
        Pump(() => !ReferenceEquals(host.Module.Screen, old), "No new instance replaced the closed one.");
        Assert(old.IsDisposed && oldScheduler.Catalog.IsRetired, "The old instance was not retired and disposed.");
        var reopened = (Control)host.Module.Screen;
        host.Shell.OpenModule(ModuleId);
        Pump(() => Member<UpdateScheduler?>(reopened, "_scheduler") is not null, "The new instance did not open the catalog.");
        Assert(!VisibleText(reopened, ExplorerWorkspace.ClosedForRestore) && Member<Panel>(reopened, "_page").Visible,
            "The new instance is not usable.");
        Assert(host.Tasks.Snapshot.Count(job => job.ModuleId == ModuleId) == tasks + 1, "The new instance did not open through a module task.");
        Assert(FeedCatalog.ContentHash(Snapshot(env.Target)) == content &&
            File.ReadAllBytes(Path.Combine(env.Target, "workspace.json")).SequenceEqual(workspace), "The rollback did not return the original data.");
    }

    private static void BlockedStaysClosed()
    {
        using var env = new Env();
        var (backup, _) = Local(env);
        using var host = new LifecycleHost(env, catalog: target => new FailingTarget(target, failRestore: true),
            workspace: target => new FailingTarget(target, failApply: true));
        var old = host.Open();
        var lifecycle = host.Lifecycle();
        var plan = host.Plan(lifecycle, backup);
        int tasks = host.Tasks.Snapshot.Count(job => job.ModuleId == ModuleId);

        var result = host.Apply(lifecycle, plan);
        Assert(result.Outcome == RestoreOutcome.Blocked, result.Failure?.ToString() ?? result.Outcome.ToString());
        Pump(() => true);
        Thread.Sleep(300);
        Pump(() => true);
        Assert(ReferenceEquals(host.Module.Screen, old) && VisibleText(old, ExplorerWorkspace.ClosedForRestore) &&
            Member<UpdateScheduler>(old, "_scheduler").Catalog.IsRetired, "The module reopened after a blocked restore.");
        Assert(host.Tasks.Snapshot.Count(job => job.ModuleId == ModuleId) == tasks && !lifecycle.CanRestore,
            "Work or a new restore is possible after a blocked restore.");
        Assert(Throws(() => lifecycle.EnterWriter()) is IOException, "Writers are not blocked.");
    }

    private static void SlowDrainRefuses()
    {
        using var env = new Env();
        var (backup, _) = Local(env);
        using var host = new LifecycleHost(env);
        var lifecycle = host.Lifecycle();
        var plan = host.Plan(lifecycle, backup);
        string marker = Snapshot(env.Target).Marker!.ToString();
        string[] entries = Directory.GetFileSystemEntries(env.Gate);

        // An open that waits for a foreign writer: the drain must wait for it and cannot finish within the limit.
        var writer = Open(env.Target);
        var lease = writer.BeginTransaction();
        host.Shell.OpenModule(ModuleId);
        var old = (Control)host.Module.Screen;
        Pump(() => host.Tasks.Snapshot.Any(job => job.ModuleId == ModuleId && job.State == WorkState.Running), "The open did not start.");
        Exception? refused = null;
        var apply = lifecycle.ApplyAsync(plan, plan.ConfirmationHash, host.Editors, TimeSpan.FromSeconds(1));
        Pump(() => apply.IsCompleted, "The restore did not give up.");
        try { apply.GetAwaiter().GetResult(); }
        catch (Exception error) { refused = error; }
        Assert(refused is TimeoutException, "The restore did not refuse the undrained module: " + refused);
        Assert(ReferenceEquals(host.Module.Screen, old) && VisibleText(old, ExplorerWorkspace.ClosedForRestore),
            "The module reopened before the old instance released its stores.");
        Assert(Snapshot(env.Target).Marker!.ToString() == marker &&
            Directory.GetFileSystemEntries(env.Gate).SequenceEqual(entries), "The refused restore changed data or recovery state.");

        lease.Rollback();
        lease.Dispose();
        writer.Dispose();
        Pump(() => !ReferenceEquals(host.Module.Screen, old), "No new instance replaced the closed one.");
        var reopened = (Control)host.Module.Screen;
        host.Shell.OpenModule(ModuleId);
        Pump(() => Member<UpdateScheduler?>(reopened, "_scheduler") is not null, "The new instance did not open the catalog.");
        Assert(lifecycle.CanRestore, "The refused restore blocked later restores.");
    }

    private static int Attempts(string module) => Count(module, "SELECT count(*) FROM UpdateAttempts");
    private static int Pins(string module) => Count(module, "SELECT count(*) FROM GenerationPins");

    private static int Count(string module, string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = CatalogFile(module), Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt32(command.ExecuteScalar());
    }

    // The three coordination locks of the XML module, taken without waiting like the coordinator does.
    private static IDisposable XmlCoordinationLocks(string module)
    {
        var locks = new List<FileStream>();
        try
        {
            foreach (string name in new[] { "updates.lock", "acquisition.lock", "index-writer.lock" })
                locks.Add(new FileStream(Path.Combine(module, "staging", name), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
            return new Locks(locks);
        }
        catch
        {
            foreach (var held in locks) held.Dispose();
            throw;
        }
    }

    private static IDisposable XmlCatalogCoordination(string module) => XmlCoordinationLocks(module);

    private sealed class Locks(List<FileStream> locks) : IDisposable
    {
        public void Dispose() { foreach (var held in locks) held.Dispose(); }
    }

    // Runs a search in the Search section so the module holds a generation pin, when the fixture's generation allows it.
    private static bool TryPin(LifecycleHost host, Control view)
    {
        Click(view, "NavigateSearch");
        var input = Find<TextBox>(view, "SearchText");
        Pump(() => Member<object>(view, "_operations").GetType().GetProperty("Scheduler")!.GetValue(Member<object>(view, "_operations")) is not null);
        input.Text = "x";
        Click(view, "SearchRun");
        var time = Stopwatch.StartNew();
        while (time.Elapsed < TimeSpan.FromSeconds(10))
        {
            if (Pins(host.Env.Target) > 0) return true;
            Application.DoEvents();
            Thread.Sleep(20);
        }
        Console.WriteLine("NOTE: the synthetic generation gave no search pin; the pin check covers an empty pin table.");
        return false;
    }

    private static T Member<T>(object target, string name)
    {
        for (var type = target.GetType(); type is not null; type = type.BaseType)
            if (type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) is { } field)
                return (T)field.GetValue(target)!;
        throw new MissingFieldException(target.GetType().Name, name);
    }

    private static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>()
        .SelectMany(child => new[] { child }.Concat(Descendants(child)));
    private static T Find<T>(Control parent, string name) where T : Control => (T)Descendants(parent).First(control => control.Name == name);
    private static void Click(Control parent, string name) => Find<Button>(parent, name).PerformClick();
    private static bool VisibleText(Control parent, string text) =>
        Descendants(parent).Any(control => control.Text == text && control.Visible && control.Parent is { Visible: true });

    private static Exception? Throws(Action action)
    {
        try { action(); return null; }
        catch (TargetInvocationException error) { return error.InnerException; }
        catch (Exception error) { return error; }
    }

    private static void Pump(Func<bool> condition, string message = "UI timeout")
    {
        var time = Stopwatch.StartNew();
        while (!condition())
        {
            if (time.Elapsed >= TimeSpan.FromSeconds(60)) throw new TimeoutException(message);
            Application.DoEvents();
            Thread.Sleep(5);
        }
        Application.DoEvents();
    }

    /// <summary>A Shell with only XML Feed Explorer over the isolated RadimHub root of <see cref="Env"/>.</summary>
    private sealed class LifecycleHost : IDisposable
    {
        private readonly Func<IRestoreTarget, IRestoreTarget> _catalog, _workspace;

        internal LifecycleHost(Env env, Func<IRestoreTarget, IRestoreTarget>? catalog = null, Func<IRestoreTarget, IRestoreTarget>? workspace = null)
            : this(env, null, catalog, workspace) { }

        internal LifecycleHost(Env env, XmlFeedExplorerModule? module, Func<IRestoreTarget, IRestoreTarget>? catalog = null,
            Func<IRestoreTarget, IRestoreTarget>? workspace = null)
        {
            Env = env;
            Module = module ?? new();
            _catalog = catalog ?? (target => target);
            _workspace = workspace ?? (target => target);
            var paths = new HubPaths(env.Hub);
            Shell = new MainForm(new ModuleHost([Module], paths, Tasks), Tasks, new ShellSettingsStore(paths.ShellDirectory))
                { StartPosition = FormStartPosition.Manual, Location = new(20, 20) };
            Shell.Show();
            Application.DoEvents();
            Editors = new XmlEditors(Module, async () =>
            {
                Shell.Close();
                while (!Shell.IsDisposed) await Task.Delay(10);
                return true;
            });
        }

        internal Env Env { get; }
        internal TaskService Tasks { get; } = new();
        internal XmlFeedExplorerModule Module { get; }
        internal MainForm Shell { get; }
        internal IRestoreEditors Editors { get; }

        internal Control Open()
        {
            Shell.OpenModule(ModuleId);
            var view = (Control)Module.Screen;
            Pump(() => Member<UpdateScheduler?>(view, "_scheduler") is not null, "The catalog did not open.");
            Settle(view);
            return view;
        }

        // No pending save: a later flush would change the workspace the plan is bound to.
        internal static void Settle(Control view)
        {
            Pump(() => !Member<System.Windows.Forms.Timer>(view, "_saveDelay").Enabled && Member<Task>(view, "_settingsWork").IsCompleted &&
                Member<Task>(view, "_refresh").IsCompleted, "The module did not settle.");
            Thread.Sleep(400);
            Pump(() => !Member<System.Windows.Forms.Timer>(view, "_saveDelay").Enabled && Member<Task>(view, "_settingsWork").IsCompleted);
        }

        internal RecoveryLifecycle Lifecycle()
        {
            var (planner, targets) = XmlFeedExplorerRestore.Create(Env.Target, Env.ProtectedRoots);
            var registry = new ComponentRegistry([new Provider(Env.Target, planner, [_catalog(targets[0]), _workspace(targets[1])])]);
            var lifecycle = new RecoveryLifecycle(new RestoreGate(Env.Gate), registry, [BackupComponentIds.XmlFeedExplorer], Tasks,
                enableRestore: true);
            var (start, _) = RecoveryStartup.Start(lifecycle, () => new object());
            Assert(start.Outcome == RestoreOutcome.Clean, "Startup recovery is not clean.");
            return lifecycle;
        }

        internal RestorePlan Plan(RecoveryLifecycle lifecycle, byte[] backup)
        {
            var decisions = Resolve(Env, backup, RestoreMode.Merge, conflict => new(conflict.Key, RestoreChoice.KeepLocal)).Decisions;
            var plan = lifecycle.Planner.Preview(backup, [BackupComponentIds.XmlFeedExplorer], RestoreMode.Merge, decisions, null);
            Assert(plan.CanApply && plan.Steps.Length == 2, "The plan is not confirmable for both stores.");
            return plan;
        }

        internal RestoreResult Apply(RecoveryLifecycle lifecycle, RestorePlan plan)
        {
            var apply = lifecycle.ApplyAsync(plan, plan.ConfirmationHash, Editors, TimeSpan.FromSeconds(30));
            Pump(() => apply.IsCompleted, "The restore did not finish.");
            return apply.GetAwaiter().GetResult();
        }

        internal bool Shutdown()
        {
            var stop = Module.ShutdownAsync(CancellationToken.None);
            Pump(() => stop.IsCompleted, "The module did not shut down.");
            return stop.IsCompletedSuccessfully;
        }

        public void Dispose()
        {
            if (!Shell.IsDisposed)
            {
                Shell.Close();
                Pump(() => Shell.IsDisposed, "The Shell did not close.");
            }
            SqliteConnection.ClearAllPools();
        }
    }

    private sealed class Provider(string module, XmlRestorePlanner planner, IRestoreTarget[] targets) : IComponentDataProvider
    {
        public string ComponentId => BackupComponentIds.XmlFeedExplorer;
        public void Register(ComponentData registration)
        {
            registration.AddBackup(XmlFeedExplorerBackup.Create(module));
            registration.AddRestorePlanner(planner);
            foreach (var target in targets) registration.AddRestore(target);
        }
    }

    // The Shell composite of SPB-07E in miniature: XML Feed Explorer as the only frozen editor.
    private sealed class XmlEditors(XmlFeedExplorerModule module, Func<Task<bool>> close) : IRestoreEditors
    {
        public IRestoreEditorFreeze? TryFreeze(IReadOnlyCollection<string> componentIds)
        {
            Assert(componentIds.SequenceEqual([BackupComponentIds.XmlFeedExplorer]), "Unexpected frozen components.");
            return module.TryFreezeForRestore() is { } freeze ? new Freeze(freeze, close) : null;
        }

        private sealed class Freeze(XmlFeedExplorerModule.XmlRestoreFreeze inner, Func<Task<bool>> close) : IRestoreEditorFreeze
        {
            public Task Drained => inner.Drained;
            public Task<bool> CloseWithoutSavingAsync() => close();
            public void Dispose() => inner.Dispose();
        }
    }

    /// <summary>A real XML target whose application or rollback fails once, to reach RolledBack and Blocked.</summary>
    private sealed class FailingTarget(IRestoreTarget inner, bool failApply = false, bool failRestore = false) : IRestoreTarget, IRestoreCapacity
    {
        public string ComponentId => inner.ComponentId;
        public string TargetId => inner.TargetId;
        public string StorageIdentity => inner.StorageIdentity;
        public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths) =>
            inner.Plan(input, mode, resolutions, paths);
        public RestoreRevision ReadRevision() => inner.ReadRevision();
        public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) => inner.ExpectedRevision(candidate, operationId);
        public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId, CancellationToken token) =>
            inner.ExpectedRevision(candidate, original, operationId, token);
        public IDisposable? AcquireCoordination(RestoreRevision original) => inner.AcquireCoordination(original);
        public IDisposable? AcquireApplyCoordination(ReadOnlyMemory<byte> candidate, RestoreRevision original) =>
            inner.AcquireApplyCoordination(candidate, original);
        public IDisposable? AcquireRecoveryCoordination(RestoreRevision original, RestoreRevision expected) =>
            inner.AcquireRecoveryCoordination(original, expected);
        public bool IsTransientRecoveryError(Exception error) => inner.IsTransientRecoveryError(error);
        public long Preflight(ReadOnlyMemory<byte> candidate) => inner.Preflight(candidate);
        public IReadOnlyList<CapacityDemand> DataDemands(ReadOnlyMemory<byte> candidate) =>
            inner is IRestoreCapacity capacity ? capacity.DataDemands(candidate) : [];
        public void CreateRecoveryCopy(string path) => inner.CreateRecoveryCopy(path);
        public void VerifyRecoveryCopy(string path, RestoreRevision original) => inner.VerifyRecoveryCopy(path, original);
        public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId) =>
            Apply(candidate, original, inner.ExpectedRevision(candidate, operationId), operationId, CancellationToken.None);
        public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, RestoreRevision expected, Guid operationId, CancellationToken token)
        {
            if (failApply) throw new InvalidOperationException("Injected application failure.");
            inner.Apply(candidate, original, expected, operationId, token);
        }
        public void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original)
        {
            if (failRestore) throw new InvalidOperationException("Injected rollback failure.");
            inner.RestoreOriginal(copy, expected, original);
        }
        public void VerifyRollbackTarget(RestoreRevision expected, RestoreRevision original, Guid operationId) =>
            inner.VerifyRollbackTarget(expected, original, operationId);
        public void VerifyRestoredOriginal(VerifiedRecoveryCopy copy, RestoreRevision original) => inner.VerifyRestoredOriginal(copy, original);
        public void VerifyRestoredAbsence(RestoreRevision expected, Guid operationId) => inner.VerifyRestoredAbsence(expected, operationId);
    }
}
