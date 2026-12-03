using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using System.Text.Json.Serialization;

namespace RadimHub.XmlProcessing;

public enum TextMode { Direct, StringValue }
public enum Multiplicity { All, First, Last, Join, ExactlyOne }
public enum Interpretation { Text, Number, Boolean }
public enum OverflowPolicy { Stop, Omit }
public enum TransformKind { Trim, Upper, Lower, Replace, Number, Boolean, Unit, Prefix, Suffix }
public sealed record Transform(TransformKind Kind,string Argument="",string Replacement="",decimal Factor=1);
public sealed record MappingField(Guid FieldId,string Name,string Selector,string? Category=null,bool Required=false,
    int Minimum=0,int Maximum=256,TextMode Text=TextMode.Direct,Multiplicity Policy=Multiplicity.All,
    Interpretation Type=Interpretation.Text,string Culture="",Transform[]? Transforms=null,string Separator=", ",
    int ValueLimit=16384,int CountLimit=256,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] UnitNormalization? Normalization=null)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public ProductParameter[]? Parameters { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public OverflowPolicy? Overflow { get; init; }
}
public sealed record MappingPlan(string RecordPath,Dictionary<string,string> Namespaces,MappingField[] Fields);
public sealed record FieldValues(Guid FieldId,string[] Original,string[] Interpreted,string[] Issues)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public UnitProvenance[]? UnitValues {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public FieldValues[]? Parameters {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public OmittedValue[]? Omitted {get;init;}
}
public sealed record MappedRecord(long Occurrence,FieldValues[] Fields);
public enum MappingMode { Structure, Preview, Extract }
public sealed record MappingRequest(string Hash,MappingMode Mode,MappingPlan? Plan=null,int PreviewCount=5,bool Samples=false,
    int SubtreeBudget=512*1024,int OutputBudget=128*1024*1024,long[]? PreviewOccurrences=null)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public Guid[]? KeyFields { get; init; }
}
public sealed record FieldIssue(Guid FieldId,string Reason,long Records);
public sealed record MappingCounts(long Records,long Emitted,FieldIssue[] Issues)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public FieldIssue[]? ParameterIssues {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public OverflowSummary[]? Overflow {get;init;}
}
public sealed record RecordProposal(string Path,double Confidence,string Reason);

public static class MappingRules
{
    public const int MaxFields = 128;
    public const int MaxNamespaces = 32;
    public const int MaximumValueCharacters = 65536;

    internal static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool ok,string code)
    {
        if (!ok) throw new XmlProcessingException(code);
    }

    public static void Validate(MappingRequest r)
    {
        Require(r.Hash is {Length:64} && r.Hash.All(char.IsAsciiHexDigit) && r.Hash==r.Hash.ToUpperInvariant() &&
            Enum.IsDefined(r.Mode) && r.PreviewCount is >=1 and <=100 && r.SubtreeBudget is >=1024 and <=2*1024*1024 &&
            r.OutputBudget is >=1024 and <=256*1024*1024,"MappingRequest");
        if (r.Mode==MappingMode.Structure) Require(r.Plan==null && r.KeyFields==null,"MappingRequest");
        else
        {
            var plan=r.Plan ?? throw new XmlProcessingException("MappingPlan");
            Compile(plan);
            ValidateOverflowKeys(plan,r.KeyFields);
        }
        if (r.PreviewOccurrences is {} positions)
            Require(r.Mode==MappingMode.Preview && positions.Length is >0 and <=100 && positions.Length<=r.PreviewCount &&
                positions.All(n=>n>0) && positions.SequenceEqual(positions.Distinct().Order()),"PreviewOccurrences");
    }

    internal sealed record Step(XName Name,bool Attribute,XName? Filter,string? Literal,bool AttributeFilter);
    internal sealed record Selector(MappingField Field,Step[] Steps,bool Fallback,string Canonical,UnitRule? Units,Guid Owner,bool SkipEmpty);
    private const string QName = @"[\p{L}_][\p{L}\p{N}_.-]*(?::[\p{L}_][\p{L}\p{N}_.-]*)?";
    private static readonly Regex Segment = new(
        "^(?<attr>@)?(?<name>"+QName+@")(?:(?:\[(?<last>last\(\))\])|(?:\[(?<attribute>@)?(?<key>"+QName+
        ")=(?:'(?<literal>[^'/\\[\\]]*)'|\"(?<literal>[^\"/\\[\\]]*)\")\\]))?$",
        RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));

    internal static string SegmentKey(NodeKind kind,XName name) => FormattableString.Invariant(
        $"/{kind}:{name.NamespaceName.Length}:{name.NamespaceName}{name.LocalName.Length}:{name.LocalName}");
    public static string ParentPath(NodePath path)
    {
        string suffix=FormattableString.Invariant($"/{path.Kind}:{path.NamespaceUri.Length}:{path.NamespaceUri}{path.LocalName.Length}:{path.LocalName}");
        Require(path.Canonical.EndsWith(suffix,StringComparison.Ordinal),"CanonicalPath");
        return path.Canonical[..^suffix.Length];
    }
    public static IReadOnlyDictionary<Guid,string> FieldPaths(MappingPlan plan) =>
        Compile(plan).GroupBy(s=>s.Owner).ToDictionary(g=>g.Key,g=>g.First().Field.FieldId==g.Key?g.First().Canonical:plan.RecordPath);

    public static IReadOnlyDictionary<Guid,string> ParameterPaths(MappingPlan plan) =>
        Compile(plan).Where(s=>s.Owner!=s.Field.FieldId).ToDictionary(s=>s.Field.FieldId,s=>s.Canonical);

    public static IEnumerable<MappingField> ValueBindings(MappingPlan plan) =>
        plan.Fields.SelectMany(f=>f.Parameters?.Select(p=>p.Binding) ?? [f]);

    public static void ValidateOverflowKeys(MappingPlan plan,IReadOnlyCollection<Guid>? keys)
    {
        if (keys!=null)
            Require(keys.Count<=8 && plan.Fields.All(f=>f.Overflow!=OverflowPolicy.Omit || !keys.Contains(f.FieldId)),
                "MappingOverflowPolicy");
    }

    public static bool HasObservedCardinalityConflict(string recordPath, MappingField binding, PathStatistics path) =>
        ParentPath(path.Path) == recordPath && !binding.Selector.Contains('[') &&
        (path.Maximum > binding.Maximum || path.Minimum < Math.Max(binding.Minimum, binding.Required ? 1 : 0) ||
            (binding.Policy == Multiplicity.ExactlyOne && (path.Minimum != 1 || path.Maximum != 1)));

    /// <summary>
    /// Zda musí cesty vazby existovat v ověřovaném snapshotu. Volitelná pole se v něm vyskytovat nemusí,
    /// protože feed je může uvádět jen u některých produktů nebo až v pozdějších dodávkách.
    /// </summary>
    public static bool RequiresObservedPaths(MappingField binding, IReadOnlyCollection<Guid> keys) =>
        binding.Required || binding.Minimum > 0 || binding.Policy == Multiplicity.ExactlyOne || keys.Contains(binding.FieldId);

    public static IReadOnlyDictionary<Guid,string[]> Dependencies(MappingPlan plan) =>
        Compile(plan).GroupBy(s=>s.Owner).ToDictionary(g=>g.Key,g=>g.SelectMany(s=>
        {
            var paths=new List<string>{s.Canonical};
            string parent=plan.RecordPath;
            foreach(var step in s.Steps)
            {
                parent+=SegmentKey(step.Attribute?NodeKind.Attribute:NodeKind.Element,step.Name);
                if(step.Filter!=null) paths.Add(parent+SegmentKey(step.AttributeFilter?NodeKind.Attribute:NodeKind.Element,step.Filter));
            }
            return paths.ToArray();
        }).Distinct(StringComparer.Ordinal).ToArray());

    public static IReadOnlyDictionary<Guid,string[]> UnitDependencies(MappingPlan plan) =>
        Compile(plan).Where(s=>s.Field.Normalization!=null).GroupBy(s=>s.Owner).ToDictionary(g=>g.Key,g=>g.SelectMany(s=>
        {
            var contexts=new List<string>{plan.RecordPath};
            foreach(var step in s.Steps.Where(step=>!step.Attribute))
                contexts.Add(contexts[^1]+SegmentKey(NodeKind.Element,step.Name));
            var paths=new HashSet<string>(StringComparer.Ordinal);
            foreach(var source in s.Field.Normalization!.Sources)
            {
                if(source.Kind==UnitSourceKind.Inline) continue;
                if(source.Kind==UnitSourceKind.ElementName) {paths.Add(s.Canonical);continue;}
                int anchor=source.Kind==UnitSourceKind.Record?0:contexts.Count-1-source.Ancestors;
                if(anchor<0) continue;
                string path=contexts[anchor];
                if(source.Selector!=".")
                foreach(string piece in source.Selector.Split('/'))
                {
                    var match=Segment.Match(piece);
                    path+=SegmentKey(match.Groups["attr"].Success?NodeKind.Attribute:NodeKind.Element,Expand(match.Groups["name"].Value));
                    if(match.Groups["key"].Success)
                        paths.Add(path+SegmentKey(match.Groups["attribute"].Success?NodeKind.Attribute:NodeKind.Element,Expand(match.Groups["key"].Value)));
                }
                paths.Add(path);
            }
            return paths.Order(StringComparer.Ordinal).ToArray();

            XName Expand(string name)
            {
                int split=name.IndexOf(':');
                return split<0? XName.Get(name):XName.Get(name[(split+1)..],plan.Namespaces[name[..split]]);
            }
        }).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
    internal static Selector[] Compile(MappingPlan plan)
    {
        Require(plan.RecordPath is {Length:>0 and <=16384} && plan.RecordPath.StartsWith("/Element:",StringComparison.Ordinal) &&
            plan.Namespaces is {Count:<=MaxNamespaces} && plan.Fields is {Length:<=MaxFields},"MappingPlan");
        foreach (var (prefix,uri) in plan.Namespaces)
        {
            XmlConvert.VerifyNCName(prefix);
            Require(prefix!="xmlns" && uri.Length is >0 and <=2048 &&
                (prefix=="xml")==(uri=="http://www.w3.org/XML/1998/namespace"),"NamespaceBinding");
        }
        Require(plan.Fields.All(f=>f!=null && f.FieldId!=Guid.Empty && f.Name is {Length:>0 and <=256}),"FieldLimits");
        foreach (var owner in plan.Fields)
        {
            if (owner.Parameters is not { } parameters) continue;
            ProductParameterLimits.Validate(owner,parameters);
            Require(owner.Overflow==null,"MappingOverflowPolicy");
        }
        var inputs=plan.Fields.SelectMany(owner=>owner.Parameters?.Select(p=>(Field:p.Binding,Owner:owner.FieldId,p.SkipEmpty)) ??
            [(Field:owner,Owner:owner.FieldId,SkipEmpty:false)]).ToArray();
        var ids=plan.Fields.Select(f=>f.FieldId).Concat(inputs.Where(p=>p.Owner!=p.Field.FieldId).Select(p=>p.Field.FieldId)).ToArray();
        Require(inputs.Length<=MaxFields && plan.Fields.Count(f=>f.Parameters!=null)<=1 &&
            plan.Fields.SelectMany(f=>f.Parameters??[]).All(p=>!plan.Fields.Any(f=>f.FieldId==p.Binding.FieldId)) &&
            ids.Distinct().Count()==ids.Length,"FieldIdentity");
        XName Expand(string qname)
        {
            int colon=qname.IndexOf(':');
            if (colon<0) return XName.Get(XmlConvert.VerifyNCName(qname));
            if (!plan.Namespaces.TryGetValue(qname[..colon],out var uri)) throw new XmlProcessingException("NamespaceBinding");
            return XName.Get(XmlConvert.VerifyNCName(qname[(colon+1)..]),uri);
        }
        return inputs.Select(input=>
        {
            var f=input.Field;
            Require(f.Overflow==null || Enum.IsDefined(f.Overflow.Value) && (!f.Required || f.Overflow==OverflowPolicy.Stop),
                "MappingOverflowPolicy");
            Require(f.FieldId!=Guid.Empty && f.Name is {Length:>0 and <=256} && f.Selector is {Length:>0 and <=512} &&
                f.CountLimit is >=1 and <=1024 && f.ValueLimit is >=1 and <=MaximumValueCharacters && f.Minimum>=0 &&
                f.Maximum>=f.Minimum && f.Maximum<=f.CountLimit && f.Separator.Length<=64 &&
                Enum.IsDefined(f.Text) && Enum.IsDefined(f.Policy) && Enum.IsDefined(f.Type) &&
                (f.Transforms?.Length??0)<=8 && f.Culture.Length<=85 && f.Category?.Length is not >64,"FieldLimits");
            if (f.Category is "gtin" or "mpn" or "sku")
                Require(f.Type==Interpretation.Text && !(f.Transforms??[]).Any(t=>t.Kind is TransformKind.Number or
                    TransformKind.Boolean or TransformKind.Unit),"TextIdentifier");
            _=CultureInfo.GetCultureInfo(f.Culture);
            foreach (var t in f.Transforms??[])
            {
                Require(Enum.IsDefined(t.Kind) && t.Argument.Length<=128 && t.Replacement.Length<=128 &&
                    (t.Kind is not (TransformKind.Replace or TransformKind.Unit or TransformKind.Prefix or TransformKind.Suffix) ||
                    t.Argument.Length>0),"Transform");
                if (t.Kind==TransformKind.Number) _=CultureInfo.GetCultureInfo(t.Argument);
            }
            var parsed=Parse(f.Selector);
            var units=UnitRule.Compile(f,plan.Namespaces,s=>{ _=Parse(s); });
            return new Selector(f,parsed.Steps,parsed.Fallback || units is {RequiresContext:true},parsed.Path,units,input.Owner,input.SkipEmpty);
        }).ToArray();

        (Step[] Steps,bool Fallback,string Path) Parse(string selector)
        {
            var pieces=selector=="." ? [] : selector.Split('/');
            Require(pieces.Length<=16,"SelectorDepth");
            var steps=new List<Step>();
            bool fallback=false;
            string path=plan.RecordPath;
            foreach (var piece in pieces)
            {
                var m=Segment.Match(piece);
                Require(m.Success && m.Length==piece.Length,"UnsupportedSelector");
                bool attr=m.Groups["attr"].Success;
                Require(!steps.Any(s=>s.Attribute) && !(attr && (m.Groups["key"].Success || m.Groups["last"].Success)),"UnsupportedSelector");
                var name=Expand(m.Groups["name"].Value);
                XName? filter=m.Groups["key"].Success ? Expand(m.Groups["key"].Value) : null;
                fallback |= m.Groups["last"].Success || (filter!=null && !m.Groups["attribute"].Success);
                steps.Add(new(name,attr,filter,m.Groups["literal"].Value,m.Groups["attribute"].Success));
                path+=SegmentKey(attr?NodeKind.Attribute:NodeKind.Element,name);
            }
            return (steps.ToArray(),fallback,path);
        }
    }

    private static HashSet<string> CheckCardinality(MappingField f,int count)
    {
        var issues=new HashSet<string>(StringComparer.Ordinal);
        if (f.Required && count==0) issues.Add("RequiredMissing");
        if (count<f.Minimum || count>f.Maximum || (f.Policy==Multiplicity.ExactlyOne && count!=1)) issues.Add("Cardinality");
        return issues;
    }

    internal static FieldValues Interpret(Selector selector,List<SourceValue> raw,List<XObject>? nodes,XElement? record,
        long occurrence,Action<int> retain)
    {
        var f=selector.Field;
        var issues=CheckCardinality(f,raw.Count);
        var originals=new List<string>(raw.Count);
        var values=new List<string>();
        List<UnitProvenance>? proofs=selector.Units!=null?[]:null;
        List<OmittedValue>? omitted=null;
        for (int i=0;i<raw.Count;i++)
        {
            var input=raw[i];
            if (input.Text is not string original)
            {
                AddOmission(i,OverflowStage.Source,input.Length);
                continue;
            }
            bool selected=f.Policy switch
            {
                Multiplicity.First=>i==0, Multiplicity.Last=>i==raw.Count-1,
                Multiplicity.ExactlyOne=>raw.Count==1, _=>true
            };
            if (selected && (!selector.SkipEmpty || !string.IsNullOrWhiteSpace(original)))
            {
                try
                {
                    string? interpreted;
                    if (selector.Units!=null)
                    {
                        var result=selector.Units.Interpret(original,nodes?[i],record,originals.Count,values.Count);
                        proofs!.Add(result.Proof);
                        interpreted=result.Value;
                        if(interpreted==null && result.Proof.Issue is string reason) issues.Add(reason);
                    }
                    else interpreted=TransformValue(f,original,selector.SkipEmpty);
                    if (interpreted!=null)
                    {
                        retain(interpreted.Length);
                        values.Add(interpreted);
                    }
                }
                catch (ValueOverLimit limit)
                {
                    AddOmission(i,OverflowStage.Interpreted,limit.Length);
                    continue;
                }
                catch (Exception e) when (selector.Units==null && e is FormatException or OverflowException)
                { issues.Add("TransformFailed"); }
            }
            originals.Add(original);
        }
        if (f.Policy==Multiplicity.Join && values.Count>0 && selector.Units==null)
        {
            int separators=(values.Count-1)*f.Separator.Length;
            long length=values.Sum(v=>(long)v.Length)+separators;
            if (length>f.ValueLimit)
            {
                AddOmission(0,OverflowStage.Join,length);
                values.Clear();
            }
            else
            {
                retain(separators);
                values=[string.Join(f.Separator,values)];
            }
        }
        return new(f.FieldId,originals.ToArray(),values.ToArray(),issues.ToArray())
            {UnitValues=proofs?.ToArray(),Omitted=omitted?.ToArray()};

        void AddOmission(int ordinal,OverflowStage stage,long length)
        {
            if (f.Overflow!=OverflowPolicy.Omit)
                throw new MappedValueOverflowException(new(f.FieldId,occurrence,ordinal,stage,length));
            retain(24);
            (omitted??=[]).Add(new(ordinal,stage,length));
        }
    }

    private static string? TransformValue(MappingField field,string text,bool skipEmpty)
    {
        foreach (var transform in field.Transforms??[])
        {
            text=transform.Kind switch
            {
                TransformKind.Trim or TransformKind.Upper or TransformKind.Lower or TransformKind.Replace or
                    TransformKind.Prefix or TransformKind.Suffix=>TextTransform(text,transform,field.ValueLimit),
                TransformKind.Number=>Number(text,transform.Argument).ToString(CultureInfo.InvariantCulture),
                TransformKind.Boolean=>bool.Parse(text).ToString().ToLowerInvariant(),
                TransformKind.Unit when text.EndsWith(transform.Argument,StringComparison.Ordinal)=>
                    (Number(text[..^transform.Argument.Length].Trim(),field.Culture)*transform.Factor).ToString(CultureInfo.InvariantCulture)+transform.Replacement,
                _=>throw new FormatException()
            };
            ValueOverLimit.Check(text.Length,field.ValueLimit);
        }
        if (skipEmpty && string.IsNullOrWhiteSpace(text)) return null;
        text=field.Type switch
        {
            Interpretation.Number=>Number(text,field.Culture).ToString(CultureInfo.InvariantCulture),
            Interpretation.Boolean=>bool.Parse(text).ToString().ToLowerInvariant(), _=>text
        };
        ValueOverLimit.Check(text.Length,field.ValueLimit);
        return text;
    }
    internal static string TransformText(MappingField field,string text,Transform transform)
    {
        text=TextTransform(text,transform,field.ValueLimit);
        ValueOverLimit.Check(text.Length,field.ValueLimit);
        return text;
    }

    private static string TextTransform(string text,Transform transform,int limit)=>transform.Kind switch
    {
        TransformKind.Trim=>text.Trim(),TransformKind.Upper=>text.ToUpperInvariant(),
        TransformKind.Lower=>text.ToLowerInvariant(),TransformKind.Replace=>Replace(text,transform,limit),
        TransformKind.Prefix or TransformKind.Suffix=>AddAffix(text,transform,limit),
        _=>throw new XmlProcessingException("UnitConfiguration")
    };
    private static string AddAffix(string text,Transform transform,int limit)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        ValueOverLimit.Check((long)text.Length+transform.Argument.Length,limit);
        return transform.Kind==TransformKind.Prefix?transform.Argument+text:text+transform.Argument;
    }
    private static decimal Number(string v,string culture) => decimal.Parse(v,NumberStyles.Number,CultureInfo.GetCultureInfo(culture));
    private static string Replace(string v,Transform t,int limit)
    {
        if (t.Replacement.Length>t.Argument.Length)
        {
            int count=0,offset=0;
            while ((offset=v.IndexOf(t.Argument,offset,StringComparison.Ordinal))>=0) {count++; offset+=t.Argument.Length;}
            ValueOverLimit.Check(v.Length+(long)count*(t.Replacement.Length-t.Argument.Length),limit);
        }
        return v.Replace(t.Argument,t.Replacement,StringComparison.Ordinal);
    }

    public static IReadOnlyList<RecordProposal> Propose(IReadOnlyList<PathStatistics> paths)
    {
        var parents=paths.Where(p=>p.Path.Kind==NodeKind.Element).ToDictionary(p=>p.Path.Canonical,StringComparer.Ordinal);
        var children=new Dictionary<string,int>();
        foreach (var p in paths.Where(p=>p.Path.Kind is NodeKind.Element or NodeKind.Attribute))
        {
            string segment=SegmentKey(p.Path.Kind,XName.Get(p.Path.LocalName,p.Path.NamespaceUri));
            string parent=p.Path.Canonical[..^segment.Length];
            children[parent]=children.GetValueOrDefault(parent)+1;
        }
        return parents.Values.Where(p=>p.Maximum>1 || p.Path.Canonical==SegmentKey(NodeKind.Element,XName.Get(p.Path.LocalName,p.Path.NamespaceUri)))
            .Select(p=>{
                int child=children.GetValueOrDefault(p.Path.Canonical);
                double presence=(double)p.ParentsContaining/p.ParentCount;
                double regular=(double)p.Minimum/p.Maximum;
                double score=p.Maximum>1 ? Math.Min(.99,.35+Math.Min(.2,Math.Log2(p.Occurrences+1)/30)+
                    .12*presence+.08*regular+Math.Min(.2,child*.05)) : .25;
                return new RecordProposal(p.Path.Canonical,score,FormattableString.Invariant($"occurrences={p.Occurrences}, range/parent={p.Minimum}..{p.Maximum}, presence={presence:F2}, child paths={child}"));
            }).OrderByDescending(p=>p.Confidence).ThenBy(p=>p.Path,StringComparer.Ordinal).ToArray();
    }
}
