using RadimHub.Contracts;

namespace RadimHub.Core;

public sealed class TaskService : ITaskService, IDisposable
{
    private sealed class Entry
    {
        public required WorkInfo Info;
        public readonly CancellationTokenSource Cancellation = new();
        public readonly TaskCompletionSource CancellationFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool CancellationRequested;
        public bool Finalizing;
        public bool Finished;
        public string? Detail;
        public Task Completion = Task.CompletedTask;
    }
    private readonly object _gate = new();
    private readonly Dictionary<Guid, Entry> _entries = [];
    private readonly HashSet<string> _suspended = new(StringComparer.OrdinalIgnoreCase);
    private long _version;
    private bool _stopping;
    /// <summary>Monotonically increasing revision incremented on every task creation, progress change, cancellation, or completion.</summary>
    public long Version => Volatile.Read(ref _version);
    /// <summary>True once shutdown task-admission closure has been acquired.</summary>
    public bool IsStopping { get { lock (_gate) return _stopping; } }
    public IReadOnlyList<WorkInfo> Snapshot
    { get { lock (_gate) return _entries.Values.Select(entry => entry.Info).ToArray(); } }
    public bool IsQuiescent
    {
        get { lock (_gate) return _entries.Values.All(entry => entry.Completion.IsCompleted &&
            (!entry.CancellationRequested || entry.CancellationFinished.Task.IsCompleted)); }
    }
    public Guid Start(string moduleId, string name, Func<CancellationToken, IProgress<double>, Task> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return StartCore(moduleId, name, async (token, progress) =>
        {
            await operation(token, progress).ConfigureAwait(false);
            return null;
        });
    }

    public Guid StartTracked(string moduleId, string name, Func<CancellationToken, IProgress<double>, Task<WorkResult>> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return StartCore(moduleId, name, async (token, progress) => await operation(token, progress).ConfigureAwait(false));
    }

    private Guid StartCore(string moduleId, string name,
        Func<CancellationToken, IProgress<double>, Task<WorkResult?>> operation)
    {
        lock (_gate)
        {
            if (_stopping) throw new InvalidOperationException("Aplikace se ukončuje.");
            if (_suspended.Contains(moduleId)) throw new InvalidOperationException("Úlohy komponenty jsou pozastavené.");
            foreach (Guid old in _entries.Where(pair => pair.Value.Completion.IsCompleted &&
                         (!pair.Value.CancellationRequested || pair.Value.CancellationFinished.Task.IsCompleted))
                         .Select(pair => pair.Key).Take(Math.Max(0, _entries.Count - 99)).ToArray())
                _entries.Remove(old);
            var entry = new Entry { Info = new(Guid.NewGuid(), name, moduleId, WorkState.Running, null, null) };
            _entries.Add(entry.Info.Id, entry);
            Interlocked.Increment(ref _version);
            entry.Completion = Task.Run(async () =>
            {
                WorkState finalState;
                WorkResult? result = null;
                try
                {
                    result = await operation(entry.Cancellation.Token, new Reporter(value =>
                    {
                        lock (_gate)
                            if (entry.Info.State == WorkState.Running && double.IsFinite(value))
                            {
                                double clamped = Math.Clamp(value, 0, 1);
                                if (entry.Info.Progress is not double prev || Math.Abs(prev - clamped) > 0.0005)
                                {
                                    entry.Info = entry.Info with { Progress = clamped };
                                    Interlocked.Increment(ref _version);
                                }
                            }
                    })).ConfigureAwait(false);
                    finalState = result?.State ??
                        (entry.Cancellation.IsCancellationRequested ? WorkState.Canceled : WorkState.Completed);
                    if (finalState is not (WorkState.Completed or WorkState.Canceled or WorkState.Failed))
                    {
                        result = null;
                        throw new InvalidOperationException("Úloha nevrátila konečný stav.");
                    }
                }
                catch (OperationCanceledException) when (entry.Cancellation.IsCancellationRequested)
                { finalState = WorkState.Canceled; }
                catch (Exception exception)
                {
                    finalState = WorkState.Failed;
                    lock (_gate)
                    {
                        entry.Info = entry.Info with { Error = exception.Message };
                        Interlocked.Increment(ref _version);
                    }
                }
                if (result is not null)
                {
                    Task callbacks;
                    lock (_gate)
                    {
                        entry.Finalizing = true;
                        callbacks = entry.CancellationRequested ? entry.CancellationFinished.Task : Task.CompletedTask;
                    }
                    await callbacks.ConfigureAwait(false);
                }
                bool dispose;
                lock (_gate)
                {
                    entry.Detail = result?.Detail;
                    entry.Info = entry.Info with
                    {
                        State = result is not null || entry.Info.Error is null ? finalState : WorkState.Failed,
                        Error = result is null ? entry.Info.Error : finalState == WorkState.Failed ? result.Detail : null
                    };
                    entry.Finished = true;
                    Interlocked.Increment(ref _version);
                    dispose = !entry.CancellationRequested || entry.CancellationFinished.Task.IsCompleted;
                }
                if (dispose) entry.Cancellation.Dispose();
            });
            return entry.Info.Id;
        }
    }

    public string? GetDetail(Guid id)
    {
        lock (_gate) return _entries.GetValueOrDefault(id)?.Detail;
    }

    public async Task WaitForCompletionAsync(Guid id)
    {
        Entry? entry;
        lock (_gate) entry = _entries.GetValueOrDefault(id);
        if (entry is null) return;
        await entry.Completion.ConfigureAwait(false);
        Task callbacks;
        lock (_gate) callbacks = entry.CancellationRequested ? entry.CancellationFinished.Task : Task.CompletedTask;
        await callbacks.ConfigureAwait(false);
    }

    private static Task CompletionOf(Entry entry) => entry.CancellationRequested
        ? Task.WhenAll(entry.Completion, entry.CancellationFinished.Task) : entry.Completion;

    public ModuleTaskPause PauseModules(IEnumerable<string> moduleIds)
    {
        var ids = moduleIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        Entry[] request;
        Task[] completion;
        lock (_gate)
        {
            if (_stopping || ids.Overlaps(_suspended))
                throw new InvalidOperationException("Úlohy vybraných komponent již nelze pozastavit.");
            _suspended.UnionWith(ids);
            var affected = _entries.Values.Where(entry => ids.Contains(entry.Info.ModuleId)).ToArray();
            request = affected.Where(entry => !entry.Finalizing && !entry.Finished && !entry.CancellationRequested).ToArray();
            foreach (var entry in request) entry.CancellationRequested = true;
            completion = affected.Select(CompletionOf).ToArray();
        }
        foreach (var entry in request) _ = RequestCancellationAsync(entry);
        return new(Task.WhenAll(completion), () => { lock (_gate) _suspended.ExceptWith(ids); });
    }

    public sealed class ModuleTaskPause : IDisposable
    {
        private Action? _resume;
        internal ModuleTaskPause(Task completion, Action resume) { Completion = completion; _resume = resume; }
        public Task Completion { get; }
        public void Dispose() => Interlocked.Exchange(ref _resume, null)?.Invoke();
    }
    public bool Cancel(Guid id)
    {
        Entry entry;
        lock (_gate)
        {
            if (!_entries.TryGetValue(id, out entry!) || entry.Finalizing || entry.Info.State != WorkState.Running) return false;
            if (entry.CancellationRequested) return true;
            // This reservation pins the CTS until asynchronous callbacks have finished.
            entry.CancellationRequested = true;
            Interlocked.Increment(ref _version);
        }
        _ = RequestCancellationAsync(entry);
        return true;
    }
    private async Task RequestCancellationAsync(Entry entry)
    {
        try { await entry.Cancellation.CancelAsync().ConfigureAwait(false); }
        catch (Exception exception)
        {
            lock (_gate)
                if (entry.Detail is null)
                {
                    entry.Info = entry.Info with
                    { State = entry.Finished ? WorkState.Failed : entry.Info.State, Error = "Zrušení úlohy: " + exception.Message };
                    Interlocked.Increment(ref _version);
                }
        }
        finally
        {
            bool dispose;
            lock (_gate)
            {
                entry.CancellationFinished.TrySetResult();
                dispose = entry.Finished;
            }
            if (dispose) entry.Cancellation.Dispose();
        }
    }
    /// <summary>
    /// Atomically closes new task admission for an imminent application shutdown if no blocking active tasks exist (SB-RV-01).
    /// Checked and sealed under the same lock as <see cref="Start"/>/<see cref="StartTracked"/> so no task (such as a scheduled
    /// Backup V2 run) can register between the check and shutdown transition.
    /// </summary>
    public bool TryEnterShutdown(out WorkInfo[] activeTasks, Func<WorkInfo, bool>? shouldBlock = null)
    {
        lock (_gate)
        {
            WorkInfo[] active = _entries.Values
                .Where(entry => !entry.Finished || (entry.CancellationRequested && !entry.CancellationFinished.Task.IsCompleted))
                .Select(entry => entry.Info)
                .ToArray();
            WorkInfo[] blocking = shouldBlock is null ? active : active.Where(shouldBlock).ToArray();
            if (blocking.Length > 0)
            {
                activeTasks = blocking;
                return false;
            }
            _stopping = true;
            activeTasks = [];
            return true;
        }
    }

    /// <summary>
    /// Reopens task admission if a prepared shutdown is aborted before irreversible Phase B begins (SB-RV-01).
    /// </summary>
    public void AbortShutdownAdmission()
    {
        lock (_gate) _stopping = false;
    }

    public async Task<bool> StopAsync(TimeSpan timeout)
    {
        Entry[] request;
        Task[] work;
        lock (_gate)
        {
            _stopping = true;
            request = _entries.Values.Where(entry =>
                entry.Info.State == WorkState.Running && !entry.Finalizing && !entry.CancellationRequested).ToArray();
            foreach (Entry entry in request) entry.CancellationRequested = true;
            work = _entries.Values.SelectMany(entry => entry.CancellationRequested
                ? new[] { entry.Completion, entry.CancellationFinished.Task } : new[] { entry.Completion }).ToArray();
        }
        foreach (Entry entry in request) _ = RequestCancellationAsync(entry);
        try { await Task.WhenAll(work).WaitAsync(timeout).ConfigureAwait(false); return true; }
        catch (TimeoutException) { return false; }
    }
    public void Dispose() => _ = StopAsync(TimeSpan.Zero);
    private sealed class Reporter(Action<double> report) : IProgress<double>
    { public void Report(double value) => report(value); }
}
