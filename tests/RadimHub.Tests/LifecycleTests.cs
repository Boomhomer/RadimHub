using System.Diagnostics;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell;

internal static class LifecycleTests
{
    public static void Register(Action<string, Action> run, bool ui)
    {
        if (ui)
        {
            run("UI: Shell never recolors module-owned controls", ThemeBoundary);
            run("UI: noncooperative work vetoes close and keeps its owner alive", TaskClose);
            run("UI: late module cleanup keeps controls alive and close can be retried", ModuleClose);
            run("UI: canceled cleanup is reported and never authorizes disposal", () => FailedCleanupProcess("canceled"));
            run("UI: failed cleanup is reported and never authorizes disposal", () => FailedCleanupProcess("error"));
            run("UI: module TimeoutException is a failure, not a wait timeout", () => FailedCleanupProcess("timeout"));
            run("UI: cleanup failure after timeout updates status without another close", () => FailedCleanupProcess("late"));
        }
        else
        {
            Add("Cancellation callbacks can reenter the service without a lock deadlock", Reentrancy);
            Add("Concurrent completion, repeated cancellation and stopping are race-safe", Races);
            Add("CTS stays alive until both work and cancellation callbacks end", CallbackLifetime);
            Add("Throwing cancellation callbacks are observed and do not skip other work", ThrowingCallback);
        }
        void Add(string name, Func<Task> test) => run(name, () =>
            Task.Run(test).WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult());
    }
    private static void Check(bool value, string text = "Lifecycle assertion failed")
    { if (!value) throw new InvalidOperationException(text); }
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task Reentrancy()
    {
        using var service = new TaskService();
        var ready = Signal();
        Guid id = service.Start("test", "reentrant", async (token, progress) =>
        {
            token.Register(() => Task.Run(() => { _ = service.Snapshot; }).GetAwaiter().GetResult());
            ready.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        });
        await ready.Task;
        Check(service.Cancel(id));
        Check(await service.StopAsync(TimeSpan.FromSeconds(2)), "Callback deadlocked reading Snapshot");
        Check(service.IsQuiescent);
    }
    private static async Task Races()
    {
        using var service = new TaskService();
        var finish = Signal();
        Guid[] ids = Enumerable.Range(0, 80).Select(index =>
            service.Start("test", "race-" + index, async (_, progress) =>
            { await finish.Task; progress.Report(1); })).ToArray();
        Task cancel = Task.Run(() => Parallel.ForEach(ids, id =>
        { service.Cancel(id); service.Cancel(id); _ = service.Snapshot; }));
        finish.SetResult();
        Task<bool> stop = service.StopAsync(TimeSpan.FromSeconds(3));
        await cancel;
        Check(await stop);
        Check(service.IsQuiescent && service.Snapshot.Count == ids.Length);
        Check(service.Snapshot.All(info => info.Error is null &&
            info.State is WorkState.Canceled or WorkState.Completed));
        service.Dispose(); service.Dispose();
        Check(ids.All(id => !service.Cancel(id)));
    }
    private static async Task CallbackLifetime()
    {
        using var service = new TaskService();
        using var release = new ManualResetEventSlim();
        var ready = Signal(); var callbackStarted = Signal(); var finishWork = Signal();
        Exception? callbackError = null;
        Guid id = service.Start("test", "lifetime", async (token, progress) =>
        {
            token.Register(() =>
            {
                callbackStarted.SetResult();
                release.Wait();
                try { _ = token.WaitHandle.WaitOne(0); }
                catch (Exception exception) { callbackError = exception; }
            });
            ready.SetResult();
            await finishWork.Task;
        });
        await ready.Task;
        var watch = Stopwatch.StartNew();
        Check(service.Cancel(id));
        Check(watch.Elapsed < TimeSpan.FromSeconds(1), "Cancel synchronously waited for a callback");
        await callbackStarted.Task;
        try
        {
            finishWork.SetResult();
            while (service.Snapshot.Single().State == WorkState.Running) await Task.Yield();
            Check(!await service.StopAsync(TimeSpan.FromMilliseconds(30)));
            Check(!service.IsQuiescent, "Service declared idle while callback was still running");
        }
        finally { release.Set(); }
        Check(await service.StopAsync(TimeSpan.FromSeconds(2)));
        Check(callbackError is null, "CTS was disposed while callback was using the token");
    }
    private static async Task ThrowingCallback()
    {
        using var service = new TaskService();
        var ready = Signal();
        int callbacks = 0;
        Guid id = service.Start("test", "throwing callback", async (token, _) =>
        {
            token.Register(() => Interlocked.Increment(ref callbacks));
            token.Register(() => throw new InvalidOperationException("expected callback failure"));
            ready.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        });
        await ready.Task;
        service.Cancel(id);
        Check(await service.StopAsync(TimeSpan.FromSeconds(2)));
        Check(callbacks == 1);
        Check(service.Snapshot.Single() is { State: WorkState.Failed, Error: not null });
    }
    private static void Pump(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Check(watch.Elapsed < TimeSpan.FromSeconds(10), "UI wait timed out");
            Application.DoEvents(); Thread.Sleep(2);
        }
        Application.DoEvents();
    }
    private static void ThemeBoundary()
    {
        WithForm((form, probe, tasks) =>
        {
            form.OpenModule("Probe");
            int changes = 0;
            probe.Screen.BackColorChanged += (_, _) => changes++;
            probe.Button.ForeColorChanged += (_, _) => changes++;
            probe.Button.BackColorChanged += (_, _) => changes++;
            Color original = probe.Screen.BackColor, originalButton = probe.Button.BackColor;
            int before = probe.Themes;
            form.SetTheme(HubTheme.Light);
            form.SetTheme(HubTheme.Dark);
            Check(changes == 0 && probe.Themes == before + 2, "Shell painted inside a module");
            Check(probe.Screen.BackColor == original && probe.Button.BackColor == originalButton);
            form.ShowHome(); form.SetTheme(HubTheme.Light); form.OpenModule("Probe");
            Check(changes == 0, "Hidden module was recolored");
            form.Close(); Pump(() => form.IsDisposed);
        });
    }
    private static void TaskClose()
    {
        var release = Signal();
        WithForm((form, probe, tasks) =>
        {
            form.OpenModule("Probe");
            bool sawDisposed = false;
            tasks.Start("Probe", "ignores cancellation", async (_, _) =>
            { await release.Task; sawDisposed = probe.Disposed; });
            try
            {
                form.Close();
                Pump(() => form.Enabled && !form.IsDisposed);
                Check(!probe.Disposed && !probe.Screen.IsDisposed);
                Check(!tasks.IsQuiescent);
                try { form.Dispose(); throw new Exception("Unsafe direct disposal succeeded"); }
                catch (InvalidOperationException) { }
            }
            finally { release.TrySetResult(); }
            Pump(() => tasks.IsQuiescent);
            Check(!sawDisposed, "Work touched an owner disposed before physical completion");
            form.Close(); Pump(() => form.IsDisposed);
            Check(probe.Disposed);
        });
    }
    private static void ModuleClose()
    {
        var release = Signal();
        WithForm((form, probe, tasks) =>
        {
            CancellationToken cleanupToken = default;
            var host = (ModuleHost)typeof(MainForm).GetField("_host",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(form)!;
            probe.Cleanup = token =>
            {
                cleanupToken = token;
                // This module WOULD throw OCE if Shell incorrectly canceled the token.
                return release.Task.WaitAsync(token);
            };
            form.OpenModule("Probe");
            try
            {
                form.Close();
                Pump(() => Labels(form).Any(label => label.Text.StartsWith("Ukončení čeká")));
                Check(!probe.Disposed && !probe.Screen.IsDisposed);
                Check(probe.Stops == 1);
                Check(!cleanupToken.IsCancellationRequested && !cleanupToken.CanBeCanceled,
                    "Waiting timeout canceled the cleanup token");
                form.Close();
                Pump(() => Labels(form).Any(label => label.Text.StartsWith("Ukončení čeká")));
                Check(probe.Stops == 1 && probe.Initializations == 1);
                int themes = probe.Themes;
                form.SetTheme(HubTheme.Light);
                Check(probe.Themes == themes, "Theme callback reached a module during cleanup");
            }
            finally { release.TrySetResult(); }
            // Wait for the real cleanup completion, not the transient Enabled flag
            // Windows can restore before asynchronous FormClosing has finished.
            Pump(() => host.CanDispose);
            form.Close(); Pump(() => form.IsDisposed);
            Check(probe.Stops == 1 && probe.Disposed);
        });
    }
    private static void FailedCleanupProcess(string kind)
    {
        // A deliberately failed cleanup must retain its form. Use an isolated test runner
        // which returns normally after assertions; do not bypass production Dispose guards.
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(LifecycleTests).Assembly.Location);
        start.ArgumentList.Add("--cleanup-failure"); start.ArgumentList.Add(kind);
        using Process child = Process.Start(start)!;
        Task<string> output = child.StandardOutput.ReadToEndAsync();
        Task<string> error = child.StandardError.ReadToEndAsync();
        Check(child.WaitForExit(15000), "Isolated cleanup test did not finish");
        Check(child.ExitCode == 0, output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
    }
    public static void FailedCleanupChild(string kind)
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-failed-cleanup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var tasks = new TaskService();
        var probe = new Probe();
        var host = new ModuleHost([probe], new(root), tasks);
        var form = new MainForm(host, tasks, new(root));
        var delayed = Signal();
        try
        {
            probe.Cleanup = _ => kind switch
            {
                "canceled" => Task.FromCanceled(new CancellationToken(canceled: true)),
                "error" => Task.FromException(new IOException("expected cleanup failure")),
                "timeout" => Task.FromException(new TimeoutException("expected module timeout")),
                "late" => delayed.Task,
                _ => throw new ArgumentException("Unknown test case")
            };
            form.Show(); form.OpenModule("Probe"); form.Close();
            if (kind == "late")
            {
                Pump(() => Labels(form).Any(label => label.Text.StartsWith("Ukončení čeká")));
                Check(host.ShutdownError is null);
                delayed.SetException(new IOException("expected late cleanup failure"));
            }
            Pump(() => form.Enabled && host.ShutdownError is not null);
            string failure = host.ShutdownError!;
            Check(failure.Contains("Probe") && (kind == "canceled"
                ? failure.Contains("přerušil cleanup") : failure.Contains("expected")));
            Pump(() => Labels(form).Any(label => label.Text.Contains(failure)));
            Check(!host.CanDispose && !probe.Disposed && !form.IsDisposed && !probe.Screen.IsDisposed);
            form.Close(); Pump(() => form.Enabled);
            Check(host.ShutdownError == failure && probe.Stops == 1 && probe.Initializations == 1);
            try { form.Dispose(); throw new Exception("Failed cleanup allowed disposal"); }
            catch (InvalidOperationException) { }
            Check(!form.IsDisposed && !probe.Disposed);
        }
        finally
        {
            // No actual work or files are in use. Keep the failed fake module alive
            // until this child test process returns normally, as required by the policy.
            GC.KeepAlive(form);
            Directory.Delete(root, true);
        }
    }
    private static IEnumerable<Label> Labels(Control root) => root.Controls.Cast<Control>()
        .SelectMany(Labels).Concat(root is Label label ? [label] : []);
    private static void WithForm(Action<MainForm, Probe, TaskService> test)
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-lifecycle-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        using var tasks = new TaskService();
        var probe = new Probe();
        using var host = new ModuleHost([probe], new(root), tasks);
        using var form = new MainForm(host, tasks, new(root));
        try { form.Show(); test(form, probe, tasks); }
        finally { if (form.IsDisposed) Directory.Delete(root, true); }
    }
    private sealed class Probe : IModule
    {
        public ModuleInfo Info { get; } = new("Probe", "Probe", "Test", "RH", "0.1.0", ModuleApi.Version);
        public UserControl Screen { get; } = new() { BackColor = Color.MediumPurple };
        public Button Button { get; } = new() { BackColor = Color.Gold, ForeColor = Color.Indigo };
        public bool Disposed;
        public int Themes, Stops, Initializations;
        public Func<CancellationToken, Task>? Cleanup;
        public void Initialize(ModuleContext context) { Initializations++; Screen.Controls.Add(Button); }
        public void ApplyTheme(HubTheme theme) => Themes++;
        public Task ShutdownAsync(CancellationToken token) { Stops++; return Cleanup?.Invoke(token) ?? Task.CompletedTask; }
        public void Dispose() { Disposed = true; Screen.Dispose(); }
    }
}
