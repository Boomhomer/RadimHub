using System.Text.Json.Serialization;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record ValueOverflowDiagnostic(Guid FieldId,string Field,string Selector,int Limit,OverflowPolicy Policy,
    long Count,long Records,long Maximum,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] OverflowFailure? First=null);

public sealed partial class FeedCatalog
{
    public const string ValuesOmitted = "MappedValuesOmitted";

    private static void MigrateIndexOverflow(Session s) => s.Exec("""
        CREATE TABLE IndexOmittedValues(g INTEGER NOT NULL,ordinal INTEGER NOT NULL,field TEXT NOT NULL,
          sourceOrdinal INTEGER NOT NULL,stage INTEGER NOT NULL,length INTEGER NOT NULL,
          PRIMARY KEY(g,ordinal,field,sourceOrdinal,stage),
          FOREIGN KEY(g,ordinal) REFERENCES IndexBodies(g,ordinal) ON DELETE CASCADE) WITHOUT ROWID;
        CREATE TABLE GenerationValueOverflow(g INTEGER PRIMARY KEY REFERENCES FeedGenerations ON DELETE CASCADE,
          details TEXT NOT NULL);
        PRAGMA user_version=14;
        """);

    internal static void RecordValueOverflow(Session s,long generation,ValueOverflowDiagnostic[]? diagnostic)
    {
        if (diagnostic is {Length:>0}) s.Exec("INSERT INTO GenerationValueOverflow VALUES($p0,$p1)",generation,Pack(diagnostic));
    }

    internal static bool VerifyValueOverflow(Session s,long generation,OverflowSummary[] expected,CancellationToken cancellation)
    {
        var counts=expected.ToDictionary(item=>item.FieldId);
        var stored=new Dictionary<Guid,(long Count,long Records,long Maximum,long LastRecord)>();
        using var select=s.Command("""
            SELECT o.field,o.length,r.ordinal FROM Records r CROSS JOIN IndexOmittedValues o
            WHERE r.g=$p0 AND o.g=r.bodyG AND o.ordinal=r.bodyOrdinal ORDER BY r.ordinal
            """,generation);
        using var rows=select.ExecuteReader();
        while (rows.Read())
        {
            cancellation.ThrowIfCancellationRequested();
            var field=rows.GetGuid(0);
            if (!counts.ContainsKey(field)) return false;
            var old=stored.GetValueOrDefault(field);
            long ordinal=rows.GetInt64(2);
            stored[field]=(old.Count+1,old.Records+(old.LastRecord==ordinal?0:1),Math.Max(old.Maximum,rows.GetInt64(1)),ordinal);
        }
        return expected.All(wanted=>stored.TryGetValue(wanted.FieldId,out var value) &&
            (wanted.Count,wanted.Records,wanted.Maximum)==(value.Count,value.Records,value.Maximum));
    }

    public IReadOnlyList<ValueOverflowDiagnostic> ReadValueOverflow(Guid generation) => Use(s=>
        DecodeValueOverflow(s.One("""
            SELECT o.details FROM GenerationValueOverflow o JOIN FeedGenerations g ON g.g=o.g WHERE g.id=$p0
            """,generation.ToString()))??[],false);

    private static ValueOverflowDiagnostic[]? DecodeValueOverflow(object? value) =>
        value is string json?Decode<ValueOverflowDiagnostic[]>(json):null;

    internal static ValueOverflowDiagnostic DescribeValueOverflow(MappingPlan plan,OverflowFailure failure)
    {
        var field=MappingRules.ValueBindings(plan).Single(f=>f.FieldId==failure.FieldId);
        return new(field.FieldId,field.Name,field.Selector,field.ValueLimit,OverflowPolicy.Stop,1,1,failure.Length,failure);
    }

    internal static ValueOverflowDiagnostic[]? DescribeValueOverflow(MappingPlan? plan,OverflowSummary[]? summary)
    {
        if (summary==null) return null;
        var fields=MappingRules.ValueBindings(plan!).ToDictionary(f=>f.FieldId);
        return summary.Select(item=>
        {
            var field=fields[item.FieldId];
            return new ValueOverflowDiagnostic(field.FieldId,field.Name,field.Selector,field.ValueLimit,OverflowPolicy.Omit,
                item.Count,item.Records,item.Maximum);
        }).ToArray();
    }
}
