using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;
using static IndexBench;

internal static class IndexChecks
{
    private static readonly FeedScope All=new(All:true);
    internal static int Fault(byte[] header,Stream input,Stream output)
    {
        byte[] size=new byte[4];
        input.ReadExactly(size);
        int n=BinaryPrimitives.ReadInt32LittleEndian(size);
        if (n<1 || n>MappingWire.RequestLimit) return 78;
        var buffer=new byte[n];
        input.ReadExactly(buffer);
        var request=MappingWire.Decode<IndexRequest>(buffer);
        output.Write(header,0,20);
        // Generate a syntactically valid, small response for a different input of equal length.
        if(request.Hash==Hash("<r>H</r>"))
        {
            using var fixture=new MemoryStream("<r>H</r>"u8.ToArray());
            IndexExtraction.Run(fixture,output,64,request);
        }
        else
        {
            using var reply=new MemoryStream();
            IndexExtraction.Run(input,reply,BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(20)),request);
            output.Write(reply.GetBuffer(),0,checked((int)reply.Length-1));
        }
        return 0;
    }
    private static string Hash(string xml)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(xml)));

    internal static async Task Run(string dir,WorkerClient worker,string workerPath,bool searchOnly=false)
    {
        var catalog=new FeedCatalog(Path.Combine(dir,"catalog"));
        var acquirer=new FeedAcquirer(catalog,worker);
        var service=new FeedIndex(catalog,worker);
        var group=new FeedGroup(Guid.NewGuid(),"group");
        catalog.SaveGroup(group);
        var source=new Source(Guid.NewGuid(),SourceKind.File,Path.Combine(dir,"fixture.xml"));
        var feed=new Feed(Guid.NewGuid(),"alpha",[source],[group.Id]);
        var other=new Feed(Guid.NewGuid(),"beta",[source with {Id=Guid.NewGuid()}],[group.Id]);
        catalog.SaveFeed(feed);
        catalog.SaveFeed(other);
        string xml="<feed><r code='0007'><title>Žlutý kůň</title><title>Žlutý kůň</title></r>"+
            "<r code='0007'>before<title>Žlutý pes</title>after</r></feed>";
        File.WriteAllText(source.Location,xml);
        var original=await acquirer.AcquireAsync(feed.Id);
        await acquirer.AcquireAsync(other.Id);
        var structural=await service.BuildAsync(other.Id,new(IndexMode.Structural));
        That(structural.Extraction.Values==0 && structural.Extraction.Records==6,"structural nodes");
        catalog.ActivateGeneration(structural.Identity,null);
        using(var nav=catalog.OpenNavigation(new([other.Id])))
        {
            That(nav.OpenDetail(nav.Generations.Single(),1).Events.Any(e=>e.Text=="Žlutý kůň"),"node detail");
            var paths=nav.Structure(structural.Identity.GenerationId,limit:2);
            That(paths.Count==2 && nav.Structure(structural.Identity.GenerationId,paths[^1].PathId,1)[0].PathId>paths[^1].PathId &&
                nav.OpenNode(structural.Identity,TitlePath,2).Path==TitlePath,"structural path paging/navigation");
        }
        That(catalog.GenerationHistory(other.Id).Single() is {State:"Active",Values:0},"attempt metadata");

        var full=await service.BuildAsync(feed.Id,new(IndexMode.Full,RowPath,Trigram:true));
        using(var initial=catalog.OpenSearch(All)) That(initial.MissingIndexes.Count==2 && initial.Query("0007").Next().Count==0,"ready private");
        await Fails<InvalidOperationException>(()=>Task.Run(()=>catalog.ActivateGeneration(full.Identity with {Hash=new string('A',64)},null)));
        catalog.ActivateGeneration(full.Identity,null);
        using var pinned=catalog.OpenSearch(new([feed.Id,feed.Id],[group.Id]),requireTrigram:true);
        That(pinned.MissingIndexes.SequenceEqual([other.Id]),"uncovered scope");
        var pages=pinned.Query("0007",new(PageSize:1));
        var first=pages.Next().Single();
        That(first.Value=="0007" && pinned.Query("7").Next().Count==0,"exact");
        That(pinned.Query("000",new(MatchMode.Prefix)).Next().Count==2,"prefix");
        That(pinned.Query("zluty kun",new(MatchMode.Words,false)).Next().Count==2 &&
            pinned.Query("Žlutý kůň",new(MatchMode.Phrase,false)).Next().Count==2 &&
            pinned.Query("žlu pe",new(MatchMode.WordPrefix,false)).Next().Count==1,"FTS");
        That(pinned.Query("lut",new(MatchMode.Substring,false)).Next().Count==3 &&
            pinned.Query("ŽLU",new(MatchMode.Substring,true)).Next().Count==0,"trigram case");
        await Fails<ArgumentException>(()=>Task.Run(()=>pinned.Query("lu",new(MatchMode.Substring,false))));
        foreach(var q in new[]{"' OR 1=1 --","NEAR(title) OR \"x\"*","\"","-","*"}) {
            That(pinned.Query(q).Next().Count==0 && pinned.Query(q,new(MatchMode.Words,false)).Next().Count==0,"literal");
        }
        var selective=await service.BuildAsync(other.Id,new(IndexMode.Selective,RowPath,[CodePath]));
        catalog.ActivateGeneration(selective.Identity,structural.Identity.GenerationId);
        using(var across=catalog.OpenSearch(new([feed.Id],[group.Id]),new(Paths:[CodePath])))
        {
            var batch=across.Bulk(["0007","missing","0007"]);
            That(batch.Complete && batch.MissingIndexes.Count==0 && batch.Items.Select(t=>t.Input).SequenceEqual(["0007","missing","0007"]) &&
                batch.Items[0] is {Matches:4,Feeds:2,MultipleInFeed:true} && batch.Items[1].Matches==0,"bulk");
            using var canceled=new CancellationTokenSource(); canceled.Cancel();
            That(!across.Bulk(["0007"],cancellation:canceled.Token).Complete,"incomplete bulk");
        }
        using(var incomplete=catalog.OpenSearch(All,new(Paths:[TitlePath])))
            That(incomplete.MissingIndexes.SequenceEqual([other.Id]),"selective coverage");

        var profile=await new FeedMapping(catalog,worker).ProfileAsync(feed.Id);
        var field=new MappingField(Guid.NewGuid(),"sku","@code","sku",Required:true);
        var title=new MappingField(Guid.NewGuid(),"title","title","name",Transforms:[new(TransformKind.Upper)]);
        var draft=catalog.CreateDraft(feed.Id,new(RowPath,new(),[field,title]));
        await Fails<InvalidOperationException>(()=>service.BuildAsync(feed.Id,new(IndexMode.Semantic,RevisionId:draft.RevisionId)));
        var revision=catalog.Confirm(draft.RevisionId,profile.Id,RowPath);
        var semantic=await service.BuildAsync(feed.Id,new(IndexMode.Semantic,RevisionId:revision.RevisionId));
        using(var stop=new CancellationTokenSource())
        {
            stop.Cancel();
            await Fails<OperationCanceledException>(()=>Task.Run(()=>catalog.ActivateGeneration(semantic.Identity,full.Identity.GenerationId,stop.Token)));
        }
        That(catalog.ActiveGeneration(feed.Id)==full.Identity.GenerationId,"rolled back retirement");
        var crashPin=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};
        foreach(string arg in new[]{"index-pin",catalog.Root,feed.Id.ToString()}) crashPin.ArgumentList.Add(arg);
        using(var child=Process.Start(crashPin)!)
        {
            await child.WaitForExitAsync();
            That(child.ExitCode==94,"abandoned reader pin");
        }
        catalog.ActivateGeneration(semantic.Identity,full.Identity.GenerationId);
        var second=pages.Next().Single();
        That(second.Identity==first.Identity && second.Ordinal>first.Ordinal && pages.Next().Count==0,"pinned keyset");
        var detail=pinned.OpenDetail(second.Identity,second.Ordinal);
        That(detail.Events.Where(e=>e.Text!=null).Select(e=>e.Text).SequenceEqual(["0007","before","Žlutý pes","after"]),"mixed order");
        await Fails<InvalidOperationException>(()=>Task.Run(()=>catalog.DeleteGeneration(full.Identity.GenerationId)));
        pinned.Dispose();
        await Fails<InvalidOperationException>(()=>Task.Run(()=>catalog.DeleteGeneration(full.Identity.GenerationId)));
        var expiry=(long)catalog.Use(s=>s.One("SELECT max(expires) FROM GenerationPins"),false)!;
        await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(1,expiry*1000-DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+50)));
        catalog.DeleteGeneration(full.Identity.GenerationId);
        That(catalog.GenerationHistory(feed.Id).Single(x=>x.Identity==full.Identity) is {State:"Deleted",Records:3},"attempt history survives deletion");
        await Fails<InvalidOperationException>(()=>Task.Run(()=>pinned.OpenDetail(first.Identity,first.Ordinal)));
        using(var search=catalog.OpenSearch(All,new([title.FieldId],["name"],Interpreted:true)))
            That(search.Query("ŽLUTÝ KŮŇ").Next() is {Count:2} hits && hits[0].Identity.RevisionId==revision.RevisionId &&
                search.MissingIndexes.SequenceEqual([other.Id]),"interpreted field/category");
        var subset=await service.BuildAsync(feed.Id,new(IndexMode.Semantic,RevisionId:revision.RevisionId,Fields:[field.FieldId]));
        That(subset.Extraction.Values==4,"semantic field selection");
        That(!catalog.Export().Contains("Žlutý kůň",StringComparison.Ordinal) && catalog.History(feed.Id).Count==1,"separate history");
        File.WriteAllText(source.Location,"<feed><r><title>changed</title></r></feed>");
        await acquirer.AcquireAsync(feed.Id);
        await Fails<XmlProcessingException>(()=>service.BuildAsync(feed.Id,new(IndexMode.Semantic,RevisionId:revision.RevisionId)));
        That(catalog.ActiveGeneration(feed.Id)==semantic.Identity.GenerationId,"incompatible keeps active");
        await Fails<EndOfStreamException>(()=>new FeedIndex(catalog,new WorkerClient(Environment.ProcessPath!))
            .BuildAsync(feed.Id,new(IndexMode.Full)));
        That(catalog.GenerationHistory(feed.Id,limit:1).Single().State=="Failed" &&
            catalog.ActiveGeneration(feed.Id)==semantic.Identity.GenerationId,"truncated final frame never ready");
        using(var uncovered=catalog.OpenSearch(All,new(Categories:["sku"])))
        {
            var bulk=uncovered.Bulk(["absent","0007"]);
            That(!bulk.Complete && bulk.Items[0].Disposition==BulkDisposition.Unknown &&
                bulk.Items[1].Disposition==BulkDisposition.Found,"partial scope dispositions");
        }
        await Fails<InvalidOperationException>(()=>Task.Run(()=>catalog.ActivateGeneration(full.Identity,semantic.Identity.GenerationId)));
        Plans(catalog);
        Console.WriteLine("PASS four modes, node details, leading zeros, FTS, prefix, trigram, literals, bulk, scopes, mapping, activation rollback, old-reader keyset and deletion");
        await Migration(catalog,feed,revision,original);
        if(searchOnly) return;
        await Protocol(worker);
        await Recovery(catalog,service,worker,workerPath,source,feed);
        await BatchCost(dir,worker);
    }

    private static async Task Migration(FeedCatalog catalog,Feed feed,MappingRevision revision,Acquisition original)
    {
        string backup=catalog.Export(true);
        catalog.Use(s=>{s.Exec(MappingChecks.DropIndexTables+"PRAGMA user_version=4; CREATE TABLE IndexedValues(conflict)");return true;});
        await Fails<SqliteException>(()=>Task.Run(()=>new FeedCatalog(catalog.Root)));
        That(catalog.Use(s=>Equals(s.One("PRAGMA user_version"),4L) &&
            s.One("SELECT name FROM sqlite_master WHERE name='FeedGenerations'")==null,false),"DDL rollback");
        catalog.Use(s=>{s.Exec("DROP TABLE IndexedValues");return true;});
        var reopened=new FeedCatalog(catalog.Root);
        That(reopened.Export(true)==backup && reopened.LoadRevision(revision.RevisionId).Evidence==revision.Evidence &&
            reopened.Load(feed.Id).LastSuccess!=null && File.Exists(Path.Combine(catalog.Root,"snapshots",original.Hash+".xml")),"catalog preserved");
        Console.WriteLine("PASS 4 -> 5 rollback and migration with byte-identical configuration/history export");
    }

    private static void Plans(FeedCatalog catalog)
    {
        catalog.Use(s=>{
            foreach(var (sql,index) in new[]{
                ("SELECT id FROM IndexedValues WHERE g=1 AND text=$p0 AND id>0 ORDER BY id","ValueExact"),
                ("SELECT id FROM IndexedValues WHERE g=1 AND folded=$p0","ValueFolded"),
                ("SELECT id FROM IndexedValues WHERE g=1 AND category='sku' AND text=$p0","ValueCategory"),
                ("SELECT id FROM IndexedValues WHERE g=1 AND field='id' AND text=$p0","ValueField"),
                ("SELECT path FROM StructurePaths WHERE g=1 AND canonical=$p0","INDEX"),
                ("SELECT detail FROM IndexBodies WHERE g=1 AND ordinal=1","INDEX"),
                ("SELECT rowid FROM ValueFTS WHERE ValueFTS MATCH $p0","VIRTUAL TABLE")})
            {
                using var c=s.Command("EXPLAIN QUERY PLAN "+sql,"value");
                using var r=c.ExecuteReader();
                var plan=new List<string>();
                while(r.Read()) plan.Add(r.GetString(3));
                That(plan.Any(p=>p.Contains(index,StringComparison.OrdinalIgnoreCase)),"plan "+index);
                Console.WriteLine("PLAN "+string.Join(" | ",plan));
            }
            return true;
        },false);
    }
    private static async Task Protocol(WorkerClient worker)
    {
        var fixture=new WorkerClient(Environment.ProcessPath!);
        async Task Run(WorkerClient client,string content,string hash,IndexBudgets budgets,
            Func<System.Threading.Channels.ChannelReader<IndexPacket>,CancellationToken,Task> consume,CancellationToken ct=default)
        {
            using var input=new MemoryStream(Encoding.UTF8.GetBytes(content));
            var request=new IndexRequest(hash,IndexMode.Full,null,[],null,budgets.OutputBytes,budgets.Frames,budgets.Records,budgets.Values);
            await client.IndexAsync(input,request,budgets,consume,ct);
        }
        static async Task Drain(System.Threading.Channels.ChannelReader<IndexPacket> reader,CancellationToken ct)
        { await foreach(var _ in reader.ReadAllAsync(ct)) {} }
        await Fails<InvalidDataException>(()=>Run(fixture,"<r>X</r>",Hash("<r>H</r>"),new(),Drain));
        await Fails<EndOfStreamException>(()=>Run(fixture,"<r>T</r>",Hash("<r>T</r>"),new(),Drain));
        var dense="<r>"+string.Concat(Enumerable.Repeat("<i>012345</i>",4000))+"</r>";
        using var stop=new CancellationTokenSource();
        var full=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var task=Run(worker,dense,Hash(dense),new(),async (reader,ct)=>{
            while (reader.Count<8) await Task.Delay(2,ct);
            full.SetResult();
            await Task.Delay(Timeout.Infinite,ct);
        },stop.Token);
        await full.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var watch=Stopwatch.StartNew(); stop.Cancel();
        await Fails<OperationCanceledException>(()=>task);
        Console.WriteLine($"PASS cancellation with full channel and joined worker {watch.Elapsed.TotalMilliseconds:F1} ms");
        int packets=0;
        await Run(worker,dense,Hash(dense),new(),async (reader,ct)=>{
            await foreach(var packet in reader.ReadAllAsync(ct))
            {
                That(reader.Count<=8,"bounded consumer");
                if (++packets%128==0) await Task.Delay(8,ct);
            }
        });
        await Fails<TimeoutException>(()=>Run(worker,dense,Hash(dense),new(){ConsumerWait=TimeSpan.FromMilliseconds(150)},
            async (_,ct)=>await Task.Delay(Timeout.Infinite,ct)));
        Console.WriteLine($"PASS slow consumer {packets} packets, independent host hash and truncated final frame");
    }
    private static async Task Recovery(FeedCatalog catalog,FeedIndex service,WorkerClient worker,string workerPath,
        Source source,Feed feed)
    {
        File.WriteAllText(source.Location,"<r>"+string.Concat(Enumerable.Repeat("<i/>",80000))+"</r>");
        await new FeedAcquirer(catalog,worker).AcquireAsync(feed.Id);
        var active=await service.BuildAsync(feed.Id,new(IndexMode.Structural,"/Element:0:1:r"));
        catalog.ActivateGeneration(active.Identity,null);
        var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};
        foreach(string arg in new[]{"index-crash",workerPath,catalog.Root,feed.Id.ToString()}) start.ArgumentList.Add(arg);
        using var child=Process.Start(start)!;
        var limit=Stopwatch.StartNew();
        try
        {
            while(!catalog.Use(s=>s.One("SELECT 1 FROM Records r JOIN FeedGenerations d ON d.g=r.g WHERE state='Building' LIMIT 1")!=null,false))
            {
                if(child.HasExited || limit.Elapsed>TimeSpan.FromSeconds(60)) throw new InvalidOperationException("Crash fixture staging");
                await Task.Delay(15);
            }
            using var reader=catalog.OpenNavigation(new([feed.Id]));
            That(reader.Generations.Single()==active.Identity,"Building invisible");
            child.Kill();
            await child.WaitForExitAsync();
        }
        finally {if(!child.HasExited) {child.Kill(); await child.WaitForExitAsync();}}
        var restart=new FeedCatalog(catalog.Root);
        var cleanup=Stopwatch.StartNew();
        restart.RecoverIndex();
        That(restart.ActiveGeneration(feed.Id)==active.Identity.GenerationId && restart.Use(s=>
            Equals(s.One("SELECT count(*) FROM FeedGenerations WHERE diagnostic='Interrupted'"),1L) &&
            Equals(s.One("SELECT count(*) FROM Records r JOIN FeedGenerations f ON r.g=f.g WHERE f.state='Failed'"),0L),false),"process recovery");
        Console.WriteLine($"PASS crash after committed batch, restart recovery {cleanup.Elapsed.TotalMilliseconds:F1} ms");
        long db=new FileInfo(Path.Combine(catalog.Root,"library","feed.db")).Length;
        long bytes=catalog.Load(feed.Id).LastSuccess!.Bytes;
        var definition=new IndexDefinition(IndexMode.Structural);
        try
        {
            await service.BuildAsync(feed.Id,definition,new(){DatabaseBytes=db+FeedIndex.EstimateBytes(bytes,definition)+65536});
            throw new InvalidOperationException("Expected SQLITE_FULL");
        }
        catch(SqliteException ex) when(ex.SqliteErrorCode==13) {}
        That(restart.ActiveGeneration(feed.Id)==active.Identity.GenerationId && File.Exists(source.Location) &&
            restart.Use(s=>Equals(s.One("SELECT count(*) FROM FeedGenerations WHERE diagnostic='SqliteFull'"),1L),false),"full preserved");
        Console.WriteLine("PASS real SQLITE_FULL, failed staging cleanup and source ownership");
        using var cancel=new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var pending=service.BuildAsync(feed.Id,definition,cancellation:cancel.Token);
        while(!catalog.Use(s=>s.One("SELECT 1 FROM Records r JOIN FeedGenerations d ON d.g=r.g WHERE state='Building' LIMIT 1")!=null,false))
        {
            if(pending.IsCompleted) throw new InvalidOperationException("Expected build in progress");
            await Task.Delay(5,cancel.Token);
        }
        using(var slow=catalog.OpenIndexSession())
        {
            slow.Tx=slow.Db.BeginTransaction();
            await Task.Delay(150);
            cleanup.Restart();
            cancel.Cancel();
            slow.Tx.Commit();
        }
        await Fails<OperationCanceledException>(()=>pending);
        That(catalog.GenerationHistory(feed.Id,limit:1)[0].State=="Canceled" && catalog.ActiveGeneration(feed.Id)==active.Identity.GenerationId &&
            catalog.Use(s=>Equals(s.One("SELECT count(*) FROM Records r JOIN FeedGenerations f ON r.g=f.g WHERE f.state='Canceled'"),0L),false),
            "canceled staging cleanup");
        Console.WriteLine($"PASS cancellation during slow database write including cleanup {cleanup.Elapsed.TotalMilliseconds:F1} ms");
        string longXml="<r>"+new string('x',14000)+"</r>";
        File.WriteAllText(source.Location,longXml);
        await new FeedAcquirer(catalog,worker).AcquireAsync(feed.Id);
        var bounded=await service.BuildAsync(feed.Id,new(IndexMode.Full));
        catalog.ActivateGeneration(bounded.Identity,active.Identity.GenerationId);
        using var nav=catalog.OpenNavigation(new([feed.Id]));
        That(nav.OpenDetail(bounded.Identity,1) is {Limited:true} limited && limited.Events.Sum(e=>e.Text?.Length??0)<14000 &&
            bounded.Extraction.Values==1,"bounded detail with complete scalar");
        await Fails<InvalidDataException>(()=>service.BuildAsync(feed.Id,new(IndexMode.Full),new(){DiskBytes=65536}));
        Console.WriteLine("PASS disk preflight, bounded node detail and retained full scalar");
    }

    private static async Task BatchCost(string dir,WorkerClient worker)
    {
        string file=Path.Combine(dir,"batch.xml");
        File.WriteAllText(file,"<feed>"+string.Concat(Enumerable.Range(0,4096).Select(i=>$"<r code='{i:D8}'><title>Product {i:D8} series</title></r>"))+"</feed>");
        foreach(var (batch,trigram) in new[]{(64,false),(512,false),(512,true)})
        {
            var catalog=new FeedCatalog(Path.Combine(dir,$"batch-{batch}-{trigram}"));
            var feed=new Feed(Guid.NewGuid(),"batch",[new(Guid.NewGuid(),SourceKind.File,file)],[]);
            catalog.SaveFeed(feed);
            await new FeedAcquirer(catalog,worker).AcquireAsync(feed.Id);
            var watch=Stopwatch.StartNew();
            var result=await new FeedIndex(catalog,worker).BuildAsync(feed.Id,new(IndexMode.Full,RowPath,Trigram:trigram),new(){BatchRecords=batch});
            Console.WriteLine($"BATCH {batch} trigram={trigram} ms={watch.Elapsed.TotalMilliseconds:F1} tx={result.Batches} db={new FileInfo(Path.Combine(catalog.Root,"library","feed.db")).Length}");
        }
    }
}
