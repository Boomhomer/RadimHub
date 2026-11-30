using RadimHub.XmlFeeds;
using static Checks;

internal static partial class HistoryChecks
{
    internal static async Task HardenAnalytics(string root,WorkerClient worker)
    {
        That(HistoryChartScale.Position(decimal.MaxValue-1,decimal.MaxValue-2,decimal.MaxValue)==.5,
            "large neighboring decimal values retain their relative position");
        That(HistoryChartScale.Position(0,decimal.MinValue,decimal.MaxValue)==.5,
            "range exceeding decimal subtraction is safe");
        That(HistoryChartScale.Position(-2,-3,-1)==.5 && HistoryChartScale.Position(-1,-3,-1)==1 &&
            HistoryChartScale.Position(-3,-3,-1)==0 && HistoryChartScale.Position(-2,-2,-2)==.5,
            "negative values, endpoints and constant series");
        That(HistoryChartScale.Position(.0000000000000000000000000001m,0,.0000000000000000000000000002m)==.5,
            "smallest decimal difference remains visible");
        var f=new Fixture(root,worker);
        var first=await f.Add(Xml(Item("000042",""),Item("002","Druhý")));
        var options=new HistoryValueOptions([f.Id("name")]);
        var filled=await f.Add(Xml(Item("000042","Doplněno"),Item("002","Druhý")),reuse:true);
        await using(var values=f.Catalog.CompareHistory(f.Pair(first,filled) with {Values=options}))
            CheckCauses(f.Catalog.ReadSemanticSchema().Fields.Single(x=>x.Id==f.Id("name")),
                values.ReadChanges(values.ReadPage(new(Identity:"000042")).Rows.Single().Cursor).Single());
        var second=await f.Add(Xml(Item("000042","Doplněno"),"<r><n>Bez identity</n></r>"),reuse:true);
        await using(var run=f.Catalog.CompareHistory(f.Pair(first,second) with {Values=options}))
        {
            That(run.Summary is {BeforeRecords:2,AfterRecords:2,LowerBound:true,Net:null,
                Evidence:{ComputationComplete:true,InputsComplete:true,GenerationsAvailable:true,
                    IdentityCoverageComplete:false,MappingCompatible:true,ResultsComplete:true}},
                "finished computation and exact scanned counts do not imply full identity coverage");
            var row=run.ReadPage(new(Identity:"000042")).Rows.Single();
            That(row is {Identity:"000042",Complete:false} && run.ReadMembers(row.Cursor).Rows.Count==2 &&
                run.ReadPage(new(HistoryComparisonState.Unverified)).Rows.Count==run.Summary.Unverified,
                "available group evidence survives missing identifiers; filters agree without overstating uniqueness");
        }
        var uncovered=await f.Add(Xml(Item("000042","Neindexovaný klíč")),fields:[f.Id("name")]);
        await using(var run=f.Catalog.CompareHistory(f.Pair(first,uncovered)))
            That(run.Summary is {LowerBound:true,Evidence:{ComputationComplete:true,InputsComplete:true,
                IdentityCoverageComplete:false,MappingCompatible:false}} && !run.Sources[1].Complete,
                "unindexed identity is incomplete even after exhausting the index");
        var ambiguous=await f.Add(Xml(Item("000042","Více klíčů","<e>002</e>"),
            Item(new string('x',9000),"Omezený klíč")));
        await using(var run=f.Catalog.CompareHistory(f.Pair(first,ambiguous)))
            That(run.Summary.LowerBound && run.Summary.Unusable==2 && run.Sources[1].Ambiguous==1 &&
                run.Sources[1].Limited==1,"ambiguous and truncated identities prevent complete supplier totals");
        await using(var limited=HistorySession.Run(f.Catalog,f.Pair(first,second),null,default,new(Records:1)))
            That(limited.Summary is {LowerBound:true,Evidence:{ComputationComplete:false,InputsComplete:false}},
                "budget exhaustion is distinct from identity coverage");
        // An acquisition without an index is a timeline gap, not damage to the available pair.
        await f.Acquire(Xml(Item("different","Bez indexu")));
        var complete=await f.Add(Xml(Item("000042","Úplný")),reuse:false);
        await using(var run=f.Catalog.CompareHistory(f.Pair(first,complete)))
            That(run.Summary is {LowerBound:false,Evidence:{Complete:true}},"unrelated history gap does not degrade available indexes");
        That((long)f.Catalog.Use(s=>s.One("SELECT count(*) FROM GenerationPins"),false)! == 0,"hardening releases pins");
        Console.WriteLine("PASS G3 hardening: evidence dimensions, retained group, filters, empty/missing causes, incomplete proof, mapping and exact chart scale");
    }
}
