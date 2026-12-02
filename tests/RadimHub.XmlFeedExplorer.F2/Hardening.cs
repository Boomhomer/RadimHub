using System.Reflection;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginHardening(object? sender, EventArgs e)
    {
        if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { } shell) return;
        Application.Idle -= BeginHardening;
        Control.CheckForIllegalCrossThreadCalls = true;
        var output = Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_F21_EVIDENCE")!);
        Directory.CreateDirectory(output);
        try
        {
            var run = new HardeningRun(shell, Path.Combine(output, "session-" + Guid.NewGuid().ToString("N")));
            await run.Verify();
            File.WriteAllText(Path.Combine(output, "result.json"), JsonSerializer.Serialize(new
            {
                Process = Environment.ProcessPath,
                Build = typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                Tests = run.Passed
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, "failed.txt"), error.ToString());
            Environment.ExitCode = 1;
        }
        finally { shell.Close(); }
    }

    private sealed class HardeningRun(MainForm shell, string root)
    {
        private const string ModuleId = "XmlFeedExplorer";
        private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);
        private static readonly Guid Primary = new("00000000-0000-0000-0000-000000000001");
        private static readonly Guid Secondary = new("00000000-0000-0000-0000-000000000002");
        private static readonly Guid Automatic = new("00000000-0000-0000-0000-000000000003");
        private readonly TaskService _tasks = Field<TaskService>(shell, "_tasks");
        private FeedCatalog _catalog = null!;
        private UpdateScheduler _scheduler = null!;
        private IModule _module = null!;
        private object _operations = null!;
        public List<string> Passed { get; } = [];

        public async Task Verify()
        {
            await Open();
            await SharedRequest();
            await LastRequest();
            await AutomaticRequest();
            await ExplicitCancel();
            await Details();
            await Shutdown();
        }

        private async Task Open()
        {
            Directory.CreateDirectory(root);
            var paths = new HubPaths(root);
            var host = Field<ModuleHost>(shell, "_host");
            SetField(host, "_paths", paths);
            var store = new ShellSettingsStore(paths.ShellDirectory);
            store.Load();
            SetField(shell, "_settingsStore", store);
            string path = Path.Combine(root, "fixture.xml");
            await File.WriteAllTextAsync(path, "<feed><item><name>Sample</name></item></feed>");
            await Task.Run(() =>
            {
                _catalog = new FeedCatalog(paths.ModuleDirectory(ModuleId));
                foreach (var (id, name) in new[] { (Primary, "Alpha"), (Secondary, "Beta"), (Automatic, "Gamma") })
                    _catalog.ConfigureFeed(new(id, name, [new(Guid.NewGuid(), SourceKind.File, path)], []),
                        new(new(IndexMode.Structural), Retries: 0), null);
            });
            shell.OpenModule(ModuleId);
            _module = Field<Dictionary<string, IModule>>(host, "_modules")[ModuleId];
            await Until(() => (_scheduler = Field<UpdateScheduler>(_module.Screen, "_scheduler")) is not null, "scheduler ready");
            _operations = Field<object>(_module.Screen, "_operations");
        }

        private async Task SharedRequest()
        {
            using var stage = new HeldStage(_scheduler, Primary);
            Guid group = await Request([Primary, Secondary], UpdateOperation.Check);
            Guid ticket = await stage.Ticket();
            Guid single = await Request([Primary], UpdateOperation.Check);
            Check(_scheduler.Queue().Length == 2, "deduplicated batch and single request");
            Check(_tasks.Cancel(group), "cancel the batch from the Shell");
            await State(group, WorkState.Canceled);
            Check(_scheduler.Queue().Single().Ticket == ticket && Status(single) == WorkState.Running, "shared work still running");
            Check(_catalog.UpdateHistory(Secondary).Single().State == UpdateState.Canceled, "exclusive waiting job canceled");
            stage.Resume();
            await State(single, WorkState.Completed);
            Check(_catalog.UpdateHistory(Primary).Single().State == UpdateState.PendingIndex, "shared check produced one result");
            Passed.Add("Canceling an overlapping batch cancels its exclusive ticket and keeps the other Shell request running");
        }

        private async Task LastRequest()
        {
            using var stage = new HeldStage(_scheduler, Primary);
            Guid request = await Request([Primary], UpdateOperation.Check);
            Guid ticket = await stage.Ticket();
            Check(_tasks.Cancel(request), "cancel the last scoped request");
            await Until(() => RunningCanceled(_scheduler), "backend received last-owner cancellation");
            Check(Status(request) == WorkState.Running, "last owner waits for actual completion");
            Guid replacement = await Request([Primary], UpdateOperation.Check);
            var next = _scheduler.Queue().Single(item => item.State == UpdateState.Queued);
            Check(next.Ticket != ticket && next.Feed == Primary, "new request cannot join work already canceling");
            stage.Resume();
            await State(request, WorkState.Canceled);
            await State(replacement, WorkState.Completed);
            Check(_catalog.UpdateHistory(Primary).Single(item => item.Id == ticket).State == UpdateState.Canceled, "last request canceled actual work");

            // Race retention of the result against a late cancellation of the same ticket.
            using var completion = new HeldStage(_scheduler, Primary);
            var independent = _scheduler.Enqueue(new([Primary]), UpdateOperation.Check).Single();
            await completion.Ticket();
            Guid observer = await Request([Primary], UpdateOperation.Check);
            Check(_tasks.Cancel(observer), "cancel a scoped observer of the original API");
            await State(observer, WorkState.Canceled);
            Check(!RunningCanceled(_scheduler), "an independent manual enqueue still owns the work");
            using var ready = new ManualResetEventSlim();
            var race = Task.Run(() =>
            {
                if (!ready.Wait(Deadline)) throw new TimeoutException("completion race");
                _scheduler.Cancel(independent.Id);
            });
            completion.Resume();
            ready.Set();
            await race.WaitAsync(Deadline);
            var result = await independent.Completion.WaitAsync(Deadline);
            var recorded = _catalog.UpdateHistory(Primary).Single(item => item.Id == independent.Id);
            Check(recorded.State == result.State && result.State is UpdateState.PendingIndex or UpdateState.Canceled,
                "completion and cancellation yield one consistent terminal result");
            Check(!_scheduler.Cancel(independent.Id), "terminal ticket cannot be canceled again");
            Passed.Add("Last-owner cancellation waits for backend work, allows resubmission and preserves a consistent completion race");
        }

        private async Task AutomaticRequest()
        {
            using var stage = new HeldStage(_scheduler, Automatic);
            await Task.Run(() => _catalog.SaveUpdatePolicy(Automatic, new(new(IndexMode.Structural),
                UpdateTrigger.Interval, Automatic: true, IntervalMinutes: 525600, Retries: 0)));
            Guid ticket = await stage.Ticket();
            Guid observer = await Request([Automatic], UpdateOperation.Automatic);
            Check(_scheduler.Queue().Single().Ticket == ticket, "deduplicated with an actual automatic run");
            Check(_tasks.Cancel(observer), "cancel the last Shell observer");
            await State(observer, WorkState.Canceled);
            Check(!RunningCanceled(_scheduler), "scheduler still owns automatic work");
            stage.Resume();
            await Until(() => _catalog.UpdateHistory(Automatic).Any(item => item.Id == ticket && item.State == UpdateState.Current),
                "automatic work reached activation");
            await Until(() => _scheduler.Queue().Length == 0, "automatic work completed");
            Passed.Add("An automatic update remains active after its last Shell observer cancels");
        }

        private async Task ExplicitCancel()
        {
            using var stage = new HeldStage(_scheduler, Primary);
            Guid first = await Request([Primary], UpdateOperation.Check);
            Guid ticket = await stage.Ticket();
            Guid second = await Request([Primary], UpdateOperation.Check);
            Click(_module.Screen, "NavigateTasks");
            var grid = Grid(_module.Screen, "UpdateQueue");
            await Until(() => grid.RowCount == 1, "one shared update visible in Tasks");
            SelectRow(grid, 0);
            Click(_module.Screen, "CancelUpdate");
            await Until(() => RunningCanceled(_scheduler), "Tasks canceled the backend ticket explicitly");
            Check(Status(first) == WorkState.Running && Status(second) == WorkState.Running, "both wait for terminal backend result");
            stage.Resume();
            await State(first, WorkState.Canceled);
            await State(second, WorkState.Canceled);
            Check(_catalog.UpdateHistory(Primary).Single(item => item.Id == ticket).State == UpdateState.Canceled,
                "actual canceled update persisted");
            Passed.Add("The Tasks action cancels the backend update despite two active request owners");
        }

        private async Task Details()
        {
            Click(_module.Screen, "NavigateLibrary");
            var grid = Grid(_module.Screen, "FeedLibraryGrid");
            await Until(() => grid.RowCount == 3, "library ready");
            var before = _tasks.Snapshot.Select(work => work.Id).ToArray();
            for (int i = 0; i < 3; i++)
            {
                SelectByName(grid, "Alpha");
                await ReadDetail("Alpha", () => Click(_module.Screen, "OpenFeedDetail"));
            }
            SelectByName(grid, "Alpha");
            await ReadDetail("Beta", () =>
            {
                Click(_module.Screen, "OpenFeedDetail");
                SelectByName(grid, "Beta");
                Click(_module.Screen, "OpenFeedDetail");
            });
            Check(_tasks.Snapshot.Select(work => work.Id).SequenceEqual(before), "repeated reads did not add global task entries");
            Passed.Add("Repeated detail reads stay out of Shell task history and the selected feed wins a rapid change");
        }

        private async Task ReadDetail(string name, Action open)
        {
            Form? dialog = null;
            var inspection = Inspect();
            open();
            await inspection;
            await Until(() => dialog!.IsDisposed && Find<Button>(_module.Screen, "OpenFeedDetail").Enabled, "detail closed");
            async Task Inspect()
            {
                await Task.Yield();
                await Until(() => (dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(form => form.Name == "FeedDetails")) is not null, "detail opened");
                try { Check(dialog!.Text.EndsWith(name, StringComparison.Ordinal), "latest selected feed detail"); }
                finally { Click(dialog!, "CloseFeedDetail"); }
            }
        }

        private async Task Shutdown()
        {
            int ui = Environment.CurrentManagedThreadId;
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var releaseRead = new ManualResetEventSlim();
            var readMethod = _operations.GetType().GetMethod("Read")!.MakeGenericMethod(typeof(FeedState));
            Func<FeedCatalog, FeedState> load = catalog =>
            {
                Check(Environment.CurrentManagedThreadId != ui, "catalogue read runs off the UI thread");
                entered.SetResult();
                if (!releaseRead.Wait(Deadline)) throw new TimeoutException("blocked read");
                return catalog.Load(Primary);
            };
            var read = (Task<FeedState>)readMethod.Invoke(_operations, [load])!;
            using var stage = new HeldStage(_scheduler, Primary);
            try
            {
                await entered.Task.WaitAsync(Deadline);
                Guid work = await Request([Primary], UpdateOperation.Check);
                Guid ticket = await stage.Ticket();
                var stop = _module.ShutdownAsync(CancellationToken.None);
                await Until(() => RunningCanceled(_scheduler), "module cancellation reaches the worker");
                Check(!stop.IsCompleted && !read.IsCompleted && Status(work) == WorkState.Running, "shutdown waits for real read and update");
                stage.Resume();
                await State(work, WorkState.Canceled);
                Check(_catalog.UpdateHistory(Primary).Single(item => item.Id == ticket).State == UpdateState.Canceled, "work ended");
                Check(!stop.IsCompleted && !read.IsCompleted, "shutdown still waits for the active read");
                releaseRead.Set();
                try { await read.WaitAsync(Deadline); throw new InvalidOperationException("stopped read published a result"); }
                catch (OperationCanceledException) { }
                await stop.WaitAsync(Deadline);
                Check(read.IsCanceled, "shutdown canceled read only after work finished");
            }
            finally { releaseRead.Set(); }
            Passed.Add("Module shutdown waits for an actual running update and for the catalogue read to exit");
        }

        private async Task<Guid> Request(Guid[] feeds, UpdateOperation operation)
        {
            var before = _tasks.Snapshot.Select(work => work.Id).ToHashSet();
            var accepted = (Task<int>)_operations.GetType().GetMethod("Queue")!.Invoke(_operations, [new FeedScope(feeds), operation])!;
            Check(await accepted.WaitAsync(Deadline) == feeds.Length, "Shell request accepted");
            return _tasks.Snapshot.Single(work => !before.Contains(work.Id)).Id;
        }

        private WorkInfo Work(Guid id) => _tasks.Snapshot.Single(work => work.Id == id);
        private WorkState Status(Guid id) => Work(id).State;
        private async Task State(Guid id, WorkState expected)
        {
            await Until(() => Status(id) != WorkState.Running, $"Shell task became {expected}");
            var work = Work(id);
            Check(work.State == expected, $"Expected {expected}, got {work.State}. {work.Error}");
        }

        private static bool RunningCanceled(UpdateScheduler scheduler)
        {
            var job = Field<object?>(scheduler, "running");
            return job is not null && Field<CancellationTokenSource>(job, "Cancel").IsCancellationRequested;
        }

        private sealed class HeldStage : IDisposable
        {
            private readonly UpdateScheduler _scheduler;
            private readonly Guid _feed;
            private readonly TaskCompletionSource<Guid> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly TaskCompletionSource _resume = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public HeldStage(UpdateScheduler scheduler, Guid feed)
            {
                _scheduler = scheduler;
                _feed = feed;
                _scheduler.Progress += Hold;
            }

            private void Hold(UpdateProgress progress)
            {
                if (progress.Feed != _feed || progress.Stage != "SourceCheck" || !_started.TrySetResult(progress.Attempt)) return;
                _resume.Task.WaitAsync(Deadline).GetAwaiter().GetResult();
            }

            public Task<Guid> Ticket() => _started.Task.WaitAsync(Deadline);
            public void Resume() => _resume.TrySetResult();
            public void Dispose()
            {
                _scheduler.Progress -= Hold;
                Resume();
            }
        }
    }
}
