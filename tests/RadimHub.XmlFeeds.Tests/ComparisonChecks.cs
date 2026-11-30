using System.Diagnostics;
using System.Text;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class ComparisonChecks
{
    private sealed class Progress(Action<ComparisonStage> see) : IProgress<ComparisonStage>
    { public void Report(ComparisonStage value)=>see(value); }

    internal sealed record Fixture(FeedCatalog Catalog,WorkerClient Worker,string Root,Dictionary<string,SemanticField> Schema)
    {
        internal Guid Id(string key)=>Schema[key].Id;

        internal async Task<(Guid Feed,GenerationIdentity Identity,IndexDefinition Definition)> Add(string name,string root,string row,
            string xml,bool legacy=false,bool assumed=false,Guid[]? fields=null,IndexMode mode=IndexMode.Semantic)
        {
            string file=Path.Combine(Root,$"{Guid.NewGuid():N}.xml");
            await File.WriteAllTextAsync(file,xml);
            var feed=new Feed(Guid.NewGuid(),name,[new(Guid.NewGuid(),SourceKind.File,file)],[]);
            Catalog.SaveFeed(feed);
            var index=new FeedIndex(Catalog,Worker);
            Guid receipt=(await new FeedAcquirer(Catalog,Worker).AcquireAsync(feed.Id)).AcquisitionId!.Value;
            static string Segment(string text)=>$"/Element:0:{text.Length}:{text}";
            string path=Segment(root)+Segment(row);
            var definition=new IndexDefinition(mode,path,Paths:mode==IndexMode.Selective?[path+Segment("e")]:null,Fields:fields);
            if(mode==IndexMode.Semantic)
            {
                var loader=new FeedMapping(Catalog,Worker);
                var profile=await loader.ProfileSnapshotAsync(feed.Id,receipt);
                var mapping=new MappingPlan(path,new(),new[]
                {
                    Field("gtin","e"),Field("brand","brand"),Field("mpn","pn"),Field("name","n"),Field("stock","q"),
                    Field("purchase_price","p"),Field("currency","c"),Field("availability","a"),Field("gallery","pic"),
                    Field("net_height","h",legacy?null:new(new(PhysicalQuantity.Length,"m"),assumed?[]:[new(UnitSourceKind.Inline)],
                        Fixed:assumed?new("mm"):null))
                }.Where(x=>profile.Paths.Any(p=>p.Path.Canonical==path+Segment(x.Selector))).ToArray());
                var draft=Catalog.SaveEditorDraft(feed.Id,null,mapping,[]);
                var preview=await loader.PreviewEditorAsync(feed.Id,receipt,profile.Id,mapping,[],[1]);
                var confirmed=Catalog.ConfirmEditorDraft(draft.RevisionId,receipt,profile.Id,preview.Proof);
                definition=definition with {RevisionId=confirmed.RevisionId};
            }
            var report=await index.BuildAsync(feed.Id,definition);
            Catalog.ActivateGeneration(report.Identity,null);
            return (feed.Id,report.Identity,definition);

            MappingField Field(string key,string selector,UnitNormalization? units=null)
            {
                var field=Schema[key];
                return new(field.Id,field.Name,selector,field.Category,Policy:field.Multiple?Multiplicity.All:Multiplicity.First,
                    Type:field.Type,Normalization:units);
            }
        }
    }

    internal static Fixture Setup(string root,WorkerClient worker)
    {
        var catalog=new FeedCatalog(Path.Combine(root,"compare"));
        catalog.SetProductSchema(true);
        return new(catalog,worker,root,catalog.ReadSemanticSchema().Fields.ToDictionary(f=>f.Key));
    }

    internal static async Task Harden(string root,WorkerClient worker)
    {
        var f=Setup(root,worker);
        var a=await f.Add("Alfa","feed","r","""
            <feed><r><e>001</e><q>2</q><h>850</h><p>10</p></r><r><e>002</e><q>5</q><h>600</h><p>30</p></r></feed>
            """,assumed:true);
        var b=await f.Add("Beta","feed","r","""
            <feed><r><e>003</e><q>8</q><h>80 cm</h><p>10</p><c>CZK</c></r>
            <r><e>001</e><q>2</q><h>90 cm</h><p>20</p><c>CZK</c></r><r><e>002</e><q>5</q><h>60 cm</h><p>30</p><c>CZK</c></r></feed>
            """);
        var request=new ComparisonRequest(new([a.Feed,b.Feed]),[f.Id("gtin")],[f.Id("net_height"),f.Id("purchase_price")],a.Feed,
            AllowAssumedUnits:true,Price:new(AssumeCurrency:"CZK",AssumeTaxBasis:"netto",AssumeQuantityBasis:"1 ks"));
        await using(var compared=f.Catalog.Compare(request))
        {
            var row=compared.Page(identity:"001").Rows.Single();
            var detail=compared.Detail(row.Cursor);
            That(row is {Differences:2,Conditional:true,Incomplete:false,VerifiedDifferences:0} && detail is {Conditional:true,Incomplete:false},
                "reference assumptions propagate without classifying a complete row as incomplete");
            var proved=detail.Fields[0].Cells.Single(x=>x.Feed==b.Feed);
            That(proved is {Conditional:false,ComparisonConditional:true,Origins:[UnitOrigin.Declared]} &&
                detail.Fields[1].Ranges.Single().Conditional && detail.Fields[1].Cells.All(x=>x.ComparisonConditional),"individual proof stays intact");
            That(compared.Page(ComparisonFilter.Conditional).Rows.Any(x=>x.Cursor==row.Cursor) &&
                !compared.Page(ComparisonFilter.VerifiedDifferences).Rows.Any(x=>x.Cursor==row.Cursor) &&
                !compared.Page(ComparisonFilter.Incomplete).Rows.Any(x=>x.Cursor==row.Cursor),"global conditional and confirmed filters match row flags");
        }

        var stock=f.Schema["stock"];
        var source=new ComparisonSource(Guid.NewGuid(),"",null,ComparisonCoverage.Complete,
            new Dictionary<Guid,ComparisonFieldCoverage>{{stock.Id,ComparisonFieldCoverage.Indexed}},false,false,false,1,1,Exhausted:true);
        var group=request with { Reference=null, Fields=[stock.Id], RelativeTolerance=50, AbsoluteTolerance=0 };
        foreach(var (values,outside,spans) in new (string[][],bool,bool)[]
        {
            ([["1"],["2"],["3"]],true,true), ([["-2"],["-4"]],false,true), ([["0"],["0"]],false,true),
            ([["0"],["-2"]],true,true), ([["1","2"],["2","1"]],false,false),
            ([["1","4"],["2","1"]],true,false), ([["1","2"],["1"]],true,false)
        })
        {
            var first=Group(values,group);
            var reversed=Group(values.Reverse().ToArray(),group);
            That(first.OutsideTolerance==outside && reversed.OutsideTolerance==outside && first.State==reversed.State &&
                first.Ranges.Any()==spans,"symmetric range and tolerance ignore feed order");
        }
        That(!Group([["0"],["-2"]],group with {AbsoluteTolerance=2}).OutsideTolerance &&
            Group([["0"],["0"]],group).Cells.All(x=>x.RelativePercent==null) &&
            Group([["1","2"],["2","1"]],group with {AsSet=true}).State==ComparisonValueState.Equal,
            "absolute tolerance and zero handling and set normalization");
        var scalar=request with {Fields=[f.Id("stock")]};
        await using(var limited=ComparisonSession.Run(f.Catalog,scalar,null,default,new(Records:3)))
        {
            var row=limited.Page(identity:"003").Rows.Single();
            var detail=limited.Detail(row.Cursor);
            That(limited.Summary is {InputLimit:"Records",ResultLimit:null} && row.Incomplete && detail.Incomplete &&
                row.Reference==ComparisonPresence.Absent && limited.Page(ComparisonFilter.MissingReference).Rows.Any(r=>r.Cursor==row.Cursor) &&
                limited.Page(ComparisonFilter.NoDifferences).Rows.Count==0,"partial inputs preserve known absence but cannot prove equality");
        }
        await using(var one=ComparisonSession.Run(f.Catalog,scalar,null,default,new(ResultBatch:1,ResultGroups:1)))
        {
            var row=one.Page(ComparisonFilter.NoDifferences).Rows.Single();
            That(one.Summary is {InputLimit:null,ResultLimit:"Groups",UniqueIdentities:1} && !row.Incomplete &&
                !one.Detail(row.Cursor).Incomplete && one.Page(ComparisonFilter.Incomplete).Rows.Count==0,"result-only limit leaves committed rows complete");
        }
        await using(var timed=ComparisonSession.Run(f.Catalog,scalar,null,default,new(ResultDuration:TimeSpan.Zero)))
            That(timed.Summary is {InputLimit:null,ResultLimit:"Time",Records:5,UniqueIdentities:0},"result deadline has distinct completeness");
        foreach(var stage in new[]{ComparisonStage.Identities,ComparisonStage.Values})
        {
            using var stop=new CancellationTokenSource();
            bool hit=false;
            try
            {
                await using var unexpected=ComparisonSession.Run(f.Catalog,scalar,null,stop.Token,new(SqlStep:phase=>
                {if(phase==stage){hit=true;stop.Cancel();}}));
                throw new InvalidOperationException("Expected SQLite interruption");
            }
            catch(OperationCanceledException) when(hit && stop.IsCancellationRequested) { }
        }
        string staging=Path.Combine(f.Catalog.Root,"staging","analysis");
        That(!Directory.EnumerateFileSystemEntries(staging).Any() && f.Catalog.ReadStorage(a.Feed).Pinned==0 && f.Catalog.ReadStorage(b.Feed).Pinned==0,
            "cancellation drains pins and temp resources");
        using(var active=AnalyticalStore.Open(f.Catalog.Root))
        {
            active.Session.Exec("CREATE TABLE alive(n INT)");
            string live=Directory.EnumerateDirectories(staging).Single();
            using var child=Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
            {UseShellExecute=false,CreateNoWindow=true,ArgumentList={"g11-orphan",f.Catalog.Root}})!;
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
            That(child.ExitCode==77,"orphan process ended before cleanup");
            string orphan=Directory.EnumerateDirectories(staging).Single(p=>p!=live);
            string unrelated=Directory.CreateDirectory(Path.Combine(staging,Guid.NewGuid().ToString("N"))).FullName;
            await File.WriteAllTextAsync(Path.Combine(unrelated,"analysis.db"),"foreign");
            AnalyticalStore.Sweep(staging);
            That(!Directory.Exists(orphan) && Directory.Exists(live) && File.Exists(Path.Combine(unrelated,"analysis.db")),
                "cleanup removes only a claimed orphan and protects active and unrelated files");
        }
        Console.WriteLine("PASS G1.1 assumptions, symmetric tolerance, phase completeness, SQLite interrupts and owned orphan cleanup");

        ComparisonField Group(string[][] items,ComparisonRequest configuration)
        {
            var sources=items.Select(_=>source with {Feed=Guid.NewGuid()}).ToArray();
            return ComparisonRules.Compare(stock,configuration,sources,items.Select(_=>1L).ToArray(),
                items.Select(v=>new ComparisonPayload([],new(){{stock.Id,new() {Interpreted=[..v]}}})).ToArray());
        }
    }

    internal static async Task Run(string root,WorkerClient worker)
    {
        var f=Setup(root,worker);
        var a=await f.Add("Alfa","feed","r", """
            <feed><r><e>001</e><e>001</e><brand>AB</brand><pn>C</pn><n>Svítidlo</n><q>2</q><p>10</p><c>CZK</c><a>skladem</a><pic>x</pic><pic>y</pic><h>850 mm</h></r>
            <r><e>002</e><brand>A</brand><pn>BC</pn><n>Výhradní</n><q>0</q><p>99</p><c>CZK</c><a></a><h>1 m</h></r>
            <r><e>100</e><brand>Sam</brand><pn> P-1 </pn><q>0</q><p>9</p><c>CZK</c><h>1 m</h></r></feed>
            """);
        var b=await f.Add("Beta","catalog","entry", """
            <catalog><entry><e>001</e><brand>AB</brand><pn>C</pn><n>Svítidlo</n><q>10</q><p>20</p><c>CZK</c><a>objednat</a><pic>y</pic><pic>x</pic><h>85 cm</h></entry>
            <entry><e>1</e><brand>A</brand><pn>BC</pn><q>1</q><p>5</p><c>EUR</c><pic>z</pic><h>1 m</h></entry>
            <entry><e>003</e><brand>jiná</brand><q>7</q><p>7</p><c>EUR</c><h>1 m</h></entry>
            <entry><e>100</e><brand>SAM</brand><pn>P-1</pn><q>4</q><p>9</p><c>EUR</c><h>2 m</h></entry></catalog>
            """);
        var c=await f.Add("Gama","items","product", """
            <items><product><e>001</e><brand>AB</brand><pn>C</pn><q>2</q><h>0.85</h></product>
            <product><e>005</e><brand>R</brand><pn>x</pn><q>3</q><h>0.4</h></product>
            <product><e>005</e><brand>R</brand><pn>x</pn><q>7</q><h>0.4</h></product>
            <product><e>8</e><e>9</e><brand>Z</brand><pn>z</pn><q>9</q><h>0.4</h></product></items>
            """,legacy:true);
        var no=Guid.NewGuid();
        f.Catalog.SaveFeed(new(no,"Bez indexu",[new(Guid.NewGuid(),SourceKind.File,Path.Combine(root,"not-indexed.xml"))],[]));
        var st=await f.Add("Struktura","feed","r","<feed><r><e>001</e></r></feed>",mode:IndexMode.Structural);
        var se=await f.Add("Cesty","feed","r","<feed><r><e>001</e></r></feed>",mode:IndexMode.Selective);
        var part=await f.Add("Jen identita","feed","r","<feed><r><e>333</e><q>2</q></r></feed>",fields:[f.Id("gtin")]);
        var group=new FeedGroup(Guid.NewGuid(),"Dodavatelé");f.Catalog.SaveGroup(group);
        f.Catalog.SaveFeed(f.Catalog.Load(a.Feed).Definition with {Groups=[group.Id]});
        f.Catalog.SaveFeed(f.Catalog.Load(b.Feed).Definition with {Groups=[group.Id]});
        var request=new ComparisonRequest(new([c.Feed],[group.Id]),[f.Id("gtin")],
            [f.Id("name"),f.Id("stock"),f.Id("purchase_price"),f.Id("availability"),f.Id("net_height"),f.Id("gallery")],a.Feed,
            Price:new(AssumeTaxBasis:"netto",AssumeQuantityBasis:"1 ks"));
        await using(var session=f.Catalog.Compare(request))
        {
            var summary=session.Summary;
            That(summary is {Feeds:3,SearchedFeeds:3,Records:11,UsableRecords:10,Ambiguous:1,UnusableRecords:1},"comparison counters and overlapping scope");
            var first=session.Page(size:2);
            var next=session.Page(after:first.Next,size:2);
            That(first.Next!=null && first.Rows.Select(x=>x.Cursor).Intersect(next.Rows.Select(x=>x.Cursor)).Count()==0,"keyset pages do not repeat");
            var shared=session.Page(identity:"001").Rows.Single();
            That(shared is {Feeds:3,Records:3,Identity:"001"} && session.Page().Rows.Any(r=>r.Identity=="1"),"GTIN leading zero preserved");
            var detail=session.Detail(shared.Cursor);
            var stock=detail.Fields.Single(x=>x.Id==f.Id("stock"));
            That(stock.Ranges.Single() is {Low:"2",High:"10",Span:"8"} && stock.State==ComparisonValueState.Different,"exact decimal ordering and range");
            That(stock.Cells.Single(x=>x.Feed==b.Feed) is {AbsoluteDifference:"8",RelativePercent:"400",WithinTolerance:false},"numeric reference differences");
            That(detail.Fields.Single(x=>x.Id==f.Id("name")).Cells.Single(x=>x.Feed==b.Feed).State==ComparisonValueState.Equal &&
                 detail.Fields.Single(x=>x.Id==f.Id("availability")).State==ComparisonValueState.Different,"text equality and differences");
            That(detail.Fields.Single(x=>x.Id==f.Id("purchase_price")).Ranges.Single() is {Basis:"CZK",Low:"10",High:"20",Conditional:true},"supported price context and sources");
            var dimensions=detail.Fields.Single(x=>x.Id==f.Id("net_height"));
            That(dimensions.Ranges.Single() is {Low:"0.85",High:"0.85"} &&
                dimensions.Cells.Single(x=>x.Feed==c.Feed).Diagnostic=="HistoricalUnit","normalized dimensions and unproven legacy value");
            var duplicate=session.Page(ComparisonFilter.Ambiguous).Rows.Single();
            That(duplicate.Identity=="005" && session.Members(duplicate.Cursor,size:1).Next!=null &&
                session.Members(duplicate.Cursor).Rows.Count==2,"all distinct records remain available when the key repeats");
            var only=session.Page(identity:"002").Rows.Single();
            var availability=session.Detail(only.Cursor).Fields.Single(x=>x.Id==f.Id("availability"));
            That(availability.Cells.Single(x=>x.Feed==a.Feed).State==ComparisonValueState.Empty &&
                session.Detail(only.Cursor).Presence.Single(x=>x.Source.Feed==b.Feed).Presence==ComparisonPresence.Absent &&
                session.Detail(only.Cursor).Presence.Single(x=>x.Source.Feed==c.Feed).Presence==ComparisonPresence.NotFoundInPart,"empty, certain and partial absence");
            var atZero=session.Detail(session.Page(identity:"100").Rows.Single().Cursor);
            That(atZero.Fields.Single(x=>x.Id==f.Id("stock")).Cells.Single(x=>x.Feed==b.Feed) is {RelativePercent:null,Diagnostic:"ZeroReference"} &&
                atZero.Fields.Single(x=>x.Id==f.Id("purchase_price")).Ranges.Length==0,"zero basis and different currencies");
        }
        await using(var coverage=f.Catalog.Compare(request with {Scope=new([a.Feed,b.Feed,no,st.Feed,se.Feed,part.Feed])}))
        {
            That(coverage.Sources.Single(x=>x.Feed==no).Coverage==ComparisonCoverage.NoIndex &&
                 coverage.Sources.Single(x=>x.Feed==st.Feed).Coverage==ComparisonCoverage.StructureOnly &&
                 coverage.Sources.Single(x=>x.Feed==se.Feed).Coverage==ComparisonCoverage.MissingIdentity &&
                 coverage.Sources.Single(x=>x.Feed==part.Feed).Coverage==ComparisonCoverage.Partial,"actual index coverage types");
            var details=coverage.Detail(coverage.Page(identity:"001").Rows.Single().Cursor);
            That(details.Presence.Single(p=>p.Source.Feed==no).Presence==ComparisonPresence.Unknown,"no index is not evidence of absence");
        }
        await using(var exact=f.Catalog.Compare(request with {Scope=new([a.Feed,b.Feed]),Identity=[f.Id("brand"),f.Id("mpn")],Fields=[]}))
        await using(var folded=f.Catalog.Compare(request with {Scope=new([a.Feed,b.Feed]),Identity=[f.Id("brand"),f.Id("mpn")],Fields=[],
                        IgnoreCase=true,TrimIdentity=true}))
        {
            That(exact.Page().Rows.Count==4 && folded.Page().Rows.Count==3 && folded.Summary.UnusableRecords==1,"explicit case and trim for composite keys");
            That(folded.Page().Rows.Count(r=>r.Feeds==2)==3,"length-safe composite boundaries and sort order");
        }
        await using(var configured=f.Catalog.Compare(request with {AsSet=true,RelativeTolerance=401,AllowHistoricalUnits=true}))
        {
            var detail=configured.Detail(configured.Page(identity:"001").Rows.Single().Cursor);
            That(detail.Fields.Single(x=>x.Id==f.Id("gallery")).Cells.Single(x=>x.Feed==b.Feed).State==ComparisonValueState.Equal &&
                detail.Fields.Single(x=>x.Id==f.Id("stock")).Cells.Single(x=>x.Feed==b.Feed).WithinTolerance==true &&
                detail.Fields.Single(x=>x.Id==f.Id("net_height")).Cells.Single(x=>x.Feed==c.Feed).Conditional,"sets, relative tolerance and explicit historical consent");
        }
        await using(var strictPrice=f.Catalog.Compare(request with {Price=null,AbsoluteTolerance=8}))
        {
            var detail=strictPrice.Detail(strictPrice.Page(identity:"001").Rows.Single().Cursor);
            That(detail.Fields.Single(x=>x.Id==f.Id("purchase_price")).Cells[0].Diagnostic=="PriceBasis" &&
                detail.Fields.Single(x=>x.Id==f.Id("stock")).Cells.Single(x=>x.Feed==b.Feed).WithinTolerance==true,"missing tax basis and absolute tolerance");
        }
        var d=await f.Add("Odhad","feed","r","<feed><r><e>001</e><h>850</h></r></feed>",assumed:true);
        var multi=await f.Add("Omezená galerie","feed","r","<feed><r><e>001</e>"+
            string.Concat(Enumerable.Range(0,33).Select(i=>$"<pic>obrazek-{i}.png</pic>"))+"</r></feed>");
        f.Catalog.Use(s=>
        {
            s.Exec("""
                UPDATE IndexedValues SET unit=json_remove(unit,'$.Conversion.InterpretationVersion')
                WHERE interpreted=1 AND field=$p0 AND g=(SELECT g FROM FeedGenerations WHERE id=$p1)
                """,f.Id("net_height").ToString(),b.Identity.GenerationId.ToString());
            return true;
        });
        var physical=request with {Scope=new([a.Feed,b.Feed,d.Feed,multi.Feed]),Fields=[f.Id("net_height"),f.Id("gallery")]};
        await using(var strict=f.Catalog.Compare(physical))
        await using(var optIn=f.Catalog.Compare(physical with {AllowHistoricalUnits=true,AllowAssumedUnits=true}))
        {
            var strictDetail=strict.Detail(strict.Page(identity:"001").Rows.Single().Cursor);
            var units=strictDetail.Fields[0].Cells;
            That(units.Single(x=>x.Feed==b.Feed).Diagnostic=="HistoricalUnit" &&
                units.Single(x=>x.Feed==d.Feed).Diagnostic=="AssumedUnit","F6.1 proof and manually assumed unit are excluded by default");
            That(strictDetail.Fields[1].Cells.Single(x=>x.Feed==multi.Feed) is {State:ComparisonValueState.Unknown,Diagnostic:"Limited"},
                "truncated multivalued detail is never comparable");
            var assumed=optIn.Detail(optIn.Page(identity:"001").Rows.Single().Cursor).Fields[0];
            That(assumed.Cells.Single(x=>x.Feed==b.Feed).Conditional && assumed.Cells.Single(x=>x.Feed==d.Feed).Conditional,
                "explicit unit opt-in remains labeled conditional");
            var unknownDefinition=f.Schema["net_height"] with {Unit="stará míra",PhysicalTarget=null};
            var cells=ComparisonRules.Compare(unknownDefinition,physical with {AllowHistoricalUnits=true},
                [strict.Sources.First(x=>x.Feed==a.Feed)],[1],[new([],new() { [unknownDefinition.Id]=new() {Interpreted=["850"]} })]);
            That(cells.Cells.Single() is {State:ComparisonValueState.Incomparable,Diagnostic:"UnknownUnitTarget"},
                "historical opt-in cannot supply an unrecognized physical target");
        }
        var successor=f.Catalog.SaveSemanticField(f.Schema["net_height"] with
        {Unit="cm",PhysicalTarget=new(PhysicalQuantity.Length,"cm")},createRevision:true);
        await using(var meanings=f.Catalog.Compare(request with {Fields=[successor.Id],Scope=new([a.Feed,b.Feed])}))
            That(meanings.Sources.All(x=>x.Fields[successor.Id]==ComparisonFieldCoverage.Incompatible),"semantic successor GUID is incompatible");
        Console.WriteLine("PASS identities, exact options, duplicates, coverage, decimal, price context, historical units, sets and paging");

        await using(var held=ComparisonSession.Run(f.Catalog,request,new Progress(stage=>
            {if(stage==ComparisonStage.Identities) Thread.Sleep(TimeSpan.FromSeconds(2.5));}),default,
            new(Lease:TimeSpan.FromSeconds(2),Renewal:TimeSpan.FromMilliseconds(150))))
        {
            var replacement=await new FeedIndex(f.Catalog,worker).BuildAsync(a.Feed,a.Definition);
            f.Catalog.ActivateGeneration(replacement.Identity,a.Identity.GenerationId);
            var member=held.Members(held.Page(identity:"001").Rows.Single().Cursor).Rows.Single(r=>r.Record.Identity.FeedId==a.Feed);
            That(member.Record.Identity==a.Identity && held.RecordNavigation().Generations.Contains(a.Identity) && !held.LeaseExpired,
                "renewal during scan and activation leave pinned identities intact");
        }
        using var stop=new CancellationTokenSource();
        try
        {
            f.Catalog.Compare(request,new Progress(stage=>{if(stage==ComparisonStage.Identities) stop.Cancel();}),stop.Token);
            throw new InvalidOperationException("Expected cancellation");
        }
        catch(OperationCanceledException) { }
        await using(var partial=ComparisonSession.Run(f.Catalog,request,null,default,new(Records:2)))
            That(partial.Summary is {Limit:"Records",Records:2} && partial.Page().Rows.All(r=>r.Incomplete),"budget is reported as partial");
        That((long)f.Catalog.Use(s=>s.One("SELECT count(*) FROM GenerationPins"),false)! == 0 &&
            !Directory.EnumerateFiles(Path.Combine(f.Catalog.Root,"staging"),"comparison-*.db").Any(),"all temporary resources released");
        Console.WriteLine("PASS pin renewal, stable prior generation, cooperative cancellation, partial budget and cleanup");
    }

    internal static async Task Measure(string root,WorkerClient worker)
    {
        const int perFeed=12000;
        var f=Setup(root,worker);
        long xmlBytes=0;
        for(int feed=0;feed<3;feed++)
        {
            var xml=new StringBuilder("<feed>");
            for(int i=0;i<perFeed;i++)
            {
                int id=feed*6000+i-(i>0 && i%1000==0?1:0);
                xml.Append($"<r><e>{id:D8}</e><n>Zboží {id}</n><q>{(i+feed)%21}</q><p>{(id+feed)%1000+1}</p><c>CZK</c><h>{500+i%200} mm</h></r>");
            }
            xml.Append("</feed>");
            xmlBytes+=Encoding.UTF8.GetByteCount(xml.ToString());
            await f.Add($"Zdroj {feed+1}","feed","r",xml.ToString());
        }
        var request=new ComparisonRequest(new(All:true),[f.Id("gtin")],[f.Id("name"),f.Id("stock"),f.Id("purchase_price"),f.Id("net_height")],
            Price:new(AssumeTaxBasis:"netto",AssumeQuantityBasis:"1 ks"));
        GC.Collect();
        using var process=Process.GetCurrentProcess();
        process.Refresh();
        long baseline=process.WorkingSet64, peak=baseline;
        using var stopMonitor=new CancellationTokenSource();
        var sampling=Task.Run(async ()=>
        {
            using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(30));
            try {while(await timer.WaitForNextTickAsync(stopMonitor.Token)) {process.Refresh();peak=Math.Max(peak,process.WorkingSet64);}}
            catch(OperationCanceledException) when(stopMonitor.IsCancellationRequested) { }
        });
        var watch=Stopwatch.StartNew();
        await using var comparison=f.Catalog.Compare(request);
        var overview=watch.Elapsed;
        watch.Restart();
        var page=comparison.Page();
        var first=watch.Elapsed;
        watch.Restart();
        var following=comparison.Page(after:page.Next);
        var next=watch.Elapsed;
        watch.Restart();
        var detail=comparison.Detail(following.Rows[0].Cursor);
        var elapsed=watch.Elapsed;
        await stopMonitor.CancelAsync();await sampling;
        That(comparison.Summary is {Records:36000,Limit:null} && detail.Fields.Count==4 && following.Rows.Count==40,"representative synthetic comparison completed");
        using var canceled=new CancellationTokenSource();
        long canceledAt=0;
        try
        {
            await using var pending=await Task.Run(()=>f.Catalog.Compare(request,new Progress(stage=>
            {
                if(stage==ComparisonStage.Identities) _=Task.Run(async ()=>
                {await Task.Delay(100);Interlocked.Exchange(ref canceledAt,Stopwatch.GetTimestamp());canceled.Cancel();});
            }),canceled.Token));
            throw new InvalidOperationException("Expected measured cancellation");
        }
        catch(OperationCanceledException) when(canceled.IsCancellationRequested) { }
        Console.WriteLine(FormattableString.Invariant($"PERF xml_bytes={xmlBytes} records={comparison.Summary.Records} identities={comparison.Summary.UniqueIdentities} fields=4 feeds=3 duplicates={comparison.Summary.Ambiguous} overview_ms={overview.TotalMilliseconds:F1} first_page_ms={first.TotalMilliseconds:F1} next_page_ms={next.TotalMilliseconds:F1} detail_ms={elapsed.TotalMilliseconds:F1} working_set_baseline={baseline} working_set_peak={peak} temp_bytes={comparison.TemporaryBytes} cancel_ms={Stopwatch.GetElapsedTime(canceledAt).TotalMilliseconds:F1}"));
    }
}
