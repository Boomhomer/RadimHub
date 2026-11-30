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
    private readonly FluentButton configure,start,cancel,apply,previous,next,open,unresolved,memberNext,record,release;
    private readonly FluentComboBox state;
    private readonly FluentTextBox identity=ExplorerUi.TextBox("HistoryIdentityFilter",maxLength:512);
    private readonly System.Windows.Forms.Timer leaseCheck=new(){Interval=1000};
    private readonly AssortmentBars chart=new();
    private readonly List<string?> cursors=[null];
    private HistoryFilter filter=new();
    private HistorySelection? selection;
    private HistoryPreferences? preferences;
    private HistorySession? session;
    private Form? dialog;
    private CancellationTokenSource? operation;
    private Task work=Task.CompletedTask;
    private int page;
    private long? nextMember;
    private string? memberKey,memberLabel,resultNext;
    private bool dark,stopping;

    internal event EventHandler? PreferencesChanged;
    internal HistoryPreferences? Preferences=>preferences;
    internal void Restore(HistoryPreferences? value)
    {
        if(value is {Identity.Fields.Length:>=1 and <=4}) preferences??=value;
    }

    internal HistorySection(ExplorerOperations operations,CancellationToken lifetime,Action<GenerationIdentity,string,long> viewer)
        :base("Historie sortimentu","",fill:true)
    {
        this.operations=operations;this.lifetime=lifetime;openViewer=viewer;
        HideTitle();HideDescription();Padding=new(6,9,6,4);
        scope.Name="HistoryScopeSummary";summary.Name="HistorySummary";status.Name="HistoryStatus";memberInfo.Name="HistoryMemberInfo";
        results=new("HistoryResults","Historické změny sortimentu",x=>ResultId(x.Cursor),
            [new("Změna",139,x=>State(x.State)),new("Identita",165,x=>x.Identity),new("Název",205,x=>x.Name??"—"),
             new("Zdroj názvu",109,x=>x.NameGeneration?.ToString()[..8]??"—"),new("Před",58,x=>N(x.Before),x=>x.Before),
             new("Po",58,x=>N(x.After),x=>x.After),new("Pokrytí",106,x=>x.Complete?"Úplné":"Omezené"),
             new("Shoda",146,x=>x.Conditional?"Podmíněná":Compatibility(session?.Summary.Compatibility??HistoryIdentityCompatibility.Unknown))]);
        members=new("HistoryMembers","Všechny odpovídající záznamy",x=>MemberId(x.Cursor),
            [new("Strana",100,x=>session?.Sources[0].Generation.Id==x.Record.Identity.GenerationId?"Výchozí":"Cílová"),
             new("Generace",130,x=>x.Record.Identity.GenerationId.ToString()[..8]),
             new("Záznam",78,x=>N(x.Record.Ordinal),x=>x.Record.Ordinal),new("Původní identifikátory",294,x=>string.Join(" · ",x.OriginalIdentifiers)),
             new("Klíč",158,x=>x.Repeated?"Opakovaná stejná hodnota":x.KeyStatus switch
             {
                 HistoryKeyStatus.Usable=>"Jednoznačný",HistoryKeyStatus.Missing=>"Chybí",HistoryKeyStatus.Ambiguous=>"Více hodnot",
                 HistoryKeyStatus.Limited=>"Omezená hodnota",_=>"Nedostupný v indexu"
             })]);
        coverage=new("HistoryCoverage","Pokrytí a původ identit",x=>x.Generation.Id,
            [new("Generace",116,x=>x.Generation.Id.ToString()[..8]),new("Stav",132,x=>HistorySelectionDialog.Kind(x.Generation.Kind)),
             new("Čtení",106,x=>x.Exhausted?"Dokončeno":x.Searchable?"Částečné":"Bez záznamové cesty"),
             new("Záznamy",81,x=>N(x.Scanned),x=>x.Scanned),new("Chybí klíč",86,x=>N(x.Missing),x=>x.Missing),
             new("Více hodnot",95,x=>N(x.Ambiguous),x=>x.Ambiguous),new("Omezené",87,x=>N(x.Limited),x=>x.Limited),
             new("Opakování",86,x=>N(x.Repeated),x=>x.Repeated),new("Pole",445,x=>string.Join(" · ",x.Fields.Select(f=>
                 (selection?.Schema.Fields.FirstOrDefault(s=>s.Id==f.Key)?.Name??f.Key.ToString())+" – "+FieldCoverage(f.Value))))]);

        var actions=ExplorerUi.Actions();
        configure=Add(actions,"Feed, generace a klíč…","HistoryScope",171,()=>Begin(Configure));
        start=Add(actions,"Porovnat sortiment","HistoryRun",151,()=>Begin(Run),true);
        cancel=Add(actions,"Zrušit","HistoryCancel",74,()=>operation?.Cancel());
        release=Add(actions,"Ukončit relaci","HistoryRelease",118,()=>Begin(_=>ReleaseRun()));
        var filters=ExplorerUi.Actions();
        state=Options<HistoryComparisonState?>("HistoryState","Typ změny",[null,..Enum.GetValues<HistoryComparisonState>().Select(s=>(HistoryComparisonState?)s)],
            null,v=>v==null?"Všechny identity":State(v.Value));
        state.Dock=DockStyle.None;state.Width=160;
        identity.Dock=DockStyle.None;identity.Width=205;identity.PlaceholderText="Identita produktu";identity.AccessibleName="Filtrovat podle identity";
        filters.Controls.AddRange([state,identity]);
        apply=Add(filters,"Použít filtr","HistoryFilter",94,()=>Begin(Apply));
        var navigation=ExplorerUi.Actions();
        previous=Add(navigation,"‹ Zpět","HistoryPrevious",71,()=>Begin(t=>Page(page-1,t)));
        next=Add(navigation,"Další ›","HistoryNext",71,()=>Begin(t=>Page(page+1,t)));
        open=Add(navigation,"Doložené záznamy","HistoryOpenMembers",142,()=>Begin(SelectRow));
        unresolved=Add(navigation,"Bez použitelné identity","HistoryUnresolved",169,()=>Begin(t=>ReadMembers(null,0,t)));
        Add(navigation,"Kopírovat výběr","HistoryCopy",132,()=>Copy(results,[4,5],status));
        var memberActions=ExplorerUi.Actions();
        record=Add(memberActions,"Otevřít záznam","HistoryOpenRecord",137,()=>Begin(OpenRecord));
        memberNext=Add(memberActions,"Další záznamy","HistoryNextMember",123,()=>Begin(t=>ReadMembers(memberKey,nextMember??0,t)));
        Add(memberActions,"Kopírovat výběr","HistoryMemberCopy",132,()=>Copy(members,[2],status));
        EnableClipboard(results,[4,5],status);EnableClipboard(members,[2],status);EnableClipboard(coverage,[3,4,5,6,7],status);
        var pages=MappingTabs("HistoryResultTabs","Výsledky a pokrytí historie sortimentu");
        pages.TabPages.Add(ExplorerUi.Tab("Změny sortimentu",ExplorerUi.Rows((filters,false),(results,true),(navigation,false))));
        pages.TabPages.Add(ExplorerUi.Tab("Pokrytí",coverage));
        var split=new ExplorerSplit("HistorySplit",Orientation.Horizontal,169,130,59);
        split.Panel1.Controls.Add(pages);
        split.Panel2.Controls.Add(ExplorerUi.Rows((memberInfo,false),(members,true),(memberActions,false)));
        Append(actions);Append(scope);Append(summary);Append(chart);Append(split,true);Append(status);
        results.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0) Begin(SelectRow);};
        members.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0) Begin(OpenRecord);};
        results.SelectionUpdated+=(_,_)=>RefreshAvailability();
        members.SelectionUpdated+=(_,_)=>RefreshAvailability();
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
        configure.Enabled=idle;start.Enabled=idle && selection!=null;cancel.Enabled=operation!=null && dialog==null;
        release.Enabled=idle && session!=null;
        apply.Enabled=active;previous.Enabled=active && page>0;next.Enabled=active && resultNext!=null;
        open.Enabled=active && Current(results)!=null;unresolved.Enabled=active && session?.Summary.Unusable>0;
        record.Enabled=active && Current(members)!=null;memberNext.Enabled=active && nextMember!=null;
    }

    private void Begin(Func<CancellationToken,Task> action)
    {
        if(stopping || operation!=null || operations.Scheduler==null) return;
        var source=CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        operation=source;RefreshAvailability();
        work=Perform();

        async Task Perform()
        {
            try {source.Token.ThrowIfCancellationRequested();await action(source.Token);}
            catch(Exception) when(source.IsCancellationRequested) {if(!stopping) status.Text="Operace byla zrušena.";}
            catch(Exception error) {if(!stopping) status.Text=Error(error);}
            finally {operation=null;source.Dispose();if(!stopping) RefreshAvailability();}
        }
    }

    private async Task Configure(CancellationToken token)
    {
        var (library,schema)=await operations.Read(c=>(c.ReadLibrary(token),c.ReadSemanticSchema()));
        token.ThrowIfCancellationRequested();
        if(library.Feeds.Length==0) {status.Text="Knihovna neobsahuje žádný feed.";return;}
        using var window=new HistorySelectionDialog(operations,this,library,schema,preferences,selection?.Request,dark,token);
        if(Owned(window)!=DialogResult.OK || window.Selection is not {} selected) return;
        token.ThrowIfCancellationRequested();await ReleaseRun();
        selection=new(selected,library,schema);
        preferences=new(selected.Feed,selected.Identity,selected.IncludeCandidates);
        PreferencesChanged?.Invoke(this,EventArgs.Empty);
        scope.Text=$"{library.Feeds.First(f=>f.Id==selected.Feed).Name}   ·   {Short(selected.Before)} → {Short(selected.After)}   ·   "+
            string.Join(" + ",selected.Identity.Fields.Select(id=>schema.Fields.First(f=>f.Id==id).Name));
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
                    ComparisonStage.Scope=>"Připínám obě generace…",
                    ComparisonStage.Identities=>"Načítám indexované identifikátory…",
                    ComparisonStage.Values=>"Porovnávám historické identity…",_=>status.Text
                };
        });
        session=await operations.Run("porovnání sortimentu",(scheduler,ct)=>Task.Run(()=>scheduler.Catalog.CompareHistory(chosen.Request,progress,ct),ct),token,Error);
        try
        {
            token.ThrowIfCancellationRequested();
            coverage.SetRows(session.Sources.ToArray());
            var s=session.Summary;
            string K(long value)=>(s.LowerBound?"≥ ":"")+N(value);
            summary.Text=$"Záznamy přečteny {N(s.BeforeRecords)} → {N(s.AfterRecords)}   ·   Identity {K(s.Identities)}"+
                $" ({K(s.BeforeIdentities)} → {K(s.AfterIdentities)})   ·   Záznamy bez klíče {N(s.Unusable)}\n"+
                $"Přidané {K(s.Added)}   ·   Odebrané {K(s.Removed)}   ·   Zachované {K(s.Retained)}   ·   Nejednoznačné {K(s.Ambiguous)}   ·   Neověřitelné {K(s.Unverified)}"+
                $"\n{Compatibility(s.Compatibility)}"+(s.SameSource?" · Stejný obsah zdroje":"")+
                (s.Net is long net?$" · Čistá změna {net:+0;-0;0}"+(s.Percent is decimal pct?$" ({pct:+0.##;-0.##;0} %)":""):"");
            chart.ShowSummary(s);
            await Apply(token);
        }
        catch {await ReleaseRun();throw;}
    }

    private Task Apply(CancellationToken token)
    {
        filter=new((state.SelectedItem as Option<HistoryComparisonState?>)?.Value,identity.Text);
        cursors.Clear();cursors.Add(null);
        return Page(0,token);
    }

    private async Task Page(int number,CancellationToken token)
    {
        if(session is not {} run || number<0 || number>=cursors.Count) return;
        var cursor=cursors[number];var query=filter;
        var data=await Task.Run(()=>run.ReadPage(query,cursor,cancellation:token),token);
        token.ThrowIfCancellationRequested();
        results.SetRows(data.Rows.ToArray());members.SetRows([]);
        memberKey=null;nextMember=null;memberInfo.Text="Vyberte identitu a otevřete její záznamy.";
        page=number;resultNext=data.Next;
        if(resultNext!=null && cursors.Count==number+1) cursors.Add(resultNext);
        status.Text=$"Strana {page+1} · {N(data.Rows.Count)} identit"+
            (run.Summary.InputLimit is string input?" · Omezený vstup ("+Limit(input)+")":"")+
            (run.Summary.ResultLimit is string result?" · Omezený výsledek ("+Limit(result)+")":"");
    }

    private Task SelectRow(CancellationToken token)
    {
        if(Current(results) is not {} row) return Task.CompletedTask;
        memberLabel=row.Identity;
        return ReadMembers(row.Cursor,0,token);
    }

    private async Task ReadMembers(string? key,long cursor,CancellationToken token)
    {
        if(session is not {} run) return;
        var data=await Task.Run(()=>run.ReadMembers(key,cursor,cancellation:token),token);
        token.ThrowIfCancellationRequested();
        members.SetRows(data.Rows.ToArray());
        memberKey=key;nextMember=long.TryParse(data.Next,CultureInfo.InvariantCulture,out long following)?following:null;
        memberInfo.Text=key==null?"Záznamy bez použitelné identity":
            "Výchozí a cílová generace · "+memberLabel;
    }

    private Task OpenRecord(CancellationToken token)=>session is {} run && Current(members) is {} item && selection is {} selected
        ?OpenHistoricalRecord(run.RecordNavigation,item.Record,item.Path,item.Occurrence,selected.Schema,selected.Library,token):Task.CompletedTask;

    private async Task OpenHistoricalRecord(Func<CancellationToken,IndexSearch> navigation,SearchRecord item,string path,long occurrence,
        SemanticSchema schema,FeedLibrary library,CancellationToken token)
    {
        var search=await Task.Run(()=>navigation(token),token);
        token.ThrowIfCancellationRequested();
        using var window=ExplorerUi.Dialog(this,"Detail historického záznamu",new(1040,720));
        window.Name="HistoryRecordWindow";
        using var pane=new SearchRecordPane(operations,lifetime,(id,at,n)=>{window.Close();openViewer(id,at,n);},expanded:true);
        var actions=ExplorerUi.Actions();
        window.CancelButton=Add(actions,"Zavřít","HistoryRecordClose",82,window.Close);
        window.Controls.Add(ExplorerUi.Rows((pane,true),(actions,false)));
        ExplorerUi.Theme(window,dark);pane.UseTheme(dark);
        var id=item.Identity;
        pane.ShowRecord(search,new(id,item.Ordinal,0,path,occurrence,"",null,null),library.Feeds.FirstOrDefault(f=>f.Id==id.FeedId)?.Name??"",schema,library);
        try {Owned(window);}
        finally {await pane.StopAsync();}
    }

    private async Task ReleaseRun()
    {
        var old=session;session=null;results.SetRows([]);members.SetRows([]);coverage.SetRows([]);
        summary.Text=memberInfo.Text="";resultNext=memberKey=null;nextMember=null;page=0;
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
        if(disposing) leaseCheck.Dispose();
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
        "SearchExpiredRepeatSearch"=>SearchPresentation.Expired,
        "ComparisonTime"=>"Vypršel čas na načtení výsledků.",
        _=>FeedText.Error(error)
    };
    private static string Limit(string value)=>value switch {"Records"=>"počet záznamů","Storage"=>"úložiště",_=>"čas"};

    internal static void EnableClipboard(DataGridView grid,int[] numbers,Label status)
    {
        grid.SelectionMode=DataGridViewSelectionMode.CellSelect;
        grid.ClipboardCopyMode=DataGridViewClipboardCopyMode.Disable;
        grid.KeyDown+=(_,e)=>{if(e.Control && e.KeyCode==Keys.C){e.SuppressKeyPress=true;Copy(grid,numbers,status);}};
        grid.ContextMenuStrip=new ContextMenuStrip();
        grid.ContextMenuStrip.Items.Add("Kopírovat výběr",null,(_,_)=>Copy(grid,numbers,status));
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
            Name="HistoryAssortmentChart";Height=22;Dock=DockStyle.Top;Visible=false;DoubleBuffered=true;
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
            int width=Math.Min(Width,540),y=Height/2-3,x=0;
            using var background=new SolidBrush(track);
            e.Graphics.FillRectangle(background,0,y,width,6);
            long[] counts=[s.Added,s.Removed,s.Retained];
            for(int i=0;i<counts.Length;i++)
            {
                int length=(int)(width*counts[i]/s.Identities);
                using var brush=new SolidBrush(colors[i]);
                e.Graphics.FillRectangle(brush,x,y,length,6);x+=length;
            }
        }
    }
}
