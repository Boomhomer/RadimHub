using System.Diagnostics;
using System.Globalization;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Data.Sqlite;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.UI;
using RadimHub.Storage;
using RadimHub.XmlFeeds;
using global::Rozcestnik;

// The same managed startup hook mechanism as the published XML UI journeys. The real EXE still
// runs Program.Main, its single-instance loop, startup recovery and its own restart.
public static class StartupHook
{
    public static void Initialize()
    {
        if (Environment.GetEnvironmentVariable("RADIMHUB_E7_ROOT") is { } root)
            XmlRestorePlanTests.AttachPublishedAcceptance(root);
    }
}

internal static partial class XmlRestorePlanTests
{
    private const string E7Incoming = "incoming";
    private const string E7Local = "local";

    internal static void RegisterPublishedAcceptance(Action<string, Action> run, string executable, string evidence)
    {
        foreach (string scenario in new[] { "replace", "merge", "restart-failure", "startup-recovery", "startup-blocked" })
            run("SPB-07E.7 published Shell: " + scenario, () => PublishedAcceptance(executable, evidence, scenario));
        run("SPB-09 published Shell: unreadable record of automatic backups",
            () => PublishedAcceptance(executable, evidence, "backup-record"));
        run("SPB-09 published Shell: copied recovery root", () => PublishedAcceptance(executable, evidence, "startup-acl"));
        run("SPB-V2-ACTIVATE published Shell: V2 export, import, restore and restart in Settings",
            () => PublishedAcceptance(executable, evidence, "v2"));
    }

    private static void PublishedAcceptance(string executable, string evidence, string scenario)
    {
        executable = Path.GetFullPath(executable);
        Assert(Path.GetFileName(executable) == "RadimHub.Shell.exe" && File.Exists(executable), "Pass the published Shell EXE.");
        string candidate = executable;
        var running = Process.GetProcessesByName("RadimHub.Shell");
        try { Assert(running.All(process => process.HasExited), "A Shell already owns the single-instance lock."); }
        finally { foreach (var process in running) process.Dispose(); }

        string root = Path.Combine(Path.GetFullPath(evidence), scenario + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Console.WriteLine(root);
        var live = PublishedPaths(root);
        string backup = Path.Combine(root, "restore.json");
        SeedPublished(live, E7Local);
        string record = Path.Combine(live.Root, "Backups", "Automatic", "automatic-state.json");
        string? automaticBackup = null;
        byte[] automaticBytes = [];
        if (scenario == "backup-record")
        {
            // A plan and one verified automatic backup of a previous session, then an empty record.
            new BackupScheduleStore(live).SaveLocal(new BackupScheduleStore(live).Load(), new() { Enabled = true });
            var created = new AutomaticBackups(new BackupEngine(PublishedRegistry(live).Backups), Path.GetDirectoryName(record)!)
                .RunIfDueAsync(new BackupSchedule { Enabled = true }).GetAwaiter().GetResult();
            Assert(created.Status == ScheduledBackupStatus.Created, "Could not seed the automatic backup.");
            automaticBackup = created.Local!.FilePath;
            automaticBytes = File.ReadAllBytes(automaticBackup);
            File.WriteAllBytes(record, []);
            SqliteConnection.ClearAllPools();
        }
        else if (scenario == "startup-acl")
        {
            // A copied data folder: the recovery root inherits the permissions of its parent.
            Directory.CreateDirectory(RecoveryStartup.LocalRoot(live));
        }
        else if (scenario == "startup-blocked")
        {
            var composition = ShellComposition.Start(live, PublishedLinks(live));
            composition.Tasks.Dispose();
            Directory.CreateDirectory(Path.Combine(RecoveryStartup.LocalRoot(live), "pending"));
        }
        else
        {
            var incoming = new HubPaths(Path.Combine(root, "incoming-data"));
            SeedPublished(incoming, E7Incoming);
            if (scenario == "v2")
            {
                // A V2 archive of another installation, on the same fixed disk but outside the data folder.
                string source = Path.Combine(root, "v2-source");
                RestoreGate.EnsurePrivateRoot(source);
                var exported = new BackupEngine(PublishedRegistry(incoming).Backups).ExportV2InternalAsync(
                    Path.Combine(source, "incoming.rhbackup"), Guid.NewGuid(), [BackupComponentIds.Kalendar]).GetAwaiter().GetResult();
                Assert(exported.Local.State == RadimHub.Backup.V2PublicationState.Verified, "Could not prepare the incoming V2 archive.");
            }
            else
            {
                string[] selection = scenario == "replace" ? HubComponents.Required : [BackupComponentIds.Kalendar];
                new BackupEngine(PublishedRegistry(incoming).Backups).ExportManualAsync(backup, selection).GetAwaiter().GetResult();
                if (scenario == "startup-recovery") PreparePublishedRecovery(live, backup);
            }
        }

        string? failureExe = null;
        FileSecurity? originalAccess = null;
        if (scenario == "restart-failure")
        {
            // Change the ACL of a disposable copy of just the apphost, never of the candidate.
            failureExe = Path.Combine(Path.GetDirectoryName(executable)!, $"E7-failure-{Guid.NewGuid():N}.exe");
            File.Copy(executable, failureExe, overwrite: false);
            executable = failureExe;
            originalAccess = new FileInfo(failureExe).GetAccessControl(AccessControlSections.Access);
        }

        var start = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(executable)! };
        start.Environment["DOTNET_STARTUP_HOOKS"] = typeof(StartupHook).Assembly.Location;
        start.Environment["RADIMHUB_E7_ROOT"] = root;
        start.Environment["RADIMHUB_E7_CASE"] = scenario;
        try
        {
            using var process = Process.Start(start) ?? throw new InvalidOperationException("The published Shell did not launch.");
            try
            {
                if (scenario == "backup-record")
                {
                    // The background check of the real EXE meets the empty record: no crash, a notice, nothing rewritten.
                    Assert(process.WaitForExit(TimeSpan.FromSeconds(90)) && process.ExitCode == 0 && !File.Exists(Path.Combine(root, "error.txt")) &&
                        File.Exists(Path.Combine(root, "record-checked")), "The published Shell did not report the record: " + PublishedError(root));
                    Assert(File.ReadAllBytes(record).Length == 0 && File.ReadAllBytes(automaticBackup!).AsSpan().SequenceEqual(automaticBytes) &&
                        Directory.GetFiles(Path.GetDirectoryName(record)!, "radimhub-auto-*.json").Length == 1,
                        "The published Shell rewrote the record or changed the backups.");
                    return;
                }
                if (scenario.StartsWith("startup-", StringComparison.Ordinal))
                {
                    string message = scenario switch
                    {
                        "startup-blocked" => "neotevřel žádné editory",
                        "startup-acl" => "neobsahuje žádnou nedokončenou obnovu",
                        _ => "původní data byla obnovena"
                    };
                    ObservePublishedDialog(process, "Zotavení RadimNexusu", message, Path.Combine(root, "startup.png"));
                    File.WriteAllText(Path.Combine(root, "continue"), "");
                    Assert(process.WaitForExit(TimeSpan.FromSeconds(25)) && process.ExitCode == 0 && !File.Exists(Path.Combine(root, "error.txt")),
                        "The startup scenario did not finish: " + PublishedError(root));
                    Assert(PublishedNotes(live).SequenceEqual([E7Local]), "Startup did not preserve the original calendar.");
                    Assert(File.Exists(Path.Combine(root, "opened")) == (scenario == "startup-recovery"),
                        "The wrong startup outcome opened editors.");
                    Assert(Directory.Exists(Path.Combine(RecoveryStartup.LocalRoot(live), "pending")) == (scenario == "startup-blocked"),
                        "Startup did not preserve or close recovery evidence as expected.");
                    Assert(scenario != "startup-acl" || !new DirectoryInfo(RecoveryStartup.LocalRoot(live)).GetAccessControl().AreAccessRulesProtected,
                        "The refused start rewrote the permissions of the copied recovery root.");
                    return;
                }

                string predecessor = ShellRestart.PredecessorIdentity(process);
                if (scenario == "restart-failure")
                {
                    string dialog = ObservePublishedDialog(process, "Restart RadimNexusu", ShellRestart.StartFailureMessage,
                        Path.Combine(root, "restart-failure.png"));
                    File.WriteAllText(Path.Combine(root, "restart-failure.txt"), dialog);
                    Assert(process.WaitForExit(TimeSpan.FromSeconds(20)) && process.ExitCode == 1, "The failed restart did not exit cleanly.");
                    Assert(File.Exists(Path.Combine(root, "commit")) && !File.Exists(Path.Combine(root, "successor")) &&
                        !File.Exists(Path.Combine(root, "error.txt")) && PublishedNotes(live).SequenceEqual([E7Incoming]),
                        "A failed restart did not preserve the committed data: " + PublishedError(root));
                    start.FileName = candidate;
                    using var reopened = Process.Start(start) ?? throw new InvalidOperationException("Manual restart did not launch.");
                    try
                    {
                        Assert(reopened.WaitForExit(TimeSpan.FromSeconds(25)) && reopened.ExitCode == 0 &&
                            File.Exists(Path.Combine(root, "manual-start")), "A manual start did not reopen the committed data: " + PublishedError(root));
                    }
                    finally { StopPublishedProcess(reopened); }
                }
                else
                {
                    Assert(process.WaitForExit(TimeSpan.FromSeconds(60)) && process.ExitCode == 0,
                        "The predecessor did not close: " + PublishedError(root));
                    WaitPublished(() => File.Exists(Path.Combine(root, "verified")), root, "The successor did not verify the restored data.");
                    using var next = Process.GetProcessById(int.Parse(ReadPublishedFile(root, "successor-pid")!, CultureInfo.InvariantCulture));
                    _ = next.SafeHandle;
                    Assert(string.Equals(next.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase),
                        "The successor is not the published Shell.");
                    var args = File.ReadAllLines(Path.Combine(root, "successor"));
                    Assert(args.SequenceEqual([ShellRestart.Argument, predecessor]), "The automatic successor did not receive the exact predecessor.");
                    Assert(File.Exists(Path.Combine(root, "commit")) && !Directory.Exists(Path.Combine(RecoveryStartup.LocalRoot(live), "pending")),
                        "The restart did not follow a committed restore.");
                    File.WriteAllText(Path.Combine(root, "continue"), "");
                    Assert(next.WaitForExit(TimeSpan.FromSeconds(20)) && next.ExitCode == 0 && File.Exists(Path.Combine(root, "closed")),
                        "The verified successor did not close cleanly: " + PublishedError(root));
                }
            }
            finally
            {
                // Only processes explicitly created by this scenario can be stopped on a failed test.
                StopPublishedProcess(process);
                if (int.TryParse(ReadPublishedFile(root, "successor-pid"), out int pid))
                {
                    try
                    {
                        using var next = Process.GetProcessById(pid);
                        if (!next.HasExited && string.Equals(next.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase))
                        {
                            if (!next.WaitForExit(TimeSpan.FromSeconds(5))) StopPublishedProcess(next);
                        }
                    }
                    catch (ArgumentException) { }
                    catch (InvalidOperationException) { }
                }
            }
        }
        finally
        {
            if (failureExe is not null)
            {
                new FileInfo(failureExe).SetAccessControl(originalAccess!);
                File.Delete(failureExe);
            }
        }
    }

    private static void StopPublishedProcess(Process process)
    {
        if (process.HasExited) return;
        try { process.Kill(); }
        catch (InvalidOperationException) when (process.HasExited) { }
        process.WaitForExit();
    }

    private static void WaitPublished(Func<bool> ready, string root, string problem)
    {
        var timer = Stopwatch.StartNew();
        while (!ready())
        {
            Assert(timer.Elapsed < TimeSpan.FromSeconds(35) && !File.Exists(Path.Combine(root, "error.txt")),
                problem + " " + PublishedError(root));
            Thread.Sleep(40);
        }
    }

    private static string? ReadPublishedFile(string root, string name) =>
        File.Exists(Path.Combine(root, name)) ? File.ReadAllText(Path.Combine(root, name)) : null;

    private static string PublishedError(string root) => ReadPublishedFile(root, "error.txt") ?? root;

    private static HubPaths PublishedPaths(string root) => new(Path.Combine(root, "live"));
    private static string PublishedLinks(HubPaths paths) => Path.Combine(paths.ModuleDirectory(BackupComponentIds.Rozcestnik), "links.json");
    private static ComponentRegistry PublishedRegistry(HubPaths paths) =>
        new(HubComponents.Providers(paths, PublishedLinks(paths),
            () => XmlFeedExplorerBackup.Review(paths.ModuleDirectory(ModuleId)).Fingerprint));

    private static string[] PublishedNotes(HubPaths paths) =>
        new CalendarStore(paths.ModuleDirectory(BackupComponentIds.Kalendar)).Load().Document.Notes.Select(note => note.Text).ToArray();

    private static void SeedPublished(HubPaths paths, string variant)
    {
        bool incoming = variant == E7Incoming;
        var settings = new ShellSettingsStore(paths.ShellDirectory);
        settings.Load();
        Assert(settings.Save(new() { Theme = incoming ? HubTheme.Light : HubTheme.Dark }, out var error), "Could not seed settings: " + error);
        var book = new CalendarBook(new(paths.ModuleDirectory(BackupComponentIds.Kalendar)), TimeProvider.System);
        book.Open();
        Assert(book.Add(variant, NoteDay, null, NoteKind.Jine).Success, "Could not seed Kalendář.");
        var converter = new ConverterSettingsStore(paths.ModuleDirectory(BackupComponentIds.ImageConverter));
        var state = converter.Load().State;
        Assert(converter.Save(state with
        {
            Draft = state.Draft with { Conversion = state.Draft.Conversion with { Quality = incoming ? 31 : 73 } }
        }, out error), "Could not seed Image Converter: " + error);
        var links = new AppData { Groups = LinkGroups.CreateDefaults(), Links = [LinkItem.Create(variant, "https://example.test/", LinkGroups.WorkId)] };
        Directory.CreateDirectory(Path.GetDirectoryName(PublishedLinks(paths))!);
        File.WriteAllBytes(PublishedLinks(paths), LinkStore.Serialize(links));
        new FeedCatalog(paths.ModuleDirectory(ModuleId)).SaveGroup(new(Guid.NewGuid(), variant));
        SqliteConnection.ClearAllPools();
    }

    private static void PreparePublishedRecovery(HubPaths live, string backup)
    {
        var composition = ShellComposition.Start(live, PublishedLinks(live));
        try
        {
            var planner = composition.Lifecycle.Planner;
            var plan = planner.Preview(File.ReadAllBytes(backup), [BackupComponentIds.Kalendar], RestoreMode.Replace);
            var coordinator = new RestoreCoordinator(new(RecoveryStartup.LocalRoot(live)), planner);
            coordinator.Checkpoint = (point, _) =>
            {
                if (point is RestorePoint.AfterApply or RestorePoint.BeforeUndo) throw new IOException("Synthetic interruption.");
            };
            Assert(coordinator.Apply(plan, plan.ConfirmationHash).Outcome == RestoreOutcome.Blocked &&
                PublishedNotes(live).SequenceEqual([E7Incoming]), "Could not prepare an interrupted restore.");
        }
        finally { composition.Tasks.Dispose(); }
    }

    internal static void AttachPublishedAcceptance(string root)
    {
        string scenario = Environment.GetEnvironmentVariable("RADIMHUB_E7_CASE") ?? throw new InvalidOperationException("Missing E7 scenario.");
        var live = PublishedPaths(root);
        Assert(Path.IsPathFullyQualified(root) && Directory.Exists(live.Root), "The isolated test root must already exist.");
        AppContext.SetData(RadimHub.Shell.Program.IsolatedDataRoot, live);
        if (scenario == "backup-record") ShellBackupScheduler.FirstCheck = TimeSpan.FromMilliseconds(500);
        string[] args = Environment.GetCommandLineArgs()[1..];
        bool successor = args.Contains(ShellRestart.Argument, StringComparer.Ordinal);
        if (successor)
        {
            File.WriteAllLines(Path.Combine(root, "successor"), args);
            File.WriteAllText(Path.Combine(root, "successor-pid"), Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        }

        Application.Idle += OnIdle;
        void OnIdle(object? sender, EventArgs e)
        {
            if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { } shell ||
                scenario == "startup-recovery" && !File.Exists(Path.Combine(root, "continue"))) return;
            Application.Idle -= OnIdle;
            try
            {
                var store = Member<ShellSettingsStore>(shell, "_settingsStore");
                Assert(Member<DocumentFile>(store, "_file").FilePath == Path.Combine(live.ShellDirectory, ShellSettingsStore.FileName),
                    "The production Shell did not open the isolated settings.");
                if (scenario is "startup-blocked" or "startup-acl") throw new InvalidOperationException("Blocked startup opened a MainForm.");
                if (scenario == "backup-record")
                {
                    var tasks = Member<TaskService>(shell, "_tasks");
                    Pump(() => tasks.Snapshot.Any(task => task is
                        { Name: ShellBackupScheduler.TaskName, State: WorkState.Failed, Error: ShellBackupScheduler.StateNoticeText }),
                        "The background check did not announce the unreadable record.");
                    ShowBackups(shell, 1);
                    Assert(Named<Label>(shell, "ScheduleApproval") is { Visible: true, Text: ShellBackupScheduler.StateNoticeText },
                        "The Settings page does not show the unreadable record.");
                    ShellUiTests.Capture(shell, Path.Combine(root, "backup-record.png"));
                    File.WriteAllText(Path.Combine(root, "record-checked"), "");
                    shell.Close();
                    return;
                }
                if (scenario == "startup-recovery")
                {
                    File.WriteAllText(Path.Combine(root, "opened"), "");
                    shell.Close();
                    return;
                }
                if (scenario == "restart-failure" && File.Exists(Path.Combine(root, "restart-failure.txt")))
                {
                    Assert(PublishedNotes(live).SequenceEqual([E7Incoming]), "Manual start read stale calendar data.");
                    ShellUiTests.Capture(shell, Path.Combine(root, "manual-start.png"));
                    File.WriteAllText(Path.Combine(root, "manual-start"), "");
                    shell.Close();
                    return;
                }
                if (successor)
                {
                    VerifyPublishedSuccessor(shell, live, scenario, root);
                    Pump(() => File.Exists(Path.Combine(root, "continue")), "The verifier did not acknowledge the successor.");
                    shell.FormClosed += (_, _) => File.WriteAllText(Path.Combine(root, "closed"), "");
                    shell.Close();
                    return;
                }

                RunPublishedRestore(shell, live, scenario, root);
            }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(root, "error.txt"), error.ToString());
                Environment.ExitCode = 3;
                if (!shell.IsDisposed) shell.Close();
            }
        }
    }

    private static void RunPublishedRestore(MainForm shell, HubPaths live, string scenario, string root)
    {
        if (scenario == "v2") { RunPublishedV2(shell, live, root); return; }
        string backup = Path.Combine(root, "restore.json");
        RestoreMode mode = scenario == "merge" ? RestoreMode.Merge : RestoreMode.Replace;
        if (scenario == "replace")
        {
            ReviewAndApprove(shell, E7Local);
            var approval = new XmlBackupApprovalStore(live);
            File.WriteAllText(Path.Combine(root, "local-approval"), approval.Approved()!);
            var engine = new BackupEngine(PublishedRegistry(live).Backups);
            string manual = Path.Combine(root, "manual.json");
            Assert(ManualBackup(shell, manual).StartsWith("Místní záloha byla ověřena.", StringComparison.Ordinal) &&
                engine.ValidateFile(manual).Components.Count == 5, "The published UI did not create its full manual backup.");
            ShowBackups(shell, 1);
            Named<CheckBox>(shell, "ScheduleEnabled").Checked = true;
            Press(shell, "ScheduleSave");
            Press(shell, "ScheduleCheck");
            Pump(() => Text(shell, "ScheduleStatus") == "Automatická záloha byla ověřena.", "The published scheduled backup did not finish.");
            string automatic = Directory.GetFiles(Path.Combine(live.Root, "Backups", "Automatic"), "radimhub-auto-*.json").Single();
            Assert(engine.ValidateFile(automatic).Components.Count == 5, "The published automatic backup is incomplete.");

            string xml = live.ModuleDirectory(ModuleId);
            var before = Snapshot(xml);
            Assert(before.CatalogSchema == 14, "The unpublished legacy catalog fixture is missing.");
            PreviewRestore(shell, backup, mode);
            string status = Finish(shell);
            Assert(status.Contains("Nejdříve otevřete modul Synapse", StringComparison.Ordinal) &&
                Snapshot(xml).CatalogSchema == 14 && FeedCatalog.ContentHash(Snapshot(xml)) == FeedCatalog.ContentHash(before) &&
                !Directory.Exists(Path.Combine(RecoveryStartup.LocalRoot(live), "pending")),
                "Restore did not refuse the unchanged legacy catalog with guidance: " + status);
            var tasks = Member<TaskService>(shell, "_tasks");
            var refused = tasks.Snapshot.Last(job => job.Name == "Obnovení zálohy");
            Assert(refused.State == WorkState.Failed && tasks.GetDetail(refused.Id) == status, "The task did not report the same migration guidance.");
            var label = Named<Label>(shell, "RestoreStatus");
            ShellUiTests.SettingsViewport(label).ScrollControlIntoView(label);
            ShellUiTests.Capture(shell, Path.Combine(root, "xml-v14.png"));
            shell.OpenModule(ModuleId);
            string copies = Path.Combine(RecoveryStartup.LocalRoot(live), "catalog-migration");
            Pump(() => tasks.IsQuiescent && Directory.Exists(copies) && Directory.GetFiles(copies, "*.db").Length == 1,
                "Opening the module did not create a verified migration copy.");
            Assert(Snapshot(xml).CatalogSchema == 15 && FeedCatalog.ContentHash(Snapshot(xml)) == FeedCatalog.ContentHash(before),
                "Module startup did not migrate the catalog without changing its content.");
        }
        else if (scenario == "merge")
        {
            ShowBackups(shell, 0);
            foreach (string id in HubComponents.Required.Where(id => id != BackupComponentIds.Kalendar))
                Named<CheckBox>(shell, "BackupComponent" + id).Checked = false;
            string selective = Path.Combine(root, "selective.json");
            Assert(ManualBackup(shell, selective).StartsWith("Místní záloha byla ověřena.", StringComparison.Ordinal) &&
                new BackupEngine(PublishedRegistry(live).Backups).ValidateFile(selective).Components.Single().Id == BackupComponentIds.Kalendar,
                "The published UI did not create its selective Calendar backup.");
            shell.OpenModule(BackupComponentIds.ImageConverter);
            var workspace = Tree(shell).OfType<ConverterWorkspace>().Single();
            Pump(() => Named<TrackBar>(workspace, "Quality").Enabled, "Image Converter did not open.");
            SetQuality(workspace, 64);
        }

        PreviewRestore(shell, backup, mode);
        if (scenario == "restart-failure")
        {
            string executable = Environment.ProcessPath!;
            Assert(Path.GetFileName(executable).StartsWith("E7-failure-", StringComparison.Ordinal), "Refuse to change the candidate ACL.");
            var file = new FileInfo(executable);
            var access = file.GetAccessControl(AccessControlSections.Access);
            using var user = WindowsIdentity.GetCurrent();
            access.AddAccessRule(new FileSystemAccessRule(user.User!, FileSystemRights.ExecuteFile, AccessControlType.Deny));
            file.SetAccessControl(access);
        }
        var statusLabel = Named<Label>(shell, "RestoreStatus");
        statusLabel.TextChanged += (_, _) =>
        {
            if (statusLabel.Text.StartsWith("Committed", StringComparison.Ordinal))
                File.WriteAllText(Path.Combine(root, "commit"), statusLabel.Text);
        };
        ConfirmAndApply(shell);
    }

    // SPB-V2-ACTIVATE: the user's path through the three V2 tabs of Settings › Zálohování in the published Shell.
    private static void RunPublishedV2(MainForm shell, HubPaths live, string root)
    {
        string storage = Path.Combine(live.Root, "Backups", "V2"), archives = Path.Combine(storage, "archives");
        Assert(!Directory.Exists(storage), "The V2 storage existed before the first action.");
        ShowBackups(shell, 3);
        var tabs = Named<TabControl>(shell, "SettingsBackupTabs");
        var manual = tabs.TabPages[3];
        Assert(manual.Text == "Ruční záloha V2" && tabs.TabPages[4].Text == "Automatické zálohy V2" && tabs.TabPages[5].Text == "Obnova V2",
            "The V2 tabs are missing in Settings.");
        foreach (var box in Tree(manual).OfType<CheckBox>().Where(b => b.Tag is string))
            box.Checked = (string)box.Tag! == BackupComponentIds.Kalendar;
        // SPB-V2-CLEANUP-00: one click; no Calendar draft and no Synapse text selected, so nothing is asked.
        V2Click(manual, "publish");
        var published = Named<Label>(manual, "publication");
        Pump(() => published.Text.Length > 0 && !published.Text.EndsWith('…') && Directory.Exists(archives) &&
            Directory.GetFiles(archives, "*.rhbackup").Length == 1,
            "The published V2 manual backup did not finish.");
        Assert(published.Text.StartsWith("Záloha vytvořena a její integrita ověřena", StringComparison.Ordinal) &&
            published.Text.Contains("Umístění  •  " + archives, StringComparison.Ordinal), "The result lacks the location: " + published.Text);
        Assert(new DirectoryInfo(storage).GetAccessControl().AreAccessRulesProtected, "The V2 storage is not private.");
        ShellUiTests.Capture(shell, Path.Combine(root, "v2-manual.png"));

        ShowBackups(shell, 5);
        var restore = tabs.TabPages[5];
        string unc = @"\\localhost\" + char.ToUpperInvariant(root[0]) + "$" + Path.Combine(root, "v2-source", "incoming.rhbackup")[2..];
        Named<TextBox>(restore, "importFile").Text = unc;
        V2Click(restore, "import");
        var metadata = Named<Label>(restore, "metadata");
        Pump(() => metadata.Text.StartsWith("Soubor nelze načíst jako zálohu V2.", StringComparison.Ordinal),
            "The network path was not refused: " + metadata.Text);
        Assert(Directory.GetFiles(archives, "*.rhbackup").Length == 1, "A network source was imported.");
        Named<TextBox>(restore, "importFile").Text = Path.Combine(root, "v2-source", "incoming.rhbackup");
        V2Click(restore, "import");
        Pump(() => Directory.GetFiles(archives, "*.rhbackup").Length == 2 && Named<TextBox>(restore, "importFile").Text == "",
            "The published V2 import did not finish.");
        V2Click(restore, "verify");
        var calendar = Named<CheckBox>(restore, "restore" + BackupComponentIds.Kalendar);
        Pump(() => calendar.Enabled && calendar.Checked, "The imported V2 archive did not verify.");
        Named<ComboBox>(restore, "mode").SelectedIndex = 1;
        V2Click(restore, "preview");
        var confirm = Named<CheckBox>(restore, "confirm");
        Pump(() => confirm.Visible, "The V2 restore plan was not prepared: " + Named<Label>(restore, "restoreStatus").Text);
        var status = Named<Label>(restore, "restoreStatus");
        status.TextChanged += (_, _) =>
        {
            if (status.Text.StartsWith("Obnova dat byla dokončena.", StringComparison.Ordinal))
                File.WriteAllText(Path.Combine(root, "commit"), status.Text);
        };
        confirm.Checked = true;
        ShellUiTests.Capture(shell, Path.Combine(root, "v2-plan.png"));
        V2Click(restore, "apply");
    }

    private static void V2Click(Control page, string name)
    {
        var button = Named<HubButton>(page, name);
        Pump(() => button.Enabled && button.Visible, $"{name} is unavailable.");
        button.PerformClick();
        Application.DoEvents();
    }

    private static void VerifyPublishedSuccessor(MainForm shell, HubPaths live, string scenario, string root)
    {
        var settings = new ShellSettingsStore(live.ShellDirectory).Load().Settings;
        var converter = new ConverterSettingsStore(live.ModuleDirectory(BackupComponentIds.ImageConverter)).Load().State;
        string xml = live.ModuleDirectory(ModuleId);
        var notes = PublishedNotes(live);
        var catalog = Snapshot(xml);
        var links = LinkStore.ParseCurrent(File.ReadAllBytes(PublishedLinks(live)));
        Assert(catalog.Groups.Single().Name == (scenario == "replace" ? E7Incoming : E7Local) &&
            links.Links.Single().Name == (scenario == "replace" ? E7Incoming : E7Local), "The reopened Shell found the wrong XML or Rozcestník data.");
        if (scenario == "replace")
        {
            Assert(notes.SequenceEqual([E7Incoming]) && converter.Draft.Conversion.Quality == 31 && catalog.CatalogSchema == 15 &&
                settings.Theme == HubTheme.Light && shell.BackColor == ShellPalette.For(HubTheme.Light).Canvas,
                "The reopened Shell did not load the restored settings, converter workspace or calendar.");
            Assert(new XmlBackupApprovalStore(live).Approved() == ReadPublishedFile(root, "local-approval") &&
                !new BackupScheduleStore(live).Load().Preferences.Enabled, "The restart overwrote the restored plan or the local XML approval.");
        }
        else if (scenario == "v2")
        {
            // Only the Calendar came from the imported archive; the manual and the imported archive stay listed.
            Assert(notes.SequenceEqual([E7Incoming]) && converter.Draft.Conversion.Quality == 73 && settings.Theme == HubTheme.Dark &&
                Directory.GetFiles(Path.Combine(live.Root, "Backups", "V2", "archives"), "*.rhbackup").Length == 2,
                "The V2 restore changed another component or lost an archive.");
            ShowBackups(shell, 5);
        }
        else
        {
            Assert(notes.SequenceEqual([E7Local, E7Incoming]) && converter.Draft.Conversion.Quality == 64 &&
                catalog.CatalogSchema == 14 && settings.Theme == HubTheme.Dark,
                "Selective merge lost local data, the saved converter draft, or affected another component.");
        }
        ShellUiTests.Capture(shell, Path.Combine(root, "successor.png"));
        File.WriteAllText(Path.Combine(root, "verified"), Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
    }
}
