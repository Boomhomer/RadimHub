using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class SearchSection : ExplorerSectionView
{
    private readonly ExplorerOperations _operations;
    private readonly CancellationToken _lifetime;
    private readonly Action<GenerationIdentity,string,long> _openViewer;
    private readonly FluentTextBox _text=ExplorerUi.TextBox("SearchText",maxLength:4_000_000);
    private readonly FluentComboBox _mode=Options("SearchMatch","Způsob shody",Enum.GetValues<MatchMode>(),MatchMode.Exact,SearchPresentation.Mode);
    private readonly FluentComboBox _target=ExplorerUi.Choice("SearchTarget","Oblast hodnot");
    private readonly FluentCheckBox _bulk=Check("SearchBulk","Seznam identifikátorů",false);
    private readonly FluentCheckBox _normalize=Check("SearchTrim","Oříznout okraje vstupů",false);
    private readonly FluentCheckBox _case=Check("SearchCase","Rozlišovat velikost písmen",true);
    private readonly FluentCheckBox _interpreted=Check("SearchInterpreted","Interpretované hodnoty",false);
    private readonly Label _scopeText=ExplorerUi.Label("Všechny registrované feedy");
    private readonly Label _counts=ExplorerUi.Label("");
    private readonly Label _status=ExplorerUi.Label("");
    private readonly FluentButton _go=MappingButton("Vyhledat","SearchRun",104,true);
    private readonly FluentButton _cancel=MappingButton("Zrušit hledání","SearchCancel",111);
    private readonly FluentButton _previous=MappingButton("‹ Předchozí","SearchPrevious",93);
    private readonly FluentButton _next=MappingButton("Další ›","SearchNext",71);
    private readonly ExplorerGrid<ResultRow> _grid;
    private readonly ExplorerGrid<BulkRow> _bulkGrid;
    private readonly SplitContainer _split;
    private readonly Panel _bulkPanel;
    private readonly SearchRecordPane _detail;
    private readonly System.Windows.Forms.Timer _leaseTimer=new() {Interval=30_000};
    private FeedScope _scope=new(All:true);
    private FeedLibrary _library=new([],[]);
    private SemanticSchema _schema=new(1,[],[]);
    private SearchFieldAvailability[] _available=[];
    private readonly Dictionary<string,Guid> _columns=new(StringComparer.Ordinal);
    private string? _path;
    private bool _dark,_stopping,_editingInputs,_searchSettingsLoaded;
    private int _page;
    private long _revision;
    private CancellationTokenSource? _workCancel;
    private Task _work=Task.CompletedTask,_loading=Task.CompletedTask;
    private SearchRun? _run;
    private ResultRow[] _rows=[];
    private Form? _expanded;
    private static readonly (string Key,string Title,int Width)[] ProductColumns=
    [
        ("gtin","EAN / GTIN",105),("mpn","PN / MPN",122),("sku","SKU",105),("name","Název",157),
        ("brand","Značka",78),("sale_price","Prodejní cena",110),("currency","Měna",75),
        ("availability","Dostupnost",110),("stock","Skladem",82)
    ];

    private sealed record Target(string Title,Guid? Field=null,string? Category=null,bool Structural=false, bool Text=true)
    {
        public override string ToString()=>Title;
    }
    private sealed record ResultRow(Guid Id,SearchHit Hit,string Feed,string Matched,IReadOnlyDictionary<string,string> Values,bool Partial)
    {
        public SearchRecord Record=>new(Hit.Identity,Hit.Ordinal);
    }
    private sealed record BulkRow(Guid Id,int Line,string Original,string? Input,BulkMatch? Match,string? Interruption=null)
    {
        public string State=>Input==null?"Neplatný vstup":Match is not {Evaluated:true}?(Interruption=="Canceled"?"Zrušeno":"Neověřeno"):
            Match.UniqueRecords>0?"Nalezeno":Match.ScopeComplete?"Nenalezeno":"Nenalezeno v prohledané části";
    }
    private sealed record Request(string Input,bool Bulk,bool Trim,MatchMode Mode,bool Case,ValueFilter Filter,FeedScope Scope,Guid[] Fields);

    public SearchSection(ExplorerOperations operations,CancellationToken lifetime,Action<GenerationIdentity,string,long> openViewer)
        :base("Vyhledávání","Záznamy z připnutých indexových generací.",fill:true)
    {
        _operations=operations;
        _lifetime=lifetime;
        _openViewer=openViewer;
        _text.Dock=DockStyle.Fill;
        _text.PlaceholderText="Hledaná hodnota nebo text";
        _target.Items.Add(new Target("Všechna dostupná pole"));
        _target.SelectedIndex=0;
        var header=ExplorerUi.Actions();
        _mode.Width=220; _mode.Dock=DockStyle.None;
        _target.Width=270; _target.Dock=DockStyle.None;
        header.Controls.AddRange([_mode,_target]);
        Action(header,"Cesta XML…","SearchChoosePath",110,()=>Begin(ChoosePath));
        Action(header,"Rozsah…","SearchScope",91,()=>Begin(ChooseScope));
        header.Controls.Add(_scopeText);
        var actions=ExplorerUi.Actions();
        actions.Controls.AddRange([_go,_cancel,_bulk,_normalize,_case,_interpreted]);

        List<ExplorerColumn<ResultRow>> columns=[new("Feed",167,r=>r.Feed)];
        columns.AddRange(ProductColumns.Select(p=>new ExplorerColumn<ResultRow>(p.Title,p.Width,r=>r.Values.GetValueOrDefault(p.Key,"—"))));
        columns.Add(new("Pole / cesta",130,r=>r.Matched));
        columns.Add(new("Shoda",143,r=>HitText(r.Hit)));
        _grid=new("SearchResults","Výsledky vyhledávání na stránce",r=>r.Id,columns.ToArray());
        _grid.ClipboardCopyMode=DataGridViewClipboardCopyMode.Disable;
        _grid.SelectionUpdated+=(_,_)=>SelectResult();
        _grid.CellDoubleClick+=(_,e)=> { if(e.RowIndex>=0) Begin(Expand); };
        _grid.ColumnStateChanged+=(_,e)=> { if(e.StateChanged==DataGridViewElementStates.Visible && !_editingInputs) PreferencesChanged?.Invoke(this,EventArgs.Empty); };
        _grid.ContextMenuStrip=new ContextMenuStrip();
        AddMenu("Kopírovat buňku",()=>Begin(CopyCell));
        AddMenu("Přepnout výběr buněk / řádků",ToggleCellSelection);
        AddMenu("Kopírovat vybrané buňky jako TSV",CopyCells);
        AddMenu("Kopírovat vybrané řádky jako TSV",()=>CopyRows(SelectedResults()));
        AddMenu("Kopírovat stránku jako TSV",()=>CopyRows(_rows));
        AddMenu("Kopírovat identifikátory",()=>CopyIdentifiers(SelectedResults()));
        AddMenu("Otevřít detail",()=>Begin(Expand));
        _grid.KeyDown+=(_,e)=>
        {
            if(e.Control && e.KeyCode==Keys.C)
            {
                e.SuppressKeyPress=true;
                if(_grid.SelectionMode==DataGridViewSelectionMode.CellSelect) CopyCells();
                else CopyRows(SelectedResults());
            }
        };
        _grid.CurrentCellChanged+=(_,_)=>{if(_grid.SelectionMode==DataGridViewSelectionMode.CellSelect) SelectResult();};

        _bulkGrid=new("SearchBulkRows","Výsledky podle vstupních řádků",r=>r.Id,
        [
            new("Řádek",63,r=>r.Line.ToString(),r=>r.Line),new("Identifikátor",165,r=>r.Original),
            new("Stav",214,r=>r.State),new("Záznamy",82,r=>BulkCount(r,r.Match?.UniqueRecords)),
            new("Feedy",72,r=>BulkCount(r,r.Match?.Feeds)),new("Pokrytí",125,r=>r.Match is { Evaluated:true,ScopeComplete:true }?"Úplné":"Neúplné")
        ]) {MultiSelect=false,ClipboardCopyMode=DataGridViewClipboardCopyMode.Disable};
        _bulkGrid.SelectionUpdated+=(_,_)=>PickBulk();
        var bulkActions=ExplorerUi.Actions();
        Action(bulkActions,"Kopírovat tabulku vstupů","SearchCopyBulk",178,CopyBulk);
        _bulkPanel=new Panel { Dock=DockStyle.Fill,Height=188,MinimumSize=new(0,175),Visible=false };
        _bulkPanel.Controls.Add(ExplorerUi.Rows((bulkActions,false),(_bulkGrid,true)));

        var paging=ExplorerUi.Actions();
        paging.Controls.AddRange([_previous,_next]);
        Action(paging,"Pokrytí…","SearchCoverage",92,()=>Begin(ShowCoverage));
        Action(paging,"Sloupce…","SearchColumns",94,()=>Begin(ChooseColumns));
        Action(paging,"Detail","SearchToggleDetail",73,ToggleDetail);
        Action(paging,"Detail v okně","SearchWindow",112,()=>Begin(Expand));
        var pane=ExplorerUi.Rows((_bulkPanel,false),(_grid,true),(paging,false));
        _detail=new(operations,lifetime,openViewer);
        _split=new SplitContainer {Dock=DockStyle.Fill,Size=new(1200,550),Orientation=Orientation.Vertical,SplitterWidth=7,
            SplitterDistance=795,Panel1MinSize=290,Panel2MinSize=290};
        _split.Panel1.Controls.Add(pane); _split.Panel2.Controls.Add(_detail);
        _split.SplitterMoved+=(_,_)=> { if(!_editingInputs) PreferencesChanged?.Invoke(this,EventArgs.Empty); };
        Append(header); Append(_text); Append(actions); Append(_counts); Append(_split,fill:true); Append(_status);
        _go.Click+=(_,_)=>StartSearch();
        _cancel.Click+=(_,_)=>_workCancel?.Cancel();
        _previous.Click+=(_,_)=>ChangePage(-1);
        _next.Click+=(_,_)=>ChangePage(1);
        _text.TextChanged+=(_,_)=> { InputsChanged(save:false); ShowInputCount(); };
        _text.KeyDown+=(_,e)=> { if(e.KeyCode==Keys.Enter && (!_bulk.Checked || e.Control)) { e.SuppressKeyPress=true; StartSearch(); } };
        _mode.SelectedIndexChanged+=(_,_)=> { InputsChanged(); SetControls(); };
        _target.SelectedIndexChanged+=(_,_)=>InputsChanged();
        _normalize.CheckedChanged+=(_,_)=>InputsChanged();
        _case.CheckedChanged+=(_,_)=>InputsChanged();
        _interpreted.CheckedChanged+=(_,_)=>InputsChanged();
        _bulk.CheckedChanged+=(_,_)=>
        {
            _text.Multiline=_bulk.Checked;
            _text.ScrollBars=_bulk.Checked?ScrollBars.Vertical:ScrollBars.None;
            _text.Height=_bulk.Checked?98:ControlTokens.Height;
            _text.PlaceholderText=_bulk.Checked?"Jeden identifikátor na řádek":"Hledaná hodnota nebo text";
            InputsChanged();
            SetControls();
            ShowInputCount();
        };
        _leaseTimer.Tick+=(_,_)=> { if(_run!=null && _work.IsCompleted) Begin(Renew); };
        SetControls();

        void AddMenu(string label,Action work) => _grid.ContextMenuStrip.Items.Add(label,null,(_,_)=>work());
    }

    public event EventHandler? PreferencesChanged;
    private MatchMode Mode=>_bulk.Checked?MatchMode.Exact:Value<MatchMode>(_mode);
    private Target SelectedTarget=>(_target.SelectedItem as Target) ?? new("Všechna dostupná pole");
    private static bool FullText(MatchMode mode)=>mode is MatchMode.Words or MatchMode.Phrase or MatchMode.WordPrefix;
    private bool Current(long revision)=>!_stopping && revision==_revision && !IsDisposed;

    public void ActivateView()
    {
        if(_stopping || _operations.Scheduler==null || !_loading.IsCompleted) return;
        _leaseTimer.Start();
        _loading=LoadMetadata();
    }

    public void DeactivateView()
    {
        _leaseTimer.Stop();
        if(_run!=null || _workCancel!=null) InvalidateResults();
    }

    private async Task LoadMetadata()
    {
        try
        {
            var data=await _operations.Read(c=>
            {
                var library=c.ReadLibrary();
                using var navigation=c.OpenNavigation(new(All:true));
                return (library,c.ReadSemanticSchema(),navigation.Fields().ToArray());
            });
            if(_stopping || IsDisposed) return;
            (_library,_schema,_available)=data;
            _editingInputs=true;
            UpdateTargets();
            UpdateScope();
            _editingInputs=false;
        }
        catch(OperationCanceledException) { }
        catch(Exception error) { if(!_stopping) _status.Text=SearchPresentation.Error(error); }
    }

    private void UpdateTargets()
    {
        var prior=SelectedTarget;
        var options=new List<Target> {new("Všechna dostupná pole")};
        var indexed=_available.Where(o=>o.Indexed).Select(o=>o.Id).ToHashSet();
        options.AddRange(_schema.Groups.SelectMany(g=>_schema.Fields.Where(f=>f.Group==g.Id)).Select(f=>
            new Target(f.Name+(f.Archived?" · archivováno":"")+(indexed.Contains(f.Id)?"":" · mimo aktivní indexy"),f.Id,Text:f.Type==Interpretation.Text)));
        var used=_schema.Fields.Select(f=>f.Id).ToHashSet();
        options.AddRange(_available.Where(f=>!used.Contains(f.Id))
            .Select(f=>new Target(f.Name+" · historické "+ShortId(f.Id),f.Id,Text:f.Type==Interpretation.Text)));
        options.AddRange(_available.Select(f=>f.Category).OfType<string>()
            .Distinct(StringComparer.Ordinal).Order().Select(c=>new Target("Kategorie · "+c,Category:c)));
        options.Add(new("Strukturální cesta",Structural:true));
        _target.BeginUpdate();
        _target.Items.Clear(); _target.Items.AddRange(options.ToArray());
        _target.SelectedIndex=Math.Max(0,options.FindIndex(t=>t.Field==prior.Field && t.Category==prior.Category && t.Structural==prior.Structural));
        _target.EndUpdate();
        _columns.Clear();
        for(int i=0;i<ProductColumns.Length;i++)
        {
            string key=ProductColumns[i].Key;
            var field=_schema.Fields.FirstOrDefault(f=>!f.Archived && f.Key==key);
            _grid.Columns[i+1].Visible=field!=null && indexed.Contains(field.Id) && (_preferredColumns==null || _preferredColumns.Contains(key));
            if(field!=null) _columns.Add(key,field.Id);
        }
        RestoreTarget();
    }

    private void UpdateScope()
    {
        var feeds=Scoped().ToArray();
        int ready=feeds.Count(f=>f.ActiveGeneration!=null);
        _scopeText.Text=$"{feeds.Length:N0} feedů · {ready:N0} s indexem";
    }

    private IEnumerable<LibraryFeed> Scoped() => _library.Feeds.Where(f=>_scope.All ||
        _scope.Feeds?.Contains(f.Id)==true || _scope.Groups?.Intersect(f.Groups).Any()==true);

    private void InputsChanged(bool save=true)
    {
        if(_editingInputs || _stopping) return;
        if(_run!=null || _workCancel!=null) InvalidateResults();
        if(save) PreferencesChanged?.Invoke(this,EventArgs.Empty);
    }

    private void ShowInputCount()
    {
        if(_bulk.Checked) _counts.Text=$"Vstupní řádky {LineCount(_text.Text):N0}";
    }
    private static int LineCount(string text)=>text.Length==0?0:1+text.Count(c=>c=='\n');
    private static string BulkCount(BulkRow row,long? value) => row.Match is {Evaluated:true} m
        ? (!m.ScopeComplete && value>0?"≥ ":"")+value : "—";
    private static string HitText(SearchHit hit)=>hit.ValueOmitted?"[Výřez vynechán]":hit.Value.Length==0?"[Prázdná hodnota]":hit.Value;

    private Guid[] VisibleFields()=>ProductColumns.Select((p,i)=>(p.Key,i))
        .Where(p=>_grid.Columns[p.i+1].Visible && _columns.ContainsKey(p.Key)).Select(p=>_columns[p.Key]).ToArray();

    private void SetControls()
    {
        _go.Enabled=!_stopping;
        _mode.Enabled=!_bulk.Checked;
        _case.Enabled=!FullText(Mode);
        _normalize.Visible=_bulk.Checked;
        _cancel.Enabled=_workCancel!=null;
        _previous.Enabled=_run?.Pages!=null && _workCancel==null && _page>0;
        _next.Enabled=_run?.PageEnd==SearchEnd.More && _run.Pages!=null && _workCancel==null;
    }

    private void SelectResult()
    {
        var row=SelectedResults().FirstOrDefault();
        if(!_split.Panel2Collapsed && row!=null && _run is { } run)
            _detail.ShowRecord(run.Session,row.Hit,row.Feed,_schema,_library);
        else _= _detail.Clear();
    }

    internal Task StopAsync()
    {
        _stopping=true;
        _leaseTimer.Stop();
        _expanded?.Close();
        InvalidateResults();
        return Task.WhenAll(_work,_loading,_detail.StopAsync());
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing) _leaseTimer.Dispose();
        base.Dispose(disposing);
    }

    public override void ApplyTheme(ControlTokens colors,bool dark)
    {
        base.ApplyTheme(colors,dark);
        _dark=dark;
        ExplorerUi.Theme(Content,dark);
        _grid.UseTheme(dark); _bulkGrid.UseTheme(dark);
        _detail.UseTheme(dark);
    }
}
