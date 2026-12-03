using RadimHub.Contracts;
using RadimHub.XmlFeeds;
using RadimHub.ImageDownloading;

namespace RadimHub.Modules.XmlFeedExplorer;

// Tracks the use of the one F1 scheduler in the Shell. Queued work remains owned by the scheduler.
internal sealed class ExplorerOperations(ModuleContext context, CancellationToken lifetime)
{
    private readonly object _readGate = new();
    private readonly HashSet<Task> _reads = [];

    public UpdateScheduler? Scheduler { get; set; }
    public bool IsStopping => lifetime.IsCancellationRequested;
    internal List<ExportProfile> ExportProfiles {get;}=[];
    internal List<ProductImageProfile> ImageProfiles {get;}=[];
    /// <summary>Cenový základ naposledy použitý v časové historii; karta produktu jím vykládá ceny stejně.</summary>
    internal ComparisonPriceContext? HistoryPrice {get;set;}
    internal Func<ImageDownloadSettings,ImageDownloadEngine> CreateImageDownloader {get;set;}=static settings=>new(settings);
    internal event EventHandler? ExportProfilesChanged;
    internal void SaveExportProfiles()=>ExportProfilesChanged?.Invoke(this,EventArgs.Empty);

    public Task<T> Run<T>(string name, Func<UpdateScheduler, CancellationToken, Task<T>> work, CancellationToken request = default,
        Func<Exception, string>? errorMessage = null) => RunTracked(name,(scheduler,token,_)=>work(scheduler,token),request,errorMessage);

    internal Task<T> RunTracked<T>(string name, Func<UpdateScheduler,CancellationToken,IProgress<double>,Task<T>> work,
        CancellationToken request=default,Func<Exception,string>? errorMessage=null,bool returnCanceledResults=false)
    {
        lifetime.ThrowIfCancellationRequested();
        var scheduler = Scheduler ?? throw new InvalidOperationException("CatalogNotReady");
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        Guid id = context.Tasks.Start(XmlFeedExplorerModule.Id, "XML Feed Explorer · " + name, async (token, progress) =>
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime, request);
            try
            {
                cancellation.Token.ThrowIfCancellationRequested();
                T value=await work(scheduler,cancellation.Token,progress).ConfigureAwait(false);
                if(returnCanceledResults && cancellation.IsCancellationRequested && !token.IsCancellationRequested &&
                    context.Tasks.Cancel(await started.Task.ConfigureAwait(false)))
                    await Task.Delay(Timeout.Infinite,token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                result.SetResult(value);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                if (request.IsCancellationRequested && !token.IsCancellationRequested &&
                    context.Tasks.Cancel(await started.Task.ConfigureAwait(false)))
                    await Task.Delay(Timeout.Infinite, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                result.SetCanceled(cancellation.Token);
                throw;
            }
            catch (Exception error)
            {
                // Shell's task history is visible outside the module. Include only an allowlisted message.
                var safe = new InvalidOperationException((errorMessage ?? FeedText.Error)(error));
                result.SetException(safe);
                throw safe;
            }
        });
        started.SetResult(id);
        return result.Task;
    }

    public Task<T> Read<T>(Func<FeedCatalog, T> read)
    {
        lock (_readGate)
        {
            lifetime.ThrowIfCancellationRequested();
            var catalog = (Scheduler ?? throw new InvalidOperationException("CatalogNotReady")).Catalog;
            Task<T> work = Task.Run(() =>
            {
                lifetime.ThrowIfCancellationRequested();
                T value;
                try { value = read(catalog); }
                catch (Exception error) { throw new InvalidOperationException(FeedText.Error(error)); }
                lifetime.ThrowIfCancellationRequested();
                return value;
            }, lifetime);
            _reads.Add(work);
            _ = work.ContinueWith(task =>
            {
                lock (_readGate) _reads.Remove(task);
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return work;
        }
    }

    // Called after lifetime cancellation has closed admission to new reads.
    public async Task DrainReadsAsync()
    {
        Task pending;
        lock (_readGate) pending = Task.WhenAll(_reads);
        try { await pending.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException) { } // The requesting view receives the failure.
    }

    public Task Change(string name, Action<UpdateScheduler> change) =>
        Run(name, (scheduler, _) => { change(scheduler); return Task.FromResult(true); });

    public Task<int> Queue(FeedScope scope, UpdateOperation operation) => Enqueue(scope, operation).Accepted;

    /// <summary>
    /// Zařadí aktualizace jako sledovanou úlohu Shellu. Accepted ohlásí počet přijatých požadavků,
    /// Finished výsledky pokusů včetně neúspěšných, aby je mohl zobrazit i dialog, který práci spustil.
    /// </summary>
    internal (Task<int> Accepted, Task<UpdateAttempt[]> Finished) Enqueue(FeedScope scope, UpdateOperation operation)
    {
        lifetime.ThrowIfCancellationRequested();
        UpdateScheduler scheduler = Scheduler ?? throw new InvalidOperationException("CatalogNotReady");
        var accepted = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource<UpdateAttempt[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        Guid workId = context.Tasks.Start(XmlFeedExplorerModule.Id, "XML Feed Explorer · " + FeedText.Operation(operation), async (token, _) =>
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime);
            try
            {
                cancellation.Token.ThrowIfCancellationRequested();
                UpdateAttempt[] results;
                await using (var request = scheduler.EnqueueRequest(scope, operation))
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    accepted.SetResult(request.Tickets.Count);
                    results = await Task.WhenAll(request.Tickets.Select(ticket =>
                        ticket.Completion.WaitAsync(cancellation.Token))).ConfigureAwait(false);
                }
                cancellation.Token.ThrowIfCancellationRequested();
                finished.TrySetResult(results);
                if (results.Any(a => a.State is UpdateState.Failed or UpdateState.Unavailable))
                    throw new InvalidOperationException("UpdateFailed");
                if (results.Length > 0 && results.All(a => a.State == UpdateState.Canceled))
                    await MarkCanceled();
            }
            catch (Exception) when (cancellation.IsCancellationRequested || token.IsCancellationRequested)
            {
                accepted.TrySetCanceled(cancellation.Token);
                finished.TrySetCanceled(cancellation.Token);
                await MarkCanceled();
                throw new OperationCanceledException(cancellation.Token);
            }
            catch (Exception error)
            {
                var safe = new InvalidOperationException(FeedText.Error(error));
                accepted.TrySetException(safe);
                finished.TrySetException(safe);
                throw safe;
            }

            async Task MarkCanceled()
            {
                if (!token.IsCancellationRequested && context.Tasks.Cancel(await started.Task.ConfigureAwait(false)))
                    await Task.Delay(Timeout.Infinite, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        });
        started.SetResult(workId);
        // Volající, který dokončení nesleduje, nesmí nechat výjimku nepozorovanou.
        _ = finished.Task.ContinueWith(static task => _ = task.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return (accepted.Task, finished.Task);
    }
}
