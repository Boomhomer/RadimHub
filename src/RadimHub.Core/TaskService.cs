using RadimHub.Contracts;

namespace RadimHub.Core;

public sealed class TaskService : ITaskService, IDisposable
{
    private sealed class Entry
    {
        public required WorkInfo Info;
        public readonly CancellationTokenSource Cancellation = new();
        public Task Completion = Task.CompletedTask;
    }
    private readonly object _gate = new();
    private readonly Dictionary<Guid, Entry> _entries = [];
    private bool _stopping;
    public IReadOnlyList<WorkInfo> Snapshot
    { get { lock (_gate) return _entries.Values.Select(entry => entry.Info).ToArray(); } }
    public Guid Start(string moduleId, string name, Func<CancellationToken, IProgress<double>, Task> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        lock (_gate)
        {
            if (_stopping) throw new InvalidOperationException("Aplikace se ukončuje.");
            // Keep running work; retain only the last 100 completed records.
            foreach (Guid old in _entries.Where(pair => pair.Value.Info.State != WorkState.Running)
                         .Select(pair => pair.Key).Take(Math.Max(0, _entries.Count - 99)).ToArray())
                _entries.Remove(old);
            var entry = new Entry { Info = new(Guid.NewGuid(), name, moduleId, WorkState.Running, null, null) };
            _entries.Add(entry.Info.Id, entry);
            entry.Completion = Task.Run(async () =>
            {
                try
                {
                    await operation(entry.Cancellation.Token, new Reporter(value =>
                    {
                        lock (_gate)
                            if (entry.Info.State == WorkState.Running && double.IsFinite(value))
                                entry.Info = entry.Info with { Progress = Math.Clamp(value, 0, 1) };
                    })).ConfigureAwait(false);
                    lock (_gate) entry.Info = entry.Info with
                    { State = entry.Cancellation.IsCancellationRequested ? WorkState.Canceled : WorkState.Completed };
                }
                catch (OperationCanceledException) when (entry.Cancellation.IsCancellationRequested)
                { lock (_gate) entry.Info = entry.Info with { State = WorkState.Canceled }; }
                catch (Exception exception)
                { lock (_gate) entry.Info = entry.Info with { State = WorkState.Failed, Error = exception.Message }; }
                finally { lock (_gate) entry.Cancellation.Dispose(); }
            });
            return entry.Info.Id;
        }
    }
    public bool Cancel(Guid id)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(id, out Entry? entry) || entry.Info.State != WorkState.Running) return false;
            entry.Cancellation.Cancel();
            return true;
        }
    }
    public async Task StopAsync(TimeSpan timeout)
    {
        Task[] work;
        lock (_gate)
        {
            _stopping = true;
            foreach (Entry entry in _entries.Values.Where(entry => entry.Info.State == WorkState.Running))
                entry.Cancellation.Cancel();
            work = _entries.Values.Select(entry => entry.Completion).ToArray();
        }
        try { await Task.WhenAll(work).WaitAsync(timeout).ConfigureAwait(false); }
        catch (TimeoutException) { /* Physical work may finish later; no premature CTS disposal. */ }
    }
    public void Dispose() { lock (_gate) _stopping = true; _ = StopAsync(TimeSpan.Zero); }
    private sealed class Reporter(Action<double> report) : IProgress<double>
    { public void Report(double value) => report(value); }
}
