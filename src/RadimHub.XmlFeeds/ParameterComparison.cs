using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

internal static class ParameterComparisonRules
{
    private const int GroupLimit=128;
    internal static ComparisonField Compare(SemanticField field,ComparisonRequest request,ComparisonSource[] sources,
        long[] counts,ComparisonPayload?[] payloads)
    {
        var data=payloads.Select(p=>p?.Values.GetValueOrDefault(field.Id)).ToArray();
        var legacy=sources.Select(source=>source.Origin?.Revision?.Plan.Fields
            .Any(f=>f.FieldId==field.Id && f.Parameters==null)==true).ToArray();
        var groups=Enumerable.Range(0,sources.Length).SelectMany(i=>(data[i]?.Parameters??[])
            .Select(parameter=>(At:i,Parameter:parameter))).GroupBy(item=>Key(sources[item.At],item.Parameter))
            .Take(GroupLimit+1).ToArray();
        bool limited=groups.Length>GroupLimit || data.Any(item=>item?.ParametersLimited==true);
        var comparisons=new List<ParameterComparison>();
        bool outside=false, verified=false, conditional=false;

        foreach(var group in groups.Take(GroupLimit))
        {
            var sample=group.First().Parameter;
            var entries=group.ToDictionary(item=>item.At,item=>item.Parameter);
            var definition=new SemanticField(sample.Id,Guid.Empty,"item",sample.Name,"","custom",sample.Type,
                sample.Unit,false,true,[],0,PhysicalTarget:sample.PhysicalTarget);
            var effective=sources.ToArray();
            var values=new ComparisonPayload?[sources.Length];
            var excluded=new ComparisonCell?[sources.Length];
            string? mismatch=group.Any(item=>item.Parameter.Type!=sample.Type)?"ParameterType":
                group.Any(item=>item.Parameter.PhysicalTarget!=sample.PhysicalTarget)?"ParameterTarget":
                group.Any(item=>item.Parameter.Unit!=sample.Unit)?"ParameterUnit":null;
            for(int i=0;i<sources.Length;i++)
            {
                var parameter=entries.GetValueOrDefault(i);
                var basis=Coverage(i);
                if(basis is { } unavailable) excluded[i]=new(sources[i].Feed,unavailable,[],[]);
                else if(parameter==null) excluded[i]=new(sources[i].Feed,ComparisonValueState.Missing,[],[]);
                else
                {
                    string[] text=request.Raw?parameter.Original:parameter.Interpreted;
                    var omitted=IndexedValueEvidence.Select(parameter.Omissions,request.Raw);
                    ComparisonValueState? state=omitted.Length>0?ComparisonValueState.Omitted:
                        parameter.Original.Length==0?ComparisonValueState.Missing:
                        parameter.Original.All(string.IsNullOrWhiteSpace)?ComparisonValueState.Empty:
                        mismatch!=null || !request.Raw && parameter.Issues.Length>0?ComparisonValueState.Incomparable:null;
                    if(state is { } invalid)
                        excluded[i]=new(sources[i].Feed,invalid,text,parameter.Original,
                            omitted.Length>0?"ValueOmitted":mismatch??string.Join(" · ",parameter.Issues),parameter.Unit)
                            {Omissions=omitted.Length==0?null:omitted};
                    else
                        values[i]=new([],new()
                        {
                            [definition.Id]=new()
                            {
                                Original=[..parameter.Original],Interpreted=[..parameter.Interpreted],
                                Units=parameter.UnitValues?.Where(u=>u.ResultIndex!=null).Select(u=>(UnitProvenance?)u).ToList()??[]
                            }
                        });
                }
                effective[i]=sources[i] with { Fields=new Dictionary<Guid,ComparisonFieldCoverage>
                    { [definition.Id]=ComparisonFieldCoverage.Indexed } };
            }
            var result=ComparisonRules.Compare(definition,request,effective,counts,values);
            var cells=result.Cells.Select((cell,i)=>excluded[i]??cell with { Unit=entries[i].Unit }).ToArray();
            var stateForGroup=Summarize(cells.Select(c=>c.State));
            if(stateForGroup==ComparisonValueState.Unknown && cells.Count(c=>c.Values.Length>0)==1 &&
                cells.Any(c=>c.State==ComparisonValueState.Missing)) stateForGroup=ComparisonValueState.Missing;
            comparisons.Add(new(sample.Name,stateForGroup,cells));
            outside|=result.OutsideTolerance;
            verified|=result.VerifiedOutsideTolerance;
            conditional|=result.Conditional;
        }

        var collections=sources.Select((source,i)=>
        {
            var items=data[i]?.Parameters;
            var omitted=items?.SelectMany(p=>IndexedValueEvidence.Select(p.Omissions,request.Raw)).ToArray();
            var state=Coverage(i)??(items==null?ComparisonValueState.Missing:Summarize(comparisons.Select(p=>p.Cells[i].State)));
            return new ComparisonCell(source.Feed,state,ParameterText.Values(items,request.Raw),ParameterText.Values(items,true),
                data[i]?.ParametersLimited==true?"Limited":legacy[i]?"LegacyParameterCollection":
                comparisons.Select(p=>p.Cells[i].Diagnostic).FirstOrDefault(d=>!string.IsNullOrEmpty(d)),
                Conditional:comparisons.Any(p=>p.Cells[i].Conditional))
                { Parameters=items,Omissions=omitted is {Length:>0}?omitted:null };
        }).ToArray();
        return new(field.Id,field.Name,Summarize(comparisons.Select(p=>p.State).Concat(collections.Select(c=>c.State))),
            collections,[],conditional,outside,verified) { Parameters=comparisons.ToArray(),ParametersLimited=limited };

        ComparisonValueState? Coverage(int i)
        {
            if(counts[i]>1) return ComparisonValueState.Ambiguous;
            if(sources[i].Fields.GetValueOrDefault(field.Id)==ComparisonFieldCoverage.Missing) return ComparisonValueState.Unindexed;
            if(legacy[i] || sources[i].Fields.GetValueOrDefault(field.Id)==ComparisonFieldCoverage.Incompatible)
                return ComparisonValueState.Incomparable;
            if(data[i]?.ParametersLimited==true || counts[i]==1 && !sources[i].Exhausted ||
                counts[i]==0 && !sources[i].IdentityComplete) return ComparisonValueState.Unknown;
            return null;
        }
    }

    private static (string Explicit, Guid Feed, Guid Profile, Guid Id) Key(ComparisonSource source,ProductParameterValue value) =>
        value.ComparisonKey.Length>0 ? (value.ComparisonKey,Guid.Empty,Guid.Empty,Guid.Empty) :
        ("",source.Origin?.Identity.FeedId??source.Feed,source.Origin?.Revision?.ProfileId??Guid.Empty,value.Id);

    private static ComparisonValueState Summarize(IEnumerable<ComparisonValueState> states)
    {
        var present=states.ToHashSet();
        ComparisonValueState[] priority=[ComparisonValueState.Different,ComparisonValueState.Omitted,ComparisonValueState.Incomparable,
            ComparisonValueState.Ambiguous,ComparisonValueState.Unindexed,ComparisonValueState.Unknown,
            ComparisonValueState.Missing,ComparisonValueState.Empty,ComparisonValueState.Equal];
        return priority.FirstOrDefault(present.Contains,ComparisonValueState.Missing);
    }
}

internal static class ParameterText
{
    internal static string[] Values(ProductParameterValue[]? parameters,bool raw) =>
        parameters?.Where(p=>!raw && p.Interpreted.Length>0 || raw && p.Original.Length>0)
            .Select(p=>$"{p.Name} = {string.Join(" · ",raw?p.Original:p.Interpreted)}" +
                (p.Unit.Length>0 && !raw?" "+p.Unit:"")).ToArray()??[];
}
