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
public sealed record DimensionSplit(string Separator,DimensionAxis[] Order,int Index,DimensionUnits Units)
{
    public const int SeparatorLimit = 32;
    public static bool ValidSeparator(string? value)
    {
        if (value is not { Length: > 0 and <= SeparatorLimit } || value.Any(char.IsControl)) return false;
        try { XmlConvert.VerifyXmlChars(value); return true; }
        catch (XmlException) { return false; }
    }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UnitNormalization(UnitTarget Target,UnitSource[] Sources,ManualUnit? Fixed=null,
    ManualUnit? Default=null,ManualUnit? Override=null,DimensionSplit? Split=null,int? RoundDigits=null,bool NonNegative=true)
{
    public const int InterpretationVersion=2;
}

public sealed record InlineUnitChange(string? Original,string? Transformed);

// Ordinals are zero-based offsets into the raw and interpreted arrays of this field in one record.
public sealed record UnitProvenance(int OriginalIndex,int? ResultIndex,string[] Declared,string? SourceUnit,
    UnitOrigin Origin,string TargetUnit,string? Component,UnitSourceKind? DeclarationSource=null,
    string? Issue=null,bool Rounded=false)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public int InterpretationVersion {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? RecognizedUnit {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public InlineUnitChange? InlineChange {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public DimensionAxis? ComponentAxis {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public DimensionAxis? IssueAxis {get;init;}
}

internal sealed class UnitRule
{
    private sealed record Rule(UnitSource Source,XPathExpression? Expression);
    private readonly record struct Declaration(UnitSourceKind Kind,string? Text,string? Additional=null,string? Issue=null);
    private readonly record struct Part(string Number,string? Inline,InlineUnitChange? Change,bool UnsafeChange);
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
            (field.Transforms??[]).All(t=>t.Kind is TransformKind.Trim or TransformKind.Replace or TransformKind.Upper or
                TransformKind.Lower or TransformKind.Prefix or TransformKind.Suffix),
            "UnitConfiguration");
        MappingRules.Require(config.Fixed==null || config.Sources.Length==0 && config.Default==null && config.Override==null,"UnitConfiguration");
        MappingRules.Require(config.Default==null || config.Override==null,"UnitConfiguration");
        MappingRules.Require(config.Fixed!=null || config.Override!=null || config.Sources.Length>0 || config.Default!=null,"UnitConfiguration");
        foreach(var manual in new[]{config.Fixed,config.Default,config.Override}.OfType<ManualUnit>())
            MappingRules.Require(PhysicalUnits.Find(manual.UnitId)?.Quantity==config.Target.Quantity,"UnitIncompatible");
        if(config.Split is { } split)
            MappingRules.Require(config.Target.Quantity==PhysicalQuantity.Length &&
                DimensionSplit.ValidSeparator(split.Separator) && split.Order is {Length:>=2 and <=3} &&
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
        var split=config.Split;
        var parts=split==null?[original]:original.Split(split.Separator,split.Order.Length+1,StringSplitOptions.None);
        if(split!=null)
        {
            if(parts.Length!=split.Order.Length) return (null,Proof() with {Issue="UnitDimensionCount"});
            int blank=Array.FindIndex(parts,string.IsNullOrWhiteSpace);
            if(blank>=0) return (null,Proof() with {Issue="UnitDimensionCount",IssueAxis=split.Order[blank]});
        }

        var input=parts.Select(Prepare).ToArray();
        bool shared=split?.Units==DimensionUnits.Shared;
        if(shared && (inline || config.Override!=null))
        {
            for(int i=0;i<input.Length-1;i++)
            {
                if(input[i].Inline==null && input[i].Change?.Transformed==null) continue;
                return (null,Proof() with
                {
                    Component=Sample(parts[i],128),ComponentAxis=split!.Order[i],IssueAxis=split.Order[i],
                    Declared=input[i].Inline is {} extra?[Sample(extra,96)]:[],
                    InlineChange=input[i].Change,Issue="UnitDimensionSharing"
                });
            }
        }

        int selected=split?.Index??0;
        var declarations=ReadDeclarations(node as XElement??(node as XAttribute)?.Parent,record);
        (string? Value,UnitProvenance Proof) choice=(null,Proof());
        UnitProvenance? warning=null;
        for(int i=0;i<input.Length;i++)
        {
            var suffix=input[shared?input.Length-1:i];
            var axis=split?.Order[i];
            var outcome=Evaluate(input[i],suffix,declarations,Proof() with
            {
                Component=axis.HasValue?Sample(parts[i],128):null,ComponentAxis=axis,
                InlineChange=input[i].Change??suffix.Change
            },shared?split!.Order[^1]:axis,resultIndex);
            if(outcome.Value==null)
            {
                if(shared && outcome.Proof.IssueAxis!=axis)
                    outcome.Proof=outcome.Proof with {Component=Sample(parts[^1],128),ComponentAxis=outcome.Proof.IssueAxis};
                return outcome;
            }
            if(i==selected) choice=outcome;
            if(outcome.Proof.Issue!=null) warning??=outcome.Proof;
        }
        if(choice.Proof.Issue==null && warning!=null)
            choice.Proof=choice.Proof with {Issue=warning.Issue,IssueAxis=warning.IssueAxis};
        return choice;

        UnitProvenance Proof()=>new(originalIndex,null,[],null,UnitOrigin.Undetermined,config.Target.UnitId,null)
            {InterpretationVersion=UnitNormalization.InterpretationVersion};
    }

    private (string? Value,UnitProvenance Proof) Evaluate(Part part,Part suffix,Declaration[] sources,UnitProvenance proof,
        DimensionAxis? suffixAxis,int resultIndex)
    {
        var declared=new List<string>(8);
        PhysicalUnit? recognized=null;
        PhysicalUnit? changedInline=null;
        bool conflict=false;
        UnitSourceKind? primary=null;
        string? problem=null;
        var issueAxis=proof.ComponentAxis;
        if(part.UnsafeChange || suffix.UnsafeChange)
        {
            problem="UnitDeclarationTransformed";
            if(!part.UnsafeChange) issueAxis=suffixAxis;
        }

        foreach(var source in sources)
        {
            if(source.Kind==UnitSourceKind.Inline)
            {
                if(suffix.Inline!=null) Declare(suffix.Inline,source.Kind);
                continue;
            }
            problem??=source.Issue;
            if(source.Text!=null) Declare(source.Text,source.Kind);
            if(source.Additional!=null) Remember(source.Additional);
        }
        // A removed declaration cannot turn into a missing one even with the Inline source disabled.
        if(!inline && suffix.Inline!=null)
        {
            if(config.Override!=null) Declare(suffix.Inline,UnitSourceKind.Inline);
            else if(suffix.UnsafeChange)
            {
                Remember(suffix.Inline);
                if(suffix.Inline.Length<=96) changedInline=PhysicalUnits.Resolve(suffix.Inline);
            }
        }
        if(conflict) problem??="UnitConflict";
        proof=proof with
        {
            Declared=declared.ToArray(),DeclarationSource=primary,
            RecognizedUnit=conflict || problem=="UnitAmbiguous"?null:(recognized??changedInline)?.Id
        };
        try
        {
            if(problem!=null && config.Override==null) throw new XmlProcessingException(problem);
            var number=PhysicalUnits.Parse(part.Number,culture);
            MappingRules.Require(!config.NonNegative || number.Coefficient.Sign>=0,"UnitNegative");
            var (used,origin)=config.Override is {} over?(over.UnitId,over.Verified?UnitOrigin.OverrideVerified:UnitOrigin.OverrideAssumed):
                config.Fixed is {} fixedUnit?(fixedUnit.UnitId,fixedUnit.Verified?UnitOrigin.ManualVerified:UnitOrigin.ManualAssumed):
                recognized!=null?(recognized.Id,UnitOrigin.Declared):
                config.Default is {} fallback?(fallback.UnitId,fallback.Verified?UnitOrigin.DefaultVerified:UnitOrigin.DefaultAssumed):
                throw new XmlProcessingException("UnitMissing");
            proof=proof with {SourceUnit=used,Origin=origin};
            string result=PhysicalUnits.Convert(number,Factors[used],target,config.RoundDigits,out bool rounded);
            ValueOverLimit.Check(result.Length,field.ValueLimit);
            return (result,proof with {ResultIndex=resultIndex,Rounded=rounded,Issue=problem,IssueAxis=problem==null?null:issueAxis});
        }
        catch(XmlProcessingException error) when(error.Code.StartsWith("Unit",StringComparison.Ordinal))
        {
            return (null,proof with {Issue=error.Code,IssueAxis=error.Code==problem?issueAxis:proof.ComponentAxis});
        }

        void Remember(string text)
        {
            if(declared.Count==8) return;
            string sample=Sample(text,96);
            if(!declared.Contains(sample,StringComparer.Ordinal)) declared.Add(sample);
        }

        void Declare(string text,UnitSourceKind kind)
        {
            Remember(text);
            string symbol=text.Trim();
            if(symbol.Length==0) {problem??="UnitEmpty";return;}
            var unit=symbol.Length<=96?PhysicalUnits.Resolve(symbol):null;
            if(unit==null) {problem??="UnitUnknown";return;}
            if(recognized!=null && recognized.Id!=unit.Id) conflict=true;
            recognized??=unit;
            primary??=kind;
            if(unit.Quantity!=config.Target.Quantity) problem??="UnitIncompatible";
        }
    }

    private Declaration[] ReadDeclarations(XElement? context,XElement? record)
    {
        var declarations=new Declaration[rules.Length];
        for(int i=0;i<rules.Length;i++)
        {
            var rule=rules[i];
            var kind=rule.Source.Kind;
            declarations[i]=new(kind,null);
            switch(kind)
            {
                case UnitSourceKind.Inline:
                    break;
                case UnitSourceKind.ElementName:
                    if(context!.Name.LocalName.EndsWith(rule.Source.Selector,StringComparison.Ordinal))
                        declarations[i]=new(kind,PhysicalUnits.Find(rule.Source.UnitId)!.Symbol);
                    break;
                default:
                    XElement? anchor=kind==UnitSourceKind.Record?record:context;
                    for(int level=0;level<rule.Source.Ancestors && anchor!=null;level++)
                        anchor=ReferenceEquals(anchor,record)?null:anchor.Parent;
                    if(anchor==null) {declarations[i]=new(kind,null,Issue:"UnitContextOutsideRecord");break;}
                    var values=anchor.CreateNavigator().Select(rule.Expression!);
                    if(!values.MoveNext()) break;
                    string first=values.Current!.Value;
                    declarations[i]=values.MoveNext()?new(kind,first,values.Current!.Value,"UnitAmbiguous"):new(kind,first);
                    break;
            }
        }
        return declarations;
    }

    private Part Prepare(string original)
    {
        string text=original;
        var (_,before)=SplitSuffix(text.Trim());
        foreach(var operation in field.Transforms??[])
        {
            if(operation.Kind is TransformKind.Upper or TransformKind.Lower && SplitSuffix(text.TrimStart()).Suffix is {} suffix)
                text=MappingRules.TransformText(field,text[..^suffix.Length],operation)+suffix;
            else text=MappingRules.TransformText(field,text,operation);
            ValueOverLimit.Check(text.Length,field.ValueLimit);
        }

        var (magnitude,after)=SplitSuffix(text.Trim());
        bool changed=!string.Equals(before,after,StringComparison.Ordinal);
        var change=changed?new InlineUnitChange(before==null?null:Sample(before,96),after==null?null:Sample(after,96)):null;
        bool unsafeChange=changed && (before==null || after==null ||
            before.Length>96 || after.Length>96 || PhysicalUnits.Resolve(before) is not {} registered ||
            PhysicalUnits.Resolve(after)?.Id!=registered.Id);
        return new(inline || config.Override!=null?magnitude:text,before,change,unsafeChange);
    }

    private static string Sample(string value,int maximum)
    {
        string text=value.Trim();
        if(text.Length<=maximum) return text;
        int end=char.IsHighSurrogate(text[maximum-2])?maximum-2:maximum-1;
        return text[..end]+"…";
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
