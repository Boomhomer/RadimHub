using System.Reflection;
using System.Text;
using Microsoft.Data.Sqlite;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.UI;
using RadimHub.XmlFeeds;
using static XmlRestoreFixture;
using FeedCatalog = RadimHub.XmlFeeds.FeedCatalog;

/// <summary>
/// SPB-07E.5: the local approval of the XML free text and the automatic backups of the production Shell over an isolated
/// root. A backup with unapproved text is refused as a whole and says why; the approval binds the exact content, lives
/// only on this computer and no backup or restore carries it. Runs on the UI thread.
/// </summary>
internal static partial class XmlRestorePlanTests
{
    internal static void RegisterBackups(Action<string, Action> run)
    {
        run("SPB-07E.5 a manual backup of all five components needs the local approval of the exact XML text", ManualApproval);
        run("SPB-07E.5 the approval is not exported, survives a restore unchanged and a changed configuration needs a new one",
            ApprovalIsLocal);
        run("SPB-07E.5 a scheduled backup announces a missing approval once, creates nothing and runs after the approval",
            ScheduledApproval);
        run("SPB-07E.5 the background check creates a due backup after the start and never during a restore", BackgroundSchedule);
        run("SPB-09 an unreadable record of automatic backups is announced once, kept unchanged and recovers when moved aside",
            UnreadableRecord);
        run("SPB-09 an unexpected failure of the scheduled task finishes the check and the next check runs", UnexpectedTaskFailure);
        run("SPB-09 the Storage page sizes return points, migration copies and automatic backups read-only, also during a restore",
            StorageUsage);
        run("SPB-07E.5 a running scheduled backup finishes before a selective restore", () => BackupDuringRestore(scheduled: true));
        run("SPB-07E.5 a running manual backup finishes before a selective restore", () => BackupDuringRestore(scheduled: false));
    }

    private static void BackupDuringRestore(bool scheduled)
    {
        using var env = new Env();
        using var c = new Composed(env);
        var book = c.Book();
        const string restoredNote = "Poznámka v obnovované záloze";
        const string currentNote = "Poznámka před obnovou";
        Assert(book.Add(restoredNote, NoteDay, null, NoteKind.Jine).Success, "The restore note was not seeded.");
        string input = c.Export(BackupComponentIds.Kalendar);
        Assert(book.Add(currentNote, NoteDay, null, NoteKind.Jine).Success, "The current note was not seeded.");
        var plan = c.Composition.Lifecycle.Planner.Preview(File.ReadAllBytes(input), [BackupComponentIds.Kalendar], RestoreMode.Replace);
        Assert(plan.CanApply, "The selective restore is not applicable.");

        FreeText(env, c.Paths);
        string xml = c.Paths.ModuleDirectory(BackupComponentIds.XmlFeedExplorer);
        string fingerprint = XmlFeedExplorerBackup.Review(xml).Fingerprint;
        c.Composition.XmlApproval.Approve(fingerprint);
        using var capturedXml = new ManualResetEventSlim();
        using var resumeCapture = new ManualResetEventSlim();
        // Pause the real XML export after it reads its snapshot and before the backup reaches Kalendář.
        var registry = c.Composition.Registry.Backups;
        var adapters = Member<Dictionary<string, BackupAdapter>>(registry, "_adapters");
        adapters[BackupComponentIds.XmlFeedExplorer] = XmlFeedExplorerBackup.Create(xml, () =>
        {
            capturedXml.Set();
            if (!resumeCapture.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException("The capture was not released.");
            return fingerprint;
        });

        string manualPath = Path.Combine(env.Root, "manual-overlap.json");
        string? CapturedFile() => scheduled
            ? Directory.GetFiles(c.Composition.AutomaticBackupDirectory, "radimhub-auto-*.json").SingleOrDefault()
            : File.Exists(manualPath) ? manualPath : null;
        var runner = Member<SettingsAdapters>(c.Shell, "_settingsAdapters").Restore;
        var probe = new RestoreGate(RecoveryStartup.LocalRoot(c.Paths)) { WriterWait = TimeSpan.Zero };
        var coordinator = Member<RestoreCoordinator>(c.Composition.Lifecycle, "_restore");
        bool publishedBeforeRestore = false;
        coordinator.Checkpoint = (point, _) =>
        {
            if (point == RestorePoint.BeforePrepared) publishedBeforeRestore = CapturedFile() is not null;
        };
        Task<RestoreResult>? restore = null;
        Task<ScheduledCheck>? check = null;
        try
        {
            if (scheduled)
            {
                var store = c.Composition.ScheduleStore;
                store.SaveLocal(store.Load(), new() { Enabled = true });
                check = c.Composition.Scheduler!.CheckAsync(manual: false);
            }
            else
            {
                ShowBackups(c.Shell, 0);
                Named<TextBox>(c.Shell, "BackupLocal").Text = manualPath;
                Press(c.Shell, "BackupRun");
            }
            Pump(() => capturedXml.IsSet, "The backup did not reach the XML snapshot.");
            string lockFile = Path.Combine(RecoveryStartup.LocalRoot(c.Paths), "restore.lock");
            Assert(Throws(() => File.Open(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose()) is IOException sharing &&
                (sharing.HResult & 0xFFFF) == 32,
                "The running backup did not hold the shared gate.");
            restore = runner.ApplyAsync(plan, CancellationToken.None);
            Pump(() => Throws(() => probe.EnterWriter().Dispose()) is IOException || restore.IsCompleted,
                "The selective restore did not reach the gate.");
        }
        finally
        {
            resumeCapture.Set();
            if (restore is not null)
            {
                Pump(() => restore.IsCompleted, "The selective restore did not finish after the backup.");
                if (restore.Status == TaskStatus.RanToCompletion && restore.Result.Outcome == RestoreOutcome.Committed)
                {
                    var restart = runner.RestartAsync();
                    Pump(() => restart.IsCompleted, "The old Shell did not close.");
                    Assert(restart.Result, "The old Shell refused the restart.");
                }
            }
        }
        Assert(restore!.Result.Outcome == RestoreOutcome.Committed && publishedBeforeRestore,
            "The selective restore entered before the local backup was published.");
        if (check is not null)
        {
            Pump(() => check.IsCompleted, "The scheduled check did not finish.");
            Assert(check.Result.Status == ScheduledCheckStatus.Created, check.Result.Detail);
        }
        string backupPath = CapturedFile() ?? throw new InvalidOperationException("The backup was not published.");
        var backup = new BackupEngine(registry).ValidateFile(backupPath);
        var calendar = backup.Components.Single(component => component.Id == BackupComponentIds.Kalendar);
        Assert(backup.Components.Count == HubComponents.Required.Length && calendar.Payload.GetProperty("notes").EnumerateArray()
                .Any(note => note.GetProperty("text").GetString() == currentNote),
            "The backup missed the pre-restore calendar.");
        using var live = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(c.CalendarFile));
        Assert(live.RootElement.GetProperty("notes").EnumerateArray().Single().GetProperty("text").GetString() == restoredNote,
            "The selective restore left the later note in the calendar.");
    }

    // A catalog with free text, as a user leaves it: a group and a feed with a local file source.
    private static (FeedCatalog Catalog, Feed Feed) FreeText(Env env, HubPaths paths)
    {
        var catalog = new FeedCatalog(paths.ModuleDirectory(BackupComponentIds.XmlFeedExplorer));
        string source = Path.Combine(env.Root, "approval.xml");
        File.WriteAllText(source, "<feed/>");
        catalog.SaveGroup(new(Id(1601), "Schvalovaná skupina"));
        var feed = new Feed(Id(1602), "Schvalovaný feed", [new(Id(1603), SourceKind.File, source)], [Id(1601)]);
        catalog.SaveFeed(feed);
        SqliteConnection.ClearAllPools();
        return (catalog, feed);
    }

    private static void ChangeFreeText((FeedCatalog Catalog, Feed Feed) seeded)
    {
        seeded.Catalog.SaveFeed(seeded.Feed with { Description = "Pozdější poznámka ke zdroji" });
        SqliteConnection.ClearAllPools();
    }

    private static void ShowBackups(MainForm shell, int tab)
    {
        if (!Tree(shell).Any(control => control.Name == "SettingsWorkspace" && control.Visible))
            typeof(MainForm).GetMethod("ShowSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(shell, null);
        Press(shell, "SettingsSection4");
        Named<TabControl>(shell, "SettingsBackupTabs").SelectedIndex = tab;
        Application.DoEvents();
    }

    private static string Text(Control shell, string name) => Named<Label>(shell, name).Text;

    // Ruční záloha: write the backup and wait for the page to report the end.
    private static string ManualBackup(MainForm shell, string destination)
    {
        Named<TextBox>(shell, "BackupLocal").Text = destination;
        Application.DoEvents();
        Press(shell, "BackupRun");
        Pump(() => !Named<HubButton>(shell, "BackupCancel").Enabled && !Text(shell, "BackupStatus").EndsWith('…'),
            "The manual backup did not finish: " + Text(shell, "BackupStatus"));
        return Text(shell, "BackupStatus");
    }

    // Review the exact content and approve it, as the user does in the manual backup page.
    private static void ReviewAndApprove(MainForm shell, string expectedText)
    {
        ShowBackups(shell, 0);
        Press(shell, "XmlReview");
        Pump(() => Named<HubButton>(shell, "XmlApprove").Enabled, "The review did not offer an approval: " + Text(shell, "XmlApprovalStatus"));
        var review = Named<TextBox>(shell, "XmlReviewText");
        Assert(review.Visible && review.Text.Contains(expectedText, StringComparison.Ordinal),
            "The review does not show the text to approve: " + review.Text);
        Press(shell, "XmlApprove");
        Pump(() => Text(shell, "XmlApprovalStatus").StartsWith("Obsah byl schválen", StringComparison.Ordinal),
            "The approval was not saved: " + Text(shell, "XmlApprovalStatus"));
        Assert(!Named<HubButton>(shell, "XmlApprove").Enabled, "The same content can be approved twice.");
    }

    private static WorkInfo[] Finished(Composed c, string name) =>
        c.Composition.Tasks.Snapshot.Where(task => task.Name == name && task.State != WorkState.Running).ToArray();

    private static string ApprovalFile(HubPaths paths) => Path.Combine(paths.ShellDirectory, XmlBackupApprovalStore.FileName);

    private static void ManualApproval()
    {
        using var env = new Env();
        var paths = new HubPaths(env.Hub);
        FreeText(env, paths);
        using var c = new Composed(env);
        string destination = Path.Combine(env.Root, "manual.json");
        ShowBackups(c.Shell, 0);
        Assert(Named<CheckBox>(c.Shell, "BackupComponentXmlFeedExplorer").Checked &&
            Named<Label>(c.Shell, "XmlApprovalHeading").Visible && !Named<TextBox>(c.Shell, "XmlReviewText").Visible,
            "The approval is not offered next to the selected XML component.");
        Snap(c.Shell, "XmlApprovalStatus", "e5-manual-pending");

        // Without an approval the whole backup is refused with the reason; nothing is silently left out.
        string refused = ManualBackup(c.Shell, destination);
        Assert(refused.StartsWith("Záloha nevznikla", StringComparison.Ordinal) && refused.Contains("schvalte", StringComparison.Ordinal) &&
            !File.Exists(destination), "A backup with unapproved text was not refused clearly: " + refused);
        Assert(Finished(c, "Ruční zálohování").Single() is { State: WorkState.Failed, Error: { } error } &&
            error.StartsWith("Záloha nevznikla", StringComparison.Ordinal), "The status bar did not say why the backup failed.");

        // The approval is refused while the shared gate is held exclusively and the stored approval stays missing.
        using (new RestoreGate(RecoveryStartup.LocalRoot(c.Paths)) { ExclusiveWait = TimeSpan.FromSeconds(20) }.EnterExclusive())
            Assert(Throws(() => c.Composition.XmlApproval.Approve(new string('A', 64))) is IOException && !File.Exists(ApprovalFile(c.Paths)),
                "The approval was written during an exclusive phase.");
        Assert(Throws(() => c.Composition.XmlApproval.Approve("not a fingerprint")) is ArgumentException, "An invalid fingerprint was approved.");

        ReviewAndApprove(c.Shell, "Schvalovaný feed");
        Snap(c.Shell, "XmlApprovalStatus", "e5-manual-approved");
        Assert(File.Exists(ApprovalFile(c.Paths)), "The approval was not stored next to the Shell settings.");
        string created = ManualBackup(c.Shell, destination);
        Assert(created.StartsWith("Místní záloha byla ověřena", StringComparison.Ordinal), "The approved backup was not created: " + created);
        var components = c.Composition.Registry.Backups;
        var validated = new BackupEngine(components).Validate(File.ReadAllBytes(destination));
        Assert(validated.Components.Select(item => item.Id).Order().SequenceEqual(HubComponents.Required.Order()),
            "The backup does not hold all five components.");
        Assert(File.ReadAllText(destination).Contains("Schvalovan", StringComparison.Ordinal), "The approved text is missing.");

        // Without XML the section hides and a selective backup needs no approval.
        Named<CheckBox>(c.Shell, "BackupComponentXmlFeedExplorer").Checked = false;
        Application.DoEvents();
        Assert(!Named<Label>(c.Shell, "XmlApprovalHeading").Visible && !Named<HubButton>(c.Shell, "XmlReview").Visible,
            "The approval stays visible without XML.");
        File.Delete(ApprovalFile(c.Paths));
        string selective = Path.Combine(env.Root, "selective.json");
        Assert(ManualBackup(c.Shell, selective).StartsWith("Místní záloha byla ověřena", StringComparison.Ordinal) &&
            new BackupEngine(components).Validate(File.ReadAllBytes(selective)).Components.Count == HubComponents.Required.Length - 1,
            "A selective backup without XML needed the approval.");
    }

    private static void ApprovalIsLocal()
    {
        using var env = new Env();
        var paths = new HubPaths(env.Hub);
        var catalog = FreeText(env, paths);
        string backup;
        byte[] approval;
        using (var c = new Composed(env))
        {
            // The XML restore needs the migrated catalog (v15 with its marker), which the module creates when it opens.
            c.Shell.OpenModule(BackupComponentIds.XmlFeedExplorer);
            Pump(() => c.Composition.Tasks.IsQuiescent && Directory.Exists(c.Composition.MigrationDirectory) &&
                Directory.GetFiles(c.Composition.MigrationDirectory, "*.db").Length == 1, "The production module did not migrate.");
            ReviewAndApprove(c.Shell, "Schvalovaný feed");
            approval = File.ReadAllBytes(ApprovalFile(c.Paths));
            string fingerprint = c.Composition.XmlApproval.Approved()!;
            backup = Path.Combine(env.Root, "full.json");
            Assert(ManualBackup(c.Shell, backup).StartsWith("Místní záloha byla ověřena", StringComparison.Ordinal), "The backup was not created.");
            string text = File.ReadAllText(backup);
            Assert(!text.Contains(fingerprint, StringComparison.OrdinalIgnoreCase) &&
                !text.Contains("xml-backup-approval", StringComparison.OrdinalIgnoreCase), "The local approval was exported.");

            // Any change of the configuration needs a new approval; the old one does not cover the new content.
            ChangeFreeText(catalog);
            string changed = ManualBackup(c.Shell, Path.Combine(env.Root, "changed.json"));
            Assert(changed.StartsWith("Záloha nevznikla", StringComparison.Ordinal), "A changed configuration used the old approval: " + changed);
            Press(c.Shell, "XmlReview");
            Pump(() => Named<HubButton>(c.Shell, "XmlApprove").Enabled, "The changed content was not offered for approval.");
            Assert(Named<TextBox>(c.Shell, "XmlReviewText").Text.Contains("Pozdější poznámka", StringComparison.Ordinal),
                "The review does not show the changed text.");

            // A restore of the full backup commits and restarts; it neither carries nor writes the approval.
            PreviewRestore(c.Shell, backup, RestoreMode.Replace);
            ConfirmAndApply(c.Shell);
            Pump(() => c.Shell.IsDisposed, () => "The Shell did not close for the restart: " + RestoreStatus(c.Shell) + " | " +
                string.Join(" | ", c.Composition.Tasks.Snapshot.Select(task => $"{task.ModuleId}/{task.Name}/{task.State}/{task.Error}")));
        }
        Assert(File.ReadAllBytes(ApprovalFile(paths)).AsSpan().SequenceEqual(approval), "The restore changed the local approval.");
        // The restored configuration is the approved content again, so the next start exports it without a new approval.
        var next = ShellComposition.Start(paths, RozcestnikFile(env));
        try
        {
            string again = Path.Combine(env.Root, "again.json");
            Task.Run(() => new BackupEngine(next.Registry.Backups).ExportManualAsync(again)).GetAwaiter().GetResult();
            Assert(File.Exists(again), "The restored, approved content was not exported.");
        }
        finally { next.Tasks.Dispose(); }
    }

    private static void ScheduledApproval()
    {
        using var env = new Env();
        var paths = new HubPaths(env.Hub);
        FreeText(env, paths);
        using var c = new Composed(env);
        string automatic = c.Composition.AutomaticBackupDirectory;
        ShowBackups(c.Shell, 1);
        Named<CheckBox>(c.Shell, "ScheduleEnabled").Checked = true;
        Press(c.Shell, "ScheduleSave");
        Assert(Text(c.Shell, "ScheduleStatus").StartsWith("Plán byl uložen", StringComparison.Ordinal) &&
            c.Composition.ScheduleStore.Load().Preferences.Enabled, "The plan was not saved: " + Text(c.Shell, "ScheduleStatus"));

        // Due, but the XML text is not approved: no backup, one clear failed task and a notice on the page.
        Press(c.Shell, "ScheduleCheck");
        Pump(() => Named<HubButton>(c.Shell, "ScheduleCheck").Enabled, "The check did not finish.");
        Assert(Text(c.Shell, "ScheduleStatus").StartsWith("Automatická záloha nevznikla", StringComparison.Ordinal) &&
            Text(c.Shell, "ScheduleApproval") == ShellBackupScheduler.NoticeText && Named<Label>(c.Shell, "ScheduleApproval").Visible,
            "The missing approval was not announced on the page: " + Text(c.Shell, "ScheduleStatus"));
        Snap(c.Shell, "ScheduleApproval", "e5-scheduled-pending");
        Pump(() => Finished(c, ShellBackupScheduler.TaskName).Length == 1, "The status bar did not announce the missing approval.");
        Assert(Finished(c, ShellBackupScheduler.TaskName).Single() is { State: WorkState.Failed, Error: ShellBackupScheduler.NoticeText } &&
            (!Directory.Exists(automatic) || Directory.GetFiles(automatic, "radimhub-auto-*.json").Length == 0),
            "A scheduled backup was created or the task does not say why.");

        // A periodic check of the same content does not repeat the announcement.
        var scheduler = c.Composition.Scheduler!;
        var periodic = scheduler.CheckAsync(manual: false);
        Pump(() => periodic.IsCompleted, "The periodic check did not finish.");
        Assert(periodic.Result.Status == ScheduledCheckStatus.ApprovalRequired && Finished(c, ShellBackupScheduler.TaskName).Length == 1,
            "The periodic check repeated the announcement.");

        // After the approval the notice disappears and the due backup is created with all five components.
        ReviewAndApprove(c.Shell, "Schvalovaný feed");
        ShowBackups(c.Shell, 1);
        Assert(!Named<Label>(c.Shell, "ScheduleApproval").Visible, "The notice stayed after the approval.");
        Press(c.Shell, "ScheduleCheck");
        Pump(() => Named<HubButton>(c.Shell, "ScheduleCheck").Enabled, "The check did not finish.");
        Assert(Text(c.Shell, "ScheduleStatus") == "Automatická záloha byla ověřena.", "The due backup was not created: " + Text(c.Shell, "ScheduleStatus"));
        string created = Directory.GetFiles(automatic, "radimhub-auto-*.json").Single();
        Assert(new BackupEngine(c.Composition.Registry.Backups).Validate(File.ReadAllBytes(created)).Components.Count == HubComponents.Required.Length,
            "The automatic backup does not hold all five components.");
        Assert(Finished(c, ShellBackupScheduler.TaskName).Count(task => task.State == WorkState.Completed) == 1,
            "The created backup was not reported as a task.");
        Snap(c.Shell, "ScheduleStatus", "e5-scheduled-created");

        // Not due again: no task, no file.
        Press(c.Shell, "ScheduleCheck");
        Pump(() => Named<HubButton>(c.Shell, "ScheduleCheck").Enabled, "The check did not finish.");
        Assert(Text(c.Shell, "ScheduleStatus") == "Termín automatické zálohy zatím nenastal." &&
            Finished(c, ShellBackupScheduler.TaskName).Length == 2 && Directory.GetFiles(automatic, "radimhub-auto-*.json").Length == 1,
            "A backup that was not due created a task or a file.");
    }

    private static void UnreadableRecord()
    {
        using var env = new Env();
        using var c = new Composed(env);
        string automatic = c.Composition.AutomaticBackupDirectory;
        string record = Path.Combine(automatic, "automatic-state.json");
        var scheduler = c.Composition.Scheduler!;
        ShowBackups(c.Shell, 1);
        Named<CheckBox>(c.Shell, "ScheduleEnabled").Checked = true;
        Press(c.Shell, "ScheduleSave");
        Press(c.Shell, "ScheduleCheck");
        Pump(() => Named<HubButton>(c.Shell, "ScheduleCheck").Enabled, "The first check did not finish.");
        Assert(Text(c.Shell, "ScheduleStatus") == "Automatická záloha byla ověřena.", "The first backup failed: " + Text(c.Shell, "ScheduleStatus"));
        string backup = Directory.GetFiles(automatic, "radimhub-auto-*.json").Single();
        byte[] backupBytes = File.ReadAllBytes(backup);
        byte[] valid = File.ReadAllBytes(record);

        // An empty record: the manual check says why, the page keeps the notice, one failed task, nothing rewritten.
        File.WriteAllBytes(record, []);
        Press(c.Shell, "ScheduleCheck");
        Pump(() => Named<HubButton>(c.Shell, "ScheduleCheck").Enabled, "The check of the empty record did not finish.");
        Assert(Text(c.Shell, "ScheduleStatus") == "Automatická záloha nevznikla, protože evidenci automatických záloh nelze přečíst." &&
            Text(c.Shell, "ScheduleApproval") == ShellBackupScheduler.StateNoticeText && Named<Label>(c.Shell, "ScheduleApproval").Visible,
            "The unreadable record was not announced on the page: " + Text(c.Shell, "ScheduleStatus"));
        SnapVariants(c.Shell, "ScheduleApproval", "spb09-unreadable-record");
        WorkInfo[] Unreadable() => Finished(c, ShellBackupScheduler.TaskName)
            .Where(task => task is { State: WorkState.Failed, Error: ShellBackupScheduler.StateNoticeText }).ToArray();
        Pump(() => Unreadable().Length == 1, "The status bar did not announce the unreadable record.");

        // The periodic checks of a truncated record and of an unknown field report it without a new announcement.
        byte[] unknownField = Encoding.UTF8.GetBytes("{\"futureField\":1," + Encoding.UTF8.GetString(valid)[1..]);
        foreach (byte[] damaged in new[] { valid[..^5], unknownField })
        {
            File.WriteAllBytes(record, damaged);
            var periodic = scheduler.CheckAsync(manual: false);
            Pump(() => periodic.IsCompleted, "The periodic check did not finish.");
            Assert(periodic.Result.Status == ScheduledCheckStatus.StateUnreadable && Unreadable().Length == 1 &&
                File.ReadAllBytes(record).AsSpan().SequenceEqual(damaged),
                "The periodic check repeated the announcement or changed the record: " + periodic.Result.Detail);
        }
        Assert(File.ReadAllBytes(backup).AsSpan().SequenceEqual(backupBytes) &&
            Directory.GetFiles(automatic, "radimhub-auto-*.json").Length == 1, "An unreadable record changed the backups.");

        // The documented fix: move the record aside and check again; the notice disappears and a new record starts.
        File.Move(record, Path.Combine(env.Root, "automatic-state.moved.json"));
        Press(c.Shell, "ScheduleCheck");
        Pump(() => Named<HubButton>(c.Shell, "ScheduleCheck").Enabled, "The check after the fix did not finish.");
        Assert(Text(c.Shell, "ScheduleStatus") == "Automatická záloha byla ověřena." && !Named<Label>(c.Shell, "ScheduleApproval").Visible &&
            File.ReadAllBytes(backup).AsSpan().SequenceEqual(backupBytes) && Directory.GetFiles(automatic, "radimhub-auto-*.json").Length == 2,
            "The check did not recover after the record was moved aside: " + Text(c.Shell, "ScheduleStatus"));
    }

    private static void UnexpectedTaskFailure()
    {
        using var env = new Env();
        using var c = new Composed(env);
        var scheduler = c.Composition.Scheduler!;
        var store = c.Composition.ScheduleStore;
        store.SaveLocal(store.Load(), new() { Enabled = true });
        var field = typeof(ShellBackupScheduler).GetField("_backups", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var real = (AutomaticBackups)field.GetValue(scheduler)!;
        // An error outside the expected file and data errors, thrown inside the tracked task.
        var failing = new BackupEngine(c.Composition.Registry.Backups, null,
            () => throw new InvalidOperationException("Syntetické neočekávané selhání."));
        field.SetValue(scheduler, new AutomaticBackups(failing, c.Composition.AutomaticBackupDirectory));
        try
        {
            var check = scheduler.CheckAsync(manual: true);
            Pump(() => check.IsCompleted, "The check waited for a task that had already failed.");
            Assert(check.Result is { Status: ScheduledCheckStatus.Failed, Detail: "Automatickou zálohu se nepodařilo vytvořit." },
                "The unexpected failure was not reported: " + check.Result.Detail);
            Pump(() => Finished(c, ShellBackupScheduler.TaskName).Any(task => task.State == WorkState.Failed),
                "The failed task did not finish in the status bar.");
        }
        finally { field.SetValue(scheduler, real); }

        // The scheduler is free again: the next check is not refused as running and creates the due backup.
        var next = scheduler.CheckAsync(manual: true);
        Pump(() => next.IsCompleted, "The next check did not finish.");
        Assert(next.Result.Status == ScheduledCheckStatus.Created, "The scheduler stayed busy after the failure: " + next.Result.Detail);
    }

    private static void StorageUsage()
    {
        using var env = new Env();
        using var c = new Composed(env);
        string recovery = RecoveryStartup.LocalRoot(c.Paths);
        string completed = Path.Combine(recovery, "completed-" + Guid.NewGuid().ToString("N"));
        Write(Path.Combine(completed, "copy-0.bin"), 3072);
        Write(Path.Combine(c.Composition.MigrationDirectory, "catalog-v14.db"), 5120);
        Write(Path.Combine(recovery, "staging-" + Guid.NewGuid().ToString("N"), "copy-0.bin"), 1024);
        Write(Path.Combine(c.Composition.AutomaticBackupDirectory, $"radimhub-auto-{Guid.NewGuid():N}.json"), 2048);
        Write(Path.Combine(c.Composition.AutomaticBackupDirectory, "automatic-state.json"), 100);
        // A junction inside a return point to a large folder elsewhere is neither followed nor counted.
        string outside = Path.Combine(env.Root, "outside");
        Write(Path.Combine(outside, "large.bin"), 4 << 20);
        string junction = Path.Combine(completed, "redirected");
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{outside}\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!)
        {
            mklink.WaitForExit();
            Assert(mklink.ExitCode == 0 && new DirectoryInfo(junction).Attributes.HasFlag(FileAttributes.ReparsePoint), "Could not create the junction.");
        }
        try { MeasureStorage(c, recovery, outside); }
        finally { Directory.Delete(junction); }
    }

    private static void Write(string path, int bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
    }

    private static void MeasureStorage(Composed c, string recovery, string outside)
    {
        // Folder times in a listing are updated lazily by NTFS, so the snapshot compares files and folder names.
        string Snapshot() => string.Join("\n", new DirectoryInfo(recovery).EnumerateFileSystemInfos("*", new EnumerationOptions
            { RecurseSubdirectories = true, AttributesToSkip = 0 }).OrderBy(entry => entry.FullName, StringComparer.Ordinal)
            .Select(entry => entry is FileInfo file ? $"{file.FullName}|{file.LastWriteTimeUtc.Ticks}|{file.Length}" : entry.FullName));
        string before = Snapshot();

        // A restore holds restore.lock exclusively; the overview neither waits for it nor needs it.
        using (File.Open(Path.Combine(recovery, "restore.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            if (!Tree(c.Shell).Any(control => control.Name == "SettingsWorkspace" && control.Visible))
                typeof(MainForm).GetMethod("ShowSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(c.Shell, null);
            Press(c.Shell, "SettingsSection5");
            Pump(() => Text(c.Shell, "SettingsStorageUsage").StartsWith("Dokončené", StringComparison.Ordinal),
                () => "The overview did not finish during a held gate: " + Text(c.Shell, "SettingsStorageUsage"));
        }
        string text = Text(c.Shell, "SettingsStorageUsage");
        Assert(text.Contains("Dokončené body návratu (Recovery\\completed-…): 1 · 3,0 kB", StringComparison.Ordinal) &&
            text.Contains("Migrační kopie katalogu XML (Recovery\\catalog-migration): 1 · 5,0 kB", StringComparison.Ordinal) &&
            text.Contains("Automatické zálohy (Backups\\Automatic): 1 · 2,0 kB", StringComparison.Ordinal) &&
            text.Contains("ostatní obsah složky Recovery, který nemažte: 1,0 kB", StringComparison.Ordinal) &&
            text.EndsWith(recovery, StringComparison.Ordinal), "Wrong overview: " + text);
        Assert(Text(c.Shell, "SettingsStorageCleanup").Contains("pending, active a staging-", StringComparison.Ordinal),
            "The page does not say what must never be removed.");
        Assert(Snapshot() == before && File.Exists(Path.Combine(outside, "large.bin")), "The overview changed the recovery folder: " +
            string.Join(" ; ", Snapshot().Split('\n').Except(before.Split('\n'))));
        SnapVariants(c.Shell, "SettingsStorageUsage", "spb09-storage-usage");

        // A repeated measurement follows a change; the size format stays readable.
        Write(Path.Combine(recovery, "completed-" + Guid.NewGuid().ToString("N"), "copy-0.bin"), 1536);
        Press(c.Shell, "SettingsStorageMeasure");
        Pump(() => Text(c.Shell, "SettingsStorageUsage").Contains("2 · 4,5 kB", StringComparison.Ordinal),
            () => "The repeated measurement did not count the new return point: " + Text(c.Shell, "SettingsStorageUsage"));
        Assert(ShellStorageUsage.Format(0) == "0 B" && ShellStorageUsage.Format(1023) == "1023 B" &&
            ShellStorageUsage.Format(2_576_980_378) == "2,4 GB" && ShellStorageUsage.Format(150L << 20) == "150 MB",
            "Wrong size format.");
    }

    private static void BackgroundSchedule()
    {
        using var env = new Env();
        var paths = new HubPaths(env.Hub);
        // A plan saved by a previous session; the catalog has no free text, so no approval is needed.
        var seeding = ShellComposition.Start(paths, RozcestnikFile(env));
        try { seeding.ScheduleStore.SaveLocal(seeding.ScheduleStore.Load(), new() { Enabled = true }); }
        finally { seeding.Tasks.Dispose(); }
        var first = ShellBackupScheduler.FirstCheck;
        ShellBackupScheduler.FirstCheck = TimeSpan.FromMilliseconds(300);
        try
        {
            using var c = new Composed(env);
            string automatic = c.Composition.AutomaticBackupDirectory;
            Pump(() => Finished(c, ShellBackupScheduler.TaskName).Any(task => task.State == WorkState.Completed),
                "The background check did not create the due backup.");
            Assert(Directory.GetFiles(automatic, "radimhub-auto-*.json").Length == 1, "The background backup is missing.");

            // While the restore holds the lifecycle, no check starts and nothing is written.
            var scheduler = c.Composition.Scheduler!;
            File.Delete(Path.Combine(automatic, "automatic-state.json"));
            typeof(RecoveryLifecycle).GetField("_operating", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(c.Composition.Lifecycle, true);
            try
            {
                var check = scheduler.CheckAsync(manual: false);
                Pump(() => check.IsCompleted, "The check did not finish.");
                Assert(check.Result.Status == ScheduledCheckStatus.Unavailable && Directory.GetFiles(automatic, "radimhub-auto-*.json").Length == 1,
                    "A backup started during a restore.");
            }
            finally
            {
                typeof(RecoveryLifecycle).GetField("_operating", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(c.Composition.Lifecycle, false);
            }
        }
        finally { ShellBackupScheduler.FirstCheck = first; }
    }

    private static void Pump(Func<bool> condition, Func<string> diagnostic)
    {
        try { Pump(condition, "pending"); }
        catch (TimeoutException) { throw new TimeoutException(diagnostic()); }
    }

    // SPB-09: the visual check of a new message in both themes and at the minimum window size.
    private static void SnapVariants(MainForm shell, string label, string name)
    {
        var size = shell.Size;
        Snap(shell, label, name);
        try
        {
            shell.SetTheme(HubTheme.Light);
            Application.DoEvents();
            Snap(shell, label, name + "-light");
            shell.Size = shell.MinimumSize;
            shell.PerformLayout();
            Application.DoEvents();
            Snap(shell, label, name + "-light-min");
        }
        finally
        {
            shell.SetTheme(HubTheme.Dark);
            shell.Size = size;
            Application.DoEvents();
        }
    }

    // A page of the production Shell for the visual check of its approval and schedule messages.
    private static void Snap(MainForm shell, string label, string name)
    {
        if (_restoreShots is null) return;
        Directory.CreateDirectory(_restoreShots);
        var target = Named<Label>(shell, label);
        for (Control? parent = target.Parent; parent is not null; parent = parent.Parent)
            if (parent is ScrollableControl { AutoScroll: true } scroll) { scroll.ScrollControlIntoView(target); break; }
        ShellUiTests.Capture(shell, Path.Combine(_restoreShots, name + ".png"));
    }
}
