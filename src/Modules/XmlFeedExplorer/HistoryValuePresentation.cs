using System.Globalization;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed class HistoryValueSettings
{
    private readonly CheckedListBox fields;
    private readonly FluentCheckBox raw,set,historical,assumed;
    private readonly TextBox absolute,relative;
    private readonly Func<ComparisonPriceContext?> price;
    internal Control FieldPanel {get;}
    internal Control RulesPanel {get;}
    internal Control PricePanel {get;}

    internal HistoryValueSettings(string prefix,SemanticSchema schema,HistoryValueOptions? previous)
    {
        var definitions=schema.Fields.OrderBy(f=>f.Archived).ThenBy(f=>f.Name,StringComparer.CurrentCulture).ToArray();
        var defaults=schema.Fields.Where(f=>!f.Archived && f.Key is "purchase_price" or "stock" or "name").Select(f=>f.Id).ToArray();
        fields=new(){Name=prefix+"FieldChoices",AccessibleName="Sledovaná sémantická pole",Dock=DockStyle.Fill,CheckOnClick=true,IntegralHeight=false};
        foreach(var field in definitions)
            fields.Items.Add(new Option<Guid>(field.Id,field.Name+(field.Archived?" · archivováno":"")),(previous?.Fields??defaults).Contains(field.Id));
        FieldPanel=ExplorerUi.Rows((ExplorerUi.Label("Vyberte 1 až 12 sémantických polí."),false),(fields,true));
        raw=Check(prefix+"Raw","Porovnávat původní hodnoty",previous?.Raw==true);
        set=Check(prefix+"AsSet","Porovnat více hodnot jako množinu",previous?.AsSet==true);
        historical=Check(prefix+"HistoricalUnits","Povolit nedoložené historické jednotky podmíněně",previous?.AllowHistoricalUnits==true);
        assumed=Check(prefix+"AssumedUnits","Povolit předpokládané jednotky podmíněně",previous?.AllowAssumedUnits==true);
        absolute=ExplorerUi.TextBox(prefix+"Absolute",previous?.AbsoluteTolerance.ToString(CultureInfo.CurrentCulture)??"0",32);
        relative=ExplorerUi.TextBox(prefix+"Relative",previous?.RelativeTolerance.ToString(CultureInfo.CurrentCulture)??"0",32);
        var rules=ExplorerUi.FormFields();
        ExplorerUi.Field(rules,"Znění hodnot",raw);
        ExplorerUi.Field(rules,"Více hodnot",set);
        ExplorerUi.Field(rules,"Absolutní tolerance",absolute);
        ExplorerUi.Field(rules,"Relativní tolerance (%)",relative);
        ExplorerUi.Field(rules,"Historické jednotky",historical);
        ExplorerUi.Field(rules,"Předpoklady jednotek",assumed);
        RulesPanel=rules;
        (PricePanel,price)=QualityDialogs.PricePanel(prefix,definitions,previous?.Price,false);
    }

    internal HistoryValueOptions? Read()
    {
        var selected=fields.CheckedItems.Cast<Option<Guid>>().Select(x=>x.Value).ToArray();
        if(selected.Length is <1 or >ComparisonSession.FieldLimit || !decimal.TryParse(absolute.Text,out decimal a) ||
            !decimal.TryParse(relative.Text,out decimal r) || a<0 || r<0) return null;
        return new(selected,raw.Checked,set.Checked,a,r,historical.Checked,assumed.Checked,price());
    }

    internal void AddTabs(TabControl tabs)
    {
        tabs.TabPages.Add(ExplorerUi.Tab("Sledovaná pole",FieldPanel));
        tabs.TabPages.Add(ExplorerUi.Tab("Pravidla hodnot",RulesPanel));
        tabs.TabPages.Add(ExplorerUi.Tab("Cenový základ",PricePanel));
    }
}

internal static class HistoryValuePresentation
{
    internal static string State(HistoryValueState state)=>state switch
    {
        HistoryValueState.Equal=>"Beze změny",HistoryValueState.Changed=>"Změna",HistoryValueState.NewlyAvailable=>"Nově dostupná",
        HistoryValueState.NoLongerAvailable=>"Již nedostupná",HistoryValueState.Missing=>"Chybí",HistoryValueState.Empty=>"Prázdná",
        HistoryValueState.Unindexed=>"Není indexována",HistoryValueState.Incomplete=>"Neúplná",HistoryValueState.Ambiguous=>"Nejednoznačná",
        HistoryValueState.Omitted=>"Vynechání · nesrovnatelná",_=>"Nesrovnatelná"
    };
    internal static string Cause(HistoryValueCause cause)=>cause switch
    {
        HistoryValueCause.Source=>"Zdrojová hodnota",HistoryValueCause.Interpretation=>"Změna interpretace",
        HistoryValueCause.Both=>"Zdroj a mapování",HistoryValueCause.Uncertain=>"Příčina není doložena",
        HistoryValueCause.Incomparable=>"Hodnoty nejsou srovnatelné",_=>"—"
    };
    internal static string Value(string[] values)=>IndexedValuePresentation.Display(values);
    internal static string Evidence(string[] values,QualityValueCoverage coverage,IndexedOmission[]? omissions=null)
    {
        coverage&=~QualityValueCoverage.IndexOmission;
        return (coverage==QualityValueCoverage.Complete?"":coverage==QualityValueCoverage.Unknown?"⟨neověřeno⟩ ":"⟨neúplné⟩ ")+
            IndexedValuePresentation.Display(values,omissions);
    }
    internal static string Diagnostic(string? value)=>value switch
    {
        null=>"—","PriceBasis"=>"Nedoložená měna, daňový nebo množstevní základ","PriceMismatch"=>"Rozdílný cenový základ",
        "Meaning"=>"Historická definice má jiný význam","Limited" or "InputsPartial"=>"Omezené indexované údaje",
        "ValueOmitted"=>"Vynecháno při překročení limitu",
        "ZeroReference"=>"Výchozí nula. Relativní změna není definovaná","InvalidNumber"=>"Neplatné nebo nepřesné číslo",
        "DifferenceOverflow"=>"Rozdíl přesahuje podporovanou přesnost","HistoricalUnit"=>"Nedoložená historická jednotka",
        "AssumedUnit"=>"Jednotka používá předpoklad","UnitTarget"=>"Neslučitelná jednotka",
        "UnitEvidenceUnavailable"=>"Neúplný doklad o jednotce","UnknownUnitTarget"=>"Neznámý cíl normalizace",_=>value
    };

    internal static string Provenance(UnitProvenance?[] units)=>units.Length==0?"—":string.Join(" · ",units.Select(unit=>
        unit==null?"Bez dokladu":$"{unit.SourceUnit??"?"} → {unit.TargetUnit} · {unit.Origin} · v{unit.InterpretationVersion}"));
    internal static string Significant(decimal value)=>value.ToString("0.############################",CultureInfo.CurrentCulture);
    internal static SearchClipboardCell Clipboard(string text,decimal? number,bool conditional,bool limited)
    {
        if(conditional) return new("⟨podmíněno⟩ "+text,Limited:limited);
        if(limited) return new(text,Limited:true);
        return number is decimal n?new(n.ToString("0.############################",CultureInfo.InvariantCulture),Number:true):new(text);
    }
    internal static string SideValues(HistoryValueSide side,bool raw=false)=>raw
        ? Evidence(side.Original,side.OriginalCoverage,IndexedValueEvidence.Select(side.Omissions,true))
        : Evidence(side.Interpreted,side.InterpretedCoverage,side.Omissions);

    internal static string SideSummary(HistoryValueSide side)
    {
        var g=side.Generation;
        // Nahoře hodnota a její původ srozumitelně; identifikátory pro dohledání jsou pod „Podrobnosti“.
        return $"Získáno {HistorySelectionDialog.When(g.Acquired)} · indexace {HistorySelectionDialog.When(g.Index.Created)}"+
            $" · aktivace {HistorySelectionDialog.When(g.Index.Activated)}\r\n"+
            $"Původní {SideValues(side,true)}\r\n"+
            $"Interpretovaná {SideValues(side)}\r\nJednotka {side.Cell.Unit??"—"} · {Provenance(side.Units)}\r\n"+
            $"Cenový základ {(side.PriceBasis==null?"—":string.Join(" / ",side.PriceBasis))}\r\n"+
            $"Diagnostika {Diagnostic(side.Cell.Diagnostic)}"+
            (side.Cell.Conditional?" · Podmíněná hodnota":"")+
            (g.SnapshotAvailable?"":"\r\nPůvodní XML už není uložené. Lze otevřít indexovaný záznam.")+
            "\r\n\r\nPodrobnosti\r\n"+
            $"Režim indexu {FeedText.Index(g.Index.Definition.Mode)}\r\n"+
            $"Generace {g.Id}\r\nAkvizice {g.Index.Identity.AcquisitionId?.ToString()??"—"}\r\n"+
            $"Mapovací revize {g.Index.Identity.RevisionId?.ToString()??"—"}";
    }
}
