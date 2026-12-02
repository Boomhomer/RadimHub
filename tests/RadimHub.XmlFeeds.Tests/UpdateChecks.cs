using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;
using static IndexBench;

internal static class UpdateChecks
{
    internal static async Task Run(string dir,WorkerClient worker)
    {
        string root=Path.Combine(dir,"catalog"),file=Path.Combine(dir,"source.xml");
        await using var engine=await UpdateScheduler.OpenAsync(root,worker);
        var catalog=engine.Catalog;
        var group=new FeedGroup(Guid.NewGuid(),"suppliers");
        catalog.SaveGroup(group);
        var feed=new Feed(Guid.NewGuid(),"prices",[new(Guid.NewGuid(),SourceKind.File,file)],[group.Id]);
        catalog.SaveFeed(feed);
        const string old="<feed><r k='a'><v>red apple</v><v>red apple</v><price>2</price></r><r k='b'><v>blue</v><price>3</price></r><r k='x'><v>dup</v></r><r k='x'><v>dup</v></r><r><v>none</v></r><r k='old'><v>old</v></r></feed>";
        const string next="<feed><r k='b'><v>blue</v><price>4</price></r><r k='a'><v>red apple</v><v>red apple</v><price>2</price></r><r k='x'><v>dup</v></r><r><v>none</v></r><r k='x'><v>dup</v></r><r k='new'><v>new</v></r></feed>";
        File.WriteAllText(file,old);
        var acquirer=new FeedAcquirer(catalog,worker);
        await acquirer.AcquireAsync(feed.Id);
        var profile=await new FeedMapping(catalog,worker).ProfileAsync(feed.Id);
        var key=new MappingField(Guid.NewGuid(),"key","@k","sku");
        var title=new MappingField(Guid.NewGuid(),"name","v","name",Required:true);
        var price=new MappingField(Guid.NewGuid(),"price","price","price");
        var revision=catalog.Confirm(catalog.CreateDraft(feed.Id,new(RowPath,new(),[key,title,price])).RevisionId,profile.Id,RowPath);
        var policy=new UpdatePolicy(new(IndexMode.Semantic,RevisionId:revision.RevisionId,Trigram:true,KeyFields:[key.FieldId]),Retries:0,
            Retention:new(1,30));
        catalog.SaveUpdatePolicy(feed.Id,policy);
        Task<UpdateAttempt> Run(UpdateOperation op)=>engine.Enqueue(new([feed.Id],[group.Id]),op).Single().Completion;
        var full=await Run(UpdateOperation.IfChanged);
        That(full is {State:UpdateState.Current,Strategy:UpdateStrategy.Full},"initial full "+full.Diagnostic);
        using var pinned=catalog.OpenSearch(new([feed.Id]));
        var again=await Run(UpdateOperation.IfChanged);
        That(again.State==UpdateState.Unchanged && again.Strategy==UpdateStrategy.Skip && again.Previous==full.Candidate &&
            again.Acquisition!=full.Acquisition && catalog.Changes(feed.Id).Count==0,"same SHA new acquisition");
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var skipped=await Run(UpdateOperation.IfChanged);
        Console.WriteLine($"SKIP totalMs={watch.Elapsed.TotalMilliseconds:F3} acquireMs={skipped.AcquireMs:F3} written=0 ipc=0");
        File.WriteAllText(file,next);
        var changed=await Run(UpdateOperation.IfChanged);
        That(changed.State==UpdateState.Current && changed.Strategy==UpdateStrategy.Incremental &&
            changed.Changes is {Unchanged:4,Modified:1,Added:1,Removed:1} && changed.Changes.Moved>=1,"delta counts "+FeedCatalog.Pack(changed));
        That(pinned.Query("3").Next().Count==1 && catalog.ActiveGeneration(feed.Id)==changed.Candidate,"previous pin");
        using var candidate=catalog.OpenSearch(new([feed.Id]),requireTrigram:true);
        string[] Snapshot(IndexSearch search)
        {
            var hits=new List<string>();
            foreach(var q in new[]{("red apple",new SearchOptions()),("red",new SearchOptions(MatchMode.Words,false)),("app",new SearchOptions(MatchMode.Substring,false)),
                ("dup",new SearchOptions()),("4",new SearchOptions()),("new",new SearchOptions())})
            {
                var cursor=search.Query(q.Item1,q.Item2);
                while(!cursor.IsComplete)
                foreach(var h in cursor.Next())
                {
                    var d=search.OpenDetail(h.Identity,h.Ordinal);
                    hits.Add(FeedCatalog.Pack(new{h.Ordinal,h.Occurrence,h.Path,h.Value,d.Events}));
                }
            }
            hits.Sort(StringComparer.Ordinal);
            hits.Add(FeedCatalog.Pack(search.Bulk(["red apple","dup","x","missing"]).Items));
            return hits.ToArray();
        }
        var expected=Snapshot(candidate);
        var complete=await Run(UpdateOperation.Full);
        using(var force=catalog.OpenSearch(new([feed.Id]),requireTrigram:true))
        {
            That(complete.State==UpdateState.Current && complete.Strategy==UpdateStrategy.Full && Snapshot(force).SequenceEqual(expected),"full semantics");
            var truncated=force.Query("dup",new(Maximum:1));
            That(truncated.Next().Count==1 && truncated.End==SearchEnd.Maximum,"cursor maximum");
            var exact=force.Query("4",new(Maximum:1));
            That(exact.Next().Count==1 && exact.End==SearchEnd.Exhausted,"cursor exhausted");
        }
        long physical=catalog.Use(s=>(long)s.One("SELECT count(*) FROM IndexedValues")!,false);
        That(physical<full.Changes!.WrittenValues+complete.Changes!.WrittenValues*2,"shared physical values");
        pinned.Dispose();candidate.Dispose();
        That((await Run(UpdateOperation.IfChanged)).Strategy==UpdateStrategy.Skip,"skip maintains retention after pin release");
        That(catalog.GenerationHistory(feed.Id).Any(x=>x.State=="Deleted") && File.Exists(file) && catalog.History(feed.Id).Count>=2,"retention preserves audit");
        That(!File.Exists(Path.Combine(root,"snapshots",full.Hash+".xml")),"old artifact retired");
        catalog.SaveUpdatePolicy(feed.Id,policy with {Definition=policy.Definition with {Fields=[key.FieldId,title.FieldId]}});
        var different=await Run(UpdateOperation.IfChanged);
        That(different.Strategy==UpdateStrategy.Full && different.State==UpdateState.Current,"definition changed");
        using(var subset=catalog.OpenSearch(new([feed.Id]))) That(!subset.Bulk(["absent"]).Complete,"unfiltered partial coverage");
        File.WriteAllText(file,"<feed><r k='a'><price>1</price></r></feed>");
        catalog.Use(s=>{s.Exec("CREATE TRIGGER refuse_cleanup BEFORE UPDATE OF state ON FeedGenerations WHEN new.state='Failed' BEGIN SELECT RAISE(ABORT,'cleanup fixture'); END");return true;});
        var bad=await Run(UpdateOperation.IfChanged);
        That(bad.Diagnostic=="IncompatibleMapping" && bad.Cleanup!=null,"primary and secondary failures");
        catalog.Use(s=>{s.Exec("DROP TRIGGER refuse_cleanup");return true;});
        catalog.RecoverIndex();
        That(bad is {State:UpdateState.Review,Profile:not null,Compatible:false} &&
            catalog.ActiveGeneration(feed.Id)==different.Candidate,"incompatible staging retains the previous index and records the reviewed structure");
        Console.WriteLine("PASS reuse, membership multiplicity, stable and absent keys, full equivalence, pin, retention, maximum, incomplete mapping");

        File.WriteAllText(file,next);
        await acquirer.AcquireAsync(feed.Id);
        var newer=catalog.Confirm(catalog.Edit(revision.RevisionId,revision.Plan).RevisionId,profile.Id,RowPath);
        catalog.SaveUpdatePolicy(feed.Id,policy with {Definition=policy.Definition with {RevisionId=newer.RevisionId,KeyFields=[key.FieldId,title.FieldId]}});
        different=await Run(UpdateOperation.IfChanged);
        That(different is {State:UpdateState.Current,Strategy:UpdateStrategy.Full} && different.Mapping==newer.RevisionId,"changed revision/composite key");
        using var entered=new ManualResetEventSlim();
        using var release=new ManualResetEventSlim();
        void Hold(UpdateProgress p){if(p.Stage=="Index"){entered.Set();release.Wait(TimeSpan.FromSeconds(30));}}
        engine.Progress+=Hold;
        var active=engine.Enqueue(new([feed.Id]),UpdateOperation.Full).Single();
        That(await Task.Run(()=>entered.Wait(TimeSpan.FromSeconds(30))),"running");
        var duplicate=engine.Enqueue(new([feed.Id],[group.Id]),UpdateOperation.Full).Single();
        That(duplicate.Id==active.Id,"dedup");
        var waiting=engine.Enqueue(new([feed.Id]),UpdateOperation.Check).Single();
        That(engine.Cancel(waiting.Id) && (await waiting.Completion).State==UpdateState.Canceled,"queued cancellation");
        catalog.SaveFeed(feed with {Name="changed configuration"});
        release.Set();
        That((await active.Completion).State==UpdateState.Stale && catalog.ActiveGeneration(feed.Id)==different.Candidate,"activation conflict");
        engine.Progress-=Hold;
        int count=0;
        await using var http=new LocalServer(req=>{
            if(req.Headers.ContainsKey("If-None-Match")){Interlocked.Increment(ref count);return new(304,"");}
            return new(200,"<http/>","ETag: \"one\"\r\n");
        });
        var net=new Feed(Guid.NewGuid(),"http",[new(Guid.NewGuid(),SourceKind.Http,http.Origin+"/xml",TrustNetwork:true,PublicHttp:true)],[]);
        catalog.SaveFeed(net);
        Task<UpdateAttempt> Http(UpdateOperation op)=>engine.Enqueue(new([net.Id]),op).Single().Completion;
        var first=await Http(UpdateOperation.IfChanged);
        var second=await Http(UpdateOperation.IfChanged);
        That(count==1 && second is {Strategy:UpdateStrategy.Skip,State:UpdateState.Unchanged} && first.Candidate==second.ResultGeneration,"304");
        await Http(UpdateOperation.Fetch);
        That(count==1 && !catalog.Load(net.Id).LastSuccess!.NotModified,"unconditional acquisition");
        var restored=new FeedCatalog(Path.Combine(dir,"restore"));
        restored.Import(catalog.Export(true),true);
        That(restored.GetUpdatePolicy(feed.Id).Definition.Trigram && restored.Load(net.Id).Definition.Sources[0].ApprovalRequired,"v4 backup and approval");
        Console.WriteLine("PASS HTTP 304, forced transfer, CAS, queue deduplication/cancel, v4 policy roundtrip");
        var reviewRevision=catalog.Confirm(catalog.Edit(newer.RevisionId,newer.Plan with {
            Namespaces=new(){{"unused","urn:qualification:unused"}}}).RevisionId,profile.Id,RowPath);
        var previous=catalog.ActiveGeneration(feed.Id);
        catalog.SaveUpdatePolicy(feed.Id,policy with {Definition=policy.Definition with {RevisionId=reviewRevision.RevisionId}});
        var review=await Run(UpdateOperation.IfChanged);
        That(review is {State:UpdateState.Review,Difference:Severity.Review,Compatible:true,Candidate:not null} &&
            catalog.ActiveGeneration(feed.Id)==previous,"review holds private candidate");
        var held=catalog.ObserveGeneration(review.Candidate!.Value);
        await Fails<InvalidOperationException>(()=>Task.Run(()=>catalog.ActivateGeneration(held.Identity,previous)));
        var accepted=await catalog.AcceptReviewAsync(review.Id,worker);
        That(accepted.State==UpdateState.Current && catalog.ActiveGeneration(feed.Id)==review.Candidate,"explicit review activation");
        different=accepted;
        Console.WriteLine("PASS review gates activation, explicit acceptance and audit");
        entered.Reset();release.Reset();engine.Progress+=Hold;
        var end=engine.Enqueue(new([feed.Id]),UpdateOperation.Full).Single();
        That(await Task.Run(()=>entered.Wait(TimeSpan.FromSeconds(30))),"running stop");
        var stop=engine.StopAsync();
        release.Set();
        await stop;
        That((await end.Completion).State==UpdateState.Canceled,"shutdown joins running work");
        await using var restarted=await UpdateScheduler.OpenAsync(root,worker);
        That(restarted.Catalog.ActiveGeneration(feed.Id)==different.Candidate,"reopened root");
        Console.WriteLine("PASS joined shutdown, interrupted work retains active generation");
    }
}
