using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed record SearchPreferences(MatchMode Match, bool All, Guid[] Feeds, Guid[] Groups, Guid? Field,
    string[] Columns, bool HideDetail, int Split);

internal sealed partial class SearchSection
{
    private HashSet<string>? _preferredColumns;
    private Guid? _restoreField;

    public SearchPreferences Preferences() => new(Value<MatchMode>(_mode),_scope.All,_scope.Feeds??[],_scope.Groups??[],
        SelectedTarget.Field??_restoreField,ColumnKeys(),_split.Panel2Collapsed,_split.SplitterDistance);

    public void Restore(SearchPreferences? data)
    {
        if(data==null || _searchSettingsLoaded) return;
        _searchSettingsLoaded=true;
        _editingInputs=true;
        if(Enum.IsDefined(data.Match)) _mode.SelectedIndex=(int)data.Match;
        _scope=new((data.Feeds??[]).Take(4096).ToArray(),(data.Groups??[]).Take(4096).ToArray(),data.All);
        _preferredColumns=(data.Columns??[]).Take(ProductColumns.Length).ToHashSet(StringComparer.Ordinal);
        _restoreField=data.Field;
        _split.Panel2Collapsed=data.HideDetail;
        int minimum=_split.Panel1MinSize,maximum=_split.Width-_split.Panel2MinSize-_split.SplitterWidth;
        if(maximum>=minimum && data.Split>=minimum && data.Split<=maximum) _split.SplitterDistance=data.Split;
        UpdateTargets();
        UpdateScope();
        _editingInputs=false;
    }

    private void RestoreTarget()
    {
        if(_restoreField is not Guid id) return;
        var option=_target.Items.OfType<Target>().FirstOrDefault(t=>t.Field==id);
        if(option==null) return;
        _target.SelectedItem=option;
        _restoreField=null;
    }

    private string[] ColumnKeys()=>_preferredColumns?.ToArray() ??
        ProductColumns.Select(p=>p.Key).ToArray();

    private Task ChooseScope()
    {
        using var dialog=ExplorerUi.Dialog(this,"Rozsah vyhledávání",new(920,650));
        dialog.Name="SearchScopeDialog";
        var all=Check("SearchScopeAll","Všechny feedy v katalogu",_scope.All);
        var feeds=new CheckedListBox {Name="SearchScopeFeeds",Dock=DockStyle.Fill,CheckOnClick=true};
        var groups=new CheckedListBox {Name="SearchScopeGroups",Dock=DockStyle.Fill,CheckOnClick=true};
        foreach(var f in _library.Feeds.OrderBy(f=>f.Name))
            feeds.Items.Add(new Option<Guid>(f.Id,f.Name+(f.ActiveGeneration==null?" · bez indexu":" · aktivní index")), _scope.Feeds?.Contains(f.Id)==true);
        foreach(var g in _library.Groups.OrderBy(g=>g.Name))
            groups.Items.Add(new Option<Guid>(g.Id,g.Name),_scope.Groups?.Contains(g.Id)==true);
        var split=new SplitContainer {Dock=DockStyle.Fill,Size=new(880,474),SplitterDistance=486};
        split.Panel1.Controls.Add(ExplorerUi.Rows((ExplorerUi.Label("Feedy"),false),(feeds,true)));
        split.Panel2.Controls.Add(ExplorerUi.Rows((ExplorerUi.Label("Skupiny"),false),(groups,true)));
        var actions=ExplorerUi.Actions();
        Action(actions,"Použít rozsah","SearchApplyScope",127,()=>dialog.DialogResult=DialogResult.OK,true);
        Action(actions,"Označit feedy","SearchSelectAll",119,()=>{all.Checked=false; Set(feeds,true);});
        Action(actions,"Zrušit výběr","SearchClearScope",111,()=>{all.Checked=false; Set(feeds,false); Set(groups,false);});
        Action(actions,"Zavřít","SearchCloseScope",75,dialog.Close);
        all.CheckedChanged+=(_,_)=>split.Enabled=!all.Checked;
        split.Enabled=!all.Checked;
        dialog.Controls.Add(ExplorerUi.Rows((all,false),(split,true),(actions,false)));
        ExplorerUi.Theme(dialog,_dark);
        if(ShowOwned(dialog)==DialogResult.OK)
        {
            _scope=new(ids(feeds),ids(groups),all.Checked);
            InputsChanged(); UpdateScope();
        }
        return Task.CompletedTask;
        static Guid[] ids(CheckedListBox list)=>list.CheckedItems.Cast<Option<Guid>>().Select(i=>i.Value).ToArray();
        static void Set(CheckedListBox list,bool state)
        {
            list.BeginUpdate();
            for(int i=0;i<list.Items.Count;i++) list.SetItemChecked(i,state);
            list.EndUpdate();
        }
    }

    private sealed record CoverageRow(Guid Feed,string Name,string Coverage,string State,string Generation);

    private async Task ShowCoverage(CancellationToken token)
    {
        if(_operations.Scheduler is not { } scheduler || !TryFilter(out var filter)) return;
        var scope=_scope;
        bool trigram=Mode==MatchMode.Substring;
        var pinned=_run?.Session.Coverage;
        var data=await Task.Run(()=>
        {
            var library=scheduler.Catalog.ReadLibrary(token);
            var running=scheduler.Queue().Where(q=>q.State==UpdateState.Running).Select(q=>q.Feed).ToHashSet();
            if(pinned==null)
            {
                using var probe=scheduler.Catalog.OpenSearch(scope,filter,trigram);
                return Present(probe.Coverage,library,running);
            }
            return Present(pinned,library,running);
        },token);
        token.ThrowIfCancellationRequested();
        using var dialog=ExplorerUi.Dialog(this,"Pokrytí indexů",new(945,518));
        dialog.Name="SearchCoverageDialog";
        var table=new ExplorerGrid<CoverageRow>("SearchCoverageRows","Rozsah a stav indexů",r=>r.Feed,
        [
            new("Feed",231,r=>r.Name),new("Vyhledávání",245,r=>r.Coverage),new("Stav feedu",245,r=>r.State),
            new("Generace",110,r=>r.Generation)
        ]) {MultiSelect=false};
        table.SetRows(data);
        var actions=ExplorerUi.Actions();
        Action(actions,"Zavřít","SearchCoverageClose",76,dialog.Close);
        dialog.Controls.Add(ExplorerUi.Rows((table,true),(actions,false)));
        ExplorerUi.Theme(dialog,_dark);
        table.UseTheme(_dark);
        ShowOwned(dialog);

        static CoverageRow[] Present(IReadOnlyList<SearchCoverage> coverage,FeedLibrary lib,HashSet<Guid> running)
        {
            var lookup=lib.Feeds.ToDictionary(f=>f.Id);
            return coverage.Select(c=>
            {
                var feed=lookup.GetValueOrDefault(c.Feed);
                var status=new List<string>();
                if(running.Contains(c.Feed)) status.Add("Probíhá aktualizace");
                if(feed?.State==UpdateState.Review) status.Add("Čeká na kontrolu");
                if(feed?.Snapshot?.Hash is string hash && c.Identity is { } identity && identity.Hash!=hash)
                    status.Add("Snapshot je novější");
                return new CoverageRow(c.Feed,feed?.Name??ShortId(c.Feed),SearchPresentation.Coverage(c.Kind),
                    string.Join(" · ",status),c.Identity is { } g?ShortId(g.GenerationId):"—");
            }).OrderBy(r=>r.Name).ToArray();
        }
    }

    private async Task ChoosePath(CancellationToken token)
    {
        if(_operations.Scheduler is not { } scheduler) return;
        var scope=_scope;
        using var navigation=await Task.Run(()=>scheduler.Catalog.OpenNavigation(scope,TimeSpan.FromMinutes(2)),token);
        token.ThrowIfCancellationRequested();
        using var dialog=ExplorerUi.Dialog(this,"Strukturální cesta",new(900,590));
        dialog.Name="SearchPathDialog";
        var group=ExplorerUi.Choice("SearchPathFeed","Feed a generace cesty");
        var names=_library.Feeds.ToDictionary(f=>f.Id,f=>f.Name);
        group.Items.AddRange(navigation.Generations.Select(g=>new Option<GenerationIdentity>(g,names.GetValueOrDefault(g.FeedId,ShortId(g.FeedId)))).ToArray());
        var paths=new ListBox {Name="SearchPathRows",Dock=DockStyle.Fill,HorizontalScrollbar=true};
        var value=ExplorerUi.TextBox("SearchCanonicalPath",_path,16384);
        value.Dock=DockStyle.Fill;
        value.PlaceholderText="Kanonická cesta pro pokročilý výběr";
        var actions=ExplorerUi.Actions();
        var next=MappingButton("Další cesty","SearchPathMore",103);
        actions.Controls.Add(next);
        Action(actions,"Použít cestu","SearchPathApply",113,()=>
        {
            if(value.Text.StartsWith("/Element:",StringComparison.Ordinal)) dialog.DialogResult=DialogResult.OK;
        },true);
        Action(actions,"Zavřít","SearchPathClose",77,dialog.Close);
        dialog.Controls.Add(ExplorerUi.Rows((group,false),(paths,true),(value,false),(actions,false)));
        var work=Task.CompletedTask;
        int after=0;
        bool busy=false;
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(token);
        void Load(bool reset)
        {
            if(busy || group.SelectedItem is not Option<GenerationIdentity> selected) return;
            if(reset) { after=0; paths.Items.Clear(); }
            busy=true; group.Enabled=next.Enabled=false;
            work=Page();
            async Task Page()
            {
                try
                {
                    var items=await Task.Run(()=>navigation.Structure(selected.Value.GenerationId,after,100,stop.Token),stop.Token);
                    if(dialog.IsDisposed || stop.IsCancellationRequested) return;
                    if(items.Count>0) after=items[^1].PathId;
                    paths.Items.Clear();
                    paths.Items.AddRange(items.Where(p=>p.Statistics.Path.Kind is NodeKind.Element or NodeKind.Attribute or NodeKind.Text or NodeKind.CData)
                        .Select(p=>new Option<string>(p.Statistics.Path.Canonical,SearchPresentation.ExpandedPath(p.Statistics.Path.Canonical))).ToArray());
                    next.Enabled=items.Count>0;
                }
                catch(OperationCanceledException) { }
                catch(Exception error) { if(!dialog.IsDisposed) dialog.Text=SearchPresentation.Error(error); }
                finally { busy=false; if(!dialog.IsDisposed) group.Enabled=true; }
            }
        }
        group.SelectedIndexChanged+=(_,_)=>Load(true);
        next.Click+=(_,_)=>Load(false);
        paths.SelectedIndexChanged+=(_,_)=> { if(paths.SelectedItem is Option<string> item) value.Text=item.Value; };
        dialog.Shown+=(_,_)=> { if(group.Items.Count>0) group.SelectedIndex=0; };
        ExplorerUi.Theme(dialog,_dark);
        var result=ShowOwned(dialog);
        stop.Cancel();
        await work;
        if(result==DialogResult.OK && !token.IsCancellationRequested)
        {
            _path=value.Text;
            _target.SelectedItem=_target.Items.OfType<Target>().First(t=>t.Structural);
            InputsChanged();
            _status.Text=SearchPresentation.ExpandedPath(_path);
        }
    }

    private Task ChooseColumns()
    {
        using var dialog=ExplorerUi.Dialog(this,"Viditelné sloupce",new(540,460));
        var list=new CheckedListBox {Dock=DockStyle.Fill,CheckOnClick=true};
        for(int i=0;i<ProductColumns.Length;i++)
            if(_columns.ContainsKey(ProductColumns[i].Key))
                list.Items.Add(new Option<int>(i+1,ProductColumns[i].Title),_grid.Columns[i+1].Visible);
        var actions=ExplorerUi.Actions();
        Action(actions,"Použít","SearchApplyColumns",82,()=>dialog.DialogResult=DialogResult.OK,true);
        Action(actions,"Zavřít","SearchCloseColumns",77,dialog.Close);
        dialog.Controls.Add(ExplorerUi.Rows((ExplorerUi.Label("Výchozí sloupce používají aktivní definice sémantických polí."),false),(list,true),(actions,false)));
        ExplorerUi.Theme(dialog,_dark);
        if(ShowOwned(dialog)==DialogResult.OK)
        {
            foreach(var item in list.Items.Cast<Option<int>>()) _grid.Columns[item.Value].Visible=list.CheckedItems.Contains(item);
            _preferredColumns=ProductColumns.Where((_,i)=>_grid.Columns[i+1].Visible).Select(p=>p.Key).ToHashSet(StringComparer.Ordinal);
            if(_run!=null) { InvalidateResults(); _status.Text="Pro načtení hodnot vybraných sloupců spusťte nové vyhledávání."; }
            PreferencesChanged?.Invoke(this,EventArgs.Empty);
        }
        return Task.CompletedTask;
    }

    private void ToggleDetail()
    {
        _split.Panel2Collapsed=!_split.Panel2Collapsed;
        SelectResult();
        PreferencesChanged?.Invoke(this,EventArgs.Empty);
    }

    private async Task Expand()
    {
        if(_run is not { } run || SelectedResults().FirstOrDefault() is not { } row) return;
        using var dialog=ExplorerUi.Dialog(this,"Detail záznamu",new(1050,725));
        dialog.Name="SearchRecordWindow";
        using var pane=new SearchRecordPane(_operations,_lifetime,(identity,path,occurrence)=>
        {
            dialog.Close();
            _openViewer(identity,path,occurrence);
        },expanded:true) {Dock=DockStyle.Fill};
        var actions=ExplorerUi.Actions();
        Action(actions,"Zavřít","SearchCloseWindow",75,dialog.Close);
        dialog.Controls.Add(ExplorerUi.Rows((pane,true),(actions,false)));
        ExplorerUi.Theme(dialog,_dark);
        pane.UseTheme(_dark);
        pane.ShowRecord(run.Session,row.Hit,row.Feed,_schema,_library);
        try { ShowOwned(dialog); }
        finally { await pane.StopAsync(); }
    }

    private DialogResult ShowOwned(Form dialog)
    {
        _expanded=dialog;
        try { return dialog.ShowDialog(this); }
        finally { _expanded=null; }
    }

    private async Task CopyCell(CancellationToken token)
    {
        if(_grid.CurrentCell is not { } cell || !_grid.TryItemAt(cell.RowIndex,out var row)) return;
        string value=cell.Value?.ToString()??"";
        if(cell.ColumnIndex==_grid.Columns.Count-1 && _run!=null)
        {
            var session=_run.Session;
            value=row.Hit.ValueOmitted?await Task.Run(()=>session.ReadValue(row.Hit.Identity,row.Hit.Ordinal,row.Hit.ValueId,token),token):row.Hit.Value;
        }
        token.ThrowIfCancellationRequested();
        if(value.StartsWith(ViewerPresentation.TruncatedMark.Trim(),StringComparison.Ordinal) &&
            !Confirm(this,"Hodnota byla v tabulkové projekci vynechána. Zkopírovat označení neúplnosti?","Kopírování")) return;
        SearchPresentation.Copy(value);
    }

    private ResultRow[] SelectedResults()
    {
        if(_grid.SelectionMode!=DataGridViewSelectionMode.CellSelect) return _grid.SelectedItems.ToArray();
        if(_grid.CurrentCell is { } cell && _grid.TryItemAt(cell.RowIndex,out var current))
            return [current,.._grid.SelectedCells.Cast<DataGridViewCell>().Select(c=>c.RowIndex).Distinct()
                .Where(row=>row!=cell.RowIndex).Select(row=>_grid.TryItemAt(row,out var value)?value:null).OfType<ResultRow>()];
        return [];
    }

    private void ToggleCellSelection()
    {
        _grid.ClearSelection();
        _grid.SelectionMode=_grid.SelectionMode==DataGridViewSelectionMode.FullRowSelect
            ?DataGridViewSelectionMode.CellSelect:DataGridViewSelectionMode.FullRowSelect;
        _status.Text=_grid.SelectionMode==DataGridViewSelectionMode.CellSelect?"Výběr jednotlivých buněk.":"Výběr řádků.";
    }

    private void CopyCells()
    {
        var cells=_grid.SelectedCells.Cast<DataGridViewCell>().Where(c=>c.Visible).Take(1000).ToArray();
        CopyTable(cells.GroupBy(c=>c.RowIndex).OrderBy(g=>g.Key).Select(g=>
            _grid.TryItemAt(g.Key,out var row)?g.OrderBy(c=>_grid.Columns[c.ColumnIndex].DisplayIndex)
                .Select(c=>ResultCell(row,c.ColumnIndex)):[]),
            cells.Length<_grid.SelectedCells.Count || SelectedResults().Any(r=>r.Partial));
    }

    private void CopyRows(IEnumerable<ResultRow> rows)
    {
        var selected=rows.Take(100).ToArray();
        CopyTable(selected.Select(r=>_grid.Columns.Cast<DataGridViewColumn>().Where(c=>c.Visible)
            .OrderBy(c=>c.DisplayIndex).Select(c=>ResultCell(r,c.Index))),selected.Any(r=>r.Partial));
    }

    private string ResultCell(ResultRow row,int i)=>i==0?row.Feed:i<=ProductColumns.Length?
        row.Values.GetValueOrDefault(ProductColumns[i-1].Key,"—"):i==_grid.Columns.Count-1?row.Hit.ValueOmitted?ViewerPresentation.TruncatedMark:row.Hit.Value:row.Matched;

    private void CopyIdentifiers(IEnumerable<ResultRow> rows)
    {
        var selected=rows.Take(100).ToArray();
        CopyTable(selected.Select(r=>new[] {r.Values.GetValueOrDefault("gtin",r.Values.GetValueOrDefault("sku",r.Values.GetValueOrDefault("mpn","")))}),
            selected.Any(r=>r.Partial));
    }

    private void CopyBulk()
    {
        var items=_run?.Bulk.Take(1000).ToArray()??[];
        CopyTable(items.Select(r=>new[]{r.Line.ToString(),r.Original,r.State,BulkCount(r,r.Match?.UniqueRecords),BulkCount(r,r.Match?.Feeds)}),
            items.Any(r=>r.Match?.ScopeComplete!=true) || _run?.Bulk.Length>items.Length);
    }

    private void CopyTable(IEnumerable<IEnumerable<string>> contents,bool limited)
    {
        if(limited && !Confirm(this,"Výběr může obsahovat neúplné hodnoty nebo má omezený počet řádků. Zkopírovat označený výsledek?",
            "Kopírování")) return;
        try
        {
            SearchPresentation.Copy(SearchPresentation.Tsv(contents));
            _status.Text="Zkopírováno jako text. Formát při vložení určuje cílová aplikace.";
        }
        catch(InvalidDataException error) { _status.Text=error.Message; }
        catch(Exception error) when(error is System.Runtime.InteropServices.ExternalException or ArgumentException)
        { _status.Text=SearchPresentation.Error(error); }
    }
}
