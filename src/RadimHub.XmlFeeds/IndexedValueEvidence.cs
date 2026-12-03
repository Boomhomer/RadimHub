using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public enum IndexedValueState { Missing, Empty, Present, Omitted, Incomplete }

public static class IndexedValueEvidence
{
    public static IndexedOmission[] Select(IEnumerable<IndexedOmission>? omissions,bool raw) =>
        omissions?.Where(o=>o.AppliesTo(raw)).ToArray()??[];

    public static IndexedValueState State(IReadOnlyCollection<string> values,IReadOnlyCollection<IndexedOmission>? omissions) =>
        omissions is {Count:>0} ? (values.Count==0?IndexedValueState.Omitted:IndexedValueState.Incomplete) :
        values.Count==0?IndexedValueState.Missing:values.All(string.IsNullOrEmpty)?IndexedValueState.Empty:IndexedValueState.Present;

    public static string? Diagnostic(IEnumerable<IndexedOmission>? omissions) => omissions is null ? null :
        string.Join("; ",omissions.Select(o=>FormattableString.Invariant(
            $"ValueOmitted:Stage={o.Stage},Count={o.Count},Length={o.Maximum},Limit={o.Limit},Unit=UTF-16")));
}

public sealed record SearchFieldOmission(SearchRecord Record,Guid Field,Guid Owner,IndexedOmission[] Evidence)
{
    internal string? ParameterPath { get; init; }
}

public sealed partial class IndexSearch
{
    private sealed record FieldOmissions(Guid Field,Guid Owner,IndexedOmission[] Evidence);

    // Both projections operate on the same bounded batch of pinned record bodies. Aggregate before
    // loading mapping metadata so even a multi-valued field costs at most one row per stage.
    private static Dictionary<long,FieldOmissions[]> ReadOmissions(Session s,string chosen,string? fields,CancellationToken ct,
        params object?[] parameters)
    {
        using var cmd=s.Command(chosen+"\n"+$"""
            , omitted AS MATERIALIZED (
                SELECT r.ordinal,r.revision,o.field,o.stage,count(*) AS total,max(o.length) AS maximum
                FROM chosen r CROSS JOIN IndexOmittedValues o
                WHERE o.g=r.bodyG AND o.ordinal=r.bodyOrdinal
                GROUP BY r.ordinal,r.revision,o.field,o.stage
            ), bindings AS MATERIALIZED (
                SELECT revision,outerId AS owner,outerId AS field,json_extract(definition,'$.ValueLimit') AS fieldLimit
                FROM (
                    SELECT r.id AS revision,json_extract(f.value,'$.FieldId') AS outerId,f.value AS definition
                    FROM (SELECT DISTINCT revision FROM omitted) ids JOIN MappingRevisions r ON r.id=ids.revision
                    CROSS JOIN json_each(r.definition,'$.Plan.Fields') f
                )
                UNION ALL
                SELECT r.id,json_extract(f.value,'$.FieldId'),json_extract(p.value,'$.Binding.FieldId'),json_extract(p.value,'$.Binding.ValueLimit')
                FROM (SELECT DISTINCT revision FROM omitted) ids JOIN MappingRevisions r ON r.id=ids.revision
                CROSS JOIN json_each(r.definition,'$.Plan.Fields') f CROSS JOIN json_each(f.value,'$.Parameters') p
            )
            SELECT o.ordinal,o.field,b.owner,o.stage,o.total,o.maximum,b.fieldLimit FROM omitted o
            JOIN bindings b ON b.revision=o.revision AND b.field=o.field
            WHERE $p{parameters.Length} IS NULL OR b.owner IN (SELECT value FROM json_each($p{parameters.Length}))
            ORDER BY o.ordinal,o.field,o.stage
            """,[..parameters,fields]);
        using var rows=cmd.ExecuteReader();
        var records=new Dictionary<long,Dictionary<(Guid Field,Guid Owner),List<IndexedOmission>>>();
        while(rows.Read())
        {
            ct.ThrowIfCancellationRequested();
            long ordinal=rows.GetInt64(0);
            var field=(rows.GetGuid(1),rows.GetGuid(2));
            if(!records.TryGetValue(ordinal,out var entry)) records.Add(ordinal,entry=[]);
            if(!entry.TryGetValue(field,out var evidence)) entry.Add(field,evidence=[]);
            evidence.Add(new((OverflowStage)rows.GetInt32(3),rows.GetInt32(4),rows.GetInt64(5),rows.GetInt32(6)));
        }
        return records.ToDictionary(e=>e.Key,e=>e.Value.Select(f=>new FieldOmissions(f.Key.Field,f.Key.Owner,f.Value.ToArray())).ToArray());
    }
}
