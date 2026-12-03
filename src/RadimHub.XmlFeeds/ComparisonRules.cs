using System.Globalization;
using System.Numerics;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

internal static class ComparisonRules
{
    private static readonly BigInteger Scale=BigInteger.Pow(10,28);
    private static readonly BigInteger Maximum=new BigInteger(decimal.MaxValue)*Scale;

    private sealed class PairOutcome
    {
        internal bool Different,Outside,Conditional,Zero;
        internal BigInteger? Absolute;
        internal (BigInteger Delta,BigInteger Denominator)? Relative;

        internal void Add(bool equal,bool within,bool conditional,BigInteger? delta,BigInteger? basis)
        {
            Different|=!equal;
            Outside|=!within;
            Conditional|=conditional;
            if(delta is not {} difference || basis is not {} scale) return;
            if(Absolute==null || difference>Absolute) Absolute=difference;
            if(scale.IsZero) {Zero=true;return;}
            if(Relative is not {} previous || difference*previous.Denominator>previous.Delta*scale)
                Relative=(difference,scale);
        }
    }

    internal static (ComparisonKeyPart[]? Parts,bool Ambiguous) Key(ComparisonInput record,ComparisonRequest request)=>
        Key(record,request.Identity,request.IgnoreCase,request.TrimIdentity);

    internal static (ComparisonKeyPart[]? Parts,bool Ambiguous) Key(ComparisonInput record,Guid[] identity,bool ignoreCase,bool trimIdentity)
    {
        var parts=new List<ComparisonKeyPart>(identity.Length);
        bool missing=false,ambiguous=false;
        foreach(Guid id in identity)
        {
            if(!record.Values.TryGetValue(id,out var values)) {missing=true;continue;}
            if(values.OriginalLimited || values.HasOmissions(true)) {ambiguous=true;continue;}
            var variants=values.Original.Select(v=>trimIdentity?v.Trim():v)
                .Select(v=>ignoreCase?v.ToUpperInvariant():v).Distinct(StringComparer.Ordinal).ToArray();
            if(variants.Length>1) {ambiguous=true;continue;}
            if(variants.Length!=1 || string.IsNullOrWhiteSpace(variants[0]) || variants[0].Length>512)
            {missing=true;continue;}
            parts.Add(new(id,variants[0],values.Interpreted.ToArray(),values.Original.ToArray()));
        }
        return (ambiguous || missing?null:parts.ToArray(),ambiguous);
    }

    internal static ComparisonField Compare(SemanticField field,ComparisonRequest request,ComparisonSource[] sources,
        long[] counts,ComparisonPayload?[] payloads)
    {
        if(field.Key=="parameters" && (sources.Any(s=>s.Origin?.Revision?.Plan.Fields
                .Any(f=>f.FieldId==field.Id && f.Parameters!=null)==true) ||
            payloads.Any(p=>p?.Values.GetValueOrDefault(field.Id)?.Parameters!=null)))
            return ParameterComparisonRules.Compare(field,request,sources,counts,payloads);
        var cells=new ComparisonCell[sources.Length];
        var comparable=new List<(int At,string? Basis,decimal[]? Numbers,string[] Text)>();
        bool numeric=field.Type==Interpretation.Number && !request.Raw;
        bool price=field.Category=="price";
        var target=field.EffectiveTarget;
        bool lacksPhysicalTarget=target==null && numeric && IsPhysical(field);
        for(int i=0;i<sources.Length;i++)
        {
            var source=sources[i];
            var data=payloads[i]?.Values.GetValueOrDefault(field.Id);
            var original=data?.Original.ToArray()??[];
            var text=(request.Raw?data?.Original:data?.Interpreted)?.ToArray()??[];
            var omitted=IndexedValueEvidence.Select(data?.Omissions,request.Raw);
            ComparisonCell Cell(ComparisonValueState state,string? reason=null,string? unit=null,UnitOrigin[]? origins=null,bool conditional=false) =>
                new(source.Feed,state,text,original,reason,unit,origins,conditional) {Omissions=omitted.Length==0?null:omitted};
            if(counts[i]>1) {cells[i]=Cell(ComparisonValueState.Ambiguous);continue;}
            if(!source.Fields.TryGetValue(field.Id,out var availability) || availability==ComparisonFieldCoverage.Missing)
            {cells[i]=Cell(ComparisonValueState.Unindexed);continue;}
            if(availability==ComparisonFieldCoverage.Incompatible)
            {cells[i]=Cell(ComparisonValueState.Incomparable,"Meaning");continue;}
            if(omitted.Length>0) {cells[i]=Cell(ComparisonValueState.Omitted,"ValueOmitted");continue;}
            if(counts[i]==1 && !source.Exhausted) {cells[i]=Cell(ComparisonValueState.Unknown,"InputsPartial");continue;}
            if(counts[i]==0 && !source.IdentityComplete) {cells[i]=Cell(ComparisonValueState.Unknown);continue;}
            if(request.Raw?data?.OriginalLimited==true:data?.InterpretedLimited==true)
            {cells[i]=Cell(ComparisonValueState.Unknown,"Limited");continue;}
            if(text.Length==0) {cells[i]=Cell(ComparisonValueState.Missing);continue;}
            if(text.Any(v=>v.Length==0)) {cells[i]=Cell(ComparisonValueState.Empty);continue;}
            if(lacksPhysicalTarget)
            {cells[i]=Cell(ComparisonValueState.Incomparable,"UnknownUnitTarget",field.Unit);continue;}

            string? unit=null, basis=null;
            UnitOrigin[]? origins=null;
            bool conditional=false;
            if(target!=null && !request.Raw)
            {
                var proof=PhysicalProof(target,data!,request.AllowHistoricalUnits,request.AllowAssumedUnits);
                (unit,origins,conditional)=(proof.Unit,proof.Origins,proof.Conditional);
                if(proof.Error!=null) {cells[i]=Cell(ComparisonValueState.Incomparable,proof.Error,unit,origins);continue;}
            }
            if(price)
            {
                var context=PriceProof(request.Price??new(),payloads[i]!.Values,source.Fields,ref conditional);
                if(context==null)
                {cells[i]=Cell(ComparisonValueState.Incomparable,"PriceBasis");continue;}
                basis=FeedCatalog.Pack(context);
                unit=context[0];
            }
            decimal[]? numbers=null;
            if(numeric)
            {
                numbers=new decimal[text.Length];
                int n=0;
                for(;n<text.Length && Parse(text[n],out numbers[n]);n++) { }
                if(n!=text.Length) {cells[i]=Cell(ComparisonValueState.Incomparable,"InvalidNumber",unit,origins,conditional);continue;}
                if(request.AsSet) numbers=numbers.Distinct().Order().ToArray();
            }
            cells[i]=Cell(ComparisonValueState.Unknown,unit:unit,origins:origins,conditional:conditional);
            comparable.Add((i,basis,numbers,request.AsSet?text.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray():text));
        }

        var ranges=new List<ComparisonRange>();
        bool compared=false,different=false,conditionalComparison=false,outside=false,verifiedOutside=false;
        bool differentPriceBasis=price && comparable.Select(x=>x.Basis).Distinct(StringComparer.Ordinal).Skip(1).Any();
        foreach(var set in comparable.GroupBy(x=>x.Basis,StringComparer.Ordinal))
        {
            var members=set.ToArray();
            int baseline=request.Reference is Guid reference?Array.FindIndex(members,x=>sources[x.At].Feed==reference):-1;
            if(members.Length>1 && numeric && members.All(x=>x.Numbers is {Length:1}))
            {
                decimal low=members.Min(x=>x.Numbers![0]),high=members.Max(x=>x.Numbers![0]);
                var lowFeeds=members.Where(x=>x.Numbers![0]==low).Select(x=>sources[x.At].Feed).ToArray();
                var highFeeds=members.Where(x=>x.Numbers![0]==high).Select(x=>sources[x.At].Feed).ToArray();
                ranges.Add(new(Format(low),lowFeeds.Length==1?lowFeeds[0]:Guid.Empty,Format(high),highFeeds.Length==1?highFeeds[0]:Guid.Empty,
                    Difference(Scaled(high)-Scaled(low)),cells[members[0].At].Unit,
                    members.Any(x=>cells[x.At].Conditional),price && set.Key!=null?System.Text.Json.JsonSerializer.Deserialize<string[]>(set.Key):null,
                    lowFeeds.Length>1?lowFeeds:null,highFeeds.Length>1?highFeeds:null));
            }
            if(members.Length<2 || request.Reference!=null && baseline<0)
            {
                foreach(var entry in members)
                    cells[entry.At]=cells[entry.At] with {State=differentPriceBasis?ComparisonValueState.Incomparable:ComparisonValueState.Unknown,
                        Diagnostic=differentPriceBasis?"PriceMismatch":null};
                continue;
            }
            compared=true;
            var outcomes=members.Select(_=>new PairOutcome()).ToArray();
            for(int left=0;left<members.Length-1;left++)
            for(int right=left+1;right<members.Length;right++)
            {
                if(baseline>=0 && left!=baseline && right!=baseline) continue;
                int first=right==baseline?right:left, second=right==baseline?left:right;
                var a=members[first];
                var b=members[second];
                bool equal=numeric?a.Numbers!.SequenceEqual(b.Numbers!):a.Text.SequenceEqual(b.Text,StringComparer.Ordinal);
                bool within=equal || numeric && a.Numbers!.Length==b.Numbers!.Length &&
                    a.Numbers.Zip(b.Numbers).All(p=>Within(p.First,p.Second,request,baseline<0));
                bool conditional=cells[a.At].Conditional || cells[b.At].Conditional;
                different|=!equal;
                outside|=!within;
                verifiedOutside|=!within && !conditional;
                conditionalComparison|=conditional;
                BigInteger? delta=null,denominator=null;
                if(numeric && a.Numbers!.Length==1 && b.Numbers!.Length==1)
                {
                    var x=Scaled(a.Numbers[0]);var y=Scaled(b.Numbers[0]);
                    delta=BigInteger.Abs(y-x);
                    denominator=baseline<0?BigInteger.Max(BigInteger.Abs(x),BigInteger.Abs(y)):BigInteger.Abs(x);
                }
                outcomes[first].Add(equal,within,conditional,baseline<0?delta:null,denominator);
                outcomes[second].Add(equal,within,conditional,delta,denominator);
            }
            for(int i=0;i<members.Length;i++)
            {
                int at=members[i].At;
                var result=outcomes[i];
                string? absolute=result.Absolute is {} delta?Difference(delta):null;
                string? relative=result.Relative is {} ratio?Relative(ratio.Delta,ratio.Denominator):null;
                cells[at]=cells[at] with
                {
                    State=result.Different?ComparisonValueState.Different:ComparisonValueState.Equal,
                    AbsoluteDifference=absolute,RelativePercent=relative,WithinTolerance=numeric?!result.Outside:null,
                    Diagnostic=result.Absolute!=null && absolute==null?"DifferenceOverflow":
                        result.Zero && relative==null?(baseline<0?"ZeroGroup":"ZeroReference"):null,
                    BaselineFeed=baseline>=0 && i!=baseline?sources[members[baseline].At].Feed:null,
                    Baseline=baseline>=0 && i!=baseline?cells[members[baseline].At].Values:null,
                    ComparisonConditional=result.Conditional
                };
            }
        }
        var state=differentPriceBasis?ComparisonValueState.Incomparable:different?ComparisonValueState.Different:
            cells.Any(c=>c.State==ComparisonValueState.Omitted)?ComparisonValueState.Omitted:
            cells.Any(c=>c.State==ComparisonValueState.Incomparable)?ComparisonValueState.Incomparable:
            cells.Any(c=>c.State==ComparisonValueState.Ambiguous)?ComparisonValueState.Ambiguous:
            cells.Any(c=>c.State==ComparisonValueState.Unknown)?ComparisonValueState.Unknown:
            cells.Any(c=>c.State==ComparisonValueState.Unindexed)?ComparisonValueState.Unindexed:
            cells.Any(c=>c.State==ComparisonValueState.Empty)?ComparisonValueState.Empty:
            cells.Any(c=>c.State==ComparisonValueState.Missing)?ComparisonValueState.Missing:
            compared?ComparisonValueState.Equal:ComparisonValueState.Unknown;
        return new(field.Id,field.Name,state,cells,ranges.ToArray(),conditionalComparison,outside,verifiedOutside);
    }

    internal static bool IsPhysical(SemanticField field)=>field.EffectiveTarget!=null || field.Category is
        ("length" or "height" or "width" or "depth" or "weight" or "mass" or "volume" or "power" or "capacity");

    internal static (string? Error,string? Unit,UnitOrigin[] Origins,bool Conditional) PhysicalProof(UnitTarget target,ComparisonValues data,
        bool allowHistorical,bool allowAssumed)
    {
        var origins=data.Interpreted.Select((_,i)=>i<data.Units.Count?data.Units[i]?.Origin??UnitOrigin.Undetermined:UnitOrigin.Undetermined).Distinct().ToArray();
        var unit=PhysicalUnits.Find(target.UnitId);
        var symbol=unit?.Symbol;
        if(data.InterpretedLimited || data.UnitEvidenceUnavailable)
            return ("UnitEvidenceUnavailable",symbol,origins,false);
        if(unit?.Quantity!=target.Quantity || data.Units.Any(p=>p!=null &&
            (p.TargetUnit!=target.UnitId || PhysicalUnits.Find(p.SourceUnit)?.Quantity!=target.Quantity || p.Origin==UnitOrigin.Undetermined)))
            return ("UnitTarget",symbol,origins,false);
        bool historical=data.Units.Count!=data.Interpreted.Count || data.Units.Any(p=>p?.InterpretationVersion!=UnitNormalization.InterpretationVersion ||
            SearchValue.ClassifyUnit(p)==SearchNormalizationStatus.Unproven);
        bool assumed=data.Units.Any(p=>SearchValue.ClassifyUnit(p) is SearchNormalizationStatus.ManualAssumed or
            SearchNormalizationStatus.Default or SearchNormalizationStatus.Override);
        string? error=historical && !allowHistorical?"HistoricalUnit":assumed && !allowAssumed?"AssumedUnit":null;
        return (error,symbol,origins,error==null && (historical || assumed));
    }

    internal static string[]? PriceProof(ComparisonPriceContext context,Dictionary<Guid,ComparisonValues> fields,
        IReadOnlyDictionary<Guid,ComparisonFieldCoverage> coverage,ref bool conditional)
    {
        string? currency=Basis(context.Currency,context.AssumeCurrency,fields,coverage,ref conditional);
        string? tax=Basis(context.TaxBasis,context.AssumeTaxBasis,fields,coverage,ref conditional);
        string? quantity=Basis(context.QuantityBasis,context.AssumeQuantityBasis,fields,coverage,ref conditional);
        return Currency(currency) && tax!=null && quantity!=null?[currency!,tax,quantity]:null;
    }

    internal static bool Currency(string? value)=>value is {Length:3} && value.All(c=>c is >= 'A' and <= 'Z');

    private static string? Basis(Guid? key,string? fallback,Dictionary<Guid,ComparisonValues> fields,
        IReadOnlyDictionary<Guid,ComparisonFieldCoverage> coverage,ref bool conditional)
    {
        if(key is Guid id)
        {
            if(coverage.GetValueOrDefault(id)==ComparisonFieldCoverage.Incompatible) return null;
            if(fields.TryGetValue(id,out var data))
            {
                if(data.InterpretedLimited || data.HasOmissions(false)) return null;
                var values=data.Interpreted.Distinct(StringComparer.Ordinal).ToArray();
                if(values.Length>1) return null;
                if(values.Length==1 && !string.IsNullOrWhiteSpace(values[0])) return values[0];
            }
        }
        if(string.IsNullOrWhiteSpace(fallback)) return null;
        conditional=true;
        return fallback;
    }

    internal static bool Parse(string value,out decimal number)
    {
        number=0;
        if(value.Length is 0 or >128 || !decimal.TryParse(value,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,
               CultureInfo.InvariantCulture,out number)) return false;
        bool negative=value[0]=='-';
        var parts=value.TrimStart('+','-').Split('.');
        string integral=parts[0].TrimStart('0');
        string fraction=parts.Length==2?parts[1].TrimEnd('0'):"";
        return Format(number)==(negative && (integral.Length>0 || fraction.Length>0)?"-":"")+
            (integral.Length==0?"0":integral)+(fraction.Length==0?"":"."+fraction);
    }

    internal static string Format(decimal value)=>value.ToString("0.############################",CultureInfo.InvariantCulture);

    internal static BigInteger Scaled(decimal d)
    {
        var bits=decimal.GetBits(d);
        var whole=(BigInteger)(uint)bits[0]+((BigInteger)(uint)bits[1]<<32)+((BigInteger)(uint)bits[2]<<64);
        return (d<0?-whole:whole)*BigInteger.Pow(10,28-((bits[3]>>16)&255));
    }

    private static bool Within(decimal basis,decimal value,ComparisonRequest request,bool symmetric)
    {
        var reference=BigInteger.Abs(Scaled(basis));
        if(symmetric) reference=BigInteger.Max(reference,BigInteger.Abs(Scaled(value)));
        var difference=BigInteger.Abs(Scaled(value)-Scaled(basis));
        return difference<=Scaled(request.AbsoluteTolerance) ||
            !reference.IsZero && difference*100*Scale<=reference*Scaled(request.RelativeTolerance);
    }

    private static string? Difference(BigInteger value)
    {
        if(value>Maximum) return null;
        var whole=BigInteger.DivRem(value,Scale,out var fraction);
        return whole.ToString(CultureInfo.InvariantCulture)+(fraction.IsZero?"":"."+fraction.ToString("D28",CultureInfo.InvariantCulture).TrimEnd('0'));
    }

    private static string Relative(BigInteger delta,BigInteger reference)
    {
        var whole=BigInteger.DivRem(delta*100,reference,out var remainder);
        if(remainder.IsZero) return whole.ToString(CultureInfo.InvariantCulture);
        const int scale=100_000_000;
        var fraction=BigInteger.DivRem(remainder*scale,reference,out var excess);
        string text=fraction.ToString("D8",CultureInfo.InvariantCulture);
        return whole.ToString(CultureInfo.InvariantCulture)+"."+(excess.IsZero?text.TrimEnd('0'):text+"…");
    }
}
