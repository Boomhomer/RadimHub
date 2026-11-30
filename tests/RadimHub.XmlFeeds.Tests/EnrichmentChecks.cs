using RadimHub.XmlFeeds;
using static Checks;

internal static class EnrichmentChecks
{
    internal static async Task Run(string root,WorkerClient worker)
    {
        var a=new HistoryChecks.Fixture(Path.Combine(root,"a"),worker);
        var b=new HistoryChecks.Fixture(Path.Combine(root,"b"),worker,a.Catalog);
        await a.Add(HistoryChecks.Xml(HistoryChecks.Item("000042","Zdroj A","<pn>P-1</pn><q>0</q><h>50 cm</h><pic>a.png</pic>"),
            HistoryChecks.Item("dup","První"),HistoryChecks.Item("dup","Druhý")));
        await b.Add(HistoryChecks.Xml(HistoryChecks.Item("000042","Zdroj B","<pn>P-1</pn><q>0</q><h>500 mm</h><pic>b.png</pic>")));
        var name=a.Id("name");var stock=a.Id("stock");var height=a.Id("net_height");var gallery=a.Id("gallery");
        var input=TabularInput.Read("EAN\tVlastní\r\n000042\tpůvodní\r\n000042\t\"\"\r\ndup\tN/A\r\nmissing\t0\r\n\t");
        That(input.Rows[0][0]=="EAN","headers are explicit, never guessed");
        input=TabularInput.Read("EAN\tVlastní\r\n000042\tpůvodní\r\n000042\t\"\"\r\ndup\tN/A\r\nmissing\t0\r\n\t",header:true);
        That(input.Rows.Length==5 && input.Rows[0][0]=="000042" && input.Rows[1][1]=="" && input.Rows[4][1]==null,
            "input zeros, duplicate rows, quoted empty and absent cells survive parsing");
        var preset=new EnrichmentPreset(Guid.NewGuid(),"Test",new(All:true),[new(0,a.Id("gtin"))],
            [new(name),new(stock),new(height),new(gallery)], [b.Feed,a.Feed]);
        await using(var run=a.Catalog.Enrich(input,preset))
        {
            var page=run.Page();var first=page.Rows[0];
            That(first is {Position:1,Status:EnrichmentStatus.MultipleFeeds,Feeds:2} && first.Cells[0] is {Conflict:true,Values.Length:0},
                "conservative default keeps supplier conflicts visible without selecting");
            That(first.Cells[1].Values.SequenceEqual(["0"]) && first.Cells[2].Values.SequenceEqual(["0.5"]),
                "zero stock and physical equivalence use shared rules");
            That(page.Rows[1].Identity=="000042" && page.Rows[2].Status==EnrichmentStatus.Ambiguous &&
                page.Rows[3].Status==EnrichmentStatus.NotFound && page.Rows[4].Status==EnrichmentStatus.Empty,
                "order, duplicate, ambiguous, absent and empty input states");
            var candidates=run.Candidates(first.Key,name);
            var chosen=candidates.Single(c=>c.Record.Identity.FeedId==b.Feed);
            run.Edit(1,name,chosen.Cursor);
            That(run.Page(EnrichmentFilter.Manual).Rows.Single().Cells[0] is {Edit:EnrichmentEdit.Candidate,Conflict:true,Selected:not null},
                "manual candidate preserves provenance and conflict");
            run.Edit(1,name,entered:"Vlastní");
            That(run.Page().Rows[0].Cells[0] is {Edit:EnrichmentEdit.Entered,Selected:null},"manual entry never fabricates source provenance");
            run.Edit(1,name,reset:true);
            That(run.Page(EnrichmentFilter.Manual).Rows.Length==0 && run.Page().Rows[0].Cells[0].Values.Length==0,"reset restores automatic value");
            var old=run.RecordNavigation().Generations.ToArray();await a.Add(HistoryChecks.Xml(HistoryChecks.Item("000042","Nová generace")),reuse:true);
            That(old.SequenceEqual(run.RecordNavigation().Generations) && run.Candidates(first.Key,name).Any(c=>c.Original.Contains("Zdroj A")),
                "activation cannot redirect candidate or record detail");
            var summary=run.Summary();That(summary is {Inputs:5,UniqueIdentities:3,Found:2,NotFound:1,Ambiguous:1},"summary uses rows and unique identities separately");
        }
        var priority=preset with {Strategy=EnrichmentStrategy.Priority,Fields=[new(name,Priority:[a.Feed,b.Feed]),new(stock),
            new(gallery,Union:true,Deduplicate:true)]};
        // Current A is intentionally a different generation; use a fresh complete fixture for the large input.
        await a.Add(HistoryChecks.Xml(HistoryChecks.Item("000042","Priorita A","<q>0</q><pic>a.png</pic>")));
        var many=new EnrichmentInput(["EAN","Zachovat"],Enumerable.Range(0,10_000).Select(i=>new string?[]{"000042",i.ToString()}).ToArray(),[]);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        await using(var run=a.Catalog.Enrich(many,priority))
        {
            var first=run.Page(size:64);var next=run.Page(after:first.Next!.Value,size:64);
            That(first.Rows.Length==64 && next.Rows[0].Position==65 && first.Rows[0].Cells[0].Values.SequenceEqual(["Priorita A"]) &&
                first.Rows[0].Cells[0].Conflict && first.Rows[0].Cells[1].Selected?.Record.Identity.FeedId==b.Feed,
                "10k duplicate inputs retain paging, per-field override and global priority");
            That(first.Rows[0].Cells[2] is {Contributors.Length:2,Selected:null} && run.Summary().Inputs==10_000,
                "explicit union retains every contributor and all original input rows");
            Console.WriteLine($"ENRICHMENT_10K total_ms={clock.ElapsedMilliseconds} lookup_ms={run.LookupMilliseconds} selection_ms={run.SelectionMilliseconds} temporary_bytes={run.TemporaryBytes}");
        }
        var composite=priority with {Keys=[new(0,a.Id("gtin")),new(1,a.Id("mpn"))]};
        await using(var run=a.Catalog.Enrich(new(["EAN","PN"],[["000042","P-1"],["missing","P-1"]],[]),composite))
            That(run.Page().Rows[0] is {Complete:false,Status:EnrichmentStatus.Found} && run.Page().Rows[1].Status==EnrichmentStatus.Unverified,
                "missing composite key coverage preserves known matches but cannot prove absence");
        using var cancel=new CancellationTokenSource();cancel.Cancel();
        try {await using var run=a.Catalog.Enrich(many,priority,cancellation:cancel.Token);throw new Exception("Expected cancellation");}
        catch(OperationCanceledException) { }
        That((long)a.Catalog.Use(s=>s.One("SELECT count(*) FROM GenerationPins"),false)! == 0,"all enrichment pins released");
        Console.WriteLine("PASS G4 input, shared comparison, priorities, conflicts, manual provenance, 10k, paging, activation and cleanup");
    }
}
