using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

internal sealed record EnrichmentBudget(int Candidates=100_000,int BatchCandidates=2048,int FallbackRecords=5000,
    int PayloadBytes=48<<20,TimeSpan? Duration=null);

internal sealed record EnrichmentMatch(string Key,long Ordinal,bool Ambiguous);
internal sealed record EnrichmentTargetBatch(EnrichmentMatch[] Matches,bool Limited);

public sealed partial class IndexSearch
{
    internal bool EnrichmentIdentityHasOmissions(GenerationIdentity identity,string fields,CancellationToken token) => Read(null,token,(s,_)=>
        s.One("""
            SELECT 1 FROM FeedGenerations d JOIN GenerationValueOverflow summary ON summary.g=d.g
            WHERE d.id=$p0 AND EXISTS (SELECT 1 FROM json_each(summary.details) item
                WHERE json_extract(item.value,'$.FieldId') IN (SELECT value FROM json_each($p1)))
              AND EXISTS(SELECT 1 FROM GenerationOrigins origin CROSS JOIN IndexOmittedValues o
                CROSS JOIN Records r INDEXED BY MembersByBody ON r.bodyG=o.g AND r.bodyOrdinal=o.ordinal AND r.g=d.g
                WHERE origin.g=d.g AND o.g=origin.origin AND o.stage IN (0,1)
                  AND o.field IN (SELECT value FROM json_each($p1)))
            """,identity.GenerationId.ToString(),fields)!=null);

    // Anchor on original-value postings and verify the remaining components on the
    // same body. The owning generation supplies the ordinal even for reused bodies.
    internal EnrichmentTargetBatch ReadEnrichmentTargets(GenerationIdentity identity,string path,Guid[] fields,
        string[] keys,int limit,CancellationToken token)=>Read<EnrichmentTargetBatch>(null,token,(s,ct)=>
    {
        using var cmd=s.Command("""
            SELECT k.value,r.ordinal,EXISTS (
                SELECT 1 FROM json_each($p2) f
                CROSS JOIN IndexedValues x INDEXED BY ValueRecord ON x.g=r.bodyG AND x.ordinal=r.bodyOrdinal AND x.field=f.value
                WHERE x.ordinal=r.bodyOrdinal AND x.interpreted=0 AND x.text<>json_extract(k.value,'$['||f.key||']')
            ) OR EXISTS (
                SELECT 1 FROM IndexOmittedValues omitted
                WHERE omitted.g=r.bodyG AND omitted.ordinal=r.bodyOrdinal AND omitted.stage IN (0,1)
                    AND omitted.field IN (SELECT value FROM json_each($p2))
            )
            FROM json_each($p3) k
            CROSS JOIN FeedGenerations d
            CROSS JOIN StructurePaths p ON p.g=d.g AND p.canonical=$p1
            CROSS JOIN GenerationOrigins o ON o.g=d.g
            CROSS JOIN IndexedValues v INDEXED BY ValueField ON v.g=o.origin AND v.field=$p4 AND v.text=json_extract(k.value,'$[0]')
            CROSS JOIN Records r INDEXED BY MembersByBody ON r.bodyG=v.g AND r.bodyOrdinal=v.ordinal AND r.g=d.g AND r.path=p.path
            WHERE d.id=$p0 AND v.interpreted=0
                AND NOT EXISTS (
                    SELECT 1 FROM IndexedValues repeated INDEXED BY ValueRecord
                    WHERE repeated.g=v.g AND repeated.ordinal=v.ordinal AND repeated.id<v.id
                        AND repeated.field=v.field AND repeated.interpreted=0 AND repeated.text=v.text
                )
                AND NOT EXISTS (
                    SELECT 1 FROM json_each($p2) f WHERE f.key>0 AND NOT EXISTS (
                        SELECT 1 FROM IndexedValues x INDEXED BY ValueRecord
                        WHERE x.g=r.bodyG AND x.field=f.value AND x.text=json_extract(k.value,'$['||f.key||']')
                            AND x.ordinal=r.bodyOrdinal AND x.interpreted=0
                    )
                )
            LIMIT $p5
            """,identity.GenerationId.ToString(),path,FeedCatalog.Pack(fields),FeedCatalog.Pack(keys),fields[0].ToString(),limit+1);
        using var reader=cmd.ExecuteReader();
        var matches=new List<EnrichmentMatch>();
        var seen=new HashSet<(string,long)>();
        int postings=0;
        while(reader.Read())
        {
            ct.ThrowIfCancellationRequested();
            if(++postings>limit) return new(matches.ToArray(),true);
            string key=reader.GetString(0);
            long ordinal=reader.GetInt64(1);
            if(seen.Add((key,ordinal))) matches.Add(new(key,ordinal,reader.GetBoolean(2)));
        }
        return new(matches.ToArray(),false);
    });

    internal void ReadEnrichmentPayloads(GenerationIdentity identity,long[] ordinals,string fields,
        Action<ComparisonInput> accept,CancellationToken token)=>Read(null,token,(s,ct)=>ReadAnalyticalRows(s,"""
        WITH chosen AS MATERIALIZED (
            SELECT r.ordinal,r.occurrence,r.bodyG,r.bodyOrdinal,d.revision
            FROM json_each($p1) ids CROSS JOIN FeedGenerations d
            CROSS JOIN Records r ON r.g=d.g AND r.ordinal=ids.value WHERE d.id=$p0
        )
        """,fields,accept,ct,identity.GenerationId.ToString(),FeedCatalog.Pack(ordinals)));

    internal int ReadEnrichmentIdentityPage(GenerationIdentity identity,string path,string fields,long after,int size,
        Action<ComparisonInput> accept,CancellationToken token)=>Read(null,token,(s,ct)=>ReadAnalyticalRows(s,"""
        WITH chosen AS MATERIALIZED (
            SELECT r.ordinal,r.occurrence,r.bodyG,r.bodyOrdinal,d.revision
            FROM FeedGenerations d JOIN StructurePaths p ON p.g=d.g AND p.canonical=$p1
            JOIN Records r ON r.g=d.g AND r.path=p.path
            WHERE d.id=$p0 AND r.ordinal>$p2 ORDER BY r.ordinal LIMIT $p3
        )
        """,fields,accept,ct,identity.GenerationId.ToString(),path,after,size));
}

internal sealed class EnrichmentLookup(AnalyticalPins pins,AnalyticalStore temporary,
    ComparisonRequest request,IReadOnlyDictionary<Guid,SemanticField> schema,EnrichmentBudget budget)
{
    private Session Store=>temporary.Session;
    private readonly string identityFields=FeedCatalog.Pack(request.Identity);
    private readonly Guid[] projected=request.Fields.Concat(new[]{request.Price?.Currency,request.Price?.TaxBasis,request.Price?.QuantityBasis}
        .OfType<Guid>()).Distinct().ToArray();
    private ComparisonSource[] sources=[];
    private Dictionary<string,int> keyIds=new(StringComparer.Ordinal);
    public IReadOnlyList<ComparisonSource> Sources=>Array.AsReadOnly(sources);
    public long CandidatesRead {get;private set;}
    public long FallbackRecordsRead {get;private set;}
    public string? Limit {get;private set;}
    private long bytes;

    internal void Read(string[] keys,CancellationToken cancellation)
    {
        keyIds=keys.Select((key,index)=>(key,index)).ToDictionary(pair=>pair.key,pair=>pair.index,StringComparer.Ordinal);
        Store.Exec("""
            CREATE TABLE candidates(id INTEGER PRIMARY KEY,k TEXT NOT NULL,source INTEGER NOT NULL,
                ordinal INTEGER NOT NULL,occurrence INTEGER NOT NULL,ambiguous INTEGER NOT NULL,data TEXT NOT NULL);
            CREATE INDEX enrichment_candidates ON candidates(k,id);
            CREATE TABLE identity_proof(keyId INTEGER NOT NULL,source INTEGER NOT NULL,PRIMARY KEY(keyId,source)) WITHOUT ROWID;
            """);
        using var active=CancellationTokenSource.CreateLinkedTokenSource(cancellation,pins.Expiration);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(active.Token);
        deadline.CancelAfter(budget.Duration??TimeSpan.FromMinutes(2));
        var ct=deadline.Token;
        sources=pins.Search.ComparisonOrigins(active.Token).Select(entry=>
        {
            var fields=projected.Concat(request.Identity).Distinct().ToDictionary(id=>id,
                id=>AnalyticalFields.ForComparison(AnalyticalFields.Coverage(entry.Origin,schema[id],schema)));
            var coverage=entry.Origin==null?ComparisonCoverage.NoIndex:
                entry.Origin.Definition.Mode==IndexMode.Structural?ComparisonCoverage.StructureOnly:
                request.Identity.Any(id=>fields[id]==ComparisonFieldCoverage.Incompatible)?ComparisonCoverage.IncompatibleIdentity:
                entry.Origin.Definition.RecordPath==null || request.Identity.Any(id=>fields[id]!=ComparisonFieldCoverage.Indexed)?
                    ComparisonCoverage.MissingIdentity:
                projected.Any(id=>fields[id]!=ComparisonFieldCoverage.Indexed)?ComparisonCoverage.Partial:ComparisonCoverage.Complete;
            return new ComparisonSource(entry.Feed,entry.Name,entry.Origin,coverage,fields,entry.Older,entry.Candidate,entry.Review);
        }).ToArray();
        string projection=FeedCatalog.Pack(projected);
        for(int at=0;at<sources.Length;at++)
        {
            var source=sources[at];
            if(!source.Searched || keys.Length==0) continue;
            long before=CandidatesRead;
            bool exhaustive=false;
            temporary.Interrupt(ct);
            try
            {
                var origin=source.Origin!;
                var path=origin.Definition.RecordPath!;
                exhaustive=request.TrimIdentity || request.IgnoreCase?Fallback(at,origin.Identity,path,keys,projection,ct):
                    Exact(at,origin.Identity,path,keys,projection,ct);
            }
            catch(Exception error) when(ComparisonSession.Limit(error,ct,active.Token) is string limit)
            {Limit??=limit;}
            finally {temporary.ClearInterrupt();}
            cancellation.ThrowIfCancellationRequested();
            if(pins.Expired) throw new InvalidOperationException("SearchExpiredRepeatSearch");
            sources[at]=source with {Records=CandidatesRead-before,Usable=CandidatesRead-before,Exhausted=exhaustive};
        }
    }

    private bool Exact(int at,GenerationIdentity identity,string path,string[] keys,string projection,CancellationToken ct)
    {
        bool omitted=pins.Search.EnrichmentIdentityHasOmissions(identity,identityFields,ct);
        bool exhaustive=!omitted;
        if(omitted) Limit??="OmittedIdentityEvidence";
        foreach(var batch in keys.Chunk(64))
        {
            ct.ThrowIfCancellationRequested();
            int remaining=Remaining();
            if(remaining==0) {Limit??="Candidates";return false;}
            var result=pins.Search.ReadEnrichmentTargets(identity,path,request.Identity,batch,remaining,ct);
            bool written=Capture(at,identity,result.Matches,projection,ct);
            if(result.Limited) Limit??="Candidates";
            if(!written) return false;
            if(result.Limited) {exhaustive=false;continue;}
            if(!omitted) Certify(at,batch,ct);
        }
        return exhaustive;
    }

    private bool Fallback(int at,GenerationIdentity identity,string path,string[] keys,string projection,CancellationToken ct)
    {
        var wanted=keys.Select(k=>(Key:k,Parts:Decode<string[]>(k))).ToLookup(k=>k.Parts[0],StringComparer.Ordinal);
        var uncertain=false;
        long after=0;
        int scanned=0;
        while(scanned<budget.FallbackRecords)
        {
            var matches=new List<EnrichmentMatch>();
            int take=Math.Min(128,budget.FallbackRecords-scanned);
            int found=pins.Search.ReadEnrichmentIdentityPage(identity,path,identityFields,after,take,row=>
            {
                after=row.Ordinal;
                var values=request.Identity.Select(id=>row.Values.GetValueOrDefault(id)).ToArray();
                bool limited=values.Any(v=>v is { } data && (data.OriginalLimited || data.HasOmissions(true)));
                if(limited) uncertain=true;
                var variants=values.Select(v=>v?.Original.Select(Normalize).Distinct(StringComparer.Ordinal).ToArray()??[]).ToArray();
                foreach(var key in variants[0].SelectMany(first=>wanted[first]))
                    if(key.Parts.Select((part,i)=>variants[i].Contains(part,StringComparer.Ordinal)).All(x=>x))
                    {
                        if(matches.Count<Remaining()+1)
                            matches.Add(new(key.Key,row.Ordinal,variants.Any(v=>v.Length>1) || limited));
                    }
            },ct);
            scanned+=found;
            FallbackRecordsRead+=found;
            int remaining=Remaining();
            if(!Capture(at,identity,matches.Take(remaining).ToArray(),projection,ct)) return false;
            if(matches.Count>remaining) {Limit??="Candidates";return false;}
            if(found<take)
            {
                if(!uncertain) Certify(at,keys,ct);
                else Limit??="FallbackIdentityEvidence";
                return !uncertain;
            }
        }
        Limit??="FallbackRecords";
        return false;
    }

    private string Normalize(string text)
    {
        if(request.TrimIdentity) text=text.Trim();
        return request.IgnoreCase?text.ToUpperInvariant():text;
    }

    private int Remaining()=>Math.Min(budget.BatchCandidates,Math.Max(0,budget.Candidates-(int)CandidatesRead));

    private bool Capture(int at,GenerationIdentity identity,EnrichmentMatch[] matches,string projection,CancellationToken ct)
    {
        bool complete=true;
        foreach(var records in matches.GroupBy(m=>m.Ordinal).Chunk(128))
        {
            var byOrdinal=records.ToDictionary(g=>g.Key);
            temporary.Chunk(ct,()=>
            {
                using var insert=Store.Command("INSERT INTO candidates(k,source,ordinal,occurrence,ambiguous,data) VALUES($p0,$p1,$p2,$p3,$p4,$p5)",
                    "",at,0,0,false,"");
                insert.Prepare();
                pins.Search.ReadEnrichmentPayloads(identity,byOrdinal.Keys.ToArray(),projection,row=>
                {
                    foreach(var match in byOrdinal[row.Ordinal])
                    {
                        CandidatesRead++;
                        if(!complete) continue;
                        string data=FeedCatalog.Pack(row.Values);
                        bytes+=System.Text.Encoding.UTF8.GetByteCount(data)+2L*match.Key.Length+128;
                        if(bytes>budget.PayloadBytes) {Limit??="CandidateStorage";complete=false;continue;}
                        insert.Parameters[0].Value=match.Key;
                        insert.Parameters[2].Value=row.Ordinal;
                        insert.Parameters[3].Value=row.Occurrence;
                        insert.Parameters[4].Value=match.Ambiguous;
                        insert.Parameters[5].Value=data;
                        insert.ExecuteNonQuery();
                    }
                },ct);
                return true;
            });
            if(!complete) break;
        }
        return complete;
    }

    private void Certify(int at,string[] keys,CancellationToken ct)=>temporary.Chunk(ct,()=>
    {
        Store.Exec("INSERT INTO identity_proof SELECT value,$p0 FROM json_each($p1)",at,FeedCatalog.Pack(keys.Select(k=>keyIds[k])));
        return true;
    });

    internal Dictionary<string,EnrichmentProjection> Project(string[] keys,CancellationToken ct)
    {
        var result=keys.ToDictionary(k=>k,_=>new EnrichmentProjection(sources.Length),StringComparer.Ordinal);
        string packed=FeedCatalog.Pack(keys);
        var proofKeys=keys.Where(keyIds.ContainsKey).ToDictionary(k=>keyIds[k],k=>k);
        using(var command=Store.Command("SELECT keyId,source FROM identity_proof WHERE keyId IN (SELECT value FROM json_each($p0))",
            FeedCatalog.Pack(proofKeys.Keys)))
        using(var reader=command.ExecuteReader())
            while(reader.Read()) result[proofKeys[reader.GetInt32(0)]].Certified[reader.GetInt32(1)]=true;
        using var cmd=Store.Command("""
            SELECT k,source,id,ordinal,occurrence,ambiguous,data FROM candidates
            WHERE k IN (SELECT value FROM json_each($p0)) ORDER BY k,id
            """,packed);
        using var rows=cmd.ExecuteReader();
        while(rows.Read())
        {
            ct.ThrowIfCancellationRequested();
            var group=result[rows.GetString(0)];
            int at=rows.GetInt32(1);
            if(rows.GetBoolean(5)) {group.Ambiguous[at]=true;continue;}
            if(++group.Counts[at]==1)
            {
                group.Payloads[at]=Payload(rows.GetString(6));
                group.MemberIds[at]=rows.GetInt64(2);
                group.Ordinals[at]=rows.GetInt64(3);
                group.Occurrences[at]=rows.GetInt64(4);
            }
            else group.Payloads[at]=null;
        }
        return result;
    }

    internal EnrichmentCandidate[] Candidates(string key,Guid field,bool raw,long after,int size,CancellationToken ct)
    {
        if(size is <1 or >64) throw new ArgumentOutOfRangeException(nameof(size));
        using var cmd=Store.Command("SELECT id,source,ordinal,occurrence,data FROM candidates WHERE k=$p0 AND id>$p1 ORDER BY id LIMIT $p2",key,after,size);
        using var rows=cmd.ExecuteReader();
        var found=new List<EnrichmentCandidate>();
        while(rows.Read())
        {
            ct.ThrowIfCancellationRequested();
            int at=rows.GetInt32(1);
            var payload=Payload(rows.GetString(4));
            var source=sources[at] with {Exhausted=true};
            var cell=ComparisonRules.Compare(schema[field],request with {Raw=raw},[source],[1],[payload]).Cells[0];
            found.Add(Candidate(field,raw,at,rows.GetInt64(0),rows.GetInt64(2),rows.GetInt64(3),payload,cell));
        }
        return found.ToArray();
    }

    internal EnrichmentCandidate Candidate(Guid field,bool raw,int at,long id,long ordinal,long occurrence,ComparisonPayload payload,ComparisonCell cell)
    {
        var data=payload.Values.GetValueOrDefault(field);
        bool conditional=false;
        var price=schema[field].Category=="price"?ComparisonRules.PriceProof(request.Price??new(),payload.Values,sources[at].Fields,ref conditional):null;
        var origin=sources[at].Origin!;
        var omissions=(data?.Omissions??[]).Concat(data?.Parameters?.SelectMany(p=>p.Omissions??[])??[]).ToArray();
        return new(id,new(origin.Identity,ordinal),origin.Definition.RecordPath!,occurrence,cell,
            data?.Parameters is { } parameters?ParameterText.Values(parameters,true):data?.Original.ToArray()??[],
            data?.Parameters is { } interpreted?ParameterText.Values(interpreted,false):data?.Interpreted.ToArray()??[],
            ((raw?data?.OriginalCoverage:data?.InterpretedCoverage)??QualityValueCoverage.Missing) |
                (cell.Omissions is {Length:>0}?QualityValueCoverage.IndexOmission:QualityValueCoverage.Complete),data?.Units.ToArray()??[],price)
            {Omissions=omissions.Length==0?null:omissions};
    }

    private static ComparisonPayload Payload(string data)=>new([],Decode<Dictionary<Guid,ComparisonValues>>(data));
    private static T Decode<T>(string data)=>System.Text.Json.JsonSerializer.Deserialize<T>(data)??throw new InvalidDataException("EnrichmentData");
}
