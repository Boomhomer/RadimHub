using System.Globalization;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed record QualityPreferences(FeedScope Scope,Guid[] Identity,bool IgnoreCase=false,bool TrimIdentity=false,
    ComparisonPriceContext? Price=null);
internal sealed record AnalyticsPreferences(QualityPreferences? Duplicates,QualityPreferences? Quality,string? Rules,
    StructureMonitorQuery? Structure=null,HistoryPreferences? Assortment=null,HistoryPreferences? ValuePair=null,
    HistoryTimelinePreferences? Timeline=null,EnrichmentPreset[]? Enrichment=null,ExportProfile[]? Exports=null,
    ProductImageProfile[]? ImageProfiles=null);

internal sealed class AnalyticsSection : ExplorerSectionView
{
    private readonly AnalysisSection comparison;
    private readonly QualitySection duplicates,quality;
    private readonly StructureSection structure;
    private readonly HistorySection history,valuePair;
    private readonly HistoryTimelineSection timeline;
    internal EnrichmentSection Enrichment {get;}
    private readonly TabPage monitorPage,historyValues,timelinePage;
    private readonly FluentTabControl valueModes=MappingTabs("HistoryValueModes","Režimy historie hodnot");
    private string? rules;
    private readonly FluentTabControl tabs=MappingTabs("AnalyticsWorkspaces","Pracovní plochy Analýzy");
    internal event EventHandler? PreferencesChanged;
    internal event EventHandler? WorkspaceChanged;
    internal AnalyticsPreferences Preferences=>new(duplicates.Preferences,quality.Preferences,rules,structure.Preferences,
        history.Preferences,valuePair.Preferences,timeline.Preferences,Enrichment.Preferences);

    internal AnalyticsSection(ExplorerOperations operations,CancellationToken lifetime,Action<GenerationIdentity,string,long> viewer,
        Action<Guid> library,Action<StructureEventDetail,StructureRevisionImpact?> mapping,Action invalidated)
        :base("Analýza","",fill:true)
    {
        HideDescription();
        comparison=new(operations,lifetime,viewer);
        duplicates=new(operations,lifetime,viewer,true,()=>null,_=>{});
        quality=new(operations,lifetime,viewer,false,()=>rules,value=>{rules=value;Changed();});
        structure=new(operations,lifetime,library,mapping,invalidated);
        history=new(operations,lifetime,viewer);
        valuePair=new(operations,lifetime,viewer,values:true);
        timeline=new(operations,lifetime,viewer);
        Enrichment=new(operations,lifetime,viewer);
        Enrichment.PreferencesChanged+=(_,_)=>Changed();
        duplicates.PreferencesChanged+=(_,_)=>Changed();
        quality.PreferencesChanged+=(_,_)=>Changed();
        structure.PreferencesChanged+=(_,_)=>Changed();
        history.PreferencesChanged+=(_,_)=>Changed();
        valuePair.PreferencesChanged+=(_,_)=>Changed();
        timeline.PreferencesChanged+=(_,_)=>Changed();
        tabs.TabPages.Add(ExplorerUi.Tab("Porovnání feedů",comparison));
        tabs.TabPages.Add(ExplorerUi.Tab("Duplicity",duplicates));
        tabs.TabPages.Add(ExplorerUi.Tab("Kvalita dat",quality));
        monitorPage=ExplorerUi.Tab("Strukturální změny",structure);
        tabs.TabPages.Add(monitorPage);
        tabs.TabPages.Add(ExplorerUi.Tab("Historie sortimentu",history));
        valueModes.TabPages.Add(ExplorerUi.Tab("Dvě generace",valuePair));
        timelinePage=ExplorerUi.Tab("Časová historie produktu",timeline);
        valueModes.TabPages.Add(timelinePage);
        historyValues=ExplorerUi.Tab("Historie hodnot",valueModes);
        tabs.TabPages.Add(historyValues);
        tabs.TabPages.Add(ExplorerUi.Tab("Obohacování dat",Enrichment));
        tabs.SelectedIndexChanged+=(_,_)=>WorkspaceChanged?.Invoke(this,EventArgs.Empty);
        comparison.Padding=new(6,9,6,4);
        comparison.HideTitle(); duplicates.HideTitle(); quality.HideTitle();
        Append(tabs,true);
    }

    internal AnalysisSection Comparison=>comparison;
    internal bool StructureActive=>tabs.SelectedTab==monitorPage;
    internal void ShowStructure(Guid? feed)
    {
        structure.ShowScope(feed);
        tabs.SelectedTab=monitorPage;
    }
    internal void RefreshHistory()=>structure.RefreshHistory();
    internal void OpenProductHistory(HistoryProductSeed seed)
    {
        tabs.SelectedTab=historyValues;
        valueModes.SelectedTab=timelinePage;
        timeline.FromProduct(seed);
    }
    private void Changed()=>PreferencesChanged?.Invoke(this,EventArgs.Empty);
    internal void Restore(AnalyticsPreferences? value)
    {
        if(value==null) return;
        rules??=value.Rules;
        duplicates.Restore(value.Duplicates);
        quality.Restore(value.Quality);
        structure.Restore(value.Structure);
        history.Restore(value.Assortment);
        valuePair.Restore(value.ValuePair);
        timeline.Restore(value.Timeline);
        Enrichment.Restore(value.Enrichment);
    }
    internal void RefreshAvailability()
    {
        comparison.RefreshAvailability();
        duplicates.RefreshAvailability();
        quality.RefreshAvailability();
        structure.Activate();
        history.RefreshAvailability();
        valuePair.RefreshAvailability();
        timeline.RefreshAvailability();
        Enrichment.RefreshAvailability();
    }
    internal Task StopAsync()=>Task.WhenAll(comparison.StopAsync(),duplicates.StopAsync(),quality.StopAsync(),structure.StopAsync(),
        history.StopAsync(),valuePair.StopAsync(),timeline.StopAsync(),Enrichment.StopAsync());
    public override void ApplyTheme(ControlTokens colors,bool dark)
    {
        base.ApplyTheme(colors,dark);
        ExplorerUi.Theme(tabs,dark);
        comparison.ApplyTheme(colors,dark); duplicates.ApplyTheme(colors,dark); quality.ApplyTheme(colors,dark);
        structure.ApplyTheme(colors,dark);
        history.ApplyTheme(colors,dark);
        ExplorerUi.Theme(valueModes,dark);
        valuePair.ApplyTheme(colors,dark);timeline.ApplyTheme(colors,dark);
        Enrichment.ApplyTheme(colors,dark);
    }
}

internal sealed class QualitySection : ExplorerSectionView
{
    private readonly ExplorerOperations operations;
    private readonly CancellationToken lifetime;
    private readonly Action<GenerationIdentity,string,long> openViewer;
    private readonly bool duplicates;
    private readonly Func<string?> loadRules;
    private readonly Action<string> saveRules;
    private readonly Label summary=ExplorerUi.Label(""),status=ExplorerUi.Label(""),detail=ExplorerUi.Label("");
    private readonly FluentButton configure,start,cancel,filter,first,previous,next,open,memberNext,memberFirst,openMember;
    private readonly FluentButton? manageRules;
    private readonly FluentTextBox identity=ExplorerUi.TextBox("QualityIdentityFilter",maxLength:512);
    private readonly FluentComboBox duplicateKind,feed,rule,field,severity,certainty,dimension;
    private readonly ExplorerGrid<QualityGroup> groups;
    private readonly ExplorerGrid<QualityFinding> findings;
    private readonly ExplorerGrid<QualityRecordMember> members;
    private readonly ExplorerGrid<QualitySource> coverage;
    private readonly ExplorerGrid<QualityAggregate> aggregates;
    private readonly FluentTabControl pages;
    private readonly List<long> cursors=[0];
    private readonly System.Windows.Forms.Timer leaseCheck=new() {Interval=1000};
    private FeedLibrary library=new([],[]);
    private SemanticSchema schema=new(1,[],[]);
    private Dictionary<Guid,string> fields=[];
    private Dictionary<Guid,string> names=[];
    private QualitySession? session;
    private QualityGroup? group;
    private long? resultNext,memberCursor;
    private int page;
    private bool dark,stopping;
    private CancellationTokenSource? operation;
    private Task work=Task.CompletedTask;
    private Form? dialog;
    private QualityPreferences? preferences;
    internal event EventHandler? PreferencesChanged;
    internal QualityPreferences? Preferences=>preferences;
    internal void Restore(QualityPreferences? value)
    {
        if(value is {Scope:not null,Identity:{Length:<=4}}) preferences??=value;
    }

    internal QualitySection(ExplorerOperations operations,CancellationToken lifetime,Action<GenerationIdentity,string,long> viewer,bool duplicates,
        Func<string?> loadRules,Action<string> saveRules)
        :base(duplicates?"Duplicity":"Kvalita dat",duplicates?"Skupiny záznamů se stejným identifikačním klíčem":"Kontrola hodnot v připnutých generacích",fill:true)
    {
        this.operations=operations;this.lifetime=lifetime;this.duplicates=duplicates;openViewer=viewer;
        this.loadRules=loadRules;this.saveRules=saveRules;
        Padding=new(6,9,6,4);
        string prefix=duplicates?"Duplicates":"Quality";
        status.Name=prefix+"Status";summary.Name=prefix+"Summary";detail.Name=prefix+"Detail";
        summary.Text=duplicates?"Vyberte rozsah a identifikační klíč.":"Vyberte rozsah a pravidla kontroly.";
        detail.Text=duplicates?"Vyberte skupinu duplicit.":"Vyberte nález.";
        groups=new(prefix+"Groups","Skupiny shodných klíčů",r=>Id(r.Cursor),
            [new("Identita",203,r=>r.Identity),new("Feed",196,r=>FeedName(r.Feed)),new("Záznamy",80,r=>N(r.Records),r=>r.Records),
             new("Feedy",69,r=>N(r.Feeds),r=>r.Feeds),new("Pokrytí",148,r=>r.Complete?"Úplné":"Omezené")]);
        findings=new(prefix+"Findings","Nálezy a nevyhodnotitelné kontroly",r=>Id(r.Cursor),
            [new("Jistota",125,r=>Certainty(r.Certainty)),new("Závažnost",88,r=>Severity(r.Severity)),
             new("Identita",132,r=>r.Identity??"—"),new("Feed",127,r=>FeedName(r.Feed)),
             new("Pravidlo",177,r=>r.RuleName),new("Pole",132,r=>r.Fields is {Length:>0}?string.Join(" · ",r.Fields.Select(Field)):Field(r.Field)),new("Zjištění",238,r=>Code(r.Code)),
             new("Původní",150,r=>Evidence(r.Original,r.OriginalCoverage)),
             new("Interpretovaná",151,r=>Evidence(r.Interpreted,r.InterpretedCoverage))]);
        members=new(prefix+"Members","Konkrétní záznamy ve skupině",r=>Id(r.Cursor),
            [new("Feed",161,r=>r.FeedName),new("Identita",158,r=>r.Record.Identity??"—"),
             new("Původní identifikátory",242,r=>Evidence(r.Record.OriginalIdentifiers,r.Record.IdentifierCoverage)),new("Výskyt",80,r=>N(r.Record.Occurrence),r=>r.Record.Occurrence),
             new("Generace",97,r=>r.Record.Record.Identity.GenerationId.ToString()[..8])]);
        ExplorerColumn<QualitySource>[] identityCoverage=duplicates?
            [new("Chybí klíč",82,r=>N(r.MissingKey),r=>r.MissingKey),new("Více klíčů",82,r=>N(r.AmbiguousKey),r=>r.AmbiguousKey),
             new("Opakování",83,r=>N(r.RepeatedIdentifier),r=>r.RepeatedIdentifier),new("Neúplný klíč",93,r=>N(r.LimitedKey),r=>r.LimitedKey)]:
            [new("Indexovaná pole",120,r=>N(r.Fields.Count(x=>x.Value==QualityFieldCoverage.Indexed))+" / "+N(r.Fields.Count))];
        coverage=new(prefix+"Coverage","Pokrytí připnutých generací",r=>r.Feed,
            [new("Feed",184,r=>r.Name),new("Stav čtení",169,r=>r.Exhausted?"Dokončeno":r.Searchable?"Částečné":"Bez záznamového indexu"),
             new("Záznamy",79,r=>N(r.Records),r=>r.Records),..identityCoverage,new("Omezení polí a generace",duplicates?390:602,Coverage)]);
        aggregates=new(prefix+"Breakdown","Souhrn kontrol",_=>Guid.NewGuid(),
            [new("Položka",242,r=>r.Label),new("Pokrytí pole",142,r=>r.Dimension==QualityDimension.Coverage?CoverageName(r.Key):"—"),
             new("Vyhodnoceno",104,r=>N(r.Evaluated),r=>r.Evaluated),new("Vyhovělo",86,r=>N(r.Passed),r=>r.Passed),
             new("Zjištěné",76,r=>Known(r.Findings,r.FindingsLowerBound),r=>r.Findings),
             new("Dostupné",78,r=>N(r.Availability?.Stored??0)),new("Vynechané",81,r=>N(r.Availability?.Omitted??0)),
             new("Podmíněné",92,r=>N(r.Conditional),r=>r.Conditional),new("Nevyhodnotitelné",124,r=>N(r.Unavailable),r=>r.Unavailable),
             new("Nevyhodn. dostupné",142,r=>N(r.Availability?.StoredUnavailable??0)),
             new("Nevyhodn. skryté",131,r=>N(r.Availability?.HiddenUnavailable??0)),
             new("Nevyhodn. vynechané",148,r=>N(r.Availability?.OmittedUnavailable??0))]);
        ExplorerUi.ColumnKeys(groups,"identity","feed","records","feeds","coverage");
        ExplorerUi.ColumnKeys(findings,"certainty","severity","identity","feed","rule","field","reason","original","interpreted");
        ExplorerUi.ColumnKeys(members,"feed","identity","original","occurrence","generation");
        ExplorerUi.ColumnKeys(coverage,duplicates?["feed","status","records","missing","ambiguous","repeat","limited","details"]:
            ["feed","status","records","fields","details"]);
        ExplorerUi.ColumnKeys(aggregates,"label","coverage","evaluated","passed","findings","stored","omitted","conditional","unavailable",
            "storedUnavailable","hiddenUnavailable","omittedUnavailable");
        ClipboardFor(groups,2,3);ClipboardFor(findings);ClipboardFor(members,3);ClipboardFor(coverage,duplicates?[2,3,4,5,6]:[2]);
        ClipboardFor(aggregates,2,3,4,5,6,7,8,9,10,11);

        var actions=ExplorerUi.Actions();
        MappingPresentation.Action(actions,"Exportovat…",prefix+"Export",110,()=>Begin(ct=>session==null?Task.CompletedTask:
            ExportCenter.Show(this,operations,ct,dark,new Dictionary<string,ExportSource>
            {["Všechny výsledky aktuálního filtru"]=duplicates?ExportSources.Duplicates(session,kind,query.Feed,query.Identity,query.Rule):
                ExportSources.Quality(session,query)})));
        configure=Add(actions,duplicates?"Rozsah a klíč…":"Rozsah kontroly…",prefix+"Scope",135,()=>Begin(Configure));
        if(!duplicates) manageRules=Add(actions,"Pravidla…","QualityRules",90,()=>Begin(ManageRules));
        start=Add(actions,duplicates?"Najít duplicity":"Spustit kontrolu",prefix+"Run",136,()=>Begin(Run),true);
        cancel=Add(actions,"Zrušit",prefix+"Cancel",75,()=>operation?.Cancel());
        Append(actions);Append(summary);

        var filters=ExplorerUi.Actions();
        duplicateKind=Box(Options(prefix+"Kind","Rozsah duplicity",Enum.GetValues<DuplicateKind>(),DuplicateKind.WithinFeed,
            k=>k==DuplicateKind.WithinFeed?"Uvnitř feedu":"Napříč feedy"),135);
        feed=Box(ExplorerUi.Choice(prefix+"FeedFilter","Filtrovat podle feedu"),152);
        rule=Box(ExplorerUi.Choice(prefix+"RuleFilter","Filtrovat podle pravidla"),166);
        field=Box(ExplorerUi.Choice(prefix+"FieldFilter","Filtrovat podle pole"),153);
        severity=Box(Options<QualitySeverity?>(prefix+"SeverityFilter","Závažnost",[null,..Enum.GetValues<QualitySeverity>().Select(v=>(QualitySeverity?)v)],
            null,v=>v is {} item?Severity(item):"Všechny závažnosti"),173);
        certainty=Box(Options<QualityCertainty?>(prefix+"CertaintyFilter","Jistota",[null,..Enum.GetValues<QualityCertainty>().Select(v=>(QualityCertainty?)v)],
            null,v=>v is {} item?Certainty(item):"Veškerá jistota"),146);
        identity.Width=137;identity.Dock=DockStyle.None;identity.PlaceholderText="Identita produktu";identity.AccessibleName="Filtrovat podle identity";
        filters.Controls.AddRange(duplicates?[duplicateKind,feed,identity]:[feed,rule,field,severity,certainty,identity]);
        filter=Add(filters,"Použít filtr",prefix+"Filter",93,()=>Begin(Apply));
        var nav=ExplorerUi.Actions();
        first=Add(nav,"První",prefix+"First",64,()=>Begin(ct=>ReadPage(0,ct)));
        previous=Add(nav,"‹ Zpět",prefix+"Previous",75,()=>Begin(ct=>ReadPage(page-1,ct)));
        next=Add(nav,"Další ›",prefix+"Next",75,()=>Begin(ct=>ReadPage(page+1,ct)));
        open=Add(nav,duplicates?"Členové skupiny":"Otevřít záznam",prefix+"Open",132,()=>Begin(SelectResult));
        Add(nav,"Kopírovat výběr",prefix+"Copy",132,()=>Copy(duplicates && pages!.SelectedIndex==0?groups:findings,
            duplicates && pages!.SelectedIndex==0?[2,3]:[]));
        var memberActions=ExplorerUi.Actions();
        memberFirst=Add(memberActions,"První členové",prefix+"MemberFirst",110,()=>Begin(ct=>ReadMembers(0,ct)));
        memberNext=Add(memberActions,"Další členové",prefix+"MemberNext",111,()=>Begin(ct=>ReadMembers(memberCursor??0,ct)));
        openMember=Add(memberActions,"Otevřít záznam",prefix+"OpenMember",133,()=>Begin(OpenMember));
        Add(memberActions,"Kopírovat členy",prefix+"CopyMembers",133,()=>Copy(members,[3]));

        pages=MappingTabs(prefix+"Results","Výsledky a pokrytí analytické relace");
        pages.TabPages.Add(ExplorerUi.Tab(duplicates?"Skupiny":"Nálezy",duplicates?groups:findings));
        if(duplicates) pages.TabPages.Add(ExplorerUi.Tab("Identita záznamů",findings));
        pages.TabPages.Add(ExplorerUi.Tab("Pokrytí",coverage));
        var dimensions=Enum.GetValues<QualityDimension>();
        dimension=Box(Options(prefix+"Dimension","Členění souhrnu",dimensions,QualityDimension.Feed,Dimension),200);
        dimension.SelectedIndexChanged+=(_,_)=>RefreshAggregate();
        if(!duplicates)
        {
            var aggregateActions=ExplorerUi.Actions();aggregateActions.Controls.Add(dimension);
            pages.TabPages.Add(ExplorerUi.Tab("Souhrn",ExplorerUi.Rows((aggregateActions,false),(aggregates,true))));
        }
        pages.SelectedIndexChanged+=(_,_)=>
        {
            filters.Visible=nav.Visible=IsResultsTab;
            detail.Visible=IsResultsTab;
            if(session!=null && operation==null && IsResultsTab) Begin(Apply);
            else RefreshAvailability();
        };
        if(duplicates)
        {
            var split=new ExplorerSplit(prefix+"Split",Orientation.Horizontal,196,156,57);
            split.Panel1.Controls.Add(ExplorerUi.Rows((filters,false),(pages,true),(nav,false)));
            split.Panel2.Controls.Add(ExplorerUi.Rows((detail,false),(members,true),(memberActions,false)));
            Append(split,true);
        }
        else Append(ExplorerUi.Rows((filters,false),(pages,true),(nav,false),(detail,false)),true);
        Append(status);
        groups.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0) Begin(SelectResult);};
        findings.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0) Begin(SelectResult);};
        members.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0) Begin(OpenMember);};
        findings.CellEnter+=(_,e)=>{if(e.RowIndex>=0 && findings.TryItemAt(e.RowIndex,out var item)) ShowFinding(item);};
        Content.SizeChanged+=(_,_)=>summary.MaximumSize=status.MaximumSize=detail.MaximumSize=new(Math.Max(130,Content.Width-10),0);
        leaseCheck.Tick+=(_,_)=>{if(session?.LeaseExpired==true){status.Text=SearchPresentation.Expired;RefreshAvailability();}};
        leaseCheck.Start();
        RefreshAvailability();
    }

    private bool IsResultsTab=>pages.SelectedIndex==0 || duplicates && pages.SelectedIndex==1;
    private bool ShowGroups=>duplicates && pages.SelectedIndex==0;
    private static FluentComboBox Box(FluentComboBox box,int width) {box.Width=width;box.Dock=DockStyle.None;return box;}
    private static FluentButton Add(FlowLayoutPanel panel,string label,string name,int width,Action action,bool primary=false)
    {
        var button=MappingButton(label,name,width,primary);button.Click+=(_,_)=>action();panel.Controls.Add(button);return button;
    }
    private static Guid Id(long cursor)=>new((int)(cursor>>32),(short)(cursor>>16),(short)cursor,new byte[8]);
    private static string N(long value)=>value.ToString("N0",CultureInfo.CurrentCulture);
    private static string Known(long value,bool lower)=>(lower?"≥ ":"")+N(value);
    private string FeedName(Guid? id)=>id is {} value?names.GetValueOrDefault(value,"—"):"Více feedů";
    private string Field(Guid id)=>fields.GetValueOrDefault(id,"—");
    private static string Join(string[] values)=>values.Length==0?"—":string.Join(" · ",values.Select(v=>v.Length==0?"⟨prázdné⟩":v));

    internal void RefreshAvailability()
    {
        bool idle=!stopping && operation==null && operations.Scheduler!=null;
        bool live=idle && session is {LeaseExpired:false};
        configure.Enabled=start.Enabled=idle;cancel.Enabled=!stopping && operation!=null && dialog==null;
        if(manageRules!=null) manageRules.Enabled=idle;
        filter.Enabled=live && IsResultsTab;
        first.Enabled=previous.Enabled=filter.Enabled && page>0;next.Enabled=filter.Enabled && resultNext!=null;
        open.Enabled=filter.Enabled && (ShowGroups?groups.RowCount:findings.RowCount)>0;
        open.Text=ShowGroups?"Členové skupiny":"Otevřít záznam";
        memberFirst.Enabled=live && group!=null;memberNext.Enabled=memberFirst.Enabled && memberCursor!=null;
        openMember.Enabled=live && members.RowCount>0;
    }

    private void Begin(Func<CancellationToken,Task> action)
    {
        if(operation!=null || stopping || operations.Scheduler==null) return;
        var source=CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        operation=source;RefreshAvailability();
        work=Execute();
        async Task Execute()
        {
            await Task.Yield();
            try {source.Token.ThrowIfCancellationRequested();await action(source.Token);}
            catch(OperationCanceledException) {if(!stopping) status.Text="Operace byla zrušena.";}
            catch(InvalidOperationException) when(source.IsCancellationRequested)
            {if(!stopping) status.Text="Operace byla zrušena.";}
            catch(Exception error) {if(!stopping) status.Text=Error(error);}
            finally {operation=null;source.Dispose();if(!stopping) RefreshAvailability();}
        }
    }

    private async Task LoadChoices(CancellationToken token)
    {
        (library,schema)=await operations.Read(c=>(c.ReadLibrary(token),c.ReadSemanticSchema()));
        token.ThrowIfCancellationRequested();
        names=library.Feeds.ToDictionary(f=>f.Id,f=>f.Name);
        fields=schema.Fields.ToDictionary(f=>f.Id,f=>f.Name);
    }

    private QualityPreferences Defaults()=>new(new(All:true),schema.Fields.Where(x=>!x.Archived && x.Key=="gtin").Select(x=>x.Id).ToArray());
    private QualityConfiguration Rules()=>loadRules() is string json?QualityConfiguration.Read(json):QualityPresets.Create(schema);

    private async Task Configure(CancellationToken token)
    {
        await LoadChoices(token);
        var selected=QualityDialogs.Scope(this,library,schema,preferences??Defaults(),dark,duplicates,Owned);
        if(selected==null) return;
        token.ThrowIfCancellationRequested();
        await ReleaseRun();
        preferences=selected;PreferencesChanged?.Invoke(this,EventArgs.Empty);
        status.Text="Rozsah uložen. Výsledky se změní po novém spuštění.";
    }

    private async Task ManageRules(CancellationToken token)
    {
        await LoadChoices(token);
        var chosen=QualityDialogs.Manage(this,schema,Rules(),dark,Owned);
        if(chosen!=null)
        {
            token.ThrowIfCancellationRequested();
            await ReleaseRun();
            saveRules(chosen.Write());
            status.Text="Pravidla uložena. Výsledky se změní po novém spuštění.";
        }
    }

    private DialogResult Owned(Form form)
    {
        Form? previous=dialog;
        dialog=form;RefreshAvailability();
        try {return form.ShowDialog((IWin32Window?)previous??this);}
        finally {dialog=previous;if(stopping) previous?.Close();}
    }

    private async Task Run(CancellationToken token)
    {
        await ReleaseRun();
        status.Text="Připravuji rozsah…";
        await LoadChoices(token);
        var chosen=preferences??Defaults();
        QualityRule[] enabled=duplicates?[]:Rules().Rules.Where(r=>r.Enabled).ToArray();
        QualityRule[] active=enabled.Where(r=>QualityPresets.Invalid(r,schema)==null).ToArray();
        int invalid=enabled.Length-active.Length;
        if(!duplicates && active.Length==0)
        {status.Text=invalid==0?"Aktivujte alespoň jedno pravidlo.":"Ve správci pravidel opravte nebo deaktivujte neplatná pravidla.";return;}
        var request=new QualityRequest(chosen.Scope,chosen.Identity,active,duplicates,chosen.IgnoreCase,chosen.TrimIdentity,chosen.Price);
        var progress=new Progress<ComparisonStage>(s=>
        {
            if(stopping || token.IsCancellationRequested) return;
            status.Text=s switch
            {
                ComparisonStage.Scope=>"Připínám vybrané generace…",ComparisonStage.Identities=>"Čtu indexované hodnoty a vyhodnocuji pravidla…",
                ComparisonStage.Values=>"Sestavuji skupiny shodných identit…",ComparisonStage.Results=>"Počítám souhrny…",_=>status.Text
            };
        });
        session=await operations.Run(duplicates?"hledání duplicit":"kontrola kvality dat",(scheduler,ct)=>
            Task.Run(()=>scheduler.Catalog.CheckQuality(request,progress,ct),ct),token,Error);
        try
        {
            token.ThrowIfCancellationRequested();
            coverage.SetRows(session.Sources.ToArray());
            Populate(feed,session.Sources.Select(s=>(s.Feed,s.Name)),"Všechny feedy");
            Populate(rule,active.Select(x=>(x.Id,x.Name)),"Všechna pravidla");
            Populate(field,active.SelectMany(x=>x.Fields).Distinct().Select(x=>(x,Field(x))),"Všechna pole");
            var s=session.Summary;
            string scope=$"Feedy {N(s.ReadFeeds)} / {N(s.Feeds)}   ·   Záznamy {N(s.Records)}";
            summary.Text=duplicates?scope+$"   ·   Skupiny uvnitř feedů {N(s.WithinGroups)}   ·   Shody napříč feedy {N(s.CrossGroups)}"+
                $"\nBez klíče {N(session.Sources.Sum(x=>x.MissingKey))}   ·   Více klíčů {N(session.Sources.Sum(x=>x.AmbiguousKey))}   ·   Opakování v záznamu {N(session.Sources.Sum(x=>x.RepeatedIdentifier))}":
                scope+$"   ·   Pravidla {N(s.Rules)}   ·   Vyhodnoceno {N(s.Evaluated)} z {N(s.Evaluated+s.Unavailable)} kontrol"+
                $"\nChyby {Known(s.Errors,s.FindingsLowerBound)}   ·   Upozornění {Known(s.Warnings,s.FindingsLowerBound)}   ·   Informace {Known(s.Information,s.FindingsLowerBound)}   ·   Podmíněné {N(s.Conditional)}"+
                $"   ·   Dotčené záznamy {Known(s.AffectedRecords,s.FindingsLowerBound)}   ·   Skupiny duplicit {N(s.WithinGroups)}";
            if(s.Availability is {} counts)
                summary.Text+=$"\nNálezy {Known(counts.Known,s.FindingsLowerBound)} · dostupné {N(counts.Stored)} · vynechané {N(counts.Omitted)}"+
                    $"   |   Nevyhodnotitelné {N(counts.Unavailable)} · dostupné {N(counts.StoredUnavailable)} · skryté {N(counts.HiddenUnavailable)} · vynechané {N(counts.OmittedUnavailable)}";
            if(invalid>0) summary.Text+=$"\nVynechaná neplatná pravidla {N(invalid)}. Podrobnosti jsou ve správci pravidel.";
            RefreshAggregate();
            if(!IsResultsTab) pages.SelectedIndex=0;
            await Apply(token);
        }
        catch {await ReleaseRun();throw;}
    }

    private static void Populate(ComboBox combo,IEnumerable<(Guid Id,string Name)> items,string any)
    {
        Guid? selected=(combo.SelectedItem as Option<Guid?>)?.Value;
        combo.Items.Clear();combo.Items.Add(new Option<Guid?>(null,any));
        combo.Items.AddRange(items.Select(r=>new Option<Guid?>(r.Id,r.Name)).Cast<object>().ToArray());
        combo.SelectedIndex=Math.Max(0,Array.FindIndex(combo.Items.Cast<Option<Guid?>>().ToArray(),x=>x.Value==selected));
    }

    private QualityQuery query=new();
    private DuplicateKind kind;
    private async Task Apply(CancellationToken token)
    {
        query=new((feed.SelectedItem as Option<Guid?>)?.Value,(rule.SelectedItem as Option<Guid?>)?.Value,
            Value<QualitySeverity?>(severity),(field.SelectedItem as Option<Guid?>)?.Value,Value<QualityCertainty?>(certainty),identity.Text);
        kind=Value<DuplicateKind>(duplicateKind);
        cursors.Clear();cursors.Add(0);
        await ReadPage(0,token);
    }

    private async Task ReadPage(int number,CancellationToken token)
    {
        if(session is not {} run || !IsResultsTab || number<0 || number>=cursors.Count) return;
        bool show=ShowGroups;
        long cursor=cursors[number];
        int rows;
        long? available=null;
        if(show)
        {
            var data=await Task.Run(()=>run.Groups(kind,query.Feed,query.Identity,cursor,cancellation:token),token);
            token.ThrowIfCancellationRequested();
            groups.SetRows(data.Rows.ToArray());rows=data.Rows.Count;resultNext=data.Next;
        }
        else
        {
            var data=await Task.Run(()=>run.Findings(query,cursor,cancellation:token),token);
            token.ThrowIfCancellationRequested();
            findings.SetRows(data.Rows.ToArray());rows=data.Rows.Count;resultNext=data.Next;
            available=data.Available;
        }
        if(ShowGroups!=show || !IsResultsTab) {resultNext=null;return;}
        page=number;
        if(resultNext is long following && cursors.Count==number+1) cursors.Add(following);
        group=null;memberCursor=null;members.SetRows([]);
        detail.Text=show?"Vyberte skupinu duplicit.":"Vyberte nález.";
        if(!show && findings.TryItemAt(0,out var finding)) ShowFinding(finding);
        status.Text=$"Strana {number+1} · {N(rows)} položek"+(available is long total?$" · {N(total)} dostupných po filtrování":"")+
            (run.Summary.InputLimit is string input?" · Neúplné vstupy ("+Limit(input)+")":"")+
            (run.Summary.ResultLimit is string result?" · Neúplný přehled ("+Limit(result)+")":"");
    }

    private void RefreshAggregate()
    {
        if(duplicates || dimension.SelectedIndex<0 || session==null) return;
        aggregates.SetRows(session.Aggregates(Value<QualityDimension>(dimension)).Select(x=>x.Dimension==QualityDimension.Severity &&
            Enum.TryParse<QualitySeverity>(x.Key,out var s)?x with {Label=Severity(s)}:x).ToArray());
    }

    private async Task SelectResult(CancellationToken token)
    {
        if(ShowGroups && groups.CurrentCell is {} cell && groups.TryItemAt(cell.RowIndex,out var picked))
        {
            group=picked;await ReadMembers(0,token);
        }
        else if(findings.CurrentCell is {} current && findings.TryItemAt(current.RowIndex,out var result) && result.Record is {} record)
            await OpenRecord(record,token);
    }

    private async Task ReadMembers(long cursor,CancellationToken token)
    {
        if(session is not {} run || group is not {} chosen) return;
        var data=await Task.Run(()=>run.Members(chosen.Cursor,cursor,cancellation:token),token);
        token.ThrowIfCancellationRequested();
        members.SetRows(data.Rows.ToArray());memberCursor=data.Next;
        detail.Text=$"{chosen.Identity}   ·   {N(chosen.Records)} záznamů   ·   {N(chosen.Feeds)} feedů"+
            (chosen.Complete?"":"   ·   Počet odpovídá dostupné části vstupu");
    }

    private Task OpenMember(CancellationToken token)=>members.CurrentCell is {} cell && members.TryItemAt(cell.RowIndex,out var item)
        ?OpenRecord(item.Record,token):Task.CompletedTask;

    private async Task OpenRecord(QualityRecord record,CancellationToken token)
    {
        if(session is not {} run) return;
        var navigation=await Task.Run(()=>run.RecordNavigation(token),token);
        token.ThrowIfCancellationRequested();
        using var window=ExplorerUi.Dialog(this,"Detail záznamu",new(1050,725));
        window.Name="QualityRecordWindow";
        using var pane=new SearchRecordPane(operations,lifetime,(id,path,at)=>{window.Close();openViewer(id,path,at);},expanded:true);
        var buttons=ExplorerUi.Actions();
        window.CancelButton=Add(buttons,"Zavřít","QualityCloseRecord",80,window.Close);
        window.Controls.Add(ExplorerUi.Rows((pane,true),(buttons,false)));
        ExplorerUi.Theme(window,dark);pane.UseTheme(dark);
        var id=record.Record.Identity;
        pane.ShowRecord(navigation,new(id,record.Record.Ordinal,0,record.Path,record.Occurrence,"",null,null),FeedName(id.FeedId),schema,library);
        try {Owned(window);}
        finally {await pane.StopAsync();}
    }

    private void ShowFinding(QualityFinding item)
    {
        detail.Text=$"{item.RuleName} · {Certainty(item.Certainty)} · {Code(item.Code)}"+
            (item.Record is {} entry?$"   ·   Generace {entry.Record.Identity.GenerationId.ToString()[..8]}, záznam {N(entry.Record.Ordinal)}":"")+
            $"\nPůvodní {Evidence(item.Original,item.OriginalCoverage,150)}   ·   Interpretovaná {Evidence(item.Interpreted,item.InterpretedCoverage,150)}"+
            (item.Expected is {} expected?"   ·   Podmínka "+QualityDialogs.Expected(expected):"")+
            (item.Context is {Length:>0} context?"   ·   "+ViewerPresentation.Short(Join(context.Select(ContextText).ToArray()),180):"");
    }

    private static string ContextText(string value)=>value switch
    {
        "HistoricalWithoutProof"=>"Historická hodnota bez doloženého převodu",
        "HistoricalProof"=>"Doložený převod ze starší interpretace",
        _=>Enum.TryParse<RadimHub.XmlProcessing.UnitOrigin>(value,out var origin)?UnitPresentation.Origin(origin):value
    };

    internal static string Evidence(string[] values,QualityValueCoverage coverage,int visible=int.MaxValue)
    {
        var labels=new List<string>();
        if(coverage.HasFlag(QualityValueCoverage.Truncated)) labels.Add("zkráceno");
        if(coverage.HasFlag(QualityValueCoverage.Omitted)) labels.Add("část výskytů vynechána");
        if(coverage.HasFlag(QualityValueCoverage.Unknown)) labels.Add("úplnost neznámá");
        if(coverage.HasFlag(QualityValueCoverage.Missing)) labels.Add("chybí");
        string value=Join(values);
        if(value.Length>visible) value=ViewerPresentation.Short(value,visible);
        return labels.Count==0?value:"⟨"+string.Join(", ",labels)+"⟩ "+value;
    }

    private string Coverage(QualitySource source)
    {
        var notes=source.Fields.Where(x=>x.Value!=QualityFieldCoverage.Indexed).Select(x=>Field(x.Key)+" · "+CoverageName(x.Value.ToString())).ToList();
        if(source.Origin==null) notes.Insert(0,"Generace chybí");
        else
        {
            notes.Insert(0,"Generace "+source.Origin.Identity.GenerationId.ToString()[..8]);
            if(source.Older) notes.Add("Starší snapshot");
            if(source.Candidate || source.Review) notes.Add("Novější generace nebo čeká na prověření");
        }
        return string.Join(" · ",notes);
    }

    private void ClipboardFor(DataGridView grid,params int[] numbers)
    {
        grid.SelectionMode=DataGridViewSelectionMode.CellSelect;
        grid.ClipboardCopyMode=DataGridViewClipboardCopyMode.Disable;
        foreach(DataGridViewColumn column in grid.Columns) column.SortMode=DataGridViewColumnSortMode.NotSortable;
        grid.KeyDown+=(_,e)=>{if(e.Control && e.KeyCode==Keys.C){e.SuppressKeyPress=true;Copy(grid,numbers);}};
        grid.ContextMenuStrip=new ContextMenuStrip();
        grid.ContextMenuStrip.Items.Add("Kopírovat výběr",null,(_,_)=>Copy(grid,numbers));
        grid.CellToolTipTextNeeded+=(_,e)=>{if(e.RowIndex>=0 && e.ColumnIndex>=0) e.ToolTipText=grid[e.ColumnIndex,e.RowIndex].Value?.ToString();};
    }

    private void Copy(DataGridView grid,int[] numbers)
    {
        try
        {
            var selected=grid.SelectedCells.Cast<DataGridViewCell>().Select(c=>(c.RowIndex,c.ColumnIndex)).ToArray();
            if(selected.Length==0 && grid.CurrentCell is {} current) selected=[(current.RowIndex,current.ColumnIndex)];
            status.Text=SearchClipboard.Encode(SearchClipboard.Rectangle(grid,selected,Cell)).Publish(SearchClipboard.Write);

            SearchClipboardCell Cell(int row,int column)
            {
                string text=grid[column,row].Value?.ToString()??"";
                if(numbers.Contains(column) && long.TryParse(text,NumberStyles.AllowThousands,CultureInfo.CurrentCulture,out long value))
                    return new(value.ToString(CultureInfo.InvariantCulture),Number:true);
                var coverage=QualityValueCoverage.Complete;
                if(grid==findings && column is 7 or 8 && findings.TryItemAt(row,out var item))
                    coverage=column==7?item.OriginalCoverage:item.InterpretedCoverage;
                if(grid==members && column==2 && members.TryItemAt(row,out var member)) coverage=member.Record.IdentifierCoverage;
                return new(text,Limited:(coverage&(QualityValueCoverage.Truncated|QualityValueCoverage.Omitted|QualityValueCoverage.Unknown))!=0);
            }
        }
        catch(InvalidDataException error) {status.Text=error.Message;}
        catch(System.Runtime.InteropServices.ExternalException) {status.Text=SearchClipboard.Unavailable;}
    }

    private async Task ReleaseRun()
    {
        var old=session;session=null;group=null;resultNext=memberCursor=null;
        groups.SetRows([]);findings.SetRows([]);members.SetRows([]);coverage.SetRows([]);aggregates.SetRows([]);
        summary.Text=duplicates?"Vyberte rozsah a identifikační klíč.":"Vyberte rozsah a pravidla kontroly.";
        detail.Text=duplicates?"Vyberte skupinu duplicit.":"Vyberte nález.";
        if(old!=null) await old.DisposeAsync();
    }

    internal async Task StopAsync()
    {
        stopping=true;leaseCheck.Stop();dialog?.Close();operation?.Cancel();
        await work;await ReleaseRun();
    }

    public override void ApplyTheme(ControlTokens colors,bool dark)
    {
        base.ApplyTheme(colors,dark);this.dark=dark;ExplorerUi.Theme(Content,dark);
        status.ForeColor=colors.Muted;
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) leaseCheck.Dispose();
        base.Dispose(disposing);
    }

    internal static string Severity(QualitySeverity value)=>value switch
    {QualitySeverity.Error=>"Chyba",QualitySeverity.Warning=>"Upozornění",_=>"Informace"};
    internal static string Certainty(QualityCertainty value)=>value switch
    {QualityCertainty.Proven=>"Doložené",QualityCertainty.Conditional=>"Podmíněné",_=>"Nevyhodnotitelné"};
    private static string Dimension(QualityDimension value)=>value switch
    {QualityDimension.Feed=>"Podle feedu",QualityDimension.Rule=>"Podle pravidla",QualityDimension.Field=>"Podle pole",
     QualityDimension.Severity=>"Podle závažnosti",_=>"Podle pokrytí pole"};
    private static string CoverageName(string value)=>value switch
    {"Indexed"=>"Indexováno","Unmapped"=>"Nenamapováno","Unindexed"=>"Neindexováno","DifferentMeaning"=>"Jiný význam",_=>value};
    private static string Limit(string value)=>value switch
    {"Records"=>"počet záznamů","Findings"=>"počet nálezů","Storage"=>"kapacita úložiště",_=>"časový limit"};
    private static string Error(Exception error)=>error.Message switch
    {
        "QualityConfiguration" or "InvalidRule" or "MissingRuleField"=>"Zkontrolujte rozsah a konfiguraci aktivních pravidel. Pole může ve schématu chybět.",
        "SearchExpiredRepeatSearch"=>SearchPresentation.Expired,"FeedScopeBudget"=>"Zmenšete rozsah na nejvýše 32 feedů.",
        "QualityTime"=>"Vypršel čas pro načtení přehledu. Zkuste užší filtr.",
        "QualityConfigurationSize"=>"Uložená konfigurace pravidel přesahuje limit 128 KiB.",
        _ when error is System.Text.Json.JsonException=>"Uložená konfigurace pravidel má nepodporovaný formát.",
        _=>FeedText.Error(error)
    };
    private static string Code(string value)=>value switch
    {
        "MissingKey"=>"Chybí identifikační hodnota","AmbiguousKey"=>"Více odlišných identifikátorů","LimitedKey"=>"Neúplná množina identifikátorů",
        "UncoveredKey"=>"Klíč nelze v indexu ověřit","RepeatedIdentifier"=>"Opakovaná stejná hodnota","DifferentIdentifiers"=>"Více různých hodnot",
        "MissingValue"=>"Hodnota chybí","EmptyValue"=>"Prázdná hodnota","WhitespaceValue"=>"Pouze mezery","EdgeSpace"=>"Okrajové mezery",
        "Limited"=>"Hodnota nebo množina je neúplná","InterpretationMissing"=>"Interpretovaná hodnota není dostupná",
        "Unmapped"=>"Pole není namapováno","Unindexed"=>"Pole není indexováno",
        "Meaning"=>"Historické pole má jiný význam","TextTooShort"=>"Text je příliš krátký","TextTooLong"=>"Text je příliš dlouhý",
        "NotAllowed"=>"Hodnota mimo povolený seznam","Forbidden"=>"Zakázaná hodnota","GtinLength"=>"Nepovolená délka GTIN",
        "GtinDigits"=>"GTIN obsahuje jiné znaky než ASCII číslice","GtinCheck"=>"Nesprávná kontrolní číslice",
        "Kn8Format"=>"KN8 vyžaduje osm ASCII číslic","CountryFormat"=>"Kód země není ve formátu alpha-2",
        "CountryCode"=>"Kód země chybí v nastaveném seznamu","CurrencyFormat"=>"Měna nemá tři velká ASCII písmena",
        "UrlSyntax"=>"Neplatná syntaxe URL","UrlPolicy"=>"Adresa odporuje zásadám pro obrázky","RepeatedUrl"=>"Opakovaná URL",
        "UnitTarget" or "UnknownUnitTarget"=>"Nedoložený nebo nekompatibilní cíl normalizace",
        "UnitEvidenceUnavailable"=>"Provenance přesahuje dostupný výřez","PriceBasis"=>"Nedoložený cenový základ",
        "PriceMismatch"=>"Cenové základy se liší","MultipleValues"=>"Vztah vyžaduje jedinou hodnotu v každém poli",
        "InvalidNumber"=>"Neplatné číslo","Positive"=>"Hodnota není kladná","Negative"=>"Záporná hodnota",
        "Range"=>"Hodnota je mimo rozsah","Integer"=>"Hodnota není celé číslo","DecimalPlaces"=>"Příliš mnoho desetinných míst",
        "OrientationReview"=>"Prověřte vztah rozměrů a orientaci balení","Relation"=>"Hodnoty nevyhovují vztahu",
        "NotUnique"=>"Klíč se ve feedu opakuje",_=>UnitPresentation.Error(value)??CodeUnit(value)
    };
    private static string CodeUnit(string value)=>value switch
    {"UnitUnproven" or "UnitUnverified" or "UnitUnknown" or "UnknownUnit"=>"Nedoložená jednotka",
     "UnitAssumed" or "AssumedUnit"=>"Předpokládaná jednotka","UnitHistorical" or "HistoricalUnit"=>"Historická interpretace jednotky",
     _=>"Kontrolu nelze doložit ("+value+")"};
}
