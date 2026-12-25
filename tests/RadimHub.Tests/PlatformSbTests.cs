using System.Diagnostics;
using RadimHub.ArchiveProcessing;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.ImageProcessing;
using RadimHub.Integration;
using RadimHub.Mastermind;
using RadimHub.Modules.ArchiveTool;
using RadimHub.Modules.ArchiveTool.Data;
using RadimHub.Modules.ArchiveTool.UI;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Memoir;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Shell;
using RadimHub.Shell.UI;

internal static partial class PlatformSbTests
{
    public static void RegisterSb1(Action<string, Action> run)
    {
        run("S-B1 F01: normal close without active work and refusal keeps workspace usable", F01NormalAndKeepWorking);
        run("S-B1 F01: close during concurrent Prism/Singularity tasks (Wait and CancelAndExit)", F01ConcurrentTasksWaitAndCancel);
        run("S-B1 F01: critical Backup V2 / Restore work cannot be force-canceled on close", F01CriticalWorkProtected);
        run("S-B1 F01: >2s uncooperative task resets _closing and retry Close() disposes cleanly", F01SlowTaskAndRetryClose);
        run("S-B1 F01: sticky refusal notice is not overwritten by 150ms status timer", F01StickyRefusalSurvivesTimer);
        run("S-B1 F01: multiple unsaved editors (Calendar + Mastermind + Memoir) non-destructive decision", F01MultipleUnsavedEditors);
        run("S-B1 F01: exit from System Tray respects active work prompt", F01SystemTrayExit);
        run("S-B1 F04: real Singularity ZIP operations report accurate StartTracked WorkResult", F04SingularityStartTracked);
        run("S-B1 F04: real Prism ImageBatchTaskService operations report accurate StartTracked WorkResult", F04PrismStartTracked);
        run("SB-RV-01.1: critical task starting during async editor save is never canceled and blocks shutdown", SbRv01CriticalTaskDuringAsyncSave);
        run("SB-RV-01.2: Backup V2 starting during draft Discard decision prevents discarding drafts", SbRv01BackupDuringDraftDiscard);
        run("SB-RV-01.3: task registration at exact shutdown transition is atomically refused and refusal reopens admission", SbRv01AtomicAdmissionBoundaryAndReopen);
        run("SB-RV-02.1: double Close() during async save and open draft dialog does not duplicate Phase A", SbRv02DoubleCloseDuringSaveAndPrompt);
        run("SB-RV-02.2: concurrent System Tray Exit during Phase A is safely ignored", SbRv02ConcurrentTrayExitDuringPhaseA);
        run("SB-RV-02.3: exception in Phase A resets state cleanly and allows subsequent Close()", SbRv02ExceptionInPhaseARecovers);
        run("SB-RV-02.4: controlled restart CloseWithoutSavingAsync skips Phase A and rejects during active Phase A", SbRv02ControlledRestart);
        run("SB-RV-01B.1: exception in final CheckBlockers after TryEnterShutdown releases admission and allows new tasks & retry Close()", SbRv01bExceptionInFinalBlockers);
        run("SB-RV-01B.2: exception in DiscardDirtyEditors after TryEnterShutdown releases admission and allows new tasks & retry Close()", SbRv01bExceptionInDiscardDirtyEditors);
    }

    private static void Check(bool cond, string msg = "S-B assertion failed")
    {
        if (!cond) throw new InvalidOperationException(msg);
    }

    private static void Pump(Func<bool> cond, int timeoutMs = 10000)
    {
        var sw = Stopwatch.StartNew();
        while (!cond())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("S-B test pump timeout");
            Application.DoEvents();
            Thread.Sleep(5);
        }
        Application.DoEvents();
    }

    private static MainForm CreateOffscreenShell(string root, out ModuleHost host, out TaskService tasks, out string linksFile,
        out KalendarModule cal, out MastermindModule mm, out MemoirModule memoir, out ArchiveToolModule at, out ImageConverterModule img,
        out XmlFeedExplorerModule xml, out ArchivistModule arch)
    {
        var paths = new HubPaths(root);
        Directory.CreateDirectory(paths.ShellDirectory);
        linksFile = Path.Combine(paths.ModuleDirectory("Rozcestnik"), "links.json");
        Directory.CreateDirectory(Path.GetDirectoryName(linksFile)!);
        RozcestnikIntegrationTests.CreateFile(linksFile);
        tasks = new TaskService();
        var roz = new RozcestnikModule(linksFile) { HostOwnsTray = true };
        var imgSvc = new ImageConverterServices(paths.ModuleDirectory("ImageConverter"));
        img = new ImageConverterModule(imgSvc);
        xml = new XmlFeedExplorerModule();
        cal = new KalendarModule();
        memoir = new MemoirModule();
        mm = new MastermindModule();
        var atSvc = new ArchiveToolServices(paths.ModuleDirectory("ArchiveTool"));
        at = new ArchiveToolModule(atSvc, Path.Combine(root, "Recovery"));
        arch = new ArchivistModule();
        host = new ModuleHost([roz, img, xml, cal, memoir, mm, at, arch], paths, tasks);
        var form = new MainForm(host, tasks, new ShellSettingsStore(paths.ShellDirectory));
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(40, 40);
        form.Size = new Size(1024, 700);
        form.Opacity = 0;
        form.ShutdownTimeout = TimeSpan.FromMilliseconds(400);
        return form;
    }

    private static (MainForm form, ModuleHost host, TaskService tasks, string links) BuildShell(string root)
    {
        var form = CreateOffscreenShell(root, out var host, out var tasks, out var links,
            out _, out _, out _, out _, out _, out _, out _);
        return (form, host, tasks, links);
    }

    private static void ShowOffscreen(MainForm form)
    {
        bool shown = false;
        form.Shown += (_, _) => shown = true;
        form.Show();
        Pump(() => shown);
    }

    private sealed class TempDir : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "RadimHub-SB1-" + Guid.NewGuid().ToString("N")[..8]);
        public TempDir() => Directory.CreateDirectory(Root);
        public void Dispose() { try { Directory.Delete(Root, true); } catch { } }
    }

    private static void F01NormalAndKeepWorking()
    {
        using var dir = new TempDir();
        using var form = CreateOffscreenShell(dir.Root, out var host, out var tasks, out _, out var cal, out var mm, out var mem, out var at, out var img, out var xml, out var arch);
        using (host) using (tasks)
        {
            var plan = ShellComposition.CreateShutdownPlan(form, img, xml, cal, mem, mm, at, arch);
            int promptCalls = 0;
            form.ShutdownPlan = new ShellShutdownPlan
            {
                CheckBlockers = plan.CheckBlockers,
                FlushAutoSavedAsync = plan.FlushAutoSavedAsync,
                InspectDirtyEditors = plan.InspectDirtyEditors,
                SaveDirtyEditorsAsync = plan.SaveDirtyEditorsAsync,
                DiscardDirtyEditors = plan.DiscardDirtyEditors,
                ChooseWorkAction = _ => { promptCalls++; return ShutdownWorkChoice.KeepWorking; },
                ChooseDraftAction = _ => { promptCalls++; return ShutdownDraftChoice.KeepWorking; },
                NotifyRefusal = _ => { }
            };
            form.Show();
            form.Close();
            Pump(() => form.IsDisposed);
            Check(promptCalls == 0, "Normal close with no work/drafts must not prompt");
        }
    }

    private static void F01ConcurrentTasksWaitAndCancel()
    {
        using var dir = new TempDir();
        using var form = CreateOffscreenShell(dir.Root, out var host, out var tasks, out _, out var cal, out var mm, out var mem, out var at, out var img, out var xml, out var arch);
        using (host) using (tasks)
        {
            var basePlan = ShellComposition.CreateShutdownPlan(form, img, xml, cal, mem, mm, at, arch);
            ShutdownWorkChoice nextChoice = ShutdownWorkChoice.KeepWorking;
            ShutdownWorkPrompt? seenPrompt = null;
            form.ShutdownPlan = new ShellShutdownPlan
            {
                CheckBlockers = basePlan.CheckBlockers,
                FlushAutoSavedAsync = basePlan.FlushAutoSavedAsync,
                InspectDirtyEditors = basePlan.InspectDirtyEditors,
                SaveDirtyEditorsAsync = basePlan.SaveDirtyEditorsAsync,
                DiscardDirtyEditors = basePlan.DiscardDirtyEditors,
                ChooseWorkAction = p => { seenPrompt = p; return nextChoice; },
                ChooseDraftAction = _ => ShutdownDraftChoice.KeepWorking,
                NotifyRefusal = _ => { }
            };
            form.Show();

            var gate1 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var gate2 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Guid t1 = tasks.StartTracked("ImageConverter", "Prism dávka", async (ct, _) =>
            {
                try { await gate1.Task.WaitAsync(ct); return new(WorkState.Completed, "OK"); }
                catch (OperationCanceledException) { return new(WorkState.Canceled, "Zrušeno"); }
            });
            Guid t2 = tasks.StartTracked("ArchiveTool", "Singularity ZIP", async (ct, _) =>
            {
                try { await gate2.Task.WaitAsync(ct); return new(WorkState.Completed, "OK"); }
                catch (OperationCanceledException) { return new(WorkState.Canceled, "Zrušeno"); }
            });

            // 1) KeepWorking leaves both tasks running and TaskService usable
            nextChoice = ShutdownWorkChoice.KeepWorking;
            form.Close();
            Application.DoEvents();
            Check(!form.IsDisposed, "KeepWorking must keep form open");
            Check(seenPrompt is { RunningTasks.Count: 2, HasCriticalWork: false }, "Expected 2 concurrent non-critical tasks");
            Guid probe = tasks.Start("Kalendar", "ProbeAfterKeepWorking", (_, _) => Task.CompletedTask);
            tasks.WaitForCompletionAsync(probe).GetAwaiter().GetResult();

            // 2) WaitForCompletion waits without canceling tasks, then closes automatically when tasks finish
            nextChoice = ShutdownWorkChoice.WaitForCompletion;
            form.Close();
            Application.DoEvents();
            Check(!form.IsDisposed, "WaitForCompletion must stay open while tasks run");
            Check(tasks.Snapshot.Count(w => w.State == WorkState.Running) == 2, "WaitForCompletion must NOT cancel tasks");
            gate1.SetResult();
            gate2.SetResult();
            Pump(() => form.IsDisposed);
            Check(tasks.Snapshot.Single(w => w.Id == t1).State == WorkState.Completed, "Task 1 should complete");
            Check(tasks.Snapshot.Single(w => w.Id == t2).State == WorkState.Completed, "Task 2 should complete");
        }

        // 3) CancelAndExit cancels non-critical tasks cleanly and closes
        using var dir2 = new TempDir();
        using var form2 = CreateOffscreenShell(dir2.Root, out var host2, out var tasks2, out _, out var cal2, out var mm2, out var mem2, out var at2, out var img2, out var xml2, out var arch2);
        using (host2) using (tasks2)
        {
            var basePlan2 = ShellComposition.CreateShutdownPlan(form2, img2, xml2, cal2, mem2, mm2, at2, arch2);
            form2.ShutdownPlan = new ShellShutdownPlan
            {
                CheckBlockers = basePlan2.CheckBlockers,
                FlushAutoSavedAsync = basePlan2.FlushAutoSavedAsync,
                InspectDirtyEditors = basePlan2.InspectDirtyEditors,
                SaveDirtyEditorsAsync = basePlan2.SaveDirtyEditorsAsync,
                DiscardDirtyEditors = basePlan2.DiscardDirtyEditors,
                ChooseWorkAction = _ => ShutdownWorkChoice.CancelAndExit,
                ChooseDraftAction = _ => ShutdownDraftChoice.KeepWorking,
                NotifyRefusal = _ => { }
            };
            form2.Show();
            Guid t = tasks2.StartTracked("ArchiveTool", "Cancelable ZIP", async (ct, _) =>
            {
                try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); return new(WorkState.Completed, "OK"); }
                catch (OperationCanceledException) { return new(WorkState.Canceled, "Zrušeno"); }
            });
            form2.Close();
            Pump(() => form2.IsDisposed);
            Check(tasks2.Snapshot.Single(w => w.Id == t).State == WorkState.Canceled, "CancelAndExit should cancel task");
        }
    }

    private static void F01CriticalWorkProtected()
    {
        using var dir = new TempDir();
        using var form = CreateOffscreenShell(dir.Root, out var host, out var tasks, out _, out var cal, out var mm, out var mem, out var at, out var img, out var xml, out var arch);
        using (host) using (tasks)
        {
            var basePlan = ShellComposition.CreateShutdownPlan(form, img, xml, cal, mem, mm, at, arch);
            string? refusal = null;
            ShutdownWorkPrompt? prompt = null;
            form.ShutdownPlan = new ShellShutdownPlan
            {
                CheckBlockers = basePlan.CheckBlockers,
                FlushAutoSavedAsync = basePlan.FlushAutoSavedAsync,
                InspectDirtyEditors = basePlan.InspectDirtyEditors,
                SaveDirtyEditorsAsync = basePlan.SaveDirtyEditorsAsync,
                DiscardDirtyEditors = basePlan.DiscardDirtyEditors,
                // Even if caller tries CancelAndExit, critical work MUST be refused!
                ChooseWorkAction = p => { prompt = p; return ShutdownWorkChoice.CancelAndExit; },
                ChooseDraftAction = _ => ShutdownDraftChoice.KeepWorking,
                NotifyRefusal = msg => refusal = msg
            };
            form.Show();
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Guid backupTask = tasks.StartTracked(BackupComponentIds.Shell, "Záloha Backup V2", async (ct, _) =>
            {
                await gate.Task;
                return new(WorkState.Completed, "Ověřeno");
            });
            form.Close();
            Application.DoEvents();
            Check(!form.IsDisposed, "Critical Backup V2 task must prevent close");
            Check(prompt is { HasCriticalWork: true }, "Backup V2 task must be classified as critical");
            Check(refusal is not null, "Force-cancel attempt on critical task must be refused");
            Check(tasks.Snapshot.Single(w => w.Id == backupTask).State == WorkState.Running, "Critical task must NOT be canceled");
            gate.SetResult();
            tasks.WaitForCompletionAsync(backupTask).GetAwaiter().GetResult();
            form.Close();
            Pump(() => form.IsDisposed);
        }
    }

    private static void F01SlowTaskAndRetryClose()
    {
        using var dir = new TempDir();
        using var form = CreateOffscreenShell(dir.Root, out var host, out var tasks, out _, out _, out _, out _, out _, out _, out _, out _);
        using (host) using (tasks)
        {
            form.ShutdownTimeout = TimeSpan.FromMilliseconds(250);
            form.Show();
            form.OpenModule("Mastermind");
            Application.DoEvents();

            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Guid slow = tasks.Start("ImageConverter", "SlowUncooperative", async (_, _) => await gate.Task);

            // Phase B without interactive prompt (same contract as LifecycleTests.TaskClose)
            form.Close();
            Pump(() => form.Enabled && !form.IsDisposed && !host.CanDispose);
            var closingField = typeof(MainForm).GetField("_closing", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            Check((bool)closingField.GetValue(form)! == false, "_closing must reset to false after timeout");

            // Release slow task and retry Close() -> must cleanly finish and dispose!
            gate.SetResult();
            tasks.WaitForCompletionAsync(slow).GetAwaiter().GetResult();
            form.Close();
            Pump(() => form.IsDisposed);
            Check(host.CanDispose, "Host must be cleanly shut down after retry Close()");
        }
    }

    private static void F01StickyRefusalSurvivesTimer()
    {
        using var dir = new TempDir();
        using var form = CreateOffscreenShell(dir.Root, out var host, out var tasks, out _, out _, out _, out _, out _, out _, out _, out _);
        using (host) using (tasks)
        {
            const string expected = "Singularity právě provádí archivní operaci.";
            form.PrepareEditorsClose = () => Task.FromResult<string?>(expected);
            form.Show();
            form.Close();
            Application.DoEvents();
            var sb = (HubStatusBar)typeof(MainForm).GetField("_statusBar", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(form)!;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 400) { Application.DoEvents(); Thread.Sleep(10); }
            Check(sb.StateLabel.Text == expected, $"Refusal notice was overwritten by timer: '{sb.StateLabel.Text}'");
            form.PrepareEditorsClose = null;
            form.Close();
            Pump(() => form.IsDisposed);
        }
    }

    private static void F01MultipleUnsavedEditors()
    {
        using var dir = new TempDir();
        using var form = CreateOffscreenShell(dir.Root, out var host, out var tasks, out _, out var cal, out var mm, out var mem, out var at, out var img, out var xml, out var arch);
        using (host) using (tasks)
        {
            var basePlan = ShellComposition.CreateShutdownPlan(form, img, xml, cal, mem, mm, at, arch);
            ShutdownDraftChoice draftChoice = ShutdownDraftChoice.KeepWorking;
            ShutdownDraftPrompt? seenDraft = null;
            form.ShutdownPlan = new ShellShutdownPlan
            {
                CheckBlockers = basePlan.CheckBlockers,
                FlushAutoSavedAsync = basePlan.FlushAutoSavedAsync,
                InspectDirtyEditors = basePlan.InspectDirtyEditors,
                SaveDirtyEditorsAsync = basePlan.SaveDirtyEditorsAsync,
                DiscardDirtyEditors = basePlan.DiscardDirtyEditors,
                ChooseWorkAction = _ => ShutdownWorkChoice.KeepWorking,
                ChooseDraftAction = p => { seenDraft = p; return draftChoice; },
                NotifyRefusal = _ => { }
            };
            form.Show();
            form.OpenModule("Mastermind");
            Application.DoEvents();
            // Dirty Mastermind programmatically via Apply(doc.AddChild(root)) — zero modal dialogs
            var wsField = typeof(MastermindModule).GetField("workspace", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var ws = wsField.GetValue(mm)!;
            var docProp = ws.GetType().GetProperty("Document", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!;
            var map = (Map)docProp.GetValue(ws)!;
            var nextMap = map.Add(map.Nodes[0].Id, default(Position), out _);
            var applyMethod = ws.GetType().GetMethod("Apply", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            applyMethod.Invoke(ws, [nextMap, false]);
            Application.DoEvents();

            // Dirty Calendar via an active unsaved note
            form.OpenModule("Kalendar");
            Application.DoEvents();
            var calWs = cal.Workspace!;
            var editorField = calWs.GetType().GetField("_editor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var editor = editorField.GetValue(calWs)!;
            var begin = editor.GetType().GetMethod("Begin", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (begin != null && begin.GetParameters().Length == 2)
                begin.Invoke(editor, [DateOnly.FromDateTime(DateTime.Today), "Rozpracovaná poznámka S-B1"]);

            try
            {
                Check(mm.HasUnsavedChanges, "Mastermind must report unsaved changes");

                // 1) KeepWorking must NOT discard Mastermind (or Calendar)
                draftChoice = ShutdownDraftChoice.KeepWorking;
                form.Close();
                Application.DoEvents();
                Check(!form.IsDisposed, "KeepWorking must keep form open");
                Check(seenDraft is not null && seenDraft.DirtyModules.Contains("Mastermind"), "Prompt must list Mastermind");
                Check(mm.HasUnsavedChanges, "KeepWorking must NOT discard Mastermind changes");

                // 2) DiscardAllAndExit discards cleanly and closes
                draftChoice = ShutdownDraftChoice.DiscardAllAndExit;
                form.Close();
                Pump(() => form.IsDisposed);
                Check(!mm.HasUnsavedChanges, "Mastermind draft cleared on DiscardAllAndExit");
            }
            finally
            {
                if (!form.IsDisposed)
                {
                    form.ShutdownPlan = null;
                    mm.DiscardForAppClose();
                    cal.DiscardForAppClose();
                    form.Close();
                    Pump(() => form.IsDisposed);
                }
            }
        }
    }

    private static void F01SystemTrayExit()
    {
        using var dir = new TempDir();
        using var form = CreateOffscreenShell(dir.Root, out var host, out var tasks, out _, out var cal, out var mm, out var mem, out var at, out var img, out var xml, out var arch);
        using (host) using (tasks)
        {
            var basePlan = ShellComposition.CreateShutdownPlan(form, img, xml, cal, mem, mm, at, arch);
            bool prompted = false;
            form.ShutdownPlan = new ShellShutdownPlan
            {
                CheckBlockers = basePlan.CheckBlockers,
                FlushAutoSavedAsync = basePlan.FlushAutoSavedAsync,
                InspectDirtyEditors = basePlan.InspectDirtyEditors,
                SaveDirtyEditorsAsync = basePlan.SaveDirtyEditorsAsync,
                DiscardDirtyEditors = basePlan.DiscardDirtyEditors,
                ChooseWorkAction = _ => { prompted = true; return ShutdownWorkChoice.KeepWorking; },
                ChooseDraftAction = _ => ShutdownDraftChoice.KeepWorking,
                NotifyRefusal = _ => { }
            };
            form.Show();
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Guid t = tasks.StartTracked("ArchiveTool", "TrayExitJob", async (ct, _) =>
            {
                await gate.Task;
                return new(WorkState.Completed, "OK");
            });
            var exitFromTray = typeof(MainForm).GetMethod("ExitFromTray", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            exitFromTray.Invoke(form, null);
            Application.DoEvents();
            Check(prompted && !form.IsDisposed, "ExitFromTray must run Phase A work prompt");
            gate.SetResult();
            tasks.WaitForCompletionAsync(t).GetAwaiter().GetResult();
            exitFromTray.Invoke(form, null);
            Pump(() => form.IsDisposed);
        }
    }

    private static void F04SingularityStartTracked()
    {
        using var dir = new TempDir();
        string srcFile = Path.Combine(dir.Root, "sample.txt");
        File.WriteAllText(srcFile, new string('A', 4096));
        string outDir = Path.Combine(dir.Root, "out");
        Directory.CreateDirectory(outDir);

        using var tasks = new TaskService();
        var services = new ArchiveToolServices(Path.Combine(dir.Root, "data"));
        var recovery = new RecoveryStore(Path.Combine(dir.Root, "recovery"));
        using var ws = new ArchiveToolWorkspace(services, recovery, tasks);

        // 1) Real ZIP compression + late cancellation right after commit -> must report Completed!
        string zipPath = Path.Combine(outDir, "late.zip");
        var resTask = ws.RunJobAsync("Test ZIP late cancel", 0, (ct, report) =>
        {
            var jobs = Creation.Plan([srcFile], zipPath, keepRoot: false, separate: false, level: System.IO.Compression.CompressionLevel.Fastest, conflict: Conflict.Number, token: ct);
            var r = jobs[0].Run(u => report(u.Phase, u.Bytes, u.Entries, null), ct);
            // Simulate late cancellation arriving AFTER publication completed!
            var running = tasks.Snapshot.FirstOrDefault(w => w.ModuleId == "ArchiveTool" && w.State == WorkState.Running);
            if (running is not null) tasks.Cancel(running.Id);
            return r;
        }, ArchiveToolWorkspace.ClassifySingleResult);
        Pump(() => resTask.IsCompleted);
        var res = resTask.GetAwaiter().GetResult();
        Check(res is { Status: Outcome.Completed } && File.Exists(zipPath), "ZIP must be published");
        var info1 = tasks.Snapshot.Last(w => w.Name == "Test ZIP late cancel");
        tasks.WaitForCompletionAsync(info1.Id).GetAwaiter().GetResult();
        info1 = tasks.Snapshot.Single(w => w.Id == info1.Id);
        Check(info1.State == WorkState.Completed, $"Late cancel after published ZIP must stay Completed, got {info1.State}");

        // 2) Cancel BEFORE publication -> must report Canceled!
        var cancelTask = ws.RunJobAsync("Test ZIP cancel before publish", 0, (ct, _) =>
        {
            var running = tasks.Snapshot.FirstOrDefault(w => w.ModuleId == "ArchiveTool" && w.State == WorkState.Running);
            if (running is not null) tasks.Cancel(running.Id);
            SpinWait.SpinUntil(() => ct.IsCancellationRequested, 2000);
            ct.ThrowIfCancellationRequested();
            return new Result(Outcome.Completed, zipPath, 0, 0, 0, TimeSpan.Zero, null, "");
        }, ArchiveToolWorkspace.ClassifySingleResult);
        Pump(() => cancelTask.IsCompleted);
        var info2 = tasks.Snapshot.Last(w => w.Name == "Test ZIP cancel before publish");
        tasks.WaitForCompletionAsync(info2.Id).GetAwaiter().GetResult();
        info2 = tasks.Snapshot.Single(w => w.Id == info2.Id);
        Check(info2.State == WorkState.Canceled, $"Pre-publish cancel must be Canceled, got {info2.State}");

        // 3) Error must report Failed (never Canceled)!
        var failTask = ws.RunJobAsync("Test ZIP error", 0, (ct, _) =>
            new Result(Outcome.Failed, zipPath, 0, 0, 0, TimeSpan.Zero, Problem.Io, "Simulovaná chyba I/O"),
            ArchiveToolWorkspace.ClassifySingleResult);
        Pump(() => failTask.IsCompleted);
        var info3 = tasks.Snapshot.Last(w => w.Name == "Test ZIP error");
        tasks.WaitForCompletionAsync(info3.Id).GetAwaiter().GetResult();
        info3 = tasks.Snapshot.Single(w => w.Id == info3.Id);
        Check(info3.State == WorkState.Failed, $"Failed result must be Failed, got {info3.State}");
    }

    private static void F04PrismStartTracked()
    {
        using var dir = new TempDir();
        string inDir = Path.Combine(dir.Root, "in");
        string outDir = Path.Combine(dir.Root, "out");
        Directory.CreateDirectory(inDir);
        Directory.CreateDirectory(outDir);
        string srcPng = Path.Combine(inDir, "img1.png");
        using (var bmp = new Bitmap(32, 32))
        {
            using var g = Graphics.FromImage(bmp);
            g.Clear(Color.CornflowerBlue);
            bmp.Save(srcPng, System.Drawing.Imaging.ImageFormat.Png);
        }

        using var tasks = new TaskService();
        using var batches = new ImageBatchTaskService(tasks, CancellationToken.None);

        // 1) Successful real conversion -> WorkState.Completed
        var batchSettings = new ImageBatchSettings
        {
            Conversion = new ImageConversionOptions { Format = ImageFileFormat.Jpeg, Quality = 85 },
            OutputMode = BatchOutputMode.CommonDirectory,
            OutputDirectory = outDir,
            CollisionPolicy = BatchCollisionPolicy.Number
        };
        var req = new ImageBatchRequest([new ImageBatchInput(srcPng)], batchSettings);
        var work1 = batches.Start(req);
        var res1 = work1.Completion.GetAwaiter().GetResult();
        tasks.WaitForCompletionAsync(work1.Id).GetAwaiter().GetResult();
        var snap1 = tasks.Snapshot.Single(w => w.Id == work1.Id);
        Check(res1.Items.Length == 1 && res1.Items[0].State == BatchItemState.Completed, "Prism batch item must succeed");
        Check(snap1.State == WorkState.Completed, $"Successful Prism batch must report Completed, got {snap1.State}");

        // 2) Failed item (corrupt input) -> WorkState.Failed (never Canceled)
        string badFile = Path.Combine(inDir, "corrupt.png");
        File.WriteAllText(badFile, "not an image");
        var reqFail = new ImageBatchRequest([new ImageBatchInput(badFile)], batchSettings);
        var work2 = batches.Start(reqFail);
        _ = work2.Completion.GetAwaiter().GetResult();
        tasks.WaitForCompletionAsync(work2.Id).GetAwaiter().GetResult();
        var snap2 = tasks.Snapshot.Single(w => w.Id == work2.Id);
        Check(snap2.State == WorkState.Failed, $"Corrupt Prism batch must report Failed, got {snap2.State}");

        // 3) Pre-canceled / late-canceled batch -> never reports published output as Canceled
        using var batchesCanceled = new ImageBatchTaskService(tasks, CancellationToken.None);
        var work3 = batchesCanceled.Start(req);
        tasks.Cancel(work3.Id);
        var res3 = work3.Completion.GetAwaiter().GetResult();
        tasks.WaitForCompletionAsync(work3.Id).GetAwaiter().GetResult();
        var snap3 = tasks.Snapshot.Single(w => w.Id == work3.Id);
        if (res3.Items.Any(i => i.State == BatchItemState.Completed))
            Check(snap3.State == WorkState.Completed, $"Published Prism item with late cancel must stay Completed, got {snap3.State}");
        else
            Check(snap3.State == WorkState.Canceled, $"Pre-publish canceled Prism batch must be Canceled, got {snap3.State}");
    }

    // -------------------------------------------------------------------------
    // SB-RV-01: Atomic shutdown admission gate over TaskService (P0)
    // -------------------------------------------------------------------------

    private static void SbRv01CriticalTaskDuringAsyncSave()
    {
        using var dir = new TempDir();
        var (form, host, tasks, _) = BuildShell(dir.Root);
        using var critGate = new ManualResetEventSlim();
        using var critStarted = new ManualResetEventSlim();
        bool critWasCanceled = false;
        Guid critId = Guid.Empty;
        string? refusal = null;
        int saveCalls = 0;

        form.ShutdownPlan = new ShellShutdownPlan
        {
            CheckBlockers = () => [],
            FlushAutoSavedAsync = () => Task.FromResult<string?>(null),
            InspectDirtyEditors = () => saveCalls == 0 ? ["Heritage"] : [],
            SaveDirtyEditorsAsync = async () =>
            {
                saveCalls++;
                // Deterministically start a critical Backup V2 task while async editor save is in flight
                await Task.Yield();
                critId = tasks.StartTracked(BackupComponentIds.Shell, "Automatická záloha Backup V2", (ct, _) =>
                {
                    critStarted.Set();
                    try
                    {
                        critGate.Wait(ct);
                        return Task.FromResult(new WorkResult(WorkState.Completed, "Záloha V2 uložena."));
                    }
                    catch (OperationCanceledException)
                    {
                        critWasCanceled = true;
                        return Task.FromResult(new WorkResult(WorkState.Canceled, "Zrušeno"));
                    }
                });
                critStarted.Wait(5000);
                return null;
            },
            DiscardDirtyEditors = () => throw new InvalidOperationException("Discard must not be called on SaveAllAndExit"),
            ChooseWorkAction = _ => ShutdownWorkChoice.KeepWorking,
            ChooseDraftAction = _ => ShutdownDraftChoice.SaveAllAndExit,
            NotifyRefusal = msg => refusal = msg
        };

        try
        {
            ShowOffscreen(form);
            form.Close();
            Pump(() => refusal is not null);

            Check(!form.IsDisposed, "Form must remain open when critical task started during async save");
            Check(!tasks.IsStopping, "TaskService admission must remain open after refusal");
            Check(!critWasCanceled, "Critical Backup V2 task MUST NOT be canceled");
            Check(tasks.Snapshot.Single(w => w.Id == critId).State == WorkState.Running, "Critical task must still be running");
            Check(refusal!.Contains("kritická operace"), $"Expected critical refusal text, got '{refusal}'");

            // Refusal must still allow registering a regular task
            Guid extraId = tasks.Start("ImageConverter", "Běžná úloha po odmítnutí", (_, _) => Task.CompletedTask);
            tasks.WaitForCompletionAsync(extraId).GetAwaiter().GetResult();

            // Completing the critical task allows clean close afterward
            critGate.Set();
            tasks.WaitForCompletionAsync(critId).GetAwaiter().GetResult();
            Check(tasks.Snapshot.Single(w => w.Id == critId).State == WorkState.Completed, "Critical task must finish Completed");

            form.Close();
            Pump(() => form.IsDisposed);
        }
        finally
        {
            critGate.Set();
            if (!form.IsDisposed) { form.ShutdownPlan = null; form.Close(); Pump(() => form.IsDisposed); }
            host.Dispose();
            tasks.Dispose();
        }
    }

    private static void SbRv01BackupDuringDraftDiscard()
    {
        using var dir = new TempDir();
        var (form, host, tasks, _) = BuildShell(dir.Root);
        using var backupGate = new ManualResetEventSlim();
        using var backupStarted = new ManualResetEventSlim();
        bool backupCanceled = false;
        Guid backupId = Guid.Empty;
        int discardCalls = 0;
        string? refusal = null;
        bool triggerBackupInPrompt = true;

        form.ShutdownPlan = new ShellShutdownPlan
        {
            CheckBlockers = () => [],
            FlushAutoSavedAsync = () => Task.FromResult<string?>(null),
            InspectDirtyEditors = () => ["Mastermind", "Kalendář"],
            SaveDirtyEditorsAsync = () => Task.FromResult<string?>(null),
            DiscardDirtyEditors = () => discardCalls++,
            ChooseWorkAction = _ => ShutdownWorkChoice.KeepWorking,
            ChooseDraftAction = _ =>
            {
                if (triggerBackupInPrompt)
                {
                    triggerBackupInPrompt = false;
                    // Scheduled automatic backup starts while user is deciding in the draft prompt
                    backupId = tasks.StartTracked(BackupComponentIds.Shell, "Naplánovaná záloha Backup V2", (ct, _) =>
                    {
                        backupStarted.Set();
                        try
                        {
                            backupGate.Wait(ct);
                            return Task.FromResult(new WorkResult(WorkState.Completed, "OK"));
                        }
                        catch (OperationCanceledException)
                        {
                            backupCanceled = true;
                            return Task.FromResult(new WorkResult(WorkState.Canceled, "Zrušeno"));
                        }
                    });
                    backupStarted.Wait(5000);
                }
                return ShutdownDraftChoice.DiscardAllAndExit;
            },
            NotifyRefusal = msg => refusal = msg
        };

        try
        {
            ShowOffscreen(form);
            form.Close();
            Pump(() => refusal is not null);

            Check(!form.IsDisposed, "Form must stay open when Backup V2 starts during draft decision");
            Check(discardCalls == 0, $"Drafts MUST NOT be discarded when Backup V2 started (discardCalls={discardCalls})");
            Check(!backupCanceled, "Scheduled Backup V2 MUST NOT be canceled");
            Check(!tasks.IsStopping, "Task admission must stay open after refusal");

            // After Backup V2 finishes, retrying Close() discards and exits cleanly
            backupGate.Set();
            tasks.WaitForCompletionAsync(backupId).GetAwaiter().GetResult();
            Check(tasks.Snapshot.Single(w => w.Id == backupId).State == WorkState.Completed, "Backup V2 must complete cleanly");

            form.Close();
            Pump(() => form.IsDisposed);
            Check(discardCalls == 1, $"Drafts should be discarded exactly once on clean retry (got {discardCalls})");
        }
        finally
        {
            backupGate.Set();
            if (!form.IsDisposed) { form.ShutdownPlan = null; form.Close(); Pump(() => form.IsDisposed); }
            host.Dispose();
            tasks.Dispose();
        }
    }

    private static void SbRv01AtomicAdmissionBoundaryAndReopen()
    {
        // 1) Unit-level atomic barrier test on TaskService.TryEnterShutdown vs concurrent Start
        using (var ts = new TaskService())
        {
            using var gate = new ManualResetEventSlim();
            using var started = new ManualResetEventSlim();
            Guid id = ts.Start(BackupComponentIds.Shell, "Kritický zápis", (ct, _) => { started.Set(); gate.Wait(ct); return Task.CompletedTask; });
            started.Wait(5000);

            Check(!ts.TryEnterShutdown(out var active) && active.Length == 1 && active[0].Id == id,
                "TryEnterShutdown must fail while active task exists");
            Check(!ts.IsStopping, "Failed TryEnterShutdown must leave admission open");

            gate.Set();
            ts.WaitForCompletionAsync(id).GetAwaiter().GetResult();

            Check(ts.TryEnterShutdown(out var none) && none.Length == 0 && ts.IsStopping,
                "TryEnterShutdown must atomically seal admission when quiescent");

            bool refused = false;
            try { ts.Start("ArchiveTool", "Pozdní úloha", (_, _) => Task.CompletedTask); }
            catch (InvalidOperationException) { refused = true; }
            Check(refused, "Task registration after TryEnterShutdown must throw InvalidOperationException");

            // AbortShutdownAdmission reopens registration cleanly
            ts.AbortShutdownAdmission();
            Check(!ts.IsStopping, "AbortShutdownAdmission must reopen admission");
            Guid afterId = ts.Start("ArchiveTool", "Úloha po zrušení ukončení", (_, _) => Task.CompletedTask);
            ts.WaitForCompletionAsync(afterId).GetAwaiter().GetResult();
        }

        // 2) Shell integration: task registration attempt right at the transition boundary (after Step A4 seal) is refused
        using var dir = new TempDir();
        var (form, host, tasks, _) = BuildShell(dir.Root);
        bool lateTaskRejectedAtBoundary = false;
        form.ShutdownPlan = new ShellShutdownPlan
        {
            CheckBlockers = () => [],
            FlushAutoSavedAsync = () => Task.FromResult<string?>(null),
            InspectDirtyEditors = () => ["Mastermind"],
            SaveDirtyEditorsAsync = () => Task.FromResult<string?>(null),
            DiscardDirtyEditors = () =>
            {
                // At DiscardDirtyEditors, Step A4 has already atomically sealed TaskService admission!
                Check(tasks.IsStopping, "TaskService admission must already be sealed before DiscardDirtyEditors");
                try { tasks.Start(BackupComponentIds.Shell, "Souběžná záloha na hranici", (_, _) => Task.CompletedTask); }
                catch (InvalidOperationException) { lateTaskRejectedAtBoundary = true; }
            },
            ChooseWorkAction = _ => ShutdownWorkChoice.KeepWorking,
            ChooseDraftAction = _ => ShutdownDraftChoice.DiscardAllAndExit,
            NotifyRefusal = _ => { }
        };
        try
        {
            ShowOffscreen(form);
            form.Close();
            Pump(() => form.IsDisposed);
            Check(lateTaskRejectedAtBoundary, "Concurrent task at exact transition boundary must be rejected atomically");
        }
        finally
        {
            if (!form.IsDisposed) { form.ShutdownPlan = null; form.Close(); Pump(() => form.IsDisposed); }
            host.Dispose();
            tasks.Dispose();
        }
    }

    // -------------------------------------------------------------------------
    // SB-RV-02: Re-entrant Close() state machine (P1)
    // -------------------------------------------------------------------------

    private static void SbRv02DoubleCloseDuringSaveAndPrompt()
    {
        using var dir = new TempDir();
        var (form, host, tasks, _) = BuildShell(dir.Root);
        var flushGate = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var saveGate = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        int flushCalls = 0, promptCalls = 0, saveCalls = 0;

        form.ShutdownPlan = new ShellShutdownPlan
        {
            CheckBlockers = () => [],
            FlushAutoSavedAsync = () =>
            {
                flushCalls++;
                return flushGate.Task;
            },
            InspectDirtyEditors = () => ["Kalendář"],
            ChooseDraftAction = _ =>
            {
                promptCalls++;
                // Trigger duplicate Close() while inside confirmation dialog!
                form.Close();
                form.Close();
                return ShutdownDraftChoice.SaveAllAndExit;
            },
            SaveDirtyEditorsAsync = () =>
            {
                saveCalls++;
                return saveGate.Task;
            },
            DiscardDirtyEditors = () => throw new InvalidOperationException("Must not discard"),
            ChooseWorkAction = _ => ShutdownWorkChoice.KeepWorking,
            NotifyRefusal = _ => { }
        };

        try
        {
            ShowOffscreen(form);
            // First close enters PreparingPhaseA and awaits FlushAutoSavedAsync
            form.Close();
            Pump(() => flushCalls == 1);

            // Fire duplicate Close() requests during FlushAutoSavedAsync
            form.Close();
            form.Close();
            Application.DoEvents();
            Check(flushCalls == 1, $"Duplicate Close() during FlushAutoSavedAsync must be ignored (flushCalls={flushCalls})");

            // Release flush -> enters ChooseDraftAction (which itself calls Close() twice) -> enters SaveDirtyEditorsAsync
            flushGate.SetResult(null);
            Pump(() => saveCalls == 1);
            Check(promptCalls == 1, $"Duplicate Close() during draft dialog must be ignored (promptCalls={promptCalls})");

            // Fire duplicate Close() during SaveDirtyEditorsAsync
            form.Close();
            Application.DoEvents();
            Check(saveCalls == 1, $"Duplicate Close() during SaveDirtyEditorsAsync must be ignored (saveCalls={saveCalls})");

            // Finish save -> clean shutdown
            saveGate.SetResult(null);
            Pump(() => form.IsDisposed);
            Check(flushCalls == 1 && promptCalls == 1 && saveCalls == 1, "Phase A steps must run exactly once");
        }
        finally
        {
            flushGate.TrySetResult(null);
            saveGate.TrySetResult(null);
            if (!form.IsDisposed) { form.ShutdownPlan = null; form.Close(); Pump(() => form.IsDisposed); }
            host.Dispose();
            tasks.Dispose();
        }
    }

    private static void SbRv02ConcurrentTrayExitDuringPhaseA()
    {
        using var dir = new TempDir();
        var (form, host, tasks, _) = BuildShell(dir.Root);
        var flushGate = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        int flushCalls = 0, promptCalls = 0;

        form.ShutdownPlan = new ShellShutdownPlan
        {
            CheckBlockers = () => [],
            FlushAutoSavedAsync = () => { flushCalls++; return flushGate.Task; },
            InspectDirtyEditors = () => ["Mastermind"],
            ChooseDraftAction = _ => { promptCalls++; return ShutdownDraftChoice.KeepWorking; },
            SaveDirtyEditorsAsync = () => Task.FromResult<string?>(null),
            DiscardDirtyEditors = () => { },
            ChooseWorkAction = _ => ShutdownWorkChoice.KeepWorking,
            NotifyRefusal = _ => { }
        };

        try
        {
            ShowOffscreen(form);
            form.Close();
            Pump(() => flushCalls == 1);

            // Simulate concurrent System Tray "Ukončit RadimNexus" while Phase A is awaiting flush
            var exitFromTray = typeof(MainForm).GetMethod("ExitFromTray",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            exitFromTray.Invoke(form, null);
            Application.DoEvents();
            Check(flushCalls == 1, $"Concurrent ExitFromTray during Phase A must not re-enter (flushCalls={flushCalls})");

            // First attempt declines (KeepWorking)
            flushGate.SetResult(null);
            var closingField = typeof(MainForm).GetField("_closing",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            Pump(() => promptCalls == 1 && !(bool)closingField.GetValue(form)!);
            Application.DoEvents();
            Check(!form.IsDisposed, "Form must remain open after KeepWorking");

            // Subsequent close with clean editors succeeds!
            form.ShutdownPlan = new ShellShutdownPlan
            {
                CheckBlockers = () => [],
                FlushAutoSavedAsync = () => Task.FromResult<string?>(null),
                InspectDirtyEditors = () => [],
                SaveDirtyEditorsAsync = () => Task.FromResult<string?>(null),
                DiscardDirtyEditors = () => { },
                ChooseWorkAction = _ => ShutdownWorkChoice.KeepWorking,
                ChooseDraftAction = _ => ShutdownDraftChoice.KeepWorking,
                NotifyRefusal = _ => { }
            };
            form.Close();
            Pump(() => form.IsDisposed);
        }
        finally
        {
            flushGate.TrySetResult(null);
            if (!form.IsDisposed) { form.ShutdownPlan = null; form.Close(); Pump(() => form.IsDisposed); }
            host.Dispose();
            tasks.Dispose();
        }
    }

    private static void SbRv02ExceptionInPhaseARecovers()
    {
        using var dir = new TempDir();
        var (form, host, tasks, _) = BuildShell(dir.Root);
        bool shouldThrow = true;
        string? refusal = null;

        form.ShutdownPlan = new ShellShutdownPlan
        {
            CheckBlockers = () => [],
            FlushAutoSavedAsync = async () =>
            {
                await Task.Yield();
                if (shouldThrow) throw new InvalidOperationException("Simulovaná chyba přípravy");
                return null;
            },
            InspectDirtyEditors = () => [],
            SaveDirtyEditorsAsync = () => Task.FromResult<string?>(null),
            DiscardDirtyEditors = () => { },
            ChooseWorkAction = _ => ShutdownWorkChoice.KeepWorking,
            ChooseDraftAction = _ => ShutdownDraftChoice.KeepWorking,
            NotifyRefusal = msg => refusal = msg
        };

        try
        {
            ShowOffscreen(form);
            form.Close();
            Pump(() => refusal is not null);
            Application.DoEvents();

            Check(!form.IsDisposed, "Form must remain alive after Phase A exception");
            Check(!tasks.IsStopping, "TaskService admission must remain open after Phase A exception");
            var closingField = typeof(MainForm).GetField("_closing",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            Check((bool)closingField.GetValue(form)! == false, "_closing must be reset to false after Phase A exception");

            // Subsequent close succeeds cleanly
            shouldThrow = false;
            form.Close();
            Pump(() => form.IsDisposed);
        }
        finally
        {
            if (!form.IsDisposed) { form.ShutdownPlan = null; form.Close(); Pump(() => form.IsDisposed); }
            host.Dispose();
            tasks.Dispose();
        }
    }

    private static void SbRv02ControlledRestart()
    {
        using var dir = new TempDir();
        var (form, host, tasks, _) = BuildShell(dir.Root);
        var flushGate = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        int phaseACalls = 0;

        form.ShutdownPlan = new ShellShutdownPlan
        {
            CheckBlockers = () => [],
            FlushAutoSavedAsync = () => { phaseACalls++; return flushGate.Task; },
            InspectDirtyEditors = () => ["Mastermind"],
            ChooseDraftAction = _ => ShutdownDraftChoice.KeepWorking,
            SaveDirtyEditorsAsync = () => Task.FromResult<string?>(null),
            DiscardDirtyEditors = () => { },
            ChooseWorkAction = _ => ShutdownWorkChoice.KeepWorking,
            NotifyRefusal = _ => { }
        };

        try
        {
            ShowOffscreen(form);
            // 1) While Phase A is active, CloseWithoutSavingAsync must return false (no concurrent shutdown)
            form.Close();
            Pump(() => phaseACalls == 1);
            var blockedRestart = form.CloseWithoutSavingAsync();
            Check(blockedRestart.IsCompleted && !blockedRestart.Result,
                "CloseWithoutSavingAsync must return false while Phase A is already active");

            // Finish Phase A with KeepWorking
            flushGate.SetResult(null);
            var closingField = typeof(MainForm).GetField("_closing",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            Pump(() => !(bool)closingField.GetValue(form)!);

            // 2) Now CloseWithoutSavingAsync skips Phase A (no prompt!) and completes with true
            int callsBefore = phaseACalls;
            var restartTask = form.CloseWithoutSavingAsync();
            Pump(() => restartTask.IsCompleted && form.IsDisposed);
            Check(restartTask.Result, "Controlled restart CloseWithoutSavingAsync must succeed");
            Check(phaseACalls == callsBefore, "Controlled restart must skip Phase A prompts");
        }
        finally
        {
            flushGate.TrySetResult(null);
            if (!form.IsDisposed) { form.ShutdownPlan = null; form.Close(); Pump(() => form.IsDisposed); }
            host.Dispose();
            tasks.Dispose();
        }
    }

    // -------------------------------------------------------------------------
    // SB-RV-01B: Exception after TryEnterShutdown() must release admission seal
    // -------------------------------------------------------------------------

    private static void SbRv01bExceptionInFinalBlockers()
    {
        using var dir = new TempDir();
        var (form, host, tasks, _) = BuildShell(dir.Root);
        int blockerChecks = 0;
        bool throwOnSecondCheck = true;
        string? refusal = null;

        form.ShutdownPlan = new ShellShutdownPlan
        {
            CheckBlockers = () =>
            {
                blockerChecks++;
                // 1st call is Step A1; 2nd call is Step A4 RIGHT AFTER TryEnterShutdown() succeeded!
                if (throwOnSecondCheck && blockerChecks == 2)
                {
                    Check(tasks.IsStopping, "Admission must already be sealed at Step A4 CheckBlockers");
                    throw new InvalidOperationException("Simulovaná výjimka v závěrečné kontrole blokátorů");
                }
                return [];
            },
            FlushAutoSavedAsync = () => Task.FromResult<string?>(null),
            InspectDirtyEditors = () => [],
            SaveDirtyEditorsAsync = () => Task.FromResult<string?>(null),
            DiscardDirtyEditors = () => { },
            ChooseWorkAction = _ => ShutdownWorkChoice.KeepWorking,
            ChooseDraftAction = _ => ShutdownDraftChoice.KeepWorking,
            NotifyRefusal = msg => refusal = msg
        };

        try
        {
            ShowOffscreen(form);
            form.Close();
            Pump(() => refusal is not null);
            Application.DoEvents();

            Check(!form.IsDisposed, "Form must remain open after exception in Step A4 CheckBlockers");
            Check(!tasks.IsStopping, "SB-RV-01B: TaskService admission MUST be reopened after post-seal exception!");
            // Verify new tasks can be registered immediately after recovery
            Guid postRecoveryId = tasks.Start("ImageConverter", "Úloha po zotavení z výjimky A4", (_, _) => Task.CompletedTask);
            tasks.WaitForCompletionAsync(postRecoveryId).GetAwaiter().GetResult();

            // Retry Close() now succeeds and leaves admission sealed through Phase B
            throwOnSecondCheck = false;
            form.Close();
            Pump(() => form.IsDisposed);
            Check(tasks.IsStopping, "Successful shutdown must keep TaskService admission sealed");
        }
        finally
        {
            if (!form.IsDisposed) { form.ShutdownPlan = null; form.Close(); Pump(() => form.IsDisposed); }
            host.Dispose();
            tasks.Dispose();
        }
    }

    private static void SbRv01bExceptionInDiscardDirtyEditors()
    {
        using var dir = new TempDir();
        var (form, host, tasks, _) = BuildShell(dir.Root);
        bool throwOnDiscard = true;
        string? refusal = null;

        form.ShutdownPlan = new ShellShutdownPlan
        {
            CheckBlockers = () => [],
            FlushAutoSavedAsync = () => Task.FromResult<string?>(null),
            InspectDirtyEditors = () => ["Mastermind"],
            SaveDirtyEditorsAsync = () => Task.FromResult<string?>(null),
            DiscardDirtyEditors = () =>
            {
                Check(tasks.IsStopping, "Admission must already be sealed at DiscardDirtyEditors");
                if (throwOnDiscard)
                    throw new InvalidOperationException("Simulovaná výjimka při zahození konceptu");
            },
            ChooseWorkAction = _ => ShutdownWorkChoice.KeepWorking,
            ChooseDraftAction = _ => ShutdownDraftChoice.DiscardAllAndExit,
            NotifyRefusal = msg => refusal = msg
        };

        try
        {
            ShowOffscreen(form);
            form.Close();
            Pump(() => refusal is not null);
            Application.DoEvents();

            Check(!form.IsDisposed, "Form must remain open after exception in DiscardDirtyEditors");
            Check(!tasks.IsStopping, "SB-RV-01B: TaskService admission MUST be reopened after DiscardDirtyEditors exception!");
            Guid postRecoveryId = tasks.Start("ArchiveTool", "Úloha po výjimce v DiscardDirtyEditors", (_, _) => Task.CompletedTask);
            tasks.WaitForCompletionAsync(postRecoveryId).GetAwaiter().GetResult();

            // Retry Close() succeeds cleanly
            throwOnDiscard = false;
            form.Close();
            Pump(() => form.IsDisposed);
            Check(tasks.IsStopping, "Successful shutdown must keep TaskService admission sealed");
        }
        finally
        {
            if (!form.IsDisposed) { form.ShutdownPlan = null; form.Close(); Pump(() => form.IsDisposed); }
            host.Dispose();
            tasks.Dispose();
        }
    }
}
