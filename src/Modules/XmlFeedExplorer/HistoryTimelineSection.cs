using System.Globalization;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;
using static RadimHub.Modules.XmlFeedExplorer.HistoryValuePresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed class HistoryTimelineSection : ExplorerSectionView
{
    private readonly ExplorerOperations operations;
    private readonly CancellationToken lifetime;
    private readonly Action<GenerationIdentity,string,long> openViewer;
    private readonly Label scope=ExplorerUi.Label("Zvolte produkt, feedy, období a sledovaná pole.");
    private readonly Label status=ExplorerUi.Label(""),note=ExplorerUi.Label(""),rangeNote=ExplorerUi.Label("");
    private readonly ExplorerGrid<ObservationRow> data;
    private readonly ExplorerGrid<HistoryPoint> observations;
    private readonly ExplorerGrid<HistoryTimelineEvidence> attempts;
    private readonly ExplorerGrid<HistorySeries> occurrences;
    private readonly ExplorerGrid<HistoryNumericRange> ranges;
    private readonly HistoryChart chart=new();
    private readonly FluentComboBox field,basis;
    private readonly FluentButton configure,run,cancel,release,proof;
    private readonly FluentTextBox ean=ExplorerUi.TextBox("HistoryTimelineEan",maxLength:512);
    private readonly System.Windows.Forms.Timer leaseCheck=new(){Interval=1000};
    private HistoryTimelinePreferences? preferences;
    private HistoryTimelineRequest? request;
    private FeedLibrary library=new([],[]);
    private SemanticSchema schema=new(1,[],[]);
    private Dictionary<Guid,string> names=[];
    private HistoryTimeline? timeline;
    private Form? dialog;
    private CancellationTokenSource? operation;
    private Task work=Task.CompletedTask;
    private HistoryProductSeed? pendingSeed;
    private bool dark,stopping,updating;
    private sealed record ObservationRow(HistoryPoint Point,HistoryTimelineValue? Value);

    internal event EventHandler? PreferencesChanged;
    internal HistoryTimelinePreferences? Preferences=>preferences;
    internal void Restore(HistoryTimelinePreferences? value)
    {
        if(value is {Feeds.Length:>=1 and <=4,Identity.Fields.Length:>=1 and <=4,Values.Fields.Length:>=1 and <=12})
            preferences??=value;
        operations.HistoryPrice??=preferences?.Values.Price;
    }

    internal HistoryTimelineSection(ExplorerOperations operations,CancellationToken lifetime,Action<GenerationIdentity,string,long> openViewer)
        :base("Časová historie produktu","",fill:true)
    {
        this.operations=operations;this.lifetime=lifetime;this.openViewer=openViewer;
        HideTitle();HideDescription();Padding=new(6,9,6,4);
        scope.Name="HistoryTimelineScopeSummary";status.Name="HistoryTimelineStatus";note.Name="HistoryTimelineOccurrences";
        rangeNote.Name="HistoryTimelineRangeNote";
        var actions=ExplorerUi.Actions();
        // Běžný případ je jeden EAN: pole přímo na ploše, Enter načte historii ze všech feedů, kde EAN je.
        ean.Dock=DockStyle.None;ean.Width=170;ean.PlaceholderText="EAN produktu";ean.AccessibleName="EAN produktu";
        ean.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Begin(LoadHistory);}};
        ean.TextChanged+=(_,_)=>RefreshAvailability();
        actions.Controls.Add(ean);
        run=HistorySection.Add(actions,"Načíst historii","HistoryTimelineRun",128,()=>Begin(LoadHistory),true);
        configure=HistorySection.Add(actions,"Produkt, období a pole…","HistoryTimelineScope",181,()=>Begin(t=>Configure(null,t)));
        cancel=HistorySection.Add(actions,"Zrušit","HistoryTimelineCancel",73,()=>
        {
            status.Text="Ruším načítání…";operation?.Cancel();
        });
        release=HistorySection.Add(actions,"Ukončit relaci","HistoryTimelineRelease",116,()=>Begin(_=>ReleaseRun()));
        HistorySection.Add(actions,"Exportovat…","HistoryTimelineExport",110,()=>Begin(ct=>timeline==null?Task.CompletedTask:
            ExportCenter.Show(this,operations,ct,dark,new Dictionary<string,ExportSource>{["Dostupná časová historie"]=ExportSources.Timeline(timeline)})));
        field=ExplorerUi.Choice("HistoryTimelineChartField","Číselné pole");field.Dock=DockStyle.None;field.Width=205;
        basis=ExplorerUi.Choice("HistoryTimelineChartBasis","Jednotka nebo cenový základ");basis.Dock=DockStyle.None;basis.Width=222;
        field.SelectedIndexChanged+=(_,_)=>{if(!updating) PopulateBases();};
        basis.SelectedIndexChanged+=(_,_)=>{if(!updating) DrawChart();};
        var chartActions=ExplorerUi.Actions();chartActions.Controls.AddRange([field,basis]);

        data=new("HistoryTimelineValues","Hodnoty produktu v jednotlivých akvizicích",
            x=>HistorySection.ResultId(x.Point.Acquisition+":"+x.Value?.Field),
            [new("Akvizice",143,x=>Time(x.Point.Acquired),x=>x.Point.Acquired),new("Feed",151,x=>NameOf(x.Point.Feed)),
             new("Pole",154,x=>x.Value?.Name??"—"),new("Hodnota",165,x=>Display(x.Value)),
             new("Jednotka / základ",147,x=>x.Value?.Basis??"—"),new("Stav",183,x=>ObservationState(x)),
             new("Generace",105,x=>x.Point.Generation is {} g?HistorySection.Short(g.Id):"—")]);
        observations=new("HistoryTimelineEvidence","Akvizice, generace a mezery",x=>x.Acquisition,
            [new("Akvizice",143,x=>Time(x.Acquired),x=>x.Acquired),new("Feed",171,x=>NameOf(x.Feed)),
             new("Přítomnost",166,x=>Presence(x.Presence)+(x.Conditional?" · podmíněně":"")),
             new("Generace",115,x=>x.Generation is {} g?HistorySection.Short(g.Id):"—"),
             new("Indexace",140,x=>Time(x.Generation?.Index.Created)),new("Aktivace",140,x=>Time(x.Generation?.Index.Activated)),
             new("Alternativy téže akvizice",140,x=>x.Alternatives.ToString("N0"),x=>x.Alternatives)]);
        attempts=new("HistoryTimelineAttempts","Pokusy bez nového aktivovaného indexu",
            x=>HistorySection.ResultId(x.Feed+":"+x.Time.UtcTicks+":"+x.Operation),
            [new("Čas",140,x=>Time(x.Time)),new("Feed",189,x=>NameOf(x.Feed)),
             new("Operace",198,x=>FeedText.Operation(x.Operation)),new("Výsledek",187,x=>FeedText.State(x.Result))]);
        occurrences=new("HistoryTimelineFirstLast","Doložená přítomnost produktu",x=>x.Feed,
            [new("Feed",163,x=>NameOf(x.Feed)),new("První známý",145,x=>Time(x.FirstKnown)),new("Poslední známý",145,x=>Time(x.LastKnown)),
             new("První doložená absence",177,x=>Time(x.FirstAbsenceAfterPresence)),
             new("Doložené návraty",225,x=>x.Returns.Count==0?"—":string.Join(" · ",x.Returns.Select(t=>Time(t)))),
             new("Rozsah",178,x=>x.EarlierEvidenceOmitted?"Starší údaje omezeny":"Dostupná evidence")]);
        ranges=new("HistoryTimelineRanges","Rozpětí v dostupných srovnatelných úsecích",
            x=>HistorySection.ResultId(x.Feed+":"+x.Field+":"+x.Segment),
            [new("Feed",173,x=>NameOf(x.Feed)),new("Pole",162,x=>Field(x.Field)),new("Jednotka / základ",148,x=>x.Basis??"—"),
             new("Minimum",100,x=>Significant(x.Minimum),x=>x.Minimum),new("Maximum",100,x=>Significant(x.Maximum),x=>x.Maximum),
             new("Poslední",100,x=>Significant(x.Latest),x=>x.Latest),new("Akvizice",145,x=>Time(x.Acquired)),
             new("Jistota",102,x=>x.Conditional?"Podmíněná":"Doložená")]);
        ExplorerUi.ColumnKeys(data,"time","feed","field","value","basis","state","generation");
        ExplorerUi.ColumnKeys(observations,"time","feed","presence","generation","index","activated","alternatives");
        ExplorerUi.ColumnKeys(attempts,"time","feed","operation","outcome");
        ExplorerUi.ColumnKeys(occurrences,"feed","first","last","absence","returns","scope");
        ExplorerUi.ColumnKeys(ranges,"feed","field","basis","min","max","latest","time","certainty");

        var detailActions=ExplorerUi.Actions();
        proof=HistorySection.Add(detailActions,"Důkazy pozorování…","HistoryTimelineDetail",157,()=>Begin(OpenRow));
        HistorySection.Add(detailActions,"Kopírovat výběr","HistoryTimelineCopy",137,()=>HistorySection.Copy(data,[],status,DataCell));
        HistorySection.EnableClipboard(data,[],status,DataCell);
        HistorySection.EnableClipboard(ranges,[],status,RangeCell);
        HistorySection.EnableClipboard(observations,[6],status);
        HistorySection.EnableClipboard(attempts,[],status);
        HistorySection.EnableClipboard(occurrences,[],status);
        data.SelectionUpdated+=(_,_)=>RefreshAvailability();
        data.CurrentCellChanged+=(_,_)=>RefreshAvailability();
        data.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0) Begin(OpenRow);};
        var pages=MappingTabs("HistoryTimelineTabs","Časová historie a evidence");
        var split=new ExplorerSplit("HistoryTimelineSplit",Orientation.Horizontal,174,160,49);
        split.Panel1.Controls.Add(ExplorerUi.Rows((chartActions,false),(chart,true)));
        split.Panel2.Controls.Add(ExplorerUi.Rows((data,true),(detailActions,false)));
        pages.TabPages.Add(ExplorerUi.Tab("Časová řada",split));
        pages.TabPages.Add(ExplorerUi.Tab("Akvizice a mezery",ExplorerUi.Rows((note,false),(observations,true))));
        pages.TabPages.Add(ExplorerUi.Tab("Pokusy o aktualizaci",attempts));
        pages.TabPages.Add(ExplorerUi.Tab("Výskyt produktu",occurrences));
        pages.TabPages.Add(ExplorerUi.Tab("Číselná rozpětí",ExplorerUi.Rows((rangeNote,false),(ranges,true))));
        Append(actions);Append(scope);Append(pages,true);Append(status);
        Content.SizeChanged+=(_,_)=>scope.MaximumSize=status.MaximumSize=note.MaximumSize=rangeNote.MaximumSize=new(Math.Max(130,Content.Width-16),0);
        leaseCheck.Tick+=(_,_)=>{if(timeline?.LeaseExpired==true){status.Text=SearchPresentation.Expired;RefreshAvailability();}};
        leaseCheck.Start();RefreshAvailability();
    }

    internal void FromProduct(HistoryProductSeed seed)
    {
        if(stopping || operations.Scheduler==null) return;
        if(operation==null) Begin(t=>Configure(seed,t));
        else {pendingSeed=seed;dialog?.Close();operation?.Cancel();}
    }

    internal void RefreshAvailability()
    {
        bool idle=!stopping && operation==null && operations.Scheduler!=null;
        configure.Enabled=idle;run.Enabled=idle && (request!=null || ean.Text.Trim().Length>0);cancel.Enabled=!stopping && operation!=null && dialog==null;
        release.Enabled=idle && timeline!=null;
        proof.Enabled=idle && timeline is {LeaseExpired:false} && HistorySection.Current(data)?.Value!=null;
    }

    private void Begin(Func<CancellationToken,Task> action)
    {
        if(stopping || operations.Scheduler==null || operation!=null) return;
        var source=CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        operation=source;RefreshAvailability();
        work=Perform();

        async Task Perform()
        {
            try {await action(source.Token);}
            catch(Exception) when(source.IsCancellationRequested) {if(!stopping) status.Text="Operace byla zrušena.";}
            catch(Exception error) {if(!stopping) status.Text=HistorySection.Error(error);}
            finally
            {
                operation=null;source.Dispose();
                if(!stopping)
                {
                    RefreshAvailability();
                    if(pendingSeed is {} pending) {pendingSeed=null;BeginInvoke(()=>FromProduct(pending));}
                }
            }
        }
    }

    private async Task Configure(HistoryProductSeed? seed,CancellationToken token)
    {
        var (feeds,fields)=await operations.Read(c=>(c.ReadLibrary(token),c.ReadSemanticSchema()));
        token.ThrowIfCancellationRequested();
        if(feeds.Feeds.Length==0) {status.Text="Knihovna neobsahuje žádný feed.";return;}
        var selected=HistoryTimelineDialog.Select(this,feeds,fields,preferences,request,seed,dark,Owned);
        if(selected==null) return;
        token.ThrowIfCancellationRequested();
        await ReleaseRun();
        request=selected;library=feeds;schema=fields;names=library.Feeds.ToDictionary(x=>x.Id,x=>x.Name);
        ean.Text=Product(selected) ?? "";
        preferences=new(selected.Feeds,selected.Identity,selected.Values);
        operations.HistoryPrice=selected.Values.Price;
        PreferencesChanged?.Invoke(this,EventArgs.Empty);
        scope.Text=string.Join(" + ",selected.Product)+"   ·   "+string.Join(" · ",selected.Feeds.Select(NameOf))+
            $"   ·   {selected.Values.Fields.Length} sledovaných polí"+
            (selected.From!=null || selected.Through!=null?$"   ·   {selected.From?.LocalDateTime.ToString("d")??"…"} – {selected.Through?.LocalDateTime.ToString("d")??"…"}":"");
        status.Text="Výběr připraven.";
    }

    /// <summary>EAN zadaný v poli má přednost před rozsahem z dialogu, pokud se od něj liší.</summary>
    private async Task LoadHistory(CancellationToken token)
    {
        string typed=ean.Text.Trim();
        if(typed.Length>0 && typed!=Product(request) && !await Locate(typed,token)) return;
        await Run(token);
    }

    /// <summary>Jednosložkový klíč EAN/GTIN aktuálního rozsahu, jinak null.</summary>
    private string? Product(HistoryTimelineRequest? value)=>value is {Product:[var product],Identity.Fields:[var key]} &&
        schema.Fields.Any(f=>f.Id==key && f.Key=="gtin")?product:null;

    private async Task<bool> Locate(string typed,CancellationToken token)
    {
        status.Text="Hledám feedy s tímto EAN…";
        var tracked=preferences?.Values;var price=operations.HistoryPrice;
        var (feeds,fields,found)=await operations.Read(c=>
        {
            var lib=c.ReadLibrary(token);var sch=c.ReadSemanticSchema();
            var values=tracked!=null && tracked.Fields.All(id=>sch.Fields.Any(f=>f.Id==id))?tracked:null;
            var key=ProductHistory.KeyField(sch);
            return (lib,sch,key==null?null:ProductHistory.Locate(c,sch,key.Id,typed,null,values,price,token));
        });
        token.ThrowIfCancellationRequested();
        if(found?.Request is not {} located)
        {
            status.Text=found==null?"Sémantické schéma nemá textové pole EAN / GTIN.":
                found.FeedsFound==0?"EAN nebyl nalezen v žádném aktivním indexu.":"Vyberte sledovaná pole v rozsahu historie.";
            return false;
        }
        await ReleaseRun();
        request=located;library=feeds;schema=fields;names=library.Feeds.ToDictionary(x=>x.Id,x=>x.Name);
        scope.Text=ProductHistory.Describe(located,found.FeedsFound,NameOf)+$"   ·   {located.Values.Fields.Length} sledovaných polí";
        return true;
    }

    private async Task Run(CancellationToken token)
    {
        if(request is not {} selected) return;
        await ReleaseRun();
        var progress=new Progress<ComparisonStage>(stage=>
        {
            if(stopping || token.IsCancellationRequested) return;
            status.Text=stage switch
            {
                ComparisonStage.Scope=>"Vyhledávám a připínám dostupné generace…",
                ComparisonStage.Identities=>"Vyhledávám produkt v historických indexech…",
                ComparisonStage.Results=>"Připravuji časové řady…",_=>status.Text
            };
        });
        timeline=await operations.Run("historie produktu",(scheduler,ct)=>
            Task.Run(()=>scheduler.Catalog.OpenHistoryTimeline(selected,progress,ct),ct),token,HistorySection.Error);
        try
        {
            token.ThrowIfCancellationRequested();
            var points=timeline.Points.OrderBy(x=>x.Acquired).ThenBy(x=>x.Sequence).ToArray();
            var rows=points.SelectMany(p=>p.Values.Count==0?[new ObservationRow(p,null)]:p.Values.Select(v=>new ObservationRow(p,v))).ToArray();
            data.SetRows(rows);observations.SetRows(points);attempts.SetRows(timeline.Attempts.ToArray());
            occurrences.SetRows(timeline.Series.ToArray());ranges.SetRows(timeline.Ranges.ToArray());
            note.Text="Čas akvizice označuje pozorování. Retence ovlivňuje rozsah budoucí historie.";
            rangeNote.Text="Minimum, maximum a poslední hodnota v dostupných srovnatelných úsecích jednotlivých feedů.";
            PopulateFields(points);
            status.Text=$"Pozorování {points.Length:N0} · Feedy {selected.Feeds.Length:N0}" +
                (points.Length==0?" · Ve vybraném období není doložená akvizice.":"")+
                (timeline.Partial?" · Omezené pokrytí. Zkuste kratší období nebo ověřte index identity.":"");
        }
        catch {await ReleaseRun();throw;}
    }

    private void PopulateFields(IEnumerable<HistoryPoint> points)
    {
        var values=points.SelectMany(p=>p.Values).Where(x=>x.Number!=null).Select(x=>x.Field).Distinct().ToArray();
        updating=true;
        field.Items.Clear();field.Items.AddRange(values.Select(id=>new Option<Guid>(id,Field(id))).Cast<object>().ToArray());
        field.SelectedIndex=values.Length==0?-1:0;field.Enabled=values.Length>0;
        updating=false;PopulateBases();
    }

    private void PopulateBases()
    {
        var id=(field.SelectedItem as Option<Guid>)?.Value;
        var choices=timeline?.Points.SelectMany(p=>p.Values).Where(v=>v.Field==id && v.Number!=null).Select(v=>v.Basis).Distinct().ToArray()??[];
        updating=true;
        basis.Items.Clear();basis.Items.AddRange(choices.Select(x=>new Option<string?>(x,string.IsNullOrWhiteSpace(x)?"Bez jednotky":x)).Cast<object>().ToArray());
        basis.SelectedIndex=choices.Length==0?-1:0;basis.Enabled=choices.Length>0;
        updating=false;DrawChart();
    }

    private void DrawChart()
    {
        Guid id=(field.SelectedItem as Option<Guid>)?.Value??Guid.Empty;
        chart.SetSeries(timeline?.Points.ToArray()??[],id,(basis.SelectedItem as Option<string?>)?.Value,names,id==Guid.Empty?"":Field(id));
    }

    private DialogResult Owned(Form form)
    {
        dialog=form;RefreshAvailability();
        try {return form.ShowDialog(this);}
        finally {dialog=null;}
    }

    private async Task OpenRow(CancellationToken token)
    {
        if(timeline is not {} active || HistorySection.Current(data)?.Value is not {} value) return;
        using var window=ExplorerUi.Dialog(this,"Důkazy historického pozorování",new(855,512));
        window.Name="HistoryTimelineProofWindow";
        var side=value.Value;
        var head=ExplorerUi.Label($"{value.Name}   ·   {NameOf(side.Generation.Index.Identity.FeedId)}"+
            (side.Cell.Conditional || side.Cell.ComparisonConditional?"   ·   Podmíněné pozorování":""));
        var buttons=ExplorerUi.Actions();
        bool open=false;
        HistorySection.Add(buttons,"Otevřít historický záznam","HistoryTimelineOpenRecord",193,()=>{open=true;window.Close();}).Enabled=side.Record!=null;
        window.CancelButton=HistorySection.Add(buttons,"Zavřít","HistoryTimelineProofClose",84,window.Close);
        window.Controls.Add(ExplorerUi.Rows((head,false),(HistorySection.EvidenceBox("HistoryTimelineProof",side),true),(buttons,false)));
        ExplorerUi.Theme(window,dark);Owned(window);
        if(open && side is {Record:{} record,Path:{} path,Occurrence:long occurrence})
            await HistorySection.OpenHistoricalRecord(this,operations,lifetime,openViewer,Owned,dark,
                active.RecordNavigation,record,path,occurrence,schema,library,token);
    }

    private string Display(HistoryTimelineValue? row)
    {
        if(row==null) return "—";
        return request?.Values.Raw==true?Evidence(row.Value.Original,row.Value.OriginalCoverage):SideValues(row.Value);
    }

    private static string ObservationState(ObservationRow row)=>ObservationState(row.Point,row.Value);

    internal static string ObservationState(HistoryPoint point,HistoryTimelineValue? observed)
    {
        if(observed is not {} value) return Presence(point.Presence);
        var cell=value.Value.Cell;
        return (cell.State==ComparisonValueState.Equal?"Pozorováno":cell.State==ComparisonValueState.Missing?"Chybí":
            cell.State==ComparisonValueState.Empty?"Prázdná":cell.State==ComparisonValueState.Unindexed?"Neindexováno":
            cell.Diagnostic==null?"Neúplná":HistoryValuePresentation.Diagnostic(cell.Diagnostic))+
            (cell.Conditional || point.Conditional?" · podmíněně":"");
    }

    private static string Presence(HistoryPresence value)=>value switch
    {
        HistoryPresence.Present=>"Nalezen",HistoryPresence.Absent=>"Doložená nepřítomnost",HistoryPresence.Ambiguous=>"Nejednoznačný",
        HistoryPresence.Partial=>"Neověřitelný",HistoryPresence.NoIndex=>"Bez dostupného indexu",
        HistoryPresence.Deleted=>"Index odstraněn",_=>"Nesrovnatelný klíč"
    };

    private SearchClipboardCell DataCell(int row,int column)
    {
        string text=data[column,row].Value?.ToString()??"";
        if(!data.TryItemAt(row,out var entry) || entry.Value is not {} value) return new(text);
        var side=value.Value;
        bool conditional=entry.Point.Conditional || side.Cell.Conditional;
        var coverage=request?.Values.Raw==true?side.OriginalCoverage:side.InterpretedCoverage;
        return HistoryValuePresentation.Clipboard(text,column==3?value.Number:null,conditional,column==3 && coverage!=QualityValueCoverage.Complete);
    }

    private SearchClipboardCell RangeCell(int row,int column)
    {
        string text=ranges[column,row].Value?.ToString()??"";
        if(!ranges.TryItemAt(row,out var item)) return new(text);
        return HistoryValuePresentation.Clipboard(text,column switch{3=>item.Minimum,4=>item.Maximum,5=>item.Latest,_=>null},item.Conditional,false);
    }

    private async Task ReleaseRun()
    {
        var old=timeline;timeline=null;
        data.SetRows([]);observations.SetRows([]);attempts.SetRows([]);occurrences.SetRows([]);ranges.SetRows([]);
        PopulateFields([]);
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

    private string Field(Guid id)=>schema.Fields.FirstOrDefault(x=>x.Id==id)?.Name??"—";
    private string NameOf(Guid id)=>names.GetValueOrDefault(id,"—");
    private static string Time(DateTimeOffset? value)=>HistorySelectionDialog.When(value);
}
