using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

/// <summary>
/// Volitelné pole, které ověřovaný snapshot zatím neobsahuje, nesmí bránit potvrzení mapování ani indexaci.
/// Povinná a klíčová pole dál vyžadují cestu doloženou ve snapshotu.
/// </summary>
internal static class WorkflowMappingChecks
{
    internal static async Task Run(string root, WorkerClient worker)
    {
        var catalog=new FeedCatalog(Path.Combine(root,"catalog"));
        string xml=Path.Combine(root,"demo.xml");
        await File.WriteAllTextAsync(xml,"<feed><r><ean>8591000000001</ean><nazev>Lampa</nazev></r>"+
            "<r><ean>8591000000002</ean><nazev>Stojan</nazev></r></feed>");
        var feed=new Feed(Guid.NewGuid(),"Ukázka",[new(Guid.NewGuid(),SourceKind.File,xml)],[]);
        catalog.SaveFeed(feed);
        var receipt=await new FeedAcquirer(catalog,worker).AcquireAsync(feed.Id);
        Guid snapshot=receipt.AcquisitionId!.Value;
        var mapper=new FeedMapping(catalog,worker);
        var structure=await mapper.ProfileSnapshotAsync(feed.Id,snapshot);
        var schema=catalog.PrepareSemanticSchema();

        var id=Bind("gtin","ean");
        var name=Bind("name","nazev");
        // Popis v tomto snapshotu chybí, feed ho může uvádět jen u části produktů nebo později.
        var description=Bind("description","popis");
        That(!description.Required && !MappingRules.RequiresObservedPaths(description,[id.FieldId]) &&
            MappingRules.RequiresObservedPaths(id,[id.FieldId]) &&
            MappingRules.RequiresObservedPaths(description with { Required=true },[]) &&
            MappingRules.RequiresObservedPaths(description with { Minimum=1 },[]) &&
            MappingRules.RequiresObservedPaths(description with { Policy=Multiplicity.ExactlyOne },[]),
            "only optional non-key bindings may be absent from the snapshot");
        That(structure.Paths.All(p=>p.Path.LocalName!="popis"),"fixture snapshot lacks the optional path");

        var plan=new MappingPlan("/Element:0:4:feed/Element:0:1:r",new(),[id,name,description]);
        Guid[] key=[id.FieldId];
        var draft=catalog.SaveEditorDraft(feed.Id,null,plan,key);
        var preview=await mapper.PreviewEditorAsync(feed.Id,snapshot,structure.Id,plan,key,[1,2]);
        That(preview.Proof!=null && preview.Records.All(r=>r.Record.Fields[2].Interpreted.Length==0),
            "preview proves the plan and keeps the absent optional value empty");
        var confirmed=catalog.ConfirmEditorDraft(draft.RevisionId,snapshot,structure.Id,preview.Proof);
        That(confirmed.Confirmed!=null,"optional absent path does not block confirmation");

        var index=await new FeedIndex(catalog,worker).BuildAsync(feed.Id,new(IndexMode.Semantic,RevisionId:confirmed.RevisionId,KeyFields:key));
        catalog.ActivateGeneration(index.Identity,null);
        using (var search=catalog.OpenSearch(new([feed.Id]),new(Fields:[id.FieldId],Interpreted:true)))
            That(search.Query("8591000000002").Next().Count==1,"semantic index builds with the absent optional field");

        // Záznamová cesta, která ve snapshotu chybí, potvrzení dál odmítne.
        var missingRecord=plan with { RecordPath="/Element:0:4:feed/Element:0:1:x" };
        var other=catalog.SaveEditorDraft(feed.Id,null,missingRecord,key);
        var refused=await mapper.PreviewEditorAsync(feed.Id,snapshot,structure.Id,missingRecord,key,[1]);
        try
        {
            catalog.ConfirmEditorDraft(other.RevisionId,snapshot,structure.Id,refused.Proof);
            throw new InvalidOperationException("missing record path accepted");
        }
        catch (Exception e) when (e.Message is "MappingPathsAbsent" or "MappingPreviewRequired") { }
        Console.WriteLine("PASS optional bindings absent from the snapshot confirm and index; required, key and record paths stay strict");

        MappingField Bind(string fieldKey,string selector)
        {
            var field=schema.Fields.Single(f=>f.Key==fieldKey);
            return new(field.Id,field.Name,selector,field.Category,Policy:Multiplicity.First,Type:field.Type);
        }
    }
}
