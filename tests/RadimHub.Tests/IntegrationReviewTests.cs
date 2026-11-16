using System.Diagnostics;
using System.Reflection;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Shell;
using Rozcestnik;

internal static class IntegrationReviewTests
{
    public static void Register(Action<string, Action> run)
    {
        foreach (string mode in new[] { "tray", "cross", "hidden", "metadata" })
            run("UI: refused close restores Shell and retains tray (" + mode + ")", () => RefusedClose(mode));
        run("UI: activation callback queued during disposal is harmless", ActivationRace);
        run("UI: minimum workspace keeps original controls accessible", MinimumWorkspace);
    }
    private static T Field<T>(object target, string name) => (T)target.GetType()
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void Call(object target, string name) => target.GetType()
        .GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, null);
    private static void Check(bool value, string message = "Review regression failed")
    { if (!value) throw new InvalidOperationException(message); }
    private static void Pump(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Check(watch.Elapsed < TimeSpan.FromSeconds(12), "UI timeout");
            Application.DoEvents(); Thread.Sleep(2);
        }
        Application.DoEvents();
    }
    private static void RefusedClose(string mode)
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-tray-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, "links.json");
        RozcestnikIntegrationTests.CreateFile(path);
        using var release = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        var workRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var tasks = new TaskService();
        FolderMetadataProvider? provider = null;
        if (mode == "metadata")
        {
            File.WriteAllText(path, File.ReadAllText(path).Replace("\"iconType\":\"file\"", "\"iconType\":\"folder\""));
            provider = new FolderMetadataProvider((_, _) =>
            {
                started.Set(); release.Wait(); return FolderMetadata.Unavailable;
            }, TimeProvider.System, _ => false);
        }
        using var module = provider is null ? new RozcestnikModule(path) : new RozcestnikModule(path, provider);
        using var host = new ModuleHost([module], new(root), tasks);
        using var shell = new MainForm(host, tasks, new(Path.Combine(root, "shell")));
        try
        {
            shell.Show(); shell.OpenModule("Rozcestnik");
            var view = (Form1)module.Screen;
            NotifyIcon icon = Field<NotifyIcon>(view, "_trayIcon");
            icon.Icon = Field<Icon>(view, "_applicationIcon"); icon.Visible = true;
            if (mode == "metadata") Pump(() => started.IsSet);
            else tasks.Start("Rozcestnik", "blocked", async (_, _) => await workRelease.Task);
            if (mode != "cross") shell.Hide();
            if (mode == "tray") Call(view, "ExitApplication"); else shell.Close();
            Pump(() => shell.Visible && shell.Enabled && !shell.IsDisposed &&
                Labels(shell).Any(label => label.Text.StartsWith("Ukončení čeká")));
            Check(shell.Visible && shell.Enabled && !shell.IsDisposed, "Shell remained hidden after veto");
            Check(icon.Visible && !view.IsDisposed, "Tray disappeared before actual disposal");
            shell.Hide();
            view.RequestActivation();
            Check(shell.Visible && !shell.IsDisposed, "Activation was permanently disabled");
            release.Set(); workRelease.TrySetResult();
            Pump(() => tasks.IsQuiescent && (provider is null || provider.DisposalCompletion.IsCompleted));
            shell.Close(); Pump(() => shell.IsDisposed);
            Check(view.IsDisposed && !icon.Visible);
        }
        catch (Exception exception) { Console.WriteLine("Tray scenario body: " + exception); throw; }
        finally
        {
            release.Set(); workRelease.TrySetResult();
            if (!shell.IsDisposed) { shell.Close(); Pump(() => shell.IsDisposed); }
            if (shell.IsDisposed) Directory.Delete(root, true);
        }
    }
    private static IEnumerable<Label> Labels(Control parent) => parent.Controls.Cast<Control>()
        .SelectMany(Labels).Concat(parent is Label label ? [label] : []);
    private static void ActivationRace()
    {
        WithModule((shell, module, host, tasks) =>
        {
            int activations = 0;
            module.ActivationRequested += (_, _) => activations++;
            using var signal = new EventWaitHandle(false, EventResetMode.AutoReset,
                Field<string>(module, "_mutexName") + ".Activate");
            signal.Set();
            Pump(() => activations > 0);
            Task.Run(() => Parallel.For(0, 128, _ => module.QueueActivation())).GetAwaiter().GetResult();
            Check(tasks.StopAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult());
            Task<bool> stop = host.ShutdownAsync(TimeSpan.FromSeconds(1)); Pump(() => stop.IsCompleted);
            Check(stop.Result);
            using var raceStart = new ManualResetEventSlim();
            Task racing = Task.Run(() =>
            {
                raceStart.Wait();
                for (int i = 0; i < 128; i++) { signal.Set(); module.QueueActivation(); }
            });
            raceStart.Set();
            host.Dispose(); shell.Dispose();
            int before = activations;
            racing.GetAwaiter().GetResult();
            Task.Run(() => Parallel.For(0, 128, _ => module.QueueActivation())).GetAwaiter().GetResult();
            signal.Set(); Application.DoEvents();
            Check(activations == before && module.Screen.IsDisposed);
        });
    }
    private static void MinimumWorkspace()
    {
        WithModule((shell, module, host, tasks) =>
        {
            shell.Size = shell.MinimumSize; shell.PerformLayout(); Application.DoEvents();
            UserControl view = module.Screen;
            Check(view.ClientSize.Width >= view.MinimumSize.Width && view.ClientSize.Height >= view.MinimumSize.Height,
                "Module minimum is clipped by Shell chrome");
            foreach (string name in new[] { "_searchBox", "_gridViewButton", "_listViewButton", "_condensedViewButton", "_sortButton", "_groupsPanel" })
            {
                Control control = Field<Control>(view, name);
                Rectangle bounds = view.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                Check(control.Visible && view.ClientRectangle.Contains(bounds), "Clipped control: " + name);
            }
            foreach (Button button in Descendants(view).OfType<Button>().Where(button =>
                         button.Text.Contains("Přidat položku") || button.Text == "Nastavení"))
                Check(button.Visible && view.ClientRectangle.Contains(view.RectangleToClient(
                    button.RectangleToScreen(button.ClientRectangle))), "Clipped button: " + button.Text);
            MethodInfo keyHandler = typeof(Form1).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Check((bool)keyHandler.Invoke(view, [Message.Create(view.Handle, 0, 0, 0), Keys.Control | Keys.F])!);
            Check(Field<TextBox>(view, "_searchBox").ContainsFocus, "Ctrl+F did not focus search");
            Check((bool)keyHandler.Invoke(view, [Message.Create(view.Handle, 0, 0, 0), Keys.Escape])!);
            Check(!shell.Visible, "Escape did not hide Shell");
            ((Form1)view).RequestActivation();
            Check(shell.Visible, "Keyboard-hidden Shell could not be restored");
            shell.Close(); Pump(() => shell.IsDisposed);
        });
    }
    private static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>()
        .SelectMany(child => new[] { child }.Concat(Descendants(child)));
    private static void WithModule(Action<MainForm,RozcestnikModule,ModuleHost,TaskService> test)
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-review-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string path = Path.Combine(root,"links.json");
        RozcestnikIntegrationTests.CreateFile(path);
        using var tasks = new TaskService();
        using var module = new RozcestnikModule(path);
        using var host = new ModuleHost([module], new(root), tasks);
        using var shell = new MainForm(host,tasks,new(Path.Combine(root,"shell")));
        try { shell.Show(); shell.OpenModule("Rozcestnik"); test(shell,module,host,tasks); }
        finally { if (shell.IsDisposed) Directory.Delete(root,true); }
    }
}
