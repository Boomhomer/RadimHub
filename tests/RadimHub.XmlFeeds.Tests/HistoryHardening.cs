using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class HistoryHardening
{
    internal static async Task Run(string dir,WorkerClient worker)
    {
        Differences();
        var catalog=new FeedCatalog(Path.Combine(dir,"library"));
        var feed=Guid.NewGuid();
        string path=Path.Combine(dir,"source.xml");
        var source=new Source(Guid.NewGuid(),SourceKind.File,path);
        var group=new FeedGroup(Guid.NewGuid(),"group");
        catalog.SaveGroup(group);
        catalog.SaveFeed(new(feed,"timeline",[source],[group.Id]));
        var acquire=new FeedAcquirer(catalog,worker);
        var mapping=new FeedMapping(catalog,worker);
        const string a="<r><row><v>sample</v></row></r>", b="<r><row><w>one</w></row></r>";
        async Task<Acquisition> Get(string xml)
        {
            File.WriteAllText(path,xml);
            return await acquire.AcquireAsync(feed);
        }
        var first=await Get(a);
        var profile=await mapping.ProfileAsync(feed);
        var repeated=await mapping.ProfileAsync(feed,true);
        That(profile.Id==repeated.Id && repeated.Paths.Any(p=>p.Samples.Count>0) &&
            catalog.History(feed).Single().Paths.All(p=>p.Samples.Count==0),"immutable snapshot with on-demand samples");
        var second=await Get(a);
        await mapping.ProfileAsync(feed);
        That(first.AcquisitionId!=second.AcquisitionId && catalog.Observations(feed).Count==2 && catalog.Changes(feed).Count==0,"A -> A");
        var third=await Get(b);
        using var input=await acquire.OpenSnapshotAsync(third.Hash);
        await using var run=worker.Map(input,new(third.Hash,MappingMode.Structure));
        var delayed=await run.Completion;
        var fourth=await Get(a);
        await mapping.ProfileAsync(feed);
        var fifth=await Get(b);
        await mapping.ProfileAsync(feed);
        That(catalog.Changes(feed).Single().PreviousAcquisition==fourth.AcquisitionId,"provisional adjacency before delayed completion");
        catalog.Observe(feed,third,delayed,null);
        catalog.Observe(feed,third,delayed,null);
        var timeline=catalog.Observations(feed);
        That(timeline.Select(o=>o.Sequence).SequenceEqual(new long[]{1,2,3,4,5}) && timeline.Select(o=>o.AcquisitionId)
            .SequenceEqual(new[]{first,second,third,fourth,fifth}.Select(item=>item.AcquisitionId!.Value)),"acquisition order");
        var edges=catalog.Changes(feed);
        That(edges.Select(e=>e.PreviousAcquisition).SequenceEqual(new[]{second.AcquisitionId,third.AcquisitionId,fourth.AcquisitionId}) &&
            edges.Select(e=>e.CurrentAcquisition).SequenceEqual(new[]{third.AcquisitionId,fourth.AcquisitionId,fifth.AcquisitionId}) &&
            catalog.Load(feed).LastSuccess==fifth && catalog.History(feed).Count==2,"A B A B despite late B");
        await Get(b.Replace("one","two",StringComparison.Ordinal));
        await mapping.ProfileAsync(feed);
        That(catalog.History(feed).Count==3 && catalog.Changes(feed).Count==3,"different bytes, same data structure");
        Console.WriteLine("PASS A/A/B/A/B, acquisition UUID and order, three transitions, late insertion, idempotence, immutable profiles and equivalent snapshots");

        string record=profile.Paths.Single(p=>p.Path.LocalName=="row").Path.Canonical;
        var field=new MappingField(Guid.NewGuid(),"value","v",Required:true);
        var draft=catalog.CreateDraft(feed,new(record,new(),[field]));
        File.Delete(Path.Combine(catalog.Root,"snapshots",first.Hash+".xml"));
        var signed=catalog.Confirm(draft.RevisionId,profile.Id,record);
        That(signed.Evidence==new ConfirmationEvidence(profile.Id,first.Hash,profile.Algorithm) &&
            signed.ConfirmationStatus=="Documented","historical evidence without XML");
        var current=await mapping.CompatibilityAsync(signed.RevisionId);
        That(!current.Compatible && current.Hash!=signed.Evidence!.Hash && catalog.LoadRevision(signed.RevisionId).Evidence==signed.Evidence,
            "current compatibility separate from historical confirmation");
        var edit1=catalog.Edit(signed.RevisionId,draft.Plan);
        var edit2=catalog.Edit(signed.RevisionId,draft.Plan);
        That(edit1.Number==2 && edit2.Number==3 && edit2.Evidence==null && edit2.Confirmed==null &&
            edit2.ProfileId==signed.ProfileId && edit2.Plan.Fields[0].FieldId==field.FieldId,"edit older immutable revision");
        catalog.Observe(feed,third,delayed,signed);
        That(catalog.ChangesForRevision(signed.RevisionId).Any(x=>x.CurrentAcquisition==third.AcquisitionId &&
            x.Changes.Any(c=>c.Fields.Contains(field.FieldId))) && catalog.Changes(feed).Count==3,"context attaches once");
        Console.WriteLine("PASS historical confirmation identity after XML removal, current incompatibility, stable IDs and revision numbers 1/2/3");

        catalog.SaveFeed(new(Guid.NewGuid(),"pending",[new(Guid.NewGuid(),SourceKind.Http,"http://127.0.0.1",PublicHttp:true,TrustNetwork:true)],[]));
        string backup=catalog.Export(true);
        var cfg=JsonSerializer.Deserialize<Configuration>(backup)!;
        That(cfg.Version==3 && cfg.Mapping!.Revisions.Single(r=>r.RevisionId==signed.RevisionId).Evidence==signed.Evidence &&
            JsonSerializer.Deserialize<Configuration>(catalog.Export())!.Mapping!.Observations==null,"versioned export");
        var forged=cfg.Mapping!.Revisions.Select(r=>r.RevisionId==signed.RevisionId ?
            r with {Evidence=new(Guid.NewGuid(),new string('0',64),99)}:r).ToArray();
        catalog.Import(FeedCatalog.Pack(cfg with {Mapping=cfg.Mapping with {Revisions=forged}}),true);
        That(catalog.LoadRevision(signed.RevisionId).Evidence==signed.Evidence,"local audit survives a foreign assertion");
        var restore=new FeedCatalog(Path.Combine(dir,"restore"));
        restore.Import(backup,true);
        restore.Import(backup,true);
        That(FeedCatalog.Pack(restore.Observations(feed))==FeedCatalog.Pack(catalog.Observations(feed)) &&
            FeedCatalog.Pack(restore.Changes(feed))==FeedCatalog.Pack(catalog.Changes(feed)) &&
            restore.LoadRevision(signed.RevisionId).ConfirmationStatus=="Draft" && restore.LoadRevision(signed.RevisionId).Evidence==null &&
            restore.Select(all:true).Any(id=>restore.Load(id).Definition.Sources.Any(s=>s.ApprovalRequired)),"idempotent import, local trust");
        var altered=cfg.Mapping!.Observations!.Select(o=>o.Sequence==1?o with {Hash=new string('A',64)}:o).ToArray();
        await Fails<InvalidDataException>(()=>Task.Run(()=>restore.Import(FeedCatalog.Pack(cfg with {
            Groups=[group with {Name="must roll back"}],Mapping=cfg.Mapping with {Observations=altered}}),true)));
        That(restore.LoadGroups().Single().Name=="group","invalid observation rolls back import");
        Console.WriteLine("PASS JSON v3 timeline round-trip, import replay, foreign drafts, trust retention and conflict rollback");
        await Migration(catalog,feed,source,group,signed,edges[0]);
    }

    private static async Task Migration(FeedCatalog catalog,Guid feed,Source source,FeedGroup group,MappingRevision signed,SchemaComparison edge)
    {
        var old=catalog.Load(feed).LastSuccess! with {AcquisitionId=null};
        var legacy=edge with {PreviousAcquisition=null,CurrentAcquisition=null};
        catalog.Use(s=>{
            s.Exec(MappingChecks.DropObservationTables);
            s.Exec("UPDATE MappingRevisions SET definition=json_remove(definition,'$.Evidence')");
            s.Exec("UPDATE Feeds SET success=json_remove(success,'$.AcquisitionId') WHERE id=$p0",feed.ToString());
            s.Exec("INSERT INTO Validators VALUES($p0,$p1,'endpoint','etag',NULL)",source.Id.ToString(),old.Hash);
            s.Exec("INSERT INTO StructureComparisons VALUES($p0,$p1,NULL,$p2)",edge.Previous.ToString(),edge.Current.ToString(),FeedCatalog.Pack(legacy));
            s.Exec("PRAGMA user_version=3; CREATE TABLE ObservationChanges(dummy TEXT)");
            return true;
        });
        await Fails<SqliteException>(()=>Task.Run(()=>new FeedCatalog(catalog.Root)));
        That(catalog.Use(s=>(long)s.One("PRAGMA user_version")! ==3 &&
            s.One("SELECT name FROM sqlite_master WHERE name='FeedAcquisitions'")==null,false),"migration rollback");
        catalog.Use(s=>{s.Exec("DROP TABLE ObservationChanges");return true;});
        var reopened=new FeedCatalog(catalog.Root);
        var rev=reopened.LoadRevision(signed.RevisionId);
        That(reopened.Load(feed).LastSuccess==old && reopened.Load(feed).Definition.Sources.Single()==source &&
            reopened.LoadGroups().Contains(group) && reopened.Validation(source.Id)?.Tag=="etag" &&
            rev.ConfirmationStatus=="LegacyUndocumented" && rev.Confirmed==signed.Confirmed &&
            reopened.Observations(feed).Count==0 && reopened.History(feed).Count==3 &&
            reopened.Changes(feed).Single().CurrentAcquisition==null && reopened.LegacyComparisons(feed).Count==1,"migrated history is undated");
        var oldCfg=JsonSerializer.Deserialize<Configuration>(reopened.Export(true))!;
        var imported=new FeedCatalog(Path.Combine(Path.GetDirectoryName(catalog.Root)!,"legacy-import"));
        imported.Import(FeedCatalog.Pack(oldCfg with {Version=2,Mapping=oldCfg.Mapping! with {Observations=null}}),true);
        That(imported.LegacyComparisons(feed).Count==1 && imported.Observations(feed).Count==0,"legacy JSON");
        reopened.Use(s=>{s.Exec("PRAGMA user_version=10");return true;});
        await Fails<InvalidDataException>(()=>Task.Run(()=>new FeedCatalog(catalog.Root)));
        Console.WriteLine("PASS schema 3 -> 4, DDL rollback, preserved source/group/validator/snapshots/revisions/legacy diff, unknown schema and v2 backup");
    }

    private static void Differences()
    {
        Guid feed=Guid.NewGuid();
        StructureSnapshot Profile(string xml)
        {
            using var bytes=new MemoryStream(Encoding.UTF8.GetBytes(xml));
            var p=XmlEngine.Analyze(bytes);
            return new(Guid.NewGuid(),feed,p.Sha256,SchemaDiff.Algorithm,SchemaDiff.Fingerprint(p.Structure),DateTimeOffset.UtcNow,true,p.Structure.ToArray());
        }
        const string xml="<r xmlns:a='urn:u'><row><a:v>1</a:v><a:v>2</a:v><maybe/></row><row><a:v>3</a:v><a:v>4</a:v></row></r>";
        var left=Profile(xml);
        var prefix=Profile("<?xml version='1.0'?>"+xml.Replace("xmlns:a","xmlns:b").Replace("a:v","b:v"));
        That(left.Shape==prefix.Shape && SchemaDiff.Compare(left,prefix).Changes.Length==0,"prefix/declaration excluded");
        That(SchemaDiff.CompareLegacy(left,prefix,null).Changes.Length>0,"archive uses historical comparison semantics");
        var uri=Profile(xml.Replace("urn:u","urn:v"));
        That(left.Shape!=uri.Shape && SchemaDiff.Compare(left,uri).Changes.Any(c=>c.Reason=="NamespaceChanged"),"changed URI");
        string path=left.Paths.Single(p=>p.Path.LocalName=="row").Path.Canonical;
        var f=new MappingField(Guid.NewGuid(),"v","a:v",Minimum:2,Maximum:2);
        var filtered=new MappingField(Guid.NewGuid(),"filtered","a:v[@id='x']",Maximum:1);
        var rev=new MappingRevision(Guid.NewGuid(),Guid.NewGuid(),feed,1,DateTimeOffset.UtcNow,DateTimeOffset.UtcNow,
            new(path,new(){["a"]="urn:u"},[f,filtered]));
        var more=Profile(xml.Replace("<a:v>2","<a:v>0</a:v><a:v>2"));
        var changes=SchemaDiff.Compare(left,more,rev).Changes;
        That(changes.Any(c=>c.Reason=="CardinalityRange" && c.Cardinality==new CardinalityDelta(2,2,2,3) &&
            c.Fields.Contains(filtered.FieldId) && c.Uncertain) && changes.Any(c=>c.Reason=="ExpectedCardinality" &&
            c.Severity==Severity.Incompatible && c.Fields.SequenceEqual([f.FieldId])),"range and exact expectations");
        var minimum=Profile(xml.Replace("<a:v>3</a:v>",""));
        That(SchemaDiff.Compare(left,minimum,rev).Changes.Any(c=>c.Cardinality==new CardinalityDelta(2,2,1,2)),"minimum within N");
        var allowed=rev with {Plan=rev.Plan with {Fields=[f with {Maximum=4}]}};
        That(SchemaDiff.Compare(left,more,allowed).Changes.Any(c=>c.Reason=="CardinalityRange" &&
            c.Severity==Severity.Information),"observed range fits direct field expectation");
        var count=Profile(xml.Replace("</r>",xml[(xml.IndexOf("<row>",StringComparison.Ordinal))..]));
        That(SchemaDiff.Compare(left,count,rev).Changes.Length==0 && SchemaDiff.Compare(left,count).Changes.Length==0,"record count only");
        var absent=Profile(xml.Replace("<maybe/>",""));
        That(SchemaDiff.Compare(left,absent,rev).Changes.Any(c=>c.Reason=="ObservedAbsent" && c.Severity==Severity.Information),"optional absence");
        Console.WriteLine("PASS declaration/prefix versus namespace URI, N-to-N minimum/maximum, expected cardinality, filtered dependencies, optional absence and record-count-only growth");
    }
}
