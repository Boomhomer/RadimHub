using System.Diagnostics;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class UpdateRecovery
{
    internal static async Task Run(string dir,WorkerClient worker,string workerPath)
    {
        var catalog=new FeedCatalog(Path.Combine(dir,"c"));
        string file=Path.Combine(dir,"fixture.xml");
        var feed=new Feed(Guid.NewGuid(),"recovery",[new(Guid.NewGuid(),SourceKind.File,file)],[]);
        catalog.SaveFeed(feed);
        var acquirer=new FeedAcquirer(catalog,worker);
        File.WriteAllText(file,"<feed>"+string.Concat(Enumerable.Range(0,4000).Select(i=>$"<r>{i}</r>"))+"</feed>");
        await acquirer.AcquireAsync(feed.Id);
        var def=new IndexDefinition(IndexMode.Full,IndexBench.RowPath);
        var active=await new FeedIndex(catalog,worker).BuildAsync(feed.Id,def);
        catalog.ActivateGeneration(active.Identity,null);
        var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};
        foreach(string arg in new[]{"update-crash",workerPath,catalog.Root,feed.Id.ToString()}) start.ArgumentList.Add(arg);
        using(var child=Process.Start(start)!)
        {
            var time=Stopwatch.StartNew();
            try
            {
                while(!catalog.Use(s=>s.One("SELECT 1 FROM Records r JOIN FeedGenerations f ON f.g=r.g WHERE f.state='Building' AND r.priorOrdinal IS NOT NULL LIMIT 1")!=null,false))
                {
                    if(child.HasExited || time.Elapsed>TimeSpan.FromMinutes(2)) throw new InvalidOperationException("Missing incremental staging");
                    await Task.Delay(20);
                }
                child.Kill(entireProcessTree:true);await child.WaitForExitAsync();
            }
            finally {if(!child.HasExited){child.Kill(entireProcessTree:true);await child.WaitForExitAsync();}}
        }
        catalog.RecoverIndex();catalog.RecoverIndex();
        using(var session=catalog.OpenSearch(new([feed.Id])))
            That(session.Query("312").Next().Single().Identity==active.Identity,"crash preserves shared row");
        catalog.Use(s=>{
            using var command=s.Command("EXPLAIN QUERY PLAN "+FeedIndex.FindBodySql,1,2,new string('A',64));
            using var rows=command.ExecuteReader();
            var plan=new List<string>();
            while(rows.Read()) plan.Add(rows.GetString(3));
            That(plan.Any(x=>x.Contains("MembersByHash") && x.Contains("contentHash=?")),"incremental hash seek");
            return true;
        },false);
        Console.WriteLine("PASS process killed after durable shared membership, idempotent recovery, indexed content hash lookup");

        // This fixture has a single full physical generation. Reconstruct the original v5 tables exactly.
        catalog.Use(s=>{
            s.Exec(MappingChecks.DropSemanticTables);
            s.Exec(MappingChecks.DropProductParameterColumns+"ALTER TABLE IndexedValues DROP COLUMN unit");
            s.Exec("""
                DROP TABLE Records; DROP TABLE GenerationOrigins; DROP TABLE UnusedBodies; DROP TABLE GenerationCosts;
                ALTER TABLE FeedGenerations DROP COLUMN updateAttempt;
                DROP TABLE UpdateAttempts; DROP TABLE UpdatePolicies; DROP TABLE SnapshotFiles;
                ALTER TABLE IndexBodies RENAME TO Records; UPDATE FeedGenerations SET algorithm=1;
                PRAGMA user_version=5; CREATE TABLE GenerationOrigins(conflict);
                """);return true;
        });
        await Fails<Microsoft.Data.Sqlite.SqliteException>(()=>Task.Run(()=>new FeedCatalog(catalog.Root)));
        That(catalog.Use(s=>Equals(s.One("PRAGMA user_version"),5L) && s.One("SELECT 1 FROM sqlite_master WHERE name='IndexBodies'")==null,false),"rollback 5");
        catalog.Use(s=>{s.Exec("DROP TABLE GenerationOrigins");return true;});
        var migrated=new FeedCatalog(catalog.Root);
        using(var search=migrated.OpenSearch(new([feed.Id])))
            That(search.Query("312").Next().Single().Identity==active.Identity,"legacy search");
        That(migrated.Use(s=>Equals(s.One("SELECT count(contentHash) FROM Records"),0L),false),"no invented hashes");
        Console.WriteLine("PASS schema 5 to 6 with old active index, rollback, no synthetic fingerprint");
        string evidence=Path.Combine(dir,"long.xml");
        var longFeed=new Feed(Guid.NewGuid(),"long",[new(Guid.NewGuid(),SourceKind.File,evidence)],[]);
        migrated.SaveFeed(longFeed);
        string longValue=new('x',13000);
        var filter=new IndexDefinition(IndexMode.Selective,IndexBench.RowPath,[IndexBench.CodePath]);
        var ix=new FeedIndex(migrated,worker);
        File.WriteAllText(evidence,$"<feed><r code='001'><p>{longValue}1</p></r></feed>");
        await acquirer.AcquireAsync(longFeed.Id);
        var longBase=await ix.BuildAsync(longFeed.Id,filter);
        migrated.ActivateGeneration(longBase.Identity,null);
        File.WriteAllText(evidence,$"<feed><r code='001'><p>{longValue}2</p></r></feed>");
        await acquirer.AcquireAsync(longFeed.Id);
        var tail=await ix.BuildAsync(longFeed.Id,filter,reuseGeneration:longBase.Identity.GenerationId);
        That(tail.Changes.WrittenValues==1,"changed unindexed tail after clipped detail");
        var baseline=await ix.BuildAsync(longFeed.Id,filter);
        migrated.ActivateGeneration(tail.Identity,longBase.Identity.GenerationId);
        migrated.DeleteGeneration(baseline.Identity.GenerationId);
        File.WriteAllText(evidence,$"<feed><z/><r code='001'><p>{longValue}2</p></r></feed>");
        await acquirer.AcquireAsync(longFeed.Id);
        var reordered=await ix.BuildAsync(longFeed.Id,filter,reuseGeneration:tail.Identity.GenerationId);
        migrated.ActivateGeneration(reordered.Identity,tail.Identity.GenerationId);
        using(var rel=migrated.OpenSearch(new([longFeed.Id])))
        {
            var hit=rel.Query("001").Next().Single();
            var detail=rel.OpenDetail(hit.Identity,hit.Ordinal);
            That(reordered.Changes.WrittenValues==0 && detail.Limited && detail.Paths[detail.Events[0].Path].Canonical==IndexBench.RowPath,
                "shared values and remapped local detail dictionary");
        }
        Console.WriteLine("PASS unclipped fingerprint, reused body across path dictionary/ordinal change");

        var second=feed with {Id=Guid.NewGuid(),Name="retry",Sources=[new(Guid.NewGuid(),SourceKind.File,Path.Combine(dir,"later.xml"))]};
        migrated.SaveFeed(second);
        migrated.SaveUpdatePolicy(second.Id,new(new(IndexMode.Full),MinimumSeconds:1,Retries:2));
        migrated.SaveUpdatePolicy(feed.Id,new(def));
        await using var engine=await UpdateScheduler.OpenAsync(catalog.Root,worker);
        Task<UpdateAttempt> RefreshLegacy()=>engine.Enqueue(new([feed.Id]),UpdateOperation.IfChanged).Single().Completion;
        That((await RefreshLegacy()).Strategy==UpdateStrategy.Skip,"legacy complete index skips same content");
        migrated.Use(s=>{s.Exec("DELETE FROM ValueFTS WHERE rowid=(SELECT min(id) FROM IndexedValues WHERE g=(SELECT g FROM FeedGenerations WHERE feed=$p0 AND state='Active'))",feed.Id.ToString());return true;});
        var repaired=await RefreshLegacy();
        That(repaired is {State:UpdateState.Current,Strategy:UpdateStrategy.Full} &&
            migrated.ActiveGeneration(feed.Id)!=active.Identity.GenerationId,"missing postings force rebuild at identical SHA");
        Console.WriteLine("PASS compatible legacy skip and incomplete index repair");
        var abandoned=engine.Enqueue(new([second.Id]),UpdateOperation.IfChanged).Single();
        var limit=Stopwatch.StartNew();
        while(!engine.Queue().Any(e=>e.Ticket==abandoned.Id && e.State==UpdateState.Queued && e.Eligible>DateTimeOffset.UtcNow))
        {
            if(abandoned.Completion.IsCompleted || limit.Elapsed>TimeSpan.FromMinutes(1)) throw new Exception("Backoff missing");
            await Task.Delay(20);
        }
        That(engine.Cancel(abandoned.Id) && (await abandoned.Completion).State==UpdateState.Canceled,"retry cancellation");
        That(migrated.UpdateHistory(second.Id).Count(a=>a.RequestId==abandoned.Id &&
            a.State is UpdateState.Canceled or UpdateState.Unavailable)==2,"retry cancellation preserves failed attempt");
        var ticket=engine.Enqueue(new([second.Id]),UpdateOperation.IfChanged).Single();
        var watch=Stopwatch.StartNew();
        while(migrated.UpdateHistory(second.Id).All(a=>a.RequestId!=ticket.Id || a.State!=UpdateState.Unavailable))
        {
            if(ticket.Completion.IsCompleted || watch.Elapsed>TimeSpan.FromMinutes(1)) throw new Exception("Retry missing");
            await Task.Delay(50);
        }
        File.WriteAllText(second.Sources[0].Location,"<ok/>");
        That((await ticket.Completion).State==UpdateState.Current,"retry completion");
        Console.WriteLine("PASS transient missing source, bounded retry, successful new attempt");
        var twin=second with {Id=Guid.NewGuid(),Name="shared",Sources=[second.Sources[0] with {Id=Guid.NewGuid()}]};
        migrated.SaveFeed(twin);
        var shared=await acquirer.AcquireAsync(twin.Id);
        var before=migrated.ActiveGeneration(second.Id);
        File.WriteAllText(second.Sources[0].Location,"<ok>fresh</ok>");
        migrated.Use(s=>{s.Exec("CREATE TRIGGER fail_commit BEFORE UPDATE OF result ON UpdateAttempts WHEN new.result='Current' BEGIN SELECT RAISE(ABORT,'commit fixture'); END");return true;});
        var failed=await engine.Enqueue(new([second.Id]),UpdateOperation.IfChanged).Single().Completion;
        That(failed.State==UpdateState.Failed && migrated.ActiveGeneration(second.Id)==before,"activation rollback");
        migrated.Use(s=>{s.Exec("DROP TRIGGER fail_commit");return true;});
        var fixedRun=await engine.Enqueue(new([second.Id]),UpdateOperation.IfChanged).Single().Completion;
        That(fixedRun.State==UpdateState.Current,"retry activation");
        await migrated.MaintainAsync(second.Id,new(1,1),acquirer,default);
        string sharedFile=Path.Combine(migrated.Root,"snapshots",shared.Hash+".xml");
        That(File.Exists(sharedFile),"shared feed protects bytes");
        await acquirer.AcquireAsync(twin.Id);
        migrated.Use(s=>{s.Exec("UPDATE SnapshotFiles SET state='Deleting' WHERE hash=$p0",shared.Hash);return true;});
        await migrated.MaintainAsync(second.Id,new(1,1),acquirer,default);
        That(!File.Exists(sharedFile),"recover durable unlink intent");
        migrated.Use(s=>{s.Exec("UPDATE SnapshotFiles SET state='Deleting' WHERE hash=$p0",shared.Hash);return true;});
        await migrated.MaintainAsync(second.Id,new(1,1),acquirer,default);
        That(migrated.Use(s=>Equals(s.One("SELECT state FROM SnapshotFiles WHERE hash=$p0",shared.Hash),"Missing"),false),"recover after unlink");
        Console.WriteLine("PASS activation transaction interrupted, shared snapshot, replay before and after unlink");
        await engine.StopAsync();
        string inputs=Path.Combine(dir,"watched");
        Directory.CreateDirectory(inputs);
        string watched=Path.Combine(inputs,"prices.xml");
        File.WriteAllText(watched,"<prices>first</prices>");
        var folder=new Feed(Guid.NewGuid(),"folder",[new(Guid.NewGuid(),SourceKind.Folder,inputs)],[]);
        var local=new Feed(Guid.NewGuid(),"file",[new(Guid.NewGuid(),SourceKind.File,watched)],[]);
        migrated.SaveFeed(folder);migrated.SaveFeed(local);
        migrated.SaveUpdatePolicy(folder.Id,new(new(IndexMode.Full),UpdateTrigger.Open|UpdateTrigger.FolderChanged,true,MinimumSeconds:1));
        migrated.SaveUpdatePolicy(local.Id,new(new(IndexMode.Full),UpdateTrigger.Interval|UpdateTrigger.FileChanged,true,MinimumSeconds:1));
        await using var auto=await UpdateScheduler.OpenAsync(catalog.Root,worker);
        async Task WaitFor(Func<bool> ready)
        {
            var timer=Stopwatch.StartNew();
            while(!ready())
            {
                if(timer.Elapsed>TimeSpan.FromMinutes(2)) throw new Exception("Scheduled update timeout "+auto.ScheduleDiagnostic);
                await Task.Delay(200);
            }
        }
        await WaitFor(()=>migrated.ActiveGeneration(folder.Id)!=null && migrated.ActiveGeneration(local.Id)!=null);
        var previousFolder=migrated.ActiveGeneration(folder.Id);var previousLocal=migrated.ActiveGeneration(local.Id);
        File.WriteAllText(watched,"<prices>next</prices>");
        await WaitFor(()=>migrated.ActiveGeneration(folder.Id)!=previousFolder && migrated.ActiveGeneration(local.Id)!=previousLocal);
        Console.WriteLine("PASS open and interval scheduling, file and folder watcher signals");
    }
}
