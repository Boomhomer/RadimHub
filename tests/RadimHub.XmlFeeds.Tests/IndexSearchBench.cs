using System.Diagnostics;
using System.Text.Json;
using RadimHub.XmlFeeds;
using static Checks;

internal static partial class IndexBench
{
    internal static void Distribution(string root)
    {
        var open=Stopwatch.StartNew();
        var catalog=new FeedCatalog(Path.Combine(root,"catalog"));
        double catalogOpenMs=open.Elapsed.TotalMilliseconds;
        open.Restart();
        using var session=catalog.OpenSearch(new([FeedId]));
        var series=new Dictionary<string,object>{{"catalogOpenMs",catalogOpenMs},{"pinMs",open.Elapsed.TotalMilliseconds}};
        foreach(var (name,mode,text,expected) in new[]{
            ("emptyExact",MatchMode.Exact,"",0),
            ("missing",MatchMode.Exact,"no-such-code",0),
            ("identifierPrefix",MatchMode.Prefix,"00000",25),
            ("wordPrefix",MatchMode.WordPrefix,"model00000",25),
            ("commonPhrase",MatchMode.Phrase,"česká řada",25)})
        {
            var entries=new List<object>();
            for(int i=0;i<3;i++)
            {
                var watch=Stopwatch.StartNew();
                try
                {
                    var hits=session.Query(text,new(mode,false,25,25,TimeSpan.FromSeconds(15),
                        mode==MatchMode.WordPrefix?SearchOrder.ValueId:SearchOrder.Relevance)).Next();
                    if(mode==MatchMode.WordPrefix) That(hits.Select(h=>h.ValueId).SequenceEqual(hits.Select(h=>h.ValueId).Order()),"stable value order");
                    That(hits.Count==expected,"distribution "+name);
                    entries.Add(new {ms=watch.Elapsed.TotalMilliseconds,completed=true});
                }
                catch(TimeoutException) {entries.Add(new {ms=watch.Elapsed.TotalMilliseconds,completed=false});}
            }
            series[name]=entries;
        }
        var output=JsonSerializer.Serialize(series);
        File.WriteAllText(Path.Combine(root,"distribution.json"),output);
        Console.WriteLine(output);
    }
    internal static void Search(string root)
    {
        var catalog=new FeedCatalog(Path.Combine(root,"catalog"));
        using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"build.json")));
        int count=doc.RootElement.GetProperty("count").GetInt32();
        var identity=doc.RootElement.GetProperty("result").GetProperty("Identity").Deserialize<GenerationIdentity>()!;
        using var session=catalog.OpenSearch(new([FeedId]));
        var samples=new Dictionary<string,object>();
        void Measure(string name,int repetitions,Action<int> action)
        {
            var ms=new double[repetitions];
            for(int i=0;i<repetitions;i++)
            {
                var start=Stopwatch.GetTimestamp();
                action(i);
                ms[i]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            var warm=ms.Skip(1).Order().ToArray();
            samples.Add(name,new {first=ms[0],median=(warm[(warm.Length-1)/2]+warm[warm.Length/2])/2,p95=warm[(int)Math.Ceiling(.95*warm.Length)-1],ms});
        }
        int Position(int i)=>i switch {0=>0,1=>count/2,2=>count-1,_=>(int)(i*7919L%count)};
        Measure("exact",27,i=>{
            var code=Position(i).ToString("D8");
            That(session.Query(code).Next().Single().Value==code,"exact");
        });
        Measure("fulltext",27,i=>{
            string term="model"+Position(i).ToString("D8");
            That(session.Query("ceska "+term,new(MatchMode.Words,false)).Next().Single().Value.Contains(term),"FTS");
        });
        Measure("detail",27,i=>{
            var detail=session.OpenDetail(identity,Position(i)+1);
            That(detail.Events.Any(e=>e.Text==Position(i).ToString("D8")),"detail identity");
        });
        foreach(int n in new[]{100,1000,10000})
            Measure("bulk"+n,7,i=>{
                string[] inputs=Enumerable.Range(i,n).Select(k=>(k*79L%count).ToString("D8")).ToArray();
                var result=session.Bulk(inputs,timeout:TimeSpan.FromMinutes(3));
                That(result.Complete && result.Items.Count==n && result.Items.All(v=>v.Matches==1),"bulk");
            });
        var output=JsonSerializer.Serialize(samples);
        File.WriteAllText(Path.Combine(root,"search.json"),output);
        Console.WriteLine(output);
    }
}
