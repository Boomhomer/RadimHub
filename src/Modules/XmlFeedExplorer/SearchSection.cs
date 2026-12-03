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
    private readonly Action<HistoryProductSeed>? _openHistory;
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
    private readonly ExplorerGrid<ResultRow> _grid;
    private readonly ExplorerGrid<BulkRow> _bulkGrid;
    private readonly ExplorerSplit _split = new("SearchSplit", Orientation.Vertical, 290, 290, 67);
    private readonly ExplorerSplit _bulkSplit = new("SearchBulkSplit", Orientation.Horizontal, 98, 120, 44);
    private readonly Panel _bulkPanel;
    private readonly FluentButton _inputToggle=MappingButton("Skrýt vstup","SearchToggleInput",122);
    private readonly FluentButton _maximize=MappingButton("Jen shody","SearchMaximizeResults",127);
    private readonly FluentButton _detailToggle=MappingButton("Skrýt detail","SearchToggleDetail",125);
    private readonly Label _sortNote=ExplorerUi.Label("Řazení platí pro načtené výsledky; další se načtou při posunu.");
    private readonly Label _shortCriteria=ExplorerUi.Label("");
    private readonly FlowLayoutPanel _queryHeader=ExplorerUi.Actions();
    private bool _inputCollapsed, _maximized, _showCompactDetail;
    private readonly SearchRecordPane _detail;
    private FeedScope _scope=new(All:true);
    private FeedLibrary _library=new([],[]);
    private SemanticSchema _schema=new(1,[],[]);
    private SearchFieldAvailability[] _available=[];
    private readonly Dictionary<string,Guid> _columns=new(StringComparer.Ordinal);
    private string? _path;
    private bool _dark,_stopping,_editingInputs,_searchSettingsLoaded;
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
    private sealed record ResultRow(Guid Id,SearchHit Hit,string Feed,string Matched,IReadOnlyDictionary<string,string[]> Values,
        IReadOnlySet<string> Numbers,IReadOnlySet<string> Omitted,IReadOnlyDictionary<string,IndexedOmission[]> IndexOmissions,bool HitNumber)
    {
        public SearchRecord Record=>new(Hit.Identity,Hit.Ordinal);
        public bool Partial=>Hit.ValueOmitted || Hit.PathOmitted || Omitted.Count>0 || IndexOmissions.Count>0;
        public string Display(string key)=>IndexedValuePresentation.Display(Values.GetValueOrDefault(key)??[],
            IndexOmissions.GetValueOrDefault(key));
    }
    private sealed record BulkRow(Guid Id,int Line,string Original,string? Input,BulkMatch? Match,string? Interruption=null)
    {
        public string State=>Input==null?"Neplatný vstup":Match is not {Evaluated:true}?(Interruption=="Canceled"?"Zrušeno":"Neověřeno"):
            Match.UniqueRecords>0?"Nalezeno":Match.ScopeComplete?"Nenalezeno":"Nenalezeno v prohledané části";
    }
    private sealed record Request(string Input,bool Bulk,bool Trim,MatchMode Mode,bool Case,ValueFilter Filter,FeedScope Scope,Guid[] Fields);

    public SearchSection(ExplorerOperations operations,CancellationToken lifetime,Action<GenerationIdentity,string,long> openViewer,
        Action<HistoryProductSeed>? openHistory=null)
        :base("Vyhledávání","Hledání záznamů v indexovaných feedech.",fill:true)
    {
        _operations=operations;
        _lifetime=lifetime;
        _openViewer=openViewer;
        _openHistory=openHistory;
        _text.Dock=DockStyle.Fill;
        _text.PlaceholderText="Hledaná hodnota nebo text";
        _target.Items.Add(new Target("Všechna dostupná pole"));
        _target.SelectedIndex=0;
        _mode.Width=220; _mode.Dock=DockStyle.None;
        _target.Width=270; _target.Dock=DockStyle.None;
        _queryHeader.Controls.AddRange([_mode,_target]);
        Action(_queryHeader,"Cesta XML…","SearchChoosePath",110,()=>Begin(ChoosePath));
        Action(_queryHeader,"Rozsah…","SearchScope",91,()=>Begin(ChooseScope));
        _queryHeader.Controls.Add(_scopeText);
        var actions=ExplorerUi.Actions();
        MappingPresentation.Action(actions,"Obrázky…","SearchManageImages",100,()=>Begin(ShowProductImages));
        MappingPresentation.Action(actions,"Exportovat…","SearchExport",110,()=>Begin(async ct=>
        {
            if(_run is not {} run)return;
            var scopes=new Dictionary<string,ExportSource>();
            if(run.Request.Bulk)
            {
                var columns=new ExportColumn[]{new("input","Původní vstup"),new("state","Stav"),new("records","Záznamů",ExportCellType.Number)};
                var rows=run.Bulk.Select(b=>new ExportRecord(b.Line.ToString(),new Dictionary<string,ExportValue>{["input"]=new(b.Original),["state"]=new(b.State),
                    ["records"]=new(b.Match?.UniqueRecords.ToString(),ExportCellType.Number)},b.Match?.ScopeComplete==true?null:"IncompleteScope")).ToArray();
                scopes["Všechny vstupy hromadného hledání"]=ExportSources.Snapshot("bulk-search","Hromadné vyhledávání",columns,rows,run.Diagnostic);
            }
            else scopes["Všechny dostupné shody dotazu (limit 10 000)"]=ExportSources.Search(run.Session,run.Request.Input,
                new(run.Request.Mode,run.Request.Case,Maximum:10000),run.Request.Fields);
            await ExportCenter.Show(this,_operations,ct,_dark,scopes);
        }));
        actions.Controls.AddRange([_go,_bulk,_normalize,_case,_interpreted]);

        List<ExplorerColumn<ResultRow>> columns=[new("Feed",167,r=>r.Feed)];
        columns.AddRange(ProductColumns.Select(p=>new ExplorerColumn<ResultRow>(p.Title,p.Width,r=>r.Display(p.Key))));
        columns.Add(new("Pole / cesta",130,r=>r.Matched));
        columns.Add(new("Shoda",143,r=>HitText(r.Hit)));
        _grid=new("SearchResults","Načtené výsledky vyhledávání",r=>r.Id,columns.ToArray());
        _grid.CellToolTipTextNeeded+=(_,e)=>
        {
            if(e.ColumnIndex>0 && e.ColumnIndex<=ProductColumns.Length && _grid.TryItemAt(e.RowIndex,out var row) &&
                row.IndexOmissions.ContainsKey(ProductColumns[e.ColumnIndex-1].Key))
                e.ToolTipText=row.Display(ProductColumns[e.ColumnIndex-1].Key);
        };
        ExplorerUi.ColumnKeys(_grid,["feed",..ProductColumns.Select(p=>p.Key),"matched-path","match"]);
        _grid.ClipboardCopyMode=DataGridViewClipboardCopyMode.Disable;
        _grid.SelectionUpdated+=(_,_)=>SelectResult();
        _grid.ColumnStateChanged+=(_,e)=> { if(e.StateChanged==DataGridViewElementStates.Visible && !_editingInputs) PreferencesChanged?.Invoke(this,EventArgs.Empty); };
        // Detail v okně je výchozí akce řádku (dvojklik, Enter); kopírování nese nabídka i Ctrl+C.
        _grid.AddCommands(
            new("Otevřít detail v okně","SearchOpenDetail",()=>Begin(Expand),()=>SelectedResults().Any()),
            new("Kopírovat buňku","SearchCopyCell",CopyCell),
            new("Kopírovat vybrané celé řádky","SearchCopyRows",()=>CopyRows(SelectedResults())),
            new("Kopírovat načtené řádky","SearchCopyLoaded",()=>CopyRows(_rows)),
            new("Kopírovat identifikátory","SearchCopyIdentifiers",()=>CopyIdentifiers(SelectedResults())),
            new("Přepnout výběr buněk / řádků","SearchToggleSelection",ToggleCellSelection));
        _grid.AddCopy("SearchCopySelection",CopySelection);
        _grid.CurrentCellChanged+=(_,_)=>{if(_grid.SelectionMode==DataGridViewSelectionMode.CellSelect) SelectResult();};

        _bulkGrid=new("SearchBulkRows","Výsledky podle vstupních řádků",r=>r.Id,
        [
            new("Řádek",63,r=>r.Line.ToString(),r=>r.Line),new("Identifikátor",165,r=>r.Original),
            new("Stav",214,r=>r.State),new("Záznamy",82,r=>BulkCount(r,r.Match?.UniqueRecords)),
            new("Feedy",72,r=>BulkCount(r,r.Match?.Feeds)),new("Pokrytí",125,r=>r.Match is { Evaluated:true,ScopeComplete:true }?"Úplné":"Neúplné")
        ]) {MultiSelect=false,ClipboardCopyMode=DataGridViewClipboardCopyMode.Disable};
        ExplorerUi.ColumnKeys(_bulkGrid,"input-line","identifier","status","records","feeds","coverage");
        foreach(DataGridViewColumn column in _bulkGrid.Columns) column.SortMode=DataGridViewColumnSortMode.NotSortable;
        _bulkGrid.SelectionUpdated+=(_,_)=>PickBulk();
        GridMenu.Commands(_bulkGrid,[new("Kopírovat tabulku vstupů","SearchCopyBulkTable",CopyBulk)],bold:false);
        _bulkGrid.AddCopy("SearchCopyBulkRow",()=>CopyBulkRows(_bulkGrid.SelectedItems),"Kopírovat vybraný vstup");
        _bulkPanel=new Panel { Dock=DockStyle.Fill, Margin=Padding.Empty };
        _bulkPanel.Controls.Add(_bulkGrid);
        _bulkSplit.Panel1.Controls.Add(_bulkPanel);
        _bulkSplit.Panel2.Controls.Add(_grid);
        _bulkSplit.ShowBoth(false);

        var paging=ExplorerUi.Actions();
        Action(paging,"Pokrytí…","SearchCoverage",92,()=>Begin(ShowCoverage));
        Action(paging,"Sloupce…","SearchColumns",94,()=>Begin(ChooseColumns));
        paging.Controls.AddRange([_detailToggle,_maximize]);
        Action(paging,"Detail v okně","SearchWindow",112,()=>Begin(Expand));
        Action(paging,"Kopírovat vstupy","SearchCopyBulk",136,CopyBulk);
        _detail=new(operations,lifetime,openViewer,openHistory:openHistory);
        _split.Panel1.Controls.Add(_bulkSplit); _split.Panel2.Controls.Add(_detail);
        _split.PreferenceChanged+=(_,_)=>UpdateSearchLayout();
        _inputToggle.Click+=(_,_)=> { _inputCollapsed=!_inputCollapsed; UpdateSearchLayout(); if(!_inputCollapsed) _text.Focus(); };
        _maximize.Click+=(_,_)=> { _maximized=!_maximized; if(_maximized) _inputCollapsed=true; UpdateSearchLayout(); SelectResult(); };
        _detailToggle.Click+=(_,_)=>ToggleDetail();
        // Zrušení je na konci řádku, aby jeho zobrazení během hledání neposouvalo volby.
        actions.Controls.AddRange([_inputToggle,_cancel]);
        Append(_queryHeader); Append(actions); Append(_text); Append(_shortCriteria); Append(_counts); Append(_split,fill:true);
        Append(paging); Append(_sortNote); Append(_status);
        _status.Visible=false;
        _status.TextChanged+=(_,_)=>_status.Visible=_status.Text.Length>0;
        Content.SizeChanged+=(_,_)=>_scopeText.MaximumSize=_counts.MaximumSize=_status.MaximumSize=
            _shortCriteria.MaximumSize=new(Math.Max(120,Content.Width-10),0);
        SizeChanged+=(_,_)=>
        {
            bool wasCollapsed=_split.Panel2Collapsed;
            UpdateSearchLayout();
            if(wasCollapsed!=_split.Panel2Collapsed) SelectResult();
        };
        _go.Click+=(_,_)=>StartSearch();
        _cancel.Click+=(_,_)=>_workCancel?.Cancel();
        // Další shody se dočtou při posunu na konec tabulky.
        GridPaging.LoadOnScroll(_grid,LoadMore);
        _text.TextChanged+=(_,_)=> { InputsChanged(save:false); ShowInputCount(); };
        _text.KeyDown+=(_,e)=> { if(e.KeyCode==Keys.Enter && (!_bulk.Checked || e.Control)) { e.SuppressKeyPress=true; StartSearch(); } };
        _mode.SelectedIndexChanged+=(_,_)=> { InputsChanged(); SetControls(); };
        _target.SelectedIndexChanged+=(_,_)=>InputsChanged();
        _normalize.CheckedChanged+=(_,_)=>InputsChanged();
        _case.CheckedChanged+=(_,_)=>InputsChanged();
        _interpreted.CheckedChanged+=(_,_)=>InputsChanged();
        _bulk.CheckedChanged+=(_,_)=>
        {
            _inputCollapsed=_maximized=false;
            _text.Multiline=_bulk.Checked;
            _text.ScrollBars=_bulk.Checked?ScrollBars.Vertical:ScrollBars.None;
            _text.Height=LogicalToDeviceUnits(_bulk.Checked?82:ControlTokens.Height);
            _text.PlaceholderText=_bulk.Checked?"Jeden identifikátor na řádek":"Hledaná hodnota nebo text";
            InputsChanged();
            SetControls();
            ShowInputCount();
            UpdateSearchLayout();
        };
        SetControls();
        UpdateSearchLayout();
    }

    private void UpdateSearchLayout()
    {
        bool bulk=_run is {Request.Bulk:true};
        bool compactSettings=bulk && _inputCollapsed && CompactSearch;
        _text.Visible=!_inputCollapsed;
        _queryHeader.Visible=!compactSettings;
        _shortCriteria.Visible=compactSettings;
        if(compactSettings) _shortCriteria.Text=$"{SelectedTarget.Title} · {_scopeText.Text}";
        _normalize.Visible=_bulk.Checked && !compactSettings;
        _case.Visible=_interpreted.Visible=!compactSettings;
        _inputToggle.Visible=_bulk.Checked;
        _inputToggle.Text=_inputCollapsed?"Zobrazit vstup":"Skrýt vstup";
        _maximize.Visible=bulk;
        _sortNote.Visible=_run!=null;
        _maximize.Text=_maximized?"Obnovit panely":"Jen shody";
        _split.ShowSecond(!_maximized && (!CompactSearch || _showCompactDetail));
        _detailToggle.Enabled=!_maximized;
        _detailToggle.Text=_split.Panel2Collapsed?"Zobrazit detail":"Skrýt detail";
        _bulkSplit.ShowBoth(bulk && !_maximized);
        if(_maximize.Parent?.Controls["SearchCopyBulk"] is Control copy) copy.Visible=bulk && !_maximized;
    }

    private bool CompactSearch => Width<LogicalToDeviceUnits(865) || Height<LogicalToDeviceUnits(640);

    internal void RefreshLayout() => UpdateSearchLayout();

    protected override bool ProcessCmdKey(ref Message message,Keys key)
    {
        if(key==(Keys.Control|Keys.F))
        {
            _inputCollapsed=false;
            UpdateSearchLayout();
            _text.Focus();
            return true;
        }
        if(key==Keys.Escape && _workCancel is { } cancel)
        {
            cancel.Cancel();
            return true;
        }
        return base.ProcessCmdKey(ref message,key);
    }

    public event EventHandler? PreferencesChanged;
    private MatchMode Mode=>_bulk.Checked?MatchMode.Exact:Value<MatchMode>(_mode);
    private Target SelectedTarget=>(_target.SelectedItem as Target) ?? new("Všechna dostupná pole");
    private static bool FullText(MatchMode mode)=>mode is MatchMode.Words or MatchMode.Phrase or MatchMode.WordPrefix;
    private bool Current(long revision)=>!_stopping && revision==_revision && !IsDisposed;

    public void ActivateView()
    {
        UpdateSearchLayout();
        if(_stopping || _operations.Scheduler==null || !_loading.IsCompleted) return;
        _loading=LoadMetadata();
    }

    public void DeactivateView()
    {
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
        _scopeText.Text=feeds is [var single]?$"{single.Name} · "+(ready==1?"s indexem":"bez indexu"):
            $"Feedy: {feeds.Length:N0} · s indexem: {ready:N0}";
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
        ExplorerUi.Running(_cancel,_workCancel!=null);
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
        InvalidateResults();
        return Task.WhenAll(_work,_loading,_detail.StopAsync());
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
