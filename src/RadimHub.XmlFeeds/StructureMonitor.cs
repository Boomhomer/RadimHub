using System.Security.Cryptography;
using System.Text;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public enum StructureChangeKind
{
    ElementAdded, ElementRemoved, AttributeAdded, AttributeRemoved, Namespace, NodeKind, Multiplicity, Coverage,
    RecordPath, PossibleMove, PossibleRename
}
public enum StructureImportance { Unknown, Information, Warning, Critical }
public enum StructureReviewFilter { Unreviewed, All, Reviewed }

[Flags]
public enum StructureImpact
{
    None=0, Unmapped=1, Optional=2, Required=4, UsedPath=8, RecordPath=16, Identity=32, Multiplicity=64, UnitContext=128, Unknown=256
}
[Flags]
public enum StructureRevisionRole { ActiveIndex=1, UpdatePolicy=2, LatestConfirmed=4, Draft=8, Observation=16 }

public sealed record StructureEvent(Guid Id,Guid Feed,string FeedName,Guid? Acquisition,Guid? PreviousAcquisition,long Sequence,
    Guid Previous,Guid Current,int Algorithm,DateTimeOffset? ObservedAt,DateTimeOffset? ReviewedAt,StructureChangeKind Kind,
    StructureImportance Importance,StructureImpact Impact,string? Before,string? After,bool Uncertain,CardinalityDelta? Cardinality);
public sealed record StructureMonitorQuery(FeedScope? Scope=null,DateTimeOffset? From=null,DateTimeOffset? To=null,
    StructureImportance? Importance=null,StructureChangeKind? Kind=null,StructureReviewFilter Review=StructureReviewFilter.Unreviewed,
    StructureImpact? Impact=null,string? CanonicalPath=null);
public sealed record StructureMonitorCursor(long Observed,long Sequence,Guid Id);
public sealed record StructureMonitorPage(IReadOnlyList<StructureEvent> Rows,StructureMonitorCursor? Next);
public sealed record StructureMonitorResult(StructureMonitorPage Page,StructureMonitorSummary Summary);
public sealed record StructureMonitorSummary(long Feeds,long Observations,long Differences,long Unreviewed,long Critical,
    long Warnings,long Information,long Unknown,long LegacyTransitions=0);
public sealed record FeedStructureAlert(long Unreviewed,long Critical,StructureImportance? Highest,DateTimeOffset? LastObserved);
public sealed record StructureRevisionImpact(Guid Revision,int Number,StructureRevisionRole Role,bool Confirmed,
    StructureImpact Impact,StructureImportance Importance,Guid[] Fields,StructureImpact Before=StructureImpact.None,
    StructureImpact After=StructureImpact.None,Guid[]? BeforeFields=null,Guid[]? AfterFields=null);
public sealed record StructurePathOccurrence(Guid Acquisition,Guid Structure,DateTimeOffset AcquiredAt,DateTimeOffset ObservedAt);
public sealed record StructurePathHistory(string CanonicalPath,StructurePathOccurrence? First,StructurePathOccurrence? Last,
    StructurePathOccurrence? FirstAbsentAfterPresence,StructurePathOccurrence? Returned,bool Limited);
public sealed record StructureEventDetail(StructureEvent Event,StructurePathOccurrence? PreviousObservation,
    StructurePathOccurrence? CurrentObservation,PathStatistics? PreviousPath,PathStatistics? CurrentPath,
    IReadOnlyList<StructureRevisionImpact> Revisions,IReadOnlyDictionary<Guid,string> FieldNames,IReadOnlyList<StructurePathHistory> History,
    bool SnapshotAvailable,string? UpdateState,bool? Compatibility);

public sealed partial class FeedCatalog
{
    public const int StructureMonitorPageLimit=64;

    private static void MigrateStructureMonitor(Session s)
    {
        s.Exec("""
            CREATE TABLE StructureMonitorEvents(
                id TEXT PRIMARY KEY, feed TEXT NOT NULL REFERENCES Feeds ON DELETE CASCADE,
                acquisition TEXT REFERENCES FeedAcquisitions ON DELETE CASCADE,
                predecessor TEXT REFERENCES FeedAcquisitions ON DELETE CASCADE, sequence INTEGER NOT NULL,
                previous TEXT NOT NULL REFERENCES StructureHistory ON DELETE CASCADE,
                current TEXT NOT NULL REFERENCES StructureHistory ON DELETE CASCADE,
                algorithm INTEGER NOT NULL, observed INTEGER NOT NULL, reviewed INTEGER,
                kind INTEGER NOT NULL, importance INTEGER NOT NULL, impact INTEGER NOT NULL,
                beforePath TEXT, afterPath TEXT, uncertain INTEGER NOT NULL, cardinality TEXT);
            CREATE INDEX MonitorChronology ON StructureMonitorEvents(observed DESC,sequence DESC,id DESC);
            CREATE INDEX MonitorPending ON StructureMonitorEvents(observed DESC,sequence DESC,id DESC) WHERE reviewed IS NULL;
            CREATE INDEX MonitorFeedPending ON StructureMonitorEvents(feed,importance,observed) WHERE reviewed IS NULL;
            CREATE INDEX MonitorFeedHistory ON StructureMonitorEvents(feed,observed DESC,sequence DESC,id DESC);
            CREATE INDEX MonitorTransition ON StructureMonitorEvents(acquisition,algorithm);
            CREATE INDEX MonitorPredecessor ON StructureMonitorEvents(predecessor);
            CREATE INDEX MonitorPreviousProfile ON StructureMonitorEvents(previous);
            CREATE INDEX MonitorCurrentProfile ON StructureMonitorEvents(current);
            CREATE INDEX MonitorGroupLookup ON FeedGroupMembers(grp,feed);
            """);
        long after=0;
        while(true)
        {
            using var read=s.Command("""
                SELECT o.rowid,a.id,a.sequence,c.definition FROM StructureObservations o
                JOIN FeedAcquisitions a ON a.id=o.acquisition JOIN ObservationChanges c
                    ON c.acquisition=o.acquisition AND c.algorithm=o.algorithm
                WHERE o.rowid>$p0 AND c.context=(SELECT min(i.context) FROM ObservationChanges i
                    WHERE i.acquisition=o.acquisition AND i.algorithm=o.algorithm)
                ORDER BY o.rowid LIMIT 128
                """,after);
            var batch=new List<(Guid Acquisition,long Sequence,SchemaComparison Transition)>();
            using(var rows=read.ExecuteReader())
                while(rows.Read())
                {
                    after=rows.GetInt64(0);
                    batch.Add((rows.GetGuid(1),rows.GetInt64(2),Decode<SchemaComparison>(rows.GetString(3))));
                }
            if(batch.Count==0) break;
            foreach(var (acquisition,sequence,edge) in batch)
                if(edge.PreviousAcquisition is Guid predecessor)
                    ProjectStructureEvents(s,Snapshot(s,edge.Previous),Snapshot(s,edge.Current),predecessor,acquisition,sequence);
        }
        after=0;
        while(true)
        {
            using var read=s.Command("""
                SELECT c.rowid,c.previous,c.current FROM StructureComparisons c WHERE c.rowid>$p0 AND c.rowid=(
                    SELECT min(p.rowid) FROM StructureComparisons p WHERE p.previous=c.previous AND p.current=c.current)
                ORDER BY c.rowid LIMIT 128
                """,after);
            var batch=new List<(Guid Previous,Guid Current)>();
            using(var rows=read.ExecuteReader())
                while(rows.Read())
                {
                    after=rows.GetInt64(0);
                    batch.Add((rows.GetGuid(1),rows.GetGuid(2)));
                }
            if(batch.Count==0) break;
            foreach(var (previous,current) in batch) ProjectStructureEvents(s,Snapshot(s,previous),Snapshot(s,current),null,null,0);
        }
        s.Exec("PRAGMA user_version=9");
    }

    private static void ClearStructureEvents(Session s,string acquisition,int algorithm)=>
        s.Exec("DELETE FROM StructureMonitorEvents WHERE acquisition=$p0 AND algorithm=$p1",acquisition,algorithm);

    private static void MigrateStructureImpact(Session s)
    {
        long after=0;
        while(true)
        {
            using var query=s.Command("""
                SELECT e.rowid,e.previous,e.current,e.predecessor,e.acquisition,e.sequence FROM StructureMonitorEvents e
                WHERE e.rowid>$p0 AND e.beforePath<>e.afterPath AND e.rowid=(
                    SELECT min(c.rowid) FROM StructureMonitorEvents c WHERE c.acquisition IS e.acquisition
                    AND c.previous=e.previous AND c.current=e.current AND c.beforePath<>c.afterPath)
                ORDER BY e.rowid LIMIT 64
                """,after);
            var batch=new List<(Guid Previous,Guid Current,Guid? Predecessor,Guid? Acquisition,long Sequence)>();
            using(var rows=query.ExecuteReader())
            while(rows.Read())
            {
                after=rows.GetInt64(0);
                batch.Add((rows.GetGuid(1),rows.GetGuid(2),rows.IsDBNull(3)?null:rows.GetGuid(3),
                    rows.IsDBNull(4)?null:rows.GetGuid(4),rows.GetInt64(5)));
            }
            if(batch.Count==0) break;
            foreach(var edge in batch)
                ProjectStructureEvents(s,Snapshot(s,edge.Previous),Snapshot(s,edge.Current),
                    edge.Predecessor,edge.Acquisition,edge.Sequence,pairedOnly:true);
        }
        s.Exec("PRAGMA user_version=10");
    }

    private static void ProjectStructureEvents(Session s,StructureSnapshot previous,StructureSnapshot current,Guid? predecessor,
        Guid? acquisition,long sequence,bool pairedOnly=false)
    {
        if(!pairedOnly && acquisition is Guid id)
            s.Exec("DELETE FROM StructureMonitorEvents WHERE acquisition=$p0 AND algorithm=$p1 AND predecessor IS NOT $p2",
                id.ToString(),current.Algorithm,predecessor?.ToString());
        if(previous.Id==current.Id) return;
        long observed=Stamp(ReadStructureOccurrence(s,acquisition,current.Algorithm)?.ObservedAt);
        var oldPaths=previous.Paths.ToDictionary(x=>x.Path.Canonical,StringComparer.Ordinal);
        var newPaths=current.Paths.ToDictionary(x=>x.Path.Canonical,StringComparer.Ordinal);
        var revisions=StructureContexts(s,current.FeedId,acquisition,current.Algorithm,predecessor);
        using var insert=s.Command("""
            INSERT INTO StructureMonitorEvents VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7,$p8,NULL,$p9,$p10,$p11,$p12,$p13,$p14,$p15)
            ON CONFLICT(id) DO UPDATE SET importance=excluded.importance,impact=excluded.impact
            ""","",current.FeedId.ToString(),acquisition?.ToString(),predecessor?.ToString(),sequence,previous.Id.ToString(),
            current.Id.ToString(),current.Algorithm,observed,0,0,0,null,null,false,null);
        insert.Prepare();
        foreach(var change in SchemaDiff.Compare(previous,current).Changes)
        {
            if(pairedOnly && (change.Before==null || change.After==null || change.Before==change.After)) continue;
            PathStatistics? old=change.Before is {} before?oldPaths[before]:null;
            PathStatistics? next=change.After is {} after?newPaths[after]:null;
            if((old??next)?.Path.Kind is not (NodeKind.Element or NodeKind.Attribute)) continue;
            if(Classify(change,(old??next)!.Path.Kind) is not {} kind) continue;
            var impacts=RevisionImpacts(revisions,kind,old,next,current.Complete);
            var flags=impacts.Aggregate(StructureImpact.None,(all,row)=>all|row.Impact);
            var importance=impacts.Select(x=>x.Importance).DefaultIfEmpty(StructureImportance.Unknown).Max();
            bool reliable=kind switch
            {
                StructureChangeKind.ElementRemoved or StructureChangeKind.AttributeRemoved or StructureChangeKind.RecordPath=>current.Complete,
                StructureChangeKind.ElementAdded or StructureChangeKind.AttributeAdded=>previous.Complete,
                _=>!change.Uncertain
            };
            if(flags==StructureImpact.None)
                flags=!reliable?StructureImpact.Unknown:
                    old==null?StructureImpact.Unmapped:revisions.Length==0?StructureImpact.Unknown:StructureImpact.None;
            if(importance==StructureImportance.Unknown && reliable && (old==null || revisions.Length>0))
                importance=StructureImportance.Information;
            if(!reliable && importance==StructureImportance.Information) importance=StructureImportance.Unknown;

            // Observation identity includes the replaced edge, so review can only survive an identical transition.
            var key=Pack(new {current.FeedId,current.Algorithm,Previous=previous.Id,Current=current.Id,predecessor,acquisition,kind,
                change.Before,change.After,change.Cardinality});
            Guid eventId=new(SHA256.HashData(Encoding.UTF8.GetBytes(key)).AsSpan(0,16));
            insert.Parameters[0].Value=eventId.ToString();
            insert.Parameters[9].Value=(int)kind;
            insert.Parameters[10].Value=(int)importance;
            insert.Parameters[11].Value=(int)flags;
            insert.Parameters[12].Value=(object?)change.Before??DBNull.Value;
            insert.Parameters[13].Value=(object?)change.After??DBNull.Value;
            insert.Parameters[14].Value=!reliable || change.Uncertain && kind is StructureChangeKind.Multiplicity or StructureChangeKind.Coverage;
            insert.Parameters[15].Value=change.Cardinality is {} cardinality?Pack(cardinality):DBNull.Value;
            insert.ExecuteNonQuery();
        }
    }

    private static StructureChangeKind? Classify(SchemaChange change,NodeKind kind)=>change.Reason switch
    {
        "NewPath"=>kind==NodeKind.Attribute?StructureChangeKind.AttributeAdded:StructureChangeKind.ElementAdded,
        "ObservedAbsent" or "RecordPathAbsent"=>kind==NodeKind.Attribute?StructureChangeKind.AttributeRemoved:StructureChangeKind.ElementRemoved,
        "NamespaceChanged"=>StructureChangeKind.Namespace,"NodeKindChanged"=>StructureChangeKind.NodeKind,
        "CardinalityClass" or "CardinalityRange"=>StructureChangeKind.Multiplicity,"PresenceFrequency"=>StructureChangeKind.Coverage,
        "RecordCandidateChanged"=>StructureChangeKind.RecordPath,"PossibleMove"=>StructureChangeKind.PossibleMove,
        "PossibleRename"=>StructureChangeKind.PossibleRename,_=>null
    };

    private sealed record MonitorRevision(MappingRevision Revision,StructureRevisionRole Role,Guid[] Keys,
        IReadOnlyDictionary<Guid,string[]> Dependencies,IReadOnlyDictionary<Guid,string[]> Units,IReadOnlyDictionary<Guid,string> Paths);

    private static MonitorRevision[] StructureContexts(Session s,Guid feed,Guid? acquisition,int algorithm,Guid? predecessor=null)
    {
        string id=feed.ToString();
        var roles=new Dictionary<Guid,StructureRevisionRole>();
        var policy=ReadPolicy(s,feed).Definition;
        var active=s.One("SELECT definition FROM FeedGenerations WHERE feed=$p0 AND state='Active'",id) is string definition?
            Decode<IndexDefinition>(definition):null;
        Add(active?.RevisionId,StructureRevisionRole.ActiveIndex);
        Add(policy.RevisionId,StructureRevisionRole.UpdatePolicy);
        Add(Latest(true),StructureRevisionRole.LatestConfirmed);
        Add(Latest(false),StructureRevisionRole.Draft);
        foreach(var observation in new[]{predecessor,acquisition}.OfType<Guid>())
            foreach(string context in s.Strings("""
                SELECT revision FROM ObservationRevisions WHERE acquisition=$p0 AND algorithm=$p1 ORDER BY revision LIMIT 12
                """,observation.ToString(),algorithm)) Add(Guid.Parse(context),StructureRevisionRole.Observation);

        var revisions=new List<MonitorRevision>();
        foreach(var (revisionId,role) in roles)
        {
            if(s.One("SELECT definition FROM MappingRevisions WHERE id=$p0",revisionId.ToString()) is not string json) continue;
            var revision=Decode<MappingRevision>(json);
            if(revision.FeedId!=feed) continue;
            var keys=RecordKeys(s,revisionId).Concat(active?.RevisionId==revisionId?active.KeyFields??[]:[])
                .Concat(policy.RevisionId==revisionId?policy.KeyFields??[]:[]).Distinct().ToArray();
            revisions.Add(new(revision,role,keys,MappingRules.Dependencies(revision.Plan),
                MappingRules.UnitDependencies(revision.Plan),MappingRules.FieldPaths(revision.Plan)));
        }
        return revisions.ToArray();

        Guid? Latest(bool confirmed)
        {
            string predicate=confirmed?"IS NOT NULL":"IS NULL";
            return s.One($"""
                SELECT r.id FROM MappingRevisions r JOIN MappingProfiles p ON p.id=r.profile WHERE p.feed=$p0
                    AND json_extract(r.definition,'$.Confirmed') {predicate}
                ORDER BY json_extract(r.definition,'$.Created') DESC,r.number DESC,r.id LIMIT 1
                """,id) is string revision?Guid.Parse(revision):null;
        }
        void Add(Guid? value,StructureRevisionRole role)
        {
            if(value is Guid revision) roles[revision]=roles.GetValueOrDefault(revision)|role;
        }
    }

    private static StructureRevisionImpact[] RevisionImpacts(MonitorRevision[] revisions,StructureChangeKind kind,
        PathStatistics? old,PathStatistics? next,bool complete)
    {
        bool removal=kind is StructureChangeKind.ElementRemoved or StructureChangeKind.AttributeRemoved;
        bool range=kind==StructureChangeKind.Multiplicity;
        bool hint=kind is StructureChangeKind.PossibleMove or StructureChangeKind.PossibleRename;
        var affected=new List<StructureRevisionImpact>();
        foreach(var entry in revisions)
        {
            var revision=entry.Revision;
            var before=EvaluateSide(old,entry,removal,range:false);
            var after=EvaluateSide(next,entry,removal:false,range);
            var flags=before.Flags|after.Flags;
            bool critical=before.Critical||after.Critical;
            var importance=critical && complete && revision.Confirmed!=null?StructureImportance.Critical:
                flags==StructureImpact.None?StructureImportance.Information:
                hint || removal && !complete?StructureImportance.Unknown:StructureImportance.Warning;
            affected.Add(new(revision.RevisionId,revision.Number,entry.Role,revision.Confirmed!=null,flags,importance,
                before.Fields.Concat(after.Fields).Distinct().ToArray(),before.Flags,after.Flags,before.Fields,after.Fields));
        }
        return affected.ToArray();
    }

    private static (StructureImpact Flags,bool Critical,Guid[] Fields) EvaluateSide(PathStatistics? evidence,MonitorRevision entry,
        bool removal,bool range)
    {
        if(evidence==null) return (StructureImpact.None,false,[]);
        string path=evidence.Path.Canonical,branch=path+"/";
        bool record=Related(entry.Revision.Plan.RecordPath);
        var flags=record?StructureImpact.RecordPath:StructureImpact.None;
        bool critical=record && removal;
        var fields=new List<Guid>();
        foreach(var binding in entry.Revision.Plan.Fields)
        {
            Guid id=binding.FieldId;
            bool mapped=entry.Dependencies[id].Any(Related);
            bool units=entry.Units.TryGetValue(id,out var unitPaths) && unitPaths.Any(Related);
            if(!mapped && !units) continue;
            fields.Add(id);
            if(units) flags|=StructureImpact.UnitContext;
            if(!mapped) continue;
            bool required=binding.Required || binding.Minimum>0 || binding.Policy==Multiplicity.ExactlyOne;
            bool key=entry.Keys.Contains(id);
            flags|=StructureImpact.UsedPath|(required?StructureImpact.Required:StructureImpact.Optional);
            if(key) flags|=StructureImpact.Identity;
            if(range) flags|=StructureImpact.Multiplicity;
            if(required || key) critical|=removal || range && entry.Paths[id]==path &&
                MappingRules.HasObservedCardinalityConflict(entry.Revision.Plan.RecordPath,binding,evidence);
        }
        return (flags,critical,fields.ToArray());
        bool Related(string target)=>target==path || target.StartsWith(branch,StringComparison.Ordinal);
    }

    private static long Stamp(DateTimeOffset? time)=>time?.UtcTicks??0;
    private static DateTimeOffset? MonitorTime(long ticks)=>ticks==0?null:new DateTimeOffset(ticks,TimeSpan.Zero);
    private static StructurePathOccurrence? ReadStructureOccurrence(Session s,Guid? acquisition,int algorithm)
    {
        if(acquisition==null) return null;
        using var cmd=s.Command("""
            SELECT o.structure,a.acquired,o.observed FROM StructureObservations o JOIN FeedAcquisitions a ON a.id=o.acquisition
            WHERE o.acquisition=$p0 AND o.algorithm=$p1
            """,acquisition.ToString(),algorithm);
        using var rows=cmd.ExecuteReader();
        return rows.Read()?new(acquisition.Value,rows.GetGuid(0),rows.GetDateTimeOffset(1),rows.GetDateTimeOffset(2)):null;
    }
}
