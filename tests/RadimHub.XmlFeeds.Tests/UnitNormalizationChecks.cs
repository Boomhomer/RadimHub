using System.Security.Cryptography;
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class UnitNormalizationChecks
{
    private const string Row="/Element:0:4:feed/Element:0:1:r";
    private static readonly UnitTarget Metre=new(PhysicalQuantity.Length,"m");
    private static readonly UnitTarget Kilogram=new(PhysicalQuantity.Mass,"kg");
    private static readonly UnitTarget Watt=new(PhysicalQuantity.Power,"W");
    private static readonly UnitSource Inline=new(UnitSourceKind.Inline);

    internal static async Task Run(string root,WorkerClient worker)
    {
        CheckConversions();
        CheckContexts();
        CheckDimensions();
        await CheckWorkerAndIndex(root,worker);
    }

    internal static async Task RunHardening(string root,WorkerClient worker)
    {
        CheckOriginalDeclarations();
        CheckCompleteDimensions();
        await CheckHardeningIntegration(root,worker);
    }

    private static void CheckOriginalDeclarations()
    {
        var settings=new UnitNormalization(Watt,[Inline],Default:new("W"));
        var lower=new Transform(TransformKind.Lower);
        var upper=new Transform(TransformKind.Upper);
        var remove=new Transform(TransformKind.Replace," MW","");
        var rewrite=new Transform(TransformKind.Replace,"MW","kW");
        FieldValues Read(string value,UnitNormalization rule,params Transform[] transforms)=>
            Capture($"<v>{value}</v>","v",rule,transforms:transforms);

        var unchanged=Read("  1 MW  ",settings,lower);
        That(unchanged.Interpreted is ["1000000"] && unchanged.UnitValues is
            [{Declared:["MW"],RecognizedUnit:"MW",SourceUnit:"MW",InlineChange:null}],"casing transform preserves MW");
        That(Read("1 mW",settings,upper).Issues is ["UnitUnknown"],"uppercase cannot turn mW into MW");
        foreach(var rules in new[]{settings,settings with {Sources=[]}})
        {
            var removed=Read("1 MW",rules,remove);
            That(removed.Interpreted.Length==0 && removed.Issues is ["UnitDeclarationTransformed"] && removed.UnitValues is
                [{Declared:["MW"],RecognizedUnit:"MW",InlineChange:{Original:"MW",Transformed:null},ResultIndex:null}],
                "removed declaration never triggers fallback");
        }
        That(Read("1 MW",settings,rewrite).UnitValues is [{RecognizedUnit:"MW",SourceUnit:null,InlineChange:{Transformed:"kW"}}],
            "changed declaration cannot select another physical unit");
        var repaired=Read("1 MW",settings with {Default=null,Override=new("W",true)},rewrite);
        That(repaired.Interpreted is ["1"] && repaired.Issues.Length==0 && repaired.UnitValues is
            [{Origin:UnitOrigin.OverrideVerified,Declared:["MW"],RecognizedUnit:"MW",SourceUnit:"W",Issue:"UnitDeclarationTransformed"}],
            "explicit override keeps the original, recognized and chosen units distinct");
        That(Read("1 MW",settings with {Sources=[],Default=null,Override=new("W",true)},remove).UnitValues is
            [{Declared:["MW"],RecognizedUnit:"MW",SourceUnit:"W",InlineChange:{Original:"MW",Transformed:null}}],"override without an inline source still records a removed declaration");
        var alias=Read("1 megawatt",settings,new Transform(TransformKind.Replace,"megawatt","MW"));
        That(alias.Interpreted is ["1000000"] && alias.UnitValues is [{Declared:["megawatt"],InlineChange:{Transformed:"MW"}}],
            "equivalent alias retains both forms");
        var legacy=Capture("<v>1 MW</v>","v",null,transforms:[remove]);
        That(legacy.Interpreted is ["1"] && legacy.UnitValues==null,"legacy text transformation still works");
        Console.WriteLine("PASS original declaration, case, equivalent alias, replacement and removal, explicit override, unchanged legacy transforms");
    }

    private static void CheckCompleteDimensions()
    {
        var split=new DimensionSplit("x",[DimensionAxis.Height,DimensionAxis.Width,DimensionAxis.Depth],0,DimensionUnits.PerComponent);
        var settings=new UnitNormalization(Metre,[Inline],Split:split);
        var xmlSource=new UnitSource(UnitSourceKind.ValueContext,"@unit");
        for(int axis=0;axis<3;axis++)
        {
            var active=settings with {Split=split with {Index=axis}};
            Assert("<v>850 mm x 60 cm x 0.55 m</v>","v",active,new[]{"0.85","0.6","0.55"}[axis],UnitOrigin.Declared);
            foreach(var (input,rule,reason) in new[]
            {
                ("<v>850 mm x 600 x 550 mm</v>",active,"UnitMissing"),
                ("<v>850 mm x 600 g x 550 mm</v>",active,"UnitIncompatible"),
                ("<v unit='mm'>850 mm x 60 cm x 550 mm</v>",active with {Sources=[Inline,xmlSource]},"UnitConflict"),
                ("<v>850 mm x bad x 550 mm</v>",active,"UnitNumberInvalid"),
                ("<v>850 mm x x 550 mm</v>",active,"UnitDimensionCount")
            })
            {
                var result=Capture(input,"v",rule);
                That(result.Interpreted.Length==0 && result.Issues is [var issue] && issue==reason &&
                    result.UnitValues is [{IssueAxis:DimensionAxis.Width}],$"same {reason} on width for selected index {axis}");
            }
        }
        var width=settings with {Split=split with {Index=1}};
        Assert("<v>850 mm x 600 x 550 mm</v>","v",width with {Default=new("mm")},"0.6",UnitOrigin.DefaultAssumed);
        Assert("<v unit='mm'>850 mm x 600 x 550 mm</v>","v",width with {Sources=[Inline,xmlSource]},"0.6",UnitOrigin.Declared);
        Assert("<v>850 x 600 x 550</v>","v",width with {Sources=[],Fixed=new("mm",true)},"0.6",UnitOrigin.ManualVerified);
        var overridden=Capture("<v>850 mm x 600 bogus x 550 mm</v>","v",settings with {Override=new("mm")});
        That(overridden.Interpreted is ["0.85"] && overridden.UnitValues is [{Issue:"UnitUnknown",IssueAxis:DimensionAxis.Width}],
            "explicit override covers other components and reports the affected axis");
        Assert("<v>850 x 600 x 550 mm</v>","v",width with {Split=width.Split! with {Units=DimensionUnits.Shared}},"0.6",UnitOrigin.Declared);
        Console.WriteLine("PASS complete per-component resolution, fallback, XML source, manual units, deterministic axis diagnostics and shared suffix");
    }

    private static void CheckConversions()
    {
        foreach(var (amount,from,to,result) in new (decimal,string,string,string)[]
        {
            (850,"mm","m","0.85"),(.85m,"m","mm","850"),(85,"cm","m","0.85"),(8.5m,"dm","m","0.85"),
            (1,"in","m","0.0254"),(1,"ft","m","0.3048"),(1500,"g","kg","1.5"),(1.5m,"kg","g","1500"),
            (1,"mg","kg","0.000001"),(1,"t","kg","1000"),(1,"oz","kg","0.028349523125"),(1,"lb","kg","0.45359237"),
            (250,"ml","l","0.25"),(.25m,"l","ml","250"),(5,"cl","l","0.05"),(5,"dl","l","0.5"),
            (1,"m3","l","1000"),(1000,"W","kW","1"),(1,"kW","W","1000"),(1,"MW","W","1000000"),
            (5000,"mAh","Ah","5"),(5,"Ah","mAh","5000"),(.1234567890123456789012345678m,"m","m","0.1234567890123456789012345678")
        })
            That(PhysicalUnits.Convert(amount,from,to)==result,$"exact conversion {from}/{to}");
        That(PhysicalUnits.Resolve("millimetre")?.Id=="mm" && PhysicalUnits.Resolve("kilogram")?.Id=="kg" &&
            PhysicalUnits.Resolve("kubický metr")?.Id=="m3" && PhysicalUnits.Resolve("mW")==null &&
            PhysicalUnits.Resolve("MW")?.Id=="MW","aliases and case-sensitive symbols");
        That(PhysicalUnits.Convert(1,"m","in",4)=="39.3701" && PhysicalUnits.Convert(2.5m,"m","m",0)=="2","explicit half-even rounding");
        Reject("UnitPrecision",()=>PhysicalUnits.Convert(1,"m","in"));
        Reject("UnitPrecision",()=>PhysicalUnits.Convert(0.0000000000000000000000000001m,"mm","m"));
        Reject("UnitOverflow",()=>PhysicalUnits.Convert(decimal.MaxValue,"kg","g"));
        Reject("UnitIncompatible",()=>PhysicalUnits.Convert(1,"m","kg"));
        Console.WriteLine("PASS all physical quantities, exact constants, reverse/identity, aliases, rounding/underflow/overflow");
    }

    private static void CheckContexts()
    {
        Assert("<v>850</v>","v",new(Metre,[],Fixed:new("mm",true)),"0.85",UnitOrigin.ManualVerified);
        Assert("<v>850</v>","v",new(Metre,[],Fixed:new("mm")),"0.85",UnitOrigin.ManualAssumed);
        Assert("<v>1.5 kg</v>","v",new(Kilogram,[Inline]),"1.5",UnitOrigin.Declared);
        Assert("<v>1,5 kg</v>","v",new(Kilogram,[Inline]),"1.5",UnitOrigin.Declared,"cs-CZ");
        Assert("<v>1 500 g</v>","v",new(Kilogram,[Inline]),"1.5",UnitOrigin.Declared,"cs-CZ");
        Assert("<v>1 500 g</v>","v",new(Kilogram,[Inline]),"1.5",UnitOrigin.Declared,"cs-CZ");
        var attr=new UnitSource(UnitSourceKind.ValueContext,"@unit");
        var multiple=Capture("<v unit='g'>500</v><v unit='kg'>1.2</v>","v",new(Kilogram,[attr]));
        That(multiple.Interpreted.SequenceEqual(["0.5","1.2"]) &&
            multiple.UnitValues!.Select(p=>p.SourceUnit).SequenceEqual(["g","kg"]),"per occurrence unit pairing");
        Assert("<v unit='g'>1500</v>","v",new(Kilogram,[attr]),"1.5",UnitOrigin.Declared);
        Assert("<v>1500</v><u>g</u>","v",new(Kilogram,[new(UnitSourceKind.Record,"u")]),"1.5",UnitOrigin.Declared);
        Assert("<m><v>1500</v><u>g</u></m>","m/v",new(Kilogram,[new(UnitSourceKind.Ancestor,"u",1)]),"1.5",UnitOrigin.Declared);
        Assert("<m unit='mm'><v>850</v></m>","m/v",new(Metre,[new(UnitSourceKind.Ancestor,"@unit",1)]),"0.85",UnitOrigin.Declared);
        Assert("<v_KG>1.5</v_KG>","v_KG",new(Kilogram,[new(UnitSourceKind.ElementName,"_KG",UnitId:"kg")]),"1.5",UnitOrigin.Declared);
        Assert("<n:v xmlns:n='urn:test' n:u='g'>1500</n:v>","n:v",new(Kilogram,[new(UnitSourceKind.ValueContext,"@n:u")]),"1.5",UnitOrigin.Declared);
        Assert("<v>850</v>","v",new(Metre,[attr],Default:new("mm")),"0.85",UnitOrigin.DefaultAssumed);
        var over=Capture("<v unit='cm'>850</v>","v",new(Metre,[attr],Override:new("mm",true)));
        That(over.Interpreted.SequenceEqual(["0.85"]) &&
            over.UnitValues!.Single() is {Origin:UnitOrigin.OverrideVerified,SourceUnit:"mm",Declared:["cm"]},"manual override retains declaration");
        var conflict=Capture("<v unit='cm'>850 mm</v>","v",new(Metre,[Inline,attr],Override:new("mm")));
        That(conflict.Issues.Length==0 && conflict.UnitValues!.Single() is {Issue:"UnitConflict",Origin:UnitOrigin.OverrideAssumed},"explicit override resolves reported conflict");
        foreach(var (xml,rules,reason) in new (string,UnitSource[],string)[]
        {
            ("<v unit=''>850</v>",[attr],"UnitEmpty"),
            ("<v unit='X'>850</v>",[attr],"UnitUnknown"),
            ("<v unit='kg'>850</v>",[attr],"UnitIncompatible"),
            ("<v unit='cm'>850 mm</v>",[Inline,attr],"UnitConflict"),
            ("<v>850</v><u>mm</u><u>cm</u>",[new(UnitSourceKind.Record,"u")],"UnitAmbiguous"),
            ("<v>850</v>",[new(UnitSourceKind.Ancestor,"@unit",2)],"UnitContextOutsideRecord"),
            ("<v unit='mm'>a</v>",[attr],"UnitNumberInvalid"),
            ("<v unit='mm'></v>",[attr],"UnitNumberEmpty"),
            ("<v unit='mm'>-5</v>",[attr],"UnitNegative"),
            ("<v>1,5 mm</v>",[Inline],"UnitNumberInvalid")
        })
            Failure(xml,new(Metre,rules,Default:new("mm")),reason);
        Failure("<v>850</v>",new(Metre,[Inline]),"UnitMissing");
        Reject("UnsupportedSelector",()=>Capture("<v>850</v>","v",new(Metre,[new(UnitSourceKind.Record,"../u")])));
        Reject("SubtreeBudget",()=>Capture("<v unit='mm'>850</v><payload>"+new string('x',3500)+"</payload>","v",new(Metre,[attr]),budget:1024));
        Assert("<v>850</v><payload>"+new string('x',3500)+"</payload>","v",new(Metre,[],Fixed:new("mm")),"0.85",UnitOrigin.ManualAssumed);
        Console.WriteLine("PASS all XML contexts, namespace, distinct occurrences, culture, fallback/override and distinct diagnostics, bounded subtree");
    }

    internal static void CheckDimensions()
    {
        DimensionAxis h=DimensionAxis.Height,w=DimensionAxis.Width,d=DimensionAxis.Depth;
        foreach(var (value,separator,order,at,units,result,culture) in new (string,string,DimensionAxis[],int,DimensionUnits,string,string)[]
        {
            ("850 x 600 x 550 mm","x",[h,w,d],0,DimensionUnits.Shared,"0.85",""),
            ("85 × 60 × 55 cm","×",[w,h,d],1,DimensionUnits.Shared,"0.6",""),
            ("0.85;0.60;0.55",";",[w,d,h],2,DimensionUnits.Shared,"0.55",""),
            ("850 mm x 60 cm x 0.55 m","x",[h,w,d],2,DimensionUnits.PerComponent,"0.55",""),
            ("0,85;0,60;0,55 m",";",[h,w,d],1,DimensionUnits.Shared,"0.6","cs-CZ"),
            ("271mm x 40mm x 53mm","x",[h,w,d],0,DimensionUnits.PerComponent,"0.271",""),
            ("271mm - 40mm - 53mm"," - ",[h,w,d],1,DimensionUnits.PerComponent,"0.04",""),
            ("271|40|53 mm","|",[h,w,d],2,DimensionUnits.Shared,"0.053",""),
            ("271/40/53 mm","/",[h,w,d],2,DimensionUnits.Shared,"0.053",""),
            ("271,40,53 mm",",",[h,w,d],2,DimensionUnits.Shared,"0.053","")
        })
        {
            var cfg=separator==";" && culture==""?new UnitNormalization(Metre,[],Fixed:new("m")):new(Metre,[Inline]);
            var res=Capture("<v>"+value+"</v>","v",cfg with {Split=new(separator,order,at,units)},culture);
            That(res.Original.SequenceEqual([value]) && res.Interpreted.SequenceEqual([result]) &&
                res.UnitValues!.Single().Component==value.Split(separator)[at].Trim(),"combined dimensions preserve original, order and component");
        }
        var shared=new UnitNormalization(Metre,[Inline],Default:new("mm"),Split:new("x",[h,w,d],0,DimensionUnits.Shared));
        Failure("<v>850 x x 550 mm</v>",shared,"UnitDimensionCount");
        Failure("<v>850 x 600 x 550 x 20 mm</v>",shared,"UnitDimensionCount");
        Failure("<v>850 x xyz x 550 mm</v>",shared,"UnitDimensionCount");
        Failure("<v>850 x bad x 550 mm</v>",shared,"UnitNumberInvalid");
        Failure("<v>850 mm x 600 cm x 550 mm</v>",shared,"UnitDimensionSharing");
        foreach (string invalid in new[]{ "", new string('x', 33), "\u0001" })
            Reject("UnitDimensionsConfiguration",()=>Capture("<v>1,2,3</v>","v",shared with {Split=shared.Split! with {Separator=invalid}}));
        Console.WriteLine("PASS presets and literal delimiters, permutations, shared and mixed units, decimal comma and malformed dimensions");
    }

    private static void Assert(string xml,string selector,UnitNormalization settings,string expected,UnitOrigin origin,string culture="")
    {
        var value=Capture(xml,selector,settings,culture);
        That(value.Interpreted.SequenceEqual([expected]) && value.UnitValues!.Single().Origin==origin && value.Issues.Length==0,
            $"normalized {expected} from {origin}");
    }

    private static void Failure(string fragment,UnitNormalization settings,string expected)
    {
        var value=Capture(fragment,"v",settings);
        That(value.Original.Length==1 && value.Interpreted.Length==0 && value.Issues.Contains(expected) &&
            value.UnitValues!.Single().ResultIndex==null,$"{expected} refuses normalization");
    }

    private static FieldValues Capture(string fragment,string selector,UnitNormalization? settings,string culture="",int budget=512*1024,
        Transform[]? transforms=null)
    {
        byte[] xml=Encoding.UTF8.GetBytes("<feed><r>"+fragment+"</r></feed>");
        var plan=new MappingPlan(Row,new() {["n"]="urn:test"},
            [new(Guid.NewGuid(),"Fyzikální hodnota",selector,Type:Interpretation.Number,Culture:culture,Transforms:transforms,Normalization:settings)]);
        MappedRecord? value=null;
        var sink=new MappingSink(new(Convert.ToHexString(SHA256.HashData(xml)),MappingMode.Preview,plan,SubtreeBudget:budget),r=>value=r);
        using var stream=new MemoryStream(xml);
        XmlEngine.Analyze(stream,new(){DocumentBytes=xml.Length,SamplesPerPath=0},new(0,0),sink);
        return value!.Fields.Single();
    }

    private static void Reject(string code,Action operation)
    {
        try { operation(); }
        catch(XmlProcessingException e) when(e.Code==code){ return; }
        throw new InvalidOperationException("Expected "+code);
    }

    private static async Task CheckHardeningIntegration(string root,WorkerClient worker)
    {
        string file=Path.Combine(root,"hardening.xml");
        var catalog=new FeedCatalog(Path.Combine(root,"hardening"));
        var feed=new Feed(Guid.NewGuid(),"Syntetický příkon",[new(Guid.NewGuid(),SourceKind.File,file)],[]);
        catalog.SaveFeed(feed);
        catalog.SetProductSchema(true);
        var group=catalog.ReadSemanticSchema().Groups[0];
        var field=catalog.SaveSemanticField(new(Guid.NewGuid(),group.Id,"power","Příkon","","power",
            Interpretation.Number,"W",false,false,[],99,PhysicalTarget:Watt));
        var mapper=new FeedMapping(catalog,worker);
        var acquirer=new FeedAcquirer(catalog,worker);
        var index=new FeedIndex(catalog,worker);
        var (receipt,structure)=await Profile("<r><v>1000000</v></r>");
        var legacyPlan=new MappingPlan(Row,new(),[new(field.Id,field.Name,"v",field.Category,Policy:Multiplicity.ExactlyOne,
            Type:Interpretation.Number)]);
        var legacy=await Sign(legacyPlan,null,[1]);
        var historical=await index.BuildAsync(feed.Id,new(IndexMode.Semantic,RevisionId:legacy.RevisionId));
        catalog.ActivateGeneration(historical.Identity,null);
        using var historicalSearch=OpenSearch();
        var historicalRecord=new SearchRecord(historical.Identity,1);
        var legacyValue=historicalSearch.RecordValues(historicalRecord).Rows.Single(v=>v.Interpreted);
        That(field.EffectiveTarget==Watt && legacyValue is {Text:"1000000",Normalization:SearchNormalizationStatus.Unproven},
            "historical target does not evidence normalization");
        That(historicalSearch.Project([historicalRecord],[field.Id]).Rows.Single().Normalization==SearchNormalizationStatus.Unproven,
            "projection can prove absence of legacy unit metadata");

        (receipt,structure)=await Profile("<r><v>1 megawatt</v></r><r><v>1 MW</v></r>");
        var normalized=legacyPlan.Fields[0] with
        {
            Normalization=new(Watt,[Inline],Default:new("W")),
            Transforms=[new(TransformKind.Replace,"megawatt","MW"),new(TransformKind.Replace," kW","")]
        };
        var plan=legacyPlan with {Fields=[normalized]};
        var preview=await mapper.PreviewEditorAsync(feed.Id,receipt,structure.Id,plan,[],[1,2]);
        var draft=catalog.SaveEditorDraft(feed.Id,legacy.RevisionId,plan,[]);
        var f61Configuration=new
        {
            Plan=plan,Keys=Array.Empty<Guid>(),
            Definitions=new[]{new {field.Id,field.Type,field.Category,field.Unit,field.Required,field.Multiple,field.Archived,field.Previous}},
            Required=Array.Empty<Guid>()
        };
        var f61PreviewHash=Convert.ToHexString(SHA256.HashData(MappingWire.Encode(f61Configuration)));
        var oldProof=new MappingPreviewProof(preview.Proof!.Context with {Configuration=f61PreviewHash},[1,2]);
        await Fails<InvalidDataException>(()=>Task.Run(()=>catalog.ConfirmEditorDraft(draft.RevisionId,receipt,structure.Id,oldProof)));
        var modern=catalog.ConfirmEditorDraft(draft.RevisionId,receipt,structure.Id,preview.Proof);
        var definition=new IndexDefinition(IndexMode.Semantic,RevisionId:modern.RevisionId);
        var first=await index.BuildAsync(feed.Id,definition);
        catalog.ActivateGeneration(first.Identity,historical.Identity.GenerationId);

        var expected=preview.Records[0].Record.Fields.Single();
        var currentProof=expected.UnitValues!.Single();
        var record=new SearchRecord(first.Identity,1);
        using(var search=OpenSearch())
        {
            var value=search.RecordValues(record).Rows.Single(v=>v.Interpreted);
            That(value.Normalization==SearchNormalizationStatus.Declared && value.Text=="1000000" &&
                currentProof is {Declared:["megawatt"],RecognizedUnit:"MW",InlineChange:{Transformed:"MW"}} &&
                MappingWire.Encode(value.Unit!.Conversion).AsSpan().SequenceEqual(MappingWire.Encode(currentProof)),
                "worker preview and persisted original and transformed declarations agree byte-for-byte");
            That(search.Project([record],[field.Id]).Rows.Single() is {Unit:null,Omitted:false,Normalization:SearchNormalizationStatus.Unknown},
                "bounded projection skips known proof and reports unknown");
        }

        var f61Proof=new UnitProvenance(0,0,["MW"],"MW",UnitOrigin.Declared,"W",null,UnitSourceKind.Inline);
        var f61Hash=BodyDigest(expected with {UnitValues=[f61Proof]});
        string encoded=Encoding.UTF8.GetString(MappingWire.Encode(new SearchUnitLink(0,f61Proof)));
        catalog.Use(s=>
        {
            var origin=s.One("SELECT g FROM FeedGenerations WHERE id=$p0",first.Identity.GenerationId.ToString());
            var digest=s.One("SELECT contentHash FROM Records WHERE g=$p0 AND ordinal=1",origin);
            That((string)digest! == BodyDigest(expected),"fixture reproduces actual body hash");
            s.Exec("UPDATE Records SET contentHash=$p1 WHERE g=$p0 AND ordinal=1",origin,f61Hash);
            s.Exec("UPDATE IndexedValues SET unit=$p1 WHERE g=$p0 AND ordinal=1 AND interpreted=1",origin,encoded);
            return true;
        });
        using var f61Search=OpenSearch();
        That(f61Search.RecordValues(record).Rows.Single(v=>v.Interpreted) is
            {Normalization:SearchNormalizationStatus.Declared,Unit.Conversion.InterpretationVersion:0},"old F6.1 provenance is still readable");
        var rebuilt=await index.BuildAsync(feed.Id,definition,reuseGeneration:first.Identity.GenerationId);
        That(rebuilt.Changes.Unchanged==1 && rebuilt.Changes.WrittenValues==2 &&
            catalog.ActiveGeneration(feed.Id)==first.Identity.GenerationId,"prior format rewritten, equivalent current body reused, active index retained");
        catalog.ActivateGeneration(rebuilt.Identity,first.Identity.GenerationId);
        That(f61Search.RecordValues(record).Rows.Single(v=>v.Interpreted).Unit!.Conversion!.Declared is ["MW"],"pinned historical body retained");

        foreach(var (kind,state) in new[]
        {
            (UnitOrigin.ManualVerified,SearchNormalizationStatus.ManualVerified),
            (UnitOrigin.ManualAssumed,SearchNormalizationStatus.ManualAssumed),
            (UnitOrigin.DefaultVerified,SearchNormalizationStatus.Default),
            (UnitOrigin.DefaultAssumed,SearchNormalizationStatus.Default),
            (UnitOrigin.OverrideAssumed,SearchNormalizationStatus.Override),
            (UnitOrigin.OverrideVerified,SearchNormalizationStatus.Override)
        })
        {
            var value=legacyValue with {Unit=new(0,currentProof with {Origin=kind})};
            That(value.Normalization==state && (value with {Omitted=true}).Normalization==SearchNormalizationStatus.Unknown,
                $"search status for {kind} and omitted value");
        }

        (receipt,structure)=await Profile("<r><v>1 kW</v></r>");
        var rejected=await mapper.PreviewEditorAsync(feed.Id,receipt,structure.Id,plan,[],[1]);
        That(rejected.Proof==null && rejected.Records.Single().Record.Fields.Single().Issues is ["UnitDeclarationTransformed"],
            "real worker rejects deleted declaration in preview");
        try
        {
            await index.BuildAsync(feed.Id,definition,reuseGeneration:rebuilt.Identity.GenerationId);
            throw new InvalidOperationException("Expected invalid mapping in real index worker");
        }
        catch(IndexMappingException error) when(error.FieldIssues.Single().Reason=="UnitDeclarationTransformed") { }
        That(catalog.ActiveGeneration(feed.Id)==rebuilt.Identity.GenerationId,"rejected indexing preserves active generation");
        Console.WriteLine("PASS actual worker preview/index, versioned proof, historical classification, omitted detail, versioned reuse and rejection safety");

        IndexSearch OpenSearch()=>catalog.OpenSearch(new([feed.Id]),new(Fields:[field.Id],Interpreted:true));

        string BodyDigest(FieldValues evidence)
        {
            const string leaf=Row+"/Element:0:1:v";
            string textPath=structure.Paths.Single(p=>p.Path.Kind==NodeKind.Text).Path.Canonical;
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            Event(Row,1);Event(leaf,1);
            var body=Encoding.Unicode.GetBytes(evidence.Original.Single());
            hash.AppendData(body);
            Event(textPath,4,body.Length);
            Event(leaf,2);Event(Row,2);
            hash.AppendData(MappingWire.Encode(new[]{evidence}));
            return Convert.ToHexString(hash.GetHashAndReset());

            void Event(string path,byte kind,int length=0)
            {
                Span<byte> suffix=stackalloc byte[9];
                BinaryPrimitives.WriteInt64LittleEndian(suffix,length);
                suffix[8]=kind;
                hash.AppendData(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
                hash.AppendData(suffix);
            }
        }

        async Task<(Guid,StructureSnapshot)> Profile(string records)
        {
            await File.WriteAllTextAsync(file,"<feed>"+records+"</feed>");
            var acquired=(await acquirer.AcquireAsync(feed.Id)).AcquisitionId!.Value;
            return (acquired,await mapper.ProfileSnapshotAsync(feed.Id,acquired));
        }

        async Task<MappingRevision> Sign(MappingPlan mapping,Guid? prior,long[] occurrences)
        {
            var saved=catalog.SaveEditorDraft(feed.Id,prior,mapping,[]);
            var evidence=await mapper.PreviewEditorAsync(feed.Id,receipt,structure.Id,mapping,[],occurrences);
            return catalog.ConfirmEditorDraft(saved.RevisionId,receipt,structure.Id,evidence.Proof);
        }
    }

    private static async Task CheckWorkerAndIndex(string root,WorkerClient worker)
    {
        string file=Path.Combine(root,"units.xml");
        var catalog=new FeedCatalog(Path.Combine(root,"catalog"));
        var feed=new Feed(Guid.NewGuid(),"Syntetické jednotky",[new(Guid.NewGuid(),SourceKind.File,file)],[]);
        catalog.SaveFeed(feed);
        catalog.SetProductSchema(true);
        var field=catalog.ReadSemanticSchema().Fields.Single(f=>f.Key=="net_weight");
        That(field.EffectiveTarget==Kilogram,"standard product target");
        var acquirer=new FeedAcquirer(catalog,worker);
        var mapper=new FeedMapping(catalog,worker);
        var index=new FeedIndex(catalog,worker);
        var initial=await Profile("g");
        var legacyPlan=new MappingPlan(Row,new(),[new(field.Id,field.Name,"v",field.Category,Policy:Multiplicity.ExactlyOne,
            Type:Interpretation.Number)]);
        var legacy=await Sign(legacyPlan,initial);
        var oldDef=new IndexDefinition(IndexMode.Semantic,RevisionId:legacy.RevisionId);
        var prior=await index.BuildAsync(feed.Id,oldDef);
        catalog.ActivateGeneration(prior.Identity,null);
        catalog.Use(s=>{s.Exec(MappingChecks.DropProductParameterColumns+MappingChecks.DropMonitorTables+
            "ALTER TABLE IndexedValues DROP COLUMN unit; PRAGMA user_version=7");return true;});
        catalog=new FeedCatalog(catalog.Root);
        mapper=new(catalog,worker);index=new(catalog,worker);acquirer=new(catalog,worker);
        using var oldSearch=catalog.OpenSearch(new([feed.Id]),new(Fields:[field.Id],Interpreted:true));
        var oldHit=oldSearch.Query("1500").Next().First();
        That(oldSearch.RecordValues(new(oldHit.Identity,oldHit.Ordinal)).Rows.All(v=>v.Unit==null),"v7 catalog preserves legacy index and value");
        That(!Encoding.UTF8.GetString(MappingWire.Encode(legacyPlan)).Contains("Normalization",StringComparison.Ordinal),"legacy wire shape unchanged");
        var normalized=legacyPlan.Fields[0] with {Normalization=new(Kilogram,[new(UnitSourceKind.ValueContext,"@unit")])};
        var plan=legacyPlan with {Fields=[normalized]};
        var preview=await mapper.PreviewEditorAsync(feed.Id,initial.Receipt,initial.Profile.Id,plan,[],[1,2]);
        That(preview.Proof!=null && preview.Records.All(r=>r.Record.Fields[0].Interpreted.SequenceEqual(["1.5"])),"isolated worker production preview");
        var replacement=plan with {Fields=[normalized with {Normalization=normalized.Normalization! with {Override=new("kg",true)}}]};
        var stale=catalog.SaveEditorDraft(feed.Id,legacy.RevisionId,replacement,[]);
        await Fails<InvalidDataException>(()=>Task.Run(()=>catalog.ConfirmEditorDraft(stale.RevisionId,initial.Receipt,initial.Profile.Id,preview.Proof)));
        var modern=await Sign(plan,initial,legacy.RevisionId);
        var def=new IndexDefinition(IndexMode.Semantic,RevisionId:modern.RevisionId);
        await Fails<InvalidOperationException>(()=>index.BuildAsync(feed.Id,def,reuseGeneration:prior.Identity.GenerationId));
        string json=catalog.ExportMappingConfiguration(modern.RevisionId);
        var other=new FeedCatalog(Path.Combine(root,"imported"));
        other.ImportSemanticSchema(catalog.ExportSemanticSchema());
        That(MappingWire.Encode(other.ReadMappingConfiguration(json).Plan).AsSpan().SequenceEqual(MappingWire.Encode(plan)),"schema and plan JSON v2");
        var v1=JsonSerializer.Serialize(new MappingConfiguration(1,legacyPlan,[],[new(field.Id,field.Key,field.Name,field.Category,field.Type,field.Unit,false,false,false,null)]));
        That(other.ReadMappingConfiguration(v1).Version==1,"JSON v1 still accepted");
        await Fails<XmlProcessingException>(()=>Task.Run(()=>other.ReadMappingConfiguration(json.Replace("\"UnitId\":\"kg\"","\"UnitId\":\"n/a\""))));
        var fresh=await index.BuildAsync(feed.Id,def);
        That(catalog.ActiveGeneration(feed.Id)==prior.Identity.GenerationId,"completed candidate must not activate itself");
        catalog.ActivateGeneration(fresh.Identity,prior.Identity.GenerationId);
        using var search=catalog.OpenSearch(new([feed.Id]),new(Fields:[field.Id],Interpreted:true));
        var hit=search.Query("1.5").Next().First();
        var indexed=search.RecordValues(new(hit.Identity,hit.Ordinal)).Rows;
        That(indexed.Any(v=>v.Text=="1500" && !v.Interpreted && v.Unit?.OriginalIndex==0) &&
            indexed.Any(v=>v.Text=="1.5" && v.Unit?.Conversion is {SourceUnit:"g",TargetUnit:"kg",Origin:UnitOrigin.Declared}),"index provenance matches preview");
        var changed=await Profile("kg");
        using(var stop=new CancellationTokenSource())
        {
            var operation=index.BuildAsync(feed.Id,def,cancellation:stop.Token,reuseGeneration:fresh.Identity.GenerationId);
            stop.Cancel();
            await Fails<OperationCanceledException>(()=>operation);
        }
        That(catalog.ActiveGeneration(feed.Id)==fresh.Identity.GenerationId,"cancellation keeps active generation");
        var updated=await index.BuildAsync(feed.Id,def,reuseGeneration:fresh.Identity.GenerationId);
        That(updated.Changes.Unchanged==1 && updated.Changes.WrittenValues==2,"same original with different unit updates one body");
        catalog.ActivateGeneration(updated.Identity,fresh.Identity.GenerationId);
        That(search.Query("1.5").Next().Count==2,"pinned prior generation remains available");
        using var current=catalog.OpenSearch(new([feed.Id]),new(Fields:[field.Id],Interpreted:true));
        That(current.Query("1500").Next().Single().Ordinal==2 &&
            current.RecordValues(new(updated.Identity,1)).Rows.Any(v=>v.Unit?.Conversion?.SourceUnit=="g"),"updated and reused bodies retain independent provenance");
        var revised=await Sign(replacement,changed,modern.RevisionId);
        await Fails<InvalidOperationException>(()=>index.BuildAsync(feed.Id,new(IndexMode.Semantic,RevisionId:revised.RevisionId),
            reuseGeneration:updated.Identity.GenerationId));
        var error=await Profile("foobar");
        var invalid=await mapper.PreviewEditorAsync(feed.Id,error.Receipt,error.Profile.Id,plan,[],[2]);
        That(invalid.Proof==null && invalid.Records[0].Record.Fields[0] is {Original:["1500"],Interpreted.Length:0},"unknown unit keeps raw without proof");
        await Fails<IndexMappingException>(()=>index.BuildAsync(feed.Id,def,reuseGeneration:updated.Identity.GenerationId));
        That(catalog.ActiveGeneration(feed.Id)==updated.Identity.GenerationId,"normalization failure preserves active generation");
        await Fails<InvalidDataException>(()=>Task.Run(()=>catalog.SaveSemanticField(field with {Unit="g",PhysicalTarget=new(PhysicalQuantity.Mass,"g")})));
        var successor=catalog.SaveSemanticField(field with {Unit="g",PhysicalTarget=new(PhysicalQuantity.Mass,"g")},createRevision:true);
        That(successor.Id!=field.Id && successor.Previous==field.Id &&
            catalog.LoadRevision(modern.RevisionId).Plan.Fields[0].Normalization?.Target==Kilogram,"changed target archives historical meaning");
        Console.WriteLine("PASS isolated worker, atomic v7 migration, stale proof, JSON v1/v2, bounded indexed provenance, reuse, cancellation and semantic successor");

        async Task<(Guid Receipt,StructureSnapshot Profile)> Profile(string second)
        {
            await File.WriteAllTextAsync(file,$"<feed><r><v unit='g'>1500</v></r><r><v unit='{second}'>1500</v></r></feed>");
            Guid receipt=(await acquirer.AcquireAsync(feed.Id)).AcquisitionId!.Value;
            return (receipt,await mapper.ProfileSnapshotAsync(feed.Id,receipt));
        }

        async Task<MappingRevision> Sign(MappingPlan config,(Guid Receipt,StructureSnapshot Profile) data,Guid? previous=null)
        {
            var draft=catalog.SaveEditorDraft(feed.Id,previous,config,[]);
            var evidence=await mapper.PreviewEditorAsync(feed.Id,data.Receipt,data.Profile.Id,config,[],[1,2]);
            return catalog.ConfirmEditorDraft(draft.RevisionId,data.Receipt,data.Profile.Id,evidence.Proof);
        }
    }
}
