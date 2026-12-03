namespace RadimHub.XmlFeeds;

public sealed record HistoryTimelineRequest(Guid[] Feeds,HistoryIdentity Identity,string[] Product,DateTimeOffset? From,DateTimeOffset? Through,
    HistoryValueOptions Values);
public enum HistoryPresence { Present, Absent, Ambiguous, Partial, NoIndex, Deleted, Incompatible }
public sealed record HistoryPoint(Guid Feed,Guid Acquisition,long Sequence,DateTimeOffset Acquired,HistoryGeneration? Generation,
    HistoryPresence Presence,bool Conditional,int Alternatives,IReadOnlyList<HistoryTimelineValue> Values);
public sealed record HistoryTimelineValue(Guid Field,string Name,HistoryValueSide Value,decimal? Number,string? Basis,int? Segment);
public sealed record HistoryTimelineEvidence(Guid Feed,DateTimeOffset Time,UpdateState Result,UpdateOperation Operation);
public sealed record HistorySeries(Guid Feed,DateTimeOffset? FirstKnown,DateTimeOffset? LastKnown,DateTimeOffset? FirstAbsenceAfterPresence,
    IReadOnlyList<DateTimeOffset> Returns,bool EarlierEvidenceOmitted);
public sealed record HistoryNumericRange(Guid Feed,Guid Field,int Segment,string? Basis,decimal Minimum,decimal Maximum,decimal Latest,
    DateTimeOffset Acquired,bool Conditional);
internal sealed record HistoryAcquisitionPoint(Guid Feed,Guid Receipt,long Sequence,DateTimeOffset Acquired,HistoryGeneration? Generation,
    bool Deleted,int Alternatives);
internal sealed record HistoryTimelinePlan(HistoryAcquisitionPoint[] Points,HistoryTimelineEvidence[] Attempts,Guid[] LimitedFeeds);

public sealed partial class FeedCatalog
{
    internal HistoryTimelinePlan PlanTimeline(HistoryTimelineRequest request,int perFeed,CancellationToken token)=>Use(s=>
    {
        var result=new List<HistoryAcquisitionPoint>();
        var attempts=new List<HistoryTimelineEvidence>();
        var limited=new List<Guid>();
        foreach(Guid feed in request.Feeds)
        {
            token.ThrowIfCancellationRequested();
            string? from=request.From?.UtcDateTime.ToString("O",System.Globalization.CultureInfo.InvariantCulture);
            string? through=request.Through?.UtcDateTime.ToString("O",System.Globalization.CultureInfo.InvariantCulture);
            using var intake=s.Command("""
                SELECT id,sequence,acquired FROM FeedAcquisitions
                WHERE feed=$p0 AND ($p1 IS NULL OR julianday(acquired)>=julianday($p1)) AND ($p2 IS NULL OR julianday(acquired)<=julianday($p2))
                ORDER BY sequence DESC LIMIT $p3
                """,feed.ToString(),from,through,perFeed+1);
            var points=new List<(Guid Id,long Sequence,DateTimeOffset Acquired)>();
            using(var rows=intake.ExecuteReader())
                while(rows.Read()) {token.ThrowIfCancellationRequested();points.Add((rows.GetGuid(0),rows.GetInt64(1),rows.GetDateTimeOffset(2)));}
            if(points.Count>perFeed) limited.Add(feed);
            foreach(var (receipt,sequence,acquired) in points.Take(perFeed).Reverse())
            {
                token.ThrowIfCancellationRequested();
                using var lookup=s.Command(HistoryGenerationSelect+" "+"""
                     WHERE d.acquisition=$p0 AND d.feed=$p1 AND d.activated IS NOT NULL
                     ORDER BY CASE d.state WHEN 'Active' THEN 0 WHEN 'Retired' THEN 1 ELSE 2 END,d.activated DESC,d.g DESC LIMIT 1
                    """,receipt.ToString(),feed.ToString());
                HistoryGeneration? generation;
                using(var row=lookup.ExecuteReader()) generation=row.Read()?ReadHistoricalGeneration(row,feed):null;
                long alternatives=(long)s.One("SELECT count(*) FROM FeedGenerations WHERE feed=$p0 AND acquisition=$p1 AND state IN ('Active','Retired','Ready')",
                    feed.ToString(),receipt.ToString())!;
                result.Add(new(feed,receipt,sequence,acquired,generation is {Activated:true}?generation:null,
                    generation?.Kind==HistoryGenerationKind.Deleted,(int)Math.Min(int.MaxValue,Math.Max(0,alternatives-(generation is {Activated:true}?1:0)))));
            }
            using var events=s.Command("""
                SELECT report FROM UpdateAttempts WHERE feed=$p0 AND result IN ('Failed','Unavailable','Canceled','Unchanged','Review')
                    AND ($p1 IS NULL OR julianday(started)>=julianday($p1)) AND ($p2 IS NULL OR julianday(started)<=julianday($p2))
                ORDER BY started DESC,id LIMIT 33
                """,feed.ToString(),from,through);
            using var reports=events.ExecuteReader();
            int count=0;
            while(reports.Read())
            {
                token.ThrowIfCancellationRequested();
                if(++count>32) {limited.Add(feed);break;}
                var item=Decode<UpdateAttempt>(reports.GetString(0));
                attempts.Add(new(feed,item.Ended??item.Started,item.State,item.Operation));
            }
        }
        return new HistoryTimelinePlan(result.ToArray(),attempts.OrderBy(a=>a.Time).ToArray(),limited.Distinct().ToArray());
    },false);

    public HistoryTimeline OpenHistoryTimeline(HistoryTimelineRequest request,IProgress<ComparisonStage>? progress=null,
        CancellationToken cancellation=default)=>HistoryTimeline.Run(this,request,progress,cancellation);
}

public sealed partial class IndexSearch
{
    public string? ReadHistoryRecordKey(SearchRecord record,Guid field,CancellationToken cancellation=default)
    {
        if(!Generations.Contains(record.Identity) || record.Ordinal<1) throw new KeyNotFoundException("DetailMissingRepeatSearch");
        return Read(null,cancellation,(s,ct)=>
        {
            string? value=null;
            ReadAnalyticalRows(s,"""
                WITH chosen AS MATERIALIZED (
                    SELECT r.ordinal,r.occurrence,r.bodyG,r.bodyOrdinal,d.revision
                    FROM FeedGenerations d JOIN GenerationPins pin ON pin.g=d.g AND pin.session=$p0
                    JOIN Records r ON r.g=d.g WHERE d.id=$p1 AND r.ordinal=$p2
                )
                """,FeedCatalog.Pack(new[]{field}),row=>
                {
                    var (parts,_)=ComparisonRules.Key(row,[field],false,false);
                    value=parts?[0].Value;
                },ct,session,record.Identity.GenerationId.ToString(),record.Ordinal);
            return value;
        });
    }

    internal (int Rows,bool Certified,bool Limited) ReadHistoryTarget(HistoryGeneration generation,string path,string fields,HistoryIdentity identity,
        string[] product,Action<ComparisonInput> accept,CancellationToken token)=>Read(TimeSpan.FromSeconds(8),token,(s,ct)=>
    {
        bool certified=generation.Index.Algorithm>=2 && generation.Index.Definition.KeyFields?.SequenceEqual(identity.Fields)==true &&
            s.One("SELECT 1 FROM Records INDEXED BY MembersByKey WHERE g=$p0 AND recordKey IS NULL LIMIT 1",generation.Index.Sequence)==null;
        const int hits=64;
        int rows;
        if(certified)
        {
            string? key=FeedIndex.FingerprintRecordKey(product.Select(p=>new[]{p}).ToArray());
            rows=ReadAnalyticalRows(s,"""
                WITH chosen AS MATERIALIZED (
                    SELECT r.ordinal,r.occurrence,r.bodyG,r.bodyOrdinal,(SELECT revision FROM FeedGenerations WHERE g=$p0) AS revision
                    FROM Records r INDEXED BY MembersByKey JOIN StructurePaths p ON p.g=r.g AND p.path=r.path
                    WHERE r.g=$p0 AND r.recordKey=$p1 AND p.canonical=$p2 LIMIT $p3
                )
                """,fields,accept,ct,generation.Index.Sequence,key,path,hits+1);
        }
        else
        {
            rows=ReadAnalyticalRows(s,"""
                WITH candidate AS MATERIALIZED (
                    SELECT r.ordinal
                    FROM GenerationOrigins o
                    CROSS JOIN IndexedValues v INDEXED BY ValueField ON v.g=o.origin AND v.field=$p1 AND v.text=$p2
                    CROSS JOIN Records r INDEXED BY MembersByBody ON r.bodyG=v.g AND r.bodyOrdinal=v.ordinal AND r.g=o.g
                    JOIN StructurePaths p ON p.g=r.g AND p.path=r.path
                    WHERE o.g=$p0 AND v.interpreted=0 AND p.canonical=$p3 LIMIT $p4
                ), chosen AS MATERIALIZED (
                    SELECT r.ordinal,r.occurrence,r.bodyG,r.bodyOrdinal,(SELECT revision FROM FeedGenerations WHERE g=$p0) AS revision FROM Records r
                    WHERE r.g=$p0 AND r.ordinal IN (SELECT ordinal FROM candidate)
                )
                """,fields,accept,ct,generation.Index.Sequence,identity.Fields[0].ToString(),product[0],path,hits+1);
        }
        return (rows,certified,rows>hits);
    });
}
