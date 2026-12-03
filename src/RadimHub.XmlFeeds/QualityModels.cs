using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public enum QualityKind { Required, NonBlank, MinLength, MaxLength, Allowed, Forbidden, Range, Format, Relation, Unique, Gallery }
public enum QualityFormat { Identifier, Gtin, Kn8, Country, Currency, Url, Number }
public enum QualityOperator { Equal, NotEqual, Less, LessOrEqual, Greater, GreaterOrEqual }
public enum QualitySign { Any, NonNegative, Positive }
public enum QualitySeverity { Error, Warning, Information }
public enum QualityCertainty { Proven, Conditional, Unavailable }
public enum QualityFieldCoverage { Indexed, Unmapped, Unindexed, DifferentMeaning }
public enum DuplicateKind { WithinFeed, AcrossFeeds }
public enum QualityDimension { Feed, Rule, Field, Severity, Coverage }
[Flags]
public enum QualityValueCoverage { Complete=0, Truncated=1, Omitted=2, Unknown=4, Missing=8, Empty=16, IndexOmission=32 }

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QualityRule(Guid Id,string Name,QualityKind Kind,Guid[] Fields,QualitySeverity Severity=QualitySeverity.Warning,
    bool Enabled=true,bool Raw=false,bool ReportUnavailable=true,bool AllowHistorical=false,bool AllowAssumed=false,
    bool RequireValue=false,bool NoEdgeSpace=false,int? Length=null,int? MaxOccurrences=null,string[]? Values=null,
    QualityFormat Format=QualityFormat.Identifier,int[]? GtinLengths=null,QualitySign Sign=QualitySign.Any,decimal? Min=null,
    decimal? Max=null,bool Integer=false,int? DecimalPlaces=null,QualityOperator Operator=QualityOperator.GreaterOrEqual,
    ComparisonPriceContext? Price=null,ComparisonPriceContext? OtherPrice=null,string? CodeListVersion=null,bool Preset=false);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QualityConfiguration(int Version,QualityRule[] Rules)
{
    public const int DocumentLimit=128*1024;

    public static QualityConfiguration Read(string json)
    {
        if(Encoding.UTF8.GetByteCount(json)>DocumentLimit) throw new InvalidDataException("QualityConfigurationSize");
        var value=JsonSerializer.Deserialize<QualityConfiguration>(json)??throw new InvalidDataException("QualityConfiguration");
        value.Validate();
        return value;
    }

    public string Write()
    {
        Validate();
        string json=JsonSerializer.Serialize(this);
        if(Encoding.UTF8.GetByteCount(json)>DocumentLimit) throw new InvalidDataException("QualityConfigurationSize");
        return json;
    }

    public void Validate()
    {
        if(Version!=1 || Rules is not {Length:<=128} || Rules.Any(r=>r==null || !QualityPresets.SafeShape(r)) ||
            Rules.Select(r=>r.Id).Distinct().Count()!=Rules.Length) throw new InvalidDataException("QualityConfiguration");
    }
}

public sealed record QualityRequest(FeedScope Scope,Guid[] Identity,QualityRule[] Rules,bool DuplicateAnalysis=false,
    bool IgnoreCase=false,bool TrimIdentity=false,ComparisonPriceContext? Price=null);
public sealed record QualitySource(Guid Feed,string Name,SearchOrigin? Origin,IReadOnlyDictionary<Guid,QualityFieldCoverage> Fields,
    bool Searchable,bool Older,bool Candidate,bool Review,long Records=0,bool Exhausted=false,long MissingKey=0,long AmbiguousKey=0,
    long RepeatedIdentifier=0,long LimitedKey=0)
{
    public long OmittedKey { get; init; }
}
public sealed record QualitySummary(int Feeds,int ReadFeeds,long Records,int Rules,long Evaluated,long Errors,long Warnings,
    long Information,long Conditional,long Unavailable,long AffectedRecords,long WithinGroups,long CrossGroups,string? InputLimit,string? ResultLimit,
    QualityFindingCounts? Availability=null,bool FindingsLowerBound=false);
public sealed record QualityFindingCounts(long Known,long Stored,long Unavailable,long StoredUnavailable,long HiddenUnavailable)
{
    public long Omitted=>Known-Stored;
    public long OmittedUnavailable=>Unavailable-StoredUnavailable-HiddenUnavailable;
}
public sealed record QualityAggregate(QualityDimension Dimension,string Key,Guid? Field,string Label,long Evaluated,long Passed,long Findings,
    long Conditional,long Unavailable,QualityFindingCounts? Availability=null,bool FindingsLowerBound=false);
public sealed record QualityQuery(Guid? Feed=null,Guid? Rule=null,QualitySeverity? Severity=null,Guid? Field=null,
    QualityCertainty? Certainty=null,string? Identity=null);
public sealed record QualityRecord(SearchRecord Record,string Path,long Occurrence,string? Identity,string[] OriginalIdentifiers,
    QualityValueCoverage IdentifierCoverage=QualityValueCoverage.Complete)
{
    public RadimHub.XmlProcessing.IndexedOmission[]? IdentifierOmissions { get; init; }
}
public sealed record QualityRecordMember(long Cursor,string FeedName,QualityRecord Record);
public sealed record QualityFinding(long Cursor,Guid Rule,string RuleName,QualitySeverity Severity,QualityCertainty Certainty,
    Guid Feed,Guid Field,QualityRecord? Record,string? Identity,string Code,string[] Original,string[] Interpreted,long? Group=null,
    string? Expected=null,string[]? Context=null,Guid[]? Fields=null,
    QualityValueCoverage OriginalCoverage=QualityValueCoverage.Complete,QualityValueCoverage InterpretedCoverage=QualityValueCoverage.Complete)
{
    public RadimHub.XmlProcessing.IndexedOmission[]? OriginalOmissions { get; init; }
    public RadimHub.XmlProcessing.IndexedOmission[]? InterpretedOmissions { get; init; }
}
public sealed record QualityGroup(long Cursor,Guid? Rule,DuplicateKind Kind,string Identity,Guid? Feed,long Records,int Feeds,bool Complete);
public sealed record QualityPage<T>(IReadOnlyList<T> Rows,long? Next,long? Available=null);

public static class QualityPresets
{
    public static QualityConfiguration Create(SemanticSchema schema)
    {
        var source=schema.Fields.Where(f=>!f.Archived).ToDictionary(x=>x.Key,StringComparer.Ordinal);
        var rules=new List<QualityRule>();
        Rule("gtin","GTIN · délka, číslice a kontrolní číslice",QualityKind.Format,QualitySeverity.Error,["gtin"],r=>r with
            {Raw=true,Format=QualityFormat.Gtin,RequireValue=true,NoEdgeSpace=true,MaxOccurrences=1});
        Rule("name","Název produktu",QualityKind.NonBlank,QualitySeverity.Warning,["name"]);
        Rule("brand","Značka",QualityKind.NonBlank,QualitySeverity.Warning,["brand"]);
        Rule("mpn","Kód výrobce",QualityKind.Format,QualitySeverity.Warning,["mpn"],r=>r with
            {Raw=true,RequireValue=true,Format=QualityFormat.Identifier,Length=128,MaxOccurrences=1},enabled:false);
        foreach(var (key,label) in new (string,string)[]
        {
            ("net_height","Výška netto"),("net_width","Šířka netto"),("net_depth","Hloubka netto"),("net_weight","Hmotnost netto"),
            ("gross_height","Výška brutto"),("gross_width","Šířka brutto"),("gross_depth","Hloubka brutto"),("gross_weight","Hmotnost brutto")
        }) Rule(key,label+" · kladná hodnota",QualityKind.Range,QualitySeverity.Warning,[key],r=>r with {RequireValue=true,Sign=QualitySign.Positive});
        Rule("weight-relation","Hmotnost brutto alespoň jako netto",QualityKind.Relation,QualitySeverity.Error,["gross_weight","net_weight"]);
        Rule("weight-equal","Shodná hmotnost netto a brutto",QualityKind.Relation,QualitySeverity.Warning,["gross_weight","net_weight"],
            r=>r with {Operator=QualityOperator.NotEqual},enabled:false);
        foreach(string axis in new[]{"height","width","depth"})
            Rule("axis-"+axis,"Rozměr brutto a netto · "+(axis is "height"?"výška":axis is "width"?"šířka":"hloubka"),QualityKind.Relation,QualitySeverity.Warning,
                ["gross_"+axis,"net_"+axis]);
        foreach(var (key,label) in new[]{("purchase_price","Nákupní cena"),("sale_price","Prodejní cena"),("retail_price","DMOC")})
            Rule(key,label+" · platná nezáporná cena",QualityKind.Range,QualitySeverity.Error,[key],r=>r with
                {RequireValue=key=="purchase_price",Sign=QualitySign.NonNegative},enabled:key=="purchase_price");
        Rule("currency","Měna · tři velká ASCII písmena",QualityKind.Format,QualitySeverity.Warning,["currency"],r=>r with {Format=QualityFormat.Currency,RequireValue=true});
        Rule("margin","Prodejní cena vůči nákupní",QualityKind.Relation,QualitySeverity.Warning,["sale_price","purchase_price"],enabled:false);
        Rule("retail-relation","DMOC vůči prodejní ceně",QualityKind.Relation,QualitySeverity.Warning,["retail_price","sale_price"],enabled:false);
        Rule("kn8","TARIC / KN · pracovní formát KN8",QualityKind.Format,QualitySeverity.Warning,["taric"],r=>r with {Raw=true,Format=QualityFormat.Kn8});
        Rule("origin","Země původu · formát alpha-2",QualityKind.Format,QualitySeverity.Warning,["origin"],r=>r with {Format=QualityFormat.Country});
        Rule("energy","Energetická třída · vlastní seznam",QualityKind.Allowed,QualitySeverity.Warning,["energy_class"],enabled:false);
        Rule("image","Hlavní obrázek · adresa",QualityKind.Format,QualitySeverity.Warning,["image"],r=>r with {Format=QualityFormat.Url,RequireValue=true});
        Rule("gallery","Galerie · adresy a opakování",QualityKind.Gallery,QualitySeverity.Warning,["gallery"],r=>r with {RequireValue=true});
        return new(1,rules.ToArray());

        void Rule(string key,string label,QualityKind kind,QualitySeverity severity,string[] names,Func<QualityRule,QualityRule>? configure=null,bool enabled=true)
        {
            if(names.Any(n=>!source.ContainsKey(n))) return;
            var id=new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("RadimHub.Quality.1."+key)).AsSpan(0,16));
            var rule=new QualityRule(id,label,kind,names.Select(n=>source[n].Id).ToArray(),severity,enabled,Preset:true);
            rules.Add(configure?.Invoke(rule)??rule);
        }
    }

    public static string? Invalid(QualityRule rule,SemanticSchema? schema=null)
    {
        if(!SafeShape(rule) || string.IsNullOrWhiteSpace(rule.Name) ||
            !Enum.IsDefined(rule.Kind) || !Enum.IsDefined(rule.Severity) || !Enum.IsDefined(rule.Format) ||
            !Enum.IsDefined(rule.Sign) || !Enum.IsDefined(rule.Operator) || rule.Fields is not {Length:>=1 and <=4} ||
            rule.Fields.Contains(Guid.Empty) || rule.Fields.Distinct().Count()!=rule.Fields.Length ||
            rule.Kind==QualityKind.Relation && rule.Fields.Length!=2 || rule.Kind is not (QualityKind.Unique or QualityKind.Relation) && rule.Fields.Length!=1 ||
            rule.Kind==QualityKind.Unique && !rule.Raw ||
            rule.Length is <1 or >4096 || rule.MaxOccurrences is <1 or >32 || rule.DecimalPlaces is <0 or >28 || rule.Min>rule.Max ||
            rule.Kind is QualityKind.MinLength or QualityKind.MaxLength && rule.Length==null ||
            rule.GtinLengths is {Length:>4} || rule.GtinLengths?.Any(n=>n is not (8 or 12 or 13 or 14))==true ||
            rule.Values is {Length:>256} || rule.Values?.Any(v=>v is not {Length:>0 and <=256} || v.Any(char.IsControl))==true ||
            rule.Enabled && rule.Kind is QualityKind.Allowed or QualityKind.Forbidden && rule.Values is not {Length:>0} ||
            rule.Kind==QualityKind.Format && rule.Format==QualityFormat.Country && rule.Values is {Length:>0} &&
                string.IsNullOrWhiteSpace(rule.CodeListVersion) ||
            rule.CodeListVersion?.Length>80 || InvalidPrice(rule.Price) || InvalidPrice(rule.OtherPrice)) return "InvalidRule";
        bool range=rule.Kind==QualityKind.Range,relation=rule.Kind==QualityKind.Relation,format=rule.Kind==QualityKind.Format;
        if(!range && (rule.Sign!=QualitySign.Any || rule.Min!=null || rule.Max!=null || rule.Integer || rule.DecimalPlaces!=null) ||
            !range && !relation && (rule.AllowAssumed || rule.AllowHistorical) || !relation &&
            (rule.Operator!=QualityOperator.GreaterOrEqual || rule.Price!=null || rule.OtherPrice!=null) ||
            !format && rule.Format!=QualityFormat.Identifier ||
            (!format || rule.Format!=QualityFormat.Gtin) && rule.GtinLengths is {Length:>0} ||
            rule.Length!=null && rule.Kind is not (QualityKind.MinLength or QualityKind.MaxLength) && (!format || rule.Format!=QualityFormat.Identifier) ||
            rule.Values is {Length:>0} && rule.Kind is not (QualityKind.Allowed or QualityKind.Forbidden) && (!format || rule.Format!=QualityFormat.Country) ||
            rule.CodeListVersion!=null && (!format || rule.Format!=QualityFormat.Country) ||
            rule.Kind==QualityKind.Unique && (rule.RequireValue || rule.NoEdgeSpace || rule.MaxOccurrences!=null))
            return "InvalidRuleParameters";
        if(format && rule.Format==QualityFormat.Number && !rule.Raw) return "NumericSyntaxRequiresRaw";
        if(schema!=null)
        {
            var fields=rule.Fields.Select(id=>schema.Fields.FirstOrDefault(f=>f.Id==id)).ToArray();
            if(fields.Any(f=>f==null)) return "MissingRuleField";
            var incompatible=fields.Select(f=>FieldError(rule.Kind,rule.Format,f!)).FirstOrDefault(error=>error!=null);
            if(incompatible!=null) return incompatible;
            var left=fields[0]!;
            bool physical=ComparisonRules.IsPhysical(left);
            if((range || relation) && physical && rule.Raw) return "PhysicalRuleRequiresInterpretation";
            if((rule.AllowHistorical || rule.AllowAssumed) && !physical) return "InvalidUnitParameters";
            if(relation)
            {
                var right=fields[1]!;
                if(physical!=ComparisonRules.IsPhysical(right) ||
                    (physical ? left.EffectiveTarget==null || left.EffectiveTarget!=right.EffectiveTarget :
                    left.Category!=right.Category || left.Unit!=right.Unit)) return "IncompatibleNumericFields";
                if((rule.Price!=null || rule.OtherPrice!=null) && left.Category!="price") return "InvalidPriceParameters";
            }
        }
        return null;
    }

    public static string? FieldError(QualityKind kind,QualityFormat format,SemanticField field)=>kind switch
    {
        QualityKind.Range or QualityKind.Relation when field.Type!=Interpretation.Number=>"InvalidNumericField",
        QualityKind.Format when format==QualityFormat.Number && field.Type!=Interpretation.Number=>"InvalidNumericField",
        QualityKind.Unique when field.Type!=Interpretation.Text=>"InvalidIdentityField",
        QualityKind.Format when format!=QualityFormat.Number && field.Type!=Interpretation.Text=>"InvalidIdentifierField",
        QualityKind.Gallery when field.Type!=Interpretation.Text || !field.Multiple=>"InvalidGalleryField",
        _=>null
    };

    public static bool PhysicalField(SemanticField field)=>ComparisonRules.IsPhysical(field);

    internal static bool SafeShape(QualityRule rule)=>rule.Id!=Guid.Empty && rule.Name is {Length:<=160} &&
        !rule.Name.Any(char.IsControl) && rule.Fields is {Length:<=4} && (rule.Values?.Length??0)<=256 &&
        rule.Values?.Any(v=>v is not {Length:>0 and <=256} || v.Any(char.IsControl))!=true &&
        (rule.GtinLengths?.Length??0)<=4 && (rule.CodeListVersion?.Length??0)<=80 &&
        !InvalidPrice(rule.Price) && !InvalidPrice(rule.OtherPrice);

    internal static bool InvalidPrice(ComparisonPriceContext? context)=>
        new[]{context?.AssumeTaxBasis,context?.AssumeQuantityBasis,context?.AssumeCurrency}.OfType<string>().Any(s=>s.Length>64 || s.Any(char.IsControl));
}
