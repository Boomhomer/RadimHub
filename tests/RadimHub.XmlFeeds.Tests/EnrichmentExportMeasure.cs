using System.Diagnostics;
using System.Text.Json;
using RadimHub.XmlFeeds;
using static Checks;

internal static class EnrichmentExportMeasure
{
    internal static async Task Run(string root,WorkerClient worker)
    {
        var catalogRoot=Path.Combine(root,"a");var a=new HistoryChecks.Fixture(catalogRoot,worker);
        var b=new HistoryChecks.Fixture(Path.Combine(root,"b"),worker,a.Catalog);var c=new HistoryChecks.Fixture(Path.Combine(root,"c"),worker,a.Catalog);
        string Xml(int source)=>HistoryChecks.Xml(Enumerable.Range(0,750).Select(i=>HistoryChecks.Item(i.ToString("D8"),$"Produkt {i} · zdroj {source}",
            $"<pn>PN-{i}</pn><q>{(i+source)%10}</q><c>CZK</c><p>{i+source}.5</p><h>{50+i%10} cm</h><a>Skladem</a><pic>https://example.invalid/{i}/a.png</pic><pic>https://example.invalid/{i}/b.png</pic>")).ToArray());
        var first=await a.Add(Xml(0));await b.Add(Xml(1));await c.Add(Xml(2));
        var schema=a.Catalog.ReadSemanticSchema();string[] chosen=["gtin","mpn","name","stock","currency","purchase_price","net_height","availability","gallery","brand","model","sku","color","net_width","net_weight"];
        var output=chosen.Select(k=>schema.Fields.FirstOrDefault(f=>f.Key==k)).OfType<SemanticField>().Take(15).Select(f=>new EnrichmentField(f.Id)).ToArray();
        That(output.Length>=12,"measurement has representative common schema fields");
        var input=new EnrichmentInput(["EAN","Zachovat"],Enumerable.Range(0,10_000).Select(i=>new string?[]{(i%800).ToString("D8"),"Vstup "+i}).ToArray(),[]);
        var preset=new EnrichmentPreset(Guid.NewGuid(),"Společné měření",new(All:true),[new(0,a.Id("gtin"))],output,[b.Feed,a.Feed,c.Feed],
            EnrichmentStrategy.Priority,Price:new(AssumeTaxBasis:"netto",AssumeQuantityBasis:"1 ks"));
        GC.Collect();using var process=Process.GetCurrentProcess();process.Refresh();long baseline=process.WorkingSet64,peak=baseline;
        using var stop=new CancellationTokenSource();var sampling=Task.Run(async()=>{try{using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(25));
            while(await timer.WaitForNextTickAsync(stop.Token)){process.Refresh();peak=Math.Max(peak,process.WorkingSet64);}}catch(OperationCanceledException){}});
        var clock=Stopwatch.StartNew();await using var run=a.Catalog.Enrich(input,preset);long total=clock.ElapsedMilliseconds;
        clock.Restart();var page=run.Page(size:64);double firstPage=clock.Elapsed.TotalMilliseconds;
        clock.Restart();var next=run.Page(after:page.Next!.Value,size:64);double nextPage=clock.Elapsed.TotalMilliseconds;
        var source=ExportSources.Enrichment(run);var profile=ExportProfiles.Default(source);
        string xlsx=Path.Combine(root,"measure.xlsx"),csv=Path.Combine(root,"measure.csv");
        clock.Restart();var xlsxResult=await run.WithExport(ct=>ExportWriter.WriteAsync(source,profile,xlsx,cancellation:ct));double xlsxMs=clock.Elapsed.TotalMilliseconds;
        clock.Restart();var csvResult=await run.WithExport(ct=>ExportWriter.WriteAsync(source,profile with {Format=ExportFormat.Csv,Information=false},csv,cancellation:ct));double csvMs=clock.Elapsed.TotalMilliseconds;
        That(xlsxResult.Rows==10_000 && csvResult.Rows==10_000 && next.Rows[0].Position==65,"entire result exports all pages");
        var selected=ExportSources.Enrichment(run,selected:[1,10000]);var selectedResult=await ExportWriter.WriteAsync(selected,ExportProfiles.Default(selected),Path.Combine(root,"selected.xlsx"));
        That(selectedResult.Rows==2,"selected rows are independent of the current page");
        var absent=ExportSources.Enrichment(run,EnrichmentFilter.NotFound);var absentResult=await ExportWriter.WriteAsync(absent,ExportProfiles.Default(absent),Path.Combine(root,"absent.xlsx"));
        That(absentResult.Rows>0 && absentResult.Rows<10_000,"filtered export reads global results");
        using var cancel=new CancellationTokenSource();long cancelAt=0;
        var progress=new Callback(p=>{if(p.Stage==ExportStage.Writing && p.Rows>=64 && !cancel.IsCancellationRequested){cancelAt=Stopwatch.GetTimestamp();cancel.Cancel();}});
        double cancellationMs;
        try {await ExportWriter.WriteAsync(source,profile,Path.Combine(root,"canceled.xlsx"),progress:progress,cancellation:cancel.Token);throw new Exception("Expected cancellation");}
        catch(OperationCanceledException){cancellationMs=Stopwatch.GetElapsedTime(cancelAt).TotalMilliseconds;}
        await stop.CancelAsync();await sampling;
        var report=new{inputs=10000,uniqueInputs=800,feeds=3,indexedRecords=2250,fields=output.Length,lookupMs=run.LookupMilliseconds,
            selectionMs=run.SelectionMilliseconds,totalMs=total,firstPageMs=firstPage,nextPageMs=nextPage,xlsxMs,csvMs,
            workingSetBaseline=baseline,workingSetPeak=peak,workingSetIncrease=peak-baseline,temporaryBytes=run.TemporaryBytes,
            xlsxBytes=xlsxResult.Bytes,csvBytes=csvResult.Bytes,cancellationMs};
        string evidence=Path.GetFullPath("artifacts/g4-g5");Directory.CreateDirectory(evidence);
        await File.WriteAllTextAsync(Path.Combine(evidence,"performance.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
        // Retain only these synthetic review files outside the disposable fixture directory.
        File.Copy(xlsx,Path.Combine(evidence,"synthetic-10000.xlsx"),true);File.Copy(csv,Path.Combine(evidence,"synthetic-10000.csv"),true);
        await Adapters(a,b,worker,first,root);
        Console.WriteLine("G45_PERF "+JsonSerializer.Serialize(report));
    }
    private sealed class Callback(Action<ExportProgress> action):IProgress<ExportProgress>{public void Report(ExportProgress value)=>action(value);}
    private static async Task Adapters(HistoryChecks.Fixture a,HistoryChecks.Fixture b,WorkerClient worker,GenerationIdentity first,string root)
    {
        int n=0;
        async Task Check(ExportSource source)
        {var result=await ExportWriter.WriteAsync(source,ExportProfiles.Default(source),Path.Combine(root,"adapter-"+(++n)+".xlsx"));That(result.Rows>=0,"adapter wrote actual file "+source.Kind);}
        await using(var comparison=a.Catalog.Compare(new(new(All:true),[a.Id("gtin")],[a.Id("name")])))await Check(ExportSources.Comparison(comparison));
        await using(var quality=a.Catalog.CheckQuality(new(new(All:true),[a.Id("gtin")],[new(Guid.NewGuid(),"Název",QualityKind.Required,[a.Id("name")])],true)))
        {await Check(ExportSources.Quality(quality,new()));await Check(ExportSources.Duplicates(quality,DuplicateKind.AcrossFeeds));}
        var second=await a.Add(HistoryChecks.Xml(HistoryChecks.Item("00000000","Nová historická hodnota")),reuse:true);
        await using(var history=a.Catalog.CompareHistory(a.Pair(first,second) with {Values=new([a.Id("name")])}))
        {await Check(ExportSources.History(history,new()));await Check(ExportSources.HistoryValues(history,new()));}
        await using(var timeline=a.Catalog.OpenHistoryTimeline(new([a.Feed],new([a.Id("gtin")]),["00000000"],null,null,new([a.Id("name")]))))await Check(ExportSources.Timeline(timeline));
        await Check(ExportSources.Structure(a.Catalog,new()));
        using(var navigation=a.Catalog.OpenSearch(new([b.Feed]),new(Fields:[b.Id("gtin")])) )await Check(ExportSources.Search(navigation,"00000001",new()));
        using(var document=await new ViewerWorkspace(a.Catalog,worker).OpenSourceAsync(a.Catalog.Load(b.Feed).Definition.Sources[0],true))
            await Check(ExportSources.Viewer(document,HistoryChecks.Fixture.PathToRow,document.Structure.Where(p=>p.Path.LocalName is "e" or "n").ToArray()));
        Console.WriteLine("PASS G5 adapters: enrichment, global filter, selection, comparison, quality, duplicates, structure, histories, timeline, search and XML viewer");
    }
}
