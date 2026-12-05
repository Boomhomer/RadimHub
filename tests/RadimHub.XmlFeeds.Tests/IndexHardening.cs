using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;
using static IndexBench;

internal static class IndexHardening
{
    private const string Ean=RowPath+"/Element:0:3:ean";
    internal static async Task Run(string dir,WorkerClient worker)
    {
        var catalog=new FeedCatalog(Path.Combine(dir,"catalog"));
        string file=Path.Combine(dir,"owned.xml");
        var feed=new Feed(Guid.NewGuid(),"A",[new(Guid.NewGuid(),SourceKind.File,file)],[]);
        var other=new Feed(Guid.NewGuid(),"B",[new(Guid.NewGuid(),SourceKind.File,file)],[]);
        catalog.SaveFeed(feed);
        catalog.SaveFeed(other);
        var acquirer=new FeedAcquirer(catalog,worker);
        var index=new FeedIndex(catalog,worker);
        string large="abc"+new string('ě',15000);
        string xml=$"<feed><r><ean>0001</ean><ean>0001</ean><ean>0007</ean><v>{large}</v></r>"+
            "<r><ean>0007</ean><v>abc"+new string('x',400)+"</v><v>abc"+new string('y',400)+"</v></r></feed>";
        string longName=new('n',1000);
        xml=xml.Replace("</feed>",$"<{longName}>path-heavy</{longName}></feed>");
        File.WriteAllText(file,xml);
        await acquirer.AcquireAsync(feed.Id);
        await acquirer.AcquireAsync(other.Id);
        var profile=await new FeedMapping(catalog,worker).ProfileAsync(feed.Id);
        var ean=new MappingField(Guid.NewGuid(),"EAN","ean","gtin",Required:true);
        var alias=ean with {FieldId=Guid.NewGuid(),Name="EAN alias"};
        var name=new MappingField(Guid.NewGuid(),"name","v","name",ValueLimit:32000);
        var revision=catalog.Confirm(catalog.CreateDraft(feed.Id,new(RowPath,new(),[ean,alias,name])).RevisionId,profile.Id,RowPath);
        var mapped=new IndexDefinition(IndexMode.Semantic,RevisionId:revision.RevisionId);
        var a=await index.BuildAsync(feed.Id,mapped);
        var b=await index.BuildAsync(other.Id,new(IndexMode.Full,RowPath));
        catalog.ActivateGeneration(a.Identity,null);
        catalog.ActivateGeneration(b.Identity,null);
        using(var both=catalog.OpenSearch(new(All:true),new(Paths:[Ean])))
        {
            var batch=both.Bulk(["0001","0007","7","0001"]);
            That(batch.Complete && batch.Items[0] is {Occurrences:6,UniqueRecords:2,Feeds:2,RepeatedInRecord:true,MultipleInFeed:false} &&
                batch.Items[1] is {Occurrences:6,UniqueRecords:4,Feeds:2,RepeatedInRecord:true,MultipleInFeed:true} &&
                batch.Items[2].Disposition==BulkDisposition.NotFound && batch.Items[3].Position==3,"cross-generation counts");
            That(both.Query("0007").Next().GroupBy(h=>(h.Identity.GenerationId,h.Ordinal)).Count()==4,"occurrence API identity");
        }
        using(var semantic=catalog.OpenSearch(new([feed.Id]),new(Categories:["gtin"])))
        {
            var one=semantic.Bulk(["0001","0007"]);
            That(one.Items[0] is {Occurrences:4,UniqueRecords:1,Feeds:1,RepeatedInRecord:true,MultipleInFeed:false} &&
                one.Items[1] is {Occurrences:4,UniqueRecords:2,Feeds:1,MultipleInFeed:true},"aliases and duplicate records");
        }
        using(var scoped=catalog.OpenSearch(new([feed.Id]),new(Fields:[ean.FieldId],Categories:["name"])))
            That(scoped.Bulk(["0007"]).Items.Single().Disposition==BulkDisposition.Unknown,"disjoint field and category");
        var subset=await index.BuildAsync(feed.Id,mapped with {Fields=[ean.FieldId]});
        catalog.ActivateGeneration(subset.Identity,a.Identity.GenerationId);
        using(var partial=catalog.OpenSearch(new([feed.Id]),new(Categories:["gtin"])))
        {
            var bulk=partial.Bulk(["0007","not present"]);
            That(!bulk.Complete && bulk.MissingIndexes.Contains(feed.Id) && bulk.Items[0] is {Occurrences:2,UniqueRecords:2,
                RepeatedInRecord:false,Disposition:BulkDisposition.Found} && bulk.Items[1].Disposition==BulkDisposition.Unknown,"partially indexed category");
        }
        using(var partial=catalog.OpenSearch(new([other.Id]),new(Paths:[Ean,Ean+"/Text:0:0:"])))
            That(!partial.Bulk(["0007"]).Complete && partial.Query("0007").Next().Count==2,"partial XML path policy");
        using(var search=catalog.OpenSearch(new([other.Id])))
        {
            var pages=search.Query("abc",new(MatchMode.Prefix,PageSize:12,PageBytes:1600));
            var first=pages.Next().Single();
            That(first.ValueOmitted && !first.PathOmitted && !pages.IsComplete &&
                search.ReadValue(first.Identity,first.Ordinal,first.ValueId)==large,"oversized row and complete value");
            using var canceled=new CancellationTokenSource();canceled.Cancel();
            await Fails<OperationCanceledException>(()=>Task.Run(()=>pages.Next(canceled.Token)));
            var second=pages.Next().Single();
            That(!pages.IsComplete && !second.ValueOmitted && second.Value.EndsWith('x'),"volume boundary");
            var third=pages.Next().Single();
            That(third.Value.EndsWith('y') && third.ValueId>second.ValueId && pages.IsComplete && pages.Next().Count==0,"keyset continuation");
            await Fails<KeyNotFoundException>(()=>Task.Run(()=>search.ReadValue(first.Identity,first.Ordinal+1,first.ValueId)));
            await Fails<InvalidOperationException>(()=>Task.Run(()=>search.OpenDetail(first.Identity,first.Ordinal,detailBytes:1024)));
            var omitted=search.Query("path-heavy",new(PageBytes:1024)).Next().Single();
            That(omitted.PathOmitted && !omitted.ValueOmitted && omitted.Value=="path-heavy","oversized path");
            var all=search.Structure(b.Identity.GenerationId);
            var longPath=all.First(p=>p.Statistics.Path.LocalName==longName);
            await Fails<InvalidOperationException>(()=>Task.Run(()=>search.Structure(b.Identity.GenerationId,longPath.PathId-1,pageBytes:1024)));
            var ids=new List<int>(); int after=0;
            while(true)
            {
                var slice=search.Structure(b.Identity.GenerationId,after,pageBytes:12288);
                if(slice.Count==0) break;
                ids.AddRange(slice.Select(x=>x.PathId));after=ids[^1];
            }
            That(ids.SequenceEqual(all.Select(x=>x.PathId)),"structure pages");
            var replacement=await index.BuildAsync(other.Id,new(IndexMode.Structural,RowPath));
            catalog.ActivateGeneration(replacement.Identity,b.Identity.GenerationId);
            That(search.ReadValue(first.Identity,first.Ordinal,first.ValueId)==large,"old leased value after activation");
        }
        Console.WriteLine("PASS occurrences, unique generation/ordinal records, feeds, within-record repetition, conjunction/partial coverage and volume cursors");

        var original=catalog.ObserveGeneration(a.Identity.GenerationId);
        That(original.Profile.Id==profile.Id && original.Profile.Complete && original.Compatibility?.Compatible==true &&
            original.Identity.RevisionId==revision.RevisionId,"same C1 profile");
        File.WriteAllText(file,"<feed><r><ean>0008</ean><x/></r></feed>");
        var late=await acquirer.AcquireAsync(feed.Id);
        var older=await index.BuildAsync(feed.Id,mapped);
        File.WriteAllText(file,"<feed><r><ean>0009</ean><y/></r></feed>");
        await acquirer.AcquireAsync(feed.Id);
        var newer=await index.BuildAsync(feed.Id,mapped);
        catalog.ObserveGeneration(newer.Identity.GenerationId);
        using(var locked=new FileStream(Path.Combine(catalog.Root,"snapshots",late.Hash+".xml"),FileMode.Open,FileAccess.Read,FileShare.None))
        {
            var observed=catalog.ObserveGeneration(older.Identity.GenerationId);
            That(observed.Identity.AcquisitionId==late.AcquisitionId && observed.Profile.Hash==late.Hash &&
                observed.Profile.Algorithm==SchemaDiff.Algorithm,"late verified profile without XML access");
            That(catalog.ObserveGeneration(older.Identity.GenerationId).Profile.Id==observed.Profile.Id,"idempotence");
        }
        That(catalog.Observations(feed.Id).Count==3 && catalog.ChangesForRevision(revision.RevisionId).Count==2,"chronology");
        File.WriteAllText(file,"<feed><r><x/></r></feed>");
        await acquirer.AcquireAsync(feed.Id);
        try {await index.BuildAsync(feed.Id,mapped);throw new Exception("Missing mapping failure");}
        catch(IndexMappingException ex){That(ex.FieldIssues.Any(i=>i.FieldId==ean.FieldId && i.Reason=="RequiredMissing"),"field diagnosis");}
        var failed=catalog.GenerationHistory(feed.Id,limit:1).Single();
        That(failed.FailureKind==IndexFailureKind.IncompatibleMapping && !failed.HasVerifiedProfile,"failure classification");
        await Fails<InvalidOperationException>(()=>Task.Run(()=>catalog.ObserveGeneration(failed.Identity.GenerationId)));
        That(catalog.Observations(feed.Id).Count==3,"provisional profile rejected");
        byte[] invalid="<feed>"u8.ToArray();
        var badRequest=new IndexRequest(Convert.ToHexString(SHA256.HashData(invalid)),IndexMode.Full,null,[],null,1<<20,10000,1000,1000);
        using(var input=new MemoryStream(invalid))
            try
            {
                await worker.IndexAsync(input,badRequest,new(),async (reader,ct)=>{await foreach(var _ in reader.ReadAllAsync(ct)){}},default);
                throw new Exception("Expected malformed XML rejection");
            }
            catch(XmlProcessingException e) when(e.Code=="XmlRejected") {}
        Console.WriteLine("PASS verified handoff without XML, mapping diagnostics, malformed XML, rejected incomplete history, late and repeated observations");
        await DiskAndBenchmark(dir,worker);
    }

    private static async Task DiskAndBenchmark(string dir,WorkerClient worker)
    {
        var catalog=new FeedCatalog(Path.Combine(dir,"qualification"));
        string file=Path.Combine(dir,"sample.xml");
        var feed=new Feed(Guid.NewGuid(),"measure",[new(Guid.NewGuid(),SourceKind.File,file)],[]);
        catalog.SaveFeed(feed);
        var acquire=new FeedAcquirer(catalog,worker);
        var index=new FeedIndex(catalog,worker);
        File.WriteAllText(file,"<feed><!--"+new string('a',400000)+"--><r><ean>0001</ean></r></feed>");
        await acquire.AcquireAsync(feed.Id);
        var def=new IndexDefinition(IndexMode.Selective,RowPath,[Ean]);
        var cap=new IndexBudgets{DatabaseBytes=1<<20,DiskBytes=4<<20};
        var small=await index.BuildAsync(feed.Id,def,cap);
        That(small.EstimatedGrowthBytes>cap.DatabaseBytes && small.PeakDatabaseBytes<=cap.DatabaseBytes,"estimate advisory");
        catalog.ActivateGeneration(small.Identity,null);
        // The largest valid reserve is 1 TiB. A volume with more free space cannot run short of it, so that variant is
        // only meaningful below the limit (SPB-08: the repository volume of the qualification machine has more).
        var budgets=new List<IndexBudgets>{cap with {DiskBytes=65536},cap with {DatabaseBytes=65536}};
        if(new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))!).AvailableFreeSpace<(1L<<40)) budgets.Add(cap with {FreeReserve=1L<<40});
        else Console.WriteLine("SKIP free-space reserve: the volume has more free space than the largest valid reserve (1 TiB)");
        foreach(var budget in budgets)
            await Fails<InvalidDataException>(()=>index.BuildAsync(feed.Id,def,budget));
        using(var writer=new StreamWriter(file,false,new UTF8Encoding(false)))
        {
            writer.Write("<feed>");
            for(int i=0;i<16384;i++)
            {
                string code=(i/2).ToString("D8");
                writer.Write($"<r><ean>{code}</ean><ean>{code}</ean></r>");
            }
            writer.Write("</feed>");
        }
        await acquire.AcquireAsync(feed.Id);
        try {await index.BuildAsync(feed.Id,def,cap);throw new Exception("Expected SQLITE_FULL");}
        catch(SqliteException ex) when(ex.SqliteErrorCode==13){}
        That(catalog.ActiveGeneration(feed.Id)==small.Identity.GenerationId &&
            catalog.GenerationHistory(feed.Id,limit:1).Single().FailureKind==IndexFailureKind.Technical,"full preserves active");
        var bench=await index.BuildAsync(feed.Id,def);
        That(bench.ReusableBytes>0 && bench.Extraction.Values==32768,"free-page reuse");
        catalog.ActivateGeneration(bench.Identity,small.Identity.GenerationId);
        long db=new FileInfo(Path.Combine(catalog.Root,"library","feed.db")).Length;
        Console.WriteLine($"DISK estimate={small.EstimatedBytes} cap={cap.DatabaseBytes} priorFreePagesBytes={bench.ReusableBytes} benchmarkDb={db}");
        MeasureOpen(catalog.Root);
        var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
        start.ArgumentList.Add("d1-open"); start.ArgumentList.Add(catalog.Root);
        using(var child=Process.Start(start)!)
        {
            string timing=await child.StandardOutput.ReadToEndAsync();
            await child.WaitForExitAsync();
            That(child.ExitCode==0 && timing.Contains("freshProcess=True"),"fresh-process open");
            Console.Write(timing);
        }
        using var search=catalog.OpenSearch(new([feed.Id]),new(Paths:[Ean]));
        Benchmark(search,catalog);
    }

    internal static void MeasureOpen(string root,bool fresh=false)
    {
        for(int i=0;i<(fresh?1:4);i++)
        {
            var verified=new FeedCatalog(root);
            var t=verified.OpenTimings;
            var watch=Stopwatch.StartNew();
            using(var session=verified.OpenIndexSession()) That(Equals(session.One("SELECT 1"),1L),"ordinary session");
            Console.WriteLine(FormattableString.Invariant($"OPEN freshProcess={fresh} i={i} paths={t.Paths.TotalMilliseconds:F3} open={t.Open.TotalMilliseconds:F3} settings={t.ConnectionSettings.TotalMilliseconds:F3} schema={t.Schema.TotalMilliseconds:F3} quick={t.QuickCheck.TotalMilliseconds:F3} fk={t.ForeignKeyCheck.TotalMilliseconds:F3} commitWal={t.CommitAndWal.TotalMilliseconds:F3} shortSession={watch.Elapsed.TotalMilliseconds:F3}"));
        }
    }

    private static void Benchmark(IndexSearch search,FeedCatalog catalog)
    {
        catalog.Use(s=>{
            foreach(bool sensitive in new[]{true,false})
            {
                using var c=search.BulkCommand(s,sensitive);
                c.CommandText="EXPLAIN QUERY PLAN "+c.CommandText;
                c.Parameters["$inputs"].Value="[\"00000001\"]";
                using var reader=c.ExecuteReader();var plan=new List<string>();
                while(reader.Read()) plan.Add(reader.GetString(3));
                That(plan.Any(x=>x.Contains(sensitive?"ValueExact":"ValueFolded")),"index lookup");
                Console.WriteLine("PLAN "+string.Join(" | ",plan));
            }
            return true;
        },false);
        foreach(int size in new[]{100,1000,10000})
        {
            var samples=new List<double>();
            for(int trial=0;trial<7;trial++)
            {
                string[] inputs=Enumerable.Range(0,size).Select(i=>((i*13+trial*71)%10000).ToString("D8")).ToArray();
                var watch=Stopwatch.StartNew();
                var found=search.Bulk(inputs);
                samples.Add(watch.Elapsed.TotalMilliseconds);
                That(found.Complete && found.Items.Count==size && found.Items.All(x=>int.Parse(x.Input)<8192
                    ? x is {UniqueRecords:2,Occurrences:4,MultipleInFeed:true,RepeatedInRecord:true,Feeds:1}
                    : x.Disposition==BulkDisposition.NotFound),"measured aggregate");
            }
            var warm=samples.Skip(1).Order().ToArray();
            Console.WriteLine(FormattableString.Invariant($"BULK n={size} first={samples[0]:F3} median={(warm[2]+warm[3])/2:F3} p95={warm[^1]:F3} ms"));
        }
    }
}
