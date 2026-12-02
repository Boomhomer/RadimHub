using System.Globalization;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class QualityDialogs
{
    internal static QualityPreferences? Scope(Control owner,FeedLibrary library,SemanticSchema schema,QualityPreferences current,
        bool dark,bool duplicates,Func<Form,DialogResult> show)
    {
        string prefix=duplicates?"Duplicates":"Quality";
        using var dialog=ExplorerUi.Dialog(owner,duplicates?"Rozsah a klíč duplicit":"Rozsah kontroly kvality",new(835,655));
        dialog.Name=prefix+"ScopeWindow";
        var tabs=MappingTabs(prefix+"ScopeTabs","Rozsah a identita");
        var all=Check(prefix+"AllFeeds","Všechny feedy",current.Scope.All);
        var byFeed=List(prefix+"FeedChoices","Jednotlivé feedy",library.Feeds.Select(x=>(x.Id,x.Name)),current.Scope.Feeds,dark);
        var byGroup=List(prefix+"GroupChoices","Skupiny feedů",library.Groups.Select(x=>(x.Id,x.Name)),current.Scope.Groups,dark);
        byFeed.Enabled=byGroup.Enabled=!all.Checked;
        all.CheckedChanged+=(_,_)=>byFeed.Enabled=byGroup.Enabled=!all.Checked;
        var split=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        split.ColumnStyles.Add(new(SizeType.Percent,50));split.ColumnStyles.Add(new(SizeType.Percent,50));
        split.Controls.Add(ExplorerUi.Rows((ExplorerUi.Label("Jednotlivé feedy"),false),(byFeed,true)),0,0);
        split.Controls.Add(ExplorerUi.Rows((ExplorerUi.Label("Skupiny feedů"),false),(byGroup,true)),1,0);
        tabs.TabPages.Add(ExplorerUi.Tab("Feedy",ExplorerUi.Rows((all,false),(split,true))));
        var fields=schema.Fields.OrderBy(x=>x.Archived).ThenBy(x=>x.Name,StringComparer.CurrentCulture).ToArray();
        var keys=Enumerable.Range(0,ComparisonSession.IdentityLimit).Select(i=>Pick(prefix+"Identity"+(i+1),"Bez další složky",
            fields.Where(f=>f.Type==Interpretation.Text),i<current.Identity.Length?current.Identity[i]:null)).ToArray();
        var keyPanel=ExplorerUi.FormFields();
        for(int i=0;i<keys.Length;i++) ExplorerUi.Field(keyPanel,$"Složka klíče {i+1}",keys[i]);
        var ignore=Check(prefix+"IgnoreCase","Ignorovat velikost písmen",current.IgnoreCase);
        var trim=Check(prefix+"TrimKey","Oříznout okrajové mezery",current.TrimIdentity);
        ExplorerUi.Field(keyPanel,"Velikost písmen",ignore);
        ExplorerUi.Field(keyPanel,"Mezery",trim);
        tabs.TabPages.Add(ExplorerUi.Tab("Identita",ExplorerUi.Rows((ExplorerUi.Label(
            duplicates?"Pořadí složek je součástí klíče.":"Klíč slouží k označení nálezů. Záznamy bez klíče se také kontrolují."),false),(keyPanel,false)),true));
        var price=PricePanel(prefix+"Run",fields,current.Price,inherit:false);
        if(!duplicates) tabs.TabPages.Add(ExplorerUi.Tab("Cenový základ",price.View,true));

        var status=ExplorerUi.Label("");
        QualityPreferences? result=null;
        Finish(dialog,tabs,status,dark,show,prefix+"SaveScope","Použít výběr",Save);
        return result;

        bool Save()
        {
            Guid[] feeds=Checked(byFeed), groups=Checked(byGroup);
            Guid[] identity=keys.Select(Selected).OfType<Guid>().ToArray();
            int selected=library.Feeds.Count(x=>all.Checked || feeds.Contains(x.Id) || x.Groups.Any(groups.Contains));
            if(selected is <1 or >ComparisonSession.FeedLimit)
            {status.Text="Vyberte 1 až 32 různých feedů.";return false;}
            if(identity.Length!=identity.Distinct().Count() || duplicates && identity.Length==0 ||
                identity.Any(id=>!fields.Any(x=>x.Id==id)))
            {tabs.SelectedIndex=1;status.Text="Použijte dostupná textová pole bez opakování.";return false;}
            result=new(new(all.Checked?null:feeds,all.Checked?null:groups,all.Checked),identity,ignore.Checked,trim.Checked,
                duplicates?null:price.Read());
            return true;
        }
    }

    internal static QualityConfiguration? Manage(Control owner,SemanticSchema schema,QualityConfiguration initial,bool dark,Func<Form,DialogResult> show)
    {
        using var dialog=ExplorerUi.Dialog(owner,"Pravidla kvality dat",new(990,680));
        dialog.Name="QualityRuleManager";
        var rules=initial.Rules.ToList();
        var grid=new ExplorerGrid<QualityRule>("QualityRuleList","Výchozí a vlastní pravidla",r=>r.Id,
            [new("Aktivní",65,r=>r.Enabled?"Ano":"Ne"),new("Název",270,r=>r.Name),new("Typ",152,r=>Kind(r.Kind)),
             new("Závažnost",105,r=>QualitySection.Severity(r.Severity)),new("Stav",218,r=>QualityPresets.Invalid(r,schema) is {} invalid?
                 Invalid(invalid):r.Preset?"Výchozí":"Vlastní")]) {MultiSelect=false};
        var status=ExplorerUi.Label("");
        var buttons=ExplorerUi.Actions();
        var edit=MappingButton("Upravit…","QualityRuleEdit",84);
        var clone=MappingButton("Duplikovat…","QualityRuleClone",108);
        var toggle=MappingButton("Přepnout aktivitu","QualityRuleToggle",142);
        var delete=MappingButton("Odstranit","QualityRuleDelete",91);
        buttons.Controls.AddRange([edit,clone,toggle,delete]);
        edit.Click+=(_,_)=>EditCurrent(false);
        clone.Click+=(_,_)=>EditCurrent(true);
        toggle.Click+=(_,_)=>Toggle();
        delete.Click+=(_,_)=>Delete();
        Button(buttons,"Obnovit výchozí","QualityRuleReset",145,Restore);
        Button(buttons,"Přidat pravidlo…","QualityRuleCreate",145,()=>Modify(new(Guid.NewGuid(),"",QualityKind.NonBlank,[]),false),true);
        grid.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0) EditCurrent(false);};
        grid.SelectionChanged+=(_,_)=>Enable();
        Refresh();
        QualityConfiguration? result=null;
        Finish(dialog,ExplorerUi.Rows((buttons,false),(grid,true)),status,dark,show,"QualityRulesSave","Uložit pravidla",Save);
        return result;

        QualityRule? SelectedRule()=>grid.CurrentCell is {} cell && grid.TryItemAt(cell.RowIndex,out var value)?value:null;
        void Enable()
        {
            var selected=SelectedRule();
            edit.Enabled=clone.Enabled=toggle.Enabled=selected!=null;
            delete.Enabled=selected is {Preset:false};
        }
        void Refresh(Guid? id=null)
        {
            grid.SetRows(rules.ToArray());
            if(id!=null) grid.SelectId(id.Value);
            status.Text=$"Aktivní pravidla {rules.Count(r=>r.Enabled)} z nejvýše {QualitySession.RuleLimit}.";
            Enable();
        }
        void EditCurrent(bool duplicate)
        {
            if(SelectedRule() is not {} source) return;
            Modify(duplicate?source with {Id=Guid.NewGuid(),Name=source.Name.Length>148?source.Name[..148]+" · kopie":source.Name+" · kopie",Preset=false}:source,!duplicate);
        }
        void Modify(QualityRule source,bool replace)
        {
            if(!replace && rules.Count>=128) {status.Text="Limit uložených pravidel je 128.";return;}
            if(Edit(dialog,schema,source,dark,show) is not {} value) return;
            if(replace) rules[rules.FindIndex(r=>r.Id==source.Id)]=value;else rules.Add(value);
            Refresh(value.Id);
        }
        void Toggle()
        {
            if(SelectedRule() is not {} source) return;
            var value=source with {Enabled=!source.Enabled};
            if(value.Enabled && QualityPresets.Invalid(value,schema) is {} problem)
            {status.Text=Invalid(problem)+" Otevřete editor pravidla.";return;}
            rules[rules.FindIndex(r=>r.Id==source.Id)]=value;Refresh(value.Id);
        }
        void Delete()
        {
            if(SelectedRule() is not {Preset:false} source) return;
            if(!Confirm(dialog,"Odstranit vybrané vlastní pravidlo?","Odstranit pravidlo")) return;
            rules.Remove(source);Refresh();
        }
        void Restore()
        {
            if(!Confirm(dialog,"Obnovit nastavení výchozích pravidel? Změny jejich konfigurace budou nahrazeny.","Obnovit pravidla")) return;
            var defaults=QualityPresets.Create(schema).Rules;
            if(defaults.Length+rules.Count(r=>!r.Preset)>128) {status.Text="Pro obnovení výchozích pravidel uvolněte místo ve vlastních pravidlech.";return;}
            rules.RemoveAll(x=>x.Preset);
            rules.InsertRange(0,defaults);
            Refresh();
        }
        bool Save()
        {
            if(rules.Count(r=>r.Enabled)>QualitySession.RuleLimit)
            {status.Text="Aktivujte nejvýše 32 pravidel.";return false;}
            var bad=rules.FirstOrDefault(r=>r.Enabled && QualityPresets.Invalid(r,schema)!=null);
            if(bad!=null)
            {grid.SelectId(bad.Id);status.Text="Upravte nebo deaktivujte neplatné pravidlo.";return false;}
            var updated=new QualityConfiguration(1,rules.ToArray());
            try {updated.Write();}
            catch(InvalidDataException) {status.Text="Zkraťte uložené seznamy. Konfigurace pravidel je příliš velká.";return false;}
            result=updated;
            return true;
        }
    }

    private static QualityRule? Edit(Control owner,SemanticSchema schema,QualityRule current,bool dark,Func<Form,DialogResult> show)
    {
        using var dialog=ExplorerUi.Dialog(owner,current.Name.Length==0?"Nové pravidlo kvality":"Upravit pravidlo kvality",new(850,690));
        dialog.Name="QualityRuleEditor";
        var tabs=MappingTabs("QualityRuleEditorTabs","Definice pravidla a parametry");
        var fields=schema.Fields.OrderBy(f=>f.Archived).ThenBy(f=>f.Name,StringComparer.CurrentCulture).ToArray();
        var name=ExplorerUi.TextBox("QualityRuleName",current.Name,160);
        var kind=Options("QualityRuleKind","Typ pravidla",Enum.GetValues<QualityKind>(),current.Kind,Kind);
        var severity=Options("QualityRuleSeverity","Závažnost",Enum.GetValues<QualitySeverity>(),current.Severity,QualitySection.Severity);
        var chosen=Enumerable.Range(0,4).Select(i=>Pick("QualityRuleField"+(i+1),"Vyberte pole",fields,
            i<current.Fields.Length?current.Fields[i]:null)).ToArray();
        var enabled=Check("QualityRuleEnabled","Aktivní",current.Enabled);
        var raw=Check("QualityRuleRaw","Použít původní hodnoty",current.Raw);
        var unavailable=Check("QualityRuleUnavailable","Zobrazovat jednotlivé nevyhodnotitelné kontroly",current.ReportUnavailable);
        var defaultPage=ExplorerUi.FormFields();
        ExplorerUi.Field(defaultPage,"Název",name);
        ExplorerUi.Field(defaultPage,"Typ pravidla",kind);
        ExplorerUi.Field(defaultPage,"Závažnost",severity);
        for(int i=0;i<chosen.Length;i++) ExplorerUi.Field(defaultPage,$"Pole {i+1}",chosen[i]);
        ExplorerUi.Field(defaultPage,"Aktivita",enabled);
        ExplorerUi.Field(defaultPage,"Reprezentace",raw);
        ExplorerUi.Field(defaultPage,"Omezené údaje",unavailable);
        tabs.TabPages.Add(ExplorerUi.Tab("Pravidlo",defaultPage,true));
        var param=ExplorerUi.FormFields();
        var required=Check("QualityRuleRequired","Vyžadovat přítomnou hodnotu",current.RequireValue);
        var spaces=Check("QualityRuleSpaces","Hlásit okrajové mezery",current.NoEdgeSpace);
        var assumed=Check("QualityRuleAssumed","Podmíněně kontrolovat předpokládanou jednotku",current.AllowAssumed);
        var historical=Check("QualityRuleHistorical","Podmíněně kontrolovat historickou jednotku",current.AllowHistorical);
        var format=Options("QualityRuleFormat","Formát",Enum.GetValues<QualityFormat>(),current.Format,Format);
        var sign=Options("QualityRuleSign","Znaménko",Enum.GetValues<QualitySign>(),current.Sign,Sign);
        var op=Options("QualityRuleOperator","Operátor vztahu",Enum.GetValues<QualityOperator>(),current.Operator,Operator);
        var integer=Check("QualityRuleInteger","Pouze celá čísla",current.Integer);
        var length=Text("Length",current.Length);
        var occurrences=Text("Occurrences",current.MaxOccurrences);
        var min=Text("Min",current.Min);var max=Text("Max",current.Max);var decimals=Text("DecimalPlaces",current.DecimalPlaces);
        var digits=ExplorerUi.TextBox("QualityRuleGtinLengths",current.GtinLengths==null?"":string.Join(" ",current.GtinLengths),32);
        var values=ExplorerUi.TextBox("QualityRuleValues",current.Values==null?"":string.Join("\r\n",current.Values),65_792,height:105);
        var version=ExplorerUi.TextBox("QualityRuleCodeListVersion",current.CodeListVersion,80);
        ExplorerUi.Field(param,"Přítomnost",required);
        ExplorerUi.Field(param,"Text",spaces);
        ExplorerUi.Field(param,"Délka textu",length);
        ExplorerUi.Field(param,"Nejvýše výskytů",occurrences);
        ExplorerUi.Field(param,"Formát",format);
        ExplorerUi.Field(param,"Délky GTIN",digits);
        ExplorerUi.Field(param,"Hodnoty po řádcích",values);
        ExplorerUi.Field(param,"Verze seznamu kódů",version);
        ExplorerUi.Field(param,"Znaménko",sign);
        ExplorerUi.Field(param,"Minimální hodnota",min);
        ExplorerUi.Field(param,"Maximální hodnota",max);
        ExplorerUi.Field(param,"Celé číslo",integer);
        ExplorerUi.Field(param,"Desetinná místa",decimals);
        ExplorerUi.Field(param,"Vztah pole 1 k poli 2",op);
        ExplorerUi.Field(param,"Původ jednotky",assumed);
        ExplorerUi.Field(param,"Historická jednotka",historical);
        tabs.TabPages.Add(ExplorerUi.Tab("Parametry",param,true));
        var price=PricePanel("QualityLeft",fields,current.Price,inherit:true);
        var otherPrice=PricePanel("QualityRight",fields,current.OtherPrice,inherit:true);
        tabs.TabPages.Add(ExplorerUi.Tab("Cenový základ 1",price.View,true));
        tabs.TabPages.Add(ExplorerUi.Tab("Cenový základ 2",otherPrice.View,true));
        var status=ExplorerUi.Label("");
        kind.SelectedIndexChanged+=(_,_)=>Enable();
        format.SelectedIndexChanged+=(_,_)=>Enable();
        foreach(var choice in chosen) choice.SelectedIndexChanged+=(_,_)=>EnableOptions();
        Enable();
        QualityRule? result=null;
        Finish(dialog,tabs,status,dark,show,"QualityRuleSave","Uložit pravidlo",Save);
        return result;

        void Enable()
        {
            var k=Value<QualityKind>(kind);
            var f=Value<QualityFormat>(format);
            var eligible=fields.Where(field=>QualityPresets.FieldError(k,f,field)==null).ToArray();
            bool relation=k==QualityKind.Relation;
            for(int i=1;i<chosen.Length;i++) chosen[i].Enabled=k==QualityKind.Unique || relation && i==1;
            format.Enabled=k==QualityKind.Format;
            digits.Enabled=format.Enabled && f==QualityFormat.Gtin;
            values.Enabled=k is QualityKind.Allowed or QualityKind.Forbidden || format.Enabled && f==QualityFormat.Country;
            version.Enabled=format.Enabled && f==QualityFormat.Country;
            length.Enabled=k is QualityKind.MinLength or QualityKind.MaxLength || format.Enabled && f==QualityFormat.Identifier;
            op.Enabled=relation;
            sign.Enabled=min.Enabled=max.Enabled=integer.Enabled=decimals.Enabled=k==QualityKind.Range;
            foreach(var choice in chosen) Fill(choice,"Vyberte pole",eligible,Selected(choice),fields);
            EnableOptions();
        }

        void EnableOptions()
        {
            var k=Value<QualityKind>(kind);
            var f=Value<QualityFormat>(format);
            var left=fields.FirstOrDefault(field=>field.Id==Selected(chosen[0]));
            bool relation=k==QualityKind.Relation;
            bool physical=(relation || k==QualityKind.Range) && left!=null && QualityPresets.PhysicalField(left);
            bool numericSyntax=k==QualityKind.Format && f==QualityFormat.Number;
            raw.Enabled=k!=QualityKind.Unique && !physical && !numericSyntax;
            assumed.Enabled=historical.Enabled=physical;
            required.Enabled=spaces.Enabled=occurrences.Enabled=k!=QualityKind.Unique;
            if(tabs.TabCount>3) tabs.TabPages[2].Enabled=tabs.TabPages[3].Enabled=relation && left?.Category=="price";
        }

        bool Save()
        {
            if(!Parse(length,int.TryParse,out int? len) || !Parse(occurrences,int.TryParse,out int? occ) ||
                !Parse(decimals,int.TryParse,out int? places) || !Parse(min,decimal.TryParse,out decimal? lower) ||
                !Parse(max,decimal.TryParse,out decimal? upper))
            {tabs.SelectedIndex=1;status.Text="Zadejte platné číslo do parametrů nebo pole ponechte prázdné.";return false;}
            var gtin=digits.Enabled?digits.Text.Split([',',' ',';'],StringSplitOptions.RemoveEmptyEntries):[];
            if(gtin.Any(x=>x is not ("8" or "12" or "13" or "14")))
            {tabs.SelectedIndex=1;status.Text="Zadejte povolené délky GTIN 8, 12, 13 nebo 14.";return false;}
            var k=Value<QualityKind>(kind);
            var chosenFields=chosen.Where(x=>x.Enabled).Select(Selected).OfType<Guid>().ToArray();
            var configured=current with
            {
                Name=name.Text.Trim(),Kind=k,Fields=chosenFields,Severity=Value<QualitySeverity>(severity),Enabled=enabled.Checked,
                Raw=k==QualityKind.Unique || k==QualityKind.Format && Value<QualityFormat>(format)==QualityFormat.Number || raw.Enabled && raw.Checked,
                ReportUnavailable=unavailable.Checked,
                RequireValue=required.Enabled && required.Checked,NoEdgeSpace=spaces.Enabled && spaces.Checked,Length=len,MaxOccurrences=occ,
                Format=format.Enabled?Value<QualityFormat>(format):QualityFormat.Identifier,
                GtinLengths=gtin.Length==0?null:gtin.Select(v=>int.Parse(v,CultureInfo.InvariantCulture)).Distinct().ToArray(),
                Values=values.Enabled?ExplorerUi.Lines(values.Text):null,CodeListVersion=version.Enabled?Supply(version):null,
                Sign=sign.Enabled?Value<QualitySign>(sign):QualitySign.Any,
                Min=lower,Max=upper,Integer=integer.Enabled && integer.Checked,DecimalPlaces=places,
                Operator=op.Enabled?Value<QualityOperator>(op):QualityOperator.GreaterOrEqual,
                AllowAssumed=assumed.Enabled && assumed.Checked,AllowHistorical=historical.Enabled && historical.Checked,
                Price=tabs.TabPages[2].Enabled?price.Read():null,OtherPrice=tabs.TabPages[3].Enabled?otherPrice.Read():null
            };
            if(Selected(chosen[0])==null || QualityPresets.Invalid(configured,schema) is not null)
            {status.Text=Invalid(QualityPresets.Invalid(configured,schema)??"InvalidRule");return false;}
            result=configured;return true;
        }
    }

    internal static (Control View,Func<ComparisonPriceContext?> Read) PricePanel(string key,SemanticField[] fields,ComparisonPriceContext? context,bool inherit)
    {
        var panel=ExplorerUi.FormFields();
        var inheritCheck=Check(key+"Inherit","Použít společný cenový základ",context==null);
        if(inherit) ExplorerUi.Field(panel,"Převzít nastavení",inheritCheck);
        var currency=Pick(key+"Currency","Výchozí pole Měna",fields,context?.Currency);
        var tax=Pick(key+"Tax","Bez pole",fields,context?.TaxBasis);
        var quantity=Pick(key+"Quantity","Bez pole",fields,context?.QuantityBasis);
        var assumeCurrency=ExplorerUi.TextBox(key+"AssumeCurrency",context?.AssumeCurrency,3);
        var assumeTax=ExplorerUi.TextBox(key+"AssumeTax",context?.AssumeTaxBasis,64);
        var assumeQuantity=ExplorerUi.TextBox(key+"AssumeQuantity",context?.AssumeQuantityBasis,64);
        ExplorerUi.Field(panel,"Měna",currency);ExplorerUi.Field(panel,"Daňový základ",tax);ExplorerUi.Field(panel,"Množstevní základ",quantity);
        ExplorerUi.Field(panel,"Předpokládaná měna",assumeCurrency);ExplorerUi.Field(panel,"Předpokládaná daň",assumeTax);
        ExplorerUi.Field(panel,"Předpokládané množství",assumeQuantity);
        inheritCheck.CheckedChanged+=(_,_)=>Enable();Enable();
        return (ExplorerUi.Rows((panel,false),(ExplorerUi.Label(
            "Vztah cen vyžaduje stejnou měnu, daňový i množstevní základ. Použitý předpoklad znamená podmíněný výsledek."),false)),
            ()=>inherit && inheritCheck.Checked?null:new(Selected(currency),Selected(tax),Selected(quantity),
                Supply(assumeCurrency),Supply(assumeTax),Supply(assumeQuantity)));

        void Enable()
        {
            bool enabled=!inherit || !inheritCheck.Checked;
            foreach(var control in new Control[]{currency,tax,quantity,assumeCurrency,assumeTax,assumeQuantity}) control.Enabled=enabled;
        }
    }

    private static void Finish(Form form,Control content,Label status,bool dark,Func<Form,DialogResult> show,
        string name,string caption,Func<bool> save)
    {
        var actions=ExplorerUi.Actions();
        var apply=Button(actions,caption,name,123,()=>{if(save()) form.DialogResult=DialogResult.OK;},true);
        var cancel=Button(actions,"Zrušit","QualityDialogCancel",85,()=>form.DialogResult=DialogResult.Cancel);
        form.AcceptButton=apply;form.CancelButton=cancel;
        form.Controls.Add(ExplorerUi.Rows((content,true),(status,false),(actions,false)));
        ExplorerUi.Theme(form,dark);
        show(form);
    }

    private static FluentButton Button(FlowLayoutPanel area,string text,string name,int width,Action action,bool primary=false)
    {
        var button=MappingButton(text,name,width,primary);button.Click+=(_,_)=>action();area.Controls.Add(button);return button;
    }
    private static FluentComboBox Pick(string name,string empty,IEnumerable<SemanticField> fields,Guid? chosen)
    {
        var choice=ExplorerUi.Choice(name,empty);
        Fill(choice,empty,fields,chosen);
        return choice;
    }
    private static void Fill(ComboBox choice,string empty,IEnumerable<SemanticField> fields,Guid? chosen,SemanticField[]? definitions=null)
    {
        var choices=fields.Select(f=>new Option<Guid?>(f.Id,f.Name+(f.Archived?" · archivováno":""))).ToList();
        choices.Insert(0,new(null,empty));
        if(chosen is Guid id && choices.All(x=>x.Value!=id))
            choices.Add(new(id,definitions?.FirstOrDefault(x=>x.Id==id) is {} field?
                field.Name+" · nekompatibilní":"Chybějící pole · "+ShortId(id)));
        choice.BeginUpdate();
        try
        {
            choice.Items.Clear();
            choice.Items.AddRange(choices.Cast<object>().ToArray());
            choice.SelectedIndex=Math.Max(0,choices.FindIndex(x=>x.Value==chosen));
        }
        finally {choice.EndUpdate();}
    }
    private static Guid? Selected(ComboBox control)=>(control.SelectedItem as Option<Guid?>)?.Value;
    private static CheckedListBox List(string name,string caption,IEnumerable<(Guid Id,string Name)> values,Guid[]? chosen,bool dark)
    {
        var colors=ControlTokens.For(dark);
        var result=new CheckedListBox {Name=name,AccessibleName=caption,Dock=DockStyle.Fill,CheckOnClick=true,IntegralHeight=false,
            BackColor=colors.Panel,ForeColor=colors.Text};
        foreach(var item in values) result.Items.Add(new Option<Guid>(item.Id,item.Name),chosen?.Contains(item.Id)==true);
        return result;
    }
    private static Guid[] Checked(CheckedListBox box)=>box.CheckedItems.Cast<Option<Guid>>().Select(x=>x.Value).ToArray();
    private static FluentTextBox Text(string name,object? value)=>ExplorerUi.TextBox("QualityRule"+name,
        Convert.ToString(value,CultureInfo.CurrentCulture),48);
    private static string? Supply(TextBox text)=>string.IsNullOrWhiteSpace(text.Text)?null:text.Text.Trim();
    private delegate bool Parser<T>(string input,out T value);
    private static bool Parse<T>(FluentTextBox box,Parser<T> parse,out T? result) where T:struct
    {
        result=null;box.InvalidInput=false;
        if(!box.Enabled || Supply(box)==null) return true;
        if(parse(box.Text,out T value)) {result=value;return true;}
        box.InvalidInput=true;return false;
    }
    internal static string Invalid(string key)=>key switch
    {
        "MissingRuleField"=>"Odkazované sémantické pole chybí.",
        "InvalidIdentityField"=>"Pro klíč vyberte textová pole.",
        "InvalidNumericField"=>"Zvolte číselné sémantické pole.",
        "IncompatibleNumericFields"=>"Číselná pole musejí mít kompatibilní kategorie a jednotky.",
        "InvalidIdentifierField"=>"Tento formát vyžaduje textové pole.",
        "InvalidGalleryField"=>"Galerie vyžaduje vícehodnotové textové pole.",
        "NumericSyntaxRequiresRaw"=>"Formát čísla ověřuje původní zápis.",
        "PhysicalRuleRequiresInterpretation"=>"Pro tuto veličinu použijte interpretovanou hodnotu.",
        "InvalidUnitParameters"=>"Nastavení provenience lze použít u fyzikální veličiny.",
        "InvalidPriceParameters"=>"Cenový základ je dostupný při vztahu cen.",
        "InvalidRuleParameters"=>"Některé parametry neodpovídají vybranému typu pravidla.",
        _=>"Zkontrolujte název, cílová pole a parametry pravidla."
    };
    private static string Kind(QualityKind k)=>k switch
    {
        QualityKind.Required=>"Povinná hodnota",QualityKind.NonBlank=>"Neprázdná hodnota",QualityKind.MinLength=>"Minimální délka",
        QualityKind.MaxLength=>"Maximální délka",QualityKind.Allowed=>"Povolené hodnoty",QualityKind.Forbidden=>"Nepovolené hodnoty",
        QualityKind.Range=>"Číselná kontrola",QualityKind.Format=>"Formát",QualityKind.Relation=>"Vztah dvou polí",QualityKind.Unique=>"Jedinečnost",
        _=>"Galerie"
    };
    private static string Format(QualityFormat f)=>f switch
    {
        QualityFormat.Identifier=>"Textový identifikátor",QualityFormat.Gtin=>"EAN / GTIN",QualityFormat.Kn8=>"KN8",QualityFormat.Country=>"Země alpha-2",
        QualityFormat.Currency=>"Měna · tři písmena",QualityFormat.Number=>"Číslo · původní zápis",_=>"Adresa obrázku"
    };
    private static string Sign(QualitySign s)=>s switch {QualitySign.Any=>"Libovolné",QualitySign.NonNegative=>"Nezáporná hodnota",_=>"Kladná hodnota"};
    private static string Operator(QualityOperator op)=>op switch
    {
        QualityOperator.Equal=>"Rovná se",QualityOperator.NotEqual=>"Nerovná se",QualityOperator.Less=>"Menší než",
        QualityOperator.LessOrEqual=>"Menší nebo rovno",QualityOperator.Greater=>"Větší než",_=>"Větší nebo rovno"
    };
    internal static string Expected(string text)
    {
        if(Enum.TryParse<QualityOperator>(text,out var op)) return Operator(op);
        if(Enum.TryParse<QualityFormat>(text,out var format)) return Format(format);
        if(Enum.TryParse<QualityKind>(text,out var kind)) return Kind(kind);
        if(text=="Identity") return "Jediná použitelná identita v záznamu";
        foreach(var s in Enum.GetValues<QualitySign>())
            if(text.StartsWith(s+" · ",StringComparison.Ordinal)) return Sign(s)+text[s.ToString().Length..];
        return text;
    }
}
