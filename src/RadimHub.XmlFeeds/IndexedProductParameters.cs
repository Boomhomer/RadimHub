using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record IndexedProductParameters(Guid Field, ProductParameterValue[] Values)
{
    internal const int MaximumBytes=1<<20;
    internal const int AnalyticalBytes=65536;
    internal static IndexedProductParameters Read(string json) =>
        System.Text.Json.JsonSerializer.Deserialize<IndexedProductParameters>(json,Policy.Json) ??
        throw new InvalidDataException("IndexProtocol");
}

public sealed partial class IndexSearch
{
    public IndexedProductParameters? RecordParameters(SearchRecord record,CancellationToken cancellation=default)
    {
        if(!Generations.Contains(record.Identity) || record.Ordinal<1)
            throw new KeyNotFoundException("DetailMissingRepeatSearch");
        return Read<IndexedProductParameters?>(null,cancellation,(s,ct)=>
        {
            object?[] parameters=[session,record.Identity.GenerationId.ToString(),record.Ordinal];
            if(s.One("""
                SELECT b.parameters
                FROM GenerationPins p JOIN FeedGenerations d ON d.g=p.g JOIN Records r ON r.g=d.g
                JOIN IndexBodies b ON b.g=r.bodyG AND b.ordinal=r.bodyOrdinal
                WHERE p.session=$p0 AND d.id=$p1 AND r.ordinal=$p2
                """,parameters) is not string json) return null;
            var collection=IndexedProductParameters.Read(json);
            var evidence=ReadOmissions(s,"""
                WITH chosen AS MATERIALIZED (
                    SELECT r.ordinal,r.bodyG,r.bodyOrdinal,d.revision
                    FROM GenerationPins p JOIN FeedGenerations d ON d.g=p.g JOIN Records r ON r.g=d.g
                    WHERE p.session=$p0 AND d.id=$p1 AND r.ordinal=$p2
                )
                """,FeedCatalog.Pack(new[]{collection.Field}),ct,parameters).GetValueOrDefault(record.Ordinal);
            if(evidence==null) return collection;
            var byField=evidence.ToDictionary(o=>o.Field,o=>o.Evidence);
            return collection with {Values=collection.Values.Select(p=>p with {Omissions=byField.GetValueOrDefault(p.Id)}).ToArray()};
        });
    }
}
