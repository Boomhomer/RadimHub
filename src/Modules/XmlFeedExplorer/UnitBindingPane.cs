using RadimHub.Controls;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed class UnitBindingPane : Panel
{
    private enum Mode { Off, Fixed, Declared, Default, Override }
    private readonly UnitTarget _target;
    private readonly FluentComboBox _mode, _unit, _round;
    private readonly FluentCheckBox _verified, _nonNegative;
    private readonly List<UnitSource> _rules;
    private readonly ListBox _list=new() {Name="UnitSourceRules",Dock=DockStyle.Fill,Height=112,IntegralHeight=false};
    private DimensionSplit? _split;

    public UnitBindingPane(UnitTarget target,UnitNormalization? current,bool dark,bool readOnly,Func<string?> selectedPath)
    {
        _target=target;
        _split=current?.Split;
        _rules=current?.Sources.ToList()??[];
        Dock=DockStyle.Fill;
        AutoScroll=true;
        var mode=current switch
        {
            null=>Mode.Off, {Fixed:not null}=>Mode.Fixed,{Override:not null}=>Mode.Override,{Default:not null}=>Mode.Default,_=>Mode.Declared
        };
        _mode=Options("UnitMode","Normalizace jednotek",Enum.GetValues<Mode>(),mode,ModeText);
        var manual=current?.Fixed??current?.Override??current?.Default;
        _unit=Units("UnitManualChoice",target,manual?.UnitId??target.UnitId);
        _verified=Check("UnitManualVerified","Zdrojová jednotka byla ověřena",manual?.Verified??false);
        _nonNegative=Check("UnitNonNegative","Vyžadovat nezápornou hodnotu",current?.NonNegative??true);
        _round=Options<int?>("UnitRoundDigits","Přesnost",new int?[]{null}.Concat(Enumerable.Range(0,29).Select(i=>(int?)i)),
            current?.RoundDigits,i=>i?.ToString(System.Globalization.CultureInfo.InvariantCulture)??"Bez zaokrouhlení");
        var modeFields=ExplorerUi.FormFields();
        ExplorerUi.Field(modeFields,"Fyzikální veličina",ExplorerUi.Label(UnitPresentation.Quantity(target.Quantity)));
        ExplorerUi.Field(modeFields,"Cílová jednotka pole",ExplorerUi.Label(UnitPresentation.Symbol(target.UnitId)));
        ExplorerUi.Field(modeFields,"Normalizace",_mode);
        var manualFields=ExplorerUi.FormFields();
        ExplorerUi.Field(manualFields,"Ručně určená jednotka",_unit);
        ExplorerUi.Field(manualFields,"Původ",_verified);
        var ruleActions=ExplorerUi.Actions();
        Action(ruleActions,"Přidat zdroj…","UnitAddSource",106,()=>Edit(true));
        Action(ruleActions,"Upravit…","UnitEditSource",82,()=>Edit(false));
        Action(ruleActions,"Odebrat","UnitRemoveSource",81,()=>
        {
            if(_list.SelectedIndex<0) return;
            int n=_list.SelectedIndex;
            _rules.RemoveAt(n);
            RefreshList(n);
        });
        Action(ruleActions,"↑","UnitSourceUp",34,()=>Move(-1));
        Action(ruleActions,"↓","UnitSourceDown",34,()=>Move(1));
        var sources=ExplorerUi.Rows((ExplorerUi.Label("Deklarace se ověřují v pořadí. Výchozí jednotka platí při chybějící deklaraci."),false),
            (_list,false),(ruleActions,false));
        sources.AutoSize=true;
        var preferences=ExplorerUi.FormFields();
        ExplorerUi.Field(preferences,"Desetinná místa",_round);
        ExplorerUi.Field(preferences,"Rozsah",_nonNegative);
        var splitActions=ExplorerUi.Actions();
        var splitLabel=ExplorerUi.Label("");
        Action(splitActions,"Rozdělení rozměrů…","UnitDimensions",170,()=>
        {
            if(EditSplit(this,_split,dark) is { } choice)
            {
                _split=choice.Value;
                ShowSplit();
            }
        });
        splitActions.Controls.Add(splitLabel);
        preferences.Controls.Add(new Label(),0,preferences.RowCount);
        preferences.Controls.Add(splitActions,1,preferences.RowCount++);
        if(target.Quantity!=PhysicalQuantity.Length) splitActions.Visible=false;
        var body=ExplorerUi.Rows((modeFields,false),(manualFields,false),(sources,false),(preferences,false));
        body.Dock=DockStyle.Top;
        body.AutoSize=true;
        body.AutoSizeMode=AutoSizeMode.GrowAndShrink;
        body.Padding=new(4);
        Controls.Add(body);
        _mode.SelectedIndexChanged+=(_,_)=>ShowMode();
        RefreshList(0);
        ShowSplit();
        ShowMode();
        if(readOnly)
        {
            _mode.Enabled=manualFields.Enabled=ruleActions.Enabled=preferences.Enabled=false;
        }

        void ShowMode()
        {
            Mode selection=Value<Mode>(_mode);
            manualFields.Visible=selection is Mode.Fixed or Mode.Default or Mode.Override;
            sources.Visible=selection is Mode.Declared or Mode.Default or Mode.Override;
            preferences.Visible=selection!=Mode.Off;
        }
        void ShowSplit()=>splitLabel.Text=_split is { } s
            ?$"{string.Join(" "+s.Separator+" ",s.Order.Select(UnitPresentation.Axis))} · komponenta {s.Index+1}":"Jedna hodnota";

        void Edit(bool add)
        {
            int index=_list.SelectedIndex;
            if(add?_rules.Count>=8:index<0) return;
            var draft=add?new(UnitSourceKind.ValueContext,"@unit"):_rules[index];
            var updated=EditRule(this,target,draft,dark,selectedPath);
            if(updated==null) return;
            if(add) {index=_rules.Count;_rules.Add(updated);}
            else _rules[index]=updated;
            RefreshList(index);
        }
        void Move(int delta)
        {
            int old=_list.SelectedIndex,next=old+delta;
            if(old<0 || next<0 || next>=_rules.Count) return;
            (_rules[old],_rules[next])=(_rules[next],_rules[old]);
            RefreshList(next);
        }
    }

    public UnitNormalization? Read()
    {
        var mode=Value<Mode>(_mode);
        if(mode==Mode.Off) return null;
        var manual=new ManualUnit(Value<PhysicalUnit>(_unit).Id,_verified.Checked);
        return new(_target,mode==Mode.Fixed?[]:_rules.ToArray(),mode==Mode.Fixed?manual:null,
            mode==Mode.Default?manual:null,mode==Mode.Override?manual:null,_split,Value<int?>(_round),_nonNegative.Checked);
    }

    private void RefreshList(int index)
    {
        _list.Items.Clear();
        _list.Items.AddRange(_rules.Select(UnitPresentation.Source).Cast<object>().ToArray());
        if(_rules.Count>0) _list.SelectedIndex=Math.Clamp(index,0,_rules.Count-1);
    }

    internal static FluentComboBox Units(string name, UnitTarget target,string selected)
    {
        var units=PhysicalUnits.All.Where(u=>u.Quantity==target.Quantity).ToArray();
        return Options(name,"Jednotka",units,units.FirstOrDefault(u=>u.Id==selected)??units[0],u=>u.Symbol);
    }

    private static string ModeText(Mode mode)=>mode switch
    {
        Mode.Off=>"Vypnuto",Mode.Fixed=>"Pevná jednotka",Mode.Declared=>"Deklarace z XML",
        Mode.Default=>"Deklarace z XML nebo výchozí jednotka",_=>"Ručně přepsat deklaraci"
    };

    private static UnitSource? EditRule(Control parent,UnitTarget target,UnitSource current,bool dark,Func<string?> selectedPath)
    {
        using var dialog=ExplorerUi.Dialog(parent,"Zdroj jednotky",new(700,430));
        dialog.Name="UnitSourceDialog";
        var kind=Options("UnitSourceKind","Získání jednotky",Enum.GetValues<UnitSourceKind>(),current.Kind,UnitPresentation.Source);
        var path=ExplorerUi.TextBox("UnitSourcePath",current.Selector,512);
        var levels=new NumericUpDown {Name="UnitSourceAncestors",Minimum=1,Maximum=16,Value=Math.Clamp(current.Ancestors,1,16)};
        var suffix=Units("UnitSourceNameUnit",target,current.UnitId??target.UnitId);
        var hint=ExplorerUi.Label("");
        hint.MaximumSize=new(645,0);
        var fields=ExplorerUi.FormFields();
        ExplorerUi.Field(fields,"Zdroj",kind);
        ExplorerUi.Field(fields,"Relativní cesta / přípona",path);
        ExplorerUi.Field(fields,"Počet úrovní vzhůru",levels);
        ExplorerUi.Field(fields,"Jednotka přípony názvu",suffix);
        var tools=ExplorerUi.Actions();
        Action(tools,"Použít vybranou cestu stromu","UnitUseTreeSelection",220,()=>
        {
            if(selectedPath() is not string choice) { hint.Text="Ve zdrojovém stromu vyberte uzel uvnitř záznamu."; return; }
            kind.SelectedItem=new Option<UnitSourceKind>(UnitSourceKind.Record,UnitPresentation.Source(UnitSourceKind.Record));
            path.Text=choice;
        });
        ExplorerUi.Field(fields,"Cesta od kořene záznamu",tools);
        void Enable()
        {
            var v=Value<UnitSourceKind>(kind);
            path.Enabled=v!=UnitSourceKind.Inline;
            levels.Enabled=v==UnitSourceKind.Ancestor;
            suffix.Enabled=v==UnitSourceKind.ElementName;
            hint.Text=v switch
            {
                UnitSourceKind.Inline=>"Příklad 1500 g. Přípona se čte až za číslem.",
                UnitSourceKind.ValueContext=>"Použijte například @unit. Každý výskyt hodnoty má vlastní kontext.",
                UnitSourceKind.Ancestor=>"Pro VALUE uvnitř WEIGHT zadejte jednu úroveň a cestu UNIT nebo @unit.",
                UnitSourceKind.Record=>"Použijte například WEIGHT_UNIT. Cesta musí být relativní k mapovanému záznamu.",
                _=>"Zadejte přesnou příponu, například _KG, a jednotku, kterou potvrzujete."
            };
        }
        kind.SelectedIndexChanged+=(_,_)=>Enable();
        Enable();
        UnitSource? result=null;
        return FinishDialog(dialog,fields,hint,()=>
        {
            var v=Value<UnitSourceKind>(kind);
            if(v!=UnitSourceKind.Inline && path.Text.Trim().Length==0) {hint.Text="Doplňte cestu nebo potvrzovanou příponu.";return false;}
            result=new(v,v==UnitSourceKind.Inline?"":path.Text.Trim(),v==UnitSourceKind.Ancestor?(int)levels.Value:0,
                v==UnitSourceKind.ElementName?Value<PhysicalUnit>(suffix).Id:null);
            return true;
        },dark,"Použít zdroj","UnitSourceApply")?result:null;
    }

    private sealed record SplitChoice(DimensionSplit? Value);

    private static SplitChoice? EditSplit(Control parent,DimensionSplit? current,bool dark)
    {
        using var dialog=ExplorerUi.Dialog(parent,"Kombinované rozměry",new(690,492));
        dialog.Name="UnitDimensionsDialog";
        var enabled=Check("UnitSplitEnabled","Rozdělit hodnotu na komponenty",current!=null);
        const string custom="Vlastní…";
        string value=current?.Separator??"x";
        bool preset=value is "x" or "×" or ";";
        var separator=Options("UnitDimensionSeparator","Oddělovač",new[]{"x","×",";",custom},preset?value:custom,s=>s);
        var literal=ExplorerUi.TextBox("UnitCustomSeparator",preset?"":value,DimensionSplit.SeparatorLimit);
        literal.Enabled=!preset;
        var axes=Enum.GetValues<DimensionAxis>();
        var orders=axes.SelectMany(a=>axes.Where(b=>a!=b).Select(b=>new[]{a,b,axes.Single(c=>c!=a && c!=b)})).ToArray();
        var all=orders.Concat(orders.Select(o=>o.Take(2).ToArray())).ToArray();
        var selected=all.FirstOrDefault(o=>current!=null && o.SequenceEqual(current.Order))??all[0];
        var order=Options("UnitDimensionOrder","Pořadí",all,selected,o=>string.Join(" · ",o.Select(UnitPresentation.Axis)));
        var index=new NumericUpDown {Name="UnitDimensionIndex",Minimum=1,Maximum=selected.Length,Value=(current?.Index??0)+1};
        order.SelectedIndexChanged+=(_,_)=>index.Maximum=Value<DimensionAxis[]>(order).Length;
        var units=Options("UnitDimensionSharing","Jednotky komponent",Enum.GetValues<DimensionUnits>(),current?.Units??DimensionUnits.Shared,
            s=>s==DimensionUnits.Shared?"Společná · případná přípona je na konci":"Jednotka každé komponenty zvlášť");
        var fields=ExplorerUi.FormFields();
        ExplorerUi.Field(fields,"Rozdělení",enabled);
        ExplorerUi.Field(fields,"Oddělovač",separator);
        ExplorerUi.Field(fields,"Vlastní oddělovač",literal);
        ExplorerUi.Field(fields,"Počet a pořadí",order);
        ExplorerUi.Field(fields,"Komponenta tohoto pole",index);
        ExplorerUi.Field(fields,"Jednotky",units);
        const string guidance="V je výška, Š šířka a H hloubka. Pořadí zvolte podle dokumentace feedu.";
        var hint=ExplorerUi.Label(guidance);
        literal.TextChanged+=(_,_)=>ClearValidation();
        enabled.CheckedChanged+=(_,_)=>ClearValidation();
        separator.SelectedIndexChanged+=(_,_)=>
        {
            literal.Enabled=Value<string>(separator)==custom;
            ClearValidation();
        };
        SplitChoice? result=null;
        return FinishDialog(dialog,fields,hint,()=>
        {
            string token=Value<string>(separator)==custom?literal.Text:Value<string>(separator);
            if(enabled.Checked && !DimensionSplit.ValidSeparator(token))
            {
                literal.InvalidInput=true;
                hint.Text="Zadejte doslovný oddělovač o délce 1 až 32 znaků. Mezery se zachovají.";
                return false;
            }
            result=new(enabled.Checked?new(token,Value<DimensionAxis[]>(order),(int)index.Value-1,Value<DimensionUnits>(units)):null);
            return true;
        },dark,"Použít rozdělení","UnitDimensionApply")?result:null;

        void ClearValidation()
        {
            literal.InvalidInput=false;
            hint.Text=guidance;
        }
    }
}
