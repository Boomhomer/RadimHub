using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public enum HistoryGenerationKind { Active, Historical, Candidate, Review, Deleted, Unavailable }
public enum HistoryComparisonState { Added, Removed, Retained, Ambiguous, Unverified }
public enum HistoryIdentityCompatibility { Compatible, Conditional, Incompatible, Unknown }
public enum HistoryKeyStatus { Usable, Missing, Ambiguous, Limited, Uncovered }

public sealed record HistoryGeneration(GenerationStatus Index,HistoryGenerationKind Kind,DateTimeOffset? Acquired,long? AcquisitionSequence,
    bool SnapshotAvailable)
{
    public bool Available=>Kind is HistoryGenerationKind.Active or HistoryGenerationKind.Historical or HistoryGenerationKind.Candidate or HistoryGenerationKind.Review;
    public bool Activated=>Kind is HistoryGenerationKind.Active or HistoryGenerationKind.Historical;
    public Guid Id=>Index.Identity.GenerationId;
}
public sealed record HistoryInventory(IReadOnlyList<HistoryGeneration> Generations,IReadOnlyList<FeedAcquisitionEntry> Acquisitions,
    IReadOnlyList<UpdateAttempt> Attempts,long? NextGeneration,string? DefaultUnavailable);
public sealed record HistoryIdentity(Guid[] Fields,bool IgnoreCase=false,bool Trim=false,bool AllowConditional=false);
public sealed record HistoryRequest(Guid Feed,Guid Before,Guid After,HistoryIdentity Identity,bool IncludeCandidates=false,
    HistoryValueOptions? Values=null);
public sealed record HistorySource(HistoryGeneration Generation,SearchOrigin Origin,IReadOnlyDictionary<Guid,QualityFieldCoverage> Fields,
    bool Searchable,bool Exhausted=false,long Scanned=0,long Missing=0,long Ambiguous=0,long Limited=0,long Repeated=0)
{
    public bool IdentityFieldsCovered {get;init;}=true;
    public bool Complete=>Searchable && Exhausted && IdentityFieldsCovered && Missing==0 && Ambiguous==0 && Limited==0;
}
// Evidence concerns these two pinned indexes, not the continuity of the acquisition timeline.
public sealed record HistoryEvidence(bool ComputationComplete,bool InputsComplete,bool GenerationsAvailable,
    bool IdentityCoverageComplete,bool MappingCompatible,bool ResultsComplete)
{
    public bool Complete=>ComputationComplete && InputsComplete && GenerationsAvailable &&
        IdentityCoverageComplete && MappingCompatible && ResultsComplete;
}
public sealed record HistorySummary(long BeforeRecords,long AfterRecords,long BeforeIdentities,long AfterIdentities,long Identities,
    long Added,long Removed,long Retained,long Ambiguous,long Unverified,long Unusable,long? Net,decimal? Percent,
    HistoryIdentityCompatibility Compatibility,bool SameSource,string? InputLimit,string? ResultLimit)
{
    public HistoryEvidence Evidence {get;init;}=new(false,false,false,false,false,false);
    public bool LowerBound=>!Evidence.Complete;
}
public sealed record HistoryRow(string Cursor,string Identity,string? Name,Guid? NameGeneration,long Before,long After,
    HistoryComparisonState State,bool Conditional,bool Complete,int ValueChanges=0,int UncertainValues=0);
public sealed record HistoryPage<T>(IReadOnlyList<T> Rows,string? Next);
public sealed record HistoryMember(long Cursor,SearchRecord Record,string Path,long Occurrence,ComparisonKeyPart[] Identity,
    HistoryKeyStatus KeyStatus,bool Repeated,string[] OriginalIdentifiers);
public sealed record HistoryFilter(HistoryComparisonState? State=null,string? Identity=null,bool ChangesOnly=false,bool UncertainOnly=false);

internal sealed record HistoryBudget(int Records=250_000,int PayloadBytes=96<<20,int Batch=256,
    TimeSpan? Duration=null,TimeSpan? ResultDuration=null,Action<ComparisonStage>? SqlStep=null);

internal static class HistoryIdentityRules
{
    internal static HistoryIdentityCompatibility Compatibility(SearchOrigin before,SearchOrigin after,
        IReadOnlyDictionary<Guid,QualityFieldCoverage> first,IReadOnlyDictionary<Guid,QualityFieldCoverage> second,Guid[] keys)
    {
        if(keys.Any(id=>first.GetValueOrDefault(id)==QualityFieldCoverage.DifferentMeaning ||
            second.GetValueOrDefault(id)==QualityFieldCoverage.DifferentMeaning)) return HistoryIdentityCompatibility.Incompatible;
        if(keys.Any(id=>first.GetValueOrDefault(id)!=QualityFieldCoverage.Indexed ||
            second.GetValueOrDefault(id)!=QualityFieldCoverage.Indexed) || before.Definition.RecordPath==null || after.Definition.RecordPath==null)
            return HistoryIdentityCompatibility.Unknown;
        if(before.Definition.RecordPath!=after.Definition.RecordPath) return HistoryIdentityCompatibility.Conditional;
        return keys.All(id=>Binding(before,id)==Binding(after,id))?HistoryIdentityCompatibility.Compatible:HistoryIdentityCompatibility.Conditional;
    }

    internal static string? Binding(SearchOrigin source,Guid field)
    {
        var plan=source.Revision?.Plan;
        var binding=plan?.Fields.FirstOrDefault(f=>f.FieldId==field);
        if(plan==null || binding==null) return null;
        return FeedCatalog.Pack(new
        {
            plan.RecordPath,
            Namespaces=plan.Namespaces.OrderBy(x=>x.Key,StringComparer.Ordinal),
            Binding=binding with {Name=""}
        });
    }

    internal static string Normalize(string text,HistoryIdentity identity)
    {
        if(identity.Trim) text=text.Trim();
        return identity.IgnoreCase?text.ToUpperInvariant():text;
    }

    internal static (ComparisonKeyPart[]? Parts,HistoryKeyStatus Status,bool Repeated) Read(ComparisonInput row,
        HistoryIdentity identity,IReadOnlyDictionary<Guid,QualityFieldCoverage> coverage)
    {
        if(identity.Fields.Any(id=>coverage[id]!=QualityFieldCoverage.Indexed)) return (null,HistoryKeyStatus.Uncovered,false);
        if(identity.Fields.Any(id=>row.Values.GetValueOrDefault(id) is { } data && (data.OriginalLimited || data.HasOmissions(true))))
            return (null,HistoryKeyStatus.Limited,false);
        var (parts,ambiguous)=ComparisonRules.Key(row,identity.Fields,identity.IgnoreCase,identity.Trim);
        bool repeated=identity.Fields.Any(id=>row.Values.GetValueOrDefault(id)?.Original.GroupBy(
            value=>value,StringComparer.Ordinal).Any(g=>g.Count()>1)==true);
        return (parts,ambiguous?HistoryKeyStatus.Ambiguous:parts==null?HistoryKeyStatus.Missing:HistoryKeyStatus.Usable,repeated);
    }

    internal static string Format(IEnumerable<string> parts)
    {
        var values=parts.ToArray();
        return values.Length==1?values[0]:string.Join(" + ",values.Select(v=>"„"+v.Replace("“","““",StringComparison.Ordinal)+"“"));
    }
}
