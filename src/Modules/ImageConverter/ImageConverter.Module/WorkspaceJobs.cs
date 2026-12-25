using RadimHub.Contracts;

namespace RadimHub.Modules.ImageConverter;

// No worker touches a Control. The UI polls completed owned results; shutdown
// awaits real workers and disposes unclaimed results before controls can go away.
// IC-B F-06: short automatic work (previews) runs as internal tracked work of the workspace, not as TaskService
// operations, so it never floods the task history. It keeps the same cancellation, shutdown wait and result ownership.
internal sealed class WorkspaceJobs(ITaskService tasks, CancellationToken lifetime) : IDisposable
{
    private readonly List<IJob> _jobs = [];
    private bool _stopping;
    private interface IJob
    {
        Guid Id { get; }
        CancellationTokenSource? Local { get; }
        Task Finished { get; }
        void Discard();
    }
    internal sealed class Job<T>(Action<T> dispose) : IJob
    {
        public Guid Id { get; internal set; }
        internal readonly TaskCompletionSource Assigned = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Finished => Done.Task;
        internal T? Value;
        internal Exception? Error;
        internal bool HasValue;
        public CancellationTokenSource? Local { get; internal set; }
        internal T Take()
        {
            if (!Finished.IsCompleted || !HasValue) throw new InvalidOperationException("Výsledek ještě není dostupný.");
            T result = Value!; Value = default; HasValue = false; return result;
        }
        public void Discard()
        {
            if (HasValue) { dispose(Value!); Value = default; HasValue = false; }
            if (Finished.IsCompleted) { Local?.Dispose(); Local = null; }
        }
    }
    private sealed class NoProgress : IProgress<double> { public void Report(double value) { } }

    /// <summary>Internal work of the workspace: tracked for cancellation and shutdown, but not listed in TaskService.</summary>
    internal Job<T> StartInternal<T>(Func<CancellationToken, Task<T>> operation, Action<T>? dispose = null)
    {
        if (_stopping || lifetime.IsCancellationRequested) throw new InvalidOperationException("Modul se ukončuje.");
        var job = new Job<T>(dispose ?? (_ => { })) { Local = CancellationTokenSource.CreateLinkedTokenSource(lifetime) };
        var token = job.Local.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                T value = await operation(token).ConfigureAwait(false);
                job.Value = value; job.HasValue = true;
                token.ThrowIfCancellationRequested();
            }
            catch (Exception e) { job.Error = e; }
            finally { job.Done.TrySetResult(); }
        }, CancellationToken.None);
        _jobs.Add(job); return job;
    }

    internal Job<T> Start<T>(string name, Func<CancellationToken, IProgress<double>, Task<T>> operation, Action<T>? dispose = null,
        Func<T, string?>? failure = null)
    {
        if (_stopping || lifetime.IsCancellationRequested) throw new InvalidOperationException("Modul se ukončuje.");
        var job = new Job<T>(dispose ?? (_ => { }));
        job.Id = tasks.StartTracked("ImageConverter", name, async (token, progress) =>
        {
            await job.Assigned.Task.ConfigureAwait(false);
            try
            {
                using (lifetime.UnsafeRegister(_ => tasks.Cancel(job.Id), null))
                {
                    T value = await operation(token, progress).ConfigureAwait(false);
                    job.Value = value; job.HasValue = true;
                    if (failure?.Invoke(value) is { } message)
                    {
                        job.Error = new InvalidOperationException(message);
                        return new WorkResult(WorkState.Failed, message);
                    }
                    // If the operation completed and committed its output without throwing OCE, late cancellation does not
                    // turn a published result into Canceled (PLAT-F04).
                    return new WorkResult(WorkState.Completed, "Dokončeno.");
                }
            }
            catch (OperationCanceledException e) when (token.IsCancellationRequested)
            {
                job.Error = e;
                return new WorkResult(WorkState.Canceled, "Operace byla zrušena.");
            }
            catch (Exception e)
            {
                job.Error = e;
                return new WorkResult(WorkState.Failed, e.Message);
            }
            finally { job.Done.TrySetResult(); }
        });
        _jobs.Add(job); job.Assigned.SetResult(); return job;
    }
    internal void Cancel<T>(Job<T>? job) { if (job is not null) Cancel((IJob)job); }
    private void Cancel(IJob job)
    {
        if (job.Finished.IsCompleted) return;
        if (job.Local is { } local) local.Cancel(); else tasks.Cancel(job.Id);
    }
    internal void Release<T>(Job<T> job)
    {
        if (!job.Finished.IsCompleted) throw new InvalidOperationException("Práce ještě běží.");
        job.Discard(); _jobs.Remove(job);
    }
    internal bool IsQuiescent => _jobs.All(j => j.Finished.IsCompleted);
    internal int RunningInternal => _jobs.Count(j => j.Local is not null && !j.Finished.IsCompleted);
    internal async Task ShutdownAsync()
    {
        _stopping = true;
        foreach (var job in _jobs) Cancel(job);
        await Task.WhenAll(_jobs.Select(j => j.Finished));
        foreach (var job in _jobs) job.Discard();
        _jobs.Clear();
    }
    public void Dispose()
    {
        if (!IsQuiescent) throw new InvalidOperationException("Načítání obrázků ještě neskončilo.");
        _stopping = true;
        foreach (var job in _jobs) job.Discard();
        _jobs.Clear();
    }
}
