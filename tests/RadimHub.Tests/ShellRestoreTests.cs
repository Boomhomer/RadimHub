using System.Diagnostics;
using System.Reflection;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;

/// <summary>
/// SPB-07E.4: the production restore through the Settings of the real Shell over an isolated root. The recovery lifecycle
/// freezes the modules, guards unsaved drafts, and after a commit closes the Shell without saving for the controlled
/// restart. Runs on the UI thread.
/// </summary>
internal static partial class XmlRestorePlanTests
{
    private static string? _restoreShots;

    internal static void RegisterRestore(Action<string, Action> run, string testExecutable, string? screenshots = null)
    {
        _restoreShots = screenshots;
        run("SPB-07E.4 a committed restore through the production UI closes the Shell without stale writes for the restart",
            CommittedRestart);
        run("SPB-07E.4 an unsaved draft of an unaffected module refuses the restore, keeps the draft and allows a retry",
            DraftRefusesRestore);
        run("SPB-07E.4 a rolled back restore releases every module, which writes again at once", RolledBackRestore);
        run("AR-05A-FIX RV-01 an unsaved draft of Archivist refuses the restore, a rollback releases it and a commit keeps its catalogue",
            ArchivistDraftRestore);
        run("RN-02.1 a module whose release failed refuses every restore before anything freezes and asks for a restart",
            FaultedModuleRefusesRestore);
        run("SPB-07E.4 a blocked restore keeps every writer closed and the next start recovers before editors",
            () => UnresolvedRestore(new IOException("fixture undo failure"), RestoreOutcome.Blocked));
        run("SPB-07E.4 a deferred restore keeps every writer closed and the next start recovers before editors",
            () => UnresolvedRestore(new IOException("fixture sharing violation") { HResult = unchecked((int)0x80070020) }, RestoreOutcome.Deferred));
        run("SPB-07E N1 a pending XML workspace change survives a restore that is not applied", XmlWorkspaceChangeSurvives);
        run("SPB-07E N1 an Image Converter change between preview and apply is saved when the restore does not touch it",
            ConverterChangeAfterPreview);
        run("SPB-07E.7 the successor waits for its exact predecessor before it claims the single instance",
            () => SuccessorWaits(testExecutable));
    }

    private static readonly DateOnly NoteDay = new(2026, 12, 7);

    // The composed Shell with an isolated Rozcestník; the modules are those the composition created.
    private sealed class Composed : IDisposable
    {
        internal Composed(Env env)
        {
            Paths = new HubPaths(env.Hub);
            Composition = ShellComposition.Start(Paths, RozcestnikFile(env));
            Shell = Composition.CreateShell(new RozcestnikModule(RozcestnikFile(env), Composition.Lifecycle.EnterWriter));
            // The Shell's own store: a second instance would meet a revision conflict when the Shell saves on close.
            Settings = Member<ShellSettingsStore>(Shell, "_settingsStore");
            Shell.StartPosition = FormStartPosition.Manual;
            Shell.Location = new(20, 20);
            Shell.Show();
            Application.DoEvents();
            var modules = Member<Dictionary<string, IModule>>(Member<ModuleHost>(Shell, "_host"), "_modules");
            Kalendar = (KalendarModule)modules[BackupComponentIds.Kalendar];
            Image = (ImageConverterModule)modules[BackupComponentIds.ImageConverter];
            Xml = (XmlFeedExplorerModule)modules[BackupComponentIds.XmlFeedExplorer];
        }

        internal HubPaths Paths { get; }
        internal ShellComposition Composition { get; }
        internal ShellSettingsStore Settings { get; }
        internal MainForm Shell { get; }
        internal KalendarModule Kalendar { get; }
        internal ImageConverterModule Image { get; }
        internal XmlFeedExplorerModule Xml { get; }

        internal ConverterWorkspace Converter()
        {
            Shell.OpenModule(BackupComponentIds.ImageConverter);
            var converter = Member<ConverterWorkspace>(Image, "_screen");
            Pump(() => Named<TrackBar>(converter, "Quality").Enabled, "Image Converter did not open.");
            return converter;
        }

        internal byte[]? ImageBytes() => File.Exists(ImageFile) ? File.ReadAllBytes(ImageFile) : null;
        internal string CalendarFile => Path.Combine(Paths.ModuleDirectory(BackupComponentIds.Kalendar), "calendar.json");
        internal string ImageFile => Path.Combine(Paths.ModuleDirectory(BackupComponentIds.ImageConverter), ConverterSettingsStore.FileName);

        internal CalendarBook Book()
        {
            Shell.OpenModule(BackupComponentIds.Kalendar);
            return Kalendar.Workspace!.Book;
        }

        // SPB-V2-CLEANUP: a manual V2 archive in the private V2 folder, as the Ruční záloha tab creates it.
        internal string Export(params string[] components)
        {
            var v2 = Composition.V2!;
            var review = v2.InspectSelection(components);
            var publication = Task.Run(() => v2.Publish(review, true, null));
            Pump(() => publication.IsCompleted, "The V2 backup did not finish.");
            Assert(publication.Result.State == V2PublicationState.Verified, "The V2 backup was not verified: " + publication.Result.State);
            return review.File;
        }

        internal HubTheme StoredTheme() => new ShellSettingsStore(Paths.ShellDirectory).Load().Settings.Theme;

        public void Dispose()
        {
            if (!Shell.IsDisposed)
            {
                Shell.Close();
                Pump(() => Shell.IsDisposed, "The Shell did not close.");
            }
        }
    }

    // The restore page of the production Shell as the user sees it, for the visual check of its messages.
    private static void Snap(MainForm shell, string name)
    {
        if (_restoreShots is null) return;
        Directory.CreateDirectory(_restoreShots);
        var status = Named<Label>(Restore(shell), "restoreStatus");
        for (Control? parent = status.Parent; parent is not null; parent = parent.Parent)
            if (parent is ScrollableControl { AutoScroll: true } scroll) { scroll.ScrollControlIntoView(status); break; }
        ShellUiTests.Capture(shell, Path.Combine(_restoreShots, name + ".png"));
    }

    private static IEnumerable<Control> Tree(Control root) => root.Controls.Cast<Control>().SelectMany(child => Tree(child).Prepend(child));
    private static T Named<T>(Control root, string name) where T : Control => Tree(root).OfType<T>().Single(control => control.Name == name);
    // SPB-V2-CLEANUP: the restore runs through the Obnova tab (V2) of Settings › Zálohování.
    private static RestorePage Restore(Control shell) => Tree(shell).OfType<RestorePage>().Single();
    private static string RestoreStatus(Control shell)
    {
        var page = shell as RestorePage ?? Tree(shell).OfType<RestorePage>().SingleOrDefault();
        return page is null ? "" : Named<Label>(page, "restoreStatus").Text;
    }

    private static void Press(Control shell, string name)
    {
        var button = Named<HubButton>(shell, name);
        Assert(button.Enabled && button.Visible, $"{name} is unavailable: {RestoreStatus(shell)}");
        button.PerformClick();
        Application.DoEvents();
    }

    // Settings › Zálohování › Obnova, then verify the archive and prepare the preview of the selected mode.
    private static void PreviewRestore(MainForm shell, string backup, RestoreMode mode)
    {
        if (!Tree(shell).Any(control => control.Name == "SettingsWorkspace" && control.Visible))
            typeof(MainForm).GetMethod("ShowSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(shell, null);
        Press(shell, "SettingsSection4");
        Named<TabControl>(shell, "SettingsBackupTabs").SelectedIndex = 2;
        Application.DoEvents();
        var page = Restore(shell);
        page.Reload();
        Pump(() => page.Scanning.IsCompleted, "The archives were not listed.");
        var archives = Named<ComboBox>(page, "archives");
        archives.SelectedItem = archives.Items.Cast<ArchiveEntry>().Single(item => Path.GetFileName(item.File) == Path.GetFileName(backup));
        Application.DoEvents();
        // SET-09: choosing an archive verifies it; the test starts the same step directly.
        _ = page.Verify();
        Pump(() => Named<HubButton>(page, "preview").Enabled, "The backup was not verified: " + RestoreStatus(shell));
        Named<ComboBox>(page, "mode").SelectedIndex = mode == RestoreMode.Replace ? 1 : 0;
        Application.DoEvents();
        var confirm = Named<CheckBox>(page, "confirm");
        var status = Named<Label>(page, "restoreStatus");
        Press(page, "preview");
        Pump(() => confirm.Visible || page.IsDisposed || status.Text.Length > 0 && !status.Text.EndsWith('…'),
            "The preview was not prepared: " + status.Text);
        Assert(confirm.Visible, $"The preview was not prepared (disposed={page.IsDisposed}): {status.Text} | " +
            Named<Label>(page, "plan").Text);
    }

    private static void ConfirmAndApply(MainForm shell)
    {
        var page = Restore(shell);
        Named<CheckBox>(page, "confirm").Checked = true;
        Application.DoEvents();
        Press(page, "apply");
    }

    private static void CommittedRestart()
    {
        using var env = new Env();
        using var c = new Composed(env);
        Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Light }, out string? error), "The Shell settings were not seeded: " + error);
        Assert(c.Book().Add("Původní poznámka", NoteDay, null, NoteKind.Jine).Success, "The note was not seeded.");
        string backup = c.Export(BackupComponentIds.Shell, BackupComponentIds.Kalendar);

        // Later work of the old instance: a note, another theme and an unsaved working setting of an unaffected module.
        Assert(c.Book().Add("Pozdější poznámka", NoteDay, null, NoteKind.Jine).Success, "The later note was not written.");
        Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Dark }, out error), "The later theme was not written: " + error);
        c.Shell.SetTheme(HubTheme.Dark);
        c.Shell.OpenModule(BackupComponentIds.ImageConverter);
        var converter = Member<ConverterWorkspace>(c.Image, "_screen");
        Pump(() => Named<TrackBar>(converter, "Quality").Enabled, "Image Converter did not open.");
        byte[]? imageBefore = File.Exists(c.ImageFile) ? File.ReadAllBytes(c.ImageFile) : null;
        var quality = Named<TrackBar>(converter, "Quality");
        quality.Value = quality.Value == 37 ? 38 : 37;
        Application.DoEvents();

        PreviewRestore(c.Shell, backup, RestoreMode.Replace);
        // The preview saved the unaffected module's working draft while writers were still allowed.
        Assert(File.Exists(c.ImageFile) && (imageBefore is null || !File.ReadAllBytes(c.ImageFile).AsSpan().SequenceEqual(imageBefore)),
            "Preparing the preview did not save the working settings of Image Converter.");
        byte[] imageSaved = File.ReadAllBytes(c.ImageFile);
        var reports = new List<string>();
        var label = Named<Label>(Restore(c.Shell), "restoreStatus");
        label.TextChanged += (_, _) => reports.Add(label.Text);
        ConfirmAndApply(c.Shell);
        Pump(() => c.Shell.IsDisposed, "The Shell did not close for the restart: " + string.Join(" | ", reports));
        Assert(reports.Any(text => text.StartsWith("Obnova dat byla dokončena.", StringComparison.Ordinal) && text.Contains("restartuje", StringComparison.Ordinal)),
            "The commit and the restart were not announced: " + string.Join(" | ", reports));
        Assert(c.Composition.RestartRequested, "The successor was not requested.");
        // The restart retired the Shell store before closing: the old window neither wrote nor reported a blocked save.
        Assert(Member<bool>(c.Settings, "_retired"), "The Shell store was not retired before the restart close.");

        // The old instance wrote nothing over the restored data while closing.
        Assert(c.StoredTheme() == HubTheme.Light, "The old Shell wrote its theme over the restored settings.");
        string calendar = File.ReadAllText(c.CalendarFile);
        Assert(calendar.Contains("Původní poznámka", StringComparison.Ordinal) && !calendar.Contains("Pozdější poznámka", StringComparison.Ordinal),
            "The calendar was not restored or the old instance wrote over it.");
        Assert(File.ReadAllBytes(c.ImageFile).AsSpan().SequenceEqual(imageSaved), "The unaffected module wrote after the restore.");
        Assert(Throws(() => c.Composition.Lifecycle.EnterWriter().Dispose()) is IOException, "The old lifecycle lets writers in.");

        // The successor starts clean over the restored data.
        var next = ShellComposition.Start(c.Paths, RozcestnikFile(env));
        try
        {
            Assert(next.Startup.Outcome == RestoreOutcome.Clean && next.CanOpenEditors, "The next start is not clean: " + next.Startup.Outcome);
            using (next.Lifecycle.EnterWriter()) { }
        }
        finally { next.Tasks.Dispose(); }
    }

    private static void DraftRefusesRestore()
    {
        using var env = new Env();
        using var c = new Composed(env);
        Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Light }, out _), "The Shell settings were not seeded.");
        Assert(c.Book().Add("Uložená poznámka", NoteDay, null, NoteKind.Jine).Success, "The note was not seeded.");
        string backup = c.Export(BackupComponentIds.Shell);
        Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Dark }, out _), "The later theme was not written.");
        byte[] calendar = File.ReadAllBytes(c.CalendarFile);

        PreviewRestore(c.Shell, backup, RestoreMode.Replace);
        // Kalendář is not restored, but a commit restarts RadimHub and would discard the note being written.
        var workspace = c.Kalendar.Workspace!;
        workspace.OpenNew(workspace.Week.Monday);
        workspace.Editor.TextField.Text = "Rozepsaná poznámka";
        Assert(workspace.Editor.Active, "The draft was not opened.");
        ConfirmAndApply(c.Shell);
        Pump(() => RestoreStatus(c.Shell).Contains("Obnova se nezahájila", StringComparison.Ordinal), "The draft did not refuse the restore.");
        Assert(RestoreStatus(c.Shell).Contains("Calendar má rozepsanou poznámku", StringComparison.Ordinal),
            "The refusal does not say what to resolve: " + RestoreStatus(c.Shell));
        Assert(!c.Shell.IsDisposed && !c.Composition.RestartRequested && c.Composition.Lifecycle.CanRestore,
            "The refused restore changed the Shell state.");
        Snap(c.Shell, "production-restore-refused");
        var refusal = c.Composition.Tasks.Snapshot.Last(job => job.Name == "Obnova dat V2");
        Assert(refusal.State is WorkState.Canceled or WorkState.Failed,
            "The task and the wizard report the refusal differently.");
        Assert(workspace.Editor.Active && workspace.Editor.Draft == "Rozepsaná poznámka", "The draft was lost.");
        Assert(c.StoredTheme() == HubTheme.Dark && File.ReadAllBytes(c.CalendarFile).AsSpan().SequenceEqual(calendar),
            "The refused restore changed data.");
        // Nothing stays frozen: Image Converter, frozen before Kalendář refused, writes again.
        using (c.Composition.Lifecycle.EnterWriter()) { }

        workspace.CancelEdit();
        PreviewRestore(c.Shell, backup, RestoreMode.Replace);
        ConfirmAndApply(c.Shell);
        Pump(() => c.Shell.IsDisposed, "The retried restore did not commit and restart.");
        Assert(c.StoredTheme() == HubTheme.Light && File.ReadAllText(c.CalendarFile).Contains("Uložená poznámka", StringComparison.Ordinal),
            "The retried restore did not restore the Shell or touched Kalendář.");
    }

    private static void FaultedModuleRefusesRestore()
    {
        using var env = new Env();
        using var c = new Composed(env);
        Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Light }, out _), "The Shell settings were not seeded.");
        string backup = c.Export(BackupComponentIds.Shell);
        Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Dark }, out _), "The later theme was not written.");

        // A plan prepared while every module was healthy.
        PreviewRestore(c.Shell, backup, RestoreMode.Replace);
        var plan = Member<V2RestorePreview>(Restore(c.Shell), "_plan");

        // Calendar's release failed during a tab close (the state ModuleHost records for the session; how it arises is
        // covered by the RN-02.1 tab tests).
        var host = Member<ModuleHost>(c.Shell, "_host");
        Member<HashSet<string>>(host, "_faulted").Add(BackupComponentIds.Kalendar);
        Assert(host.FaultedModules.SequenceEqual(["Calendar"]), "The faulted module was not recorded.");

        // The authoritative gate: the recovery lifecycle itself refuses a confirmed plan, whatever the page does.
        var direct = c.Composition.V2!.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None);
        Pump(() => direct.IsCompleted, "The direct restore did not finish.");
        Assert(direct.Exception?.InnerException is RestoreEditorsRefusedException or OperationCanceledException &&
            c.Composition.RestoreEditors!.Refusal!.Contains("Restartujte RadimNexus", StringComparison.Ordinal),
            "The recovery lifecycle applied a restore with a faulted module.");

        // The page refuses before it saves any draft, and says to restart.
        ConfirmAndApply(c.Shell);
        Pump(() => RestoreStatus(c.Shell).Contains("Obnova se nezahájila", StringComparison.Ordinal), "The faulted module did not refuse the restore.");
        Assert(RestoreStatus(c.Shell).Contains("Modul Calendar se při zavření záložky nepodařilo bezpečně ukončit", StringComparison.Ordinal) &&
            RestoreStatus(c.Shell).Contains("Restartujte RadimNexus", StringComparison.Ordinal), "The refusal does not ask for a restart: " + RestoreStatus(c.Shell));
        Snap(c.Shell, "rn021-restore-faulted");
        Assert(c.StoredTheme() == HubTheme.Dark && !c.Shell.IsDisposed && !c.Composition.RestartRequested && c.Composition.Lifecycle.CanRestore,
            "The refused restore changed data or the Shell state.");
        // Nothing stays frozen: writers enter at once, and the modules were never asked to freeze.
        using (c.Composition.Lifecycle.EnterWriter()) { }
        Assert(!Member<bool>(c.Kalendar, "_restoreFrozen") && !Member<bool>(c.Image, "_restoreFrozen"), "A module was frozen despite the refusal.");

        // The guard comes before every part: a refused freeze never calls one.
        int asked = 0;
        var editors = new ShellRestoreEditors([new("Part", true, "Koncept", () => { asked++; return (new MemoryStream(), Task.CompletedTask); })],
            () => Task.FromResult(false), () => "Restartujte RadimNexus.");
        Assert(editors.TryFreeze(["Part"]) is null && editors.Refusal == "Restartujte RadimNexus." && asked == 0,
            "The guard let a module freeze before refusing.");
    }

    private static void RolledBackRestore()
    {
        using var env = new Env();
        using var c = new Composed(env);
        Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Light }, out _), "The Shell settings were not seeded.");
        var book = c.Book();
        Assert(book.Add("Původní poznámka", NoteDay, null, NoteKind.Jine).Success, "The note was not seeded.");
        string backup = c.Export(BackupComponentIds.Shell, BackupComponentIds.Kalendar);
        Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Dark }, out _), "The later theme was not written.");
        Assert(book.Add("Pozdější poznámka", NoteDay, null, NoteKind.Jine).Success, "The later note was not written.");
        byte[] calendar = File.ReadAllBytes(c.CalendarFile);

        // Another program holds the calendar: the restore refuses during validation, before any store changes.
        PreviewRestore(c.Shell, backup, RestoreMode.Replace);
        string locked;
        using (new FileStream(c.CalendarFile, FileMode.Open, FileAccess.Read, FileShare.Read))
            locked = Finish(c.Shell);
        Assert(locked.StartsWith("Operaci nelze dokončit", StringComparison.Ordinal) && c.Composition.Lifecycle.CanRestore &&
            c.StoredTheme() == HubTheme.Dark && File.ReadAllBytes(c.CalendarFile).AsSpan().SequenceEqual(calendar),
            "The locked store did not refuse the restore without a change: " + locked);

        // A failure after the first store was published: the restore returns every store to the original data.
        var coordinator = Member<RestoreCoordinator>(c.Composition.Lifecycle, "_restore");
        coordinator.Checkpoint = (point, step) =>
        {
            if (point == RestorePoint.AfterApply && step == 0) throw new IOException("fixture after the first publication");
        };
        PreviewRestore(c.Shell, backup, RestoreMode.Replace);
        string status;
        try { status = Finish(c.Shell); }
        finally { coordinator.Checkpoint = null; }
        Assert(status.StartsWith("RolledBack", StringComparison.Ordinal), "The failed restore did not roll back: " + status);
        Snap(c.Shell, "production-restore-rolled-back");
        Assert(!c.Shell.IsDisposed && !c.Composition.RestartRequested && c.Composition.Lifecycle.CanRestore,
            "The rolled back restore left the Shell closed or blocked: " + status);
        Assert(c.StoredTheme() == HubTheme.Dark && File.ReadAllBytes(c.CalendarFile).AsSpan().SequenceEqual(calendar),
            "The original data were not kept.");
        // The released modules write again at once.
        Pump(() => !book.Frozen, "Kalendář stayed frozen.");
        Assert(book.Add("Po obnově", NoteDay, null, NoteKind.Jine).Success, "Kalendář cannot write after the rollback.");
        Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Light }, out string? error), "The Shell cannot write: " + error);
    }

    private static void UnresolvedRestore(Exception undoFailure, RestoreOutcome expected)
    {
        using var env = new Env();
        using var c = new Composed(env);
        Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Light }, out _), "The Shell settings were not seeded.");
        var book = c.Book();
        Assert(book.Add("Původní poznámka", NoteDay, null, NoteKind.Jine).Success, "The note was not seeded.");
        string backup = c.Export(BackupComponentIds.Shell, BackupComponentIds.Kalendar);
        Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Dark }, out _), "The later theme was not written.");
        Assert(book.Add("Pozdější poznámka", NoteDay, null, NoteKind.Jine).Success, "The later note was not written.");
        byte[] calendar = File.ReadAllBytes(c.CalendarFile);

        // The first store is published, the restore fails, and the return of that store fails too.
        var coordinator = Member<RestoreCoordinator>(c.Composition.Lifecycle, "_restore");
        coordinator.Checkpoint = (point, step) =>
        {
            if (point == RestorePoint.AfterApply && step == 0) throw new IOException("fixture after the first publication");
            if (point == RestorePoint.BeforeUndo) throw undoFailure;
        };
        PreviewRestore(c.Shell, backup, RestoreMode.Replace);
        string status = Finish(c.Shell);
        coordinator.Checkpoint = null;
        string prefix = expected == RestoreOutcome.Blocked ? "Zotavení je blokované" : "Zotavení je odloženo";
        Assert(status.StartsWith(prefix, StringComparison.Ordinal) && status.Contains("spusťte ho znovu", StringComparison.Ordinal),
            "The unresolved restore is not explained: " + status);
        Snap(c.Shell, "production-restore-" + expected.ToString().ToLowerInvariant());
        // This session writes nothing more: no restore, no writer, frozen modules and a retired Shell store.
        Assert(!c.Composition.Lifecycle.CanRestore && !c.Composition.RestartRequested && !Named<HubButton>(Restore(c.Shell), "apply").Visible,
            "The Shell still offers a restore.");
        Assert(Throws(() => c.Composition.Lifecycle.EnterWriter().Dispose()) is IOException, "The lifecycle lets writers in.");
        Assert(book.Frozen && !book.Add("Nová poznámka", NoteDay, null, NoteKind.Jine).Success, "Kalendář writes in the unresolved state.");
        Assert(!c.Settings.Save(new ShellSettings { Theme = HubTheme.Dark }, out string? declined) && declined is null,
            "The Shell store was not retired: " + declined);
        byte[] shellFile = File.ReadAllBytes(Path.Combine(c.Paths.ShellDirectory, ShellSettingsStore.FileName));
        c.Dispose();
        Assert(File.ReadAllBytes(Path.Combine(c.Paths.ShellDirectory, ShellSettingsStore.FileName)).AsSpan().SequenceEqual(shellFile),
            "Closing the Shell wrote over the unresolved state.");

        // The next start recovers before any editor: the original data return and the editors may open.
        var next = ShellComposition.Start(c.Paths, RozcestnikFile(env));
        try
        {
            Assert(next.Startup.Outcome == RestoreOutcome.RolledBack && next.CanOpenEditors &&
                next.StartupMessage?.Contains("původní data byla obnovena", StringComparison.Ordinal) == true,
                "The next start did not recover: " + next.Startup.Outcome);
            Assert(new ShellSettingsStore(c.Paths.ShellDirectory).Load().Settings.Theme == HubTheme.Dark &&
                File.ReadAllBytes(c.CalendarFile).AsSpan().SequenceEqual(calendar), "The startup recovery did not return the original data.");
            using (next.Lifecycle.EnterWriter()) { }
        }
        finally { next.Tasks.Dispose(); }
    }

    private static void SetQuality(ConverterWorkspace converter, int value)
    {
        var quality = Named<TrackBar>(converter, "Quality");
        quality.Value = quality.Value == value ? value + 1 : value;
        Application.DoEvents();
    }

    private static void XmlWorkspaceChangeSurvives()
    {
        using var env = new Env();
        using var c = new Composed(env);
        c.Shell.OpenModule(BackupComponentIds.XmlFeedExplorer);
        var workspace = Member<ExplorerWorkspace>(c.Xml, "_screen");
        Pump(() => Member<bool>(workspace, "_started") && c.Composition.Tasks.IsQuiescent, "XML Feed Explorer did not open.");
        string backup = c.Export(BackupComponentIds.Shell, BackupComponentIds.XmlFeedExplorer);
        PreviewRestore(c.Shell, backup, RestoreMode.Replace);

        // The user changed the workspace; its delayed save is still pending when the restore is applied.
        typeof(ExplorerWorkspace).GetMethod("Navigate", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(workspace, [ExplorerSection.Search]);
        Assert(workspace.HasUnsavedSettings, "The workspace change is not pending.");
        // While the writers are closed, closing would drop the change: the freeze refuses while it is unsaved.
        using (new RestoreGate(RecoveryStartup.LocalRoot(c.Paths)).EnterExclusive())
            Assert(c.Xml.TryFreezeForRestore() is null, "XML Feed Explorer froze over an unsaved workspace change.");
        // Should the plan still apply, a failure after the first publication rolls it back.
        var coordinator = Member<RestoreCoordinator>(c.Composition.Lifecycle, "_restore");
        coordinator.Checkpoint = (point, step) =>
        {
            if (point == RestorePoint.AfterApply && step == 0) throw new IOException("fixture after the first publication");
        };
        string status;
        // V2 also watches the stores: a save of the change before the apply withdraws the plan, which keeps the change too.
        try { status = Named<HubButton>(Restore(c.Shell), "apply").Visible ? Finish(c.Shell) : RestoreStatus(c.Shell); }
        finally { coordinator.Checkpoint = null; }
        Assert(!c.Shell.IsDisposed && c.Composition.Lifecycle.CanRestore, "The restore was applied or left the Shell blocked: " + status);
        Snap(c.Shell, "production-restore-xml-pending");
        Pump(() => !workspace.HasUnsavedSettings || workspace.IsDisposed, "The workspace change stayed unsaved: " + status);
        string directory = c.Paths.ModuleDirectory(BackupComponentIds.XmlFeedExplorer);
        Assert(new ExplorerSettings(directory).Load().Section == ExplorerSection.Search,
            "The workspace change was dropped by the restore: " + status);
        Console.WriteLine("  outcome: " + status);
    }

    private static void ConverterChangeAfterPreview()
    {
        // Image Converter is not restored: the change is saved before the writers close and survives the restart.
        using (var env = new Env())
        using (var c = new Composed(env))
        {
            Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Light }, out _), "The Shell settings were not seeded.");
            string backup = c.Export(BackupComponentIds.Shell);
            Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Dark }, out _), "The later theme was not written.");
            var converter = c.Converter();
            PreviewRestore(c.Shell, backup, RestoreMode.Replace);
            byte[]? before = c.ImageBytes();
            SetQuality(converter, 41);
            ConfirmAndApply(c.Shell);
            Pump(() => c.Shell.IsDisposed, "The restore did not commit and restart.");
            Assert(c.StoredTheme() == HubTheme.Light, "The Shell was not restored.");
            Assert(c.ImageBytes() is { } after && (before is null || !after.AsSpan().SequenceEqual(before)),
                "The Image Converter change made after the preview was lost.");
        }
        // SPB-V2-CLEANUP: the V1 case of a restored Image Converter has no V2 counterpart here (V2 restores Prism only as
        // the whole set over a provisioned library); the stale V2 plan is covered by the V2 lab (LiveRefusals).
    }

    // Applies the confirmed preview and waits until the restore page reports the end of the operation.
    private static string Finish(MainForm shell)
    {
        string prepared = RestoreStatus(shell);
        ConfirmAndApply(shell);
        Pump(() => RestoreStatus(shell) != prepared, "The restore did not finish: " + RestoreStatus(shell));
        return RestoreStatus(shell);
    }

    private static void SuccessorWaits(string testExecutable)
    {
        // A predecessor of the same program that ends after a while.
        using var predecessor = Process.Start(new ProcessStartInfo(testExecutable, "--sleep 1500") { UseShellExecute = false })!;
        string identity = ShellRestart.PredecessorIdentity(predecessor);
        string[] args = ["--first", ShellRestart.Argument, identity, "--last"];
        var time = Stopwatch.StartNew();
        Assert(ShellRestart.WaitForPredecessor(ref args, TimeSpan.FromSeconds(30)) && predecessor.HasExited,
            "The successor did not wait for its predecessor.");
        Assert(time.Elapsed >= TimeSpan.FromMilliseconds(500) && args.SequenceEqual(["--first", "--last"]),
            "The wait or the remaining arguments are wrong.");

        using var slow = Process.Start(new ProcessStartInfo(testExecutable, "--sleep 20000") { UseShellExecute = false })!;
        try
        {
            args = [ShellRestart.Argument, ShellRestart.PredecessorIdentity(slow)];
            Assert(!ShellRestart.WaitForPredecessor(ref args, TimeSpan.FromMilliseconds(300)) && args.Length == 0,
                "A predecessor that is still running was ignored.");
            // Same executable and PID, but the argument identifies an earlier process.
            args = [ShellRestart.Argument, FormattableString.Invariant($"{slow.Id}:{slow.StartTime.ToFileTimeUtc() - 1}")];
            Assert(ShellRestart.WaitForPredecessor(ref args, TimeSpan.FromMilliseconds(300)) && !slow.HasExited,
                "A reused PID of the same executable delayed the start.");
        }
        finally { slow.Kill(); slow.WaitForExit(); }

        args = [ShellRestart.Argument, identity];
        Assert(ShellRestart.WaitForPredecessor(ref args, TimeSpan.Zero), "An exited predecessor blocked the start.");
        using var current = Process.GetCurrentProcess();
        args = [ShellRestart.Argument, ShellRestart.PredecessorIdentity(current)];
        Assert(ShellRestart.WaitForPredecessor(ref args, TimeSpan.Zero), "The successor waited for itself.");
        args = [ShellRestart.Argument, "12:notanumber"];
        Assert(ShellRestart.WaitForPredecessor(ref args, TimeSpan.Zero) && args.Length == 0, "A malformed identity delayed the start.");
    }
}
