using System.Text.Json;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class ProductParameterChecks
{
    internal static async Task Run(string root,WorkerClient worker)
    {
        var catalog=new FeedCatalog(Path.Combine(root,"catalog"));
        var schema=catalog.PrepareSemanticSchema();
        var gtin=schema.Fields.Single(f=>f.Key=="gtin");
        var parameters=schema.Fields.Single(f=>f.Key=="parameters");
        var gallery=schema.Fields.Single(f=>f.Key=="gallery");
        var mapper=new FeedMapping(catalog,worker);
        var acquirer=new FeedAcquirer(catalog,worker);
        var index=new FeedIndex(catalog,worker);
        Guid feed=Guid.NewGuid(), secondFeed=Guid.NewGuid(), copy=Guid.NewGuid();
        string path=Path.Combine(root,"synthetic-a.xml"), second=Path.Combine(root,"synthetic-b.xml");
        catalog.SaveFeed(new(feed,"Výrobce A",[new(Guid.NewGuid(),SourceKind.File,path)],[]));
        catalog.SaveFeed(new(secondFeed,"Výrobce B",[new(Guid.NewGuid(),SourceKind.File,second)],[]));
        catalog.SaveFeed(new(copy,"Kopie profilu",[new(Guid.NewGuid(),SourceKind.File,path)],[]));
        string xml=Xml("11,1V","t");
        var (entry,profile)=await Acquire(feed,path,xml);
        string record=profile.Paths.Single(p=>p.Path.LocalName=="Produkt").Path.Canonical;
        var voltage=Parameter("Napětí","Napeti",Interpretation.Number,"V","battery-voltage",
            [new(TransformKind.Replace,"V","")],"cs-CZ");
        var length=Parameter("Délka","Delka",Interpretation.Number,"m","battery-length",
            units:new(new(PhysicalQuantity.Length,"m"),[new(UnitSourceKind.Inline)]));
        var type=Parameter("Typ článku","TypClanku",transforms:[new(TransformKind.Trim)]);
        var duplicate=Parameter("Typ článku","Poznamka");
        var boolean=Parameter("Nabíjecí","Nabijeci",Interpretation.Boolean,transforms:[new(TransformKind.Trim)]);
        var blank=Parameter("Prázdný","Prazdny");
        var selected=new[]{voltage,length,type,duplicate,boolean,blank};
        MappingPlan plan=new(record,new(),[new(gtin.Id,gtin.Name,"EAN","gtin",Policy:Multiplicity.First),
            new(parameters.Id,parameters.Name,".","parameter") { Parameters=selected },
            new(gallery.Id,gallery.Name,"Obrazek","image")]);
        var (oldEntry,oldProfile)=await Acquire(copy,path,xml);
        var legacyPlan=plan with {Fields=plan.Fields.Select(f=>f.Parameters==null?f:
            f with {Selector="TypClanku",Parameters=null}).ToArray()};
        var oldRevision=await Sign(copy,oldEntry,oldProfile,legacyPlan);
        var legacyIndex=await Build(copy,oldRevision.RevisionId);
        catalog.Use(s=>{s.Exec(MappingChecks.DropProductParameterColumns+"PRAGMA user_version=10");return true;});
        catalog=new FeedCatalog(catalog.Root);
        mapper=new(catalog,worker);
        using(var old=catalog.OpenNavigation(new([copy])))
        {
            var oldRecord=new SearchRecord(legacyIndex.Identity,1);
            That(old.RecordParameters(oldRecord)==null &&
                old.RecordValues(oldRecord).Rows.Any(v=>v.Field==parameters.Id && v.Text==" Li-Ion ") &&
                catalog.PrepareSemanticSchema().Fields.Any(f=>f.Id==parameters.Id),
                "version 10 migration preserves anonymous values, active generation and shared field ID");
        }
        var signed=await Sign(feed,entry,profile,plan);
        string json=catalog.ExportMappingConfiguration(signed.RevisionId);
        var configuration=catalog.ReadMappingConfiguration(json);
        That(configuration.Version==3 && MappingWire.Encode(configuration.Plan).SequenceEqual(MappingWire.Encode(plan)),
            "profile JSON preserves order, stable IDs, types, unit rules and transformations");
        var copied=catalog.SaveEditorDraft(copy,null,configuration.Plan,configuration.Keys);
        That(copied.Plan.Fields.Single(f=>f.FieldId==parameters.Id).Parameters!.Select(p=>p.Binding.FieldId)
            .SequenceEqual(selected.Select(p=>p.Binding.FieldId)) && catalog.PrepareSemanticSchema().Fields.Length==40,
            "profile copy preserves local parameters without creating global fields");
        var first=await Build(feed,signed.RevisionId);
        using var search=catalog.OpenSearch(new([feed]),new(Fields:[parameters.Id],Interpreted:true),requireTrigram:true);
        var hit=search.Query("Typ článku").Next().First();
        That(search.Query("11.1").Next().Any(h=>h.Ordinal==hit.Ordinal) &&
            search.Query("článku",new(MatchMode.Words,CaseSensitive:false)).Next().Any(h=>h.Ordinal==hit.Ordinal),
            "existing exact and FTS search index parameter names and values");
        var pin=new SearchRecord(hit.Identity,hit.Ordinal);
        var original=search.RecordParameters(pin)!.Values;
        That(original.Select(p=>p.Id).SequenceEqual(selected.Select(p=>p.Binding.FieldId)) &&
            original.Count(p=>p.Name=="Typ článku")==2 && original[0] is {Original:["11,1V"],Interpreted:["11.1"],Unit:"V"} &&
            original[1].UnitValues is [{Origin:UnitOrigin.Declared}] && original[1].Interpreted is ["0.25"] &&
            original[4].Interpreted is ["true"] && original[5] is {Original:[""],Interpreted:[]} &&
            original[0].Issues.Contains("ParameterUnitUnverified") && original[0].Path.EndsWith(":Napeti"),
            "indexed detail preserves conversion evidence, duplicate names, original data, empty and types");
        var absent=search.RecordParameters(pin with {Ordinal=2})!.Values;
        That(absent.Single(p=>p.Id==blank.Binding.FieldId).Original.Length==0,"missing differs from an observed empty parameter");
        That(search.RecordValues(pin).Rows.Count(r=>r.Field==gallery.Id && r.Interpreted)==2,
            "ordinary multi-value gallery remains intact");
        var advisoryPlan=plan with {Fields=plan.Fields.Select(f=>f.Parameters==null?f:f with
        {
            Parameters=selected.Select(p=>p.Binding.FieldId==boolean.Binding.FieldId
                ?p with {Binding=p.Binding with {Type=Interpretation.Number}}:p).ToArray()
        }).ToArray()};
        using (var snapshot=await acquirer.OpenSnapshotAsync(entry.Hash))
        {
            await using var scan=worker.Map(snapshot,new(entry.Hash,MappingMode.Preview,advisoryPlan,2));
            await foreach (var _ in scan.Records.ReadAllAsync()) { }
            var diagnostics=(await scan.Completion).Footer.Counts;
            That(diagnostics.Issues.Length==0 && diagnostics.ParameterIssues is { } warnings &&
                warnings.Contains(new(voltage.Binding.FieldId,"ParameterUnitUnverified",1)) &&
                warnings.Contains(new(boolean.Binding.FieldId,"TransformFailed",1)), "R03 separate verified parameter totals");
        }
        var advisory=await mapper.PreviewEditorAsync(feed,entry.AcquisitionId!.Value,profile.Id,advisoryPlan,[gtin.Id],[1,2]);
        That(advisory.Proof!=null && advisory.Records[0].Record.Fields[1].Parameters!
            .Any(p=>p.Issues.Contains("TransformFailed")), "optional parameter issues preserve detail and do not invalidate preview");

        await Acquire(feed,path,Xml("12,5V","t"));
        var updated=await Build(feed,signed.RevisionId,first.Identity.GenerationId);
        That(updated.Changes is { Modified:1,Unchanged:1 } &&
            search.RecordParameters(pin)!.Values[0].Interpreted is ["11.1"],
            "incremental update reuses the unchanged body and leaves the pinned values intact");

        var (otherEntry,otherProfile)=await Acquire(secondFeed,second,Xml("12,5V","t").Replace("25 cm","500 mm"));
        var independent=selected.Select(p=>p with { Binding=p.Binding with { FieldId=Guid.NewGuid() } }).ToArray();
        var otherPlan=plan with {Fields=plan.Fields.Select(f=>f.Parameters==null?f:f with {Parameters=independent}).ToArray()};
        var otherMap=await Sign(secondFeed,otherEntry,otherProfile,otherPlan);
        var otherGeneration=await Build(secondFeed,otherMap.RevisionId);
        await using(var compare=catalog.Compare(new(new([feed,secondFeed]),[gtin.Id],[parameters.Id])))
        {
            var row=compare.Page(identity:"000042").Rows.Single();
            var compared=compare.Detail(row.Cursor).Fields.Single().Parameters!;
            var difference=compared.Single(p=>p.Name=="Délka");
            That(difference.State==ComparisonValueState.Different &&
                difference.Cells.Select(c=>c.Values.Single()).Order().SequenceEqual(["0.25","0.5"]) &&
                compared.Single(p=>p.Name=="Napětí").State==ComparisonValueState.Incomparable &&
                compared.Count(p=>p.Name=="Typ článku")==4,
                "comparison pairs explicit verified meanings and keeps unpaired duplicate names independent");
        }
        var differentTarget=otherPlan with {Fields=otherPlan.Fields.Select(f=>f.Parameters==null?f:f with
        {
            Parameters=independent.Select(p=>p.ComparisonKey!="battery-length"?p:p with
            {
                Unit="cm",Binding=p.Binding with {Normalization=new(new(PhysicalQuantity.Length,"cm"),[new(UnitSourceKind.Inline)])}
            }).ToArray()
        }).ToArray()};
        var differentRevision=await Sign(secondFeed,otherEntry,otherProfile,differentTarget);
        var newTargetIndex=await index.BuildAsync(secondFeed,new(IndexMode.Semantic,RevisionId:differentRevision.RevisionId,
            Trigram:true,KeyFields:[gtin.Id]));
        catalog.ActivateGeneration(newTargetIndex.Identity,otherGeneration.Identity.GenerationId);
        await using(var compare=catalog.Compare(new(new([feed,secondFeed]),[gtin.Id],[parameters.Id])))
        {
            var row=compare.Page(identity:"000042").Rows.Single();
            var lengthDifference=compare.Detail(row.Cursor).Fields.Single().Parameters!.Single(p=>p.Name=="Délka");
            That(lengthDifference.State==ComparisonValueState.Incomparable &&
                lengthDifference.Cells.All(c=>c.Diagnostic=="ParameterTarget"), "R02 distinct targets are incomparable");
        }

        var input=new EnrichmentInput(["EAN"],[["000042"]],[]);
        await using(var automatic=catalog.Enrich(input,new(Guid.NewGuid(),"Parametry",new([feed]),[new(0,gtin.Id)],
            [new(parameters.Id)],[feed],EnrichmentStrategy.NoConflict)))
        {
            var row=automatic.Page().Rows.Single();
            That(row.Cells.Single().Values.Length==0,"R01 single unverified collection is never auto-selected");
            var candidate=automatic.Candidates(row.Key,parameters.Id).Single();
            automatic.Edit(row.Position,parameters.Id,candidate.Cursor);
            That(automatic.Page().Rows.Single().Cells.Single() is {Edit:EnrichmentEdit.Candidate, Conditional:true,
                Selected.Cell.Parameters: {Length:>0}}, "explicit manual choice keeps evidence and diagnostic");
        }
        await using(var run=catalog.Enrich(input,new(Guid.NewGuid(),"Parametry",new([feed]),[new(0,gtin.Id)],
            [new(parameters.Id)],[feed],EnrichmentStrategy.Priority)))
        {
            var projection=ExportSources.Enrichment(run);
            foreach(var format in new[]{ExportFormat.Csv,ExportFormat.Xlsx})
            {
                var options=new ExportProfile(1,Guid.NewGuid(),"Parametry",projection.Kind,format,
                    [new(parameters.Id.ToString(),"Parametry")],Provenance:true,Information:format==ExportFormat.Xlsx);
                var preview=await ExportWriter.PreviewAsync(projection,options);
                string destination=Path.Combine(root,format==ExportFormat.Csv?"parametry.csv":"parametry.xlsx");
                var exported=await ExportWriter.WriteAsync(projection,options,destination);
                var cell=preview.Rows.Single()[0].Text!;
                using var data=JsonDocument.Parse(cell);
                That(data.RootElement.GetArrayLength()==5 && data.RootElement[0].GetProperty("Unit").GetString()=="V" &&
                    data.RootElement[0].GetProperty("Values")[0].GetDecimal()==12.5m && exported.Rows==1,
                    "structured preview retains item boundaries, unit and type");
                string? written=format==ExportFormat.Csv
                    ? TabularInput.Read(await File.ReadAllTextAsync(destination),separator:options.Delimiter,header:true).Rows.Single()[0]
                    : XlsxInput.Read(destination,XlsxInput.Sheets(destination)[0],header:true).Rows.Single()[0];
                That(written==cell,"actual export matches the preview");
            }
        }
        Console.WriteLine("PASS H2 synthetic feed: registration, acquisition, preview, revision, JSON, index, search, update, compare, enrichment, CSV and XLSX");

        async Task<(Acquisition Entry,StructureSnapshot Profile)> Acquire(Guid id,string file,string contents)
        {
            await File.WriteAllTextAsync(file,contents);
            var snapshot=await acquirer.AcquireAsync(id);
            return (snapshot,await mapper.ProfileSnapshotAsync(id,snapshot.AcquisitionId!.Value));
        }

        async Task<MappingRevision> Sign(Guid id,Acquisition snapshot,StructureSnapshot structure,MappingPlan mapping)
        {
            var draft=catalog.SaveEditorDraft(id,null,mapping,[gtin.Id]);
            var preview=await mapper.PreviewEditorAsync(id,snapshot.AcquisitionId!.Value,structure.Id,mapping,[gtin.Id],[1,2]);
            That(preview.Proof!=null && preview.Records[0].Record.Fields[1].Parameters?.Length==mapping.Fields[1].Parameters?.Length,
                "isolated worker preview");
            return catalog.ConfirmEditorDraft(draft.RevisionId,snapshot.AcquisitionId.Value,structure.Id,preview.Proof);
        }

        async Task<GenerationReport> Build(Guid id,Guid revision,Guid? reuse=null)
        {
            var generated=await index.BuildAsync(id,new(IndexMode.Semantic,RevisionId:revision,Trigram:true,KeyFields:[gtin.Id]),
                reuseGeneration:reuse);
            catalog.ActivateGeneration(generated.Identity,reuse);
            return generated;
        }
    }

    private static ProductParameter Parameter(string name,string selector,Interpretation type=Interpretation.Text,
        string unit="",string key="",Transform[]? transforms=null,string culture="",UnitNormalization? units=null) =>
        new(new(Guid.NewGuid(),name,selector,Maximum:8,Type:type,Culture:culture,Transforms:transforms,
            ValueLimit:4096,CountLimit:8,Normalization:units),unit,ComparisonKey:key);

    private static string Xml(string voltage,string flag)=>$"""
        <Feed><Produkt><EAN>000042</EAN><Napeti>{voltage}</Napeti><Delka>25 cm</Delka>
        <TypClanku> Li-Ion </TypClanku><Poznamka>{flag}</Poznamka><Nabijeci> true </Nabijeci>
        <Prazdny/><Obrazek>a.png</Obrazek><Obrazek>b.png</Obrazek></Produkt>
        <Produkt><EAN>000043</EAN><TypClanku>NiMH</TypClanku></Produkt></Feed>
        """;
}
