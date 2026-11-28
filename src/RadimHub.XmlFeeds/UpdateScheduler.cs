using System.Diagnostics;

namespace RadimHub.XmlFeeds;

public sealed record UpdateTicket(Guid Id,Guid Feed,UpdateOperation Operation,Task<UpdateAttempt> Completion);
public sealed record UpdateQueueItem(Guid Ticket,Guid Feed,UpdateOperation Operation,UpdateState State,DateTimeOffset Eligible);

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
        internal Guid PendingAttempt;
        internal DateTimeOffset Enqueued;
    }
    private readonly object gate=new();
    private readonly List<Job> queue=[];
    private readonly Dictionary<(Guid,string),FileSystemWatcher> watchers=[];
    private readonly Dictionary<Guid,DateTimeOffset> signals=[];
    private readonly SemaphoreSlim pulse=new(0,1);
    private readonly CancellationTokenSource stop=new();
    private readonly FileStream coordinator,dbHandle;
    private readonly WorkerClient worker;
    private readonly Task consumer,clock;
    private Job? running;
    private bool verifyAgain;
    private Task? closing;
    public FeedCatalog Catalog {get;}
    public event Action<UpdateProgress>? Progress;
    public string? ScheduleDiagnostic {get;private set;}

    private UpdateScheduler(FeedCatalog catalog,WorkerClient worker,FileStream coordinator,FileStream dbHandle)
    {
        Catalog=catalog;this.worker=worker;this.coordinator=coordinator;this.dbHandle=dbHandle;
        consumer=Task.Run(Consume);
        clock=Task.Run(Schedule);
    }
    public static Task<UpdateScheduler> OpenAsync(string root,WorkerClient worker,CancellationToken cancellation=default)=>Task.Run(async ()=>{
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
            var catalog=new FeedCatalog(root);
            var acquirer=new FeedAcquirer(catalog,worker);
            await acquirer.RecoverAsync(cancellation);
            catalog.RecoverIndex(cancellation);
            catalog.RecoverUpdates();
            foreach(var feed in catalog.Select(all:true))
                await catalog.MaintainAsync(feed,catalog.GetUpdatePolicy(feed).Retention??new(),acquirer,cancellation);
            cancellation.ThrowIfCancellationRequested();
            return new UpdateScheduler(catalog,worker,lease,db);
        }
        catch {db?.Dispose();lease.Dispose();throw;}
    },cancellation);
    private void Wake() {if(pulse.CurrentCount==0) {try {pulse.Release();}catch(SemaphoreFullException){}}}
    public IReadOnlyList<UpdateTicket> Enqueue(FeedScope scope,UpdateOperation operation)
    {
        if(!Enum.IsDefined(operation)) throw new ArgumentOutOfRangeException(nameof(operation));
        var feeds=Catalog.Select(scope.Feeds,scope.Groups,scope.All);
        lock(gate)
        {
            ObjectDisposedException.ThrowIf(stop.IsCancellationRequested,this);
            if(feeds.Count(f=>Find(f,operation)==null)+queue.Count>256) throw new InvalidOperationException("QueueFull");
            var result=new List<UpdateTicket>();
            foreach(var feed in feeds)
            {
                var job=Find(feed,operation);
                if(job==null)
                {
                    job=new(feed,operation);
                    job.PendingAttempt=job.Ticket;
                    job.Enqueued=DateTimeOffset.UtcNow;
                    Catalog.StoreAttempt(Waiting(job,UpdateState.Queued));
                    queue.Add(job);
                }
                result.Add(new(job.Ticket,feed,operation,job.Done.Task));
            }
            Wake();
            return result;
        }
    }
    private Job? Find(Guid feed,UpdateOperation op)=>running?.Feed==feed && running.Operation==op?running:
        queue.FirstOrDefault(j=>j.Feed==feed && j.Operation==op);
    public UpdateQueueItem[] Queue()
    {
        lock(gate) return queue.Select(j=>new UpdateQueueItem(j.Ticket,j.Feed,j.Operation,UpdateState.Queued,j.Due))
            .Concat(running==null?[]:[new(running.Ticket,running.Feed,running.Operation,UpdateState.Running,running.Due)]).ToArray();
    }
    public bool Cancel(Guid ticket)
    {
        lock(gate)
        {
            if(running?.Ticket==ticket){running.Cancel.Cancel();return true;}
            var job=queue.Find(j=>j.Ticket==ticket);
            if(job==null) return false;
            queue.Remove(job);CancelWaiting(job);return true;
        }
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
            lock(gate)
            {
                job=queue.Where(j=>j.Due<=DateTimeOffset.UtcNow).OrderBy(j=>j.Operation==UpdateOperation.Automatic).FirstOrDefault();
                if(job!=null){queue.Remove(job);running=job;}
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
                if(verifyAgain) { _=new FeedCatalog(Catalog.Root);verifyAgain=false; }
                var report=await runner.Run(job.PendingAttempt,job.Ticket,job.Feed,job.Operation,p=>{
                    try {Progress?.Invoke(p);}catch(Exception){ScheduleDiagnostic="ProgressObserver";}
                },job.Cancel.Token);
                verifyAgain=report.Diagnostic is "Sqlite11" or "Sqlite26" or "IndexIntegrity";
                var policy=Catalog.GetUpdatePolicy(job.Feed);
                lock(gate)
                {
                    retry=!job.Cancel.IsCancellationRequested && !stop.IsCancellationRequested && job.Retries<policy.Retries &&
                        (report.State==UpdateState.Unavailable || report.Diagnostic=="WriterBusy");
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
    }
    private void Refresh(bool opening)
    {
        var now=DateTimeOffset.UtcNow;
        var desired=new HashSet<(Guid,string)>();
        foreach(var feed in Catalog.Select(all:true))
        {
            if(stop.IsCancellationRequested) return;
            var policy=Catalog.GetUpdatePolicy(feed);
            if(!policy.Automatic) continue;
            var state=Catalog.Load(feed);
            if(!state.Definition.Enabled) continue;
            foreach(var src in state.Definition.Sources.Where(s=>!s.ApprovalRequired && s.Kind!=SourceKind.Http && !Paths.Network(s.Location)))
            {
                bool folder=src.Kind==SourceKind.Folder;
                if(!policy.Triggers.HasFlag(folder?UpdateTrigger.FolderChanged:UpdateTrigger.FileChanged)) continue;
                string dir=folder?src.Location:Path.GetDirectoryName(src.Location)!;
                string filter=folder?src.Pattern:Path.GetFileName(src.Location);
                var key=(feed,dir+"|"+filter);desired.Add(key);
                if(watchers.ContainsKey(key) || !Directory.Exists(dir)) continue;
                var watcher=new FileSystemWatcher(dir,filter);
                void Signal(){lock(gate){if(!stop.IsCancellationRequested) signals[feed]=DateTimeOffset.UtcNow;}}
                watcher.Changed+=(_,_)=>Signal();watcher.Created+=(_,_)=>Signal();watcher.Renamed+=(_,_)=>Signal();
                watcher.Deleted+=(_,_)=>Signal();watcher.Error+=(_,_)=>Signal();
                watchers.Add(key,watcher);watcher.EnableRaisingEvents=true;
            }
            bool signal;
            lock(gate){signal=signals.TryGetValue(feed,out var last) && now-last>=TimeSpan.FromSeconds(policy.MinimumSeconds);}
            var attempt=Catalog.UpdateHistory(feed,1).FirstOrDefault();
            if(attempt?.Ended is {} ended && now-ended<TimeSpan.FromSeconds(policy.MinimumSeconds)) continue;
            bool interval=policy.Triggers.HasFlag(UpdateTrigger.Interval) && (attempt==null || now-attempt.Started>=TimeSpan.FromMinutes(policy.IntervalMinutes));
            if(!signal && (!interval || attempt is {State:UpdateState.Review} && attempt.Revision==state.Revision) &&
                !(opening && policy.Triggers.HasFlag(UpdateTrigger.Open))) continue;
            Enqueue(new([feed]),UpdateOperation.Automatic);
            lock(gate) signals.Remove(feed);
        }
        foreach(var key in watchers.Keys.Except(desired).ToArray()){watchers[key].Dispose();watchers.Remove(key);}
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
