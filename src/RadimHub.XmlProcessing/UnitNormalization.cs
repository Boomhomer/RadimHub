using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using System.Text.Json.Serialization;

namespace RadimHub.XmlProcessing;

public enum UnitSourceKind { Inline, ValueContext, Ancestor, Record, ElementName }
public enum UnitOrigin { Undetermined, Declared, ManualVerified, ManualAssumed, DefaultVerified, DefaultAssumed, OverrideVerified, OverrideAssumed }
public enum DimensionAxis { Height, Width, Depth }
public enum DimensionUnits { Shared, PerComponent }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ManualUnit(string UnitId,bool Verified=false);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UnitSource(UnitSourceKind Kind,string Selector="",int Ancestors=0,string? UnitId=null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DimensionSplit(string Separator,DimensionAxis[] Order,int Index,DimensionUnits Units);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UnitNormalization(UnitTarget Target,UnitSource[] Sources,ManualUnit? Fixed=null,
    ManualUnit? Default=null,ManualUnit? Override=null,DimensionSplit? Split=null,int? RoundDigits=null,bool NonNegative=true);

// Ordinals are zero-based offsets into the raw and interpreted arrays of this field in one record.
public sealed record UnitProvenance(int OriginalIndex,int? ResultIndex,string[] Declared,string? SourceUnit,
    UnitOrigin Origin,string TargetUnit,string? Component,UnitSourceKind? DeclarationSource=null,
    string? Issue=null,bool Rounded=false);

internal sealed class UnitRule
{
    private sealed record Rule(UnitSource Source,XPathExpression? Expression);
    private static readonly IReadOnlyDictionary<string,PhysicalUnits.Exact> Factors=
        PhysicalUnits.All.ToDictionary(u=>u.Id,PhysicalUnits.Factor,StringComparer.Ordinal);
    private readonly MappingField field;
    private readonly UnitNormalization config;
    private readonly Rule[] rules;
    private readonly NumberFormatInfo culture;
    private readonly PhysicalUnits.Exact target;
    private readonly bool inline;
    internal bool RequiresContext=>rules.Any(r=>r.Source.Kind!=UnitSourceKind.Inline);

    private UnitRule(MappingField field,UnitNormalization config,Rule[] rules)
    {
        this.field=field;this.config=config;this.rules=rules;
        culture=CultureInfo.GetCultureInfo(field.Culture).NumberFormat;
        target=Factors[config.Target.UnitId];
        inline=rules.Any(r=>r.Source.Kind==UnitSourceKind.Inline);
    }

    internal static UnitRule? Compile(MappingField field,IReadOnlyDictionary<string,string> prefixes,Action<string> validateSelector)
    {
        if(field.Normalization is not { } config) return null;
        MappingRules.Require(field.Type==Interpretation.Number && field.Policy!=Multiplicity.Join &&
            config.Target!=null && PhysicalUnits.IsValid(config.Target) &&
            config.Sources is {Length:<=8} && config.Sources.Distinct().Count()==config.Sources.Length &&
            config.RoundDigits is null or >=0 and <=28 &&
            (field.Transforms??[]).All(t=>t.Kind is TransformKind.Trim or TransformKind.Replace or TransformKind.Upper or TransformKind.Lower),
            "UnitConfiguration");
        MappingRules.Require(config.Fixed==null || config.Sources.Length==0 && config.Default==null && config.Override==null,"UnitConfiguration");
        MappingRules.Require(config.Default==null || config.Override==null,"UnitConfiguration");
        MappingRules.Require(config.Fixed!=null || config.Override!=null || config.Sources.Length>0 || config.Default!=null,"UnitConfiguration");
        foreach(var manual in new[]{config.Fixed,config.Default,config.Override}.OfType<ManualUnit>())
            MappingRules.Require(PhysicalUnits.Find(manual.UnitId)?.Quantity==config.Target.Quantity,"UnitIncompatible");
        if(config.Split is { } split)
            MappingRules.Require(config.Target.Quantity==PhysicalQuantity.Length &&
                split.Separator is "x" or "×" or ";" && split.Order is {Length:>=2 and <=3} &&
                split.Order.All(Enum.IsDefined) && split.Order.Distinct().Count()==split.Order.Length &&
                split.Index>=0 && split.Index<split.Order.Length && Enum.IsDefined(split.Units),"UnitDimensionsConfiguration");
        var namespaces=new XmlNamespaceManager(new NameTable());
        foreach(var (name,uri) in prefixes) namespaces.AddNamespace(name,uri);
        return new(field,config,config.Sources.Select(CompileSource).ToArray());

        Rule CompileSource(UnitSource source)
        {
            MappingRules.Require(source!=null && Enum.IsDefined(source.Kind) && source.Selector is {Length:<=512},"UnitConfiguration");
            switch(source!.Kind)
            {
                case UnitSourceKind.Inline:
                    MappingRules.Require(source.Selector.Length==0 && source.Ancestors==0 && source.UnitId==null,"UnitConfiguration");
                    return new(source,null);
                case UnitSourceKind.ElementName:
                    MappingRules.Require(source.Selector.Length is >=2 and <=48 && source.Selector[0]=='_' &&
                        source.Selector.All(c=>char.IsAsciiLetterOrDigit(c) || c=='_') && source.Ancestors==0 &&
                        PhysicalUnits.Find(source.UnitId)?.Quantity==config.Target.Quantity,"UnitNameRule");
                    return new(source,null);
                default:
                    MappingRules.Require(source.UnitId==null && (source.Kind==UnitSourceKind.Ancestor
                        ?source.Ancestors is >=1 and <=16:source.Ancestors==0),"UnitConfiguration");
                    validateSelector(source.Selector);
                    return new(source,XPathExpression.Compile(source.Selector,namespaces));
            }
        }
    }

    internal (string? Value,UnitProvenance Proof) Interpret(string original,XObject? node,XElement? record,int originalIndex,int resultIndex)
    {
        var declared=new List<string>(rules.Length);
        var matches=new List<(PhysicalUnit Unit,UnitSourceKind Kind)>(rules.Length);
        string? problem=null,component=null,sourceId=null;
        UnitOrigin origin=UnitOrigin.Undetermined;
        UnitSourceKind? primary=null;
        try
        {
            var parts=Components(original,out var inlineUnits,out component);
            var context=node as XElement??(node as XAttribute)?.Parent;
            foreach(var rule in rules)
            {
                var kind=rule.Source.Kind;
                switch(kind)
                {
                    case UnitSourceKind.Inline:
                        if(inlineUnits[0]!=null) Declare(inlineUnits[0]!,kind);
                        break;
                    case UnitSourceKind.ElementName:
                        if(context!.Name.LocalName.EndsWith(rule.Source.Selector,StringComparison.Ordinal))
                            Declare(PhysicalUnits.Find(rule.Source.UnitId)!.Symbol,kind);
                        break;
                    default:
                        XElement? anchor=kind==UnitSourceKind.Record?record:context;
                        for(int i=0;i<rule.Source.Ancestors && anchor!=null;i++)
                            anchor=ReferenceEquals(anchor,record)?null:anchor.Parent;
                        if(anchor==null) { problem??="UnitContextOutsideRecord"; break; }
                        var values=anchor.CreateNavigator().Select(rule.Expression!);
                        if(values.MoveNext())
                        {
                            Declare(values.Current!.Value,kind);
                            if(values.MoveNext())
                            {
                                Remember(values.Current!.Value);
                                problem="UnitAmbiguous";
                            }
                        }
                        break;
                }
            }
            if(matches.Select(m=>m.Unit.Id).Distinct().Skip(1).Any()) problem??="UnitConflict";
            if(config.Override is { } over)
            {
                sourceId=over.UnitId;
                origin=over.Verified?UnitOrigin.OverrideVerified:UnitOrigin.OverrideAssumed;
                primary=matches.Count==0?null:matches[0].Kind;
            }
            else if(config.Fixed is { } fixedUnit)
            {
                sourceId=fixedUnit.UnitId;
                origin=fixedUnit.Verified?UnitOrigin.ManualVerified:UnitOrigin.ManualAssumed;
            }
            else
            {
                if(problem!=null) throw new XmlProcessingException(problem);
                if(matches.Count>0)
                {
                    sourceId=matches[0].Unit.Id;
                    primary=matches[0].Kind;
                    origin=UnitOrigin.Declared;
                }
                else if(config.Default is { } assumed)
                {
                    sourceId=assumed.UnitId;
                    origin=assumed.Verified?UnitOrigin.DefaultVerified:UnitOrigin.DefaultAssumed;
                }
                else
                {
                    _=PhysicalUnits.Parse(parts[0],culture);
                    throw new XmlProcessingException("UnitMissing");
                }
            }
            var number=PhysicalUnits.Parse(parts[0],culture);
            MappingRules.Require(!config.NonNegative || number.Coefficient.Sign>=0,"UnitNegative");
            if(config.Split is { } split)
            {
                for(int i=1;i<parts.Length;i++)
                {
                    var other=PhysicalUnits.Parse(parts[i],culture);
                    MappingRules.Require(!config.NonNegative || other.Coefficient.Sign>=0,"UnitNegative");
                    if(split.Units==DimensionUnits.PerComponent && inlineUnits[i] is { } symbol && config.Override==null)
                    {
                        var recognized=PhysicalUnits.Resolve(symbol);
                        MappingRules.Require(recognized!=null,"UnitUnknown");
                        MappingRules.Require(recognized!.Quantity==config.Target.Quantity,"UnitIncompatible");
                    }
                }
            }
            string result=PhysicalUnits.Convert(number,Factors[sourceId],target,config.RoundDigits,out bool rounded);
            MappingRules.Require(result.Length<=field.ValueLimit,"MappedValueLimit");
            return (result,new(originalIndex,resultIndex,declared.ToArray(),sourceId,origin,config.Target.UnitId,component,primary,problem,rounded));
        }
        catch(XmlProcessingException error) when(error.Code.StartsWith("Unit",StringComparison.Ordinal))
        {
            return (null,new(originalIndex,null,declared.ToArray(),sourceId,origin,config.Target.UnitId,component,primary,error.Code));
        }

        void Remember(string value)
        {
            if(declared.Count>=8) return;
            string sample=value.Trim();
            if(sample.Length>96)
            {
                int end=char.IsHighSurrogate(sample[94])?94:95;
                sample=sample[..end]+"…";
            }
            if(!declared.Contains(sample,StringComparer.Ordinal)) declared.Add(sample);
        }

        void Declare(string value,UnitSourceKind kind)
        {
            Remember(value);
            string normalized=value.Trim();
            if(normalized.Length==0) { problem??="UnitEmpty"; return; }
            var unit=normalized.Length<=96?PhysicalUnits.Resolve(normalized):null;
            if(unit==null) problem??="UnitUnknown";
            else if(unit.Quantity!=config.Target.Quantity) problem??="UnitIncompatible";
            else matches.Add((unit,kind));
        }
    }

    private string[] Components(string original,out string?[] declarations,out string? component)
    {
        component=null;
        var split=config.Split;
        var parts=split==null?[original]:original.Split(split.Separator,split.Order.Length+1,StringSplitOptions.None);
        MappingRules.Require(split==null || parts.Length==split.Order.Length && parts.All(s=>!string.IsNullOrWhiteSpace(s)),"UnitDimensionCount");
        var values=new string[parts.Length];
        declarations=new string?[parts.Length];
        for(int i=0;i<parts.Length;i++)
        {
            string text=MappingRules.TransformText(field,parts[i]).Trim();
            MappingRules.Require(text.Length>0,"UnitNumberEmpty");
            (values[i],declarations[i])=inline?SplitSuffix(text):(text,null);
        }
        if(split!=null)
        {
            component=parts[split.Index].Trim();
            if(component.Length>128)
            {
                int end=char.IsHighSurrogate(component[126])?126:127;
                component=component[..end]+"…";
            }
            if(split.Units==DimensionUnits.Shared)
            {
                MappingRules.Require(declarations.Take(declarations.Length-1).All(d=>d==null),"UnitDimensionSharing");
                declarations[split.Index]=declarations[^1];
            }
            (values[0],values[split.Index])=(values[split.Index],values[0]);
            (declarations[0],declarations[split.Index])=(declarations[split.Index],declarations[0]);
        }
        return values;
    }

    private (string Number,string? Suffix) SplitSuffix(string text)
    {
        int i=0;
        if(text.StartsWith(culture.NegativeSign,StringComparison.Ordinal)) i=culture.NegativeSign.Length;
        else if(text.StartsWith(culture.PositiveSign,StringComparison.Ordinal)) i=culture.PositiveSign.Length;
        while(i<text.Length)
        {
            if(char.IsAsciiDigit(text[i]) || char.IsWhiteSpace(text[i]) || text[i] is '.' or ',') { i++; continue; }
            int length=0;
            if(text.AsSpan(i).StartsWith(culture.NumberDecimalSeparator,StringComparison.Ordinal)) length=culture.NumberDecimalSeparator.Length;
            else if(culture.NumberGroupSeparator.Length>0 && text.AsSpan(i).StartsWith(culture.NumberGroupSeparator,StringComparison.Ordinal))
                length=culture.NumberGroupSeparator.Length;
            if(length==0) break;
            i+=length;
        }
        return i==0?(text,null):(text[..i],i<text.Length?text[i..]:null);
    }
}
