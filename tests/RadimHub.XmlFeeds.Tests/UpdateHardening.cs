using System.Diagnostics;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class UpdateHardening
{
    private static readonly TimeSpan TestLimit=TimeSpan.FromSeconds(60);

    internal static async Task Run(string dir,WorkerClient worker)
    {
        await Disk(dir,worker);
        await Signals(dir,worker);
        await Maintenance(dir,worker);
    }

    private static async Task Disk(string dir,WorkerClient worker)
    {
        int conditional=0, changed=0;
        bool changedAtServer=false;
        await using var server=new LocalServer(request=>{
            if(!Volatile.Read(ref changedAtServer) && request.Headers.ContainsKey("If-None-Match"))
            {
                Interlocked.Increment(ref conditional);
                return new(304,"");
            }
            if(Volatile.Read(ref changedAtServer))
            {
                Interlocked.Increment(ref changed);
                return new(200,"<feed><r>changed</r></feed>","ETag: \"two\"\r\n");
            }
            return new(200,"<feed><r>initial</r></feed>","ETag: \"one\"\r\n");
        });
        await using var scheduler=await UpdateScheduler.OpenAsync(Path.Combine(dir,"disk"),worker);
        var catalog=scheduler.Catalog;
        var feed=new Feed(Guid.NewGuid(),"disk",[new(Guid.NewGuid(),SourceKind.Http,server.Origin+"/feed",PublicHttp:true,TrustNetwork:true)],[]);
        catalog.SaveFeed(feed);
        var policy=new UpdatePolicy(new(IndexMode.Full),Retries:0);
        catalog.SaveUpdatePolicy(feed.Id,policy);
        Task<UpdateAttempt> Run(UpdateOperation op)=>scheduler.Enqueue(new([feed.Id]),op).Single().Completion.WaitAsync(TestLimit);
        var first=await Run(UpdateOperation.IfChanged);
        That(first is {State:UpdateState.Current,Candidate:not null},"initial index");
        catalog.SaveUpdatePolicy(feed.Id,policy with {WorkspaceBytes=65536});
        var stages=new List<string>();
        scheduler.Progress+=p=>stages.Add(p.Stage);
        foreach(var op in new[]{UpdateOperation.Check,UpdateOperation.IfChanged})
        {
            stages.Clear();
            var same=await Run(op);
            That(same is {State:UpdateState.Unchanged,Strategy:UpdateStrategy.Skip,CheckedAt:not null} &&
                same.Acquisition!=first.Acquisition && same.ResultGeneration==first.Candidate && same.WireBytes==0 &&
                stages.Contains("SourceCheck") && !stages.Contains("Acquisition") && !stages.Contains("Index"),"304 bypasses staging");
        }
        var previous=catalog.Load(feed.Id).LastSuccess;
        Volatile.Write(ref changedAtServer,true);
        var refused=await Run(UpdateOperation.IfChanged);
        That(conditional==2 && changed==1 && refused is {State:UpdateState.Failed,Diagnostic:"TransferDiskBudget",CheckedAt:null,Candidate:null} &&
            catalog.Load(feed.Id).LastSuccess==previous && catalog.ActiveGeneration(feed.Id)==first.Candidate &&
            catalog.Use(s=>Equals(s.One("SELECT count(*) FROM WorkFiles"),0L),false),"200 respects same quota");
        var reindex=await Run(UpdateOperation.Reindex);
        That(changed==1 && reindex.State==UpdateState.Failed && reindex.Diagnostic=="IndexDiskBudget","snapshot reindex has independent quota");
        Console.WriteLine("PASS conditional 304 with no staging or indexing space, 200 refused, reindex uses its own budget");
    }

    private static async Task Signals(string dir,WorkerClient worker)
    {
        string file=Path.Combine(dir,"signals.xml");
        File.WriteAllText(file,"<feed><r>first</r></feed>");
        await using var scheduler=await UpdateScheduler.OpenAsync(Path.Combine(dir,"signals"),worker);
        var catalog=scheduler.Catalog;
        var source=new Source(Guid.NewGuid(),SourceKind.File,file);
        var feed=new Feed(Guid.NewGuid(),"signals",[source],[]);
        catalog.SaveFeed(feed);
        var policy=new UpdatePolicy(new(IndexMode.Full),UpdateTrigger.FileChanged,true,MinimumSeconds:1,Retries:0);
        catalog.SaveUpdatePolicy(feed.Id,policy);
        var group=new FeedGroup(Guid.NewGuid(),"queue");
        catalog.SaveGroup(group);
        for(int i=0;i<257;i++) catalog.SaveFeed(new(Guid.NewGuid(),$"queued {i}",
            [source with {Id=Guid.NewGuid()}],[group.Id],Enabled:false));
        long revision=catalog.Load(feed.Id).Revision;
        var started=new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release=new ManualResetEventSlim();
        scheduler.Progress+=p=>{
            if(p.Feed==feed.Id && p.Stage=="Index" && started.TrySetResult(p.Attempt))
                release.Wait(TestLimit);
        };
        try
        {
            await Until(()=>scheduler.SignalSourceChange(feed.Id,revision));
            Guid attempt=await started.Task.WaitAsync(TestLimit);
            var same=scheduler.Enqueue(new([feed.Id,feed.Id]),UpdateOperation.Automatic).Single();
            That(same.Id==attempt,"automatic dedup during active attempt");

            File.WriteAllText(file,"<feed><r>last</r></feed>");
            for(int n=0;n<4;n++) That(scheduler.SignalSourceChange(feed.Id,revision),"relevant repeated signal");
            // Let at least one scheduler pass see the new, debounced signal while the old snapshot is in indexing.
            await Task.Delay(TimeSpan.FromSeconds(7));
            var next=scheduler.Enqueue(new([feed.Id]),UpdateOperation.Check).Single();
            That(next.Id!=same.Id && scheduler.Enqueue(new([feed.Id]),UpdateOperation.Check).Single().Id==next.Id,
                "manual request has its own deduplicated slot");
            try
            {
                scheduler.Enqueue(new(Groups:[group.Id]),UpdateOperation.Check);
                throw new Exception("Queue accepted an oversized request");
            }
            catch(InvalidOperationException e) when(e.Message=="QueueFull") {}
            That(scheduler.Queue().Length==2,"bounded queue without partial insertion");
            release.Set();
            That((await same.Completion.WaitAsync(TestLimit)).State==UpdateState.Current,"first activation");
            That((await next.Completion.WaitAsync(TestLimit)).State==UpdateState.PendingIndex,"manual check does not activate");
            await Until(()=>catalog.UpdateHistory(feed.Id).Count(a=>a.Operation==UpdateOperation.Automatic && a.State==UpdateState.Current)==2);
            using(var search=catalog.OpenSearch(new([feed.Id])))
                That(search.Query("last").Next().Count==1 && search.Query("first").Next().Count==0,"pending signal picks latest source");
            catalog.SaveUpdatePolicy(feed.Id,policy with {Automatic=false});
            await Until(()=>!scheduler.SignalSourceChange(feed.Id,revision));
            That(!scheduler.Queue().Any(j=>j.Feed==feed.Id),"old watcher revision retired");
        }
        finally {release.Set();await scheduler.StopAsync();}
        Console.WriteLine("PASS a newer signal during indexing survives coalescing, manual check and queue cap; newest source activated");
    }

    private static async Task Maintenance(string dir,WorkerClient worker)
    {
        string file=Path.Combine(dir,"maintenance.xml");
        await using var scheduler=await UpdateScheduler.OpenAsync(Path.Combine(dir,"maintenance"),worker);
        var catalog=scheduler.Catalog;
        var feed=new Feed(Guid.NewGuid(),"maintenance",[new(Guid.NewGuid(),SourceKind.File,file)],[]);
        catalog.SaveFeed(feed);
        catalog.SaveUpdatePolicy(feed.Id,new(new(IndexMode.Selective,IndexBench.RowPath,[
            IndexBench.RowPath+"/Element:0:1:v"],Trigram:true),Retention:new(1),Retries:0));
        void Write(string marker)=>File.WriteAllText(file,"<feed><r><v>"+marker+"</v></r>"+
            string.Concat(Enumerable.Range(1,540).Select(i=>$"<r><v>shared-{i:D4}</v></r>"))+"</feed>");
        Task<UpdateAttempt> Start()=>scheduler.Enqueue(new([feed.Id]),UpdateOperation.IfChanged).Single().Completion.WaitAsync(TestLimit);
        Write("initial");
        var first=await Start();
        using var pinned=catalog.OpenSearch(new([feed.Id]));
        Write("intermediate");
        var second=await Start();
        That(first.State==UpdateState.Current && second.State==UpdateState.Current,"baseline candidates");
        Guid previous=second.Candidate!.Value;
        long original=catalog.GenerationHistory(feed.Id).Single(g=>g.Identity.GenerationId==previous).Records;
        var batch=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release=new ManualResetEventSlim();
        scheduler.Progress+=p=>{
            if(p.Stage=="MaintenanceBatch" && batch.TrySetResult())
                release.Wait(TestLimit);
        };
        Task<UpdateAttempt> update;
        try
        {
            Write("latest");
            update=Start();
            await batch.Task.WaitAsync(TestLimit);
            long remaining=catalog.Use(s=>(long)s.One("""
                SELECT count(*) FROM Records r JOIN FeedGenerations f ON f.g=r.g WHERE f.id=$p0 AND f.state='Deleting'
                """,previous.ToString())!,false);
            That(remaining==original-256 && catalog.ActiveGeneration(feed.Id)!=previous,"activation and first deletion batch committed");
            var stopping=scheduler.StopAsync();
            That(!stopping.IsCompleted,"StopAsync joins blocked maintenance");
            release.Set();
            await stopping.WaitAsync(TestLimit);
        }
        finally {release.Set();await scheduler.StopAsync();}
        var result=await update;
        That(result is {State:UpdateState.Current,Cleanup:"CanceledOrDeadline"} && result.Candidate==catalog.ActiveGeneration(feed.Id) &&
            catalog.GenerationHistory(feed.Id).Single(g=>g.Identity.GenerationId==previous).State=="Deleting",
            "canceled cleanup preserves successful activation");
        catalog.RecoverIndex();
        catalog.RecoverIndex();
        That(catalog.GenerationHistory(feed.Id).Single(g=>g.Identity.GenerationId==previous).State=="Deleted" &&
            pinned.Query("initial").Next().Count==1,"recovery preserves pinned generation");
        using var active=catalog.OpenSearch(new([feed.Id]),requireTrigram:true);
        That(active.Query("latest").Next().Count==1 && active.Query("shared-0270").Next().Count==1 &&
            active.Query("0270",new(MatchMode.Substring,false)).Next().Count==1 &&
            pinned.Query("shared-0270").Next().Count==1,"recovered shared data and FTS");
        Console.WriteLine("PASS StopAsync after first committed maintenance batch, Current with separate cancellation, idempotent deletion recovery");
    }

    private static async Task Until(Func<bool> satisfied)
    {
        var elapsed=Stopwatch.StartNew();
        while(!satisfied())
        {
            if(elapsed.Elapsed>=TestLimit) throw new TimeoutException("UpdateHardening");
            await Task.Delay(100);
        }
    }
}
