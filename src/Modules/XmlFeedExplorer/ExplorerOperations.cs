using RadimHub.Contracts;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

// Tracks the use of the one F1 scheduler in the Shell. Queued work remains owned by the scheduler.
internal sealed class ExplorerOperations(ModuleContext context, CancellationToken lifetime)
{
    public UpdateScheduler? Scheduler { get; set; }

    public Task<T> Run<T>(string name, Func<UpdateScheduler, CancellationToken, Task<T>> work)
    {
        lifetime.ThrowIfCancellationRequested();
        var scheduler = Scheduler ?? throw new InvalidOperationException("CatalogNotReady");
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Tasks.Start(XmlFeedExplorerModule.Id, "XML Feed Explorer · " + name, async (token, _) =>
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime);
            try
            {
                cancellation.Token.ThrowIfCancellationRequested();
                result.SetResult(await work(scheduler, cancellation.Token).ConfigureAwait(false));
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                result.SetCanceled(cancellation.Token);
                throw;
            }
            catch (Exception error)
            {
                // Shell's task history is visible outside the module. Include only an allowlisted message.
                var safe = new InvalidOperationException(FeedText.Error(error));
                result.SetException(safe);
                throw safe;
            }
        });
        return result.Task;
    }

    public Task<T> Read<T>(Func<FeedCatalog, T> read) =>
        Run("načtení katalogu", (scheduler, _) => Task.FromResult(read(scheduler.Catalog)));

    public Task Change(string name, Action<UpdateScheduler> change) =>
        Run(name, (scheduler, _) => { change(scheduler); return Task.FromResult(true); });

    public Task<int> Queue(FeedScope scope, UpdateOperation operation)
    {
        lifetime.ThrowIfCancellationRequested();
        UpdateScheduler scheduler = Scheduler ?? throw new InvalidOperationException("CatalogNotReady");
        var accepted = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        Guid workId = context.Tasks.Start(XmlFeedExplorerModule.Id, "XML Feed Explorer · " + FeedText.Operation(operation), async (token, _) =>
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime);
            try
            {
                cancellation.Token.ThrowIfCancellationRequested();
                var tickets = scheduler.Enqueue(scope, operation);
                accepted.SetResult(tickets.Count);
                using var registration = cancellation.Token.Register(() =>
                {
                    foreach (var ticket in tickets) scheduler.Cancel(ticket.Id);
                });
                // A ticket may be shared after scheduler deduplication. Every observer waits for actual completion.
                var results = await Task.WhenAll(tickets.Select(ticket => ticket.Completion)).ConfigureAwait(false);
                if (results.Any(a => a.State is UpdateState.Failed or UpdateState.Unavailable))
                    throw new InvalidOperationException("UpdateFailed");
                if (results.Length > 0 && results.All(a => a.State == UpdateState.Canceled) &&
                    context.Tasks.Cancel(await started.Task.ConfigureAwait(false)))
                    await Task.Delay(Timeout.Infinite, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                accepted.TrySetCanceled(cancellation.Token);
                throw;
            }
            catch (Exception error)
            {
                var safe = new InvalidOperationException(FeedText.Error(error));
                accepted.TrySetException(safe);
                throw safe;
            }
        });
        started.SetResult(workId);
        return accepted.Task;
    }
}
