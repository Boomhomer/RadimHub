using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

internal readonly record struct QualityEvaluation(string? Code=null,QualityCertainty Certainty=QualityCertainty.Proven,string[]? Context=null);

internal static class QualityRules
{
    internal static QualityEvaluation Evaluate(QualityRule rule,Dictionary<Guid,SemanticField> schema,QualitySource source,ComparisonInput row,
        ComparisonPriceContext context,IReadOnlyDictionary<Guid,ComparisonFieldCoverage> comparisonCoverage)
    {
        for(int i=0;i<rule.Fields.Length;i++)
        {
            string? reason=FieldReason(source.Fields.GetValueOrDefault(rule.Fields[i],QualityFieldCoverage.Unmapped));
            if(reason!=null) return Unavailable(reason);
            var read=row.Values.GetValueOrDefault(rule.Fields[i]);
            if(read?.HasOmissions(rule.Raw)==true || read?.Parameters?.Any(p=>p.Omissions?.Any(o=>o.AppliesTo(rule.Raw))==true)==true)
                return Unavailable("ValueOmitted");
            if(rule.Raw?read?.OriginalLimited==true:read?.InterpretedLimited==true) return Unavailable("Limited");
        }
        var data=row.Values.GetValueOrDefault(rule.Fields[0]);
        var values=Values(data,rule.Raw);
        if(values.Count==0)
        {
            if(!rule.Raw && data is {OriginalLimited:true}) return Unavailable("Limited");
            if(!rule.Raw && data is {Original.Count:>0})
            {
                if(rule.Kind==QualityKind.Required) return default;
                if(data.Original.All(string.IsNullOrWhiteSpace))
                    return new(data.Original.Any(v=>v.Length==0)?"EmptyValue":"WhitespaceValue");
                if(rule.Kind==QualityKind.Range && !ComparisonRules.IsPhysical(schema[rule.Fields[0]])) return new("InvalidNumber");
                return Unavailable(ComparisonRules.IsPhysical(schema[rule.Fields[0]])?"UnknownUnit":"InterpretationMissing");
            }
            if(rule.RequireValue || rule.Kind is QualityKind.Required or QualityKind.NonBlank) return new("MissingValue");
            return Unavailable("MissingValue");
        }
        if(rule.MaxOccurrences is int maximum && values.Count>maximum)
            return new(values.Distinct(StringComparer.Ordinal).Skip(1).Any()?"DifferentIdentifiers":"RepeatedIdentifier");
        if(rule.Kind==QualityKind.Required) return default;
        if(values.Any(v=>v.Length==0)) return new("EmptyValue");
        if(values.Any(string.IsNullOrWhiteSpace)) return new("WhitespaceValue");
        if(rule.NoEdgeSpace && values.Any(v=>!v.AsSpan().SequenceEqual(v.AsSpan().Trim()))) return new("EdgeSpace");
        switch(rule.Kind)
        {
            case QualityKind.NonBlank: return default;
            case QualityKind.MinLength: return new(values.Any(v=>v.Length<rule.Length)?"TextTooShort":null);
            case QualityKind.MaxLength: return new(values.Any(v=>v.Length>rule.Length)?"TextTooLong":null);
            case QualityKind.Allowed: return new(values.Any(v=>rule.Values?.Contains(v,StringComparer.Ordinal)!=true)?"NotAllowed":null);
            case QualityKind.Forbidden: return new(values.Any(v=>rule.Values?.Contains(v,StringComparer.Ordinal)==true)?"Forbidden":null);
            case QualityKind.Format:
                foreach(string v in values)
                    if(Format(rule,v) is {} problem) return new(problem);
                return default;
            case QualityKind.Gallery:
                if(values.Any(v=>Url(v)!=null)) return new(values.Select(Url).First(x=>x!=null));
                return new(values.Distinct(StringComparer.Ordinal).Count()<values.Count?"RepeatedUrl":null);
            case QualityKind.Range:
            case QualityKind.Relation:
                return Number(rule,schema,row,context,comparisonCoverage);
            default: return Unavailable("InvalidRule");
        }
    }

    private static QualityEvaluation Number(QualityRule rule,Dictionary<Guid,SemanticField> schema,ComparisonInput row,
        ComparisonPriceContext context,IReadOnlyDictionary<Guid,ComparisonFieldCoverage> coverage)
    {
        var left=schema[rule.Fields[0]];
        var right=rule.Kind==QualityKind.Relation?schema[rule.Fields[1]]:null;
        bool conditional=false;
        var contextValues=new List<string>();
        if(right!=null && ComparisonRules.IsPhysical(left)!=ComparisonRules.IsPhysical(right)) return Unavailable("UnitTarget");
        if(right!=null && ComparisonRules.IsPhysical(left) && left.EffectiveTarget!=right.EffectiveTarget) return Unavailable("UnitTarget");
        if(right!=null && ((left.Category=="price")!=(right.Category=="price"))) return Unavailable("PriceBasis");
        if(right!=null && left.Category=="price")
        {
            var first=ComparisonRules.PriceProof(rule.Price??context,row.Values,coverage,ref conditional);
            var second=ComparisonRules.PriceProof(rule.OtherPrice??rule.Price??context,row.Values,coverage,ref conditional);
            if(first==null || second==null) return Unavailable("PriceBasis");
            if(!first.SequenceEqual(second,StringComparer.Ordinal)) return Unavailable("PriceMismatch");
            contextValues.AddRange(first);
        }
        var a=Read(left);
        if(a.Error is {} bad) return a.Unavailable?Unavailable(bad):Failed(bad);
        if(right!=null)
        {
            var b=Read(right);
            if(b.Error is {} error) return b.Unavailable?Unavailable(error):Failed(error);
            if(a.Numbers.Length!=1 || b.Numbers.Length!=1) return Unavailable("MultipleValues");
            int sign=a.Numbers[0].CompareTo(b.Numbers[0]);
            bool pass=rule.Operator switch
            {
                QualityOperator.Equal=>sign==0,QualityOperator.NotEqual=>sign!=0,QualityOperator.Less=>sign<0,
                QualityOperator.LessOrEqual=>sign<=0,QualityOperator.Greater=>sign>0,_=>sign>=0
            };
            return Failed(pass?null:left.Category is "height" or "width" or "depth"?"OrientationReview":"Relation");
        }
        if(a.Numbers.Any(n=>rule.Sign==QualitySign.Positive && n<=0 || rule.Sign==QualitySign.NonNegative && n<0))
            return Failed(rule.Sign==QualitySign.Positive?"Positive":"Negative");
        if(a.Numbers.Any(n=>n<rule.Min || n>rule.Max)) return Failed("Range");
        if(rule.Integer && a.Numbers.Any(n=>decimal.Truncate(n)!=n)) return Failed("Integer");
        if(rule.DecimalPlaces is int max && Values(row.Values.GetValueOrDefault(left.Id),rule.Raw).Any(v=>
            v.IndexOf('.') is int index && index>=0 && v.Length-index-1>max)) return Failed("DecimalPlaces");
        return Failed(null);

        QualityEvaluation Failed(string? code)=>new(code,conditional?QualityCertainty.Conditional:QualityCertainty.Proven,
            contextValues.Count==0?null:contextValues.ToArray());

        (decimal[] Numbers,string? Error,bool Unavailable) Read(SemanticField field)
        {
            var data=row.Values.GetValueOrDefault(field.Id);
            var items=Values(data,rule.Raw);
            if(items.Count==0) return ([],"MissingValue",true);
            if(ComparisonRules.IsPhysical(field))
            {
                if(rule.Raw || field.EffectiveTarget is not {} target) return ([],"UnknownUnitTarget",true);
                var proof=ComparisonRules.PhysicalProof(target,data!,rule.AllowHistorical,rule.AllowAssumed);
                contextValues.AddRange(proof.Origins.Select(o=>o==UnitOrigin.Undetermined?"HistoricalWithoutProof":o.ToString()));
                if(data!.Units.Any(u=>u!=null && u.InterpretationVersion!=UnitNormalization.InterpretationVersion))
                    contextValues.Add("HistoricalProof");
                if(proof.Unit!=null) contextValues.Add(proof.Unit);
                if(proof.Error!=null) return ([],proof.Error,true);
                conditional|=proof.Conditional;
            }
            var numbers=new decimal[items.Count];
            for(int i=0;i<items.Count;i++)
                if(!ComparisonRules.Parse(items[i],out numbers[i])) return ([],"InvalidNumber",false);
            return (numbers,null,false);
        }
    }

    internal static List<string> Values(ComparisonValues? data,bool raw)=>(raw?data?.Original:data?.Interpreted)??[];

    internal static string? FieldReason(QualityFieldCoverage field)=>field switch
    {
        QualityFieldCoverage.Unmapped=>"Unmapped",QualityFieldCoverage.Unindexed=>"Unindexed",
        QualityFieldCoverage.DifferentMeaning=>"Meaning",_=>null
    };

    internal static QualityEvaluation Unavailable(string reason)=>new(reason,QualityCertainty.Unavailable);

    internal static string? Format(QualityRule rule,string text)
    {
        switch(rule.Format)
        {
            case QualityFormat.Gtin:
            {
                var value=text.AsSpan().Trim();
                if(value.Length is not (8 or 12 or 13 or 14) || rule.GtinLengths is {Length:>0} sizes && !sizes.Contains(value.Length))
                    return "GtinLength";
                if(value.ContainsAnyExceptInRange('0','9')) return "GtinDigits";
                int sum=0;
                for(int i=value.Length-2,weight=3;i>=0;i--,weight=4-weight) sum+=(value[i]-'0')*weight;
                return (10-sum%10)%10==value[^1]-'0'?null:"GtinCheck";
            }
            case QualityFormat.Number: return ComparisonRules.Parse(text,out _) ? null : "InvalidNumber";
            case QualityFormat.Kn8: return text.Length==8 && text.All(char.IsAsciiDigit)?null:"Kn8Format";
            case QualityFormat.Country:
                if(text.Length!=2 || text.Any(c=>c is < 'A' or > 'Z')) return "CountryFormat";
                return rule.Values is {Length:>0} list && !list.Contains(text,StringComparer.Ordinal)?"CountryCode":null;
            case QualityFormat.Currency: return ComparisonRules.Currency(text)?null:"CurrencyFormat";
            case QualityFormat.Url: return Url(text);
            default: return rule.Length is int length && text.Length>length?"TextTooLong":null;
        }
    }

    private static string? Url(string value)=>!Uri.TryCreate(value,UriKind.Absolute,out _)?"UrlSyntax":
        !ProductImageSource.TryUrl(value,out _)?"UrlPolicy":null;
}
