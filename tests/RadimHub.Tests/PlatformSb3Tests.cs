using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Mastermind;
using RadimHub.Modules.ArchiveTool;
using RadimHub.Modules.ArchiveTool.Data;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Memoir;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Shell;
using RadimHub.Shell.UI;

internal static class PlatformSb3Tests
{
    [DllImport("user32.dll")]
    private static extern uint GetGuiResources(IntPtr hProcess, uint uiFlags);
    private const uint GR_USEROBJECTS = 1;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint dwThreadId, EnumWindowsProc lpfn, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder sb, int maxCount);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    internal static void RegisterSb3(Action<string, Action> run, string? screenshotDir = null)
    {
        run("SB3-F03.1: TasksDialog live progress, selection preservation, safe Cancel and error detail", TestTasksDialogLiveAndCancel);
        run("SB3-F03.2: TasksDialog disables Cancel for critical Backup/Restore tasks and handles empty state", TestTasksDialogCriticalAndEmpty);
        run("SB3-F05.1: Idle status bar performs 0 layouts and 0 paints while active task progress updates smoothly", TestIdleStatusBarZeroRepaints);
        run("SB3-F09.1: Mastermind tab return preserves state/selection/dirty/resize and stays fast (<150 ms)", TestMastermindReturnPreservesState);
        run("SB3-F09.2: Synapse 5x CloseAsync/reopen leaks 0 ComboLBox HWNDs and keeps USER handles bounded", TestSynapseCloseReopenHandleStability);
        run("SB-RV-03.1: Synapse immediate & rapid switching during catalog init in real Application.Run (CheckCrossThread=true)", TestRv03SynapseRapidSwitchInRealLoop);
        run("SB-RV-03.2: Synapse close during init, reopen, cancel init, and Shell shutdown during init (real Application.Run)", TestRv03SynapseCloseCancelReopenAndShutdown);
        if (!string.IsNullOrWhiteSpace(screenshotDir))
        {
            run("SB3-F03.Visual: Capture TasksDialog screenshots (Light/Dark, standard & compact)", () =>
                CaptureTasksDialogScreenshots(screenshotDir));
        }
    }

    private static void TestTasksDialogLiveAndCancel()
    {
        using var tasks = new TaskService();
        using var gate1 = new ManualResetEventSlim();
        using var gate2 = new ManualResetEventSlim();
        IProgress<double>? reporter = null;

        Guid failedId = tasks.Start("ArchiveTool", "Testovací selhání", (_, _) =>
            Task.FromException(new IOException("Detailní chyba archivu: poškozený záznam #42")));
        Pump(() => tasks.Snapshot.Any(w => w.Id == failedId && w.State == WorkState.Failed));

        Guid run1 = tasks.Start("ImageConverter", "Konverze Prism (úloha 1)", (ct, progress) =>
        {
            reporter = progress;
            progress.Report(0.25);
            gate1.Wait(ct);
            return Task.CompletedTask;
        });
        Guid run2 = tasks.Start("ArchiveTool", "Archivace Singularity (úloha 2)", (ct, progress) =>
        {
            progress.Report(0.60);
            gate2.Wait(ct);
            return Task.CompletedTask;
        });
        Pump(() => reporter is not null && tasks.Snapshot.Count(w => w.State == WorkState.Running) == 2);

        using var font = new Font("Segoe UI", 10f);
        using var dlg = new TasksDialog(tasks, id => id == "ImageConverter" ? "Prism" : id == "ArchiveTool" ? "Singularity" : id,
            () => (null, false), ShellPalette.For(HubTheme.Dark), font)
        {
            ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(-2000, -2000)
        };
        try
        {
            dlg.Show();
            Application.DoEvents();
            var list = Find<ListView>(dlg, "TasksList");
            var details = Find<TextBox>(dlg, "StatusDetailsText");
            var cancelBtn = Find<Button>(dlg, "CancelTaskButton");

            Check(list.Items.Count == 3, $"Expected 3 tasks in list, got {list.Items.Count}");
            // Active tasks must be ordered before finished tasks
            Check(list.Items[0].SubItems[0].Text == "Probíhá" && list.Items[1].SubItems[0].Text == "Probíhá",
                "Running tasks must appear first");
            Check(list.Items[2].SubItems[0].Text == "Chyba", "Failed task must appear after running tasks");

            // Select run1 explicitly, update its progress, and verify selection is preserved across live refresh
            int idx1 = Enumerable.Range(0, list.Items.Count).Single(i => (Guid)list.Items[i].Tag! == run1);
            list.Items[idx1].Selected = true;
            Application.DoEvents();
            Check(details.Text.Contains("Konverze Prism (úloha 1)"), "Details must show selected task name");
            Check(cancelBtn.Enabled, "Cancel must be enabled for cancelable running task");

            long verBefore = tasks.Version;
            reporter!.Report(0.75);
            Pump(() => tasks.Version > verBefore);
            dlg.RefreshNow();
            Application.DoEvents();
            Check(list.SelectedItems.Count == 1 && (Guid)list.SelectedItems[0].Tag! == run1,
                "Selection must be preserved across live progress updates");
            Check(list.SelectedItems[0].SubItems[3].Text.Contains("75"), $"Expected 75% progress, got '{list.SelectedItems[0].SubItems[3].Text}'");

            // Cancel run1 via button
            cancelBtn.PerformClick();
            Pump(() => tasks.Snapshot.Single(w => w.Id == run1).State == WorkState.Canceled);
            dlg.RefreshNow();
            Application.DoEvents();
            Check(!cancelBtn.Enabled, "Cancel button must disable once task is canceled");

            // Select failed task and verify full non-truncated error detail is visible
            int idxFail = Enumerable.Range(0, list.Items.Count).Single(i => (Guid)list.Items[i].Tag! == failedId);
            list.Items[idxFail].Selected = true;
            Application.DoEvents();
            Check(details.Text.Contains("Detailní chyba archivu: poškozený záznam #42"),
                $"Error detail missing from StatusDetailsText: '{details.Text}'");
        }
        finally
        {
            gate1.Set();
            gate2.Set();
            Pump(() => tasks.IsQuiescent);
            dlg.Close();
        }
    }

    private static void TestTasksDialogCriticalAndEmpty()
    {
        using var tasks = new TaskService();
        using var font = new Font("Segoe UI", 10f);

        // 1. Empty state
        using (var emptyDlg = new TasksDialog(tasks, id => id, () => (null, false), ShellPalette.For(HubTheme.Light), font)
        {
            ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(-2000, -2000)
        })
        {
            emptyDlg.Show();
            Application.DoEvents();
            var details = Find<TextBox>(emptyDlg, "StatusDetailsText");
            var cancelBtn = Find<Button>(emptyDlg, "CancelTaskButton");
            Check(details.Text.Contains("Žádné aktivní ani nedávné úlohy"), $"Unexpected empty text: '{details.Text}'");
            Check(!cancelBtn.Enabled, "Cancel must be disabled when empty");
            emptyDlg.Close();
        }

        // 2. Critical Backup V2 task cannot be canceled
        using var gate = new ManualResetEventSlim();
        Guid backupId = tasks.Start(BackupComponentIds.Shell, "Zálohování Backup V2", (ct, _) =>
        {
            gate.Wait(ct);
            return Task.CompletedTask;
        });
        Pump(() => tasks.Snapshot.Any(w => w.Id == backupId && w.State == WorkState.Running));
        using (var critDlg = new TasksDialog(tasks, id => "Zálohování a nastavení", () => (null, false), ShellPalette.For(HubTheme.Dark), font)
        {
            ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(-2000, -2000)
        })
        {
            try
            {
                critDlg.Show();
                Application.DoEvents();
                var cancelBtn = Find<Button>(critDlg, "CancelTaskButton");
                var details = Find<TextBox>(critDlg, "StatusDetailsText");
                Check(!cancelBtn.Enabled, "Cancel button MUST be disabled for critical Backup V2 task");
                Check(details.Text.Contains("kritická data"), "Critical task explanation must appear in details");
            }
            finally
            {
                gate.Set();
                Pump(() => tasks.IsQuiescent);
                critDlg.Close();
            }
        }
    }

    private static void TestIdleStatusBarZeroRepaints()
    {
        string root = CreateTempRoot();
        try
        {
            var (form, host, tasks) = BuildShell(root);
            var statusBar = (HubStatusBar)typeof(MainForm).GetField("_statusBar", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
            int paints = 0, layouts = 0;
            statusBar.Paint += (_, _) => paints++;
            statusBar.Layout += (_, _) => layouts++;

            bool shown = false;
            form.Shown += (_, _) => shown = true;
            form.Show();
            Pump(() => shown);
            // Settle initial paint
            var settle = Stopwatch.StartNew();
            while (settle.ElapsedMilliseconds < 400) { Application.DoEvents(); Thread.Sleep(10); }
            paints = 0; layouts = 0;

            // 3 seconds idle (~20 timer ticks at 150 ms) must produce 0 layouts and 0 paints
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 3000) { Application.DoEvents(); Thread.Sleep(15); }
            Check(layouts == 0, $"Expected 0 idle StatusBar layouts, got {layouts}");
            Check(paints == 0, $"Expected 0 idle StatusBar paints, got {paints}");

            // Active task progress must STILL update status bar smoothly
            using var gate = new ManualResetEventSlim();
            long ver0 = tasks.Version;
            tasks.Start("ImageConverter", "Aktivní test", (ct, p) =>
            {
                p.Report(0.5);
                gate.Wait(ct);
                return Task.CompletedTask;
            });
            Pump(() => tasks.Version > ver0 && statusBar.StateLabel.Text == "Pracuji");
            gate.Set();
            Pump(() => tasks.IsQuiescent && statusBar.StateLabel.Text == "Připraveno");

            form.Close();
            Pump(() => form.IsDisposed);
            host.Dispose();
            tasks.Dispose();
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    private static void TestMastermindReturnPreservesState()
    {
        string root = CreateTempRoot();
        try
        {
            var (form, host, tasks) = BuildShell(root);
            bool shown = false;
            form.Shown += (_, _) => shown = true;
            form.Show();
            Pump(() => shown);

            form.OpenModule("Mastermind");
            Application.DoEvents();
            var mmScreen = host.Open("Mastermind");

            // Mutate Mastermind map programmatically (no modal dialogs) so it is dirty with a second node
            var docProp = mmScreen.GetType().GetProperty("Document", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var map = (Map)docProp.GetValue(mmScreen)!;
            var nextMap = map.Add(map.Nodes[0].Id, default(Position), out Guid addedId);
            var apply = mmScreen.GetType().GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic)!;
            apply.Invoke(mmScreen, [nextMap, false]);
            Application.DoEvents();

            // Open another module, resize the window while Mastermind is hidden, then return to Mastermind
            form.OpenModule("ArchiveTool");
            Application.DoEvents();
            form.Size = new Size(1100, 740);
            Application.DoEvents();

            var sw = Stopwatch.StartNew();
            form.OpenModule("Mastermind");
            Application.DoEvents();
            sw.Stop();
            Check(sw.ElapsedMilliseconds < 600, $"Mastermind return after resize took {sw.ElapsedMilliseconds} ms (expected <600 ms)");

            // Verify map state & dirty flag preserved
            var afterMap = (Map)docProp.GetValue(mmScreen)!;
            Check(afterMap.Nodes.Any(n => n.Id == addedId), "Mastermind lost added node on tab return");
            var hasUnsaved = (bool)mmScreen.GetType().GetProperty("HasUnsavedChanges", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(mmScreen)!;
            Check(hasUnsaved, "Mastermind lost dirty state on tab return");

            // Measure 5 steady-state returns (no resize) -> median must be < 150 ms
            var times = new List<long>();
            for (int i = 0; i < 5; i++)
            {
                form.OpenModule("ArchiveTool"); Application.DoEvents();
                var swRet = Stopwatch.StartNew();
                form.OpenModule("Mastermind"); Application.DoEvents();
                swRet.Stop();
                times.Add(swRet.ElapsedMilliseconds);
            }
            times.Sort();
            long median = times[times.Count / 2];
            Check(median < 150, $"Mastermind steady-state return median={median}ms (expected <150ms)");

            // Discard dirty state cleanly so Close() does not prompt
            mmScreen.GetType().GetMethod("DiscardForAppClose", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(mmScreen, null);
            form.Close();
            Pump(() => form.IsDisposed);
            host.Dispose();
            tasks.Dispose();
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    private static void TestSynapseCloseReopenHandleStability()
    {
        string root = CreateTempRoot();
        try
        {
            var (form, host, tasks) = BuildShell(root);
            bool shown = false;
            form.Shown += (_, _) => shown = true;
            form.Show();
            Pump(() => shown);

            // Warmup 1 cycle
            form.OpenModule("XmlFeedExplorer"); Application.DoEvents();
            Pump(() => !tasks.Snapshot.Any(w => w.ModuleId == "XmlFeedExplorer" && w.State == WorkState.Running), 8000);
            var wClose = host.CloseAsync("XmlFeedExplorer"); Pump(() => wClose.IsCompleted, 8000);
            form.ShowHome(); Application.DoEvents();
            GC.Collect(2, GCCollectionMode.Forced, true); GC.WaitForPendingFinalizers(); GC.Collect(2, GCCollectionMode.Forced, true);

            int lboxBefore = CountComboLBoxWindows();
            uint userBefore = SampleUserHandles();
            var weakRefs = new List<WeakReference>();

            for (int i = 0; i < 5; i++)
            {
                form.OpenModule("XmlFeedExplorer"); Application.DoEvents();
                weakRefs.Add(new WeakReference(host.Open("XmlFeedExplorer")));
                Pump(() => !tasks.Snapshot.Any(w => w.ModuleId == "XmlFeedExplorer" && w.State == WorkState.Running), 8000);
                var c = host.CloseAsync("XmlFeedExplorer"); Pump(() => c.IsCompleted, 8000);
                form.ShowHome(); Application.DoEvents();
            }

            GC.Collect(2, GCCollectionMode.Forced, true); GC.WaitForPendingFinalizers(); GC.Collect(2, GCCollectionMode.Forced, true);
            int lboxAfter = CountComboLBoxWindows();
            uint userAfter = SampleUserHandles();
            long userDelta = (long)userAfter - userBefore;
            Check(lboxAfter - lboxBefore == 0, $"Leaked ComboLBox HWNDs: before={lboxBefore}, after={lboxAfter}");
            Check(userDelta <= 4, $"Synapse 5x close/reopen USER handle growth too high: {userBefore} -> {userAfter} ({userDelta:+#;-#;0})");

            form.Close();
            Pump(() => form.IsDisposed);
            host.Dispose();
            tasks.Dispose();
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    // -------------------------------------------------------------------------
    // SB-RV-03: Synapse lifecycle during catalog initialization under REAL Application.Run
    // with Control.CheckForIllegalCrossThreadCalls = true (distinguishing production from DoEvents harness).
    // -------------------------------------------------------------------------

    private static void TestRv03SynapseRapidSwitchInRealLoop()
    {
        bool prevCheck = Control.CheckForIllegalCrossThreadCalls;
        Control.CheckForIllegalCrossThreadCalls = true;
        string root = CreateTempRoot();
        Exception? failure = null;
        try
        {
            var (form, host, tasks) = BuildShell(root);
            string[] mods = ["XmlFeedExplorer", "Archivist", "ImageConverter", "ArchiveTool"];
            using var stepTimer = new System.Windows.Forms.Timer { Interval = 20 };
            int step = 0;
            const int totalSteps = 48; // 12 rapid cycles across all 4 modules while Synapse initializes asynchronously
            bool sawCrossThread = false;

            void OnFirstChance(object? _, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
            {
                if (e.Exception is System.ComponentModel.Win32Exception w32 && w32.NativeErrorCode == 1400)
                    failure ??= w32;
                else if (e.Exception is InvalidOperationException ioe &&
                    (ioe.Message.Contains("vlákn", StringComparison.OrdinalIgnoreCase) ||
                     ioe.Message.Contains("cross-thread", StringComparison.OrdinalIgnoreCase)))
                {
                    sawCrossThread = true;
                    failure ??= ioe;
                }
            }

            AppDomain.CurrentDomain.FirstChanceException += OnFirstChance;
            try
            {
                form.Shown += (_, _) =>
                {
                    // Immediately open Synapse and switch away on the very next call before catalog init finishes
                    form.OpenModule("XmlFeedExplorer");
                    form.OpenModule("Archivist");
                    stepTimer.Start();
                };
                stepTimer.Tick += (_, _) =>
                {
                    if (failure is not null || step >= totalSteps)
                    {
                        stepTimer.Stop();
                        form.Close();
                        return;
                    }
                    try
                    {
                        form.OpenModule(mods[step % mods.Length]);
                        step++;
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                        stepTimer.Stop();
                        form.Close();
                    }
                };
                Application.Run(form);
            }
            finally
            {
                AppDomain.CurrentDomain.FirstChanceException -= OnFirstChance;
                host.Dispose();
                tasks.Dispose();
            }

            Check(!sawCrossThread, $"Cross-thread UI violation in real Application.Run: {failure}");
            Check(failure is null, $"Unexpected exception during rapid Synapse switching in real Application.Run: {failure}");
            Check(step == totalSteps, $"Expected all {totalSteps} rapid switches to complete, got {step}");
        }
        finally
        {
            Control.CheckForIllegalCrossThreadCalls = prevCheck;
            try { Directory.Delete(root, true); } catch { }
        }
    }

    private static void TestRv03SynapseCloseCancelReopenAndShutdown()
    {
        bool prevCheck = Control.CheckForIllegalCrossThreadCalls;
        Control.CheckForIllegalCrossThreadCalls = true;
        string root = CreateTempRoot();
        Exception? failure = null;
        try
        {
            // Scenario A: Close tab during init -> Cancel init if busy -> Reopen -> Close cleanly -> 0 leaked ComboLBox
            var (form, host, tasks) = BuildShell(root);
            int lboxBefore = CountComboLBoxWindows();

            form.Shown += async (_, _) =>
            {
                try
                {
                    form.OpenModule("XmlFeedExplorer");
                    var closeDuringInit = await host.CloseAsync("XmlFeedExplorer");
                    if (!closeDuringInit.Closed)
                    {
                        foreach (var w in tasks.Snapshot.Where(x => x.ModuleId == "XmlFeedExplorer" && x.State == WorkState.Running))
                            tasks.Cancel(w.Id);
                        var sw = Stopwatch.StartNew();
                        while (tasks.Snapshot.Any(x => x.ModuleId == "XmlFeedExplorer" && x.State == WorkState.Running) && sw.ElapsedMilliseconds < 8000)
                            await Task.Delay(25);
                        closeDuringInit = await host.CloseAsync("XmlFeedExplorer");
                        Check(closeDuringInit.Closed, $"Synapse close after canceling init failed: {closeDuringInit.Reason}");
                    }
                    form.ShowHome();

                    form.OpenModule("XmlFeedExplorer");
                    var swReopen = Stopwatch.StartNew();
                    while (tasks.Snapshot.Any(x => x.ModuleId == "XmlFeedExplorer" && x.State == WorkState.Running) && swReopen.ElapsedMilliseconds < 10000)
                        await Task.Delay(25);
                    var screen = host.Open("XmlFeedExplorer");
                    Check(!screen.IsDisposed && screen.IsHandleCreated, "Reopened Synapse workspace must have a valid handle");

                    var close2 = await host.CloseAsync("XmlFeedExplorer");
                    Check(close2.Closed, $"Reopened Synapse close failed: {close2.Reason}");
                    form.ShowHome();
                }
                catch (Exception ex) { failure = ex; }
                finally { form.Close(); }
            };
            Application.Run(form);
            host.Dispose();
            tasks.Dispose();
            Check(failure is null, $"SB-RV-03 Scenario A failed: {failure}");

            GC.Collect(2, GCCollectionMode.Forced, true); GC.WaitForPendingFinalizers(); GC.Collect(2, GCCollectionMode.Forced, true);
            int lboxAfter = CountComboLBoxWindows();
            Check(lboxAfter - lboxBefore == 0, $"Leaked ComboLBox HWNDs after cancel/reopen: before={lboxBefore}, after={lboxAfter}");

            // Scenario B: Close Shell (MainForm.Close()) immediately during Synapse initialization
            var (form2, host2, tasks2) = BuildShell(root);
            form2.Shown += (_, _) =>
            {
                try
                {
                    form2.OpenModule("XmlFeedExplorer");
                    form2.Close();
                }
                catch (Exception ex) { failure = ex; form2.Close(); }
            };
            Application.Run(form2);
            host2.Dispose();
            tasks2.Dispose();
            Check(failure is null, $"SB-RV-03 Scenario B (Shell close during Synapse init) failed: {failure}");
            Check(form2.IsDisposed, "Shell must dispose cleanly when closed during Synapse initialization");
        }
        finally
        {
            Control.CheckForIllegalCrossThreadCalls = prevCheck;
            try { Directory.Delete(root, true); } catch { }
        }
    }

    internal static void CaptureTasksDialogScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        using var tasks = new TaskService();
        using var gate1 = new ManualResetEventSlim();
        using var gate2 = new ManualResetEventSlim();

        // Seed realistic mixed tasks: running Prism (62%), critical Backup V2 (35%), completed Singularity, failed Heritage
        Guid completedId = tasks.StartTracked("ArchiveTool", "Komprese: Projekt-2026.zip", (_, _) =>
            Task.FromResult(new WorkResult(WorkState.Completed, "Vytvořen archiv 42 souborů (18,4 MB).")));
        Guid failedId = tasks.Start("Archivist", "Ověření úložiště originálů", (_, _) =>
            Task.FromException(new IOException("Soubor 2025/pohlednice_014.jpg nebyl nalezen v připojené složce médií.")));
        Pump(() => tasks.Snapshot.Count(w => w.State != WorkState.Running) == 2);

        Guid runningId = tasks.Start("ImageConverter", "Dávkový převod WebP (24 snímků)", (ct, p) =>
        {
            p.Report(0.62);
            gate1.Wait(ct);
            return Task.CompletedTask;
        });
        Guid backupId = tasks.Start(BackupComponentIds.Shell, "Automatická záloha Backup V2", (ct, p) =>
        {
            p.Report(0.35);
            gate2.Wait(ct);
            return Task.CompletedTask;
        });
        Pump(() => tasks.Snapshot.Count(w => w.State == WorkState.Running) == 2);

        string Resolve(string id) => id switch
        {
            "ImageConverter" => "Prism",
            "ArchiveTool" => "Singularity",
            "Archivist" => "Heritage",
            BackupComponentIds.Shell => "Zálohování a nastavení",
            _ => id
        };

        try
        {
            using var font = new Font("Segoe UI", 10f);
            (string name, HubTheme theme, Size size)[] shots =
            [
                ("tasks-dark-standard.png", HubTheme.Dark, new Size(740, 490)),
                ("tasks-light-standard.png", HubTheme.Light, new Size(740, 490)),
                ("tasks-dark-compact-840x600.png", HubTheme.Dark, new Size(640, 430)),
                ("tasks-light-compact-840x600.png", HubTheme.Light, new Size(640, 430)),
            ];
            foreach (var (name, theme, size) in shots)
            {
                using var dlg = new TasksDialog(tasks, Resolve, () => (null, false), ShellPalette.For(theme), font)
                {
                    ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual,
                    Location = new Point(-2000, -2000), Size = size
                };
                dlg.Show();
                Application.DoEvents();
                dlg.RefreshNow();
                Application.DoEvents();
                using var bmp = new Bitmap(dlg.Width, dlg.Height);
                dlg.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                bmp.Save(Path.Combine(directory, name), System.Drawing.Imaging.ImageFormat.Png);
                dlg.Close();
            }
        }
        finally
        {
            gate1.Set();
            gate2.Set();
            Pump(() => tasks.IsQuiescent);
        }
    }

    private static (MainForm form, ModuleHost host, TaskService tasks) BuildShell(string root)
    {
        var paths = new HubPaths(root);
        Directory.CreateDirectory(paths.ShellDirectory);
        var tasks = new TaskService();
        var roz = new RozcestnikModule(Path.Combine(paths.ModuleDirectory("Rozcestnik"), "links.json")) { HostOwnsTray = true };
        var img = new ImageConverterModule(new ImageConverterServices(paths.ModuleDirectory("ImageConverter")));
        var xml = new XmlFeedExplorerModule();
        var cal = new KalendarModule();
        var mem = new MemoirModule();
        var mm = new MastermindModule();
        var at = new ArchiveToolModule(new ArchiveToolServices(paths.ModuleDirectory("ArchiveTool")), Path.Combine(root, "Recovery"));
        var arch = new ArchivistModule();
        var host = new ModuleHost([roz, img, xml, cal, mem, mm, at, arch], paths, tasks);
        var form = new MainForm(host, tasks, new ShellSettingsStore(paths.ShellDirectory))
        {
            ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            Location = new Point(-2000, -2000), Size = new Size(1280, 860), Opacity = 0
        };
        return (form, host, tasks);
    }

    private static string CreateTempRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), $"RadimHub-SB3-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        return root;
    }

    private static uint SampleUserHandles()
    {
        using var p = Process.GetCurrentProcess();
        p.Refresh();
        return GetGuiResources(p.Handle, GR_USEROBJECTS);
    }

    private static int CountComboLBoxWindows()
    {
        int count = 0;
        var sb = new System.Text.StringBuilder(64);
        EnumThreadWindows(GetCurrentThreadId(), (h, _) =>
        {
            sb.Clear();
            GetClassName(h, sb, sb.Capacity);
            if (sb.ToString() == "ComboLBox") count++;
            return true;
        }, IntPtr.Zero);
        return count;
    }

    private static T Find<T>(Control root, string name) where T : Control
    {
        foreach (Control c in root.Controls)
        {
            if (c is T typed && c.Name == name) return typed;
            if (c.HasChildren)
            {
                try { return Find<T>(c, name); } catch (KeyNotFoundException) { }
            }
        }
        throw new KeyNotFoundException($"Control '{name}' of type {typeof(T).Name} not found.");
    }

    private static void Pump(Func<bool> cond, int timeoutMs = 10_000)
    {
        var sw = Stopwatch.StartNew();
        while (!cond())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("Pump timeout in PlatformSb3Tests.");
            Application.DoEvents();
            Thread.Sleep(5);
        }
        Application.DoEvents();
    }

    private static void Check(bool cond, string message)
    {
        if (!cond) throw new InvalidOperationException(message);
    }
}
