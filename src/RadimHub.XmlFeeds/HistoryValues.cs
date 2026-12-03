using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record HistoryValueOptions(Guid[] Fields,bool Raw=false,bool AsSet=false,decimal AbsoluteTolerance=0,decimal RelativeTolerance=0,
    bool AllowHistoricalUnits=false,bool AllowAssumedUnits=false,ComparisonPriceContext? Price=null);

public enum HistoryValueState { Equal, Changed, NewlyAvailable, NoLongerAvailable, Missing, Empty, Unindexed, Incomplete, Ambiguous, Incomparable, Omitted }
public enum HistoryValueCause { None, Source, Interpretation, Both, Uncertain, Incomparable }
public sealed record HistoryValueSide(HistoryGeneration Generation,SearchRecord? Record,string? Path,long? Occurrence,
    QualityFieldCoverage Coverage,string[] Original,string[] Interpreted,QualityValueCoverage OriginalCoverage,QualityValueCoverage InterpretedCoverage,
    UnitProvenance?[] Units,bool UnitEvidenceUnavailable,string[]? PriceBasis,ComparisonCell Cell)
{
    public IndexedOmission[]? Omissions { get; init; }
}
public sealed record HistoryValueChange(Guid Field,string Name,HistoryValueState State,HistoryValueCause Cause,bool Conditional,
    bool? WithinTolerance,string? AbsoluteDifference,string? RelativePercent,int? Direction,HistoryValueSide Before,HistoryValueSide After)
{
    public bool Changed=>State is HistoryValueState.NewlyAvailable or HistoryValueState.NoLongerAvailable ||
        State==HistoryValueState.Changed && WithinTolerance!=true;
    public bool Uncertain=>Conditional || Cause==HistoryValueCause.Uncertain ||
        State is HistoryValueState.Unindexed or HistoryValueState.Ambiguous or HistoryValueState.Incomplete or HistoryValueState.Incomparable or HistoryValueState.Omitted;
}

internal static class HistoricalValues
{
    internal static HistoryValueOptions Validate(HistoryValueOptions value,IReadOnlyDictionary<Guid,SemanticField> schema)
    {
        var price=value.Price??new();
        if(price.Currency==null) price=price with {Currency=schema.Values.FirstOrDefault(f=>!f.Archived && f.Key=="currency")?.Id};
        if(value.Fields.Length is <1 or >ComparisonSession.FieldLimit || value.Fields.Distinct().Count()!=value.Fields.Length ||
            value.AbsoluteTolerance<0 || value.RelativeTolerance<0 || value.Fields.Any(id=>!schema.ContainsKey(id)) ||
            new[]{price.Currency,price.TaxBasis,price.QuantityBasis}.OfType<Guid>().Any(id=>!schema.ContainsKey(id)) ||
            new[]{price.AssumeCurrency,price.AssumeTaxBasis,price.AssumeQuantityBasis}.OfType<string>().Any(s=>s.Length>64 || s.Any(char.IsControl)))
            throw new ArgumentException("HistoryValues");
        return value with {Fields=value.Fields.ToArray(),Price=price};
    }

    internal static IEnumerable<Guid> Projection(HistoryValueOptions? value)=>value==null?[]:value.Fields.Concat(
        new[]{value.Price?.Currency,value.Price?.TaxBasis,value.Price?.QuantityBasis}.OfType<Guid>());

    internal static ComparisonRequest Context(HistoryValueOptions options,Guid? reference=null)=>
        new(new(),[],options.Fields,reference,Raw:options.Raw,AsSet:options.AsSet,AbsoluteTolerance:options.AbsoluteTolerance,
            RelativeTolerance:options.RelativeTolerance,AllowAssumedUnits:options.AllowAssumedUnits,AllowHistoricalUnits:options.AllowHistoricalUnits,
            Price:options.Price);

    internal static ComparisonSource Source(HistorySource source,bool unique)=>
        new(source.Generation.Id,"",source.Origin,source.Exhausted?ComparisonCoverage.Complete:ComparisonCoverage.Partial,
            source.Fields.ToDictionary(x=>x.Key,x=>AnalyticalFields.ForComparison(x.Value)),false,false,false,
            source.Scanned,source.Complete?source.Scanned:0,source.Ambiguous,source.Missing+source.Limited,
            source.Exhausted && unique);

    internal sealed class Pair
    {
        private readonly HistoryValueOptions options;
        private readonly HistorySource[] sources;
        private readonly ComparisonSource[] covered,uncovered;
        private readonly (SemanticField Field,bool SameMapping,bool SameSelector)[] fields;
        private readonly ComparisonRequest request;
        private readonly bool sameSource;

        internal Pair(HistorySource[] sources,IReadOnlyDictionary<Guid,SemanticField> schema,HistoryValueOptions options)
        {
            this.sources=sources;this.options=options;
            covered=sources.Select(s=>Source(s,true)).ToArray();
            uncovered=covered.Select(s=>s with {Exhausted=false}).ToArray();
            request=Context(options,sources[0].Generation.Id);
            sameSource=sources[0].Generation.Index.Identity.Hash==sources[1].Generation.Index.Identity.Hash;
            fields=options.Fields.Select(id=>(schema[id],HistoryIdentityRules.Binding(sources[0].Origin,id)==HistoryIdentityRules.Binding(sources[1].Origin,id),
                RawSelector(sources[0].Origin,id)==RawSelector(sources[1].Origin,id))).ToArray();
        }

        internal HistoryValueChange[] Score(long[] counts,HistoryValueMember?[] members,HistoryComparisonState identityState,bool conditionalIdentity)
        {
            bool identified=identityState==HistoryComparisonState.Retained;
            var ready=identified?covered:uncovered;
            var payload=members.Select(m=>m==null?null:new ComparisonPayload([],m.Values)).ToArray();
            return fields.Select(f=>
            {
                var field=f.Field;
                var compared=ComparisonRules.Compare(field,request,ready,counts,payload);
                var before=Describe(compared.Cells[0],field,options,sources[0],ready[0],members[0]);
                var after=Describe(compared.Cells[1],field,options,sources[1],ready[1],members[1]);
                var state=State(compared,identified,counts);
                var cause=Cause(field,state,sameSource,f.SameMapping,before,after,f.SameSelector,options.AsSet);
                bool conditional=conditionalIdentity || compared.Conditional || before.Cell.Conditional || after.Cell.Conditional ||
                    !f.SameMapping && state is HistoryValueState.Equal or HistoryValueState.Changed or HistoryValueState.NewlyAvailable or HistoryValueState.NoLongerAvailable;
                int? direction=null;
                if(after.Cell.AbsoluteDifference!=null && after.Cell.Values is [var newText] && before.Cell.Values is [var oldText] &&
                    ComparisonRules.Parse(newText,out decimal n) && ComparisonRules.Parse(oldText,out decimal o))
                    direction=decimal.Compare(n,o);
                return new HistoryValueChange(field.Id,field.Name,state,cause,conditional,after.Cell.WithinTolerance,after.Cell.AbsoluteDifference,
                    after.Cell.RelativePercent,direction,before,after);
            }).ToArray();
        }
    }

    private static HistoryValueState State(ComparisonField field,bool identified,long[] counts)
    {
        if(counts.Any(n=>n>1)) return HistoryValueState.Ambiguous;
        if(field.Cells.Any(c=>c.State==ComparisonValueState.Omitted)) return HistoryValueState.Omitted;
        if(field.State==ComparisonValueState.Incomparable) return HistoryValueState.Incomparable;
        if(field.Cells.Any(c=>c.State==ComparisonValueState.Unindexed)) return HistoryValueState.Unindexed;
        if(!identified || field.Cells.Any(c=>c.Diagnostic=="Limited")) return HistoryValueState.Incomplete;
        var first=field.Cells[0];
        var second=field.Cells[1];
        bool Present(ComparisonCell value)=>value.State is ComparisonValueState.Different or ComparisonValueState.Equal ||
            value.State==ComparisonValueState.Unknown && value.Diagnostic==null && value.Values.Length>0;
        bool None(ComparisonCell value)=>value.State is ComparisonValueState.Empty or ComparisonValueState.Missing;
        if(None(first) && Present(second)) return HistoryValueState.NewlyAvailable;
        if(Present(first) && None(second)) return HistoryValueState.NoLongerAvailable;
        return field.State switch
        {
            ComparisonValueState.Equal=>HistoryValueState.Equal,ComparisonValueState.Different=>HistoryValueState.Changed,
            ComparisonValueState.Missing=>HistoryValueState.Missing,ComparisonValueState.Empty=>HistoryValueState.Empty,
            _=>HistoryValueState.Incomplete
        };
    }

    internal static HistoryValueCause Cause(SemanticField field,HistoryValueState state,bool sameSource,bool sameMap,
        HistoryValueSide first,HistoryValueSide second,bool sameSelector,bool asSet)
    {
        if(state is HistoryValueState.Incomparable or HistoryValueState.Unindexed or HistoryValueState.Ambiguous or HistoryValueState.Omitted)
            return HistoryValueCause.Incomparable;
        if(state==HistoryValueState.Incomplete) return HistoryValueCause.Uncertain;
        if(state is not (HistoryValueState.Changed or HistoryValueState.NewlyAvailable or HistoryValueState.NoLongerAvailable))
            return HistoryValueCause.None;
        const QualityValueCoverage incomplete=QualityValueCoverage.Truncated|QualityValueCoverage.Omitted|QualityValueCoverage.Unknown|QualityValueCoverage.IndexOmission;
        bool complete=((first.OriginalCoverage|second.OriginalCoverage)&incomplete)==0;
        bool different=complete && !(asSet?first.Original.ToHashSet(StringComparer.Ordinal).SetEquals(second.Original):
            first.Original.SequenceEqual(second.Original,StringComparer.Ordinal));
        if(sameSource)
        {
            if(!sameMap || complete && !different) return HistoryValueCause.Interpretation;
            return HistoryValueCause.Uncertain;
        }
        if(different && sameSelector) return sameMap?HistoryValueCause.Source:HistoryValueCause.Both;
        bool contextChanged=first.Units.Zip(second.Units).Any(p=>p.First is {Origin:UnitOrigin.Declared} a &&
            p.Second is {Origin:UnitOrigin.Declared} b && a.SourceUnit!=b.SourceUnit);
        if(sameMap && complete && ComparisonRules.IsPhysical(field) && contextChanged) return HistoryValueCause.Source;
        return HistoryValueCause.Uncertain;
    }

    private static string? RawSelector(SearchOrigin source,Guid id)
    {
        var plan=source.Revision?.Plan;
        var field=plan?.Fields.FirstOrDefault(f=>f.FieldId==id);
        if(plan==null || field==null) return null;
        var namespaces=plan.Namespaces.OrderBy(x=>x.Key,StringComparer.Ordinal);
        return field.Parameters==null
            ? FeedCatalog.Pack(new {plan.RecordPath,Namespaces=namespaces,field.Selector})
            : FeedCatalog.Pack(new {plan.RecordPath,Namespaces=namespaces,
                Parameters=field.Parameters.Select(p=>new {p.Binding.FieldId,p.Binding.Selector,p.Binding.Text})});
    }

    internal static HistoryValueSide Describe(ComparisonCell cell,SemanticField field,HistoryValueOptions options,
        HistorySource source,ComparisonSource ready,HistoryValueMember? member)
    {
        var data=member?.Values.GetValueOrDefault(field.Id);
        var coverage=source.Fields.GetValueOrDefault(field.Id,QualityFieldCoverage.Unmapped);
        var unknown=coverage==QualityFieldCoverage.Indexed && member!=null?QualityValueCoverage.Complete:QualityValueCoverage.Unknown;
        bool conditional=false;
        string[]? price=field.Category=="price" && member!=null?
            ComparisonRules.PriceProof(options.Price??new(),member.Values,ready.Fields,ref conditional):null;
        var original=data?.Parameters is { } parameters?ParameterText.Values(parameters,true):data?.Original.ToArray()??[];
        var interpreted=data?.Parameters is { } values?ParameterText.Values(values,false):data?.Interpreted.ToArray()??[];
        var originalCoverage=data?.ParametersLimited==true?QualityValueCoverage.Omitted:data?.OriginalCoverage??unknown;
        var interpretedCoverage=data?.ParametersLimited==true?QualityValueCoverage.Omitted:data?.InterpretedCoverage??unknown;
        var omitted=(data?.Omissions??[]).Concat(data?.Parameters?.SelectMany(p=>p.Omissions??[])??[]).ToArray();
        if(omitted.Length>0) interpretedCoverage|=QualityValueCoverage.IndexOmission;
        if(omitted.Any(o=>o.AppliesTo(true))) originalCoverage|=QualityValueCoverage.IndexOmission;
        return new(source.Generation,member==null?null:new(source.Origin.Identity,member.Ordinal),source.Origin.Definition.RecordPath,member?.Occurrence,
            coverage,original,interpreted,originalCoverage,interpretedCoverage,
            data?.Units.ToArray()??[],data?.UnitEvidenceUnavailable==true,price,cell with {Conditional=cell.Conditional || conditional})
            {Omissions=omitted.Length==0?null:omitted};
    }
}

internal sealed record HistoryValueMember(long Ordinal,long Occurrence,Dictionary<Guid,ComparisonValues> Values);
