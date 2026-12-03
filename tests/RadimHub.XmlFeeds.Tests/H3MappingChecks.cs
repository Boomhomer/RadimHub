using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class H3MappingChecks
{
    internal static async Task Run(string root, WorkerClient worker)
    {
        var catalog=new FeedCatalog(Path.Combine(root,"catalog"));
        string xml=Path.Combine(root,"demo.xml");
        await File.WriteAllTextAsync(xml,"<feed><r><ean>8591000000001</ean><img>A.jpg</img><img>B.jpg</img><zar>2 roky</zar></r>"+
            "<r><ean>8591000000002</ean><img/></r><r><ean>8591000000003</ean></r></feed>");
        var feed=new Feed(Guid.NewGuid(),"Ukázka",[new(Guid.NewGuid(),SourceKind.File,xml)],[]);
        catalog.SaveFeed(feed);
        var receipt=await new FeedAcquirer(catalog,worker).AcquireAsync(feed.Id);
        Guid snapshot=receipt.AcquisitionId!.Value;
        var mapper=new FeedMapping(catalog,worker);
        var structure=await mapper.ProfileSnapshotAsync(feed.Id,snapshot);
        var schema=catalog.PrepareSemanticSchema();
        var warranty=schema.Fields.Single(f=>f.Key=="warranty");
        That(warranty.Type==Interpretation.Number && !warranty.Required && !warranty.Multiple && warranty.Unit=="měsíce" &&
            schema.Groups.Single(g=>g.Id==warranty.Group).Name=="Obchodní údaje", "default warranty field");
        var target=warranty.EffectiveTarget!;
        const string prefix="https://cdn.example.org/Media/";
        var affixes=new Transform[]{new(TransformKind.Lower),new(TransformKind.Prefix,prefix),new(TransformKind.Suffix,"?v=1")};
        var id=Bind("gtin","ean",Multiplicity.First);
        var image=Bind("image","img",Multiplicity.First) with { Transforms=affixes };
        var gallery=Bind("gallery","img",Multiplicity.All) with { Transforms=affixes };
        var duration=Bind("warranty","zar",Multiplicity.First) with { Normalization=new(target,[new(UnitSourceKind.Inline)]) };
        var plan=new MappingPlan("/Element:0:4:feed/Element:0:1:r",new(),[id,image,gallery,duration]);
        var key=new[]{id.FieldId};
        var draft=catalog.SaveEditorDraft(feed.Id,null,plan,key);
        var preview=await mapper.PreviewEditorAsync(feed.Id,snapshot,structure.Id,plan,key,[1,2,3]);
        var rows=preview.Records.Select(r=>r.Record.Fields).ToArray();
        That(rows[0][1].Interpreted.SequenceEqual([prefix+"a.jpg?v=1"]) &&
            rows[0][2].Original.SequenceEqual(["A.jpg","B.jpg"]) &&
            rows[0][2].Interpreted.SequenceEqual([prefix+"a.jpg?v=1",prefix+"b.jpg?v=1"]),
            "ordered affixes preserve original text and per-occurrence gallery order");
        That(rows[1][2].Interpreted.SequenceEqual([""]) && rows[2][2].Interpreted.Length==0 &&
            rows[0][3].Interpreted.SequenceEqual(["24"]) && rows[0][3].UnitValues![0].SourceUnit=="year" &&
            rows[1][3].Interpreted.Length==0, "empty and missing remain distinct; explicit years convert to months");
        var confirmed=catalog.ConfirmEditorDraft(draft.RevisionId,snapshot,structure.Id,preview.Proof);
        var portable=catalog.ExportMappingConfiguration(confirmed.RevisionId);
        That(catalog.ReadMappingConfiguration(portable).Plan.Fields[2].Transforms!.SequenceEqual(affixes),
            "URL prefix and text suffix round-trip through JSON");
        foreach (var endpoint in new[]{"https://example.org/a?token=synthetic","https://u:synthetic@example.org/a","https://127.0.0.1/a/"})
        {
            try
            {
                catalog.ReadMappingConfiguration(portable.Replace(prefix,endpoint,StringComparison.Ordinal));
                throw new InvalidOperationException("unsafe portable prefix accepted");
            }
            catch (InvalidDataException e) when (e.Message=="MappingPrivateConfiguration") { }
        }
        var index=await new FeedIndex(catalog,worker).BuildAsync(feed.Id,new(IndexMode.Semantic,RevisionId:confirmed.RevisionId));
        catalog.ActivateGeneration(index.Identity,null);
        using var search=catalog.OpenSearch(new([feed.Id]),new(Fields:[id.FieldId],Interpreted:true));
        var hit=search.Query("8591000000001").Next().Single();
        var indexed=search.RecordValues(new(hit.Identity,hit.Ordinal)).Rows;
        That(indexed.Any(v=>v.Field==gallery.FieldId && v.Interpreted && v.Text==prefix+"b.jpg?v=1") &&
            indexed.Any(v=>v.Field==warranty.Id && v.Interpreted && v.Text=="24"),"indexed gallery and warranty");

        var oversized=plan with { Fields=[gallery with { ValueLimit=8 }] };
        try
        {
            await mapper.PreviewSnapshotAsync(feed.Id,snapshot,oversized,[1]);
            throw new InvalidOperationException("affix bypassed value limit");
        }
        catch (XmlProcessingException e) when(e.Code=="MappedValueLimit") { }
        TestMigration(root,warranty);
        Console.WriteLine("PASS affix order and limits, old-compatible profile serialization, gallery index, warranty normalization and schema migration");

        MappingField Bind(string fieldKey,string selector,Multiplicity multiplicity)
        {
            var field=schema.Fields.Single(f=>f.Key==fieldKey);
            return new(field.Id,field.Name,selector,field.Category,Policy:multiplicity,Type:field.Type);
        }
    }

    private static void TestMigration(string root, SemanticField warranty)
    {
        var path=Path.Combine(root,"migration");
        var old=new FeedCatalog(path);
        var seed=old.PrepareSemanticSchema();
        SimulateVersion11();
        var reopened=new FeedCatalog(path);
        That(reopened.ReadSemanticSchema().Fields.Single(f=>f.Key=="warranty").Id==warranty.Id &&
            reopened.ReadSemanticSchema().Fields.Any(f=>f.Id==seed.Fields[0].Id),"migration keeps existing identities");
        reopened.SaveSemanticField(warranty with {Name="Uživatelský název"});
        That(new FeedCatalog(path).ReadSemanticSchema().Fields.Single(f=>f.Key=="warranty").Name=="Uživatelský název",
            "reopening preserves edited presentation");
        SimulateVersion11();
        var custom=old.SaveSemanticField(warranty with {Id=Guid.NewGuid(),Name="Vlastní záruka",Unit="",PhysicalTarget=null});
        var migrated=new FeedCatalog(path).ReadSemanticSchema().Fields.Single(f=>f.Key=="warranty");
        That(migrated.Id==custom.Id && migrated.Name==custom.Name && migrated.Unit=="","existing key wins collision");

        void SimulateVersion11() => old.Use(s=>
        {
            s.Exec(MappingChecks.DropValueLengths+"DELETE FROM SemanticSchemaFields WHERE id=$p0; PRAGMA user_version=11;",warranty.Id.ToString());
            return true;
        });
    }
}
