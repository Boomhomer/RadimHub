using System.Diagnostics;
using System.Text.Json;
using RadimHub.XmlFeeds;
using static Checks;

internal static class EnrichmentHardening
{
    internal static async Task Run(string root,WorkerClient worker)
    {
        var first=new HistoryChecks.Fixture(Path.Combine(root,"target"),worker);
        var second=new HistoryChecks.Fixture(Path.Combine(root,"other"),worker,first.Catalog);
        var gtin=first.Id("gtin");
        var mpn=first.Id("mpn");
        var gallery=first.Id("gallery");
        var name=first.Id("name");
        string Item(string id,string title,string part="PN-01",string image="a.png",string extra="")=>
            HistoryChecks.Item(id,title,$"<pn>{part}</pn><pic>{image}</pic>"+extra);
        string sample=HistoryChecks.Xml(Item("000042","Původní záznam",extra:"<e>000042</e>"),
            Item("000042","Stejné EAN, jiné PN","PN-02"),Item("DUP","První"),Item("DUP","Druhý"),
            Item("AMB","Nejednoznačný",extra:"<e>OTHER</e>"),Item(" Case-01 ","Mezery a velikost"));
        var old=await first.Add(sample);
        var receipt=await first.Acquire(sample.Replace("</feed>",Item("NEW","Nový")+"</feed>",StringComparison.Ordinal));
        var indexed=await new FeedIndex(first.Catalog,worker).BuildAsync(first.Feed,first.Definition!,reuseGeneration:old.GenerationId);
        That(indexed.Changes.Unchanged>0 && indexed.Identity.AcquisitionId==receipt,"incremental fixture shares actual index bodies");
        first.Catalog.ActivateGeneration(indexed.Identity,old.GenerationId);
        await second.Add(HistoryChecks.Xml(Item("000042","Druhý zdroj",image:"b.png"),Item("SAME","Shoda",image:"a.png")));

        const int filler=250_001;
        var generation=first.Catalog.ReadGeneration(first.Feed,indexed.Identity.GenerationId)!;
        first.Catalog.Use(s=>
        {
            // Inflate only this disposable fixture. Existing products now have generation
            // ordinals above the old scan limit and still reference their original bodies.
            s.Exec("UPDATE Records SET ordinal=ordinal+$p0,occurrence=occurrence+$p0 WHERE g=$p1",filler,generation.Sequence);
            s.Exec("""
                WITH RECURSIVE seq(n) AS (VALUES(1) UNION ALL SELECT n+1 FROM seq WHERE n<$p0)
                INSERT INTO IndexBodies(g,ordinal,path,occurrence,detail,limited)
                SELECT $p1,n+1000000,$p2,n+1000000,X'',0 FROM seq
                """,filler,generation.Sequence,PathId());
            s.Exec("""
                INSERT INTO Records(g,ordinal,path,occurrence,bodyG,bodyOrdinal)
                SELECT g,ordinal-1000000,path,occurrence-1000000,g,ordinal FROM IndexBodies
                WHERE g=$p0 AND ordinal BETWEEN 1000001 AND 1000000+$p1
                """,generation.Sequence,filler);
            s.Exec("""
                INSERT INTO IndexedValues(g,ordinal,path,field,category,interpreted,text,folded)
                SELECT g,bodyOrdinal,$p1,$p2,'gtin',0,'FILL-'||ordinal,'FILL-'||ordinal FROM Records WHERE g=$p0 AND ordinal<=$p3
                """,generation.Sequence,PathId(),gtin.ToString(),filler);
            s.Exec("UPDATE FeedGenerations SET records=(SELECT count(*) FROM Records WHERE g=$p0) WHERE g=$p0",generation.Sequence);
            return true;

            long PathId()=>(long)s.One("SELECT path FROM StructurePaths WHERE g=$p0 AND canonical=$p1",
                generation.Sequence,HistoryChecks.Fixture.PathToRow)!;
        });
        var preset=new EnrichmentPreset(Guid.NewGuid(),"G4.1",new([first.Feed]),[new(0,gtin),new(1,mpn)],[new(name)],[first.Feed]);
        var input=new EnrichmentInput(["EAN","PN"],[["000042","PN-01"],["000042","PN-01"],["000042","PN-02"],["42","PN-01"],
            ["000042","pn-01"],["DUP","PN-01"],["AMB","PN-01"]],[]);
        var watch=Stopwatch.StartNew();
        await using(var run=first.Catalog.Enrich(input,preset))
        {
            var rows=run.Page().Rows;
            That(rows[0] is {Status:EnrichmentStatus.Found,Complete:true,Records:1} && rows[0].Cells[0].Selected?.Record.Ordinal>250_000,
                "composite exact search finds a reused body beyond 250,000 despite incompatible stored key and repeated EAN");
            That(rows[0].Cells[0].Values.SequenceEqual(["Původní záznam"]) && rows[2].Cells[0].Values.SequenceEqual(["Stejné EAN, jiné PN"]),
                "all composite components refer to the same physical record");
            That(rows[3].Status==EnrichmentStatus.NotFound && rows[4].Status==EnrichmentStatus.NotFound &&
                rows[5].Status==EnrichmentStatus.Ambiguous && rows[6].Status==EnrichmentStatus.Ambiguous,
                "confirmed absence, exact casing, duplicates and multi-identity evidence");
            That(run.CandidatesRead==5 && run.FallbackRecordsRead==0 && run.Candidates(rows[6].Key,name).Length==1,
                "only actual candidate bodies were read and ambiguous evidence remains inspectable");
            run.Edit(1,name,entered:"Ruční");
            That(run.Page().Rows[1].Cells[0].Values.SequenceEqual(["Původní záznam"]),"duplicate inputs keep independent overrides");
            run.Edit(1,name,reset:true);
            var metrics=new {catalogRecords=filler+7,uniqueQueries=6,run.CandidatesRead,run.FallbackRecordsRead,run.LookupMilliseconds,
                run.SelectionMilliseconds,totalMs=watch.Elapsed.TotalMilliseconds,run.TemporaryBytes,matchOrdinal=rows[0].Cells[0].Selected!.Record.Ordinal};
            Console.WriteLine("G41_MEASURE "+JsonSerializer.Serialize(metrics));
        }
        var duplicates=input with {Rows=[["DUP","PN-01"],["missing","PN-01"]]};
        await using(var run=EnrichmentSession.Run(first.Catalog,duplicates,preset,null,default,new(Candidates:1,BatchCandidates:1)))
        {
            var rows=run.Page().Rows;
            That(run.Limit=="Candidates" && rows[0] is {Status:EnrichmentStatus.Found,Complete:false,Records:1} &&
                rows[0].Evidence is [{Evidence:EnrichmentIdentityEvidence.PresentUnverified}] && rows[0].Cells[0].Selected==null &&
                rows[1].Status==EnrichmentStatus.Unverified,"budget preserves members without proving absence or uniqueness");
        }
        var small=input with {Rows=[["000042","PN-01"],["MISSING","PN-01"]]};
        await using(var fallback=EnrichmentSession.Run(first.Catalog,small,preset with {Trim=true,IgnoreCase=true},null,default,new(FallbackRecords:3)))
            That(fallback.Limit=="FallbackRecords" && fallback.Page().Rows.All(r=>r.Status==EnrichmentStatus.Unverified),
                "bounded normalized scan does not claim absence beyond its budget");
        await using(var complete=first.Catalog.Enrich(small with {Rows=[[" 000042 ","pn-01"]]},preset with {Scope=new([second.Feed]),Trim=true,IgnoreCase=true}))
            That(complete.Page().Rows.Single() is {Status:EnrichmentStatus.Found,Complete:true},"explicit trim and case rules verify exact normalized values");

        var strategies=small with {Rows=[["000042","PN-01"]]};
        var both=preset with {Scope=new([first.Feed,second.Feed]),Fields=[new(gallery,Union:true)],Priority=[first.Feed,second.Feed]};
        foreach(var strategy in Enum.GetValues<EnrichmentStrategy>())
        {
            await using var run=first.Catalog.Enrich(strategies,both with {Strategy=strategy});
            var row=run.Page().Rows.Single();
            var cell=row.Cells[0];
            That(cell.Conflict,"conflict remains visible for "+strategy);
            if(strategy==EnrichmentStrategy.Priority)
                That(cell.Contributors?.Select(c=>c.Record.Identity.FeedId).SequenceEqual([first.Feed,second.Feed])==true,"priority union preserves contributor provenance");
            else if(strategy==EnrichmentStrategy.SelectedSource)
                That(cell.Values.SequenceEqual(["a.png"]) && cell.Selected?.Record.Identity.FeedId==first.Feed && cell.Contributors==null,"selected source stays exclusive");
            else
                That(cell.Values.Length==0 && cell.Contributors==null,"union cannot override "+strategy);
            if(strategy==EnrichmentStrategy.ManualOnly)
            {
                var candidate=run.Candidates(row.Key,gallery).Single(c=>c.Record.Identity.FeedId==second.Feed);
                run.Edit(row.Position,gallery,candidate.Cursor);
                That(run.Page().Rows.Single().Cells[0].Values.SequenceEqual(["b.png"]),"manual mode preserves inspectable candidates");
                run.Edit(row.Position,gallery,reset:true);
                That(run.Page().Rows.Single().Cells[0].Values.Length==0,"reset restores manual-only strategy");
            }
        }
        await using(var restricted=first.Catalog.Enrich(strategies,both with {Strategy=EnrichmentStrategy.Priority,Priority=[second.Feed]}))
            That(restricted.Page().Rows.Single().Cells[0] is {Values:["b.png"],Contributors:null},"priority union cannot include an unlisted source");
        using var canceled=new CancellationTokenSource();
        var progress=new Callback(stage=>{if(stage==ComparisonStage.Identities)canceled.Cancel();});
        try {await using var _=first.Catalog.Enrich(input,preset,progress,canceled.Token);throw new Exception("Expected cancellation");}
        catch(OperationCanceledException) when(canceled.IsCancellationRequested) { }
        That((long)first.Catalog.Use(s=>s.One("SELECT count(*) FROM GenerationPins"),false)! == 0,"all generation pins are released");
        Console.WriteLine("PASS G4.1 indexed targets, composite originals, shared bodies, evidence, budgets, strategies and cancellation");
    }

    private sealed class Callback(Action<ComparisonStage> action):IProgress<ComparisonStage>
    {
        public void Report(ComparisonStage value)=>action(value);
    }
}
