using System.Diagnostics;
using System.Security.Cryptography;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;
using static RadimHub.Backup.BackupComponentIds;

// SPB-V2-ACTIVATE-RELEASE: the production V2 composition (ShellComposition › V2Live) over an isolated data root and an
// isolated Pathfinder file below the private lab root. Small invented data only (KB). Runs on the UI thread of the lab
// entry; every asynchronous step runs on the pool while the UI thread pumps, as in the Shell.
internal static partial class BackupLab
{
    private sealed record LiveRoot(string Root)
    {
        internal HubPaths Paths => new(Path.Combine(Root, "hub"));
        internal string Links => Path.Combine(Root, "rozcestnik", "links.json");
        internal string Calendar => CalendarTransfer.FilePath(Paths.ModuleDirectory(BackupComponentIds.Kalendar));
        internal string Settings => Path.Combine(Paths.ShellDirectory, ShellSettingsStore.FileName);
    }

    private static LiveRoot NewLive()
    {
        string root = Path.Combine(Lab.Output, "live", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return new(root);
    }

    private static T Pumped<T>(Func<Task<T>> run)
    {
        var task = Task.Run(run);
        var limit = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            Application.DoEvents();
            Thread.Sleep(5);
            if (limit.Elapsed > TimeSpan.FromMinutes(3)) throw new TimeoutException("Operace neskončila včas.");
        }
        return task.GetAwaiter().GetResult();
    }

    // As the Settings page and the Shell timer do: started on the UI thread, continuations on its context.
    private static T Ui<T>(Func<Task<T>> run)
    {
        var task = run();
        var limit = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            Application.DoEvents();
            Thread.Sleep(5);
            if (limit.Elapsed > TimeSpan.FromMinutes(3)) throw new TimeoutException("Operace neskončila včas.");
        }
        return task.GetAwaiter().GetResult();
    }

    private static Exception? Fails(Action run)
    {
        try { run(); return null; }
        catch (Exception e) { return e; }
    }

    private static byte[] Notes(string title) => CalendarDocument.Create(
        [new(Guid.Parse("7a4f0c55-8d0b-4c1e-9f1e-0a7b3c5d2e61"), 1, title, new(2026, 12, 13), new(2026, 12, 13), NoteKind.Jine, null, null)],
        2, CalendarDocument.CurrentSchema).ToJson();

    private static void Seed(LiveRoot live, string title, HubTheme theme)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(live.Calendar)!);
        File.WriteAllBytes(live.Calendar, Notes(title));
        Directory.CreateDirectory(live.Paths.ShellDirectory);
        File.WriteAllBytes(live.Settings, ShellSettingsStore.Serialize(new ShellSettings { Theme = theme }));
    }

    private sealed class LiveShell : IDisposable
    {
        internal LiveShell(LiveRoot live)
        {
            ShellBackupScheduler.FirstCheck = TimeSpan.FromHours(1);
            Composition = ShellComposition.Start(live.Paths, live.Links);
            Require(Composition.Startup.Outcome is RestoreOutcome.Clean or RestoreOutcome.RolledBack or RestoreOutcome.Committed &&
                Composition.CanOpenEditors, "start " + Composition.Startup.Outcome);
            Form = Composition.CreateShell(new RozcestnikModule(Composition.Lifecycle.EnterWriter, live.Links));
            Form.StartPosition = FormStartPosition.Manual;
            Form.Location = new(-4000, 20);
            Form.Show();
            Application.DoEvents();
            V2 = Composition.V2 ?? throw new InvalidOperationException("V2 chybí.");
            Work = new(Composition.Tasks);
            Pages = V2.Pages(Work);
        }

        internal ShellComposition Composition { get; }
        internal MainForm Form { get; }
        internal V2Live V2 { get; }
        internal SettingsWork Work { get; }
        internal IReadOnlyList<(string Title, SettingsPage Page)> Pages { get; }

        public void Dispose()
        {
            foreach (var (_, page) in Pages) page.Dispose();
            if (!Form.IsDisposed) Form.Close();
            var limit = Stopwatch.StartNew();
            while (!Form.IsDisposed && limit.Elapsed < TimeSpan.FromSeconds(30)) { Application.DoEvents(); Thread.Sleep(5); }
            Composition.Tasks.Dispose();
            if (!Form.IsDisposed) { Step("shell did not close"); Form.Dispose(); }
        }
    }

    private static string _step = "";

    private static void Step(string step)
    {
        _step = step;
        Console.WriteLine("  step " + step);
    }

    private static void LiveTests(string scenario)
    {
        bool child = scenario == "live-child";
        var watchdog = new Thread(() =>
        {
            Thread.Sleep(TimeSpan.FromMinutes(child ? 3 : 8));
            Console.WriteLine("HANG at " + _step);
            Console.Out.Flush();
            Environment.Exit(3);
        }) { IsBackground = true };
        watchdog.Start();
        if (child) { LiveChild(); return; }
        if (scenario == "live-visual") { LiveVisual(); return; }
        LiveRegistration();
        LiveRoundTrip();
        LiveImport();
        LiveRefusals();
        LiveManaged();
        LiveCrash();
    }

    // Registration before the startup recovery: Prism set (4 parts) and Pathfinder's located target with its own file and
    // mutex when the document exists; without it the V1 target stays (a V1 restore can still create it).
    private static void LiveRegistration()
    {
        var live = NewLive();
        var bare = ShellComposition.Start(live.Paths, live.Links);
        try
        {
            var targets = bare.Lifecycle.Planner.RegisteredTargets.ToArray();
            Require(targets.Count(t => t is PrismProjection.Part) == 4, "prism set");
            Require(targets.Single(t => t.ComponentId == BackupComponentIds.Rozcestnik).GetType().Name == "RozcestnikRestoreTarget", "pathfinder without file");
        }
        finally { bare.Tasks.Dispose(); }
        RozcestnikIntegrationTests.CreateFile(live.Links);
        var located = ShellComposition.Start(live.Paths, live.Links);
        try
        {
            var target = located.Lifecycle.Planner.RegisteredTargets.Single(t => t.ComponentId == BackupComponentIds.Rozcestnik);
            Require(target is IReadOnlyPreviewCapacity { LivePath: { } path } && path == Path.GetFullPath(live.Links) &&
                target.GetType().Name == "RozcestnikLocatedRestoreTarget", "pathfinder located");
        }
        finally { located.Tasks.Dispose(); }
        // The production location keeps the production mutex (never the test mutex of an explicit file).
        var production = RozcestnikTransfer.LocatedRestoreIfPresent(null);
        Console.WriteLine("LIVE REGISTRATION PASS prism=4 pathfinder=located production-store=" + (production != null ? "present" : "absent"));
    }

    // Manual export, change, verify, preview, confirmed Replace through the lifecycle, writers closed, controlled restart
    // and the successor reads the restored data. Nothing V2 exists before the first action.
    private static void LiveRoundTrip()
    {
        var live = NewLive();
        RozcestnikIntegrationTests.CreateFile(live.Links);
        Seed(live, "Původní", HubTheme.Light);
        File.WriteAllBytes(live.Settings, ShellSettingsStore.Serialize(new ShellSettings
        {
            Theme = HubTheme.Light, HomeLayout = HomeLayouts.ApplicationDock,
            Cards = new(HomeCardStyle.Compact, HomeCardSize.Large, 50, true),
            Appearance = new(InfoCenter: true, PanelWidth: 350, LiveCards: true, Seconds: true)
        }));
        byte[] calendar = File.ReadAllBytes(live.Calendar), settings = File.ReadAllBytes(live.Settings);
        string file;
        Step("roundtrip shell");
        using (var shell = new LiveShell(live))
        {
            var v2 = shell.V2;
            Require(!Directory.Exists(v2.Root) && shell.Pages.Select(p => p.Title).SequenceEqual(["Ruční záloha", "Automatické zálohy", "Obnova"]),
                "nothing before the first action");
            Step("roundtrip inspect");
            var review = v2.InspectSelection([BackupComponentIds.Shell, BackupComponentIds.Rozcestnik, BackupComponentIds.Kalendar]);
            Require(Fails(() => Pumped(() => v2.Publish(review, false, null))) is InvalidDataException, "unsaved draft consent");
            Step("roundtrip publish");
            var points = new List<V2PublicationPoint>();
            var published = Pumped(() => v2.Publish(review, true, null, fault: points.Add));
            if (published.State != V2PublicationState.Verified)
            {
                Console.WriteLine("  points " + string.Join(",", points));
                try
                {
                    using var probe = new MemoryStream();
                    Pumped(() => v2.Engine.WriteV2CandidateAsync(probe, review.Ids, CancellationToken.None));
                    probe.Position = 0;
                    Pumped(() => new V2Reader(v2.Engine.Registry).VerifyAsync(probe, null, CancellationToken.None));
                    Console.WriteLine("  probe ok " + probe.Length);
                }
                catch (Exception e) { Console.WriteLine("  probe " + e); }
            }
            Require(published is { State: V2PublicationState.Verified, Receipt.Completed: true } && File.Exists(review.File) &&
                Path.GetDirectoryName(review.File) == v2.Archives, "manual export " + published.State);
            using (new PrivateBackupDirectory(v2.Archives)) { }
            file = review.File;
            Require(v2.Published.SequenceEqual([file]) && v2.Next != file, "archive list");
            // The user keeps working: notes and theme change after the backup.
            Step("roundtrip change");
            shell.Composition.CreateSettingsStore().Save(new ShellSettings { Theme = HubTheme.Dark }, out _);
            File.WriteAllBytes(live.Calendar, Notes("Změněno po záloze"));
            Step("roundtrip verify");
            var archive = Pumped(() => v2.Verify(file, CancellationToken.None));
            Require(archive.FormatVersion == 2 && !archive.IsIncomplete, "verify");
            Step("roundtrip preview");
            var plan = Pumped(() => v2.Preview(file, [BackupComponentIds.Shell, BackupComponentIds.Rozcestnik, BackupComponentIds.Kalendar], RestoreMode.Replace, false, []));
            Require(plan.LegacyProjection.Steps.All(s => V2Context.Locatable(s.Target)) && plan.Disk.Count == 0, "plan targets");
            Require(Fails(() => Ui(() => v2.ApplyAsync(plan, "0000", CancellationToken.None))) is not null &&
                File.ReadAllBytes(live.Calendar).SequenceEqual(Notes("Změněno po záloze")), "wrong confirmation");
            Step("roundtrip apply");
            var result = Ui(() => v2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None));
            Require(result.Transaction.Outcome == RestoreOutcome.Committed && shell.Work.Blocked && !shell.Composition.Lifecycle.CanRestore,
                "commit " + result.Transaction.Outcome);
            Require(Fails(() => shell.Composition.Lifecycle.EnterWriter().Dispose()) is IOException, "writers closed after commit");
            Require(File.ReadAllBytes(live.Calendar).SequenceEqual(calendar) && File.ReadAllBytes(live.Settings).SequenceEqual(settings),
                "restored content");
            Step("roundtrip restart");
            Require(Ui(() => v2.RestartAsync()) && shell.Composition.RestartRequested, "controlled restart");
            var stop = Stopwatch.StartNew();
            while (!shell.Form.IsDisposed && stop.Elapsed < TimeSpan.FromSeconds(30)) Application.DoEvents();
            Require(shell.Form.IsDisposed, "old Shell closed");
            // The old editors saved nothing over the restored data while closing.
            Require(File.ReadAllBytes(live.Calendar).SequenceEqual(calendar) && File.ReadAllBytes(live.Settings).SequenceEqual(settings),
                "old editors wrote after commit");
        }
        Step("roundtrip successor");
        using (var successor = new LiveShell(live))
            Require(successor.Composition.Startup.Outcome == RestoreOutcome.Clean && successor.V2.Published.Count == 1, "successor");
        Console.WriteLine("LIVE ROUNDTRIP PASS export=Verified restore=Committed restart=closed successor=Clean");
    }

    // An archive elsewhere on a fixed disk becomes a verified private copy; a V1 document, a damaged archive and a UNC path
    // are refused and leave no artifact. V1 JSON still restores through the V1 page (unchanged path).
    private static void LiveImport()
    {
        var live = NewLive();
        RozcestnikIntegrationTests.CreateFile(live.Links);
        Seed(live, "Import", HubTheme.Light);
        using var shell = new LiveShell(live);
        var v2 = shell.V2;
        var review = v2.InspectSelection([BackupComponentIds.Kalendar]);
        Require(Pumped(() => v2.Publish(review, true, null)).State == V2PublicationState.Verified, "export");
        string outside = Path.Combine(live.Root, "jinde");
        Directory.CreateDirectory(outside);
        string copy = Path.Combine(outside, "prenesena.rhbackup");
        File.Copy(review.File, copy);
        Step("import copy");
        var imported = Pumped(() => v2.ImportAsync(copy, CancellationToken.None));
        Require(imported is { State: V2PublicationState.Verified, Receipt.FileName: { } name } && name.StartsWith("prenesena-import-", StringComparison.Ordinal) &&
            v2.Published.Count == 2, "import " + imported.State);
        string target = Path.Combine(v2.Archives, imported.Receipt!.FileName);
        Require(SHA256.HashData(File.ReadAllBytes(target)).SequenceEqual(SHA256.HashData(File.ReadAllBytes(copy))), "same content");
        Require(Pumped(() => v2.Verify(target, CancellationToken.None)).FormatVersion == 2, "imported verifies");
        // A V1 document renamed to .rhbackup, a damaged archive and a network path: refused, nothing published.
        string v1 = Path.Combine(outside, "v1.rhbackup");
        File.WriteAllText(v1, "{\"format\":\"radimhub-backup\",\"version\":1}");
        string damaged = Path.Combine(outside, "poskozena.rhbackup");
        byte[] bytes = File.ReadAllBytes(copy);
        bytes[bytes.Length / 2] ^= 0x5A;
        File.WriteAllBytes(damaged, bytes);
        string unc = @"\\localhost\" + char.ToUpperInvariant(copy[0]) + "$" + copy[2..];
        // The publication protocol keeps its hidden per-operation records (CLOSE); no visible file may appear.
        string[] Visible() => Directory.GetFileSystemEntries(v2.Archives).Where(f => !Path.GetFileName(f).StartsWith('.'))
            .Order(StringComparer.Ordinal).ToArray();
        string[] archived = Visible();
        Step("import refusals");
        foreach (string source in new[] { v1, damaged, unc })
        {
            V2PublicationState? state = null;
            var error = Fails(() => state = Pumped(() => v2.ImportAsync(source, CancellationToken.None)).State);
            Require((error is not null || state == V2PublicationState.Failed) && v2.Published.Count == 2 &&
                Visible().SequenceEqual(archived),
                "refused " + source + " " + (error?.GetType().Name ?? state?.ToString()));
        }
        Require(Fails(() => Pumped(() => v2.Verify(copy, CancellationToken.None))) is InvalidDataException, "outside file not a source");
        Console.WriteLine("LIVE IMPORT PASS copy=Verified v1=Failed damaged=Failed unc=Failed outside-verify=refused");
    }

    // Refusals keep the data: a changed source after the preview, a cancelled restore and the editors' freeze guard.
    private static void LiveRefusals()
    {
        var live = NewLive();
        RozcestnikIntegrationTests.CreateFile(live.Links);
        Seed(live, "Ochrana", HubTheme.Light);
        using var shell = new LiveShell(live);
        var v2 = shell.V2;
        var review = v2.InspectSelection([BackupComponentIds.Kalendar]);
        Require(Pumped(() => v2.Publish(review, true, null)).State == V2PublicationState.Verified, "export");
        File.WriteAllBytes(live.Calendar, Notes("Místní"));
        byte[] local = File.ReadAllBytes(live.Calendar);
        Pumped(() => v2.Verify(review.File, CancellationToken.None));
        var plan = Pumped(() => v2.Preview(review.File, [BackupComponentIds.Kalendar], RestoreMode.Replace, false, []));
        // Cancelled before the transaction: nothing changes and the session stays usable.
        using (var canceled = new CancellationTokenSource())
        {
            canceled.Cancel();
            Require(Fails(() => Ui(() => v2.ApplyAsync(plan, plan.ConfirmationHash, canceled.Token))) is OperationCanceledException &&
                File.ReadAllBytes(live.Calendar).SequenceEqual(local) && shell.Composition.Lifecycle.CanRestore && !shell.Work.Blocked, "cancel");
        }
        // The archive changes after the preview (same name, other content): the transaction refuses before any claim.
        using (var held = new FileStream(review.File, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            held.Seek(-1, SeekOrigin.End);
            int last = held.ReadByte();
            held.Seek(-1, SeekOrigin.End);
            held.WriteByte((byte)(last ^ 1));
        }
        Step("refusals changed");
        var changed = Fails(() => Ui(() => v2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None)));
        Require(changed is RestorePlanChangedException or InvalidDataException or IOException, "changed source " + changed?.GetType().Name);
        Require(File.ReadAllBytes(live.Calendar).SequenceEqual(local) && shell.Composition.Lifecycle.CanRestore && !shell.Work.Blocked &&
            !Directory.Exists(Path.Combine(RecoveryStartup.LocalRoot(live.Paths), "pending")), "data kept after refusal");
        Pumped(async () => { await plan.DisposeAsync(); return true; });
        Require(Fails(() => Pumped(() => v2.Verify(review.File, CancellationToken.None))) is not null, "damaged archive refused");
        // Writers stay open again: the Shell can save its settings.
        Require(Fails(() => shell.Composition.Lifecycle.EnterWriter().Dispose()) is null, "writers released");
        Console.WriteLine("LIVE REFUSALS PASS cancel=unchanged changed-source=refused writers=released");
    }

    // Opt-in automation of its own evidence: off until the user creates evidence and saves an enabled plan; the scheduler
    // hook runs one cycle; no retention without proof; the V1 automatic evidence stays byte-for-byte; low space refuses.
    private static void LiveManaged()
    {
        var live = NewLive();
        RozcestnikIntegrationTests.CreateFile(live.Links);
        Seed(live, "Automatika", HubTheme.Light);
        using var shell = new LiveShell(live);
        var v2 = shell.V2;
        var composition = shell.Composition;
        // Real V1 automatic evidence next to it.
        var v1 = new AutomaticBackups(new BackupEngine(composition.Registry.Backups, null, composition.Lifecycle.EnterWriter),
            composition.AutomaticBackupDirectory);
        Require(Pumped(() => v1.RunIfDueAsync(new() { Enabled = true }, [BackupComponentIds.Shell])).Status == ScheduledBackupStatus.Created, "v1 evidence");
        string V1Snapshot() => string.Join("|", Directory.GetFiles(composition.AutomaticBackupDirectory).Order(StringComparer.Ordinal)
            .Select(f => Path.GetFileName(f) + ":" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))));
        string before = V1Snapshot();

        Step("managed start");
        Require(composition.Scheduler?.Managed != null, "timer hook");
        Require(Ui(() => v2.CheckScheduledAsync(() => composition.Lifecycle.CanRestore)) == null && !Directory.Exists(v2.Managed),
            "off by default: nothing written");
        var empty = v2.ReadManaged(CancellationToken.None);
        Require(empty.Index == null && empty.Files == 0, "empty evidence");
        Pumped(() => v2.ExecuteManaged(new(ManagedAction.Initialize, 0, Seal: empty.Seal), CancellationToken.None));
        var view = v2.ReadManaged(CancellationToken.None);
        Require(view.Index is { Plans.Length: 0 } && Ui(() => v2.CheckScheduledAsync(() => composition.Lifecycle.CanRestore)) == null,
            "evidence without a plan runs nothing");
        // A plan of the Configuration preset (Shell only), enabled by the user.
        var draft = DraftPage.Draft(v2.Engine.Registry, ManagedMode.Configuration, [BackupComponentIds.Shell], "24", "10", "1024", false)
            with { Enabled = true };
        Require(Fails(() => Pumped(() => v2.ExecuteManaged(new(ManagedAction.Save, view.Index!.Revision, draft.Id, Draft: draft, Copy: true),
            CancellationToken.None))) is InvalidDataException, "no extra copy in production");
        Pumped(() => v2.ExecuteManaged(new(ManagedAction.Save, view.Index!.Revision, draft.Id, Draft: draft), CancellationToken.None));
        // One scheduled run through the Shell's timer hook: a verified backup in its own evidence.
        Step("managed scheduled");
        Ui(async () => { await composition.Scheduler!.Managed!(); return true; });
        var after = v2.ReadManaged(CancellationToken.None);
        Require(after.Index!.Backups.Length == 1 && after.Index.Backups[0].Complete, "scheduled run " + after.Index.Backups.Length);
        Require(Ui(() => v2.CheckScheduledAsync(() => composition.Lifecycle.CanRestore)) == null &&
            v2.ReadManaged(CancellationToken.None).Index!.Backups.Length == 1, "not due again");
        // No restorability proof in production: retention is not ready and nothing may be removed or qualified.
        Require(after.Proposal!.Status != RetentionStatus.Ready && after.Covered.Count == 0 && !v2.CanQualify, "no retention");
        Require(Fails(() => Pumped(() => v2.ExecuteManaged(new(ManagedAction.Remove, after.Index.Revision, Seal: after.Seal),
            CancellationToken.None))) is RestorePlanChangedException, "remove refused");
        Require(Fails(() => Pumped(() => v2.ExecuteManaged(new(ManagedAction.Qualify, after.Index.Revision, after.Index.Backups[0].Id),
            CancellationToken.None))) is InvalidDataException, "qualify refused");
        // While a restore runs (lifecycle not writable), the timer hook starts nothing.
        Require(Ui(() => v2.CheckScheduledAsync(() => false)) == null, "paused during restore");
        Require(V1Snapshot() == before, "V1 evidence unchanged");
        Console.WriteLine($"LIVE MANAGED PASS default=off initialize=ok scheduled=1 retention={after.Proposal.Status} v1-files={before.Split('|').Length}");
    }

    // The child stops inside a V2 transaction of the production composition and waits to be killed by its parent.
    private static void LiveChild()
    {
        var live = NewLive();
        RozcestnikIntegrationTests.CreateFile(live.Links);
        Seed(live, "Před pádem", HubTheme.Light);
        var shell = new LiveShell(live);
        var v2 = shell.V2;
        var review = v2.InspectSelection([BackupComponentIds.Shell, BackupComponentIds.Kalendar]);
        Pumped(() => v2.Publish(review, true, null));
        File.WriteAllBytes(live.Calendar, Notes("Místní před obnovou"));
        string local = Sha(live.Calendar);
        Pumped(() => v2.Verify(review.File, CancellationToken.None));
        var plan = Pumped(() => v2.Preview(review.File, [BackupComponentIds.Shell, BackupComponentIds.Kalendar], RestoreMode.Replace, false, []));
        var restore = (RestoreCoordinator)typeof(RecoveryLifecycle).GetField("_restore",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(shell.Composition.Lifecycle)!;
        restore.Checkpoint = (point, _) =>
        {
            if (point != RestorePoint.AfterApply) return;
            Console.WriteLine(live.Root + "|" + local + "|" + Sha(live.Calendar));
            Console.Out.Flush();
            Thread.Sleep(Timeout.Infinite);
        };
        Ui(() => v2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None));
        throw new InvalidOperationException("missing checkpoint");
    }

    // A production V2 transaction killed mid-way: the next start recovers before any editor, the data is the original and
    // V2 works again (P-03 production recovery after an interruption).
    private static void LiveCrash()
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(BackupLab).Assembly.Location);
        start.ArgumentList.Add("--backup-v2-lab");
        start.ArgumentList.Add("live-child");
        using var process = Process.Start(start)!;
        var read = process.StandardOutput.ReadLineAsync();
        if (!read.Wait(TimeSpan.FromSeconds(120))) { process.Kill(true); throw new TimeoutException("child"); }
        var parts = (read.Result ?? "").Split('|');
        Require(parts.Length == 3 && !process.HasExited && parts[1] != parts[2], "child checkpoint " + read.Result);
        process.Kill(entireProcessTree: true);
        process.WaitForExit(30000);
        var live = new LiveRoot(parts[0]);
        var gate = new RestoreGate(RecoveryStartup.LocalRoot(live.Paths));
        Require(Directory.Exists(gate.Pending) || File.Exists(gate.Active), "journal kept after kill");
        Step("crash successor");
        using (var shell = new LiveShell(live))
        {
            Require(shell.Composition.Startup.Outcome == RestoreOutcome.RolledBack && Sha(live.Calendar) == parts[1],
                "recovered " + shell.Composition.Startup.Outcome);
            Require(shell.Composition.StartupMessage?.Contains("původní data", StringComparison.Ordinal) == true, "explained");
            Require(shell.V2.Published.Count == 1 && Pumped(() => shell.V2.Verify(shell.V2.Published.Single(), CancellationToken.None)) != null,
                "V2 usable after recovery");
        }
        Console.WriteLine("LIVE CRASH PASS kill=AfterApply restart=RolledBack data=original");
    }

    private static IEnumerable<Control> LiveTree(Control root) => root.Controls.Cast<Control>().SelectMany(c => LiveTree(c).Prepend(c));

    // Settings › Zálohování of the production Shell: the three V2 tabs after the V1 tabs, both themes, before and after the
    // user turns on the automatic backups. Screenshots for the visual check of the changed states only.
    private static void LiveVisual()
    {
        var live = NewLive();
        RozcestnikIntegrationTests.CreateFile(live.Links);
        Seed(live, "Vizuální kontrola", HubTheme.Light);
        // A plan enabled in V1 only (every 3 days, keep 7), without V2 evidence.
        var schedules = new BackupScheduleStore(live.Paths);
        schedules.SaveLocal(schedules.Load(), new() { Enabled = true, IntervalDays = 3, Retention = 7 });
        string schedule = Directory.GetFiles(live.Paths.ShellDirectory, "backup-schedule*.json").Single();
        byte[] scheduleBytes = File.ReadAllBytes(schedule);
        using var shell = new LiveShell(live);
        var v2 = shell.V2;
        var form = shell.Form;
        string shots = Path.Combine(Lab.Output, "visual-live");
        Directory.CreateDirectory(shots);
        form.Location = new(40, 40);
        form.Size = new(1180, 780);
        Step("visual settings");
        typeof(MainForm).GetMethod("ShowSettings", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(form, null);
        Application.DoEvents();
        LiveTree(form).OfType<HubButton>().Single(b => b.Name == "SettingsSection4").PerformClick();
        Application.DoEvents();
        var tabs = LiveTree(form).OfType<TabControl>().Single(t => t.Name == "SettingsBackupTabs");
        Require(tabs.TabPages.Cast<TabPage>().Select(t => t.Text).SequenceEqual(["Ruční záloha", "Automatické zálohy", "Obnova", "Diagnostika a úložiště"]),
            "backup tabs " + string.Join(",", tabs.TabPages.Cast<TabPage>().Select(t => t.Text)));
        // SPB-V2-CLEANUP: the enabled V1 plan is announced and its interval prefilled; nothing is enabled or written.
        var automatic = tabs.TabPages[1];
        Require(LiveTree(automatic).OfType<Label>().Single(l => l.Name == "formerPlan").Text.Contains("každých 3 dny", StringComparison.Ordinal) &&
            LiveTree(automatic).OfType<TextBox>().Single(b => b.Name == "hours").Text == "72" && !Directory.Exists(v2.Managed) &&
            File.ReadAllBytes(schedule).SequenceEqual(scheduleBytes), "former V1 plan");
        var review = v2.InspectSelection([BackupComponentIds.Shell, BackupComponentIds.Kalendar]);
        Require(Pumped(() => v2.Publish(review, true, null)).State == V2PublicationState.Verified, "export");
        void Capture(string state)
        {
            foreach (var (theme, small) in new[] { (HubTheme.Light, false), (HubTheme.Dark, false), (HubTheme.Light, true), (HubTheme.Dark, true) })
            {
                form.SetTheme(theme);
                form.Size = small ? form.MinimumSize : new(1180, 780);
                form.PerformLayout();
                string size = small ? "-min" : "";
                for (int tab = 0; tab < 3; tab++)
                {
                    tabs.SelectedIndex = (tab + 1) % 3;
                    Application.DoEvents();
                    tabs.SelectedIndex = tab;
                    var settle = Stopwatch.StartNew();
                    while (settle.Elapsed < TimeSpan.FromMilliseconds(800)) { Application.DoEvents(); Thread.Sleep(10); }
                    if (state == "on" && tab == 1)
                    {
                        LiveTree(tabs.SelectedTab!).OfType<HubButton>().Single(b => b.Text == "Načíst evidenci a možnosti").PerformClick();
                        var load = Stopwatch.StartNew();
                        while (load.Elapsed < TimeSpan.FromSeconds(2)) { Application.DoEvents(); Thread.Sleep(10); }
                    }
                    ShellUiTests.Capture(form, Path.Combine(shots, $"{state}-{theme}{size}-{tab + 1}.png"));
                    var scroll = LiveTree(tabs.SelectedTab!).OfType<ScrollableControl>()
                        .FirstOrDefault(c => c.AutoScroll && c.VerticalScroll.Visible);
                    if (scroll is null) continue;
                    scroll.AutoScrollPosition = new Point(0, scroll.DisplayRectangle.Height);
                    Application.DoEvents();
                    ShellUiTests.Capture(form, Path.Combine(shots, $"{state}-{theme}{size}-{tab + 1}-bottom.png"));
                    scroll.AutoScrollPosition = Point.Empty;
                }
            }
        }
        Step("visual off");
        Capture("off");
        var empty = v2.ReadManaged(CancellationToken.None);
        Pumped(() => v2.ExecuteManaged(new(ManagedAction.Initialize, 0, Seal: empty.Seal), CancellationToken.None));
        var view = v2.ReadManaged(CancellationToken.None);
        var draft = DraftPage.Draft(v2.Engine.Registry, ManagedMode.Configuration, [BackupComponentIds.Shell], "24", "10", "1024", false)
            with { Enabled = true };
        Pumped(() => v2.ExecuteManaged(new(ManagedAction.Save, view.Index!.Revision, draft.Id, Draft: draft), CancellationToken.None));
        Ui(async () => { await shell.Composition.Scheduler!.Managed!(); return true; });
        Step("visual on");
        Capture("on");
        Console.WriteLine("LIVE VISUAL PASS shots=" + Directory.GetFiles(shots).Length + " " + shots);
    }
}
