using Microsoft.Data.Sqlite;

namespace RadimHub.XmlFeeds;

public sealed record UpdateTicket(Guid Id,Guid Feed,UpdateOperation Operation,Task<UpdateAttempt> Completion);
public sealed class UpdateRequest : IAsyncDisposable
{
    private readonly Lazy<Task> release;
    public IReadOnlyList<UpdateTicket> Tickets {get;}

    internal UpdateRequest(UpdateTicket[] tickets, Func<Task> release)
    {
        Tickets=Array.AsReadOnly(tickets);
        this.release=new(release);
    }

    /// <summary>Release this request and wait for any work canceled on its behalf.</summary>
    public ValueTask DisposeAsync()=>new(release.Value);
}
public sealed record UpdateQueueItem(Guid Ticket,Guid Feed,UpdateOperation Operation,UpdateState State,DateTimeOffset Eligible)
{
    public Guid Attempt { get; init; }
}

public sealed class UpdateScheduler : IAsyncDisposable
{
    private sealed class Job(Guid feed,UpdateOperation op)
    {
        internal readonly Guid Ticket=Guid.NewGuid(),Feed=feed;
        internal readonly UpdateOperation Operation=op;
        internal readonly TaskCompletionSource<UpdateAttempt> Done=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly CancellationTokenSource Cancel=new();
        internal DateTimeOffset Due=DateTimeOffset.UtcNow;
        internal int Retries;
        internal int Requests;
        internal bool IndependentlyOwned;
        internal Guid PendingAttempt;
        internal DateTimeOffset Enqueued;
    }
    private sealed record SourceSignal(long Revision,DateTimeOffset At);
    private const int QueueLimit=256;
    private readonly object gate=new();
    private readonly List<Job> queue=[];
    private readonly Dictionary<(Guid Feed,string Path,long Revision),FileSystemWatcher> watchers=[];
    private readonly Dictionary<Guid,long> watchedRevisions=[];
    private readonly Dictionary<Guid,SourceSignal> signals=[];
    private readonly SemaphoreSlim pulse=new(0,1);
    private readonly CancellationTokenSource stop=new();
    private readonly FileStream coordinator,dbHandle;
    private readonly WorkerClient worker;
    private readonly Task consumer,clock;
    private Job? running;
    private bool verifyAgain;
    private Task? closing;
    public FeedCatalog Catalog {get;}
    public ViewerWorkspace CreateViewer() => new(Catalog, worker);
    public FeedMapping CreateMapping() => new(Catalog, worker);
    public event Action<UpdateProgress>? Progress;
    public string? ScheduleDiagnostic {get;private set;}

    private UpdateScheduler(FeedCatalog catalog,WorkerClient worker,FileStream coordinator,FileStream dbHandle)
    {
        Catalog=catalog;this.worker=worker;this.coordinator=coordinator;this.dbHandle=dbHandle;
        consumer=Task.Run(Consume);
        clock=Task.Run(Schedule);
    }
    public static Task<UpdateScheduler> OpenAsync(string root,WorkerClient worker,CancellationToken cancellation=default)=>
        OpenAsync(root,worker,null,null,cancellation);

    /// <summary>
    /// Opens the catalog and its scheduler off the calling thread. With <paramref name="upgrade"/> a v14 catalog migrates to
    /// v15 first (SPB-07D.5.3). <paramref name="progress"/> learns each step as it starts. Cancellation is honoured between
    /// the steps and interrupts the read-only checks; a cancelled open releases its locks and leaves the catalog as the last
    /// completed step left it.
    /// </summary>
    internal static Task<UpdateScheduler> OpenAsync(string root,WorkerClient worker,CatalogUpgrade? upgrade,
        IProgress<CatalogOpenProgress>? progress,CancellationToken cancellation)=>Task.Run(async ()=>{
        cancellation.ThrowIfCancellationRequested();
        if(!Path.IsPathFullyQualified(root) || Paths.Network(root) || new DriveInfo(Path.GetPathRoot(root)!).DriveType!=DriveType.Fixed)
            throw new IOException("LocalFixedVolumeRequired");
        string path=Path.Combine(Paths.DirectoryUnder(root,"staging"),"updates.lock");
        Paths.CheckLinks(path);
        var lease=new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        FileStream? db=null;
        try
        {
            path=Path.Combine(Paths.DirectoryUnder(root,"library"),"feed.db");
            Paths.CheckLinks(path);
            db=new(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.ReadWrite);
            var catalog=new FeedCatalog(root,upgrade,phase:progress is null ? null : step=>progress.Report(new(step)),
                cancellation:cancellation);
            cancellation.ThrowIfCancellationRequested();
            progress?.Report(new(CatalogOpenPhase.Recovering));
            var acquirer=new FeedAcquirer(catalog,worker);
            await acquirer.RecoverAsync(cancellation);
            catalog.RecoverIndex(cancellation);
            catalog.RecoverUpdates();
            var feeds=catalog.Select(all:true).ToArray();
            for(int i=0;i<feeds.Length;i++)
            {
                cancellation.ThrowIfCancellationRequested();
                progress?.Report(new(CatalogOpenPhase.Maintaining,i,feeds.Length));
                await catalog.MaintainAsync(feeds[i],catalog.GetUpdatePolicy(feeds[i]).Retention??new(),acquirer,cancellation);
            }
            cancellation.ThrowIfCancellationRequested();
            return new UpdateScheduler(catalog,worker,lease,db);
        }
        catch {db?.Dispose();lease.Dispose();throw;}
    },cancellation);
    private void Wake() {if(pulse.CurrentCount==0) {try {pulse.Release();}catch(SemaphoreFullException){}}}
    public IReadOnlyList<UpdateTicket> Enqueue(FeedScope scope,UpdateOperation operation) =>
        EnqueueJobs(scope,operation,scoped:false).Select(Ticket).ToArray();

    /// <summary>Keep deduplicated work alive for this request until it is released.</summary>
    public UpdateRequest EnqueueRequest(FeedScope scope,UpdateOperation operation)
    {
        var jobs=EnqueueJobs(scope,operation,scoped:true);
        return new(jobs.Select(Ticket).ToArray(),()=>ReleaseRequest(jobs));
    }

    private static UpdateTicket Ticket(Job job)=>new(job.Ticket,job.Feed,job.Operation,job.Done.Task);

    private Job[] EnqueueJobs(FeedScope scope,UpdateOperation operation,bool scoped)
    {
        if(!Enum.IsDefined(operation)) throw new ArgumentOutOfRangeException(nameof(operation));
        lock(gate)
        {
            ObjectDisposedException.ThrowIf(stop.IsCancellationRequested,this);
            var feeds=Catalog.Select(scope.Feeds,scope.Groups,scope.All);
            if(operation==UpdateOperation.Automatic) feeds=feeds.Where(f=>!Catalog.IsFeedSuspended(f)).ToArray();
            int additions=feeds.Count(f=>Find(f,operation)==null);
            if(additions+queue.Count>QueueLimit) throw new InvalidOperationException("QueueFull");
            if(additions>0 && new DriveInfo(Path.GetPathRoot(Catalog.Root)!).AvailableFreeSpace<UpdateRunner.AuditReserveBytes)
                throw new InvalidOperationException("AuditStorageFull");
            var jobs=new List<Job>();
            var created=new List<Job>();
            try
            {
                foreach(var feed in feeds)
                {
                    var job=Find(feed,operation);
                    if(job==null)
                    {
                        job=new(feed,operation);
                        job.PendingAttempt=job.Ticket;
                        job.Enqueued=DateTimeOffset.UtcNow;
                        try {Catalog.StoreAttempt(Waiting(job,UpdateState.Queued));}
                        catch(Exception error)
                        {
                            job.Cancel.Dispose();
                            if(error is SqliteException {SqliteErrorCode:13})
                                throw new InvalidOperationException("AuditStorageFull",error);
                            throw;
                        }
                        queue.Add(job);
                        if(scoped) created.Add(job);
                    }
                    if(!scoped) job.IndependentlyOwned=true;
                    jobs.Add(job);
                }
                if(scoped)
                    foreach(var job in jobs) job.Requests++;
                Wake();
                return jobs.ToArray();
            }
            catch
            {
                foreach(var job in created)
                {
                    queue.Remove(job);
                    CancelWaiting(job);
                    // The failed enqueue never handed these tickets to an observer.
                    _=job.Done.Task.Exception;
                }
                throw;
            }
        }
    }

    private Task ReleaseRequest(Job[] jobs)
    {
        var canceled=new List<Task>();
        lock(gate)
        {
            foreach(var job in jobs)
            {
                job.Requests--;
                if(job.Requests!=0 || job.IndependentlyOwned || job.Done.Task.IsCompleted) continue;
                CancelJob(job);
                canceled.Add(job.Done.Task);
            }
        }
        return Task.WhenAll(canceled);
    }

    private Job? Find(Guid feed,UpdateOperation op)=>running?.Feed==feed && running.Operation==op &&
        !running.Cancel.IsCancellationRequested && !running.Done.Task.IsCompleted?running:
        queue.FirstOrDefault(j=>j.Feed==feed && j.Operation==op);
    public UpdateQueueItem[] Queue()
    {
        lock(gate) return queue.Select(j=>Describe(j,UpdateState.Queued))
            .Concat(running==null?[]:[Describe(running,UpdateState.Running)]).ToArray();
    }
    private static UpdateQueueItem Describe(Job job,UpdateState state) =>
        new(job.Ticket,job.Feed,job.Operation,state,job.Due) { Attempt = job.PendingAttempt };

    public void RemoveRegistration(Guid feed, long reviewedRevision)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(stop.IsCancellationRequested, this);
            if (running?.Feed == feed || queue.Any(job => job.Feed == feed))
                throw new InvalidOperationException("FeedBusy");
            Catalog.RemoveRegistration(feed, reviewedRevision);
        }
    }

    public Task<UpdateAttempt> AcceptReviewAsync(Guid attempt, CancellationToken cancellation = default) =>
        Catalog.AcceptReviewAsync(attempt, worker, cancellation);

    public Task<MaintenanceResult> MaintainFeedAsync(Guid feed, CancellationToken cancellation = default) =>
        Catalog.MaintainAsync(feed, Catalog.GetUpdatePolicy(feed).Retention ?? new(), new FeedAcquirer(Catalog, worker), cancellation,
            includeUnregisteredSnapshots: true);
    public bool Cancel(Guid ticket)
    {
        lock(gate)
        {
            var job=running?.Ticket==ticket?running:queue.Find(j=>j.Ticket==ticket);
            return job!=null && CancelJob(job);
        }
    }
    private bool CancelJob(Job job)
    {
        if(job.Done.Task.IsCompleted) return false;
        if(running==job){job.Cancel.Cancel();return true;}
        if(!queue.Remove(job)) return false;
        CancelWaiting(job);
        return true;
    }
    private UpdateAttempt Waiting(Job job,UpdateState state)=>new(job.PendingAttempt,job.Feed,job.Operation,job.Enqueued,
        Catalog.Load(job.Feed).Revision,Catalog.ActiveGeneration(job.Feed))
        {State=state,RequestId=job.Ticket,Ended=state==UpdateState.Canceled?DateTimeOffset.UtcNow:null};
    private void CancelWaiting(Job job)
    {
        try {job.Done.TrySetResult(Catalog.StoreAttempt(Waiting(job,UpdateState.Canceled)));}
        catch(Exception e) {job.Done.TrySetException(e);}
        job.Cancel.Dispose();
    }
    private async Task Consume()
    {
        var runner=new UpdateRunner(Catalog,worker);
        while(!stop.IsCancellationRequested)
        {
            Job? job;
            SourceSignal? claimed=null;
            lock(gate)
            {
                job=queue.Where(j=>j.Due<=DateTimeOffset.UtcNow).OrderBy(j=>j.Operation==UpdateOperation.Automatic).FirstOrDefault();
                if(job!=null)
                {
                    queue.Remove(job);
                    running=job;
                    if(job.Operation==UpdateOperation.Automatic) signals.TryGetValue(job.Feed,out claimed);
                }
            }
            if(job==null)
            {
                try {await pulse.WaitAsync(TimeSpan.FromSeconds(1),stop.Token);}
                catch(OperationCanceledException) when(stop.IsCancellationRequested){break;}
                continue;
            }
            bool retry=false;
            try
            {
                if(verifyAgain) { FeedCatalog.Verify(Catalog.Root);verifyAgain=false; }
                var report=await runner.Run(job.PendingAttempt,job.Ticket,job.Feed,job.Operation,p=>{
                    if(p.Stage=="SourceCheck" && claimed!=null)
                    {
                        lock(gate)
                            if(signals.TryGetValue(job.Feed,out var latest) && ReferenceEquals(latest,claimed))
                                signals.Remove(job.Feed);
                    }
                    try {Progress?.Invoke(p);}catch(Exception){ScheduleDiagnostic="ProgressObserver";}
                },job.Cancel.Token);
                verifyAgain=report.Diagnostic is "Sqlite11" or "Sqlite26" or "IndexIntegrity";
                var policy=Catalog.GetUpdatePolicy(job.Feed);
                lock(gate)
                {
                    retry=!job.Cancel.IsCancellationRequested && !stop.IsCancellationRequested && job.Retries<policy.Retries &&
                        queue.Count<QueueLimit && (job.Operation!=UpdateOperation.Automatic || policy.Automatic && !Catalog.IsFeedSuspended(job.Feed)) &&
                        (report.State==UpdateState.Unavailable || report.Diagnostic=="WriterBusy");
                    var earliest=DateTimeOffset.UtcNow.AddSeconds(policy.MinimumSeconds);
                    foreach(var pending in queue.Where(j=>j.Feed==job.Feed && j.Operation==UpdateOperation.Automatic))
                        if(pending.Due<earliest) pending.Due=earliest;
                    if(retry)
                    {
                        job.Due=DateTimeOffset.UtcNow.AddSeconds(Math.Max(policy.MinimumSeconds,1<<++job.Retries));
                        job.PendingAttempt=Guid.NewGuid();
                        job.Enqueued=DateTimeOffset.UtcNow;
                        Catalog.StoreAttempt(Waiting(job,UpdateState.Queued));
                        queue.Add(job);running=null;
                    }
                    else job.Done.TrySetResult(report);
                }
            }
            catch(SqliteException e) when(e.SqliteErrorCode==13)
            {
                retry=false;
                job.Done.TrySetException(new InvalidOperationException("AuditStorageFull",e));
            }
            catch(Exception e){retry=false;job.Done.TrySetException(e);}
            finally {lock(gate){if(!retry){running=null;job.Cancel.Dispose();}}}
        }
    }

    private async Task Schedule()
    {
        bool opening=true;
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            do
            {
                try {Refresh(opening);}
                catch(Exception ex) when(!stop.IsCancellationRequested){ScheduleDiagnostic=UpdateRunner.Reason(ex);}
                opening=false;
            } while(await timer.WaitForNextTickAsync(stop.Token));
        }
        catch(OperationCanceledException) when(stop.IsCancellationRequested){}
        catch(ObjectDisposedException) when(stop.IsCancellationRequested){}
    }
    internal bool SignalSourceChange(Guid feed,long revision)
    {
        lock(gate)
        {
            if(stop.IsCancellationRequested || !watchedRevisions.TryGetValue(feed,out var current) || current!=revision)
                return false;
            signals[feed]=new(revision,DateTimeOffset.UtcNow);
            return true;
        }
    }

    private void Refresh(bool opening)
    {
        var now=DateTimeOffset.UtcNow;
        var desired=new HashSet<(Guid Feed,string Path,long Revision)>();
        foreach(var feed in Catalog.Select(all:true))
        {
            if(stop.IsCancellationRequested) return;
            var policy=Catalog.GetUpdatePolicy(feed);
            // A restore suspension (SPB-07D.4.4.1) stops every automatic start: no watcher, interval or opening run.
            if(!policy.Automatic || Catalog.IsFeedSuspended(feed)) continue;
            var state=Catalog.Load(feed);
            if(!state.Definition.Enabled) continue;
            foreach(var src in state.Definition.Sources.Where(s=>!s.ApprovalRequired && s.Kind!=SourceKind.Http && !Paths.Network(s.Location)))
            {
                bool folder=src.Kind==SourceKind.Folder;
                if(!policy.Triggers.HasFlag(folder?UpdateTrigger.FolderChanged:UpdateTrigger.FileChanged)) continue;
                string dir=folder?src.Location:Path.GetDirectoryName(src.Location)!;
                string filter=folder?src.Pattern:Path.GetFileName(src.Location);
                var key=(feed,dir+"|"+filter,state.Revision);desired.Add(key);
                lock(gate)
                {
                    if(signals.TryGetValue(feed,out var pending) && pending.Revision!=state.Revision)
                        signals[feed]=new(state.Revision,DateTimeOffset.UtcNow);
                    watchedRevisions[feed]=state.Revision;
                }
                if(watchers.ContainsKey(key) || !Directory.Exists(dir)) continue;
                var watcher=new FileSystemWatcher(dir,filter);
                void Signal()=>SignalSourceChange(feed,state.Revision);
                watcher.Changed+=(_,_)=>Signal();watcher.Created+=(_,_)=>Signal();watcher.Renamed+=(_,_)=>Signal();
                watcher.Deleted+=(_,_)=>Signal();watcher.Error+=(_,_)=>Signal();
                watchers.Add(key,watcher);watcher.EnableRaisingEvents=true;
            }
            bool signal;
            lock(gate)
            {
                if(running?.Feed==feed || Find(feed,UpdateOperation.Automatic)!=null) continue;
                signal=signals.TryGetValue(feed,out var last) && last.Revision==state.Revision &&
                    now-last.At>=TimeSpan.FromSeconds(policy.MinimumSeconds);
            }
            var attempt=Catalog.UpdateHistory(feed,1).FirstOrDefault();
            if(attempt?.Ended is {} ended && now-ended<TimeSpan.FromSeconds(policy.MinimumSeconds)) continue;
            bool interval=policy.Triggers.HasFlag(UpdateTrigger.Interval) && (attempt==null || now-attempt.Started>=TimeSpan.FromMinutes(policy.IntervalMinutes));
            if(!signal && (!interval || attempt is {State:UpdateState.Review} && attempt.Revision==state.Revision) &&
                !(opening && policy.Triggers.HasFlag(UpdateTrigger.Open))) continue;
            try {Enqueue(new([feed]),UpdateOperation.Automatic);}
            catch(InvalidOperationException ex) when(ex.Message=="QueueFull"){ScheduleDiagnostic="QueueFull";}
        }
        foreach(var key in watchers.Keys.Except(desired).ToArray()){watchers[key].Dispose();watchers.Remove(key);}
        var revisions=desired.Select(k=>(k.Feed,k.Revision)).ToHashSet();
        lock(gate)
        {
            foreach(var (feed,revision) in watchedRevisions.ToArray())
                if(!revisions.Contains((feed,revision))) watchedRevisions.Remove(feed);
            foreach(var (feed,signal) in signals.ToArray())
                if(!revisions.Contains((feed,signal.Revision))) signals.Remove(feed);
        }
    }
    public Task StopAsync()
    {
        lock(gate)
        {
            if(closing!=null) return closing;
            stop.Cancel();running?.Cancel.Cancel();
            foreach(var job in queue) CancelWaiting(job);
            queue.Clear();Wake();
            return closing=Close();
        }
    }
    private async Task Close()
    {
        try {await Task.WhenAll(consumer,clock).ConfigureAwait(false);}
        finally
        {
            foreach(var watcher in watchers.Values) watcher.Dispose();
            dbHandle.Dispose();coordinator.Dispose();pulse.Dispose();
        }
    }
    public ValueTask DisposeAsync()=>new(StopAsync());
}
