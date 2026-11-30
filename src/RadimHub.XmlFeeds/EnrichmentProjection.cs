namespace RadimHub.XmlFeeds;

public sealed partial class ComparisonSession
{
    // One indexed query for a batch of input identities, not one query per product or field.
    internal Dictionary<string,EnrichmentProjection> Project(string[] keys,CancellationToken cancellation)=>Read(cancellation,()=>
    {
        if(keys.Length>64) throw new ArgumentOutOfRangeException(nameof(keys));
        var found=new Dictionary<string,EnrichmentProjection>(StringComparer.Ordinal);
        using var cmd=store.Command("SELECT k,feed,id,ordinal,occurrence,data FROM members WHERE k IN (SELECT value FROM json_each($p0)) ORDER BY k,id",
            FeedCatalog.Pack(keys));
        using var rows=cmd.ExecuteReader();
        while(rows.Read())
        {
            cancellation.ThrowIfCancellationRequested();
            string key=rows.GetString(0);int feed=rows.GetInt32(1);
            if(!found.TryGetValue(key,out var group))
                found.Add(key,group=new(new long[sources.Length],new ComparisonPayload?[sources.Length],new long[sources.Length],
                    new long[sources.Length],new long[sources.Length]));
            if(++group.Counts[feed]==1)
            {
                group.Payloads[feed]=Decode<ComparisonPayload>(rows.GetString(5));
                group.MemberIds[feed]=rows.GetInt64(2);group.Ordinals[feed]=rows.GetInt64(3);group.Occurrences[feed]=rows.GetInt64(4);
            }
            else group.Payloads[feed]=null;
        }
        return found;
    });

    internal EnrichmentCandidate[] Candidates(string key,Guid field,bool raw,long after,int size,CancellationToken cancellation)=>Read(cancellation,()=>
    {
        if(size is <1 or >64) throw new ArgumentOutOfRangeException(nameof(size));
        using var cmd=store.Command("SELECT id,feed,ordinal,occurrence,data FROM members WHERE k=$p0 AND id>$p1 ORDER BY id LIMIT $p2",key,after,size);
        using var rows=cmd.ExecuteReader();var found=new List<EnrichmentCandidate>();
        while(rows.Read())
        {
            cancellation.ThrowIfCancellationRequested();
            int at=rows.GetInt32(1);
            var payload=new ComparisonPayload?[sources.Length];var counts=new long[sources.Length];
            payload[at]=Decode<ComparisonPayload>(rows.GetString(4));counts[at]=1;
            var cell=ComparisonRules.Compare(fields[field],request with {Fields=[field],Raw=raw,Reference=null},sources,counts,payload).Cells[at];
            found.Add(Candidate(field,raw,at,rows.GetInt64(0),rows.GetInt64(2),rows.GetInt64(3),payload[at]!,cell));
        }
        return found.ToArray();
    });

    internal EnrichmentCandidate Candidate(Guid field,bool raw,int at,long id,long ordinal,long occurrence,ComparisonPayload payload,ComparisonCell cell)
    {
        var data=payload.Values.GetValueOrDefault(field);bool conditional=false;
        var price=fields[field].Category=="price"?ComparisonRules.PriceProof(request.Price??new(),payload.Values,sources[at].Fields,ref conditional):null;
        return new(id,new(sources[at].Origin!.Identity,ordinal),sources[at].Origin!.Definition.RecordPath!,occurrence,cell,
            data?.Original.ToArray()??[],data?.Interpreted.ToArray()??[],
            (raw?data?.OriginalCoverage:data?.InterpretedCoverage)??QualityValueCoverage.Missing,data?.Units.ToArray()??[],price);
    }
}
