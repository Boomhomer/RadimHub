using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class HistorySection : ExplorerSectionView
{
    private readonly ExplorerOperations operations;
    private readonly CancellationToken lifetime;
    private readonly Action<GenerationIdentity,string,long> openViewer;
    private readonly Label scope=ExplorerUi.Label("Vyberte feed, dvě generace a pravidla identity.");
    private readonly Label summary=ExplorerUi.Label(""),status=ExplorerUi.Label(""),memberInfo=ExplorerUi.Label("");
    private readonly ExplorerGrid<HistoryRow> results;
    private readonly ExplorerGrid<HistoryMember> members;
    private readonly ExplorerGrid<HistorySource> coverage;
    private readonly FluentButton configure,start,cancel,apply;
    private readonly FluentComboBox state;
    private readonly FluentTextBox identity;
    private readonly System.Windows.Forms.Timer leaseCheck=new(){Interval=1000};
    private readonly AssortmentBars chart=new();
    private HistoryFilter filter=new();
    private HistorySelection? selection;
    private HistoryPreferences? preferences;
    private HistorySession? session;
    private Form? dialog;
    private CancellationTokenSource? operation;
    private Task work=Task.CompletedTask;
    private long? nextMember;
    private string? memberKey,memberLabel,resultNext;
    private bool dark,stopping;
    private readonly bool valueMode;
    private readonly ExplorerGrid<HistoryValueChange>? changes;
    private readonly FluentComboBox? valueFilter;

    internal event EventHandler? PreferencesChanged;
    internal HistoryPreferences? Preferences=>preferences;
    internal void Restore(HistoryPreferences? value)
    {
        if(value is {Identity.Fields.Length:>=1 and <=4}) preferences??=value;
    }
    private WorkingFeed? workingFeed;
    /// <summary>
    /// Změněný pracovní feed předvyplní feed v nastavení. Hotové výsledky zůstanou; nespuštěný výběr jiného
    /// feedu se zruší, aby se omylem neporovnal jiný feed, než ukazuje lišta pracovního feedu.
    /// </summary>
    internal void UseWorkingFeed(WorkingFeed? feed,bool apply)
    {
        var previous=workingFeed;
        workingFeed=feed;
        if(!apply)
        {
            // Přejmenovaný pracovní feed: výzva k výběru generací ukáže nový název.
            if(feed!=null && previous?.Id==feed.Id && scope.Text==ScopePrompt(previous)) scope.Text=ScopePrompt(feed);
            return;
        }
        if(feed==null) return;
        if(preferences!=null && preferences.Feed!=feed.Id) {preferences=preferences with {Feed=feed.Id};PreferencesChanged?.Invoke(this,EventArgs.Empty);}
        if(session==null && operation==null && selection?.Request.Feed!=feed.Id)
        {
            selection=null;
            scope.Text=ScopePrompt(feed);
            RefreshAvailability();
        }
    }
    private static string ScopePrompt(WorkingFeed feed)=>$"{feed.Name}   ·   generace a klíč vyberte v nastavení.";

    internal HistorySection(ExplorerOperations operations,CancellationToken lifetime,Action<GenerationIdentity,string,long> viewer,bool values=false)
        :base(values?"Porovnání hodnot":"Historie sortimentu","",fill:true)
    {
        this.operations=operations;this.lifetime=lifetime;openViewer=viewer;
        valueMode=values;
        string prefix=values?"HistoryValue":"History";
        identity=ExplorerUi.TextBox(prefix+"IdentityFilter",maxLength:512);
        HideTitle();HideDescription();Padding=new(6,9,6,4);
        scope.Name=prefix+"ScopeSummary";summary.Name=prefix+"Summary";status.Name=prefix+"Status";memberInfo.Name=prefix+"MemberInfo";
        ExplorerColumn<HistoryRow>[] countColumns=values?
            [new("Změny hodnot",109,x=>N(x.ValueChanges),x=>x.ValueChanges),new("Nejisté hodnoty",117,x=>N(x.UncertainValues),x=>x.UncertainValues)]:
            [new("Před",58,x=>N(x.Before),x=>x.Before),new("Po",58,x=>N(x.After),x=>x.After)];
        results=new(prefix+"Results",values?"Historické změny hodnot":"Historické změny sortimentu",x=>ResultId(x.Cursor),
            [new(values?"Sortiment":"Změna",139,x=>State(x.State)),new("Identita",165,x=>x.Identity),new("Název",205,x=>x.Name??"—"),
             new("Zdroj názvu",109,x=>x.NameGeneration?.ToString()[..8]??"—",Technical:true),..countColumns,new("Pokrytí",106,x=>x.Complete?"Úplné":"Omezené"),
             new("Shoda",146,x=>x.Conditional?"Podmíněná":Compatibility(session?.Summary.Compatibility??HistoryIdentityCompatibility.Unknown))]);
        members=new(prefix+"Members","Všechny odpovídající záznamy",x=>MemberId(x.Cursor),
            [new("Strana",100,x=>session?.Sources[0].Generation.Id==x.Record.Identity.GenerationId?"Výchozí":"Cílová"),
             new("Generace",130,x=>x.Record.Identity.GenerationId.ToString()[..8],Technical:true),
             new("Záznam",78,x=>N(x.Record.Ordinal),x=>x.Record.Ordinal),new("Původní identifikátory",294,x=>string.Join(" · ",x.OriginalIdentifiers)),
             new("Klíč",158,x=>x.Repeated?"Opakovaná stejná hodnota":x.KeyStatus switch
             {
                 HistoryKeyStatus.Usable=>"Jednoznačný",HistoryKeyStatus.Missing=>"Chybí",HistoryKeyStatus.Ambiguous=>"Více hodnot",
                 HistoryKeyStatus.Limited=>"Omezená hodnota",_=>"Nedostupný v indexu"
             })]);
        coverage=new(prefix+"Coverage","Pokrytí a původ identit",x=>x.Generation.Id,
            [new("Akvizice",130,x=>HistorySelectionDialog.When(x.Generation.Acquired),x=>x.Generation.Acquired),new("Stav",132,x=>HistorySelectionDialog.Kind(x.Generation.Kind)),
             new("Čtení",106,x=>x.Exhausted?"Dokončeno":x.Searchable?"Částečné":"Bez záznamové cesty"),
             new("Záznamy",81,x=>N(x.Scanned),x=>x.Scanned),new("Chybí klíč",86,x=>N(x.Missing),x=>x.Missing),
             new("Více hodnot",95,x=>N(x.Ambiguous),x=>x.Ambiguous),new("Omezené",87,x=>N(x.Limited),x=>x.Limited),
             new("Opakování",86,x=>N(x.Repeated),x=>x.Repeated),new("Pole",445,x=>string.Join(" · ",x.Fields.Select(f=>
                 (selection?.Schema.Fields.FirstOrDefault(s=>s.Id==f.Key)?.Name??f.Key.ToString())+" – "+FieldCoverage(f.Value)))),
             new("Generace",116,x=>x.Generation.Id.ToString()[..8],Technical:true)]);
        ExplorerUi.ColumnKeys(results,"status","identity","name","name-origin-id",values?"changes":"before",values?"uncertain":"after","coverage","identity-match");
        ExplorerUi.ColumnKeys(members,"side","generation-id","ordinal","original","status");
        ExplorerUi.ColumnKeys(coverage,"acquired","state","scan","records","missing","ambiguous","limited","repeated","fields","generation-id");

        var actions=ExplorerUi.Actions();
        configure=Add(actions,values?"Generace, identita a pole…":"Feed, generace a klíč…",prefix+"Scope",values?200:171,()=>Begin(Configure));
        start=Add(actions,values?"Porovnat hodnoty":"Porovnat sortiment",prefix+"Run",151,()=>Begin(Run),true);
        Add(actions,"Exportovat…",prefix+"Export",110,()=>Begin(ct=>session==null?Task.CompletedTask:
            ExportCenter.Show(this,operations,ct,dark,new Dictionary<string,ExportSource>
                {["Celý dostupný výsledek"]=valueMode?ExportSources.HistoryValues(session,new()):ExportSources.History(session,new()),
                    ["Aktuální globální filtr"]=valueMode?ExportSources.HistoryValues(session,filter):ExportSources.History(session,filter)})));
        cancel=Add(actions,"Zrušit",prefix+"Cancel",74,()=>{status.Text="Ruším porovnání…";operation?.Cancel();});
        var filters=ExplorerUi.Actions();
        state=Options<HistoryComparisonState?>(prefix+"State","Typ změny",[null,..Enum.GetValues<HistoryComparisonState>().Select(s=>(HistoryComparisonState?)s)],
            null,v=>v==null?"Všechny identity":State(v.Value));
        state.Dock=DockStyle.None;state.Width=160;
        identity.Dock=DockStyle.None;identity.Width=205;identity.PlaceholderText="Identita produktu";identity.AccessibleName="Filtrovat podle identity";
        if(values)
        {
            valueFilter=Options(prefix+"Kind","Filtrovat hodnoty",new[]{0,1,2},1,
                i=>i==1?"Změněné hodnoty":i==2?"Nejisté hodnoty":"Všechny identity");
            valueFilter.Dock=DockStyle.None;valueFilter.Width=198;
            filters.Controls.AddRange([valueFilter,identity]);
        }
        else filters.Controls.AddRange([state,identity]);
        apply=Add(filters,"Použít filtr",prefix+"Filter",94,()=>Begin(Apply));
        bool Active()=>!stopping && operation==null && operations.Scheduler!=null && session is {LeaseExpired:false};
        // Detail identity je výchozí akce (dvojklik, Enter); ostatní akce nese kontextová nabídka.
        GridCommand detail=new(values?"Porovnané hodnoty":"Doložené záznamy",prefix+"OpenMembers",()=>Begin(SelectRow),
            ()=>Active() && Current(results)!=null);
        results.AddCommands(values?[detail]:[detail,new("Záznamy bez použitelné identity",prefix+"Unresolved",
            ()=>Begin(t=>ReadMembers(null,0,t)),()=>Active() && session?.Summary.Unusable>0)]);
        // Další identity a záznamy se dočtou při posunu na konec tabulky.
        GridPaging.LoadOnScroll(results,()=>{if(resultNext!=null && Active()) Begin(t=>Page(true,t));});
        GridPaging.LoadOnScroll(members,()=>{if(nextMember is long cursor && Active()) Begin(t=>ReadMembers(memberKey,cursor,t));});
        members.AddCommands(new GridCommand("Otevřít záznam",prefix+"OpenRecord",()=>Begin(OpenRecord),()=>Active() && Current(members)!=null));
        EnableClipboard(results,[4,5],status,name:prefix+"Copy");EnableClipboard(members,[2],status,name:prefix+"MemberCopy");
        EnableClipboard(coverage,[3,4,5,6,7],status);
        var pages=MappingTabs(prefix+"ResultTabs","Výsledky a pokrytí");
        pages.TabPages.Add(ExplorerUi.Tab(values?"Porovnané identity":"Změny sortimentu",ExplorerUi.Rows((filters,false),(results,true))));
        pages.TabPages.Add(ExplorerUi.Tab("Pokrytí",coverage));
        var split=new ExplorerSplit(prefix+"Split",Orientation.Horizontal,values?225:169,130,values?45:66);
        split.Panel1.Controls.Add(pages);
        Control memberBody=members;
        if(values)
        {
            changes=BuildChangesGrid();
            changes.AddCommands(new GridCommand("Důkazy změny…","HistoryValueDetail",()=>Begin(OpenChange),()=>Active() && Current(changes)!=null));
            EnableClipboard(changes,[],status,ChangeCell,"HistoryValueCopyFields");
            var details=MappingTabs("HistoryValueDetailTabs","Hodnoty a doložené záznamy");
            details.TabPages.Add(ExplorerUi.Tab("Hodnoty",changes));
            details.TabPages.Add(ExplorerUi.Tab("Záznamy",memberBody));
            split.Panel2.Controls.Add(ExplorerUi.Rows((memberInfo,false),(details,true)));
        }
        else split.Panel2.Controls.Add(ExplorerUi.Rows((memberInfo,false),(memberBody,true)));
        Append(actions);Append(scope);Append(summary);if(!values) Append(chart);Append(split,true);Append(status);
        results.SelectionUpdated+=(_,_)=>RefreshAvailability();
        members.SelectionUpdated+=(_,_)=>RefreshAvailability();
        results.CurrentCellChanged+=(_,_)=>RefreshAvailability();
        members.CurrentCellChanged+=(_,_)=>RefreshAvailability();
        Content.SizeChanged+=(_,_)=>scope.MaximumSize=summary.MaximumSize=status.MaximumSize=new(Math.Max(130,Content.Width-10),0);
        leaseCheck.Tick+=(_,_)=>{if(session?.LeaseExpired==true){status.Text=SearchPresentation.Expired;RefreshAvailability();}};
        leaseCheck.Start();
        RefreshAvailability();
    }

    internal static FluentButton Add(FlowLayoutPanel panel,string text,string name,int width,Action action,bool primary=false)
    {
        var button=MappingButton(text,name,width,primary);
        button.Click+=(_,_)=>action();
        panel.Controls.Add(button);
        return button;
    }

    internal void RefreshAvailability()
    {
        bool idle=!stopping && operation==null && operations.Scheduler!=null;
        bool active=idle && session is {LeaseExpired:false};
        configure.Enabled=idle;start.Enabled=idle && selection!=null;
        ExplorerUi.Running(cancel,operation!=null,dialog==null);
        apply.Enabled=active;
    }

    private void Begin(Func<CancellationToken,Task> action)
    {
        if(stopping || operation!=null || operations.Scheduler==null) return;
        var source=CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        operation=source;RefreshAvailability();
        work=Perform();

        async Task Perform()
        {
            bool done=false;
            try {source.Token.ThrowIfCancellationRequested();await action(source.Token);done=true;}
            catch(Exception) when(source.IsCancellationRequested) {if(!stopping) status.Text="Operace byla zrušena.";}
            catch(Exception error) {if(!stopping) status.Text=Error(error);}
            finally
            {
                operation=null;source.Dispose();
                if(!stopping) RefreshAvailability();
                // Po chybě nebo zrušení se další stránka sama znovu nenačítá.
                if(!stopping && done) {GridPaging.Check(results);GridPaging.Check(members);}
            }
        }
    }

    private async Task Configure(CancellationToken token)
    {
        var (library,schema)=await operations.Read(c=>(c.ReadLibrary(token),c.ReadSemanticSchema()));
        token.ThrowIfCancellationRequested();
        if(library.Feeds.Length==0) {status.Text="Knihovna neobsahuje žádný feed.";return;}
        using var window=new HistorySelectionDialog(operations,this,library,schema,preferences,selection?.Request,dark,token,valueMode,workingFeed?.Id);
        if(Owned(window)!=DialogResult.OK || window.Selection is not {} selected) return;
        token.ThrowIfCancellationRequested();await ReleaseRun();
        selection=new(selected,library,schema);
        preferences=new(selected.Feed,selected.Identity,selected.IncludeCandidates,selected.Values);
        PreferencesChanged?.Invoke(this,EventArgs.Empty);
        scope.Text=$"{library.Feeds.First(f=>f.Id==selected.Feed).Name}   ·   {window.PairText}   ·   "+
            string.Join(" + ",selected.Identity.Fields.Select(id=>schema.Fields.First(f=>f.Id==id).Name))+
            (selected.Values is {} options?$"   ·   {options.Fields.Length} sledovaných polí":"");
        status.Text="Výběr připraven.";
    }

    private DialogResult Owned(Form form)
    {
        dialog=form;RefreshAvailability();
        try {return form.ShowDialog(this);}
        finally {dialog=null;}
    }

    private async Task Run(CancellationToken token)
    {
        if(selection is not {} chosen) return;
        await ReleaseRun();
        var progress=new Progress<ComparisonStage>(s=>
        {
            if(!stopping && !token.IsCancellationRequested)
                status.Text=s switch
                {
                    ComparisonStage.Scope=>"Připravuji obě generace…",
                    ComparisonStage.Identities=>"Načítám indexované identifikátory…",
                    ComparisonStage.Values=>valueMode?"Porovnávám historické hodnoty…":"Porovnávám historické identity…",
                    ComparisonStage.Results=>"Připravuji výsledky…",_=>status.Text
                };
        });
        session=await operations.Run(valueMode?"porovnání historických hodnot":"porovnání sortimentu",
            (scheduler,ct)=>Task.Run(()=>scheduler.Catalog.CompareHistory(chosen.Request,progress,ct),ct),token,Error);
        try
        {
            token.ThrowIfCancellationRequested();
            coverage.SetRows(session.Sources.ToArray());
            var s=session.Summary;
            string K(long value)=>N(value);
            summary.Text=$"Záznamy přečteny {N(s.BeforeRecords)} → {N(s.AfterRecords)}   ·   Identity {K(s.Identities)}"+
                $" ({K(s.BeforeIdentities)} → {K(s.AfterIdentities)})   ·   Záznamy bez klíče {N(s.Unusable)}\n"+
                $"Přidané {K(s.Added)}   ·   Odebrané {K(s.Removed)}   ·   Zachované {K(s.Retained)}   ·   Nejednoznačné {K(s.Ambiguous)}   ·   Neověřitelné {K(s.Unverified)}"+
                $"\n{Compatibility(s.Compatibility)}"+(s.SameSource?" · Stejný obsah zdroje":"")+
                (s.Net is long net?$" · Čistá změna {net:+0;-0;0}"+(s.Percent is decimal pct?$" ({pct:+0.##;-0.##;0} %)":""):"");
            if(valueMode)
                summary.Text=$"Přečtené záznamy {N(s.BeforeRecords)} → {N(s.AfterRecords)}   ·   Identit {K(s.Identities)}   ·   {Compatibility(s.Compatibility)}"+
                    (s.SameSource?"   ·   Stejný obsah zdroje":"");
            else chart.ShowSummary(s);
            if(s.LowerBound) summary.Text+="\nNeúplná evidence sortimentu: počty se vztahují pouze k dostupným vyhodnoceným identitám.";
            await Apply(token);
        }
        catch {await ReleaseRun();throw;}
    }

    private Task Apply(CancellationToken token)
    {
        int mode=valueFilter==null?0:Value<int>(valueFilter);
        filter=new(valueMode?null:(state.SelectedItem as Option<HistoryComparisonState?>)?.Value,identity.Text,mode==1,mode==2);
        resultNext=null;
        return Page(false,token);
    }

    /// <summary>Načte první stránku výsledků, nebo při posunu připojí další.</summary>
    private async Task Page(bool append,CancellationToken token)
    {
        if(session is not {} run || append && resultNext==null) return;
        var cursor=append?resultNext:null;var query=filter;
        if(append) status.Text="Načítám další identity…";
        var data=await Task.Run(()=>run.ReadPage(query,cursor,cancellation:token),token);
        token.ThrowIfCancellationRequested();
        if(append) results.AppendRows(data.Rows.ToArray());
        else
        {
            results.SetRows(data.Rows.ToArray());members.SetRows([]);changes?.SetRows([]);
            memberKey=null;nextMember=null;memberInfo.Text="Vyberte identitu a otevřete její záznamy.";
        }
        resultNext=data.Next;
        status.Text=$"Načtené identity: {N(results.LoadedCount)}"+(resultNext!=null?" · další se načtou při posunu":"")+
            (run.Summary.LowerBound?" · Neúplná evidence sortimentu":"")+
            (run.Summary.InputLimit is string input?" · Omezený vstup ("+Limit(input)+")":"")+
            (run.Summary.ResultLimit is string result?" · Omezený výsledek ("+Limit(result)+")":"");
    }

    private async Task SelectRow(CancellationToken token)
    {
        if(Current(results) is not {} row) return;
        memberLabel=row.Identity;
        await ReadMembers(row.Cursor,0,token);
        if(changes!=null && session is {} run)
        {
            var data=await Task.Run(()=>run.ReadChanges(row.Cursor,token),token);
            token.ThrowIfCancellationRequested();
            changes.SetRows(data.ToArray());
        }
    }

    private async Task ReadMembers(string? key,long cursor,CancellationToken token)
    {
        if(session is not {} run) return;
        var data=await Task.Run(()=>run.ReadMembers(key,cursor,cancellation:token),token);
        token.ThrowIfCancellationRequested();
        // Kurzor 0 je první stránka; další stránky se při posunu připojí.
        if(cursor>0 && key==memberKey) members.AppendRows(data.Rows.ToArray());
        else members.SetRows(data.Rows.ToArray());
        memberKey=key;nextMember=long.TryParse(data.Next,CultureInfo.InvariantCulture,out long following)?following:null;
        memberInfo.Text=key==null?"Záznamy bez použitelné identity":
            "Výchozí a cílová generace · "+memberLabel;
    }

    private Task OpenRecord(CancellationToken token)=>session is {} run && Current(members) is {} item && selection is {} selected
        ?OpenHistoricalRecord(run.RecordNavigation,item.Record,item.Path,item.Occurrence,selected.Schema,selected.Library,token):Task.CompletedTask;

    private async Task OpenHistoricalRecord(Func<CancellationToken,IndexSearch> navigation,SearchRecord item,string path,long occurrence,
        SemanticSchema schema,FeedLibrary library,CancellationToken token)
        =>await OpenHistoricalRecord(this,operations,lifetime,openViewer,Owned,dark,navigation,item,path,occurrence,schema,library,token);

    internal static async Task OpenHistoricalRecord(Control owner,ExplorerOperations operations,CancellationToken lifetime,
        Action<GenerationIdentity,string,long> openViewer,Func<Form,DialogResult> show,bool dark,
        Func<CancellationToken,IndexSearch> navigation,SearchRecord item,string path,long occurrence,
        SemanticSchema schema,FeedLibrary library,CancellationToken token)
    {
        var search=await Task.Run(()=>navigation(token),token);
        token.ThrowIfCancellationRequested();
        using var window=ExplorerUi.Dialog(owner,"Detail historického záznamu",new(1040,720));
        window.Name="HistoryRecordWindow";
        using var pane=new SearchRecordPane(operations,lifetime,(id,at,n)=>{window.Close();openViewer(id,at,n);},expanded:true);
        var actions=ExplorerUi.Actions();
        window.CancelButton=Add(actions,"Zavřít","HistoryRecordClose",82,window.Close);
        window.Controls.Add(ExplorerUi.Rows((pane,true),(actions,false)));
        ExplorerUi.Theme(window,dark);pane.UseTheme(dark);
        var id=item.Identity;
        pane.ShowRecord(search,new(id,item.Ordinal,0,path,occurrence,"",null,null),library.Feeds.FirstOrDefault(f=>f.Id==id.FeedId)?.Name??"",schema,library);
        try {show(window);}
        finally {await pane.StopAsync();}
    }

    private async Task ReleaseRun()
    {
        var old=session;session=null;results.SetRows([]);members.SetRows([]);coverage.SetRows([]);changes?.SetRows([]);
        summary.Text=memberInfo.Text="";resultNext=memberKey=null;nextMember=null;
        chart.ShowSummary(null);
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
        status.ForeColor=colors.Muted;chart.UseTheme(colors,dark);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            leaseCheck.Dispose();
            if (valueMode)
            {
                chart.Dispose();
                if (state.Parent is null && !state.IsDisposed) state.Dispose();
            }
        }
        base.Dispose(disposing);
    }

    internal static T? Current<T>(ExplorerGrid<T> grid) where T:class=>grid.CurrentCell is {} cell &&
        grid.TryItemAt(cell.RowIndex,out var item)?item:null;
    internal static Guid ResultId(string key)=>new(SHA256.HashData(Encoding.UTF8.GetBytes(key)).AsSpan(0,16));
    private static Guid MemberId(long n)=>new((int)(n>>32),(short)(n>>16),(short)n,new byte[8]);
    internal static string Short(Guid id)=>id.ToString()[..8];
    private static string N(long n)=>n.ToString("N0");
    internal static string State(HistoryComparisonState state)=>state switch
    {
        HistoryComparisonState.Added=>"Přidaná",HistoryComparisonState.Removed=>"Odebraná",HistoryComparisonState.Retained=>"Zachovaná",
        HistoryComparisonState.Ambiguous=>"Nejednoznačná",_=>"Neověřitelná"
    };
    private static string Compatibility(HistoryIdentityCompatibility state)=>state switch
    {
        HistoryIdentityCompatibility.Compatible=>"Kompatibilní identita",HistoryIdentityCompatibility.Conditional=>"Podmíněně srovnatelná identita",
        HistoryIdentityCompatibility.Incompatible=>"Nesrovnatelný význam identity",_=>"Neznámé pokrytí identity"
    };
    private static string FieldCoverage(QualityFieldCoverage state)=>state switch
    {QualityFieldCoverage.Indexed=>"Indexováno",QualityFieldCoverage.Unmapped=>"Nenamapováno",QualityFieldCoverage.Unindexed=>"Neindexováno",_=>"Jiný význam"};
    internal static string Error(Exception error)=>error.Message switch
    {
        "HistoryGenerationUnavailable"=>"Vybraná generace už není dostupná. Vyberte generace znovu.",
        "HistoryIdentity"=>"Vyberte jeden až čtyři různé textové klíče a dvě různé generace.",
        "HistoryValues"=>"Zkontrolujte sledovaná pole, tolerance a cenový základ.",
        "HistoryTimeline"=>"Zkontrolujte rozsah, identitu produktu a časové období.",
        "SearchExpiredRepeatSearch"=>SearchPresentation.Expired,
        "ComparisonTime"=>"Vypršel čas na načtení výsledků.",
        _=>FeedText.Error(error)
    };
    private static string Limit(string value)=>value switch {"Records"=>"počet záznamů","Storage"=>"úložiště",_=>"čas"};

    internal static void EnableClipboard(DataGridView grid,int[] numbers,Label status,Func<int,int,SearchClipboardCell>? cell=null,string? name=null)
    {
        grid.SelectionMode=DataGridViewSelectionMode.CellSelect;
        grid.ClipboardCopyMode=DataGridViewClipboardCopyMode.Disable;
        GridMenu.Copy(grid,name??grid.Name+"Copy",()=>Copy(grid,numbers,status,cell));
        grid.CellToolTipTextNeeded+=(_,e)=>{if(e.RowIndex>=0 && e.ColumnIndex>=0) e.ToolTipText=grid[e.ColumnIndex,e.RowIndex].Value?.ToString();};
    }

    internal static void Copy(DataGridView grid,int[] numbers,Label status,Func<int,int,SearchClipboardCell>? cell=null)
    {
        try
        {
            var selected=grid.SelectedCells.Cast<DataGridViewCell>().Select(c=>(c.RowIndex,c.ColumnIndex)).ToArray();
            if(selected.Length==0 && grid.CurrentCell is {} current) selected=[(current.RowIndex,current.ColumnIndex)];
            status.Text=SearchClipboard.Encode(SearchClipboard.Rectangle(grid,selected,cell??Cell)).Publish(SearchClipboard.Write);
        }
        catch(InvalidDataException error) {status.Text=error.Message;}
        catch(System.Runtime.InteropServices.ExternalException) {status.Text=SearchClipboard.Unavailable;}

        SearchClipboardCell Cell(int row,int column)
        {
            string text=grid[column,row].Value?.ToString()??"";
            if(numbers.Contains(column) && long.TryParse(text,NumberStyles.AllowThousands,CultureInfo.CurrentCulture,out long n))
                return new(n.ToString(CultureInfo.InvariantCulture),Number:true);
            return new(text);
        }
    }

    private sealed class AssortmentBars : Control
    {
        private HistorySummary? value;
        private Color track=Color.Gray;
        private Color[] colors=[Color.SeaGreen,Color.Firebrick,Color.DarkGoldenrod];
        internal AssortmentBars()
        {
            Name="HistoryAssortmentChart";Height=34;Dock=DockStyle.Top;Visible=false;DoubleBuffered=true;
            AccessibleName="Poměr přidaných, odebraných a zachovaných identit";
        }
        internal void ShowSummary(HistorySummary? summary)
        {
            value=summary;Visible=summary?.Net!=null && summary.Identities>0;Invalidate();
        }
        internal void UseTheme(ControlTokens tokens,bool dark)
        {
            BackColor=tokens.Panel;track=tokens.Muted;
            colors=dark?[Color.LightGreen,Color.LightSalmon,Color.Goldenrod]:[Color.SeaGreen,Color.Firebrick,Color.DarkGoldenrod];
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(value is not {} s || s.Identities==0) return;
            int width=Math.Min(Width,LogicalToDeviceUnits(540)),y=LogicalToDeviceUnits(5),x=0;
            int bar=LogicalToDeviceUnits(6),tag=LogicalToDeviceUnits(8);
            using var background=new SolidBrush(track);
            e.Graphics.FillRectangle(background,0,y,width,bar);
            long[] counts=[s.Added,s.Removed,s.Retained];
            string[] labels=["Přidané","Odebrané","Zachované"];
            for(int i=0;i<counts.Length;i++)
            {
                int length=(int)(width*counts[i]/s.Identities);
                using var brush=new SolidBrush(colors[i]);
                e.Graphics.FillRectangle(brush,x,y,length,bar);x+=length;
                int key=i*LogicalToDeviceUnits(108), top=y+bar+LogicalToDeviceUnits(7);
                e.Graphics.FillRectangle(brush,key,top+LogicalToDeviceUnits(3),tag,tag);
                TextRenderer.DrawText(e.Graphics,labels[i],Font,new Point(key+tag+LogicalToDeviceUnits(5),top),ForeColor,TextFormatFlags.NoPadding);
            }
        }
    }
}
