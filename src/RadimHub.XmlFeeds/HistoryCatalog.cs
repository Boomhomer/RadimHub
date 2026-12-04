namespace RadimHub.XmlFeeds;

public sealed partial class FeedCatalog
{
    private const string HistoryGenerationSelect="""
        SELECT d.g,d.id,d.acquisition,d.hash,d.revision,d.definition,d.budgets,d.algorithm,d.state,d.created,d.completed,d.activated,
            d.records,d.paths,d.vals,d.diagnostic,a.acquired,a.sequence,b.state='Available',
            EXISTS(SELECT 1 FROM UpdateAttempts u WHERE u.feed=d.feed AND u.result='Review' AND json_extract(u.report,'$.Candidate')=d.id)
        FROM FeedGenerations d LEFT JOIN FeedAcquisitions a ON a.id=d.acquisition
        LEFT JOIN SnapshotFiles b ON b.hash=d.hash
        """;

    public HistoryInventory ReadHistoryInventory(Guid feed,long before=long.MaxValue,int limit=64,CancellationToken cancellation=default)
    {
        if(limit is <1 or >128) throw new ArgumentOutOfRangeException(nameof(limit));
        return Use(s=>
        {
            cancellation.ThrowIfCancellationRequested();
            var available=HistoryGenerations(s,feed,before,limit+1,cancellation);
            using var acquisitions=s.Command("""
                SELECT a.id,a.hash,a.acquired,n.bytes,b.state,a.sequence
                FROM FeedAcquisitions a JOIN Snapshots n ON n.hash=a.hash LEFT JOIN SnapshotFiles b ON b.hash=a.hash
                WHERE a.feed=$p0 ORDER BY a.sequence DESC LIMIT $p1
                """,feed.ToString(),limit);
            var receipts=new List<FeedAcquisitionEntry>();
            using(var reader=acquisitions.ExecuteReader())
                while(reader.Read())
                {
                    cancellation.ThrowIfCancellationRequested();
                    receipts.Add(new(reader.GetGuid(0),reader.GetString(1),reader.GetDateTimeOffset(2),reader.GetInt64(3),
                        String(reader[4])){Sequence=reader.GetInt64(5)});
                }
            var attempts=s.Strings("SELECT report FROM UpdateAttempts WHERE feed=$p0 AND ended IS NOT NULL ORDER BY started DESC,id LIMIT $p1",
                feed.ToString(),limit).Select(Decode<UpdateAttempt>).ToArray();
            long? next=available.Length>limit?available[limit-1].Index.Sequence:null;
            var page=available.Take(limit).ToArray();
            var pair=DefaultHistoryPair(s,feed,cancellation);
            string? reason=pair.After==null?"HistoryNoActive":
                pair.Before==null?(page.Any(g=>g.Kind==HistoryGenerationKind.Deleted && g.Index.Activated!=null)
                    ?"HistoryRetainedAway":"HistoryNoEarlier"):null;
            if(before==long.MaxValue)
                page=page.Concat(new[]{pair.Before,pair.After}.OfType<HistoryGeneration>()).DistinctBy(x=>x.Id).ToArray();
            return new HistoryInventory(page,receipts,attempts,next,reason);
        },false);
    }

    public (HistoryGeneration? Before,HistoryGeneration? After) DefaultHistoryPair(Guid feed,CancellationToken cancellation=default)=>
        Use(s=>DefaultHistoryPair(s,feed,cancellation),false);

    private static (HistoryGeneration? Before,HistoryGeneration? After) DefaultHistoryPair(Session s,Guid feed,CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        HistoryGeneration? current=null,previous=null;
        using(var command=s.Command(HistoryGenerationSelect+" WHERE d.feed=$p0 AND d.state='Active'",feed.ToString()))
        using(var row=command.ExecuteReader())
            if(row.Read()) current=ReadHistoricalGeneration(row,feed);
        if(current==null) return (null,null);
        using(var command=s.Command(HistoryGenerationSelect+" "+"""
             WHERE d.feed=$p0 AND d.state='Retired' AND d.activated IS NOT NULL
                 AND d.hash<>$p1 AND (d.acquisition IS NULL OR d.acquisition IS NOT $p2)
                 AND ($p3 IS NULL OR a.sequence<$p3 OR a.sequence IS NULL)
             ORDER BY a.sequence DESC,d.activated DESC,d.g DESC LIMIT 1
             """,feed.ToString(),current.Index.Identity.Hash,current.Index.Identity.AcquisitionId?.ToString(),current.AcquisitionSequence))
        using(var row=command.ExecuteReader())
            if(row.Read()) previous=ReadHistoricalGeneration(row,feed);
        return (previous,current);
    }

    private static HistoryGeneration[] HistoryGenerations(Session s,Guid feed,long before,int limit,CancellationToken token)
    {
        using var cmd=s.Command(HistoryGenerationSelect+" WHERE d.feed=$p0 AND d.g<$p1 ORDER BY d.g DESC LIMIT $p2",feed.ToString(),before,limit);
        using var rows=cmd.ExecuteReader();
        var found=new List<HistoryGeneration>();
        while(rows.Read()) {token.ThrowIfCancellationRequested();found.Add(ReadHistoricalGeneration(rows,feed));}
        return found.ToArray();
    }

    private static HistoryGeneration ReadHistoricalGeneration(Microsoft.Data.Sqlite.SqliteDataReader row,Guid feed)
    {
        var generation=ReadGeneration(row,feed);
        var kind=generation.State switch
        {
            "Active"=>HistoryGenerationKind.Active,"Retired" when generation.Activated!=null=>HistoryGenerationKind.Historical,
            "Ready" when row.GetBoolean(19)=>HistoryGenerationKind.Review,"Ready"=>HistoryGenerationKind.Candidate,
            "Deleted" or "Deleting"=>HistoryGenerationKind.Deleted,_=>HistoryGenerationKind.Unavailable
        };
        return new(generation,kind,row.IsDBNull(16)?null:row.GetDateTimeOffset(16),row.IsDBNull(17)?null:row.GetInt64(17),
            !row.IsDBNull(18) && row.GetBoolean(18));
    }

    internal (IndexSearch Pins,HistoryGeneration[] Generations) PinHistory(IReadOnlyList<(Guid Feed,Guid Generation)> selection,
        bool includeCandidates,TimeSpan lease,CancellationToken cancellation)
    {
        if(selection.Count is <1 or >32 || selection.Distinct().Count()!=selection.Count)
            throw new ArgumentException("HistoryScope");
        string session=Guid.NewGuid().ToString();
        long expires=DateTimeOffset.UtcNow.Add(lease).ToUnixTimeSeconds();
        return Use(s=>
        {
            cancellation.ThrowIfCancellationRequested();
            s.PinExec("DELETE FROM GenerationPins WHERE expires<=unixepoch()");
            var generations=new List<HistoryGeneration>(selection.Count);
            foreach(var item in selection)
            {
                cancellation.ThrowIfCancellationRequested();
                using var cmd=s.Command(HistoryGenerationSelect+" WHERE d.feed=$p0 AND d.id=$p1",item.Feed.ToString(),item.Generation.ToString());
                using var row=cmd.ExecuteReader();
                if(!row.Read()) throw new InvalidOperationException("HistoryGenerationUnavailable");
                var source=ReadHistoricalGeneration(row,item.Feed);
                row.Close();
                if(!source.Available || !source.Activated && !includeCandidates)
                    throw new InvalidOperationException("HistoryGenerationUnavailable");
                s.PinExec("INSERT INTO GenerationPins VALUES($p0,$p1,$p2)",session,source.Index.Sequence,expires);
                generations.Add(source);
            }
            var ids=generations.Select(g=>g.Index.Identity).ToArray();
            var coverage=ids.Select(i=>new SearchCoverage(i.FeedId,i,SearchCoverageKind.Complete)).ToArray();
            var pins=new IndexSearch(this,session,new(),false,ids.Length,expires,[],Array.AsReadOnly(ids),true,Array.AsReadOnly(coverage));
            return (pins,generations.ToArray());
        });
    }
}
