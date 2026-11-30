using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class AnalysisSection
{
    private async Task Configure(CancellationToken ct)
    {
        await LoadChoices(ct);
        using var dialog=ExplorerUi.Dialog(this,"Nastavení porovnání feedů",new(960,730));
        dialog.Name="AnalysisSettings";
        var previous=_request??DefaultRequest();
        var tabs=MappingTabs("AnalysisSettingsTabs","Rozsah, pole a pravidla");
        var available=_schema.Fields.OrderBy(f=>f.Archived).ThenBy(f=>f.Name,StringComparer.CurrentCulture).ToArray();
        var feeds=_library.Feeds.OrderBy(f=>f.Name,StringComparer.CurrentCulture).ToArray();
        var all=Check("AnalysisAllFeeds","Všechny feedy",previous?.Scope.All??true);
        var feedList=List("AnalysisFeedChoices","Jednotlivé feedy",feeds.Select(f=>(f.Id,f.Name)),previous?.Scope.Feeds);
        var groupList=List("AnalysisGroupChoices","Skupiny feedů",_library.Groups.Select(g=>(g.Id,g.Name)),previous?.Scope.Groups);
        var fieldList=List("AnalysisFieldChoices","Porovnávaná pole",available.Select(f=>(f.Id,Label(f))),previous?.Fields);
        all.CheckedChanged+=(_,_)=>feedList.Enabled=groupList.Enabled=!all.Checked;
        feedList.Enabled=groupList.Enabled=!all.Checked;
        var panel=ExplorerUi.FormFields();
        var reference=Choice("AnalysisReference","Bez referenčního feedu",feeds.Select(f=>(f.Id,f.Name)),previous?.Reference);
        ExplorerUi.Field(panel,"Referenční feed",reference);
        var key=new ComboBox[ComparisonSession.IdentityLimit];
        for(int i=0;i<key.Length;i++)
        {
            key[i]=Choice($"AnalysisIdentity{i+1}",i==0?"Vyberte textové pole":"Bez další komponenty",
                available.Where(f=>f.Type==Interpretation.Text).Select(f=>(f.Id,Label(f))),
                previous!=null && i<previous.Identity.Length?previous.Identity[i]:null);
            ExplorerUi.Field(panel,$"Identita · {i+1}. složka",key[i]);
        }
        var scope=new TableLayoutPanel {ColumnCount=3,RowCount=2,Dock=DockStyle.Fill,Margin=new(3)};
        for(int i=0;i<3;i++) scope.ColumnStyles.Add(new(SizeType.Percent,100f/3));
        scope.RowStyles.Add(new(SizeType.AutoSize));scope.RowStyles.Add(new(SizeType.Percent,100));
        scope.Controls.Add(ExplorerUi.Label("Jednotlivé feedy"),0,0);
        scope.Controls.Add(ExplorerUi.Label("Skupiny feedů"),1,0);
        scope.Controls.Add(ExplorerUi.Label("Porovnávaná pole · nejvýše 12"),2,0);
        scope.Controls.Add(feedList,0,1);scope.Controls.Add(groupList,1,1);scope.Controls.Add(fieldList,2,1);
        tabs.TabPages.Add(ExplorerUi.Tab("Rozsah a pole",ExplorerUi.Rows((panel,false),(all,false),(scope,true))));

        var ignore=Check("AnalysisIgnoreCase","Ignorovat velikost písmen",previous?.IgnoreCase??false);
        var trim=Check("AnalysisTrimIdentity","Oříznout okrajové mezery",previous?.TrimIdentity??false);
        var raw=Check("AnalysisRaw","Porovnávat původní znění místo interpretovaných hodnot",previous?.Raw??false);
        var asSet=Check("AnalysisAsSet","Porovnat jako množinu bez ohledu na pořadí a opakování",previous?.AsSet??false);
        var assumed=Check("AnalysisAssumedUnits","Podmíněně zahrnout předpokládané, výchozí a přepsané jednotky",previous?.AllowAssumedUnits??false);
        var historical=Check("AnalysisHistoricalUnits","Podmíněně zahrnout historické a nedoložené jednotky",previous?.AllowHistoricalUnits??false);
        var absolute=ExplorerUi.TextBox("AnalysisAbsolute",previous?.AbsoluteTolerance.ToString(System.Globalization.CultureInfo.CurrentCulture)??"0",32);
        var relative=ExplorerUi.TextBox("AnalysisRelative",previous?.RelativeTolerance.ToString(System.Globalization.CultureInfo.CurrentCulture)??"0",32);
        var rules=ExplorerUi.FormFields();
        ExplorerUi.Field(rules,"Identifikátory",ignore);
        ExplorerUi.Field(rules,"Mezery",trim);
        ExplorerUi.Field(rules,"Hodnoty",raw);
        ExplorerUi.Field(rules,"Více hodnot",asSet);
        ExplorerUi.Field(rules,"Absolutní tolerance",absolute);
        ExplorerUi.Field(rules,"Relativní tolerance (%)",relative);
        ExplorerUi.Field(rules,"Jednotky",assumed);
        ExplorerUi.Field(rules,"Historická data",historical);
        tabs.TabPages.Add(ExplorerUi.Tab("Pravidla porovnání",rules));

        var prices=ExplorerUi.FormFields();
        var context=previous?.Price??new();
        var currency=Choice("AnalysisCurrency","Výchozí sémantické pole Měna",available.Select(f=>(f.Id,Label(f))),context.Currency);
        var tax=Choice("AnalysisTax","Bez pole daňového základu",available.Select(f=>(f.Id,Label(f))),context.TaxBasis);
        var quantity=Choice("AnalysisQuantity","Bez pole množstevního základu",available.Select(f=>(f.Id,Label(f))),context.QuantityBasis);
        var assumeCurrency=ExplorerUi.TextBox("AnalysisAssumeCurrency",context.AssumeCurrency,3);
        var assumeTax=ExplorerUi.TextBox("AnalysisAssumeTax",context.AssumeTaxBasis,64);
        var assumeQuantity=ExplorerUi.TextBox("AnalysisAssumeQuantity",context.AssumeQuantityBasis,64);
        ExplorerUi.Field(prices,"Pole měny",currency);
        ExplorerUi.Field(prices,"Pole daňového základu",tax);
        ExplorerUi.Field(prices,"Pole množstevního základu",quantity);
        ExplorerUi.Field(prices,"Předpokládaná měna (ISO)",assumeCurrency);
        ExplorerUi.Field(prices,"Předpokládaný daňový základ",assumeTax);
        ExplorerUi.Field(prices,"Předpokládaný množstevní základ",assumeQuantity);
        var priceHint=ExplorerUi.Label("Příklad předpokladu: CZK, netto, 1 ks. Předpoklad platí jen při chybějícím údaji a výsledek bude podmíněný.");
        tabs.TabPages.Add(ExplorerUi.Tab("Ceny",ExplorerUi.Rows((prices,false),(priceHint,false))));

        var status=ExplorerUi.Label("Složený klíč respektuje pořadí zvolených polí.");
        var footer=ExplorerUi.Actions();
        ComparisonRequest? selected=null;
        var apply=Button(footer,"Použít nastavení","AnalysisUseSettings",151,Save,true);
        var close=Button(footer,"Zrušit","AnalysisCloseSettings",84,()=>dialog.DialogResult=DialogResult.Cancel);
        dialog.AcceptButton=apply;dialog.CancelButton=close;
        dialog.Controls.Add(ExplorerUi.Rows((tabs,true),(status,false),(footer,false)));
        ExplorerUi.Theme(dialog,_dark);
        var colors=ControlTokens.For(_dark);
        foreach(var box in new[]{feedList,groupList,fieldList}) {box.BackColor=colors.Panel;box.ForeColor=colors.Text;}
        if(ShowOwned(dialog)!=DialogResult.OK || selected==null) return;
        ct.ThrowIfCancellationRequested();
        await ReleaseRun();
        _request=selected;
        _metrics.Text="Nastavení je připravené. Spusťte nové porovnání.";
        _status.Text="";
        PreferencesChanged?.Invoke(this,EventArgs.Empty);

        void Save()
        {
            var keys=key.Select(Chosen).OfType<Guid>().ToArray();
            var columns=Checked(fieldList);
            var chosenFeeds=Checked(feedList);
            var chosenGroups=Checked(groupList);
            var candidate=Chosen(reference);
            var eligible=feeds.Where(f=>all.Checked || chosenFeeds.Contains(f.Id) || f.Groups.Any(chosenGroups.Contains)).ToArray();
            if(Chosen(key[0])==null || keys.Distinct().Count()!=keys.Length || columns.Length>ComparisonSession.FieldLimit ||
                eligible.Length is <1 or >ComparisonSession.FeedLimit)
            {status.Text="Zvolte 1 až 32 feedů, jedinečná pole identity a nejvýše 12 porovnávaných polí.";return;}
            if(candidate is Guid id && !eligible.Any(f=>f.Id==id)) {status.Text="Referenční feed musí být ve zvoleném rozsahu.";return;}
            if(!decimal.TryParse(absolute.Text,out decimal a) || !decimal.TryParse(relative.Text,out decimal r) || a<0 || r<0)
            {status.Text="Zadejte nezápornou absolutní a relativní toleranci.";return;}
            selected=new(new(chosenFeeds,chosenGroups,all.Checked),keys,columns,candidate,ignore.Checked,trim.Checked,
                raw.Checked,asSet.Checked,a,r,assumed.Checked,historical.Checked,new(Chosen(currency),Chosen(tax),Chosen(quantity),
                    Supplied(assumeCurrency),Supplied(assumeTax),Supplied(assumeQuantity)));
            dialog.DialogResult=DialogResult.OK;
        }
    }

    private sealed record ChoiceItem(Guid? Id,string Text) {public override string ToString()=>Text;}
    private static string Label(SemanticField field)=>field.Name+(field.Archived?" · archivováno":"");
    private static FluentComboBox Choice(string key,string empty,IEnumerable<(Guid Id,string Caption)> values,Guid? selected)
    {
        var control=ExplorerUi.Choice(key,empty);
        var choices=new[]{new ChoiceItem(null,empty)}.Concat(values.Select(v=>new ChoiceItem(v.Id,v.Caption))).ToArray();
        control.Items.AddRange(choices);
        control.SelectedIndex=Math.Max(0,Array.FindIndex(choices,x=>x.Id==selected));
        return control;
    }
    private static Guid? Chosen(ComboBox box)=>(box.SelectedItem as ChoiceItem)?.Id;
    private static CheckedListBox List(string key,string accessible,IEnumerable<(Guid Id,string Caption)> entries,Guid[]? selected)
    {
        var box=new CheckedListBox {Name=key,AccessibleName=accessible,Dock=DockStyle.Fill,CheckOnClick=true,IntegralHeight=false};
        foreach(var entry in entries) box.Items.Add(new ChoiceItem(entry.Id,entry.Caption),selected?.Contains(entry.Id)==true);
        return box;
    }
    private static Guid[] Checked(CheckedListBox box)=>box.CheckedItems.Cast<ChoiceItem>().Select(x=>x.Id!.Value).ToArray();
    private static string? Supplied(TextBox value)=>string.IsNullOrWhiteSpace(value.Text)?null:value.Text.Trim();
}
