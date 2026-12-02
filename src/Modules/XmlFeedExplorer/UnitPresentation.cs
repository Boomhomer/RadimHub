using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class UnitPresentation
{
    internal static string Quantity(PhysicalQuantity value)=>value switch
    {
        PhysicalQuantity.Length=>"Délka",PhysicalQuantity.Mass=>"Hmotnost",PhysicalQuantity.Volume=>"Objem",
        PhysicalQuantity.Power=>"Výkon",PhysicalQuantity.ElectricCharge=>"Elektrický náboj / kapacita",
        PhysicalQuantity.Duration=>"Doba trvání",_=>"—"
    };
    internal static string Symbol(string? id)=>PhysicalUnits.Find(id)?.Symbol??"—";
    internal static string Origin(UnitOrigin value)=>value switch
    {
        UnitOrigin.Declared=>"Deklarovaná v XML",
        UnitOrigin.ManualVerified=>"Ručně ověřená",
        UnitOrigin.ManualAssumed=>"Ručně předpokládaná",
        UnitOrigin.DefaultVerified=>"Výchozí ověřená",
        UnitOrigin.DefaultAssumed=>"Výchozí předpokládaná",
        UnitOrigin.OverrideVerified=>"Ručně přepsaná · ověřená",
        UnitOrigin.OverrideAssumed=>"Ručně přepsaná · předpokládaná",
        _=>"Neurčená"
    };
    internal static string Source(UnitSourceKind kind)=>kind switch
    {
        UnitSourceKind.Inline=>"Přípona v hodnotě",UnitSourceKind.ValueContext=>"Od elementu hodnoty",
        UnitSourceKind.Ancestor=>"Od nadřazeného elementu",UnitSourceKind.Record=>"Od kořene záznamu",
        UnitSourceKind.ElementName=>"Potvrzená přípona názvu",_=>"—"
    };
    internal static string Source(UnitSource rule)=>rule.Kind switch
    {
        UnitSourceKind.Inline=>Source(rule.Kind),
        UnitSourceKind.Ancestor=>$"Nadřazený {rule.Ancestors} · {rule.Selector}",
        UnitSourceKind.ElementName=>$"Název {rule.Selector} → {Symbol(rule.UnitId)}",
        _=>$"{Source(rule.Kind)} · {rule.Selector}"
    };
    internal static string Axis(DimensionAxis axis)=>axis switch
    { DimensionAxis.Height=>"V",DimensionAxis.Width=>"Š",DimensionAxis.Depth=>"H",_=>"—" };

    internal static string? Error(string code)=>code switch
    {
        "UnitConfiguration"=>"Zkontrolujte konfiguraci jednotek. S normalizací lze kombinovat jen textové transformace.",
        "UnitNameRule"=>"Název musí mít výslovně přiřazenou příponu a jednotku.",
        "UnitDimensionsConfiguration"=>"Zkontrolujte oddělovač, pořadí a vybranou komponentu délky.",
        "UnitMissing"=>"Deklarace jednotky chybí.",
        "UnitEmpty"=>"Deklarace jednotky je prázdná.",
        "UnitUnknown"=>"Deklarovaná jednotka není v registru.",
        "UnitIncompatible"=>"Jednotka má jinou fyzikální veličinu.",
        "UnitAmbiguous"=>"Zdroj jednotky v tomto kontextu vybral více hodnot.",
        "UnitConflict"=>"Deklarace jednotky si odporují.",
        "UnitContextOutsideRecord"=>"Zdroj leží mimo záznam. Použijte cestu uvnitř záznamu nebo pevnou jednotku.",
        "UnitNumberEmpty"=>"Číselná hodnota je prázdná.",
        "UnitNumberInvalid"=>"Číslo neodpovídá nastavené kultuře a oddělovačům.",
        "UnitNumberPrecision"=>"Zdrojové číslo přesáhlo povolenou délku.",
        "UnitNegative"=>"Pole vyžaduje nezápornou hodnotu.",
        "UnitOverflow"=>"Výsledek je mimo rozsah desetinného čísla.",
        "UnitPrecision"=>"Výsledek nelze vyjádřit přesně. Zvolte vhodnou cílovou jednotku nebo zaokrouhlení.",
        "UnitRounding"=>"Počet desetinných míst musí být od 0 do 28.",
        "UnitDimensionCount"=>"Počet komponent nesouhlasí nebo některá komponenta chybí.",
        "UnitDimensionSharing"=>"Společná přípona může být jen za poslední komponentou.",
        "UnitDeclarationTransformed"=>"Textová transformace změnila deklaraci jednotky. Upravte transformaci nebo jednotku výslovně přepište.",
        "SemanticUnitTarget"=>"Cílová jednotka musí odpovídat veličině číselného pole.",
        _=>null
    };

    internal static string Explain(UnitProvenance value)
    {
        string text=$"{Symbol(value.SourceUnit)} → {Symbol(value.TargetUnit)} · {Origin(value.Origin)}";
        if(value.DeclarationSource is { } kind) text+=" · "+Source(kind);
        if(value.Declared.Length>0) text+=" · XML "+string.Join(" / ",value.Declared.Select(s=>s.Length==0?"(prázdná)":s));
        if(value.InlineChange is { } change)
            text+=$" · přípona {change.Original??"(chybí)"} → {change.Transformed??"(chybí)"}";
        if(value.RecognizedUnit!=null && value.RecognizedUnit!=value.SourceUnit)
            text+=" · rozpoznaná "+Symbol(value.RecognizedUnit);
        if(value.Component!=null)
            text+=" · komponenta "+(value.ComponentAxis is { } axis?Axis(axis)+" · ":"")+value.Component;
        if(value.Issue!=null)
        {
            string issue=(value.IssueAxis is { } issueAxis?"Osa "+Axis(issueAxis)+" · ":"")+Error(value.Issue);
            text=value.ResultIndex==null?issue+" · "+text:text+" · "+issue;
        }
        if(value.Rounded) text+=" · zaokrouhleno";
        return text;
    }

    internal static string Describe(UnitNormalization? value)
    {
        if(value==null) return "Bez normalizace";
        var lines=new List<string> {Quantity(value.Target.Quantity)+" · "+Symbol(value.Target.UnitId)};
        lines.AddRange(value.Sources.Select(Source));
        Add("Pevná",value.Fixed);Add("Výchozí",value.Default);Add("Přepsání",value.Override);
        if(value.Split is { } s) lines.Add($"Rozměry {string.Join(s.Separator,s.Order.Select(Axis))} · komponenta {s.Index+1} · "+
            (s.Units==DimensionUnits.Shared?"společná jednotka":"samostatné jednotky"));
        if(value.RoundDigits is int digits) lines.Add($"Zaokrouhlení na {digits} míst");
        lines.Add(value.NonNegative?"Vyžaduje nezápornou hodnotu":"Může být záporná");
        return string.Join(Environment.NewLine,lines);

        void Add(string label,ManualUnit? unit)
        {
            if(unit!=null) lines.Add(label+" · "+Symbol(unit.UnitId)+" · "+(unit.Verified?"ověřená":"předpokládaná"));
        }
    }
}
