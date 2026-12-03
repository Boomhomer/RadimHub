using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public enum EnrichmentStrategy { NoConflict, Priority, Agreement, SelectedSource, ManualOnly }
public enum EnrichmentStatus { Found, MultipleFeeds, Ambiguous, NotFound, Unverified, Empty }
public enum EnrichmentFilter { All, Found, NotFound, Unverified, Ambiguous, Conflicts, Missing, Conditional, Manual }
public enum EnrichmentEdit { Automatic, Candidate, Entered }
public enum EnrichmentIdentityEvidence { Unique, PresentUnverified, Duplicate, Absent, Unverified, Uncovered, Unavailable, Ambiguous }
public sealed record EnrichmentSourceEvidence(Guid Feed,EnrichmentIdentityEvidence Evidence,long ConfirmedRecords);
public enum EnrichmentInputMode { Append, FillEmpty, Compare, ReplaceColumn }
public sealed record EnrichmentKey(int Column,Guid Field);
public sealed record EnrichmentField(Guid Field,bool Raw=false,EnrichmentStrategy? Strategy=null,Guid[]? Priority=null,
    int? InputColumn=null,EnrichmentInputMode InputMode=EnrichmentInputMode.Append,bool Union=false,bool Deduplicate=false);
public sealed record EnrichmentPreset(Guid Id,string Name,FeedScope Scope,EnrichmentKey[] Keys,EnrichmentField[] Fields,
    Guid[] Priority,EnrichmentStrategy Strategy=EnrichmentStrategy.NoConflict,Guid? Reference=null,bool IgnoreCase=false,
    bool Trim=false,bool AllowAssumedUnits=false,bool AllowHistoricalUnits=false,ComparisonPriceContext? Price=null,
    bool PreserveInputs=true,string[]? EmptyMarkers=null);
public sealed record EnrichmentInput(string[] Headers,string?[][] Rows,string[] Warnings);
public sealed record EnrichmentCandidate(long Cursor,SearchRecord Record,string Path,long Occurrence,ComparisonCell Cell,
    string[] Original,string[] Interpreted,QualityValueCoverage Coverage,UnitProvenance?[] Units,string[]? PriceBasis)
{
    public IndexedOmission[]? Omissions { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CanSelect => Cell.Omissions is not {Length:>0} && (Cell.Values.Length>0 &&
        (Cell.State is ComparisonValueState.Equal or ComparisonValueState.Different ||
         Cell.State==ComparisonValueState.Unknown && Cell.Diagnostic==null || Cell.Parameters is {Length:>0}) ||
        Cell.State==ComparisonValueState.Empty &&
        (Coverage&(QualityValueCoverage.Unknown|QualityValueCoverage.Truncated|QualityValueCoverage.Omitted))==0);
}
public sealed record EnrichmentCell(Guid Field,string[] Values,ComparisonValueState State,bool Conflict,bool Conditional,
    bool Complete,EnrichmentEdit Edit,EnrichmentCandidate? Selected,string Rule,string? Input=null,
    EnrichmentCandidate[]? Contributors=null)
{
    public RadimHub.XmlProcessing.IndexedOmission[]? Omissions { get; init; }
}
public sealed record EnrichmentRow(long Position,string Key,string Identity,string?[] Input,EnrichmentStatus Status,int Feeds,
    long Records,EnrichmentCell[] Cells,bool Complete,EnrichmentSourceEvidence[]? Evidence=null)
{
    public int Conflicts=>Cells.Count(c=>c.Conflict);
    public int Missing=>Cells.Count(c=>c.Values.Length==0);
    public int Conditional=>Cells.Count(c=>c.Conditional);
    public bool Manual=>Cells.Any(c=>c.Edit!=EnrichmentEdit.Automatic);
}
public sealed record EnrichmentPage(EnrichmentRow[] Rows,long? Next);
public sealed record EnrichmentSummary(long Inputs,long UniqueIdentities,long Found,long NotFound,long Unverified,long Ambiguous,
    long Selected,long Conflicts,long Missing,long Manual,IReadOnlyDictionary<Guid,long> Coverage,string? Limit);
internal sealed class EnrichmentProjection(int sources)
{
    internal long[] Counts {get;}=new long[sources];
    internal ComparisonPayload?[] Payloads {get;}=new ComparisonPayload?[sources];
    internal long[] MemberIds {get;}=new long[sources];
    internal long[] Ordinals {get;}=new long[sources];
    internal long[] Occurrences {get;}=new long[sources];
    internal bool[] Certified {get;}=new bool[sources];
    internal bool[] Ambiguous {get;}=new bool[sources];
}

public static class EnrichmentLimits
{
    public const int Rows=20_000,Columns=64,Fields=32,Cells=1_280_000,InputBytes=32<<20,ValueCharacters=1_000_000;
    public static void Validate(EnrichmentInput input,EnrichmentPreset preset,IReadOnlyDictionary<Guid,SemanticField> schema)
    {
        if(input.Headers.Length is <1 or >Columns || input.Rows.Length>Rows ||
            (long)input.Rows.Length*input.Headers.Length>Cells || input.Rows.Any(r=>r.Length!=input.Headers.Length) ||
            preset.Keys.Length is <1 or >4 || preset.Fields.Length is <1 or >Fields ||
            preset.Keys.Select(k=>k.Field).Distinct().Count()!=preset.Keys.Length ||
            preset.Fields.Select(f=>f.Field).Distinct().Count()!=preset.Fields.Length ||
            preset.Keys.Any(k=>k.Column<0 || k.Column>=input.Headers.Length || schema.GetValueOrDefault(k.Field)?.Type!=Interpretation.Text) ||
            preset.Fields.Any(f=>!schema.ContainsKey(f.Field) || f.InputColumn is int c && (c<0 || c>=input.Headers.Length)) ||
            input.Rows.SelectMany(r=>r).Any(s=>s?.Length>ValueCharacters) ||
            input.Rows.SelectMany(r=>r).Sum(s=>(long)System.Text.Encoding.UTF8.GetByteCount(s??""))>InputBytes)
            throw new ArgumentException("EnrichmentConfigurationOrBudget");
        if(input.Rows.Any(r=>preset.Keys.Any(k=>r[k.Column]?.Length>512)))throw new ArgumentException("EnrichmentIdentifierLimit512");
    }
}
