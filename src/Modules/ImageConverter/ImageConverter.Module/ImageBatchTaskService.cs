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
    private readonly List<Entry> _entries = [];
    private bool _stopping;
    public ImageBatchTaskService(ITaskService tasks, CancellationToken lifetime, ImageBatchEngine? engine = null)
    { _tasks = tasks; _lifetime = lifetime; _engine = engine ?? new(); }
    public bool IsQuiescent { get { lock (_gate) return _entries.All(e => e.Finished.Task.IsCompleted); } }

    public ImageBatchWork Start(ImageBatchRequest request) => Start(request, null);

    internal ImageBatchWork Start(ImageBatchRequest request, Func<string, CancellationToken, Task<bool>>? confirmOverwrite)
    {
        ArgumentNullException.ThrowIfNull(request);
        lock (_gate)
        {
            if (_stopping || _lifetime.IsCancellationRequested) throw new InvalidOperationException("Modul se ukončuje.");
            _entries.RemoveAll(e => e.Finished.Task.IsCompleted);
            var entry = new Entry();
            entry.Id = _tasks.Start("ImageConverter", "Dávková konverze obrázků", async (token, progress) =>
            {
                await entry.Assigned.Task.ConfigureAwait(false);
                ImageBatchResult? result = null;
                Exception? failure = null;
                try
                {
                    using (_lifetime.UnsafeRegister(_ => _tasks.Cancel(entry.Id), null))
                        result = await _engine.RunAsync(request, new Reporter(value =>
                        {
                            lock (_gate) entry.Progress = value;
                            progress.Report(value.Total == 0 ? 0 : value.Finished / (double)value.Total);
                        }), token, confirmOverwrite).ConfigureAwait(false);
                }
                catch (Exception e) { failure = e; throw; }
                finally
                {
                    // No native work, stream or registration remains when these signal.
                    entry.Finished.TrySetResult();
                    if (failure is not null) entry.Result.TrySetResult(new([], 0, token.IsCancellationRequested, 0, 0,
                        new(ImageErrorCode.Io, "Dávka selhala; práce a cleanup skončily.", failure.Message)));
                    else entry.Result.TrySetResult(result!);
                }
                if (result.Error is not null || result.Items.Any(i => i.State == BatchItemState.Failed))
                    throw new InvalidOperationException(result.Error?.Message ?? "Některé položky dávky selhaly; podrobnosti jsou ve výsledku dávky.");
            });
            _entries.Add(entry);
            entry.Assigned.SetResult();
            return new(entry.Id, entry.Result.Task);
        }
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
    private sealed class Reporter(Action<ImageBatchProgress> report) : IProgress<ImageBatchProgress>
    { public void Report(ImageBatchProgress value) => report(value); }
}
