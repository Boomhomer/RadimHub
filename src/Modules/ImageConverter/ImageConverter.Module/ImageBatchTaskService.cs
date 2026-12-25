using RadimHub.Contracts;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

public sealed record ImageBatchWork(Guid Id, Task<ImageBatchResult> Completion);

/// <summary>Tracks planning, all workers and cleanup as one TaskService operation.
/// Navigation does not stop this service. Shutdown expires only the caller's wait.</summary>
public sealed class ImageBatchTaskService : IDisposable
{
    private sealed class Entry
    {
        internal Guid Id;
        internal ImageBatchProgress Progress = new(0, 0, 0, 0) { Checking = true };
        internal readonly TaskCompletionSource Assigned = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<ImageBatchResult> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private readonly object _gate = new();
    private readonly ITaskService _tasks;
    private readonly CancellationToken _lifetime;
    private readonly ImageBatchEngine _engine;
    /// <summary>The engine of the batches, also for their previews (IC-E4).</summary>
    internal ImageBatchEngine Engine => _engine;
    private readonly List<Entry> _entries = [];
    private bool _stopping;
    public ImageBatchTaskService(ITaskService tasks, CancellationToken lifetime, ImageBatchEngine? engine = null)
    { _tasks = tasks; _lifetime = lifetime; _engine = engine ?? new(); }
    public bool IsQuiescent { get { lock (_gate) return _entries.All(e => e.Finished.Task.IsCompleted); } }
    /// <summary>
    /// Raised on any thread after a batch started or finished (IC-B F-04): observers that poll only while work is pending
    /// learn about batches started elsewhere, for example by automation. Never raised under the service lock.
    /// </summary>
    internal event Action? ActivityChanged;
    private void RaiseActivity() { try { ActivityChanged?.Invoke(); } catch (Exception) { } }

    public ImageBatchWork Start(ImageBatchRequest request) => Start(request, null);

    /// <summary>
    /// Starts a batch with interactive collision decisions. <see cref="BatchCollisionPolicy.Ask"/> requires
    /// <paramref name="resolver"/>; the engine never calls it while a publication lock is held.
    /// </summary>
    internal ImageBatchWork Start(ImageBatchRequest request, IBatchConflictResolver? resolver)
    {
        ArgumentNullException.ThrowIfNull(request);
        ImageBatchWork work;
        lock (_gate)
        {
            if (_stopping || _lifetime.IsCancellationRequested) throw new InvalidOperationException("Modul se ukončuje.");
            _entries.RemoveAll(e => e.Finished.Task.IsCompleted);
            var entry = new Entry();
            entry.Id = _tasks.StartTracked("ImageConverter", "Dávková konverze obrázků", async (token, progress) =>
            {
                await entry.Assigned.Task.ConfigureAwait(false);
                ImageBatchResult? result = null;
                Exception? failure = null;
                try
                {
                    using (_lifetime.UnsafeRegister(_ => _tasks.Cancel(entry.Id), null))
                        result = await _engine.RunAsync(request, resolver, new Reporter(value =>
                        {
                            lock (_gate) entry.Progress = value;
                            progress.Report(value.Total == 0 ? 0 : value.Finished / (double)value.Total);
                        }), token).ConfigureAwait(false);
                }
                catch (Exception e) { failure = e; }
                finally
                {
                    // No native work, stream or registration remains when these signal.
                    entry.Finished.TrySetResult();
                    RaiseActivity();
                    if (failure is not null) entry.Result.TrySetResult(new([], 0, token.IsCancellationRequested, 0, 0,
                        new(ImageErrorCode.Io, "Dávka selhala; práce a cleanup skončily.", failure.Message)));
                    else entry.Result.TrySetResult(result!);
                }
                if (failure is OperationCanceledException && token.IsCancellationRequested)
                    return new WorkResult(WorkState.Canceled, "Dávka byla zrušena před dokončením.");
                if (failure is not null)
                    return new WorkResult(WorkState.Failed, failure.Message);
                return ClassifyBatchResult(result!);
            });
            _entries.Add(entry);
            entry.Assigned.SetResult();
            work = new(entry.Id, entry.Result.Task);
        }
        RaiseActivity();
        return work;
    }
    public bool Cancel(Guid id)
    { lock (_gate) return _entries.Any(e => e.Id == id && !e.Finished.Task.IsCompleted) && _tasks.Cancel(id); }
    public ImageBatchProgress? GetProgress(Guid id)
    { lock (_gate) return _entries.FirstOrDefault(e => e.Id == id)?.Progress; }
    public async Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        Entry[] entries;
        lock (_gate) { _stopping = true; entries = _entries.ToArray(); }
        foreach (var entry in entries) if (!entry.Finished.Task.IsCompleted) _tasks.Cancel(entry.Id);
        // WaitAsync is only a caller wait. It neither releases resources nor completes jobs.
        await Task.WhenAll(entries.Select(e => e.Finished.Task)).WaitAsync(cancellationToken).ConfigureAwait(false);
    }
    public void Dispose()
    {
        lock (_gate)
        {
            if (_entries.Any(e => !e.Finished.Task.IsCompleted)) throw new InvalidOperationException("Dávka ještě nedokončila práci a cleanup.");
            _stopping = true;
        }
    }
    private static WorkResult ClassifyBatchResult(ImageBatchResult result)
    {
        if (result.Error is not null)
            return new(WorkState.Failed, result.Error.Message);
        int total = result.Items.Length;
        int succeeded = result.Items.Count(i => i.State == BatchItemState.Completed);
        int skipped = result.Items.Count(i => i.State == BatchItemState.Skipped);
        int failed = result.Items.Count(i => i.State == BatchItemState.Failed);
        int canceled = result.Items.Count(i => i.State == BatchItemState.Canceled);
        if (failed > 0)
            return new(WorkState.Failed, succeeded > 0
                ? $"Částečně dokončeno: {succeeded} z {total}, chyby: {failed}{(canceled > 0 ? $", zrušeno: {canceled}" : "")}."
                : $"Některé položky dávky selhaly ({failed} z {total}); podrobnosti jsou ve výsledku dávky.");
        if (succeeded > 0 && (result.Canceled || canceled > 0))
            return new(WorkState.Completed, $"Částečně dokončeno: {succeeded} z {total} (zrušeno: {canceled}).");
        if (result.Canceled || (canceled > 0 && succeeded == 0 && skipped == 0))
            return new(WorkState.Canceled, "Dávka byla zrušena před uložením výstupu.");
        return new(WorkState.Completed, skipped > 0
            ? $"Dokončeno: {succeeded} převedeno, {skipped} přeskočeno."
            : $"Dokončeno ({succeeded}).");
    }

    private sealed class Reporter(Action<ImageBatchProgress> report) : IProgress<ImageBatchProgress>
    { public void Report(ImageBatchProgress value) => report(value); }
}
