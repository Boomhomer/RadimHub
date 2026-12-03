using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record ComparisonRequest(FeedScope Scope, Guid[] Identity, Guid[] Fields, Guid? Reference = null,
    bool IgnoreCase = false, bool TrimIdentity = false, bool Raw = false, bool AsSet = false,
    decimal AbsoluteTolerance = 0, decimal RelativeTolerance = 0, bool AllowAssumedUnits = false,
    bool AllowHistoricalUnits = false, ComparisonPriceContext? Price = null);

public sealed record ComparisonPriceContext(Guid? Currency = null, Guid? TaxBasis = null, Guid? QuantityBasis = null,
    string? AssumeCurrency = null, string? AssumeTaxBasis = null, string? AssumeQuantityBasis = null);

public enum ComparisonStage { Scope, Identities, Values, Results, Complete, Partial }
public enum ComparisonCoverage { Complete, Partial, NoIndex, StructureOnly, MissingIdentity, IncompatibleIdentity }
public enum ComparisonFieldCoverage { Indexed, Missing, Incompatible }
public enum ComparisonPresence { Present, Ambiguous, Absent, NotFoundInPart, Unknown }
public enum ComparisonValueState { Equal, Different, Missing, Empty, Unindexed, Ambiguous, Incomparable, Unknown, Omitted }
public enum ComparisonFilter { All, SingleFeed, MultipleFeeds, AllCovered, Differences, NoDifferences, Ambiguous, Incomplete, MissingReference, ReferenceOnly, Conditional, VerifiedDifferences }

public sealed record ComparisonSource(Guid Feed, string Name, SearchOrigin? Origin, ComparisonCoverage Coverage,
    IReadOnlyDictionary<Guid,ComparisonFieldCoverage> Fields, bool OlderSnapshot, bool NewerCandidate, bool Review,
    long Records = 0, long Usable = 0, long AmbiguousKeys = 0, long MissingKeys = 0, bool Exhausted = false)
{
    public bool Searched => Coverage is ComparisonCoverage.Complete or ComparisonCoverage.Partial;
    public bool IdentityComplete => Searched && Exhausted && Records == Usable;
    public bool FullyCovered => IdentityComplete && Coverage == ComparisonCoverage.Complete;
}

public sealed record ComparisonSummary(int Feeds, int SearchedFeeds, long Records, long UsableRecords, long UniqueIdentities,
    long SingleFeed, long MultipleFeeds, long AllCovered, long Ambiguous, long UnusableRecords, string? Limit,
    string? InputLimit=null, string? ResultLimit=null, long Conditional=0, long Incomplete=0);
public sealed record ComparisonKeyPart(Guid Field, string Value, string[] Indexed, string[] Original);
public sealed record ComparisonRow(string Cursor, string Identity, string? Name, Guid? NameFeed, int Feeds, long Records,
    int Differences, bool Ambiguous, bool Incomplete, bool AllCovered, ComparisonPresence? Reference, string? Price,
    bool Conditional=false, int VerifiedDifferences=0)
{
    public long OmittedValues { get; init; }
}
public sealed record ComparisonPage(IReadOnlyList<ComparisonRow> Rows, string? Next);
public sealed record ComparisonMembership(ComparisonSource Source, ComparisonPresence Presence, long Records);
public sealed record ComparisonMember(long Cursor, SearchRecord Record, string Path, long Occurrence, ComparisonKeyPart[] Identity);
public sealed record ComparisonMemberPage(IReadOnlyList<ComparisonMember> Rows, long? Next);

public sealed record ComparisonCell(Guid Feed, ComparisonValueState State, string[] Values, string[] Original,
    string? Diagnostic = null, string? Unit = null, UnitOrigin[]? Origins = null, bool Conditional = false,
    string? AbsoluteDifference = null, string? RelativePercent = null, bool? WithinTolerance = null,
    Guid? BaselineFeed = null, string[]? Baseline = null, bool ComparisonConditional=false)
{
    public ProductParameterValue[]? Parameters { get; init; }
    public IndexedOmission[]? Omissions { get; init; }
}
public sealed record ComparisonRange(string Low, Guid LowFeed, string High, Guid HighFeed, string? Span, string? Basis, bool Conditional,
    string[]? PriceContext=null, Guid[]? LowTies=null, Guid[]? HighTies=null);
public sealed record ComparisonField(Guid Id, string Name, ComparisonValueState State, ComparisonCell[] Cells, ComparisonRange[] Ranges,
    bool Conditional=false, bool OutsideTolerance=false, bool VerifiedOutsideTolerance=false)
{
    public ParameterComparison[]? Parameters { get; init; }
    public bool ParametersLimited { get; init; }
}
public sealed record ParameterComparison(string Name, ComparisonValueState State, ComparisonCell[] Cells);
public sealed record ComparisonDetail(IReadOnlyList<ComparisonMembership> Presence, IReadOnlyList<ComparisonField> Fields,
    bool Incomplete=false, bool Conditional=false);

internal sealed class ComparisonValues
{
    public List<string> Original { get; init; } = [];
    public List<string> Interpreted { get; init; } = [];
    public List<UnitProvenance?> Units { get; init; } = [];
    public bool OriginalLimited { get; set; }
    public bool InterpretedLimited { get; set; }
    public QualityValueCoverage OriginalCoverage { get; set; }
    public QualityValueCoverage InterpretedCoverage { get; set; }
    public bool UnitEvidenceUnavailable { get; set; }
    public ProductParameterValue[]? Parameters { get; set; }
    public bool ParametersLimited { get; set; }
    public IndexedOmission[]? Omissions { get; set; }
    internal bool HasOmissions(bool raw) => Omissions?.Any(o=>o.AppliesTo(raw))==true;
}

internal sealed record ComparisonInput(long Ordinal,long Occurrence,Dictionary<Guid,ComparisonValues> Values);
internal sealed record ComparisonPayload(ComparisonKeyPart[] Key, Dictionary<Guid,ComparisonValues> Values);
