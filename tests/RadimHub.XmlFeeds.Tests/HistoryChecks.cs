using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static partial class HistoryChecks
{
    internal sealed class Fixture
    {
        private readonly WorkerClient worker;
        private readonly string input;
        private readonly Dictionary<string,SemanticField> schema;
        internal FeedCatalog Catalog {get;}
        internal Guid Feed {get;}=Guid.NewGuid();
        internal Guid Id(string key)=>schema[key].Id;
        internal static string Segment(string name)=>$"/Element:0:{name.Length}:{name}";
        internal static string PathToRow=>Segment("feed")+Segment("r");
        internal IndexDefinition? Definition {get;private set;}
        internal GenerationIdentity? Active {get;private set;}

        internal Fixture(string root,WorkerClient worker,FeedCatalog? shared=null)
        {
            this.worker=worker;
            Directory.CreateDirectory(root);
            Catalog=shared??new FeedCatalog(Path.Combine(root,"history-catalog"));
            if(shared==null) Catalog.SetProductSchema(true);
            schema=Catalog.ReadSemanticSchema().Fields.ToDictionary(f=>f.Key);
            input=Path.Combine(root,"history-source.xml");
            Catalog.SaveFeed(new(Feed,"Historie · vzorek",[new(Guid.NewGuid(),SourceKind.File,input)],[]));
        }

        internal async Task<Guid> Acquire(string xml)
        {
            await File.WriteAllTextAsync(input,xml);
            return (await new FeedAcquirer(Catalog,worker).AcquireAsync(Feed)).AcquisitionId!.Value;
        }

        internal async Task<GenerationIdentity> Add(string xml,Guid[]? fields=null,string key="e",bool active=true,bool reuse=false,
            string? heightUnit=null,string row="r",IndexMode mode=IndexMode.Semantic)
        {
            var receipt=await Acquire(xml);
            return await Build(receipt,fields,key,active,reuse,heightUnit,row,mode);
        }
        internal async Task<GenerationIdentity> Build(Guid receipt,Guid[]? fields=null,string key="e",bool active=true,bool reuse=false,
            string? heightUnit=null,string row="r",IndexMode mode=IndexMode.Semantic)
        {
            string path=Segment("feed")+Segment(row);
            if(mode==IndexMode.Selective)
                Definition=new(mode,path,Paths:[path+Segment("e")]);
            else if(!reuse || Definition==null)
            {
                var editor=new FeedMapping(Catalog,worker);
                var profile=await editor.ProfileSnapshotAsync(Feed,receipt);
                var columns=new[]{("gtin",key),("mpn","pn"),("name","n"),("stock","q"),("purchase_price","p"),
                    ("currency","c"),("availability","a"),("net_height","h"),("gallery","pic")};
                var mapping=new MappingPlan(path,new(),columns.Where(x=>profile.Paths.Any(p=>p.Path.Canonical==path+Segment(x.Item2)))
                    .Select(x=>Field(x.Item1,x.Item2)).ToArray());
                var draft=Catalog.SaveEditorDraft(Feed,Definition?.RevisionId,mapping,[]);
                var preview=await editor.PreviewEditorAsync(Feed,receipt,profile.Id,mapping,[],[1]);
                var verified=Catalog.ConfirmEditorDraft(draft.RevisionId,receipt,profile.Id,preview.Proof);
                Definition=new(IndexMode.Semantic,path,RevisionId:verified.RevisionId,Fields:fields,
                    KeyFields:mapping.Fields.Any(f=>f.FieldId==Id("gtin")) && (fields==null || fields.Contains(Id("gtin")))?[Id("gtin")]:null);
            }
            var report=await new FeedIndex(Catalog,worker).BuildAsync(Feed,Definition);
            That(report.Identity.AcquisitionId==receipt,"fixture indexed the requested acquisition");
            if(active)
            {
                Catalog.ActivateGeneration(report.Identity,Active?.GenerationId);
                Active=report.Identity;
            }
            return report.Identity;

            MappingField Field(string name,string selector)
            {
                var field=schema[name];
                return new(field.Id,field.Name,selector,field.Category,
                    Policy:field.Multiple?Multiplicity.All:Multiplicity.First, Type:field.Type,
                    Normalization:name!="net_height"?null:heightUnit==null?
                        new(new(PhysicalQuantity.Length,"m"),[new(UnitSourceKind.Inline)]):new(new(PhysicalQuantity.Length,"m"),[],Fixed:new(heightUnit,true)));
            }
        }

        internal HistoryRequest Pair(GenerationIdentity before,GenerationIdentity after)=>
            new(Feed,before.GenerationId,after.GenerationId,new([Id("gtin")]));
    }

    internal static string Xml(params string[] rows)=>"<feed>"+string.Concat(rows)+"</feed>";
    internal static string Item(string identity,string name="",string extra="")=>$"<r><e>{identity}</e><n>{name}</n>{extra}</r>";

    internal static async Task Assortment(string root,WorkerClient worker)
    {
        var f=new Fixture(root,worker);
        var first=await f.Add(Xml(Item("001","Původní","<pn>00-1</pn>"),Item("002","Odebrat","<pn>B</pn>"),
            Item("004","Původní duplikát","<pn>D</pn>")));
        var second=await f.Add(Xml(Item("001","Aktuální","<pn>00-1</pn><e>001</e>"),Item("003","Přidat","<pn>C</pn>"),
            Item("004","Kopie jedna","<pn>D</pn>"),Item("004","Kopie dvě","<pn>D</pn>")),reuse:true);
        var pair=f.Catalog.DefaultHistoryPair(f.Feed);
        That(pair.Before?.Id==first.GenerationId && pair.After?.Id==second.GenerationId,"defaults respect activated generations");
        var inventory=f.Catalog.ReadHistoryInventory(f.Feed,limit:1);
        That(inventory.Generations.Count==2 && inventory.NextGeneration!=null && inventory.Acquisitions.Count==1,
            "bounded inventory includes both defaults");
        var exact=f.Pair(first,second);
        await using(var run=f.Catalog.CompareHistory(exact))
        {
            That(run.Summary is {Added:1,Removed:1,Retained:1,Ambiguous:1,Unverified:0,BeforeRecords:3,AfterRecords:4,Net:null},
                "confirmed presence and absence, distinct counts and multiplicity");
            That(run.Sources[1].Repeated==1,"repeated original identifier recorded");
            var r=run.ReadPage(new(HistoryComparisonState.Retained,"001")).Rows.Single();
            That(r.Name=="Aktuální" && r.NameGeneration==second.GenerationId,"name includes its generation");
            var page=run.ReadPage(new(),size:2);
            That(page.Rows.Count==2 && page.Next!=null && run.ReadPage(new(),page.Next,size:2).Rows.Count==2,
                "global query and stable paging");
            var duplicates=run.ReadPage(new(HistoryComparisonState.Ambiguous)).Rows.Single();
            var members=run.ReadMembers(duplicates.Cursor);
            That(members.Rows.Count==3 && members.Rows.Count(m=>m.Record.Identity==second)==2,"all group members are retained");
            var composite=exact with {Identity=new([f.Id("gtin"),f.Id("mpn")])};
            await using var confirmed=f.Catalog.CompareHistory(composite);
            That(confirmed.ReadPage(new(HistoryComparisonState.Retained)).Rows.Single().Identity.Contains("00-1"),"composite preserves text and boundaries");
            var replacement=await f.Add(Xml(Item("009","Nová generace")),reuse:true);
            That(f.Catalog.DefaultHistoryPair(f.Feed).After?.Id==replacement.GenerationId &&
                run.RecordNavigation().Generations.Contains(first) && run.ReadMembers(r.Cursor).Rows.Select(x=>x.Record.Identity).SequenceEqual([first,second]),
                "new activation never redirects historical record links");
            try {f.Catalog.DeleteGeneration(first.GenerationId);throw new Exception("Expected pinned generation");}
            catch(InvalidOperationException e) when(e.Message=="GenerationInUseOrMissing") { }
        }
        var differentPath=await f.Add(Xml(Item("unused","Produkt","<other>001</other>")),key:"other");
        await using(var uncertain=f.Catalog.CompareHistory(f.Pair(first,differentPath)))
            That(uncertain.Summary is {Compatibility:HistoryIdentityCompatibility.Conditional,Added:0,Removed:0,Retained:0},
                "switching the identity selector requires explicit opt-in");
        await using(var uncertain=f.Catalog.CompareHistory(f.Pair(first,differentPath) with {Identity=new([f.Id("gtin")],AllowConditional:true)}))
            That(uncertain.Summary is {Retained:1,Unverified:2,Net:null},"conditional matching cannot confirm source membership changes");
        var partial=await f.Add(Xml(Item("001","Omezený")),fields:[f.Id("name")]);
        await using(var run=f.Catalog.CompareHistory(f.Pair(first,partial)))
            That(run.Summary is {Compatibility:HistoryIdentityCompatibility.Unknown,Added:0,Removed:0,Unusable:1},
                "omitted identity never implies removal");
        var redo=await f.Build(partial.AcquisitionId!.Value);
        await using(var run=f.Catalog.CompareHistory(f.Pair(partial,redo)))
            That(run.Summary is {SameSource:true,Added:0,Removed:0},"reinterpretation of the same acquisition is not assortment change");
        var candidate=await f.Add(Xml(Item("007","Kandidát")),active:false);
        try {await using var run=f.Catalog.CompareHistory(f.Pair(partial,candidate));throw new Exception("Expected unavailable candidate");}
        catch(InvalidOperationException e) when(e.Message=="HistoryGenerationUnavailable") { }
        await using(var run=f.Catalog.CompareHistory(f.Pair(partial,candidate) with {IncludeCandidates=true}))
            That(run.Sources[1].Generation.Kind==HistoryGenerationKind.Candidate,"candidates are explicit");
        await using(var run=HistorySession.Run(f.Catalog,exact,null,default,new(Records:1)))
            That(run.Summary is {InputLimit:"Records",Added:0,Removed:0,Net:null},"partial materialization does not prove absence");
        using var stopped=new CancellationTokenSource();
        try
        {
            await using var run=HistorySession.Run(f.Catalog,exact,null,stopped.Token,new(SqlStep:_=>stopped.Cancel()));
            throw new Exception("Expected cancellation");
        }
        catch(OperationCanceledException) when(stopped.IsCancellationRequested) { }
        var selective=await f.Add(Xml(Item("001","Selektivní")),mode:IndexMode.Selective);
        await using(var run=f.Catalog.CompareHistory(f.Pair(first,selective)))
            That(run.Summary is {Added:0,Removed:0,Compatibility:HistoryIdentityCompatibility.Unknown},"selective index without semantic identity");
        var otherRow=await f.Add("<feed><row><e>001</e><n>Nová cesta</n></row></feed>",row:"row");
        await using(var run=f.Catalog.CompareHistory(f.Pair(first,otherRow)))
            That(run.Summary is {Added:0,Removed:0,Compatibility:HistoryIdentityCompatibility.Conditional},"changed record path requires opt-in");
        var badKey=await f.Add(Xml(Item("001","Více hodnot","<e>002</e>"),"<r><n>Bez klíče</n></r>"),reuse:false);
        await using(var run=f.Catalog.CompareHistory(f.Pair(first,badKey)))
            That(run.Summary is {Added:0,Removed:0,Unusable:2} && run.ReadMembers(null).Rows.Any(x=>x.KeyStatus==HistoryKeyStatus.Ambiguous),
                "several raw identifiers and missing keys are unresolved");
        var check=f.Catalog.StoreAttempt(new(Guid.NewGuid(),f.Feed,UpdateOperation.Check,DateTimeOffset.UtcNow,0,badKey.GenerationId)
            {State=UpdateState.Unchanged,Ended=DateTimeOffset.UtcNow});
        f.Catalog.DeleteGeneration(first.GenerationId);
        var review=f.Catalog.ReadHistoryInventory(f.Feed);
        That(review.Attempts.Contains(check) && review.Generations.Single(g=>g.Id==first.GenerationId).Kind==HistoryGenerationKind.Deleted &&
            review.Generations.Count(g=>g.Id==badKey.GenerationId)==1,"unchanged attempt and deletion remain separate evidence");
        That((long)f.Catalog.Use(s=>s.One("SELECT count(*) FROM GenerationPins"),false)! == 0 &&
            !Directory.EnumerateFileSystemEntries(Path.Combine(f.Catalog.Root,"staging","analysis")).Any(),"pins and spool released");
        Console.WriteLine("PASS G3.2 exact and composite identities; directional assortment; duplicates; pinned detail; coverage; reindex; paging; cancellation and cleanup");
    }
}
