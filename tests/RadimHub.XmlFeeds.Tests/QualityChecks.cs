using System.Diagnostics;
using System.Text.Json;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

internal static class QualityChecks
{
    private static void Verify(bool condition,string statement)
    {
        if(!condition) throw new InvalidDataException(statement);
    }


    internal static async Task Harden(string root,WorkerClient worker)
    {
        var fixture=ComparisonChecks.Setup(root,worker);
        var schema=fixture.Catalog.ReadSemanticSchema();
        Guid Field(string name)=>fixture.Id(name);
        QualityRule Rule(QualityKind kind,params string[] keys)=>new(Guid.NewGuid(),string.Join(" ",keys),kind,keys.Select(Field).ToArray());
        var numeric=Rule(QualityKind.Range,"net_height") with {Min=2};
        var validSyntax=Rule(QualityKind.Format,"net_height") with {Format=QualityFormat.Number,Raw=true};
        var legacy=Rule(QualityKind.Range,"name") with {Min=2};
        Verify(QualityPresets.Invalid(legacy,schema)=="InvalidNumericField" && QualityPresets.Invalid(validSyntax,schema)==null &&
            QualityPresets.Invalid(validSyntax with {Raw=false},schema)=="NumericSyntaxRequiresRaw" &&
            QualityPresets.Invalid(numeric with {Format=QualityFormat.Gtin},schema)=="InvalidRuleParameters" &&
            QualityPresets.Invalid(Rule(QualityKind.Gallery,"name"),schema)=="InvalidGalleryField" &&
            QualityPresets.Invalid(Rule(QualityKind.Relation,"net_height","net_weight"),schema)=="IncompatibleNumericFields",
            "G2.1 shape, parameter, field and relation validation");
        var loaded=QualityConfiguration.Read(new QualityConfiguration(1,[legacy]).Write()).Rules.Single();
        Verify(loaded.Id==legacy.Id && QualityPresets.Invalid(loaded,schema)=="InvalidNumericField" &&
            QualityConfiguration.Read(new QualityConfiguration(1,[loaded with {Enabled=false}]).Write()).Rules.Single().Enabled==false,
            "G2.1 legacy invalid rule can be loaded and disabled without changing its ID");

        var relation=Rule(QualityKind.Relation,"gross_weight","net_weight");
        var fieldMap=schema.Fields.ToDictionary(f=>f.Id);
        var source=new QualitySource(Guid.NewGuid(),"fixture",null,fieldMap.Keys.ToDictionary(x=>x,_=>QualityFieldCoverage.Indexed),true,false,false,false);
        var values=new ComparisonInput(1,1,[]);
        var gross=new ComparisonValues {Original=["1"],Interpreted=["1"],Units=[null]};
        var net=new ComparisonValues {Original=["1.5"],Interpreted=["1.5"],Units=[new(0,0,["kg"],"kg",UnitOrigin.Declared,"kg",null)
            {InterpretationVersion=UnitNormalization.InterpretationVersion}]};
        values.Values.Add(Field("gross_weight"),gross);
        values.Values.Add(Field("net_weight"),net);
        values.Values.Add(Field("net_height"),new() {Original=["0.85"],Interpreted=["0.85"]});
        var availability=fieldMap.Keys.ToDictionary(x=>x,_=>ComparisonFieldCoverage.Indexed);
        QualityEvaluation Evaluate(QualityRule rule)=>QualityRules.Evaluate(rule,fieldMap,source,values,new(),availability);
        var target=fieldMap[Field("gross_weight")].EffectiveTarget!;
        Verify(Evaluate(relation).Code=="HistoricalUnit" && ComparisonRules.PhysicalProof(target,gross,false,false).Error=="HistoricalUnit" &&
            Evaluate(relation with {AllowHistorical=true}) is {Code:"Relation",Certainty:QualityCertainty.Conditional,Context:var context} &&
            context!.Contains("HistoricalWithoutProof") && ComparisonRules.PhysicalProof(target,gross,true,false).Conditional &&
            Evaluate(validSyntax).Code==null,"G2.1 shared historical decision and valid raw numeric syntax");
        gross.UnitEvidenceUnavailable=true;
        Verify(Evaluate(relation with {AllowHistorical=true}).Code=="UnitEvidenceUnavailable","G2.1 omitted proof cannot be assumed historical");
        gross.UnitEvidenceUnavailable=false;
        gross.Units[0]=net.Units[0]! with {SourceUnit="m"};
        Verify(Evaluate(relation with {AllowHistorical=true}).Code=="UnitTarget","G2.1 incompatible units remain unavailable");

        var certain=new ComparisonValues {Original=["001"],Interpreted=["1"]};
        var reduced=QualitySession.Bounded([certain],true,limit:2);
        var shortSet=QualitySession.Bounded([new() {Original=["a","b"],Interpreted=["a","b"]}],true,occurrences:1);
        Verify(reduced is {Coverage:QualityValueCoverage.Truncated,Values:["00"]} && shortSet.Coverage==QualityValueCoverage.Omitted &&
            QualitySession.Bounded([certain],false).Coverage==QualityValueCoverage.Complete &&
            QualitySession.Bounded([new() {Original=[""]}],true).Coverage==QualityValueCoverage.Empty &&
            QualitySession.Bounded([],true).Coverage==QualityValueCoverage.Missing &&
            QualitySession.Bounded([],true,unknown:true).Coverage==QualityValueCoverage.Unknown,
            "G2.1 evidence categories and exact boundary");

        string xml="<feed>"+string.Concat(new[]{2600,4500,8}.Select(n=>
            $"<r><e>001</e><n>{new string('A',n)}</n><h>1</h></r>"))+"</feed>";
        var input=await fixture.Add("Historický feed","feed","r",xml,legacy:true);
        var scope=new FeedScope([input.Feed]);
        var identity=new[]{Field("gtin")};
        var unique=Rule(QualityKind.Unique,"gtin") with {Raw=true};
        var hidden=Rule(QualityKind.Range,"stock") with {ReportUnavailable=false};
        var request=new QualityRequest(scope,identity,[unique,hidden]);
        await using(var limited=QualitySession.Run(fixture.Catalog,request,null,default,new(Findings:1,Batch:1)))
        {
            var summary=limited.Summary;
            var rows=limited.Findings(new(Rule:unique.Id),size:1);
            Verify(summary is {Records:3,Evaluated:3,AffectedRecords:3,InputLimit:null,ResultLimit:"Findings",FindingsLowerBound:false,
                Availability:{Known:3,Stored:1,Omitted:2,Unavailable:3,HiddenUnavailable:3,OmittedUnavailable:0}} &&
                rows is {Available:1,Next:null} && rows.Rows.Single().OriginalCoverage==QualityValueCoverage.Complete &&
                limited.Findings(new(Certainty:QualityCertainty.Unavailable)).Available==0,
                "G2.1 complete input and known unique counts beyond retained detail");
            foreach(var dimension in new[]{QualityDimension.Feed,QualityDimension.Rule,QualityDimension.Field,QualityDimension.Severity})
            {
                var breakdown=limited.Aggregates(dimension);
                Verify(breakdown.Sum(a=>a.Availability!.Stored)==1 && breakdown.Sum(a=>a.Availability!.Omitted)==2 &&
                    breakdown.Sum(a=>a.Availability!.HiddenUnavailable)==3,"G2.1 availability aggregate "+dimension);
            }
        }
        await using(var partial=QualitySession.Run(fixture.Catalog,request,null,default,new(Records:1,Batch:1)))
            Verify(partial.Summary is {FindingsLowerBound:true,InputLimit:"Records",Evaluated:0},"G2.1 partial uniqueness and lower bound");

        var text=Rule(QualityKind.MaxLength,"name") with {Length=3};
        await using(var run=fixture.Catalog.CheckQuality(new(scope,identity,[text,numeric with {AllowHistorical=true}])))
        {
            var findings=run.Findings().Rows;
            Verify(findings.Count(x=>x.Rule==numeric.Id && x.Certainty==QualityCertainty.Conditional)==3 &&
                findings.Any(x=>x.Rule==text.Id && x.Certainty==QualityCertainty.Proven &&
                    x.OriginalCoverage==QualityValueCoverage.Truncated && x.InterpretedCoverage==QualityValueCoverage.Truncated &&
                    x.Original.Single().Length==2048) &&
                findings.Any(x=>x.Rule==text.Id && x.Certainty==QualityCertainty.Unavailable &&
                    x.OriginalCoverage==QualityValueCoverage.Truncated && x.InterpretedCoverage==QualityValueCoverage.Truncated) &&
                findings.Any(x=>x.Rule==text.Id && x.OriginalCoverage==QualityValueCoverage.Complete &&
                    x.InterpretedCoverage==QualityValueCoverage.Complete),"G2.1 independent index projection and evidence display limits");
        }
        await using(var run=fixture.Catalog.CheckQuality(new(scope,identity,[numeric])))
            Verify(run.Findings().Rows.All(x=>x.Code=="HistoricalUnit" && x.Certainty==QualityCertainty.Unavailable),
                "G2.1 production history rejects absent proof when disabled");
        Console.WriteLine("PASS G2.1 historical units, typed rules, availability reconciliation and bounded evidence");
    }
    internal static async Task Run(string root,WorkerClient worker)
    {
        var f=ComparisonChecks.Setup(root,worker);
        var semantic=f.Catalog.ReadSemanticSchema();
        Evaluator(semantic);
        var a=await f.Add("Alfa","feed","r","""
            <feed><r><e>00000000</e><n>Jeden</n><pn>A</pn><h>850 mm</h><p>12</p><c>CZK</c></r>
            <r><e>00000000</e><n>Dva</n><pn>A</pn><h>85 cm</h><p>-1</p><c>CZK</c></r>
            <r><e>00000011</e><pn>B</pn><h>100 mm</h><p>0</p></r>
            <r><n>Bez klíče</n><pn>C</pn><h>10 mm</h><p>3</p></r></feed>
            """);
        var b=await f.Add("Beta","items","item","""
            <items><item><e>00000000</e><n>Stejný klíč</n><pn>B</pn><h>850</h><p>12</p><c>CZK</c></item>
            <item><e>4006381333931</e><n>Samostatně</n><pn>J</pn><h>0</h><p>1</p><c>CZK</c></item></items>
            """,assumed:true);
        var noIndex=Guid.NewGuid();
        var group=Guid.NewGuid();
        f.Catalog.SaveGroup(new(group,"Sklad"));
        f.Catalog.SaveFeed(f.Catalog.Load(a.Feed).Definition with {Groups=[group]});
        f.Catalog.SaveFeed(new(noIndex,"Bez indexu",[new(Guid.NewGuid(),SourceKind.File,Path.Combine(root,"missing.xml"))],[]));
        var key=f.Id("gtin");
        var pn=f.Id("mpn");
        var scope=new FeedScope([b.Feed,noIndex],[group]);
        var duplicates=new QualityRequest(scope,[key],[],DuplicateAnalysis:true);

        await using(var run=f.Catalog.CheckQuality(duplicates))
        {
            Verify(run.Summary is {Feeds:3,ReadFeeds:2,Records:6,WithinGroups:1,CrossGroups:1},"G2 duplicate summaries");
            Verify(run.Sources.Single(x=>x.Feed==a.Feed).MissingKey==1,"G2 missing identity");
            var within=run.Groups(DuplicateKind.WithinFeed).Rows.Single();
            var first=run.Members(within.Cursor,size:1);
            var second=run.Members(within.Cursor,first.Next!.Value,size:1);
            Verify(within.Records==2 && first.Rows.Single().Record.Record.Ordinal!=second.Rows.Single().Record.Record.Ordinal &&
                second.Rows.Single().Record.Record.Identity==a.Identity,"G2 keeps all exact members and stable cursor");
            var shared=run.Groups(DuplicateKind.AcrossFeeds,b.Feed,"00000000").Rows.Single();
            Verify(shared is {Records:3,Feeds:2,Complete:false} && run.Summary.Errors==0,"G2 shared key is not an error");
            var missing=run.Findings(query:new(Certainty:QualityCertainty.Unavailable)).Rows.Single();
            Verify(missing is {Code:"MissingKey",Identity:null,Record.Record.Identity:var origin} && origin==a.Identity,"G2 missing key retains target");
        }
        Verify(f.Catalog.ReadStorage(a.Feed).Pinned==0,"G2 pin released");

        await using(var composite=f.Catalog.CheckQuality(duplicates with {Identity=[key,pn]}))
            Verify(composite.Summary is {CrossGroups:0,WithinGroups:1},"G2 composite identity");

        var presets=QualityPresets.Create(semantic);
        Verify(presets.Rules.Length>=20 && presets.Rules.Count(r=>r.Enabled)<=QualitySession.RuleLimit,
            "G2 product defaults");
        var unique=new QualityRule(Guid.NewGuid(),"Jedinečné PN",QualityKind.Unique,[pn],Raw:true);
        var rules=presets.Rules.Where(x=>x.Fields.Length==1 && new[]{key,f.Id("name"),f.Id("net_height"),f.Id("purchase_price"),
            f.Id("currency"),f.Id("gallery")}.Contains(x.Fields[0])).Append(unique).ToArray();
        var request=new QualityRequest(scope,[key],rules);
        await using(var run=f.Catalog.CheckQuality(request))
        {
            var summary=run.Summary;
            Verify(summary is {Records:6,Rules:7,WithinGroups:1} && summary.Errors>=2 && summary.Warnings>=3 &&
                summary.Unavailable>=6 && summary.AffectedRecords>=3 &&
                run.Aggregates(QualityDimension.Rule).Sum(c=>c.Evaluated)==summary.Evaluated,"G2 truthful aggregations");
            var qualityGroup=run.Groups(DuplicateKind.WithinFeed,rule:unique.Id).Rows.Single();
            Verify(run.Members(qualityGroup.Cursor).Rows.Select(r=>r.Record.OriginalIdentifiers.Single()).SequenceEqual(new[]{"A","A"}),
                "G2 uniqueness keyed by custom field");
            var filter=new QualityQuery(a.Feed,unique.Id,QualitySeverity.Warning,pn,QualityCertainty.Proven);
            var first=run.Findings(filter,size:1);
            var second=run.Findings(filter,first.Next!.Value,size:1);
            Verify(first.Rows.Single().Group==qualityGroup.Cursor && second.Rows.Single().Cursor>first.Rows.Single().Cursor && second.Next==null,
                "G2 global filter and stable finding pagination");
            var invalid=run.Findings(new(Rule:rules.Single(r=>r.Format==QualityFormat.Gtin).Id)).Rows;
            Verify(invalid.Any(x=>x.Code is "GtinCheck" && x.Original.Single()=="00000011") &&
                invalid.Any(x=>x.Code=="MissingValue" && x.Record?.Identity==null),"G2 GTIN evidence");
            Verify(run.Findings(new(Feed:b.Feed,Certainty:QualityCertainty.Unavailable)).Rows.Any(x=>x.Code=="AssumedUnit"),
                "G2 disallowed assumption not error");
            Verify(run.Findings(new(Identity:"00000000",Field:f.Id("purchase_price"))).Rows.Single().Code=="Negative",
                "G2 global identity and field filter");
        }
        await using(var limited=QualitySession.Run(f.Catalog,request,null,default,new(Records:1,Batch:1)))
            Verify(limited.Summary is {Records:1,InputLimit:"Records"} && limited.Aggregates(QualityDimension.Rule)
                .Single(x=>x.Key==unique.Id.ToString()) is {Passed:0,Unavailable:1},"G2 partial input cannot prove uniqueness");
        await using(var timed=QualitySession.Run(f.Catalog,request,null,default,new(ResultDuration:TimeSpan.Zero)))
            Verify(timed.Summary is {Records:6,ResultLimit:"Time"},"G2 separate result limit");
        using var cancel=new CancellationTokenSource();
        try
        {
            await using var unexpected=QualitySession.Run(f.Catalog,request,null,cancel.Token,
                new(SqlStep:stage=>{if(stage==ComparisonStage.Values) cancel.Cancel();}));
            throw new InvalidDataException("G2 cancellation was ignored");
        }
        catch(OperationCanceledException error) {Verify(error.CancellationToken==cancel.Token,"G2 caller cancellation");}
        Verify(f.Catalog.ReadStorage(b.Feed).Pinned==0 && !Directory.EnumerateFileSystemEntries(
            Path.Combine(f.Catalog.Root,"staging","analysis")).Any(),"G2 cooperative cancellation and store cleanup");
        await using(var pinned=f.Catalog.CheckQuality(duplicates))
        {
            var member=pinned.Members(pinned.Groups(DuplicateKind.WithinFeed).Rows.Single().Cursor).Rows[0].Record;
            var saved=f.Catalog.Load(a.Feed).Definition;
            await File.WriteAllTextAsync(saved.Sources[0].Location,"<feed><r><e>12345670</e><n>Nová generace</n><pn>K</pn></r></feed>");
            await new FeedAcquirer(f.Catalog,worker).AcquireAsync(a.Feed);
            var updated=await new FeedIndex(f.Catalog,worker).BuildAsync(a.Feed,a.Definition);
            f.Catalog.ActivateGeneration(updated.Identity,a.Identity.GenerationId);
            var nav=pinned.RecordNavigation();
            Verify(nav.HasNewerGenerations() && nav.RecordValues(member.Record).Rows.Any(v=>v.Text=="00000000") &&
                f.Catalog.ReadStorage(a.Feed).Pinned>0,"G2 pinned detail after new generation activation");
        }

        var customized=unique with {Name="Přejmenované pravidlo",Enabled=false,Severity=QualitySeverity.Error};
        var persisted=QualityConfiguration.Read(new QualityConfiguration(1,[customized]).Write()).Rules.Single();
        Verify(persisted.Id==unique.Id && persisted.Name==customized.Name && !persisted.Enabled && persisted.Severity==QualitySeverity.Error &&
            QualityPresets.Invalid(persisted with {Fields=[Guid.NewGuid()]},semantic)=="MissingRuleField","G2 configuration round trip and ID binding");
        foreach(string json in new[]{"""{"Version":2,"Rules":[]}""","""{"Version":1,"Rules":[],"Script":"noop"}"""})
        {
            try {QualityConfiguration.Read(json);throw new InvalidOperationException("G2 unsupported configuration accepted");}
            catch(Exception e) when(e is InvalidDataException or JsonException) { }
        }
        Console.WriteLine("G2 passed: duplicates, completeness, GTIN, physical and price context, configuration, pagination, pins and cancellation");
    }

    private static void Evaluator(SemanticSchema semantic)
    {
        var fields=semantic.Fields.ToDictionary(f=>f.Id);
        Guid Id(string key)=>semantic.Fields.Single(x=>x.Key==key).Id;
        QualityRule Rule(QualityKind k,params string[] names)=>new(Guid.NewGuid(),"Rule",k,names.Select(Id).ToArray());
        var source=new QualitySource(Guid.NewGuid(),"Fixture",null,fields.Keys.ToDictionary(x=>x,_=>QualityFieldCoverage.Indexed),true,false,false,false);
        var coverage=fields.Keys.ToDictionary(x=>x,_=>ComparisonFieldCoverage.Indexed);
        var row=new ComparisonInput(0,1,[]);
        void Set(string key,params string[] values)
        {
            var data=new ComparisonValues();
            data.Original.AddRange(values);data.Interpreted.AddRange(values);
            row.Values[Id(key)]=data;
        }
        void Unit(string key,string value,string from,string target,UnitOrigin origin=UnitOrigin.Declared,int version=UnitNormalization.InterpretationVersion)
        {
            Set(key,value);
            row.Values[Id(key)].Units.Add(new(0,0,[from],from,origin,target,null){InterpretationVersion=version});
        }
        QualityEvaluation Check(QualityRule rule,ComparisonPriceContext? context=null)=>
            QualityRules.Evaluate(rule,fields,source,row,context??new(),coverage);
        var gtin=Rule(QualityKind.Format,"gtin") with {Format=QualityFormat.Gtin,Raw=true,NoEdgeSpace=true,MaxOccurrences=1,RequireValue=true};
        foreach(string good in new[]{"00000000","036000291452","4006381333931","00000000000000"})
        {Set("gtin",good);Verify(Check(gtin).Code==null,"G2 accepts four GTIN lengths and zeros");}
        foreach(var (text,reason) in new[]{("012","GtinLength"),("0000000１","GtinDigits"),("00000001","GtinCheck"),
            (" 00000000","EdgeSpace"),("","EmptyValue"),("  ","WhitespaceValue")})
        {Set("gtin",text);Verify(Check(gtin).Code==reason,"G2 "+reason);}
        Set("gtin","00000000","00000000");
        Verify(Check(gtin).Code=="RepeatedIdentifier","G2 repeated same intra-record value");
        Set("gtin","00000000","4006381333931");
        Verify(Check(gtin).Code=="DifferentIdentifiers","G2 multiple distinct intra-record values");
        row.Values[Id("gtin")].OriginalLimited=true;
        Verify(Check(gtin) is {Code:"Limited",Certainty:QualityCertainty.Unavailable},"G2 limited before failure");
        row.Values.Remove(Id("gtin"));
        Verify(Check(gtin).Code=="MissingValue","G2 absent GTIN");
        var availability=(Dictionary<Guid,QualityFieldCoverage>)source.Fields;
        availability[Id("gtin")]=QualityFieldCoverage.Unindexed;
        Verify(Check(gtin) is {Code:"Unindexed",Certainty:QualityCertainty.Unavailable},"G2 unindexed field");
        availability[Id("gtin")]=QualityFieldCoverage.DifferentMeaning;
        Verify(Check(gtin) is {Code:"Meaning",Certainty:QualityCertainty.Unavailable},"G2 incompatible historical field");

        var weight=Rule(QualityKind.Relation,"gross_weight","net_weight");
        Unit("gross_weight","2","kg","kg");Unit("net_weight","1.5","g","kg");
        Verify(Check(weight).Code==null,"G2 comparable weights from distinct units");
        Unit("gross_weight","1","kg","kg");
        Verify(Check(weight) is {Code:"Relation",Certainty:QualityCertainty.Proven},"G2 gross below net");
        Unit("gross_weight","1.5","kg","kg");
        Verify(Check(weight with {Operator=QualityOperator.NotEqual}).Code=="Relation","G2 equal weights optional");
        Unit("gross_weight","1","kg","kg",UnitOrigin.ManualAssumed);
        Verify(Check(weight).Certainty==QualityCertainty.Unavailable &&
            Check(weight with {AllowAssumed=true}).Certainty==QualityCertainty.Conditional,"G2 conditional assumptions");
        Unit("gross_weight","1","kg","kg",version:1);
        Verify(Check(weight with {AllowHistorical=true}).Certainty==QualityCertainty.Conditional,"G2 explicitly accepted historical proof");
        Set("gross_weight","1");
        Verify(Check(weight).Certainty==QualityCertainty.Unavailable &&
            Check(weight with {AllowHistorical=true}).Certainty==QualityCertainty.Conditional,"G2 historical absence requires opt-in");
        Unit("gross_height","0.2","mm","m");Unit("net_height","0.3","cm","m");
        Verify(Check(Rule(QualityKind.Relation,"gross_height","net_height")).Code=="OrientationReview","G2 dimensional orientation review");
        var numeric=Rule(QualityKind.Range,"stock") with {Sign=QualitySign.NonNegative,Max=10,Integer=true,DecimalPlaces=1};
        foreach(var (value,expect) in new (string,string?)[]{("0",null),("-1","Negative"),("12","Range"),
            ("1.2","Integer"),("1.00","DecimalPlaces"),("1e1","InvalidNumber")})
        {Set("stock",value);Verify(Check(numeric).Code==expect,"G2 stock numeric: "+value);}

        var money=Rule(QualityKind.Relation,"sale_price","purchase_price");
        var price=new ComparisonPriceContext(Id("currency"),AssumeTaxBasis:"netto",AssumeQuantityBasis:"1 ks");
        Set("sale_price","11");Set("purchase_price","12");
        Verify(Check(money,price).Code=="PriceBasis","G2 missing currency");
        Set("currency","CZK");
        Verify(Check(money,price) is {Code:"Relation",Certainty:QualityCertainty.Conditional},"G2 price context assumptions");
        Verify(Check(money with {OtherPrice=price with {AssumeTaxBasis="brutto"}},price).Code=="PriceMismatch","G2 incompatible price contexts");
        Set("sale_price","15");
        Verify(Check(money,price).Code==null,"G2 valid price");

        var kn=Rule(QualityKind.Format,"taric") with {Format=QualityFormat.Kn8,Raw=true};
        Set("taric","00123456");Verify(Check(kn).Code==null,"G2 KN8 keeps zeros");
        Set("taric","0012345X");Verify(Check(kn).Code=="Kn8Format","G2 KN8 ASCII");
        var country=Rule(QualityKind.Format,"origin") with {Format=QualityFormat.Country,Values=["CZ"],CodeListVersion="fixture-v1"};
        Set("origin","SK");Verify(Check(country).Code=="CountryCode","G2 country list");
        Set("origin","Cz");Verify(Check(country).Code=="CountryFormat","G2 country format");
        Set("name","A");
        Verify(Check(Rule(QualityKind.MinLength,"name") with {Length=2}).Code=="TextTooShort" &&
            Check(Rule(QualityKind.Allowed,"name") with {Values=["B"]}).Code=="NotAllowed","G2 text length and whitelist");
        var image=Rule(QualityKind.Format,"image") with {Format=QualityFormat.Url,RequireValue=true};
        Verify(Check(image).Code=="MissingValue","G2 missing image");
        Set("image","bad");Verify(Check(image).Code=="UrlSyntax","G2 malformed URL");
        Set("image","ftp://example.invalid/a");Verify(Check(image).Code=="UrlPolicy","G2 image policy");
        Set("image","https://never-resolves.invalid/image");
        Verify(Check(image).Code==null,"G2 syntax-only URL for nonexistent host");
        Set("gallery","https://never-resolves.invalid/i","https://never-resolves.invalid/i");
        Verify(Check(Rule(QualityKind.Gallery,"gallery")).Code=="RepeatedUrl","G2 repeated gallery");
    }

    internal static async Task Measure(string root,WorkerClient worker)
    {
        var f=ComparisonChecks.Setup(root,worker);
        const int perFeed=2000;
        var files=new List<Guid>();
        for(int i=0;i<3;i++)
        {
            var xml="<feed>"+string.Concat(Enumerable.Range(0,perFeed).Select(j=>
                $"<r><e>{j:00000000}</e><n>Syntetický produkt {j}</n><brand>Výrobce</brand><pn>SKU-{j}</pn><h>850 mm</h>"+
                $"<q>{j%31}</q><p>{j%700+100}</p><c>CZK</c><a>skladem</a></r>"))+"</feed>";
            files.Add((await f.Add("Test "+i,"feed","r",xml)).Feed);
        }
        var schema=f.Catalog.ReadSemanticSchema();
        string[] keys=["gtin","name","brand","mpn","stock","net_height","purchase_price","currency","availability","gallery"];
        var byKey=schema.Fields.ToDictionary(x=>x.Key);
        var rules=keys.Select(k=>new QualityRule(Guid.NewGuid(),byKey[k].Name,
            k is "stock" or "net_height" or "purchase_price"?QualityKind.Range:k=="gtin"?QualityKind.Format:QualityKind.NonBlank,
            [byKey[k].Id],Raw:k=="gtin",Format:k=="gtin"?QualityFormat.Gtin:QualityFormat.Identifier,
            Sign:QualitySign.NonNegative)).ToArray();
        var request=new QualityRequest(new(files.ToArray()),[f.Id("gtin")],rules,true);
        GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
        using var process=Process.GetCurrentProcess();
        process.Refresh();
        long start=process.WorkingSet64, peak=start;
        using var monitor=new Timer(_=>{process.Refresh();long reading=process.WorkingSet64;if(reading>Interlocked.Read(ref peak)) Interlocked.Exchange(ref peak,reading);},null,0,20);
        var clock=Stopwatch.StartNew();
        await using var run=f.Catalog.CheckQuality(request);
        double elapsed=clock.Elapsed.TotalMilliseconds;
        clock.Restart();
        var page=run.Findings(size:40);
        double first=clock.Elapsed.TotalMilliseconds;
        Verify(run.Summary is {Records:6000,Rules:10,InputLimit:null,ResultLimit:null} && page.Rows.Count==40,"G2 measurement complete");
        await monitor.DisposeAsync();
        using var cts=new CancellationTokenSource();
        long cancelAt=0;
        try
        {
            await using var unexpected=QualitySession.Run(f.Catalog,request,null,cts.Token,new(SqlStep:stage=>
            {
                if(stage!=ComparisonStage.Values || cts.IsCancellationRequested) return;
                cancelAt=Stopwatch.GetTimestamp();cts.Cancel();
            }));
            throw new InvalidDataException("Cancellation not observed");
        }
        catch(OperationCanceledException) { }
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            run.Summary,ElapsedMs=elapsed,FirstPageMs=first,PageRecords=page.Rows.Count,
            StartWorkingSetBytes=start,PeakWorkingSetBytes=peak,PeakIncreaseBytes=peak-start,run.TemporaryBytes,
            CancelMs=Stopwatch.GetElapsedTime(cancelAt).TotalMilliseconds
        }));
    }
}
