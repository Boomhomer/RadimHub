using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class UpdateBench
{
    internal static async Task Run(string dir,WorkerClient worker,bool large,bool resume=false)
    {
        int count=large?100000:1000;
        string file=Path.Combine(dir,"prices.xml");
        string body=new('a',5400);
        void Generate(int percent)
        {
            using var w=new StreamWriter(file,false,new UTF8Encoding(false),131072);
            w.Write("<feed>");
            for(int i=0;i<count;i++)
            {
                // One replacement and a swap are included in the changed part.
                int id=percent>0 && i==0?count:percent>0 && i is 1 or 2?3-i:i;
                int price=percent>0 && id%100<percent?2:1;
                w.Write(FormattableString.Invariant($"<r code='{id:D8}'><price>{price}</price><name>series model {id:D8}</name>"));
                for(int j=0;j<16;j++) w.Write(FormattableString.Invariant($"<v>component {j} item {id:D8}</v>"));
                w.Write("<body>");w.Write(body);w.Write("</body></r>");
            }
            w.Write("</feed>");
        }
        var catalog=new FeedCatalog(Path.Combine(dir,"catalog"));
        var feed=resume ? catalog.Load(catalog.Select(all:true).Single()).Definition :
            new Feed(Guid.NewGuid(),"prices",[new(Guid.NewGuid(),SourceKind.File,file)],[]);
        That(feed.Sources.Single().Location==file && feed.Name=="prices","owned qualification source");
        if(!resume) catalog.SaveFeed(feed);
        var acquirer=new FeedAcquirer(catalog,worker,new(){Total=TimeSpan.FromHours(2),WorkerTime=TimeSpan.FromHours(1)});
        var index=new FeedIndex(catalog,worker);
        var def=new IndexDefinition(IndexMode.Selective,IndexBench.RowPath,[IndexBench.CodePath,
            IndexBench.RowPath+"/Element:0:5:price",IndexBench.RowPath+"/Element:0:4:name",IndexBench.RowPath+"/Element:0:1:v"],Trigram:true);
        var budget=new IndexBudgets{Idle=TimeSpan.FromMinutes(10),ConsumerWait=TimeSpan.FromMinutes(10)};
        var time=Stopwatch.StartNew();
        long xmlBytes=0;
        Guid baseline;
        if(resume)
        {
            baseline=catalog.ActiveGeneration(feed.Id)??throw new InvalidOperationException("Missing qualified baseline");
            var status=catalog.GenerationHistory(feed.Id).Single(g=>g.Identity.GenerationId==baseline);
            That(large && File.Exists(file) && new FileInfo(file).Length==600400013 && status.Records==count+1 &&
                status.Values==19L*count && status.Algorithm==2,"qualified baseline");
            xmlBytes=new FileInfo(file).Length;
            catalog.RecoverIndex();
        }
        else
        {
            Generate(0);
            var receipt=await acquirer.AcquireAsync(feed.Id);
            xmlBytes=receipt.Bytes;
            double baselineAcquisition=time.Elapsed.TotalMilliseconds;
            time.Restart();
            var complete=await index.BuildAsync(feed.Id,def,budget);
            double baselineMs=time.Elapsed.TotalMilliseconds;
            time.Restart();
            catalog.ActivateGeneration(complete.Identity,null);
            baseline=complete.Identity.GenerationId;
            Output("full",0,complete,baselineMs,baselineAcquisition,time.Elapsed.TotalMilliseconds,0,[]);
        }
        if(!large)
        {
            await using var scheduler=await UpdateScheduler.OpenAsync(catalog.Root,worker);
            catalog.SaveUpdatePolicy(feed.Id,new(def));
            time.Restart();
            var skipped=await scheduler.Enqueue(new([feed.Id]),UpdateOperation.IfChanged).Single().Completion;
            That(skipped.Strategy==UpdateStrategy.Skip && skipped.WireBytes==0,"identical qualification fixture skips index");
            Console.WriteLine(JsonSerializer.Serialize(new {strategy="skip",percent=0,count,xml=xmlBytes,skipped.AcquireMs,
                totalMs=time.Elapsed.TotalMilliseconds,written=0,skipped.WireBytes}));
        }
        using var search=catalog.OpenSearch(new([feed.Id]),lifetime:TimeSpan.FromHours(4));
        foreach(int percent in large?new[]{1}:new[]{1,10,50,100})
        {
            Generate(percent);
            time.Restart();
            await acquirer.AcquireAsync(feed.Id);
            double acquire=time.Elapsed.TotalMilliseconds;
            time.Restart();
            var build=index.BuildAsync(feed.Id,def,budget,reuseGeneration:baseline);
            var queries=new List<double>();
            while(!build.IsCompleted)
            {
                var query=Stopwatch.StartNew();
                That(search.Query("00000002").Next().Count==1,"search while writing");
                queries.Add(query.Elapsed.TotalMilliseconds);
                await Task.WhenAny(build,Task.Delay(large?1000:250));
            }
            var result=await build;
            double buildMs=time.Elapsed.TotalMilliseconds;
            That(result.Changes.Unchanged>0 && (percent==100 || result.Changes.WrittenValues<result.Extraction.Values),"actual body reuse");
            time.Restart();
            catalog.ActivateGeneration(result.Identity,baseline);
            double activation=time.Elapsed.TotalMilliseconds;
            double cleanup=0;
            if(!large && percent!=100)
            {
                Generate(0);
                await acquirer.AcquireAsync(feed.Id);
                var restored=await index.BuildAsync(feed.Id,def,budget,reuseGeneration:result.Identity.GenerationId);
                catalog.ActivateGeneration(restored.Identity,result.Identity.GenerationId);
                baseline=restored.Identity.GenerationId;
                time.Restart();
                catalog.DeleteGeneration(result.Identity.GenerationId);
                cleanup=time.Elapsed.TotalMilliseconds;
            }
            Output("incremental",percent,result,buildMs,acquire,activation,cleanup,queries);
        }
        void Output(string strategy,int percent,GenerationReport r,double build,double acquireMs,double activate,double cleanup,List<double> queries)
        {
            queries.Sort();
            Console.WriteLine(JsonSerializer.Serialize(new {strategy,percent,count,xml=xmlBytes,acquireMs,buildMs=build,
                totalMs=acquireMs+build+activate,activateMs=activate,cleanupMs=cleanup,r.Changes,r.WireBytes,r.UsedGrowthBytes,
                r.PeakWalBytes,r.Extraction.WorkerPeakBytes,hostPeak=Process.GetCurrentProcess().PeakWorkingSet64,
                queries=queries.Count,searchP95=queries.Count==0?0:queries[(int)Math.Ceiling(queries.Count*.95)-1]}));
        }
    }
}
