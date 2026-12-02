using System.Globalization;
using System.Numerics;

namespace RadimHub.XmlProcessing;

public enum PhysicalQuantity { Length, Mass, Volume, Power, ElectricCharge, Duration }
public sealed record PhysicalUnit(string Id, string Symbol, PhysicalQuantity Quantity, decimal Factor);
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record UnitTarget(PhysicalQuantity Quantity, string UnitId);

public static class PhysicalUnits
{
    private static readonly Dictionary<string,PhysicalUnit> Symbols=new(StringComparer.Ordinal);
    private static readonly Dictionary<string,PhysicalUnit> Ids=new(StringComparer.Ordinal);
    private static readonly BigInteger Maximum=new(decimal.MaxValue);
    private static readonly BigInteger[] Powers=Enumerable.Range(0,129).Select(n=>BigInteger.Pow(10,n)).ToArray();
    public static IReadOnlyList<PhysicalUnit> All {get;}

    static PhysicalUnits()
    {
        var length=PhysicalQuantity.Length;
        Add(length,"mm",.001m,null,"millimeter","millimetre","milimetr");
        Add(length,"cm",.01m,null,"centimeter","centimetre","centimetr");
        Add(length,"dm",.1m,null,"decimeter","decimetre","decimetr");
        Add(length,"m",1,null,"meter","metre","metr");
        Add(length,"in",.0254m,null,"inch");
        Add(length,"ft",.3048m,null,"foot","feet");
        var mass=PhysicalQuantity.Mass;
        Add(mass,"mg",.000001m);
        Add(mass,"g",.001m,null,"gram");
        Add(mass,"kg",1,null,"kilogram");
        Add(mass,"t",1000,null,"tonne");
        Add(mass,"oz",.028349523125m,null,"ounce");
        Add(mass,"lb",.45359237m,null,"pound");
        var volume=PhysicalQuantity.Volume;
        Add(volume,"ml",.001m,null,"mL");
        Add(volume,"cl",.01m,null,"cL");
        Add(volume,"dl",.1m,null,"dL");
        Add(volume,"l",1,null,"L","litre","liter","litr");
        Add(volume,"m3",1000,"m³","cubic metre","cubic meter","kubický metr");
        var power=PhysicalQuantity.Power;
        Add(power,"W",1,null,"watt");
        Add(power,"kW",1000,null,"kilowatt");
        Add(power,"MW",1000000,null,"megawatt");
        Add(PhysicalQuantity.ElectricCharge,"mAh",.001m);
        Add(PhysicalQuantity.ElectricCharge,"Ah",1);
        Add(PhysicalQuantity.Duration,"month",1,"měsíce","měsíc","měsíců","měs","mo","months");
        Add(PhysicalQuantity.Duration,"year",12,"roky","rok","let","years");
        All=Array.AsReadOnly(Ids.Values.ToArray());

        void Add(PhysicalQuantity quantity,string id,decimal factor,string? symbol=null,params string[] aliases)
        {
            var unit=new PhysicalUnit(id,symbol??id,quantity,factor);
            Ids.Add(id,unit);
            Symbols.Add(id,unit);
            if(symbol!=null) Symbols.Add(symbol,unit);
            foreach(string alias in aliases) Symbols.Add(alias,unit);
        }
    }

    public static PhysicalUnit? Find(string? id)=>id==null?null:Ids.GetValueOrDefault(id);
    public static PhysicalUnit? Resolve(string symbol)=>Symbols.GetValueOrDefault(symbol.Trim());
    public static bool IsValid(UnitTarget target)=>Find(target.UnitId)?.Quantity==target.Quantity;

    internal readonly record struct Exact(BigInteger Coefficient,int Scale)
    {
        internal BigInteger Denominator=>Powers[Scale];
    }

    internal static Exact Factor(PhysicalUnit unit)
    {
        int[] bits=decimal.GetBits(unit.Factor);
        var coefficient=(BigInteger)(uint)bits[0]+((BigInteger)(uint)bits[1]<<32)+((BigInteger)(uint)bits[2]<<64);
        return new(coefficient,(bits[3]>>16)&255);
    }

    public static string Convert(decimal value,string sourceId,string targetId,int? digits=null)
    {
        var source=Find(sourceId)??throw new XmlProcessingException("UnitUnknown");
        var target=Find(targetId)??throw new XmlProcessingException("UnitUnknown");
        MappingRules.Require(source.Quantity==target.Quantity,"UnitIncompatible");
        var exact=Parse(value.ToString(CultureInfo.InvariantCulture),NumberFormatInfo.InvariantInfo);
        return Convert(exact,Factor(source),Factor(target),digits,out _);
    }

    internal static string Convert(Exact value,Exact source,Exact target,int? digits,out bool rounded)
    {
        MappingRules.Require(digits is null or >=0 and <=28,"UnitRounding");
        BigInteger n=BigInteger.Abs(value.Coefficient)*source.Coefficient*target.Denominator;
        BigInteger d=value.Denominator*source.Denominator*target.Coefficient;
        var whole=BigInteger.DivRem(n,d,out _);
        MappingRules.Require(whole<=Maximum,"UnitOverflow");
        int scale=digits??0;
        var q=BigInteger.DivRem(n*Powers[scale],d,out var remainder);
        if(digits==null)
        {
            while(!remainder.IsZero && scale<28 && q<=Maximum)
            {
                scale++;
                q=BigInteger.DivRem(n*Powers[scale],d,out remainder);
            }
            MappingRules.Require(remainder.IsZero,"UnitPrecision");
        }
        rounded=!remainder.IsZero;
        if(rounded && (2*remainder>d || 2*remainder==d && !q.IsEven)) q++;
        while(scale>0 && q%10==0) { q/=10; scale--; }
        MappingRules.Require(q<=Maximum,scale==0?"UnitOverflow":"UnitPrecision");
        string text=q.ToString(CultureInfo.InvariantCulture);
        if(scale>0)
        {
            text=text.PadLeft(scale+1,'0');
            text=text.Insert(text.Length-scale,".");
        }
        return value.Coefficient.Sign<0 && !q.IsZero?"-"+text:text;
    }

    internal static Exact Parse(string text,NumberFormatInfo culture)
    {
        text=text.Trim();
        MappingRules.Require(text.Length>0,"UnitNumberEmpty");
        MappingRules.Require(text.Length<=128,"UnitNumberPrecision");
        bool negative=text.StartsWith(culture.NegativeSign,StringComparison.Ordinal);
        if(negative) text=text[culture.NegativeSign.Length..];
        else if(culture.PositiveSign.Length>0 && text.StartsWith(culture.PositiveSign,StringComparison.Ordinal))
            text=text[culture.PositiveSign.Length..];
        var parts=text.Split(culture.NumberDecimalSeparator,3,StringSplitOptions.None);
        MappingRules.Require(parts.Length<=2,"UnitNumberInvalid");
        string integral=parts[0];
        string fraction=parts.Length==2?parts[1]:"";
        MappingRules.Require(parts.Length==1 || fraction.Length>0 && fraction.All(char.IsAsciiDigit),"UnitNumberInvalid");
        string group=culture.NumberGroupSeparator;
        if(group.Length>0 && group.All(char.IsWhiteSpace))
        {
            integral=integral.Replace('\u00A0',' ').Replace('\u202F',' ');
            group=" ";
        }
        var segments=group.Length==0?[integral]:integral.Split(group,StringSplitOptions.None);
        MappingRules.Require(segments.All(s=>s.All(char.IsAsciiDigit)),"UnitNumberInvalid");
        if(segments.Length>1)
        {
            var sizes=culture.NumberGroupSizes;
            int Size(int i)=>sizes.Length==0?0:sizes[Math.Min(i,sizes.Length-1)];
            for(int i=segments.Length-1;i>0;i--)
            {
                int size=Size(segments.Length-1-i);
                MappingRules.Require(size>0 && segments[i].Length==size,"UnitNumberInvalid");
            }
            int leading=Size(segments.Length-1);
            MappingRules.Require(segments[0].Length>0 && (leading==0 || segments[0].Length<=leading),"UnitNumberInvalid");
        }
        string digits=string.Concat(segments)+fraction;
        MappingRules.Require(digits.Length>0,"UnitNumberInvalid");
        var coefficient=BigInteger.Parse(digits,NumberStyles.None,CultureInfo.InvariantCulture);
        return new(negative?-coefficient:coefficient,fraction.Length);
    }
}
