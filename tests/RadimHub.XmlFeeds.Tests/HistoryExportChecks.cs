using RadimHub.XmlFeeds;
using static Checks;

internal static partial class HistoryChecks
{
    internal static async Task VerifyExportEvidence(string root,WorkerClient worker)
    {
        var fixture=new Fixture(Path.Combine(root,"history"),worker);
        Guid name=fixture.Id("name"),stock=fixture.Id("stock"),height=fixture.Id("net_height"),gallery=fixture.Id("gallery"),
            brand=fixture.Id("brand"),availability=fixture.Id("availability"),price=fixture.Id("purchase_price"),gtin=fixture.Id("gtin");
        string XmlVersion(string title,string currency,string galleryText)=>
            Xml(Item("000042",title,$"<q>0</q><h>50 cm</h><pic>{galleryText}</pic><p>10</p><c>{currency}</c>"),
                Item("OTHER","Unchanged","<a>Store</a>"));
        var before=await fixture.Add(XmlVersion("","CZK","short"));
        await fixture.Acquire(XmlVersion("Gap","CZK","short"));
        var after=await fixture.Add(XmlVersion("Set","EUR",new string('x',6000)),reuse:true);
        fixture.Catalog.Use(session=>
        {
            session.Exec("""
                UPDATE IndexedValues SET unit=json_set(unit,'$.Conversion.Origin',3)
                WHERE field=$p0 AND interpreted=1 AND g=(SELECT g FROM FeedGenerations WHERE id=$p1)
                """,height.ToString(),after.GenerationId.ToString());
            return true;
        });
        var options=new HistoryValueOptions([name,stock,height,gallery,brand,availability,price],AllowAssumedUnits:true,
            Price:new(AssumeTaxBasis:"netto",AssumeQuantityBasis:"1 ks"));
        await using var pair=fixture.Catalog.CompareHistory(fixture.Pair(before,after) with {Values=options});
        var filter=new HistoryFilter(Identity:"000042");
        var source=ExportSources.HistoryValues(pair,filter);
        var rows=await Collect(source);
        var schema=fixture.Catalog.ReadSemanticSchema().Fields.ToDictionary(f=>f.Id);
        ExportRecord Field(Guid id)=>rows.Single(r=>r.Values["field"].Text==schema[id].Name);
        That(Field(name).Values["before"].OriginalDiagnostic!.Contains("OriginalCoverage=Empty",StringComparison.Ordinal) &&
            Field(name).Values["cause"].Text=="Source","documented empty and historical cause remain explicit");
        That(Field(stock).Values["before"].Values!.SequenceEqual(["0"]) &&
            Field(availability).Values["before"].Diagnostic!.Contains("InterpretedCoverage=Missing",StringComparison.Ordinal),
            "zero is distinct from a documented missing value");
        That(Field(gallery).Values["after"].OriginalDiagnostic!.Contains("Truncated",StringComparison.Ordinal) &&
            Field(brand).Values["after"].Diagnostic!.Contains("FieldCoverage=Unmapped",StringComparison.Ordinal),
            "shortened values and non-indexed fields are distinguishable");
        That(Field(height).Values["after"].Diagnostic!.Contains("Conditional",StringComparison.Ordinal) &&
            Field(price).Values["before"].Diagnostic!.Contains("PriceBasis=CZK",StringComparison.Ordinal) &&
            Field(price).Values["after"].Diagnostic!.Contains("PriceBasis=EUR",StringComparison.Ordinal),
            "assumed unit and incompatible price bases are exported");
        var changes=await Collect(ExportSources.HistoryValues(pair,filter with {ChangesOnly=true}));
        That(changes.Count==1 && changes[0].Values["field"].Text==schema[name].Name,"changes-only exports changed fields rather than unchanged siblings");
        var uncertain=await Collect(ExportSources.HistoryValues(pair,filter with {UncertainOnly=true}));
        That(uncertain.Any(row=>row.Values["field"].Text==schema[gallery].Name) && uncertain.All(row=>row.Values["field"].Text!=schema[stock].Name),
            "uncertain-only exports uncertain fields");
        var profile=ExportProfiles.Default(source) with {Format=ExportFormat.Csv,Information=false,
            Fields=ExportProfiles.Default(source).Fields.Select(f=>f.Id is "before" or "after"?f with {Raw=true}:f).ToArray()};
        string path=Path.Combine(root,"history-evidence.csv");
        await ExportWriter.WriteAsync(source,profile,path);
        var table=TabularInput.Read(await File.ReadAllTextAsync(path),';',true);
        That(table.Rows.Any(r=>r[^1]!.Contains("OriginalCoverage=Truncated",StringComparison.Ordinal)) &&
            table.Rows.All(r=>!r[^1]!.Contains("InterpretedCoverage=",StringComparison.Ordinal)) &&
            !table.Headers.Contains("Provenance (JSON)"),"written raw CSV carries historical diagnostics without optional provenance");
        await using var timeline=fixture.Catalog.OpenHistoryTimeline(new([fixture.Feed],new([gtin]),["000042"],null,null,options));
        var points=await Collect(ExportSources.Timeline(timeline));
        That(points.Any(p=>p.Diagnostic=="MissingIndex") &&
            points.Any(p=>p.Values["value"].Diagnostic?.Contains("Truncated",StringComparison.Ordinal)==true),
            "timeline preserves gaps and evidence on observed fields");
        Console.WriteLine("PASS historical export evidence: zero, empty, absent field, truncation, unindexed field, price, unit, gap and value filters");

        static async Task<List<ExportRecord>> Collect(ExportSource source)
        {
            var result=new List<ExportRecord>();
            await foreach(var row in source.Read(default)) result.Add(row);
            return result;
        }
    }
}
