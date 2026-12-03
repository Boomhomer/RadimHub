using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class OverflowIndexChecks
{
    internal static async Task Run(string root,WorkerClient worker)
    {
        string xml=Path.Combine(root,"demo.xml"), library=Path.Combine(root,"catalog");
        const string prefix="<feed><r><EAN>8591000000001</EAN><n>ok</n><n>", suffix="</n></r></feed>";
        await File.WriteAllTextAsync(xml,prefix+"😀"+suffix);
        await using var scheduler=await UpdateScheduler.OpenAsync(library,worker);
        var catalog=scheduler.Catalog;
        var feed=new Feed(Guid.NewGuid(),"Limity indexace",[new(Guid.NewGuid(),SourceKind.File,xml)],[]);
        catalog.SaveFeed(feed);
        var scope=new FeedScope([feed.Id]);
        Task<UpdateAttempt> Run(UpdateOperation operation) => scheduler.Enqueue(scope,operation).Single().Completion;
        var initial=await Run(UpdateOperation.IfChanged);
        That(initial.State==UpdateState.Current && initial.ResultGeneration!=null,"prior structural generation");
        Guid snapshot=initial.Acquisition!.Value;
        var mapper=scheduler.CreateMapping();
        var structure=await mapper.ProfileSnapshotAsync(feed.Id,snapshot);
        var schema=catalog.PrepareSemanticSchema();
        var id=Bind("gtin","EAN");
        var description=Bind("description","n") with {ValueLimit=2,Overflow=OverflowPolicy.Omit};
        var plan=new MappingPlan("/Element:0:4:feed/Element:0:1:r",new(),[id,description]);
        Guid[] keys=[id.FieldId];

        catalog.Use(s=>{s.Exec(MappingChecks.DropIndexOverflow+"PRAGMA user_version=13");return true;});
        var migrated=new FeedCatalog(library);
        That(migrated.Use(s=>Equals(s.One("PRAGMA user_version"),14L),false) &&
            migrated.ReadGeneration(feed.Id,initial.ResultGeneration!.Value) is { State:"Active",HasWarnings:false },
            "v13 migration retains legacy generation");

        var omit=await Confirm(plan,null);
        var backup=new FeedCatalog(Path.Combine(root,"restored"));
        backup.Import(catalog.Export());
        That(backup.LoadRevision(omit.RevisionId).Plan.Fields[1].Overflow==OverflowPolicy.Omit,"catalog configuration exports and imports Omit");
        catalog.ConfigureSemanticIndex(omit.RevisionId);
        var updatedXml=prefix+"oversized"+suffix;
        await File.WriteAllTextAsync(xml,updatedXml);
        var result=await Run(UpdateOperation.IfChanged);
        That(result.State==UpdateState.Current && result.Diagnostic==FeedCatalog.ValuesOmitted &&
            result.Overflow?.Single() is {Policy:OverflowPolicy.Omit,Selector:"n",Limit:2,Count:1,Records:1,Maximum:9} &&
            result.ResultGeneration!=initial.ResultGeneration,"omission generation activates with audited warning");
        Guid active=result.ResultGeneration!.Value;
        That(catalog.ReadGeneration(feed.Id,active) is {HasWarnings:true} &&
            catalog.ReadValueOverflow(active).SequenceEqual(result.Overflow!) &&
            catalog.ReadLibrary().Feeds.Single().ActiveOverflow==result.Overflow!.Single() && catalog.ReadOverview().Recent.Single().HasWarnings,
            "generation, library and overview carry the verified warning");
        That((await Run(UpdateOperation.IfChanged)) is {State:UpdateState.Unchanged,Overflow.Length:1},"unchanged snapshot keeps the warning");
        using (var search=catalog.OpenSearch(scope,new(Fields:[id.FieldId],Interpreted:true)))
        {
            var hit=search.Query("8591000000001").Next().Single();
            var descriptions=search.RecordValues(new(hit.Identity,hit.Ordinal)).Rows.Where(v=>v.Field==description.FieldId).ToArray();
            That(descriptions.Length==2 && descriptions.All(v=>v.Text=="ok"),"only the retained original and interpreted values reach search");
        }
        var index=new FeedIndex(catalog,worker);
        var definition=catalog.GetUpdatePolicy(feed.Id).Definition;
        var reused=await index.BuildAsync(feed.Id,definition,reuseGeneration:active);
        That(reused.Changes.Unchanged==1 && catalog.ReadValueOverflow(reused.Identity.GenerationId).Count==1 &&
            catalog.Use(s=>Equals(s.One("SELECT count(*) FROM IndexOmittedValues WHERE sourceOrdinal=1 AND stage=0 AND length=9"),1L),false),
            "incremental generation reuses indexed omission evidence and has its own verified summary");
        catalog.DeleteGeneration(reused.Identity.GenerationId);
        That(catalog.ReadValueOverflow(active).Count==1,"deleting a shared generation preserves active evidence");
        try
        {
            await index.BuildAsync(feed.Id,definition,new(){Values=4});
            throw new InvalidOperationException("Omit bypassed index value quota");
        }
        catch (XmlProcessingException error) when(error.Code=="IndexCountLimit") { }
        Console.WriteLine("PASS v13 migration, Omit indexing, search, generation reuse and index quota");

        var stop=await Confirm(plan with {Fields=[id,description with {Overflow=null}]},omit.RevisionId);
        catalog.ConfigureSemanticIndex(stop.RevisionId);
        var failed=await Run(UpdateOperation.Reindex);
        That(failed is {State:UpdateState.Failed,FailurePhase:UpdateFailurePhase.Mapping,Diagnostic:"MappedValueLimit"} &&
            failed.Overflow?.Single() is {Policy:OverflowPolicy.Stop,Limit:2,Selector:"n",Count:1,First.Record:1,First.Ordinal:1,First.Partial:true} &&
            failed.ResultGeneration==active && catalog.ActiveGeneration(feed.Id)==active &&
            catalog.UpdateHistory(feed.Id).First().Overflow!.SequenceEqual(failed.Overflow) &&
            catalog.ReadLibrary().Feeds.Single().LatestOverflow==failed.Overflow!.Single(),"Stop audits first overflow and preserves the active generation");
        var rejected=catalog.GenerationHistory(feed.Id).First();
        That(rejected.State=="Failed" && catalog.ReadValueOverflow(rejected.Identity.GenerationId).SequenceEqual(failed.Overflow!),
            "failed generation stores the same Stop diagnostic");
        Console.WriteLine("PASS Stop attempt and failed generation retain first-overflow evidence and active generation");

        MappingField Bind(string key,string selector)
        {
            var field=schema.Fields.Single(f=>f.Key==key);
            return new(field.Id,field.Name,selector,field.Category,field.Required,Policy:Multiplicity.First,Type:field.Type);
        }

        async Task<MappingRevision> Confirm(MappingPlan configuration,Guid? previous)
        {
            var preview=await mapper.PreviewEditorAsync(feed.Id,snapshot,structure.Id,configuration,keys,[1]);
            var draft=catalog.SaveEditorDraft(feed.Id,previous,configuration,keys);
            return catalog.ConfirmEditorDraft(draft.RevisionId,snapshot,structure.Id,preview.Proof);
        }
    }
}
