using System.Net;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class SearchWorkspaceChecks
{
    internal static async Task Run(string root,WorkerClient worker)
    {
        var catalog=new FeedCatalog(Path.Combine(root,"search"));
        catalog.SetProductSchema(true);
        var fields=catalog.ReadSemanticSchema().Fields.ToDictionary(f=>f.Key);
        var group=new FeedGroup(Guid.NewGuid(),"Syntetická skupina");
        catalog.SaveGroup(group);
        string longValue="Dlouhý text "+new string('ž',13500);
        var first=await Add("A","<feed>"+string.Concat(Enumerable.Range(0,44).Select(i=>
            $"<product code='00017'><name>Jantarová lampa {i:00}</name><text>{longValue}</text></product>"))+"</feed>");
        var second=await Add("B","<shop><row><identifier>00017</identifier><title>Stolní lampa</title></row></shop>");
        var only=await Add("C","<a><b>00017</b></a>");
        var absent=await Add("D","<document/>");
        var index=new FeedIndex(catalog,worker);
        var a=await Semantic(first,["gtin","name","description"],["@code","name","text"],trigram:true);
        var b=await Semantic(second,["gtin","name"],["identifier","title"],trigram:false);
        var c=await index.BuildAsync(only.Id,new(IndexMode.Structural));
        catalog.ActivateGeneration(c.Identity,null);

        using var search=catalog.OpenSearch(new(Groups:[group.Id]),new(Fields:[fields["gtin"].Id]));
        That(search.Coverage.Count==4 && search.Generations.Count==2 && search.MissingIndexes.Order().SequenceEqual(new[]{only.Id,absent.Id}.Order()),"exact coverage");
        That(search.Coverage.Single(p=>p.Feed==only.Id).Kind==SearchCoverageKind.StructureOnly &&
            search.Coverage.Single(p=>p.Feed==absent.Id).Kind==SearchCoverageKind.NoIndex,"coverage reasons");
        using(var noField=catalog.OpenSearch(new(Feeds:[second.Id]),new(Fields:[fields["description"].Id])))
            That(noField.Coverage.Single().Kind==SearchCoverageKind.MissingFieldOrPath && noField.Generations.Count==0,"missing GUID");
        var cursor=search.Query("00017",new(PageSize:5,Maximum:9));
        var page=cursor.Next();
        That(page.Count==5 && page.All(h=>h.Value=="00017") && cursor.End==SearchEnd.More,"leading zero and page one");
        var checkpoint=cursor.Fork();
        That(cursor.Next().Count==4 && cursor.End==SearchEnd.Maximum && checkpoint.Next().Count==4,"bounded keyset checkpoint");
        using(var stop=new CancellationTokenSource())
        {
            stop.Cancel();
            await Fails<OperationCanceledException>(()=>Task.Run(()=>search.Query("00017").Next(stop.Token)));
        }
        var bulk=search.Bulk(["00017","00017","17"]);
        That(bulk.Items[0].UniqueRecords==45 && bulk.Items[0].Feeds==2 && bulk.Items[1].UniqueRecords==45 &&
            bulk.Items[2].Disposition==BulkDisposition.Unknown && !bulk.Complete,"bulk duplicate input and partial no-match");
        using(var stop=new CancellationTokenSource())
        {
            stop.Cancel();
            var canceled=search.Bulk(["00017"],cancellation:stop.Token);
            That(canceled.Diagnostic=="Canceled" && !canceled.Items[0].Evaluated,"canceled counts unknown");
        }
        using(var text=catalog.OpenSearch(new(Feeds:[first.Id,second.Id]),new(Fields:[fields["name"].Id])))
        {
            That(text.Query("Jant",new(MatchMode.Prefix)).Next().Count==44,"prefix");
            That(text.Query("lampa Jantarová",new(MatchMode.Words,false)).Next().Count==44,"tokens");
            That(text.Query("Jantarová lampa",new(MatchMode.Phrase,false)).Next().Count==44,"phrase");
        }
        using(var sub=catalog.OpenSearch(new(Feeds:[first.Id,second.Id]),new(Fields:[fields["name"].Id]),requireTrigram:true))
            That(sub.Query("ntaro",new(MatchMode.Substring,false)).Next().Count==44 &&
                sub.Coverage.Single(r=>r.Feed==second.Id).Kind==SearchCoverageKind.NoTrigram,"substring and coverage");
        var hit=page.First(h=>h.Identity.FeedId==first.Id);
        var id=new SearchRecord(hit.Identity,hit.Ordinal);
        var projected=search.Project([id],[fields["gtin"].Id,fields["name"].Id]);
        That(projected.Rows.Single(v=>v.Field==fields["gtin"].Id).Text=="00017" &&
            projected.Rows.Any(v=>v.Interpreted && v.Text!.StartsWith("Jantarová")),"page projection");
        var detail=search.OpenDetail(hit.Identity,hit.Ordinal);
        That(detail.Limited && detail.Paths.Values.Any(p=>p.LocalName=="code"),"bounded original XML detail");
        var values=search.RecordValues(id);
        var original=values.Rows.First(v=>v.Field==fields["description"].Id && !v.Interpreted);
        That(search.ReadValue(id.Identity,id.Ordinal,original.Id)==longValue,"complete long indexed value");
        using(var path=catalog.OpenSearch(new(Feeds:[first.Id]),new(Paths:[hit.Path])))
            That(path.Query("00017").Next().Count==44,"exact structural path");
        That(!search.HasNewerGenerations(),"consistent pinned result");
        await File.WriteAllTextAsync(first.Sources[0].Location,"<feed><product code='00018'><name>Nová lampa</name><text>Nové</text></product></feed>");
        await new FeedAcquirer(catalog,worker).AcquireAsync(first.Id);
        var newer=await index.BuildAsync(first.Id,new(IndexMode.Semantic,RevisionId:a.Identity.RevisionId,Trigram:true));
        catalog.ActivateGeneration(newer.Identity,a.Identity.GenerationId);
        search.Renew(TimeSpan.FromMinutes(3));
        That(search.HasNewerGenerations() && search.OpenDetail(hit.Identity,hit.Ordinal).Identity==a.Identity &&
            search.ReadValue(id.Identity,id.Ordinal,original.Id)==longValue,"old generation survives activation");
        int pins=catalog.Use(s=>(int)(long)s.One("SELECT count(*) FROM GenerationPins")!,false);
        search.Dispose();
        That(pins==2 && catalog.Use(s=>Equals(s.One("SELECT count(*) FROM GenerationPins"),0L),false),"pins released");
        await Fails<InvalidOperationException>(()=>Task.Run(()=>search.RecordValues(id)));
        using(var expired=catalog.OpenSearch(new(Feeds:[second.Id])))
        {
            catalog.Use(s=>{s.Exec("UPDATE GenerationPins SET expires=0");return true;});
            await Fails<InvalidOperationException>(()=>Task.Run(()=>expired.Query("00017").Next()));
        }
        Console.WriteLine("PASS exact/prefix/tokens/phrase/substring/GUID/path, scopes and coverage, bounded keysets, bulk, long values and pinned generations");

        foreach(string url in new[]{"file:///C:/sample.png","http://127.0.0.1/a","https://[::1]/a","https://169.254.169.254/a",
            "https://user:password@example.com/a","http://example.com/a?secret=x","https://example.com:81/a","https://example.com/a#part"})
            That(!ProductImageSource.TryUrl(url,out _),"unsafe image URL");
        var publicUri=new Uri("https://example.com/a");
        var source=new Source(Guid.Empty,SourceKind.Http,publicUri.AbsoluteUri);
        That(ProductImageSource.TryUrl(publicUri.AbsoluteUri,out _) &&
            !HttpSource.AllowsAddress(source,new Uri("https://different.example/a"),IPAddress.Parse("8.8.8.8")) &&
            !HttpSource.AllowsAddress(source,publicUri,IPAddress.Parse("192.168.0.7")),"same-origin redirect and connected endpoint enforcement");
        await Fails<InvalidDataException>(()=>Task.Run(()=>HttpSource.ValidateTarget(source,publicUri,new Uri("http://127.0.0.1/private.png"))));
        Console.WriteLine("PASS image scheme/auth/local/private/port checks and shared redirect/endpoint policy");

        async Task<Feed> Add(string name,string xml)
        {
            string file=Path.Combine(root,name+".xml");
            await File.WriteAllTextAsync(file,xml);
            var feed=new Feed(Guid.NewGuid(),name,[new(Guid.NewGuid(),SourceKind.File,file)],[group.Id]);
            catalog.SaveFeed(feed);
            await new FeedAcquirer(catalog,worker).AcquireAsync(feed.Id);
            return feed;
        }
        async Task<GenerationReport> Semantic(Feed feed,string[] keys,string[] selectors,bool trigram)
        {
            var mapper=new FeedMapping(catalog,worker);
            var snapshot=catalog.Load(feed.Id).LastSuccess!.AcquisitionId!.Value;
            var profile=await mapper.ProfileSnapshotAsync(feed.Id,snapshot);
            var record=profile.Paths.Single(p=>p.Path.LocalName is "row" or "product");
            var plan=new MappingPlan(record.Path.Canonical,new(),keys.Select((key,i)=>
            {
                var field=fields[key];
                return new MappingField(field.Id,field.Name,selectors[i],field.Category,Policy:Multiplicity.First,Type:field.Type);
            }).ToArray());
            var draft=catalog.SaveEditorDraft(feed.Id,null,plan,[]);
            var proof=await mapper.PreviewEditorAsync(feed.Id,snapshot,profile.Id,plan,[],[1]);
            var rev=catalog.ConfirmEditorDraft(draft.RevisionId,snapshot,profile.Id,proof.Proof);
            var built=await index.BuildAsync(feed.Id,new(IndexMode.Semantic,RevisionId:rev.RevisionId,Trigram:trigram));
            catalog.ActivateGeneration(built.Identity,null);
            return built;
        }
    }

    internal static async Task Reference(string root,WorkerClient worker,string reference)
    {
        try
        {
            string copy=Path.Combine(root,"reference.xml");
            await using(var original=ViewerFiles.OpenLocal(Path.GetFullPath(reference)))
            {
                That(original.Length<=1<<20,"small reference only");
                await using var destination=File.Create(copy);
                await original.CopyToAsync(destination);
            }
            var catalog=new FeedCatalog(Path.Combine(root,"reference"));
            var feed=new Feed(Guid.NewGuid(),"Referenční XML",[new(Guid.NewGuid(),SourceKind.File,copy)],[]);
            catalog.SaveFeed(feed);
            await new FeedAcquirer(catalog,worker).AcquireAsync(feed.Id);
            const string record="/Element:0:4:SHOP/Element:0:9:SHOP_ITEM";
            string ean=record+"/Element:0:3:EAN";
            var index=await new FeedIndex(catalog,worker).BuildAsync(feed.Id,new(IndexMode.Selective,record,[ean]));
            catalog.ActivateGeneration(index.Identity,null);
            using var nav=catalog.OpenNavigation(new(Feeds:[feed.Id]));
            var detail=nav.OpenNode(index.Identity,record,1);
            var identifier=nav.RecordValues(new(index.Identity,detail.Ordinal)).Rows.First(v=>!string.IsNullOrEmpty(v.Text)).Text!;
            using var search=catalog.OpenSearch(new(Feeds:[feed.Id]),new(Paths:[ean]));
            var hits=search.Query(identifier).Next();
            That(hits.Any(h=>h.Ordinal==detail.Ordinal) && hits.All(h=>h.Value==identifier),"reference exact lookup");
            Console.WriteLine("PASS one small reference feed, selective identifier lookup and generation-bound record detail");
        }
        catch(Exception error) { throw new InvalidOperationException("Reference F5 verification failed: "+error.GetType().Name); }
    }
}
