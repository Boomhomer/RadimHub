using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;
using static HistoryChecks;

internal static class OmissionConsumerChecks
{
    internal static async Task Run(string root,WorkerClient worker)
    {
        var a=new Fixture(Path.Combine(root,"first"),worker);
        var b=new Fixture(Path.Combine(root,"other"),worker,a.Catalog);
        var catalog=a.Catalog;
        var schema=catalog.ReadSemanticSchema().Fields.ToDictionary(f=>f.Key);
        var gtin=a.Id("gtin");var gallery=a.Id("gallery");var description=a.Id("description");var name=a.Id("name");
        var plan=new MappingPlan(Fixture.PathToRow,new(),[Field("gtin","e"), Field("name","n"),
            Field("gallery","pic",Multiplicity.All,4),Field("description","d",Multiplicity.Join,4)]);
        const string baseline="<pic>A</pic><pic>B</pic><d>x</d><d>y</d>";
        const string overflow="<pic>A</pic><pic>too-long</pic><pic>B</pic><d>xx</d><d>yy</d>";
        Guid firstSnapshot=await a.Acquire(Xml(Item("000042","",baseline),"<r><e>000043</e></r>"));
        Guid secondSnapshot=await b.Acquire(Xml(Item("000042","",baseline),"<r><e>000043</e></r>"));
        var firstDefinition=await Configure(a,firstSnapshot);
        var secondDefinition=await Configure(b,secondSnapshot);
        var before=await Index(a,firstDefinition);
        await Index(b,secondDefinition);
        await a.Acquire(Xml(Item("000042","",overflow),"<r><e>000043</e></r>"));
        var after=await Index(a,firstDefinition,before, true);

        using(var search=catalog.OpenSearch(new([a.Feed]),new(Fields:[gtin])))
        {
            That(!search.HasOmissions,"omissions in other fields do not weaken identifier searches");
            var hit=search.Query("000042").Next().Single();var found=new SearchRecord(hit.Identity,hit.Ordinal);
            var missing=search.Query("000043").Next().Single();var absent=new SearchRecord(missing.Identity,missing.Ordinal);
            var page=search.Project([found,absent],[description,gallery,name]);
            That(page.Omissions.Single(o=>o.Field==description).Evidence.Single() is {Stage:OverflowStage.Join,Maximum:6,Limit:4} &&
                page.Omissions.Single(o=>o.Field==gallery).Evidence.Single() is {Stage:OverflowStage.Source,Maximum:8,Limit:4} &&
                page.Rows.Where(v=>v.Record==found && v.Field==gallery).Select(v=>v.Text).SequenceEqual(["A","B"]) &&
                page.Rows.Single(v=>v.Record==found && v.Field==name).Text=="" && page.Rows.All(v=>v.Record!=absent || v.Field!=name),
                "batch projection distinguishes omitted, empty and missing");
            var detail=search.RecordValues(found);
            That(detail.Rows.Where(v=>v.Field==gallery && v.Interpreted).Select(v=>v.Text).SequenceEqual(["A","B"]) &&
                detail.Rows.Where(v=>v.Field==description && !v.Interpreted).Select(v=>v.Text).SequenceEqual(["xx","yy"]) &&
                detail.Rows.All(v=>v.Field!=description || !v.Interpreted),"detail keeps ordered retained values and Join originals");
        }
        using(var search=catalog.OpenSearch(new([a.Feed]),new(Fields:[gallery])))
        {
            var bulk=search.Bulk(["A","too-long"]);
            That(search.HasOmissions && bulk is {Complete:false,Diagnostic:FeedCatalog.ValuesOmitted} &&
                bulk.Items[0].Disposition==BulkDisposition.Found && bulk.Items[1].Disposition==BulkDisposition.Unknown,
                "bulk search reports known hits and treats a miss as unknown when omitted values could match");
            var exported=await First(ExportSources.Search(search,"A",new()));
            That(exported.Values["value"] is {Text:"A",Omissions.Length:1},"search export keeps a retained match and its evidence separately");
        }
        using(var raw=catalog.OpenSearch(new([a.Feed]),new(Fields:[description])))
        using(var interpreted=catalog.OpenSearch(new([a.Feed]),new(Fields:[description],Interpreted:true)))
            That(!raw.HasOmissions && interpreted.HasOmissions,"only the interpreted search scope is incomplete after an omitted Join");

        await using(var compared=catalog.Compare(new(new([a.Feed,b.Feed]),[gtin],[description,gallery,name])))
        {
            var row=compared.Page(identity:"000042").Rows.Single();
            var detail=compared.Detail(row.Cursor);
            That(row.Incomplete && row.OmittedValues==2 && row.Differences==0 &&
                detail.Fields.Single(f=>f.Id==gallery).Cells.Single(c=>c.Feed==a.Feed) is {State:ComparisonValueState.Omitted,Values:["A","B"]},
                "comparison keeps retained data but excludes an incomplete set from differences");
            var result=await First(ExportSources.Comparison(compared,identity:"000042"));
            That(result.Diagnostic!.Contains("ValueOmitted=2",StringComparison.Ordinal),"comparison export reports missing evidence separately");
        }
        var options=new HistoryValueOptions([description,gallery]);
        await using(var history=catalog.CompareHistory(a.Pair(before,after) with {Values=options}))
        {
            var changes=history.ReadChanges(history.ReadPage(new(Identity:"000042")).Rows.Single().Cursor);
            That(changes.All(change=>change is {State:HistoryValueState.Omitted,Changed:false,Uncertain:true}),"history never invents a value change");
            var source=ExportSources.HistoryValues(history,new(Identity:"000042"));
            var exported=await First(source);
            That(exported.Values["after"].Omissions is {Length:>0} && exported.Values["after"].Values!.All(v=>!v.Contains('⟨')),
                "history export separates values and omission evidence");
            var profile=ExportProfiles.Default(source) with {Format=ExportFormat.Csv,Information=false};
            string path=Path.Combine(root,"omissions.csv");
            await ExportWriter.WriteAsync(source,profile,path);
            var csv=TabularInput.Read(await File.ReadAllTextAsync(path),';',true);
            That(csv.Rows.Any(r=>r[^1]!.Contains("ValueState=Incomplete",StringComparison.Ordinal) &&
                r[..^1].Any(cell=>cell=="A | B")) && csv.Rows.Any(r=>r[^1]!.Contains("Stage=Join",StringComparison.Ordinal)) &&
                csv.Rows.All(r=>r[..^1].All(cell=>cell?.Contains('⟨')!=true)),"physical CSV separates omissions from retained, ordered values");
        }
        await using(var raw=catalog.CompareHistory(a.Pair(before,after) with {Values=new([description],Raw:true)}))
            That(raw.ReadChanges(raw.ReadPage(new(Identity:"000042")).Rows.Single().Cursor).Single().State==HistoryValueState.Changed,
                "retained Join originals are comparable on the raw side");
        await using(var timeline=catalog.OpenHistoryTimeline(new([a.Feed],new([gtin]),["000042"],null,null,options)))
            That(timeline.Points.SelectMany(p=>p.Values).Any(v=>v.Value.Cell.State==ComparisonValueState.Omitted && v.Number==null),
                "timeline exposes omission without a numeric observation");

        var qualityRule=new QualityRule(Guid.NewGuid(),"Galerie",QualityKind.NonBlank,[gallery],ReportUnavailable:true);
        await using(var quality=catalog.CheckQuality(new(new([a.Feed]),[gallery],[qualityRule],DuplicateAnalysis:true)))
        {
            var findings=quality.Findings(new()).Rows;
            That(findings.Any(f=>f is {Code:"ValueOmitted",Certainty:QualityCertainty.Unavailable,Interpreted:["A","B"],InterpretedOmissions.Length:1}) &&
                findings.Any(f=>f.Code=="OmittedKey"),"quality and duplicates keep omitted operands separate from missing and empty");
        }
        var preset=new EnrichmentPreset(Guid.NewGuid(),"Vynechání",new([a.Feed]),[new(0,gtin)],[new(description),new(gallery)],[a.Feed],EnrichmentStrategy.Priority);
        await using(var enrichment=catalog.Enrich(new(["EAN"],[["000042"]],[]),preset))
        {
            var row=enrichment.Page().Rows.Single();
            That(row.Cells.All(c=>c is {Values.Length:0,Complete:false,Omissions.Length:>0}) &&
                !enrichment.Candidates(row.Key,gallery).Single().CanSelect,"enrichment evidence cannot be applied as a valid candidate");
            var exported=await First(ExportSources.Enrichment(enrichment));
            That(exported.Values[description.ToString()] is {Text:null,Values.Length:0,Omissions.Length:>0},"enrichment exports blank product data with a separate omission");
        }
        Console.WriteLine("PASS batched search and detail, history, comparison, quality, duplicates, enrichment and export omission evidence");

        MappingField Field(string key,string selector,Multiplicity policy=Multiplicity.First,int? limit=null)
        {
            var field=schema[key];
            return new(field.Id,field.Name,selector,field.Category,field.Required,Policy:policy,Type:field.Type,Separator:", ",ValueLimit:limit??16384)
                {Overflow=limit.HasValue?OverflowPolicy.Omit:null};
        }

        async Task<IndexDefinition> Configure(Fixture feed,Guid snapshot)
        {
            var mapping=new FeedMapping(catalog,worker);
            var profile=await mapping.ProfileSnapshotAsync(feed.Feed,snapshot);
            var preview=await mapping.PreviewEditorAsync(feed.Feed,snapshot,profile.Id,plan,[gtin],[1]);
            var draft=catalog.SaveEditorDraft(feed.Feed,null,plan,[gtin]);
            var revision=catalog.ConfirmEditorDraft(draft.RevisionId,snapshot,profile.Id,preview.Proof);
            return new(IndexMode.Semantic,RevisionId:revision.RevisionId,KeyFields:[gtin]);
        }

        async Task<GenerationIdentity> Index(Fixture feed,IndexDefinition definition,GenerationIdentity? previous=null,bool reuse=false)
        {
            var index=await new FeedIndex(catalog,worker).BuildAsync(feed.Feed,definition,reuseGeneration:reuse?previous?.GenerationId:null);
            catalog.ActivateGeneration(index.Identity,previous?.GenerationId);
            return index.Identity;
        }

        static async Task<ExportRecord> First(ExportSource source)
        {
            await foreach(var row in source.Read(default)) return row;
            throw new InvalidOperationException("Empty export");
        }
    }
}
