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
        return Read(null,cancellation,(s,_)=>s.One("""
            SELECT b.parameters
            FROM GenerationPins p JOIN FeedGenerations d ON d.g=p.g JOIN Records r ON r.g=d.g
            JOIN IndexBodies b ON b.g=r.bodyG AND b.ordinal=r.bodyOrdinal
            WHERE p.session=$p0 AND d.id=$p1 AND r.ordinal=$p2
            """,session,record.Identity.GenerationId.ToString(),record.Ordinal) is string json
                ? IndexedProductParameters.Read(json) : null);
    }
}
