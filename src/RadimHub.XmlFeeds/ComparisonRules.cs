using System.Globalization;
using System.Numerics;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

internal static class ComparisonRules
{
    private static readonly BigInteger Scale=BigInteger.Pow(10,28);
    private static readonly BigInteger Maximum=new BigInteger(decimal.MaxValue)*Scale;

    internal static (ComparisonKeyPart[]? Parts,bool Ambiguous) Key(ComparisonInput record,ComparisonRequest request)
    {
        var parts=new List<ComparisonKeyPart>(request.Identity.Length);
        bool missing=false,ambiguous=false;
        foreach(Guid id in request.Identity)
        {
            if(!record.Values.TryGetValue(id,out var values)) {missing=true;continue;}
            if(values.OriginalLimited) {ambiguous=true;continue;}
            var variants=values.Original.Select(v=>request.TrimIdentity?v.Trim():v)
                .Select(v=>request.IgnoreCase?v.ToUpperInvariant():v).Distinct(StringComparer.Ordinal).ToArray();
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
        var cells=new ComparisonCell[sources.Length];
        var comparable=new List<(int At,string? Basis,decimal[]? Numbers,string[] Text)>();
        bool numeric=field.Type==Interpretation.Number && !request.Raw;
        bool price=field.Category=="price";
        var target=field.EffectiveTarget;
        bool lacksPhysicalTarget=target==null && numeric && field.Category is
            ("length" or "height" or "width" or "depth" or "weight" or "mass" or "volume" or "power" or "capacity");
        for(int i=0;i<sources.Length;i++)
        {
            var source=sources[i];
            var data=payloads[i]?.Values.GetValueOrDefault(field.Id);
            var original=data?.Original.ToArray()??[];
            var text=(request.Raw?data?.Original:data?.Interpreted)?.ToArray()??[];
            ComparisonCell Cell(ComparisonValueState state,string? reason=null,string? unit=null,UnitOrigin[]? origins=null,bool conditional=false) =>
                new(source.Feed,state,text,original,reason,unit,origins,conditional);
            if(counts[i]>1) {cells[i]=Cell(ComparisonValueState.Ambiguous);continue;}
            if(!source.Fields.TryGetValue(field.Id,out var availability) || availability==ComparisonFieldCoverage.Missing)
            {cells[i]=Cell(ComparisonValueState.Unindexed);continue;}
            if(availability==ComparisonFieldCoverage.Incompatible)
            {cells[i]=Cell(ComparisonValueState.Incomparable,"Meaning");continue;}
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
                origins=data!.Units.Select(u=>u?.Origin??UnitOrigin.Undetermined).Distinct().ToArray();
                unit=PhysicalUnits.Find(target.UnitId)?.Symbol;
                if(data.Units.Any(p=>p!=null && (p.TargetUnit!=target.UnitId || PhysicalUnits.Find(p.SourceUnit)?.Quantity!=target.Quantity)))
                {cells[i]=Cell(ComparisonValueState.Incomparable,"UnitTarget",unit,origins);continue;}
                bool historical=data.Units.Count!=text.Length || data.Units.Any(p=>p?.InterpretationVersion!=UnitNormalization.InterpretationVersion ||
                    SearchValue.ClassifyUnit(p)==SearchNormalizationStatus.Unproven);
                bool assumed=data.Units.Any(p=>SearchValue.ClassifyUnit(p) is SearchNormalizationStatus.ManualAssumed or
                    SearchNormalizationStatus.Default or SearchNormalizationStatus.Override);
                if(historical && !request.AllowHistoricalUnits || assumed && !request.AllowAssumedUnits)
                {cells[i]=Cell(ComparisonValueState.Incomparable,historical?"HistoricalUnit":"AssumedUnit",unit,origins);continue;}
                conditional=historical || assumed;
            }
            if(price)
            {
                var context=request.Price??new();
                var values=payloads[i]!.Values;
                string? currency=Basis(context.Currency,context.AssumeCurrency,values,source,ref conditional);
                string? tax=Basis(context.TaxBasis,context.AssumeTaxBasis,values,source,ref conditional);
                string? quantity=Basis(context.QuantityBasis,context.AssumeQuantityBasis,values,source,ref conditional);
                if(currency is not {Length:3} || !currency.All(c=>c is >= 'A' and <= 'Z') || tax==null || quantity==null)
                {cells[i]=Cell(ComparisonValueState.Incomparable,"PriceBasis");continue;}
                basis=FeedCatalog.Pack(new[]{currency,tax,quantity});
                unit=currency;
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
        bool compared=false,different=false;
        bool differentPriceBasis=price && comparable.Select(x=>x.Basis).Distinct(StringComparer.Ordinal).Skip(1).Any();
        foreach(var set in comparable.GroupBy(x=>x.Basis,StringComparer.Ordinal))
        {
            var members=set.ToArray();
            int baseline=request.Reference is Guid reference?Array.FindIndex(members,x=>sources[x.At].Feed==reference):0;
            if(members.Length>1 && numeric && members.All(x=>x.Numbers is {Length:1}))
            {
                var low=members.MinBy(x=>x.Numbers![0]);
                var high=members.MaxBy(x=>x.Numbers![0]);
                ranges.Add(new(Format(low.Numbers![0]),sources[low.At].Feed,Format(high.Numbers![0]),sources[high.At].Feed,
                    Difference(Scaled(high.Numbers![0])-Scaled(low.Numbers![0])),cells[low.At].Unit,
                    members.Any(x=>cells[x.At].Conditional),price && set.Key!=null?System.Text.Json.JsonSerializer.Deserialize<string[]>(set.Key):null));
            }
            if(baseline<0 || members.Length<2)
            {
                foreach(var entry in members)
                    cells[entry.At]=cells[entry.At] with {State=differentPriceBasis?ComparisonValueState.Incomparable:ComparisonValueState.Unknown,
                        Diagnostic=differentPriceBasis?"PriceMismatch":null};
                continue;
            }
            compared=true;
            var basis=members[baseline];
            bool aligns=true;
            foreach(var entry in members.Where(x=>x.At!=basis.At))
            {
                bool equal;
                bool? within=null;
                string? absolute=null,relative=null,diagnostic=null;
                if(numeric)
                {
                    var a=basis.Numbers!;
                    var b=entry.Numbers!;
                    equal=a.SequenceEqual(b);
                    within=a.Length==b.Length && a.Zip(b).All(p=>Within(p.First,p.Second,request));
                    if(a.Length==1 && b.Length==1)
                    {
                        var referenceValue=BigInteger.Abs(Scaled(a[0]));
                        var delta=BigInteger.Abs(Scaled(b[0])-Scaled(a[0]));
                        absolute=Difference(delta);
                        relative=referenceValue.IsZero?null:Relative(delta,referenceValue);
                        if(absolute==null) diagnostic="DifferenceOverflow";
                        else if(referenceValue.IsZero) diagnostic="ZeroReference";
                    }
                }
                else equal=basis.Text.SequenceEqual(entry.Text,StringComparer.Ordinal);
                aligns&=equal;
                different|=!equal;
                cells[entry.At]=cells[entry.At] with {State=equal?ComparisonValueState.Equal:ComparisonValueState.Different,
                    AbsoluteDifference=absolute,RelativePercent=relative,WithinTolerance=within,Diagnostic=diagnostic,
                    BaselineFeed=sources[basis.At].Feed,Baseline=cells[basis.At].Values};
            }
            cells[basis.At]=cells[basis.At] with {State=aligns?ComparisonValueState.Equal:ComparisonValueState.Different};
        }
        var state=differentPriceBasis?ComparisonValueState.Incomparable:different?ComparisonValueState.Different:
            cells.Any(c=>c.State==ComparisonValueState.Incomparable)?ComparisonValueState.Incomparable:
            cells.Any(c=>c.State==ComparisonValueState.Ambiguous)?ComparisonValueState.Ambiguous:
            cells.Any(c=>c.State==ComparisonValueState.Unknown)?ComparisonValueState.Unknown:
            cells.Any(c=>c.State==ComparisonValueState.Unindexed)?ComparisonValueState.Unindexed:
            cells.Any(c=>c.State==ComparisonValueState.Empty)?ComparisonValueState.Empty:
            cells.Any(c=>c.State==ComparisonValueState.Missing)?ComparisonValueState.Missing:
            compared?ComparisonValueState.Equal:ComparisonValueState.Unknown;
        return new(field.Id,field.Name,state,cells,ranges.ToArray());
    }

    private static string? Basis(Guid? key,string? fallback,Dictionary<Guid,ComparisonValues> fields,ComparisonSource source,ref bool conditional)
    {
        if(key is Guid id)
        {
            if(source.Fields.GetValueOrDefault(id)==ComparisonFieldCoverage.Incompatible) return null;
            if(fields.TryGetValue(id,out var data))
            {
                if(data.InterpretedLimited) return null;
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

    private static BigInteger Scaled(decimal d)
    {
        var bits=decimal.GetBits(d);
        var whole=(BigInteger)(uint)bits[0]+((BigInteger)(uint)bits[1]<<32)+((BigInteger)(uint)bits[2]<<64);
        return (d<0?-whole:whole)*BigInteger.Pow(10,28-((bits[3]>>16)&255));
    }

    private static bool Within(decimal basis,decimal value,ComparisonRequest request)
    {
        var reference=BigInteger.Abs(Scaled(basis));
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
