using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class MappingChecks
{
    private static string Hash(byte[] data)=>Convert.ToHexString(SHA256.HashData(data));
    private static MappingField Field(string name,string selector)=>new(Guid.NewGuid(),name,selector);
    internal const string DropMonitorTables=DropValueLengths+"DROP TABLE StructureMonitorEvents; DROP INDEX MonitorGroupLookup;";
    /// <summary>Návrat pod verzi 13: měření délek hodnot a jejich trigger retence (IF EXISTS kvůli skládání řetězců).</summary>
    internal const string DropIndexOverflow="DROP TABLE IF EXISTS GenerationValueOverflow; DROP TABLE IF EXISTS IndexOmittedValues;";
    internal const string DropValueLengths=DropIndexOverflow+"DROP TRIGGER IF EXISTS StructureValueLengthsRetention; DROP TABLE IF EXISTS StructureValueLengths;";
    internal const string DropProductParameterColumns=DropValueLengths+"ALTER TABLE IndexBodies DROP COLUMN parameters; ALTER TABLE IndexedValues DROP COLUMN parameter;";
    internal const string DropSemanticTables=DropMonitorTables+"DROP TABLE MappingRecordKeys; DROP TABLE SemanticSchemaFields; DROP TABLE SemanticSchemaGroups; DROP TABLE SemanticSchemaOptions;";
    internal const string DropIndexTables=DropSemanticTables+"DROP TABLE SnapshotFiles; DROP TABLE UpdateAttempts; DROP TABLE UpdatePolicies; DROP TABLE GenerationCosts; DROP TABLE UnusedBodies; DROP TABLE GenerationOrigins; DROP TABLE Records; DROP TABLE ValueTrigram; DROP TABLE ValueFTS; DROP TABLE IndexedValues; "+
        "DROP TABLE IndexBodies; DROP TABLE StructurePaths; DROP TABLE GenerationPins; DROP TABLE FeedGenerations;";
    internal const string DropObservationTables=DropIndexTables+"DROP TABLE ObservationChanges; DROP TABLE ObservationRevisions; "+
        "DROP TABLE StructureObservations; DROP TABLE FeedAcquisitions;";
    internal const string DropMappingTables=DropObservationTables+"DROP TABLE StructureComparisons; DROP TABLE StructureHistory; "+
        "DROP TABLE MappingRevisions; DROP TABLE MappingProfiles; DROP TABLE SemanticCategories;";
    internal static async Task Run(string dir,WorkerClient worker)
    {
        await Hardening.WorkerLifecycle();
        await Wire(worker);
        await Library(dir,worker);
        Differences();
    }
    internal static int FaultReply(byte[] header,Stream input,Stream output)
    {
        byte[] size=new byte[4];
        input.ReadExactly(size);
        int n=BinaryPrimitives.ReadInt32LittleEndian(size);
        if(n is <1 or >MappingWire.RequestLimit) return 78;
        byte[] data=new byte[n];
        input.ReadExactly(data);
        var request=MappingWire.Decode<MappingRequest>(data);
        int mode=input.ReadByte();
        if(mode=='C') header[5]^=1;
        output.Write(header,0,20);
        var wire=new MappingWire(output,request.OutputBudget);
        wire.Write(MappingWire.Path,new PathStatistics(new("/Element:0:1:r",NodeKind.Element,"","r"),1,1,1,1,1,1,0,0,"unknown",[]));
        if(mode=='T') return 0;
        wire.Write(MappingWire.End,new MappingFooter(request.Hash,1,1,1,new(0,0,[]),1)
        {
            // L: analýza struktury bez naměřených délek hodnot musí host odmítnout.
            ValueLengths=request.Mode==MappingMode.Structure && mode!='L' ? new(ValueLength.Algorithm,[0],[0]) : null
        });
        if(mode=='X') output.WriteByte(0);
        return 0;
    }
    private static async Task Wire(WorkerClient worker)
    {
        var plan=new MappingPlan("/Element:0:1:r/Element:0:1:i",new(),[Field("value",".") with {ValueLimit=65536}]);
        byte[] bytes=Encoding.UTF8.GetBytes("<r><i>"+new string('Ž',20000)+"</i></r>");
        async Task Extract(MappingRequest request,byte[] input)
        {
            using var stream=new MemoryStream(input);
            await using var run=worker.Map(stream,request);
            var rows=new List<MappedRecord>();
            await foreach(var row in run.Records.ReadAllAsync()) rows.Add(row);
            var result=await run.Completion;
            That(result.Footer.Hash==request.Hash && rows[0].Fields[0].Original[0].Length==20000,"fragmented value");
        }
        var request=new MappingRequest(Hash(bytes),MappingMode.Extract,plan);
        await Extract(request,bytes);
        await Fails<XmlProcessingException>(()=>Extract(request with {Hash=new string('0',64)},bytes));
        await Fails<InvalidDataException>(()=>Extract(request with {OutputBudget=1024},bytes));
        await Fails<XmlProcessingException>(()=>Extract(request with {Plan=plan with {Fields=[Field("last","i[last()]")]},SubtreeBudget=1024},bytes));
        foreach(string selector in new[]{"../v","/v","a//b","document('x')","a|b","x:*","item[position()>1]","@x/y","s:unknown"})
            await Fails<XmlProcessingException>(()=>Task.Run(()=>MappingRules.FieldPaths(plan with {Fields=[Field("bad",selector)]})));
        await Fails<XmlProcessingException>(()=>Task.Run(()=>MappingRules.FieldPaths(plan with {
            Fields=[Field("SKU","@sku") with {Category="sku",Type=Interpretation.Number}]})));
        byte[] many=Encoding.UTF8.GetBytes("<r>"+string.Concat(Enumerable.Repeat("<i>test</i>",3000))+"</r>");
        using var mem=new MemoryStream(many);
        using var cancel=new CancellationTokenSource();
        await using(var run=worker.Map(mem,new(Hash(many),MappingMode.Extract,plan),cancellation:cancel.Token))
        {
            using var wait=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while(run.Records.Count<4) await Task.Delay(10,wait.Token);
            That(!run.Completion.IsCompleted,"bounded channel backpressure");
            cancel.Cancel();
            await Fails<OperationCanceledException>(()=>run.Completion);
        }
        foreach(int n in new[]{0,16385,25})
        {
            byte[] header=new byte[6];header[0]=MappingWire.Record;header[1]=1;
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(2),n);
            using var broken=new MemoryStream(header);
            var wire=new MappingWire(broken,100000);
            if(n==25) await Fails<EndOfStreamException>(()=>wire.ReadAsync(default));
            else await Fails<InvalidDataException>(()=>wire.ReadAsync(default));
        }
        var fixture=new WorkerClient(Environment.ProcessPath!);
        foreach(char mode in "CHTXL")
        {
            byte[] input=[(byte)mode];
            using var stream=new MemoryStream(input);
            async Task Read()
            {
                await using var run=fixture.Map(stream,new(mode=='H'?new string('0',64):Hash(input),MappingMode.Structure));
                await run.Completion;
            }
            if(mode=='T') await Fails<EndOfStreamException>(Read);
            else await Fails<InvalidDataException>(Read);
        }
        Console.WriteLine("PASS RHM2 fragments, quota and incomplete frames, hash rejection, backpressure/cancel, bounded fallback and selector allowlist");
    }

    private static void Differences()
    {
        Guid feed=Guid.NewGuid();
        StructureSnapshot Profile(string xml)
        {
            using var input=new MemoryStream(Encoding.UTF8.GetBytes(xml));
            var analysis=XmlEngine.Analyze(input);
            return new(Guid.NewGuid(),feed,analysis.Sha256,SchemaDiff.Algorithm,SchemaDiff.Fingerprint(analysis.Structure),
                DateTimeOffset.UtcNow,true,analysis.Structure.ToArray());
        }
        var only=Profile("<envelope><body><note>one</note></body></envelope>");
        That(MappingRules.Propose(only.Paths).Single().Path.EndsWith("8:envelope"),"root candidate without repeats");
        var before=Profile("<r><row flag='a'><x xmlns='urn:before'/><box><oldName>1</oldName></box><a><move/></a><v>1</v><opt/></row><row><v>2</v></row></r>");
        var after=Profile("<r><row><flag>a</flag><x xmlns='urn:after'/><box><newName>2</newName></box><b><move/></b><v>text</v><v>x</v></row><row/></r>");
        var delta=SchemaDiff.Compare(before,after);
        foreach(string reason in new[]{"NewPath","ObservedAbsent","NamespaceChanged","NodeKindChanged","CardinalityClass",
            "PresenceFrequency","EstimatedType","PossibleMove","PossibleRename"})
            That(delta.Changes.Any(c=>c.Reason==reason),"missing diff "+reason);
        That(delta.Changes.Any(c=>c.Reason=="ObservedAbsent" && c.Before!.EndsWith("3:opt") &&
            c.Severity==Severity.Information && c.Uncertain),"uncertain optional absence");
        var alternative=Profile("<batch><part/><part/><part/></batch>");
        That(MappingRules.Propose(alternative.Paths).First().Path.EndsWith("4:part") &&
            SchemaDiff.Compare(before,alternative).Changes.Any(c=>c.Reason=="RecordCandidateChanged"),"alternative record shape");
        var small=Profile("<r><item>1</item><item>2</item></r>");
        var bigger=Profile("<r><item>1</item><item>2</item><item>3</item></r>");
        That(small.Shape==bigger.Shape && SchemaDiff.Compare(small,bigger).Changes.Length==0,"frequency alone is not a schema change");
        try {SchemaDiff.Compare(small,bigger with {Algorithm=99});throw new InvalidOperationException("algorithm accepted");}
        catch(ArgumentException) {}
        Console.WriteLine("PASS non-repeating and alternative structures, count-only revisions, namespace/kind/type/cardinality/presence changes, rename/move hints and uncertain optional absence");
    }

    private static async Task Library(string dir,WorkerClient worker)
    {
        string data=Path.Combine(dir,"data"),path=Path.Combine(dir,"sample.xml");
        const string xml="""
            <feed xmlns:x="urn:one" xmlns:y="urn:two"><entry code="0007"><x:name> A<b>B</b>C </x:name>
            <y:name>other</y:name><f id="GTIN">000007</f><p name="Color"><v>red</v></p>
            <PARAM><PARAM_NAME>Barva</PARAM_NAME><VAL>blue</VAL></PARAM><image>a</image><image>b</image>
            <empty/><spaces>  </spaces><n>1,25</n><bad>oops</bad><mass>2kg</mass><truth>true</truth><private>canary-text</private></entry>
            <entry code="0008"><x:name>two</x:name></entry></feed>
            """;
        File.WriteAllText(path,xml);
        var catalog=new FeedCatalog(data);
        Guid feed=Guid.NewGuid();
        var source=new Source(Guid.NewGuid(),SourceKind.File,path);
        catalog.SaveFeed(new(feed,"sample",[source],[]));
        var acquirer=new FeedAcquirer(catalog,worker);
        var first=await acquirer.AcquireAsync(feed);
        catalog.Use(s=>{s.Exec("INSERT INTO Validators VALUES($p0,$p1,'fixture','etag',NULL)",source.Id.ToString(),first.Hash);return true;});
        // Reconstruct the reviewed v2 schema with real B data, then force and roll back a failing migration.
        first=first with {AcquisitionId=null};
        catalog.Use(s=>{s.Exec("UPDATE Feeds SET success=$p0 WHERE id=$p1",FeedCatalog.Pack(first),feed.ToString());
            s.Exec(DropMappingTables+"PRAGMA user_version=2; CREATE TABLE MappingProfiles(dummy TEXT)");return true;});
        await Fails<SqliteException>(()=>Task.Run(()=>new FeedCatalog(data)));
        That(catalog.Use(s=>s.One("SELECT name FROM sqlite_master WHERE name='SemanticCategories'")==null &&
            (long)s.One("PRAGMA user_version")! ==2,false),"transactional DDL rollback");
        catalog.Use(s=>{s.Exec("DROP TABLE MappingProfiles");return true;});
        catalog=new FeedCatalog(data);
        That(catalog.Load(feed).LastSuccess==first && catalog.Validation(source.Id)?.Tag=="etag" &&
            catalog.Categories().Count==20,"v2 migration and default categories");
        first=await acquirer.AcquireAsync(feed);
        var mapping=new FeedMapping(catalog,worker);
        var profile=await mapping.ProfileAsync(feed,true);
        var proposals=MappingRules.Propose(profile.Paths);
        var record=proposals.First().Path;
        That(record.EndsWith("5:entry") && proposals.All(p=>p.Reason.Length>0),"record proposals");
        var root=proposals.Last().Path;
        var plan=new MappingPlan(record,new(){["a"]="urn:one",["z"]="urn:two"},[
            Field("code","@code") with {Required=true,Category="sku"},
            Field("direct","a:name"),Field("all","a:name") with {Text=TextMode.StringValue},
            Field("other","z:name"),Field("filter","f[@id='GTIN']"),Field("color","p[@name='Color']/v"),
            Field("xpath","PARAM[PARAM_NAME='Barva']/VAL"),Field("last","image[last()]"),
            Field("images","image") with {Policy=Multiplicity.Join,Separator="/"},
            Field("empty","empty"),Field("ws","spaces"),Field("missing","absent"),
            Field("price","n") with {Type=Interpretation.Number,Culture="cs-CZ"},
            Field("bad","bad") with {Type=Interpretation.Number},
            Field("unit","mass") with {Transforms=[new(TransformKind.Unit,"kg","g",1000)]},
            Field("edits","a:name") with {Transforms=[new(TransformKind.Trim),new(TransformKind.Replace,"A","X"),new(TransformKind.Lower)]},
            Field("truth","truth") with {Type=Interpretation.Boolean},
            Field("first","image") with {Policy=Multiplicity.First},Field("last policy","image") with {Policy=Multiplicity.Last},
            Field("exact","image") with {Policy=Multiplicity.ExactlyOne}
        ]);
        var preview=await mapping.PreviewAsync(feed,plan,1);
        var f=preview.Single().Record.Fields;
        That(preview[0].Hash==first.Hash && preview[0].Record.Occurrence==1 &&
            f[0].Original.Single()=="0007" && f[1].Original.Single()==" AC " && f[2].Original.Single()==" ABC " &&
            f[3].Original.Single()=="other" && f[4].Original.Single()=="000007" && f[5].Original.Single()=="red" &&
            f[6].Original.Single()=="blue" && f[7].Original.Single()=="b" && f[8].Original.SequenceEqual(["a","b"]) &&
            f[8].Interpreted.Single()=="a/b" && f[9].Original.Single()=="" && f[10].Original.Single()=="  " && f[11].Original.Length==0 &&
            f[12].Interpreted.Single()=="1.25" && f[13].Original.Single()=="oops" && f[13].Issues.Contains("TransformFailed") &&
            f[14].Interpreted.Single()=="2000g" && f[15].Interpreted.Single()=="xc" && f[16].Interpreted.Single()=="true" &&
            f[17].Interpreted.Single()=="a" && f[18].Interpreted.Single()=="b" && f[19].Issues.Contains("Cardinality"),"mapping semantics");
        var rootPreview=await mapping.PreviewAsync(feed,new(root,new(),[]));
        That(rootPreview.Single().Record.Fields[0].Original.Single().Contains("canary-text"),"manual root record");
        var selected=await mapping.PreviewAsync(feed,plan,3,occurrences:[2,15]);
        That(selected.Count==1 && selected[0].Record.Occurrence==2 && selected[0].Record.Fields[0].Original.Single()=="0008","ordinal preview");
        var draft=catalog.CreateDraft(feed,plan);
        await Fails<InvalidDataException>(()=>Task.Run(()=>catalog.Confirm(draft.RevisionId,profile.Id,root)));
        var confirmed=catalog.Confirm(draft.RevisionId,profile.Id,record);
        var compatibility=await mapping.CompatibilityAsync(confirmed.RevisionId);
        That(!compatibility.Compatible && compatibility.Issues.Any(i=>i.FieldId==plan.Fields[13].FieldId),"separate compatibility report");
        var revised=catalog.Edit(confirmed.RevisionId,plan with {Fields=[plan.Fields[0]]});
        That(revised.Number==2 && revised.ProfileId==confirmed.ProfileId && revised.Confirmed==null &&
            catalog.LoadRevision(confirmed.RevisionId).Plan.Fields.Length==20,"immutable revisions");
        var ok=catalog.Confirm(revised.RevisionId,profile.Id,record);
        That((await mapping.CompatibilityAsync(ok.RevisionId)).Compatible,"compatible");
        Guid other=Guid.NewGuid();
        catalog.SaveFeed(new(other,"other",[source with {Id=Guid.NewGuid()}],[]));
        That(catalog.Duplicate(ok.RevisionId,other).Confirmed==null,"transfer draft");
        catalog.AddCategory(new("colour","Colour",["Color"]));
        That(SchemaDiff.Suggest(profile.Paths,catalog.Categories()).Any(x=>x.Category=="gtin" || x.Category=="image"),"suggestions");
        var ideas=SchemaDiff.SuggestFields(profile,record,catalog.Categories());
        That(ideas.Namespaces.Values.Contains("urn:one") && ideas.Fields.Any(i=>i.Category=="name" &&
            i.Selector!.EndsWith(":name",StringComparison.Ordinal)),"usable relative namespace selector");
        That(SchemaDiff.Fingerprint(profile.Paths.Reverse())==profile.Shape,"stable fingerprint");
        File.WriteAllText(path,"<feed><entry/><entry/><entry/></feed>");
        await acquirer.AcquireAsync(feed);
        var bad=await mapping.CompatibilityAsync(ok.RevisionId);
        That(!bad.Compatible && bad.Issues.Any(i=>i.Reason=="RequiredMissing" && i.Count==3),"required field loss");
        var history=catalog.History(feed);
        That(history.Count==2 && catalog.Changes(feed).SelectMany(c=>c.Changes).Any(c=>c.Reason=="ObservedAbsent" &&
            c.Severity==Severity.Incompatible && c.Fields.Contains(plan.Fields[0].FieldId)),"observed structural loss");
        int changes=catalog.Changes(feed).Count;
        await mapping.CompatibilityAsync(ok.RevisionId);
        That(catalog.History(feed).Count==2 && catalog.Changes(feed).Count==changes,"history deduplicated");
        File.Delete(Path.Combine(data,"snapshots",first.Hash+".xml"));
        That(catalog.History(feed,other).Count==2,"history survives snapshot deletion");
        catalog.SaveFeed(new(Guid.NewGuid(),"pending",[new(Guid.NewGuid(),SourceKind.Http,"http://127.0.0.1",PublicHttp:true,TrustNetwork:true)],[]));
        string backup=catalog.Export(true);
        That(!backup.Contains("canary-text") && !catalog.Export().Contains(profile.Shape),"public export");
        var restored=new FeedCatalog(Path.Combine(dir,"restored"));
        restored.Import(backup,true);
        That(restored.Categories().Count==21 && restored.History(feed).Count==2 && restored.Changes(feed).Count==changes &&
            restored.LoadRevision(ok.RevisionId).Confirmed==null && restored.Select(all:true).Any(id=>restored.Load(id).Definition.Sources.Any(s=>s.ApprovalRequired)),
            "atomic import with history, pending trust and draft mappings");
        restored.Import(backup,true);
        var cfg=JsonSerializer.Deserialize<Configuration>(backup)!;
        var tampered=cfg.Mapping!.Revisions.Select(r=>r.RevisionId==ok.RevisionId ?
            r with {Plan=r.Plan with {RecordPath=root}}:r).ToArray();
        await Fails<InvalidDataException>(()=>Task.Run(()=>catalog.Import(FeedCatalog.Pack(cfg with {Mapping=cfg.Mapping with {Revisions=tampered}}),true)));
        That(catalog.LoadRevision(ok.RevisionId).Plan.RecordPath==record,"import preserves confirmed meaning");
        File.WriteAllText(path,"<feed><entry><padding>"+new string('a',350000)+"</padding></entry></feed>");
        var large=await acquirer.AcquireAsync(feed);
        var denied=await mapping.CompatibilityAsync(confirmed.RevisionId);
        That(!denied.Compatible && denied.Issues.Any(i=>i.Reason=="SubtreeBudget") &&
            catalog.Load(feed).LastSuccess==large && catalog.LoadRevision(confirmed.RevisionId).Confirmed==confirmed.Confirmed,
            "quota report preserves acquisition and confirmed revision");
        File.WriteAllText(path,"<different/>");
        await acquirer.AcquireAsync(feed);
        var noRows=await mapping.CompatibilityAsync(confirmed.RevisionId);
        That(!noRows.Compatible && noRows.Issues.Any(i=>i.Reason=="RecordPathAbsent") &&
            noRows.Issues.Any(i=>i.Reason=="NamespaceNotObserved"),"record and namespace compatibility");
        Console.WriteLine("PASS v2 migration/rollback, candidates and root, namespaces, selectors, cardinality, text modes, raw/transformed values");
        Console.WriteLine("PASS drafts, confirmation, duplication, compatibility, shape fingerprint, severity, detached history and safe JSON import");
    }
}
