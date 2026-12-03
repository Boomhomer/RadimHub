using System.Globalization;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class AnalysisSection : ExplorerSectionView
{
    private readonly ExplorerOperations _operations;
    private readonly CancellationToken _lifetime;
    private readonly Action<GenerationIdentity,string,long> _openViewer;
    private readonly Label _metrics = ExplorerUi.Label("Spusťte porovnání podle EAN / GTIN nebo zvolte vlastní identitu."),
        _status=ExplorerUi.Label(""), _detailTitle=ExplorerUi.Label("Vyberte identitu a otevřete porovnání."), _valueStatus=ExplorerUi.Label("");
    private readonly ExplorerGrid<ComparisonRow> _results;
    private readonly ExplorerGrid<ComparisonSource> _coverage;
    private readonly ExplorerGrid<ComparisonMembership> _presence;
    private readonly ExplorerGrid<ValueRow> _values;
    private readonly ExplorerGrid<ComparisonMember> _records;
    private readonly FluentComboBox _filter;
    private readonly FluentTextBox _find=ExplorerUi.TextBox("AnalysisFindText",maxLength:512);
    private readonly FluentButton _settings,_runButton,_cancelButton,_apply,_clear;
    private readonly System.Windows.Forms.Timer _leaseCheck=new() {Interval=1000};
    private ComparisonRequest? _request;
    private ComparisonSession? _run;
    private string? _resultNext;
    private ComparisonRow? _selected;
    private long? _memberCursor;
    private ComparisonFilter _currentFilter;
    private string _currentFind="";
    private bool _dark,_stopping;
    private Form? _dialog;
    private Task _work=Task.CompletedTask;
    private CancellationTokenSource? _cancel;
    private FeedLibrary _library=new([],[]);
    private SemanticSchema _schema=new(1,[],[]);
    private Dictionary<Guid,string> _names=[];
    private Dictionary<Guid,string> _fieldNames=[];
    private HashSet<Guid> _numeric=[];
    private sealed record ValueRow(Guid Id,ComparisonField Field,ComparisonCell Cell,string Basis);

    internal event EventHandler? PreferencesChanged;
    internal ComparisonRequest? Preferences=>_request;
    internal void Restore(ComparisonRequest? request)
    {
        if(request is {Scope:not null,Identity:{Length:>=1 and <=ComparisonSession.IdentityLimit},Fields:{Length:<=ComparisonSession.FieldLimit}})
            _request??=request;
    }

    public AnalysisSection(ExplorerOperations operations,CancellationToken lifetime,Action<GenerationIdentity,string,long> openViewer)
        :base("Analýza","Porovnání feedů podle zvolené produktové identity",fill:true)
    {
        _operations=operations;
        _lifetime=lifetime;
        _openViewer=openViewer;
        _status.Name="AnalysisStatus";
        _metrics.Name="AnalysisMetrics";
        _results=new("AnalysisResults","Porovnané identity",r=>new Guid(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(r.Cursor)).AsSpan(0,16)),
        [new("Identita",164,r=>r.Identity),new("Název a zdroj",263,r=>r.Name is null?"—":r.Name+" · "+NameOf(r.NameFeed)),
         new("Feedů",62,r=>Num(r.Feeds),r=>r.Feeds),new("Záznamů",75,r=>Num(r.Records),r=>r.Records),
         new("Cenové rozpětí",135,r=>r.Price??"—"),new("Rozdíly",68,r=>Num(r.Differences),r=>r.Differences),
         new("Stav",236,RowStatus),
         new("Reference",164,r=>r.Reference is {} status?PresenceText(status):"—")]);
        _coverage=new("AnalysisCoverage","Pokrytí porovnávaných feedů",r=>r.Feed,
        [new("Feed",194,r=>r.Name),new("Pokrytí",173,CoverageText),new("Záznamů",72,r=>Num(r.Records),r=>r.Records),
         new("Bez klíče",78,r=>Num(r.MissingKeys),r=>r.MissingKeys),new("Nejasný klíč",96,r=>Num(r.AmbiguousKeys),r=>r.AmbiguousKeys),
         new("Pole a stav generace",370,SourceNotes),new("Akvizice / revize",190,r=>r.Origin==null?"—":
             $"{FeedText.Date(r.Origin.Acquired)} · r{r.Origin.Revision?.Number.ToString()??"—"}")]);
        _presence=new("AnalysisPresence","Přítomnost v jednotlivých feedech",r=>r.Source.Feed,
            [new("Feed",218,r=>r.Source.Name),new("Přítomnost",192,r=>PresenceText(r.Presence)),
             new("Záznamů",87,r=>Num(r.Records),r=>r.Records),new("Generace",138,r=>r.Source.Origin?.Identity.GenerationId.ToString()[..8]??"—",Technical:true),
             new("Pokrytí",207,r=>CoverageText(r.Source))]);
        _values=new("AnalysisValues","Srovnání hodnot podle feedu",r=>r.Id,
            [new("Pole",143,r=>r.Field.Name),new("Feed",145,r=>NameOf(r.Cell.Feed)),new("Hodnota",127,r=>IndexedValuePresentation.Display(r.Cell.Values,r.Cell.Omissions)),
             new("Základ",107,r=>Join(r.Cell.Baseline??[])),new("Původní",123,r=>IndexedValuePresentation.Display(r.Cell.Original,
                 IndexedValueEvidence.Select(r.Cell.Omissions,true))),new("Jednotka",75,r=>r.Cell.Unit??"—"),
             new("Stav a původ",220,r=>CellStatus(r.Cell)),new("Absolutní rozdíl",111,r=>r.Cell.AbsoluteDifference??"—"),
             new("Relativní %",98,r=>r.Cell.RelativePercent??"—")]);
        _records=new("AnalysisRecords","Konkrétní záznamy v generacích",r=>MemberId(r.Cursor),
            [new("Feed",209,r=>NameOf(r.Record.Identity.FeedId)),new("Výskyt",76,r=>Num(r.Occurrence),r=>r.Occurrence),
             new("Generace",121,r=>r.Record.Identity.GenerationId.ToString()[..8],Technical:true),
             new("Původní identifikátory",305,r=>string.Join(" + ",r.Identity.Select(p=>Join(p.Original.Length>0?p.Original:p.Indexed))))]);
        foreach(DataGridView grid in new DataGridView[]{_results,_coverage,_presence,_values,_records})
        {
            grid.ClipboardCopyMode=DataGridViewClipboardCopyMode.Disable;
            foreach(DataGridViewColumn column in grid.Columns) column.SortMode=DataGridViewColumnSortMode.NotSortable;
            grid.CellToolTipTextNeeded+=(_,e)=>
            {
                if(e.RowIndex>=0 && e.ColumnIndex>=0) e.ToolTipText=grid[e.ColumnIndex,e.RowIndex].Value?.ToString();
            };
        }
        ExplorerUi.ColumnKeys(_results,"key","name","feeds","records","price","differences","state","reference");
        ExplorerUi.ColumnKeys(_values,"field","feed","value","baseline","original","unit","state","absolute","relative");
        ExplorerUi.ColumnKeys(_coverage,"feed","coverage","records","missing","ambiguous","notes","snapshot");
        ExplorerUi.ColumnKeys(_presence,"feed","presence","records","generation-id","coverage");
        ExplorerUi.ColumnKeys(_records,"feed","occurrence","generation-id","original");
        _results.SelectionMode=_values.SelectionMode=DataGridViewSelectionMode.CellSelect;
        bool Live()=>!_stopping && _cancel==null && _operations.Scheduler!=null && _run is {LeaseExpired:false};
        // Výchozí akce řádku (dvojklik, Enter) je první příkaz; kopírování nese nabídka i Ctrl+C.
        _results.AddCommands(new GridCommand("Porovnat hodnoty","AnalysisOpen",()=>Begin(ReadDetail),()=>Live() && HistorySection.Current(_results)!=null));
        _records.AddCommands(new GridCommand("Otevřít záznam","AnalysisOpenRecord",()=>Begin(OpenRecord),
            ()=>Live() && _selected!=null && _records.SelectedItems.Count>0));
        _results.AddCopy("AnalysisCopy",()=>Copy(_results,ResultCell));
        _values.AddCopy("AnalysisCopyValues",()=>Copy(_values,ValueCell),"Kopírovat hodnoty");
        _records.MultiSelect=false;

        var actions=ExplorerUi.Actions();
        MappingPresentation.Action(actions,"Exportovat…","AnalysisExport",110,()=>Begin(ct=>_run==null?Task.CompletedTask:
            ExportCenter.Show(this,_operations,ct,_dark,new Dictionary<string,ExportSource>
                {["Celý dostupný výsledek"]=ExportSources.Comparison(_run),["Aktuální globální filtr"]=ExportSources.Comparison(_run,_currentFilter,_currentFind)})));
        _settings=Button(actions,"Nastavení…","AnalysisConfigure",112,()=>Begin(Configure));
        _runButton=Button(actions,"Spustit porovnání","AnalysisRun",145,()=>Begin(Execute),true);
        _cancelButton=Button(actions,"Zrušit","AnalysisCancel",77,Cancel);
        Append(actions);
        Append(_metrics);
        var filters=ExplorerUi.Actions();
        _filter=Options("AnalysisFilter","Filtr všech výsledků",Enum.GetValues<ComparisonFilter>(),ComparisonFilter.All,FilterText);
        _filter.Width=258;_filter.Dock=DockStyle.None;
        _find.Width=154;_find.Dock=DockStyle.None;_find.PlaceholderText="Hledat identitu";_find.AccessibleName="Hledat identitu";
        filters.Controls.AddRange([_filter,_find]);
        _apply=Button(filters,"Použít filtr","AnalysisApply",98,()=>Begin(Apply));
        _clear=Button(filters,"Vymazat","AnalysisClear",80,()=>Begin(async _=>
        { _filter.SelectedIndex=0;_find.Text="";await Apply(_); }));
        // Další identity a záznamy se dočtou při posunu na konec tabulky.
        GridPaging.LoadOnScroll(_results,()=>{if(_resultNext!=null && Live()) Begin(ct=>ReadPage(true,ct));});
        GridPaging.LoadOnScroll(_records,()=>{if(_memberCursor!=null && _selected!=null && Live()) Begin(ct=>ReadMembers(ct,true));});
        var scopes=MappingTabs("AnalysisWorkspace","Výsledky a pokrytí");
        scopes.TabPages.Add(ExplorerUi.Tab("Výsledky",ExplorerUi.Rows((filters,false),(_results,true))));
        scopes.TabPages.Add(ExplorerUi.Tab("Pokrytí",_coverage));

        var detail=MappingTabs("AnalysisDetailTabs","Detail vybrané identity");
        detail.TabPages.Add(ExplorerUi.Tab("Přítomnost",_presence));
        detail.TabPages.Add(ExplorerUi.Tab("Hodnoty",ExplorerUi.Rows((_values,true),(_valueStatus,false))));
        detail.TabPages.Add(ExplorerUi.Tab("Záznamy",_records));
        var split=new ExplorerSplit("AnalysisComparison",Orientation.Horizontal,207,164,51);
        split.SetLayout(null);
        split.Panel1.Controls.Add(scopes);
        split.Panel2.Controls.Add(ExplorerUi.Rows((_detailTitle,false),(detail,true)));
        Append(split,true);
        Append(_status);
        Content.SizeChanged+=(_,_)=>
        {
            var size=new Size(Math.Max(120,Content.Width-15),0);
            _metrics.MaximumSize=_status.MaximumSize=_valueStatus.MaximumSize=size;
        };
        _values.CellEnter+=(_,e)=>
        {
            if(e.RowIndex>=0 && _values.TryItemAt(e.RowIndex,out var row))
                _valueStatus.Text=CellStatus(row.Cell)+(row.Cell.BaselineFeed is Guid id?" · základ "+NameOf(id):"")+
                    (row.Basis.Length==0?"":" · "+row.Basis);
        };
        _leaseCheck.Tick+=(_,_)=>{if(_run?.LeaseExpired==true){_status.Text=SearchPresentation.Expired;Enable();}};
        _leaseCheck.Start();
        Enable();
    }

    private static FluentButton Button(FlowLayoutPanel panel,string label,string key,int width,Action click,bool primary=false)
    {
        var button=ExplorerUi.Button(label,key,width,primary);
        panel.Controls.Add(button);
        button.Click+=(_,_)=>click();
        return button;
    }

    internal void RefreshAvailability()=>Enable();

    private void Begin(Func<CancellationToken,Task> action)
    {
        if(_cancel!=null || _stopping || _operations.Scheduler==null) return;
        var source=CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _cancel=source;
        Enable();
        _work=Do();
        async Task Do()
        {
            await Task.Yield();
            bool done=false;
            try {await action(source.Token);done=true;}
            catch(OperationCanceledException) {if(!_stopping) _status.Text="Operace byla zrušena.";}
            catch(Exception error) {if(!_stopping) _status.Text=AnalysisError(error);}
            finally
            {
                _cancel=null;source.Dispose();
                if(!_stopping) Enable();
                // Po chybě nebo zrušení se další stránka sama znovu nenačítá.
                if(!_stopping && done) {GridPaging.Check(_results);GridPaging.Check(_records);}
            }
        }
    }

    private void Enable()
    {
        bool idle=!_stopping && _cancel==null && _operations.Scheduler!=null;
        bool live=idle && _run is {LeaseExpired:false};
        _settings.Enabled=_runButton.Enabled=idle;
        ExplorerUi.Running(_cancelButton,!_stopping && _cancel!=null,_dialog==null);
        _apply.Enabled=_clear.Enabled=live;
    }

    private void Cancel()
    {
        _status.Text="Ruším analytickou operaci…";
        _cancel?.Cancel();
    }

    private async Task LoadChoices(CancellationToken token)
    {
        var data=await _operations.Read(c=>(c.ReadLibrary(token),c.ReadSemanticSchema()));
        token.ThrowIfCancellationRequested();
        (_library,_schema)=data;
        _names=_library.Feeds.ToDictionary(f=>f.Id,f=>f.Name);
        _fieldNames=_schema.Fields.ToDictionary(f=>f.Id,f=>f.Name);
        _numeric=_schema.Fields.Where(f=>f.Type==Interpretation.Number).Select(f=>f.Id).ToHashSet();
    }

    private ComparisonRequest? DefaultRequest()
    {
        var id=_schema.Fields.FirstOrDefault(f=>!f.Archived && f.Key=="gtin");
        return id==null?null:new(new(All:true),[id.Id],[]);
    }

    private async Task Execute(CancellationToken ct)
    {
        await ReleaseRun();
        _status.Text="Připravuji rozsah…";
        await LoadChoices(ct);
        var chosen=_request??DefaultRequest();
        if(chosen==null) {_status.Text="Vyberte textové sémantické pole v Nastavení porovnání.";return;}
        var progress=new Progress<ComparisonStage>(stage=>{if(!_stopping && !ct.IsCancellationRequested) _status.Text=StageText(stage);});
        var opened=await _operations.Run("porovnání feedů",(scheduler,token)=>Task.Run(()=>scheduler.Catalog.Compare(chosen,progress,token),token),ct,AnalysisError);
        try
        {
            _run=opened;
            ct.ThrowIfCancellationRequested();
            _names=opened.Sources.ToDictionary(s=>s.Feed,s=>s.Name);
            _coverage.SetRows(opened.Sources.ToArray());
            var s=opened.Summary;
            _metrics.Text=$"Feedy {Num(s.SearchedFeeds)} / {Num(s.Feeds)} prohledány   ·   Záznamy {Num(s.Records)}   ·   Použitelné klíče {Num(s.UsableRecords)}   ·   Bez použitelného klíče {Num(s.UnusableRecords)}\n"+
                $"Identity {Num(s.UniqueIdentities)}   ·   V jednom feedu {Num(s.SingleFeed)}   ·   Ve více {Num(s.MultipleFeeds)}   ·   Ve všech plně pokrytých {Num(s.AllCovered)}   ·   Nejednoznačné {Num(s.Ambiguous)}   ·   Podmíněné {Num(s.Conditional)}   ·   Neúplné {Num(s.Incomplete)}";
            await Apply(ct);
        }
        catch {await ReleaseRun();throw;}
    }

    private async Task Apply(CancellationToken ct)
    {
        _currentFilter=Value<ComparisonFilter>(_filter);
        _currentFind=_find.Text;
        _resultNext=null;
        await ReadPage(false,ct);
    }

    /// <summary>Načte první stránku identit, nebo při posunu připojí další.</summary>
    private async Task ReadPage(bool append,CancellationToken ct)
    {
        if(_run is not {} run || append && _resultNext==null) return;
        if(append) _status.Text="Načítám další identity…";
        else ClearDetail();
        var page=await Task.Run(()=>run.Page(_currentFilter,_currentFind,append?_resultNext:null,size:40,cancellation:ct),ct);
        ct.ThrowIfCancellationRequested();
        _resultNext=page.Next;
        if(append) _results.AppendRows(page.Rows.ToArray());
        else
        {
            _results.SetRows(page.Rows.ToArray());
            if(page.Rows.Count>0) _results.CurrentCell=_results[0,0];
        }
        _status.Text=$"Načtené identity: {Num(_results.LoadedCount)}"+(page.Next!=null?" · další se načtou při posunu":"")+
            " · filtr platí pro celý výsledek, seřazeno podle identity"+
            (run.Summary.InputLimit is {} input?" · Neúplné vstupy ("+LimitText(input)+").":"")+
            (run.Summary.ResultLimit is {} result?" · Neúplný přehled identit ("+LimitText(result)+").":"");
    }

    private async Task ReadDetail(CancellationToken ct)
    {
        if(_run is not {} run || _results.CurrentCell is not {} cell || !_results.TryItemAt(cell.RowIndex,out var row)) return;
        ClearDetail();
        var data=await Task.Run(()=>run.Detail(row.Cursor,ct),ct);
        ct.ThrowIfCancellationRequested();
        _selected=row;
        _detailTitle.Text=row.Identity+(row.Name==null?"":" · "+row.Name)+$" · {Num(row.Records)} záznamů · "+RowStatus(row);
        _presence.SetRows(data.Presence.ToArray());
        _values.SetRows(data.Fields.SelectMany(field=>field.Parameters is { Length: >0 } parameters ?
            parameters.SelectMany(parameter=>parameter.Cells.Select(value=>new ValueRow(Guid.NewGuid(),
                field with { Name=parameter.Name, State=parameter.State },value,""))) :
            field.Cells.Select(value=>new ValueRow(Guid.NewGuid(),field,value,string.Join(" · ",field.Ranges.Select(RangeText))))).ToArray());
        await ReadMembers(ct,false);
    }

    private string RangeText(ComparisonRange range)=>$"{range.Low} ({Extrema(range.LowFeed,range.LowTies)}) až {range.High} ({Extrema(range.HighFeed,range.HighTies)}) {range.Basis}"+
        $" · rozpětí {range.Span??"mimo rozsah"}"+(range.PriceContext is [_,var tax,var quantity]? $" · {tax} · {quantity}":"");

    private string Extrema(Guid unique,Guid[]? ties)=>ties==null?NameOf(unique):string.Join(", ",ties.Select(id=>NameOf(id)).Order(StringComparer.CurrentCulture));

    private async Task ReadMembers(CancellationToken ct,bool next)
    {
        if(_run is not {} run || _selected is not {} row || next && _memberCursor==null) return;
        var page=await Task.Run(()=>run.Members(row.Cursor,next?_memberCursor!.Value:0,cancellation:ct),ct);
        ct.ThrowIfCancellationRequested();
        if(next) _records.AppendRows(page.Rows.ToArray());
        else
        {
            _records.SetRows(page.Rows.ToArray());
            if(page.Rows.Count>0) _records.SelectId(MemberId(page.Rows[0].Cursor));
        }
        _memberCursor=page.Next;
    }

    private async Task OpenRecord(CancellationToken ct)
    {
        if(_run is not {} run || _records.SelectedItems.FirstOrDefault() is not {} member) return;
        var navigation=await Task.Run(()=>run.RecordNavigation(ct),ct);
        ct.ThrowIfCancellationRequested();
        using var dialog=ExplorerUi.Dialog(this,"Detail záznamu",new(1050,725));
        dialog.Name="AnalysisRecordWindow";
        using var pane=new SearchRecordPane(_operations,_lifetime,(id,path,at)=>
        {dialog.Close();_openViewer(id,path,at);},expanded:true);
        var actions=ExplorerUi.Actions();
        dialog.CancelButton=Button(actions,"Zavřít","SearchCloseWindow",75,dialog.Close);
        dialog.Controls.Add(ExplorerUi.Rows((pane,true),(actions,false)));
        ExplorerUi.Theme(dialog,_dark);
        pane.UseTheme(_dark);
        pane.ShowRecord(navigation,new(member.Record.Identity,member.Record.Ordinal,0,member.Path,member.Occurrence,"",null,null),
            NameOf(member.Record.Identity.FeedId),_schema,_library);
        try {ShowOwned(dialog);}
        finally {await pane.StopAsync();}
    }

    private DialogResult ShowOwned(Form form)
    {
        _dialog=form;Enable();
        try {return form.ShowDialog(this);}
        finally {_dialog=null;}
    }

    private void ClearDetail()
    {
        _selected=null;_memberCursor=null;
        _detailTitle.Text="Vyberte identitu a otevřete porovnání.";
        _valueStatus.Text="";
        _values.SetRows([]);_records.SetRows([]);_presence.SetRows([]);
    }

    private async Task ReleaseRun()
    {
        var old=_run;
        _run=null;_resultNext=null;
        _results.SetRows([]);_coverage.SetRows([]);ClearDetail();
        if(old!=null) await old.DisposeAsync();
    }

    internal async Task StopAsync()
    {
        _stopping=true;
        _leaseCheck.Stop();
        _dialog?.Close();
        _cancel?.Cancel();
        await _work;
        await ReleaseRun();
    }

    public override void ApplyTheme(ControlTokens colors,bool dark)
    {
        base.ApplyTheme(colors,dark);
        _dark=dark;
        ExplorerUi.Theme(Content,dark);
        _metrics.ForeColor=_status.ForeColor=_valueStatus.ForeColor=colors.Muted;
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing) _leaseCheck.Dispose();
        base.Dispose(disposing);
    }

    private void Copy(DataGridView grid,Func<int,int,SearchClipboardCell> value)
    {
        try
        {
            var selected=grid.SelectedCells.Cast<DataGridViewCell>().Select(c=>(c.RowIndex,c.ColumnIndex)).ToArray();
            if(selected.Length==0 && grid.CurrentCell is {} current) selected=[(current.RowIndex,current.ColumnIndex)];
            _status.Text=SearchClipboard.Encode(SearchClipboard.Rectangle(grid,selected,value)).Publish(SearchClipboard.Write);
        }
        catch(InvalidDataException error) {_status.Text=error.Message;}
        catch(System.Runtime.InteropServices.ExternalException) {_status.Text=SearchClipboard.Unavailable;}
    }

    private SearchClipboardCell ResultCell(int row,int column)
    {
        _results.TryItemAt(row,out var value);
        return column switch
        {
            2=>new(RawNumber(value.Feeds),Number:true),3=>new(RawNumber(value.Records),Number:true),
            5=>new(RawNumber(value.Differences),Number:true),_=>new(_results[column,row].Value?.ToString()??"")
        };
    }

    private SearchClipboardCell ValueCell(int row,int column)
    {
        _values.TryItemAt(row,out var value);
        if((column==2?value.Cell.Values:column==3?value.Cell.Baseline:null) is [var single] && _request?.Raw!=true && _numeric.Contains(value.Field.Id) &&
            decimal.TryParse(single,NumberStyles.Number,CultureInfo.InvariantCulture,out _)) return new(single,Number:true);
        return new(_values[column,row].Value?.ToString()??"",Limited:value.Cell.State==ComparisonValueState.Omitted ||
            value.Cell.State==ComparisonValueState.Unknown && value.Cell.Diagnostic=="Limited");
    }

    private string NameOf(Guid? id)=>id is Guid key?_names.GetValueOrDefault(key,key.ToString()[..8]):"—";
    private static string RawNumber(long n)=>n.ToString(CultureInfo.InvariantCulture);
    private static Guid MemberId(long n)=>new((int)n,0,0,0,0,0,0,0,0,0,0);
    private static string Num(long n)=>n.ToString("N0");
    private static string Join(string[] values)=>values.Length==0?"—":string.Join(" | ",values);

    private string SourceNotes(ComparisonSource source)
    {
        return string.Join(" · ",source.Fields.Where(f=>_request?.Fields.Contains(f.Key)==true && f.Value!=ComparisonFieldCoverage.Indexed)
            .Select(f=>$"{_fieldNames.GetValueOrDefault(f.Key)} ({(f.Value==ComparisonFieldCoverage.Missing?"neindexováno":"jiný význam")})")
            .Concat(new[]{source.OlderSnapshot?"Starší snapshot":null,source.NewerCandidate?"Novější kandidát":null,
                source.Review?"Vyžaduje kontrolu mapování":null}.OfType<string>()));
    }

    private static string RowStatus(ComparisonRow row)=>(row.Ambiguous?"Nejednoznačná identita":row.Incomplete?"Neúplné":
        row.Differences>0?"Rozdíly mimo toleranci":"Bez rozdílů mimo toleranci")+(row.Conditional?" · podmíněné":"");

    internal static string CellStatus(ComparisonCell cell)=>StateText(cell.State)+
        (cell.ComparisonConditional?" · podmíněné porovnání":"")+(cell.Conditional?" · podmíněná hodnota":"")+
        (cell.WithinTolerance==true && cell.State==ComparisonValueState.Different?" · v toleranci":"")+
        (cell.Origins is {Length:>0}?" · "+string.Join(", ",cell.Origins.Select(UnitPresentation.Origin)):"")+
        (cell.Diagnostic is {} code?" · "+(code switch
        {
            "Meaning"=>"jiná historická definice", "UnitTarget"=>"jiný cíl převodu", "UnknownUnitTarget"=>"neznámá cílová jednotka",
            "HistoricalUnit"=>"historická nebo nedoložená jednotka",
            "UnitEvidenceUnavailable"=>"provenance přesahuje dostupný výřez",
            "AssumedUnit"=>"ruční předpoklad, výchozí nebo přepsaná jednotka", "PriceBasis"=>"chybí měna, daňový nebo množstevní základ",
            "PriceMismatch"=>"jiný základ ceny", "InvalidNumber"=>"neplatné nebo nepřesné číslo", "Limited"=>"hodnoty jsou omezené",
            "DifferenceOverflow"=>"rozdíl je mimo rozsah", "ZeroReference" or "ZeroGroup"=>"nulový základ pro procenta",
            "ParameterType"=>"parametry mají odlišný datový typ",
            "ParameterUnit"=>"parametry uvádějí odlišné jednotky",
            "ParameterTarget"=>"parametry mají odlišný cíl normalizace",
            "ParameterUnitUnverified"=>"jednotka parametru nebyla ověřena",
            "InputsPartial"=>"část záznamů feedu zbývá ověřit", _=>"neúplný údaj"
        }):"");

    private static string FilterText(ComparisonFilter f)=>f switch
    {
        ComparisonFilter.All=>"Všechny identity",ComparisonFilter.SingleFeed=>"Nalezené v jednom feedu",ComparisonFilter.MultipleFeeds=>"Ve více feedech",
        ComparisonFilter.AllCovered=>"Ve všech plně pokrytých",ComparisonFilter.Differences=>"Rozdíly mimo toleranci",
        ComparisonFilter.NoDifferences=>"Bez zjištěných rozdílů",ComparisonFilter.Ambiguous=>"Nejednoznačné identity",
        ComparisonFilter.Incomplete=>"Neúplné nebo nesrovnatelné",ComparisonFilter.MissingReference=>"Potvrzeně chybí v referenci",
        ComparisonFilter.Conditional=>"Podmíněná porovnání",ComparisonFilter.VerifiedDifferences=>"Doložené rozdíly mimo toleranci",
        _=>"Potvrzeně pouze v referenci"
    };

    private static string PresenceText(ComparisonPresence p)=>p switch
    {
        ComparisonPresence.Present=>"Přítomen",ComparisonPresence.Ambiguous=>"Více záznamů",ComparisonPresence.Absent=>"Prokazatelně chybí",
        ComparisonPresence.NotFoundInPart=>"Nenalezen v části",_=>"Nelze ověřit"
    };

    private static string CoverageText(ComparisonSource source)=>source.Coverage switch
    {
        ComparisonCoverage.Complete when source.IdentityComplete=>"Úplné",
        ComparisonCoverage.Complete or ComparisonCoverage.Partial=>"Částečné",
        ComparisonCoverage.NoIndex=>"Bez indexu",ComparisonCoverage.StructureOnly=>"Pouze struktura",
        ComparisonCoverage.IncompatibleIdentity=>"Jiný význam klíče",_=>"Chybí identifikační pole"
    };

    private static string StateText(ComparisonValueState s)=>s switch
    {
        ComparisonValueState.Equal=>"Shoda",ComparisonValueState.Different=>"Rozdíl",ComparisonValueState.Missing=>"Chybí",
        ComparisonValueState.Empty=>"Prázdná",ComparisonValueState.Unindexed=>"Neindexováno",ComparisonValueState.Ambiguous=>"Nejednoznačná",
        ComparisonValueState.Incomparable=>"Nesrovnatelná",ComparisonValueState.Omitted=>"Vynechání · nesrovnatelná",_=>"Neznámá"
    };

    private static string StageText(ComparisonStage stage)=>stage switch
    {
        ComparisonStage.Scope=>"Připravuji rozsah…",ComparisonStage.Identities=>"Analyzuji identity…",
        ComparisonStage.Values=>"Porovnávám hodnoty…",ComparisonStage.Results=>"Připravuji výsledky…",
        ComparisonStage.Partial=>"Částečný výsledek",_=>"Porovnání dokončeno"
    };

    internal static string LimitText(string limit)=>limit switch {"Records"=>"limit záznamů","Groups"=>"limit identit","Storage"=>"limit úložiště",_=>"časový limit"};

    private static string AnalysisError(Exception error)=>error.Message switch
    {
        "SearchExpiredRepeatSearch"=>SearchPresentation.Expired,
        "ComparisonConfiguration"=>"Zkontrolujte identitu, pole a pravidla porovnání.",
        "ComparisonReference"=>"Referenční feed musí být v rozsahu porovnání.",
        "FeedScopeBudget"=>"Vyberte nejvýše 32 feedů včetně vybraných skupin.",
        "ComparisonTime" or "SearchTimeout"=>"Dotaz překročil časový limit.",
        "ComparisonStorage"=>"Dočasné úložiště narazilo na diskový limit. Zmenšete rozsah porovnání.",
        "FeedMissing" or "GroupMissing"=>"Vybraný feed nebo skupina už v katalogu není.",
        _=>error is InvalidOperationException && (error.Message.StartsWith("Vyberte",StringComparison.Ordinal) ||
            error.Message.StartsWith("Zkontrolujte",StringComparison.Ordinal) || error.Message.StartsWith("Dočasné",StringComparison.Ordinal) ||
            error.Message.StartsWith("Referenční",StringComparison.Ordinal) || error.Message.StartsWith("Dotaz",StringComparison.Ordinal) ||
            error.Message==SearchPresentation.Expired)?error.Message:
            "Porovnání se nepodařilo dokončit. Zkontrolujte rozsah a dostupnost katalogu."
    };
}
