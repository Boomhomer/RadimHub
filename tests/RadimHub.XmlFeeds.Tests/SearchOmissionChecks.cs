using System.Diagnostics;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;
using static HistoryChecks;

internal static class SearchOmissionChecks
{
    internal static async Task Parameters(string root,WorkerClient worker)
    {
        var feed=new Fixture(root,worker);
        var limited=Parameter("Omezený","p",Multiplicity.All);
        var sibling=Parameter("Sousední","s",Multiplicity.All);
        var joined=Parameter("Spojený","j",Multiplicity.Join);
        Guid parent=feed.Id("parameters");
        var generation=await Build(feed,worker,[limited,sibling,joined],
            "<e>000042</e><p>ok</p><p>nadlimitní</p><s>jiný</s><j>xx</j><j>yy</j>");

        var scope=new FeedScope([feed.Feed]);
        var paths=MappingRules.ParameterPaths(feed.Catalog.LoadRevision(generation.RevisionId!.Value).Plan);
        var limitedPath=paths[limited.Binding.FieldId];
        var siblingPath=paths[sibling.Binding.FieldId];
        var joinPath=paths[joined.Binding.FieldId];
        var hits=feed.Catalog.OpenSearch(scope,new(Fields:[parent],Interpreted:true));
        using(hits)
        {
            var bulk=hits.Bulk(["ok","nadlimitní"]);
            That(hits.HasOmissions && bulk is {Complete:false,Diagnostic:FeedCatalog.ValuesOmitted} &&
                bulk.Items.Select(x=>x.Disposition).SequenceEqual([BulkDisposition.Found,BulkDisposition.Unknown]),
                "a retained parameter match is found and an omitted parameter makes a miss uncertain");
            var hit=hits.Query("ok").Next().Single();
            That(hit.Field==parent && hit.Path==limitedPath,"parameter postings use the owner and the binding path");
            var source=ExportSources.Search(hits,"ok",new());
            var exported=await First(source);
            That(exported.Values["value"] is {Text:"ok",Omissions:[{Stage:OverflowStage.Source,Limit:4}]},
                "search export carries matching parameter omission separately from the retained text");
            var siblingExport=await First(ExportSources.Search(hits,"jiný",new()));
            That(siblingExport.Values["value"] is {Text:"jiný",Omissions.Length:0},
                "evidence from another parameter path is not attached to the match");
            string path=Path.Combine(root,"search-omissions.csv");
            await ExportWriter.WriteAsync(source,ExportProfiles.Default(source) with {Format=ExportFormat.Csv,Information=false},path);
            var csv=TabularInput.Read(await File.ReadAllTextAsync(path),';',true);
            var row=csv.Rows.Single();
            That(row[0]=="ok" && row[^1]!.Contains("ValueState=Incomplete",StringComparison.Ordinal) &&
                row[^1]!.Contains("Stage=Source",StringComparison.Ordinal),"written CSV keeps diagnostics outside the product cell");
        }

        using(var path=feed.Catalog.OpenSearch(scope,new(Fields:[parent],Paths:[limitedPath])))
            That(path.HasOmissions && path.MissingIndexes.Count==0 && path.Query("ok").Next().Count==1 &&
                path.Bulk(["nadlimitní"]).Items.Single().Disposition==BulkDisposition.Unknown,
                "raw path and field filters recognize an omitted nested binding");
        using(var path=feed.Catalog.OpenSearch(scope,new(Paths:[siblingPath],Categories:[ProductParameterLimits.Category],Interpreted:true)))
            That(!path.HasOmissions && path.MissingIndexes.Count==0 &&
                path.Bulk(["absent"]).Items.Single().Disposition==BulkDisposition.NotFound,
                "an unaffected parameter path retains complete search coverage");
        using(var raw=feed.Catalog.OpenSearch(scope,new(Paths:[joinPath])))
        using(var interpreted=feed.Catalog.OpenSearch(scope,new(Paths:[joinPath],Interpreted:true)))
        {
            var rawExport=await First(ExportSources.Search(raw,"xx",new()));
            That(!raw.HasOmissions && rawExport.Values["value"] is {Text:"xx",Omissions.Length:0} &&
                interpreted.HasOmissions && interpreted.Bulk(["xx, yy"]).Items.Single().Disposition==BulkDisposition.Unknown,
                "Join omission applies only to the interpreted search and export");
        }
        Console.WriteLine("PASS nested parameter bulk coverage, path and category filters, sibling export isolation and Join phase");
    }

    internal static async Task Measure(string root,WorkerClient worker)
    {
        const int rows=250_000;
        const int fields=64;
        var feed=new Fixture(root,worker);
        var parameters=Enumerable.Range(0,fields).Select(i=>Parameter("Parametr "+i,"p"+i,Multiplicity.Join)).ToArray();
        Guid parent=feed.Id("parameters");
        var generation=await Build(feed,worker,parameters,"<e>000042</e><p0>ok</p0>");
        var catalog=feed.Catalog;
        long g=catalog.Use(s=>
        {
            long g=(long)s.One("SELECT g FROM FeedGenerations WHERE id=$p0",generation.GenerationId.ToString())!;
            var ids=parameters.Select(p=>p.Binding.FieldId).ToArray();
            s.Exec("""
                WITH RECURSIVE seq(n) AS (SELECT 2 UNION ALL SELECT n+1 FROM seq WHERE n<$p1)
                INSERT INTO IndexBodies(g,ordinal,path,occurrence,detail,limited)
                SELECT seed.g,n,seed.path,n,seed.detail,seed.limited
                FROM IndexBodies seed CROSS JOIN seq WHERE seed.g=$p0 AND seed.ordinal=1;
                INSERT INTO Records(g,ordinal,path,occurrence,bodyG,bodyOrdinal)
                SELECT g,ordinal,path,occurrence,g,ordinal FROM IndexBodies WHERE g=$p0 AND ordinal>1;
                INSERT INTO IndexOmittedValues
                SELECT g,ordinal,json_extract($p2,'$['||((ordinal-1)%$p3)||']'),0,$p4,6
                FROM IndexBodies WHERE g=$p0;
                UPDATE FeedGenerations SET records=$p1,diagnostic=$p5 WHERE g=$p0;
                """,g,rows,FeedCatalog.Pack(ids),fields,(int)OverflowStage.Join,FeedCatalog.ValuesOmitted);
            FeedCatalog.RecordValueOverflow(s,g,ids.Select((id,i)=>
            {
                int count=(rows+fields-1-i)/fields;
                return new ValueOverflowDiagnostic(id,parameters[i].Binding.Name,parameters[i].Binding.Selector,4,
                    OverflowPolicy.Omit,count,count,6);
            }).ToArray());
            That(Equals(s.One("SELECT count(*) FROM IndexOmittedValues WHERE g=$p0",g),(long)rows),"benchmark row count");
            return g;
        });

        var scope=new FeedScope([feed.Feed]);
        var filter=new ValueFilter(Fields:[parent]);
        using var process=Process.GetCurrentProcess();
        for(int i=1;i<=3;i++)
        {
            var cpu=process.TotalProcessorTime;
            var timer=Stopwatch.StartNew();
            using var search=catalog.OpenSearch(scope,filter);
            That(!search.HasOmissions,"a Join-only generation has no raw omissions");
            Console.WriteLine(FormattableString.Invariant(
                $"OMISSION_SEARCH rows={rows} fields={fields} sample={i} open_ms={timer.Elapsed.TotalMilliseconds:F2} cpu_ms={(process.TotalProcessorTime-cpu).TotalMilliseconds:F2}"));
        }

        using(var interpreted=catalog.OpenSearch(scope,filter with {Interpreted=true}))
            That(interpreted.HasOmissions,"the generation summary retains all interpreted omissions");

        catalog.Use(s=>
        {
            s.Exec("UPDATE IndexOmittedValues SET stage=$p1 WHERE g=$p0 AND ordinal=$p2",g,(int)OverflowStage.Source,rows);
            return true;
        });
        using(var raw=catalog.OpenSearch(scope,filter))
            That(raw.HasOmissions,"raw scan finds a matching omission late in the pinned generation");
        catalog.Use(s=>
        {
            s.Exec("DELETE FROM Records WHERE g=$p0 AND ordinal=$p1",g,rows);
            return true;
        });
        using(var raw=catalog.OpenSearch(scope,filter))
            That(!raw.HasOmissions,"a body excluded from the generation cannot mark its search incomplete");
        using var canceled=new CancellationTokenSource();
        canceled.Cancel();
        await Fails<OperationCanceledException>(()=>Task.Run(()=>catalog.OpenSearch(scope,filter,false,null,canceled.Token).Dispose()));
        That(catalog.Use(s=>Equals(s.One("SELECT count(*) FROM GenerationPins"),0L),false),"completed and canceled searches release pins");
        Console.WriteLine("PASS omission scope benchmark and generation membership");
    }

    private static ProductParameter Parameter(string name,string selector,Multiplicity policy) =>
        new(new(Guid.NewGuid(),name,selector,Maximum:8,Policy:policy,Separator:", ",ValueLimit:4,CountLimit:8)
            {Overflow=OverflowPolicy.Omit});

    private static async Task<GenerationIdentity> Build(Fixture feed,WorkerClient worker,ProductParameter[] parameters,string body)
    {
        Guid snapshot=await feed.Acquire(Xml("<r>"+body+"</r>"));
        Guid key=feed.Id("gtin");
        var mapper=new FeedMapping(feed.Catalog,worker);
        var profile=await mapper.ProfileSnapshotAsync(feed.Feed,snapshot);
        var plan=new MappingPlan(Fixture.PathToRow,new(),[new(key,"EAN","e","gtin",Policy:Multiplicity.First),
            new(feed.Id("parameters"),"Parametry",".",ProductParameterLimits.Category) {Parameters=parameters}]);
        var draft=feed.Catalog.SaveEditorDraft(feed.Feed,null,plan,[key]);
        var preview=await mapper.PreviewEditorAsync(feed.Feed,snapshot,profile.Id,plan,[key],[1]);
        var revision=feed.Catalog.ConfirmEditorDraft(draft.RevisionId,snapshot,profile.Id,preview.Proof);
        var index=await new FeedIndex(feed.Catalog,worker).BuildAsync(feed.Feed,
            new(IndexMode.Semantic,RevisionId:revision.RevisionId,KeyFields:[key]));
        feed.Catalog.ActivateGeneration(index.Identity,null);
        return index.Identity;
    }

    private static async Task<ExportRecord> First(ExportSource source)
    {
        await foreach(var row in source.Read(default)) return row;
        throw new InvalidOperationException("Empty search export");
    }
}
