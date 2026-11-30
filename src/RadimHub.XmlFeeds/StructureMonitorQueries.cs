using Microsoft.Data.Sqlite;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed partial class FeedCatalog
{
    private const int MonitorPathLimit=256;
    private const string MonitorSelect="""
        SELECT e.id,e.feed,f.name,e.acquisition,e.predecessor,e.sequence,e.previous,e.current,e.algorithm,e.observed,
            e.reviewed,e.kind,e.importance,e.impact,e.beforePath,e.afterPath,e.uncertain,e.cardinality
        FROM StructureMonitorEvents e JOIN Feeds f ON f.id=e.feed
        """;
    private const string MonitorWhere="""
        WHERE ($p0 OR e.feed IN (SELECT value FROM json_each($p1)) OR e.feed IN
            (SELECT feed FROM FeedGroupMembers WHERE grp IN (SELECT value FROM json_each($p2))))
        AND ($p3 IS NULL OR e.observed >= $p3) AND ($p4 IS NULL OR e.observed <= $p4)
        AND ($p5 IS NULL OR e.importance=$p5) AND ($p6 IS NULL OR e.kind=$p6)
        AND ($p7=1 OR ($p7=0 AND e.reviewed IS NULL) OR ($p7=2 AND e.reviewed IS NOT NULL))
        AND ($p8 IS NULL OR ($p8=0 AND e.impact=0) OR e.impact & $p8<>0)
        AND ($p9 IS NULL OR monitor_path(e.beforePath,$p9) OR monitor_path(e.afterPath,$p9))
        """;

    public StructureMonitorPage ReadStructureEvents(StructureMonitorQuery query,StructureMonitorCursor? after=null,
        int size=40,CancellationToken cancellation=default)=>MonitorRead(cancellation,
            s=>ReadStructurePage(s,query,after,size,cancellation));

    public StructureMonitorResult ReadStructureMonitor(StructureMonitorQuery query,StructureMonitorCursor? after=null,
        int size=40,CancellationToken cancellation=default)=>MonitorRead(cancellation,s=>new StructureMonitorResult(
            ReadStructurePage(s,query,after,size,cancellation),ReadStructureSummary(s,query)));

    private static StructureMonitorPage ReadStructurePage(Session s,StructureMonitorQuery query,StructureMonitorCursor? after,
        int size,CancellationToken cancellation)
    {
        if(size is <1 or >StructureMonitorPageLimit) throw new ArgumentOutOfRangeException(nameof(size));
        var args=MonitorArguments(query);
        // A literal review predicate also allows the optimizer to use the partial pending index.
        string state=ReviewPredicate(query.Review);
        using var command=s.Command($"""
            {MonitorSelect}
            {MonitorWhere} {state}
            AND (e.observed,e.sequence,e.id)<($p10,$p11,$p12)
            ORDER BY e.observed DESC,e.sequence DESC,e.id DESC LIMIT $p13
            """,[..args,after?.Observed??long.MaxValue,after?.Sequence??long.MaxValue,after?.Id.ToString()??"~",size+1]);
        using var rows=command.ExecuteReader();
        var page=new List<StructureEvent>(size);
        while(rows.Read())
        {
            cancellation.ThrowIfCancellationRequested();
            if(page.Count==size)
            {
                var last=page[^1];
                return new StructureMonitorPage(page,new(Stamp(last.ObservedAt),last.Sequence,last.Id));
            }
            page.Add(MonitorEvent(rows));
        }
        return new StructureMonitorPage(page,null);
    }

    public StructureMonitorSummary ReadStructureMonitorSummary(StructureMonitorQuery? query=null,CancellationToken cancellation=default)=>
        MonitorRead(cancellation,s=>ReadStructureSummary(s,query??new(Review:StructureReviewFilter.All)));

    private static StructureMonitorSummary ReadStructureSummary(Session s,StructureMonitorQuery query)
    {
        var args=MonitorArguments(query);
        string state=ReviewPredicate(query.Review);
        using var cmd=s.Command($"""
            SELECT count(DISTINCT e.feed),count(DISTINCT e.acquisition||':'||e.algorithm),count(*),
                count(*) FILTER(WHERE e.reviewed IS NULL),count(*) FILTER(WHERE e.importance=3),
                count(*) FILTER(WHERE e.importance=2),count(*) FILTER(WHERE e.importance=1),count(*) FILTER(WHERE e.importance=0),
                count(DISTINCT CASE WHEN e.acquisition IS NULL THEN e.feed||':'||e.previous||':'||e.current||':'||e.algorithm END)
            FROM StructureMonitorEvents e {MonitorWhere} {state}
            """,args);
        using var rows=cmd.ExecuteReader();
        rows.Read();
        return new StructureMonitorSummary(rows.GetInt64(0),rows.GetInt64(1),rows.GetInt64(2),rows.GetInt64(3),
            rows.GetInt64(4),rows.GetInt64(5),rows.GetInt64(6),rows.GetInt64(7),rows.GetInt64(8));
    }

    private static Dictionary<Guid,FeedStructureAlert> StructureAlerts(Session s,CancellationToken cancellation)
    {
        using var cmd=s.Command("""
            SELECT feed,count(*),count(*) FILTER(WHERE importance=3),max(importance),max(observed)
            FROM StructureMonitorEvents WHERE reviewed IS NULL GROUP BY feed
            """);
        using var rows=cmd.ExecuteReader();
        var alerts=new Dictionary<Guid,FeedStructureAlert>();
        while(rows.Read())
        {
            cancellation.ThrowIfCancellationRequested();
            alerts.Add(rows.GetGuid(0),new(rows.GetInt64(1),rows.GetInt64(2),(StructureImportance)rows.GetInt32(3),MonitorTime(rows.GetInt64(4))));
        }
        return alerts;
    }

    public StructureEventDetail? ReadStructureEvent(Guid id,CancellationToken cancellation=default)=>MonitorRead<StructureEventDetail?>(cancellation,s=>
    {
        var entry=ReadEvent(s,id);
        if(entry==null) return null;
        var old=Snapshot(s,entry.Previous);
        var current=Snapshot(s,entry.Current);
        string? beforePath=entry.Before??entry.After,afterPath=entry.After??entry.Before;
        var oldStats=old.Paths.FirstOrDefault(p=>p.Path.Canonical==beforePath);
        var newStats=current.Paths.FirstOrDefault(p=>p.Path.Canonical==afterPath);
        var revisions=RevisionImpacts(StructureContexts(s,entry.Feed,entry.Acquisition,entry.Algorithm,entry.PreviousAcquisition),
            entry.Kind,entry.Before==null?null:oldStats,entry.After==null?null:newStats,current.Complete);
        var wanted=revisions.SelectMany(r=>r.Fields).ToHashSet();
        var names=ReadSemanticSchema(s).Fields.Where(f=>wanted.Contains(f.Id)).ToDictionary(f=>f.Id,f=>f.Name);
        var before=ReadStructureOccurrence(s,entry.PreviousAcquisition,entry.Algorithm);
        var after=ReadStructureOccurrence(s,entry.Acquisition,entry.Algorithm);
        var (state,compatible)=ReadStructureAttempt(s,entry);
        var histories=new[]{beforePath,afterPath}.OfType<string>().Distinct(StringComparer.Ordinal)
            .Select(path=>ReadStructurePath(s,entry.Feed,entry.Algorithm,path,cancellation)).ToArray();
        bool exists=entry.Acquisition!=null && s.One("""
            SELECT 1 FROM FeedAcquisitions a JOIN SnapshotFiles b ON b.hash=a.hash AND b.state='Available' WHERE a.id=$p0
            """,entry.Acquisition.ToString())!=null;
        return new(entry,before,after,oldStats,newStats,revisions,names,histories,exists,state,compatible);
    });

    public int MarkStructureEvents(IReadOnlyList<Guid> ids,bool reviewed,CancellationToken cancellation=default)
    {
        if(ids.Count is <1 or >StructureMonitorPageLimit || ids.Any(id=>id==Guid.Empty)) throw new ArgumentException("StructureReviewScope");
        return Use(s=>
        {
            cancellation.ThrowIfCancellationRequested();
            long? timestamp=reviewed?DateTimeOffset.UtcNow.UtcTicks:null;
            s.Exec("""
                UPDATE StructureMonitorEvents SET reviewed=$p1 WHERE id IN (SELECT value FROM json_each($p0))
                    AND (($p1 IS NULL)<>(reviewed IS NULL))
                """,Pack(ids.Distinct()),timestamp);
            cancellation.ThrowIfCancellationRequested();
            return (int)(long)s.One("SELECT changes()")!;
        });
    }

    public int MarkStructureObservation(Guid eventId,bool reviewed,CancellationToken cancellation=default)=>Use(s=>
    {
        cancellation.ThrowIfCancellationRequested();
        var entry=ReadEvent(s,eventId);
        if(entry==null) return 0;
        long? timestamp=reviewed?DateTimeOffset.UtcNow.UtcTicks:null;
        s.Exec("""
            UPDATE StructureMonitorEvents SET reviewed=$p5 WHERE feed=$p0 AND acquisition IS $p1 AND predecessor IS $p2
                AND previous=$p3 AND current=$p4 AND algorithm=$p6 AND (($p5 IS NULL)<>(reviewed IS NULL))
            """,entry.Feed.ToString(),entry.Acquisition?.ToString(),entry.PreviousAcquisition?.ToString(),entry.Previous.ToString(),
            entry.Current.ToString(),timestamp,entry.Algorithm);
        cancellation.ThrowIfCancellationRequested();
        return (int)(long)s.One("SELECT changes()")!;
    });

    private T MonitorRead<T>(CancellationToken token,Func<Session,T> read)=>Use(s=>
    {
        token.ThrowIfCancellationRequested();
        s.Db.CreateFunction<string?,string?,bool>("monitor_path",MonitorPathMatches,isDeterministic:true);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        SQLitePCL.raw.sqlite3_progress_handler(s.Db.Handle,1000,_=>deadline.IsCancellationRequested?1:0,null);
        try
        {
            var result=read(s);
            token.ThrowIfCancellationRequested();
            if(deadline.IsCancellationRequested) throw new TimeoutException("StructureMonitorTime");
            return result;
        }
        catch(SqliteException error) when(error.SqliteErrorCode==9 && deadline.IsCancellationRequested)
        {
            token.ThrowIfCancellationRequested();
            throw new TimeoutException("StructureMonitorTime",error);
        }
        finally {SQLitePCL.raw.sqlite3_progress_handler(s.Db.Handle,0,null,null);}
    },false);

    private static bool MonitorPathMatches(string? canonical,string? filter)=>canonical!=null && filter!=null &&
        (canonical.Contains(filter,StringComparison.Ordinal) ||
            CanonicalXmlPath.Display(canonical).Contains(filter,StringComparison.Ordinal) ||
            CanonicalXmlPath.Display(canonical,includeNamespace:true).Contains(filter,StringComparison.Ordinal));

    private static string ReviewPredicate(StructureReviewFilter review)=>review switch
    {
        StructureReviewFilter.Unreviewed=>"AND e.reviewed IS NULL",StructureReviewFilter.Reviewed=>"AND e.reviewed IS NOT NULL",_=>""
    };

    private static object?[] MonitorArguments(StructureMonitorQuery query)
    {
        var scope=query.Scope??new(All:true);
        if(query.From>query.To || scope.Feeds is {Length:>128} || scope.Groups is {Length:>128} ||
            query.CanonicalPath is {Length:>1024} || !Enum.IsDefined(query.Review) ||
            query.Kind is {} kind && !Enum.IsDefined(kind) || query.Importance is {} level && !Enum.IsDefined(level) ||
            query.Impact is {} impact && !Enum.IsDefined(impact))
            throw new ArgumentException("StructureMonitorFilter");
        return [scope.All,Pack(scope.Feeds??[]),Pack(scope.Groups??[]),query.From?.UtcTicks,query.To?.UtcTicks,
            (int?)query.Importance,(int?)query.Kind,(int)query.Review,(int?)query.Impact,
            string.IsNullOrWhiteSpace(query.CanonicalPath)?null:query.CanonicalPath];
    }

    private static StructureEvent? ReadEvent(Session s,Guid id)
    {
        using var query=s.Command(MonitorSelect+"\nWHERE e.id=$p0",id.ToString());
        using var rows=query.ExecuteReader();
        return rows.Read()?MonitorEvent(rows):null;
    }

    private static StructureEvent MonitorEvent(SqliteDataReader row)=>new(row.GetGuid(0),row.GetGuid(1),row.GetString(2),
        row.IsDBNull(3)?null:row.GetGuid(3),row.IsDBNull(4)?null:row.GetGuid(4),row.GetInt64(5),row.GetGuid(6),row.GetGuid(7),
        row.GetInt32(8),MonitorTime(row.GetInt64(9)),row.IsDBNull(10)?null:MonitorTime(row.GetInt64(10)),(StructureChangeKind)row.GetInt32(11),
        (StructureImportance)row.GetInt32(12),(StructureImpact)row.GetInt32(13),String(row[14]),String(row[15]),row.GetBoolean(16),
        row.IsDBNull(17)?null:Decode<CardinalityDelta>(row.GetString(17)));

    private static (string? State,bool? Compatible) ReadStructureAttempt(Session s,StructureEvent entry)
    {
        if(entry.Acquisition==null) return (null,null);
        using var cmd=s.Command("""
            SELECT result,json_extract(report,'$.Compatible') FROM UpdateAttempts
            WHERE feed=$p0 AND json_extract(report,'$.Acquisition')=$p1 AND ended IS NOT NULL
            ORDER BY started DESC,id DESC LIMIT 1
            """,entry.Feed.ToString(),entry.Acquisition.ToString());
        using var rows=cmd.ExecuteReader();
        return rows.Read()?(rows.GetString(0),rows.IsDBNull(1)?null:rows.GetBoolean(1)):(null,null);
    }

    private static StructurePathHistory ReadStructurePath(Session s,Guid feed,int algorithm,string path,CancellationToken cancellation)
    {
        using var cmd=s.Command("""
            WITH recent AS MATERIALIZED (
                SELECT a.id,a.acquired,a.sequence,o.structure,o.observed FROM FeedAcquisitions a
                JOIN StructureObservations o ON o.acquisition=a.id AND o.algorithm=$p1
                WHERE a.feed=$p0 ORDER BY a.sequence DESC LIMIT $p3
            )
            SELECT o.id,o.structure,o.acquired,o.observed,json_extract(h.definition,'$.Complete'),
                EXISTS(SELECT 1 FROM json_each(h.definition,'$.Paths') AS p WHERE json_extract(p.value,'$.Path.Canonical')=$p2)
            FROM recent o JOIN StructureHistory h ON h.id=o.structure ORDER BY o.sequence DESC
            """,feed.ToString(),algorithm,path,MonitorPathLimit+1);
        using var rows=cmd.ExecuteReader();
        var series=new List<(StructurePathOccurrence Event,bool Complete,bool Present)>();
        while(rows.Read())
        {
            cancellation.ThrowIfCancellationRequested();
            series.Add((new(rows.GetGuid(0),rows.GetGuid(1),rows.GetDateTimeOffset(2),rows.GetDateTimeOffset(3)),
                rows.GetBoolean(4),rows.GetBoolean(5)));
        }
        bool limited=series.Count>MonitorPathLimit;
        StructurePathOccurrence? first=null,last=null,absent=null,returned=null;
        foreach(var (item,complete,present) in series.Take(MonitorPathLimit).Reverse())
        {
            if(present)
            {
                first??=item;
                last=item;
                if(absent!=null) returned??=item;
            }
            else if(complete && first!=null) absent??=item;
        }
        return new(path,limited?null:first,last,limited?null:absent,returned,limited);
    }
}
