using System.Text.Json;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

internal static class AnalyticalFields
{
    internal static QualityFieldCoverage Coverage(SearchOrigin? origin,SemanticField field,IReadOnlyDictionary<Guid,SemanticField> schema)
    {
        var plan=origin?.Revision?.Plan;
        if(plan==null || origin!.Definition.Mode==IndexMode.Structural) return QualityFieldCoverage.Unmapped;
        var binding=plan.Fields.FirstOrDefault(f=>f.FieldId==field.Id);
        if(binding!=null)
        {
            if(!field.Accepts(binding)) return QualityFieldCoverage.DifferentMeaning;
            return origin.Definition.Fields?.Contains(field.Id)==false?QualityFieldCoverage.Unindexed:QualityFieldCoverage.Indexed;
        }
        bool related=Ancestors(field).Any(id=>plan.Fields.Any(f=>f.FieldId==id)) || plan.Fields.Any(f=>
            schema.TryGetValue(f.FieldId,out var definition) && Ancestors(definition).Contains(field.Id));
        return related?QualityFieldCoverage.DifferentMeaning:QualityFieldCoverage.Unmapped;

        IEnumerable<Guid> Ancestors(SemanticField current)
        {
            var visited=new HashSet<Guid>{current.Id};
            while(current.Previous is Guid id && visited.Add(id) && schema.TryGetValue(id,out var prior))
            {
                yield return id;
                current=prior;
            }
        }
    }

    internal static ComparisonFieldCoverage ForComparison(QualityFieldCoverage coverage)=>coverage switch
    {
        QualityFieldCoverage.Indexed=>ComparisonFieldCoverage.Indexed,
        QualityFieldCoverage.DifferentMeaning=>ComparisonFieldCoverage.Incompatible,_=>ComparisonFieldCoverage.Missing
    };
}

public sealed partial class FeedCatalog
{
    internal IndexSearch PinComparison(FeedScope scope, TimeSpan lease, CancellationToken token) =>
        OpenSession(scope,null,false,lease,navigation:true,ComparisonSession.FeedLimit,token);
}

public sealed partial class IndexSearch
{
    internal void CheckComparisonLease(CancellationToken token)=>Read(null,token,(_,_)=>true);

    internal (Guid Feed,string Name,SearchOrigin? Origin,bool Older,bool Candidate,bool Review)[] ComparisonOrigins(CancellationToken token) =>
        Read(null,token,(s,ct)=>
        {
            using var command=s.Command("""
                SELECT f.id,f.name,d.id,d.acquisition,d.hash,d.revision,d.definition,r.definition,a.acquired,
                    f.snapshot IS NOT NULL AND f.snapshot<>d.hash,
                    EXISTS(SELECT 1 FROM FeedGenerations x WHERE x.feed=f.id AND x.state='Ready' AND (d.g IS NULL OR x.g>d.g)),
                    (SELECT result FROM UpdateAttempts WHERE feed=f.id ORDER BY started DESC,id DESC LIMIT 1)='Review'
                FROM json_each($p0) ids JOIN Feeds f ON f.id=ids.value
                LEFT JOIN FeedGenerations d ON d.feed=f.id AND d.g IN (SELECT g FROM GenerationPins WHERE session=$p1)
                LEFT JOIN MappingRevisions r ON r.id=d.revision LEFT JOIN FeedAcquisitions a ON a.id=d.acquisition
                ORDER BY f.name COLLATE NOCASE,f.id
                """,FeedCatalog.Pack(Coverage.Select(x=>x.Feed)),session);
            using var rows=command.ExecuteReader();
            var result=new List<(Guid,string,SearchOrigin?,bool,bool,bool)>();
            while(rows.Read())
            {
                ct.ThrowIfCancellationRequested();
                Guid feed=rows.GetGuid(0);
                SearchOrigin? origin=null;
                if(!rows.IsDBNull(2))
                {
                    var identity=new GenerationIdentity(feed,rows.GetGuid(2),rows.IsDBNull(3)?null:rows.GetGuid(3),rows.GetString(4),
                        rows.IsDBNull(5)?null:rows.GetGuid(5));
                    origin=new(identity,JsonSerializer.Deserialize<IndexDefinition>(rows.GetString(6))!,
                        rows.IsDBNull(7)?null:JsonSerializer.Deserialize<MappingRevision>(rows.GetString(7)),
                        rows.IsDBNull(8)?null:rows.GetDateTimeOffset(8));
                }
                result.Add((feed,rows.GetString(1),origin,!rows.IsDBNull(9) && rows.GetBoolean(9),rows.GetBoolean(10),
                    !rows.IsDBNull(11) && rows.GetBoolean(11)));
            }
            return result.ToArray();
        });

    internal int ReadComparison(GenerationIdentity identity,string path,string fields,long after,int limit,
        Action<ComparisonInput> accept,CancellationToken token) => Read(null,token,(s,ct)=>ReadAnalyticalRows(s,"""
            WITH chosen AS MATERIALIZED (
                SELECT r.ordinal,r.occurrence,r.bodyG,r.bodyOrdinal,d.revision
                FROM FeedGenerations d JOIN StructurePaths p ON p.g=d.g AND p.canonical=$p1
                JOIN Records r ON r.g=d.g AND r.path=p.path
                WHERE d.id=$p0 AND r.ordinal>$p2 ORDER BY r.ordinal LIMIT $p3
            )
            """,fields,accept,ct,identity.GenerationId.ToString(),path,after,limit));

    private static int ReadAnalyticalRows(Session s,string chosen,string fields,Action<ComparisonInput> accept,
        CancellationToken ct,params object?[] parameters)
    {
        var omissions=ReadOmissions(s,chosen,fields,ct,parameters);
        using var cmd=s.Command(chosen+"\n"+$"""
            SELECT r.ordinal,r.occurrence,v.field,v.interpreted,
                CASE WHEN length(CAST(v.text AS BLOB))<=4096 THEN v.text ELSE substr(v.text,1,256) END,
                length(CAST(v.text AS BLOB))>4096,
                CASE WHEN length(CAST(v.unit AS BLOB))<=8192 THEN v.unit END,v.unit IS NOT NULL,
                CASE WHEN length(CAST(b.parameters AS BLOB))<={IndexedProductParameters.AnalyticalBytes} THEN b.parameters END,
                CASE WHEN b.parameters IS NOT NULL THEN json_extract(b.parameters,'$.Field') END
            FROM chosen r LEFT JOIN IndexedValues v INDEXED BY ValueRecord ON v.g=r.bodyG AND v.ordinal=r.bodyOrdinal
                AND v.parameter=0 AND v.field IN (SELECT value FROM json_each($p{parameters.Length}))
            LEFT JOIN IndexBodies b ON b.g=r.bodyG AND b.ordinal=r.bodyOrdinal AND b.parameters IS NOT NULL
                AND json_extract(b.parameters,'$.Field') IN (SELECT value FROM json_each($p{parameters.Length}))
            ORDER BY r.ordinal,v.id
            """,[..parameters,fields]);
        using var rows=cmd.ExecuteReader();
        ComparisonInput? current=null;
        int count=0, bytes=0;
        while(rows.Read())
        {
            ct.ThrowIfCancellationRequested();
            long ordinal=rows.GetInt64(0);
            if(current?.Ordinal!=ordinal)
            {
                if(current!=null) accept(current);
                current=new(ordinal,rows.GetInt64(1),[]);
                count++;
                bytes=0;
                if(!rows.IsDBNull(9))
                {
                    var parameterValues=new ComparisonValues();
                    if(rows.IsDBNull(8)) parameterValues.ParametersLimited=true;
                    else
                    {
                        var collection=IndexedProductParameters.Read(rows.GetString(8));
                        parameterValues.Parameters=collection.Values;
                    }
                    current.Values.Add(rows.GetGuid(9),parameterValues);
                }
                if(omissions.TryGetValue(ordinal,out var evidence))
                {
                    foreach(var omission in evidence)
                    {
                        if(!current.Values.TryGetValue(omission.Owner,out var entry)) current.Values.Add(omission.Owner,entry=new());
                        if(omission.Field==omission.Owner) entry.Omissions=omission.Evidence;
                        else if(entry.Parameters is { } parts)
                        {
                            int index=Array.FindIndex(parts,p=>p.Id==omission.Field);
                            if(index>=0) parts[index]=parts[index] with {Omissions=omission.Evidence};
                        }
                    }
                }
            }
            if(rows.IsDBNull(2)) continue;
            Guid field=rows.GetGuid(2);
            if(!current.Values.TryGetValue(field,out var values)) current.Values.Add(field,values=new());
            bool interpreted=rows.GetBoolean(3);
            var target=interpreted?values.Interpreted:values.Original;
            string? value=rows.IsDBNull(4)?null:rows.GetString(4);
            string? unit=interpreted && !rows.IsDBNull(6)?rows.GetString(6):null;
            if(value==null || target.Count>=32 || bytes+value.Length+(unit?.Length??0)>16_384)
            {
                Mark(QualityValueCoverage.Omitted);
                continue;
            }
            bytes+=value.Length+(unit?.Length??0);
            target.Add(value);
            if(rows.GetBoolean(5)) Mark(QualityValueCoverage.Truncated);
            if(interpreted)
            {
                var proof=unit==null?null:JsonSerializer.Deserialize<SearchUnitLink>(unit)?.Conversion;
                if(rows.GetBoolean(7) && proof==null) values.UnitEvidenceUnavailable=true;
                values.Units.Add(proof);
            }

            void Mark(QualityValueCoverage coverage)
            {
                if(interpreted) {values.InterpretedLimited=true;values.InterpretedCoverage|=coverage;}
                else {values.OriginalLimited=true;values.OriginalCoverage|=coverage;}
            }
        }
        if(current!=null) accept(current);
        return count;
    }
}
