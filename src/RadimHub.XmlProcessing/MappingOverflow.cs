using System.Text.Json.Serialization;

namespace RadimHub.XmlProcessing;

public enum OverflowStage { Source, Interpreted, Join }

/// <summary>Ordinal is zero-based in the source field, or zero for a joined result.</summary>
public sealed record OmittedValue(int Ordinal, OverflowStage Stage, long Length);

/// <summary>Evidence grouped by overflow stage for an indexed field in one record.</summary>
public sealed record IndexedOmission(OverflowStage Stage,int Count,long Maximum,int Limit)
{
    public bool AppliesTo(bool raw) => !raw || Stage!=OverflowStage.Join;
}

public sealed record OverflowSummary(Guid FieldId, long Count, long Records, long Maximum);

public sealed record OverflowFailure(Guid FieldId, long Record, int Ordinal, OverflowStage Stage, long Length,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool Partial = false);

public sealed class MappedValueOverflowException(OverflowFailure failure) : XmlProcessingException("MappedValueLimit")
{
    public OverflowFailure Failure { get; } = failure;
}

/// <summary>Aggregates verified omissions once per record and field.</summary>
public sealed class OverflowTotals
{
    private readonly Dictionary<Guid, OverflowSummary> totals = [];

    public void Add(FieldValues field)
    {
        if (field.Parameters is { } parameters)
            foreach (var parameter in parameters) Add(parameter);
        if (field.Omitted is not { Length: > 0 } omitted) return;
        var known = totals.GetValueOrDefault(field.FieldId);
        totals[field.FieldId] = new(field.FieldId, (known?.Count ?? 0) + omitted.Length, (known?.Records ?? 0) + 1,
            Math.Max(known?.Maximum ?? 0, omitted.Max(value => value.Length)));
    }

    public OverflowSummary[]? Summarize() => totals.Count == 0 ? null : totals.Values.OrderBy(value => value.FieldId).ToArray();
}

internal readonly record struct SourceValue(string? Text, long Length);

internal sealed class ValueOverLimit(long length) : XmlProcessingException("MappedValueLimit")
{
    internal long Length { get; } = length;

    internal static void Check(long length, int limit)
    {
        if (length > limit) throw new ValueOverLimit(length);
    }
}
