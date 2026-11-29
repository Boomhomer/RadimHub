using RadimHub.XmlFeeds;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class SearchSection
{
    private sealed class SearchRun(IndexSearch session,Request request)
    {
        public IndexSearch Session {get;}=session;
        public Request Request {get;}=request;
        public List<IndexSearch.SearchPages>? Pages {get;set;}
        public SearchEnd PageEnd {get;set;}
        public HashSet<SearchRecord> Records {get;}=[];
        public int Hits {get;set;}
        public int CountedPages {get;set;}
        public BulkRow[] Bulk {get;set;}=[];
        public string? Diagnostic {get;set;}
        public bool Newer {get;set;}
    }
    private sealed record SearchPage(ResultRow[] Rows,IndexSearch.SearchPages Continuation);
    private static readonly TimeSpan Lease=TimeSpan.FromMinutes(3);
    private Task _queuedBulkSelection=Task.CompletedTask;

    private void StartSearch()
    {
        if(_stopping || _operations.Scheduler==null) return;
        if(!TryFilter(out var filter)) return;
        string input=_text.Text;
        var target=SelectedTarget;
        if(_bulk.Checked && (target.Field==null || !target.Text))
        {
            _status.Text="Pro hromadné hledání vyberte textové sémantické pole.";
            return;
        }
        if(_bulk.Checked ? input.Length==0 || LineCount(input)>10000 || input.Length>4_000_000 :
            input.Length is 0 or >2048 || input.Contains('\0') || Mode!=MatchMode.Exact && string.IsNullOrWhiteSpace(input))
        {
            _status.Text=_bulk.Checked?"Vložte nejvýše 10 000 vstupů a 4 000 000 znaků.":"Zadejte hledanou hodnotu do 2 048 znaků.";
            return;
        }
        var request=new Request(input,_bulk.Checked,_normalize.Checked,Mode,_case.Checked&& !FullText(Mode),filter,_scope,VisibleFields());
        InvalidateResults();
        var prior=_work;
        long revision=_revision;
        var source=CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _workCancel=source;
        SetControls();
        _status.Text="Prohledávám připnuté generace…";
        var names=_library.Feeds.ToDictionary(f=>f.Id,f=>f.Name);
        var fields=_columns.ToDictionary();
        var fieldNames=_schema.Fields.ToDictionary(f=>f.Id,f=>f.Name);
        _work=Work();
        async Task Work()
        {
            SearchRun? owned=null;
            try
            {
                await prior;
                source.Token.ThrowIfCancellationRequested();
                var opened=await _operations.Run("vyhledávání v XML indexech",(scheduler,ct)=>
                    Task.FromResult(OpenQuery(scheduler.Catalog,request,names,fields,fieldNames,ct)),source.Token,SearchPresentation.Error);
                owned=opened.Run;
                if(!Current(revision)) return;
                _run=owned; owned=null;
                _page=0;
                _status.Text="";
                _bulkPanel.Visible=request.Bulk;
                if(request.Bulk)
                {
                    _bulkGrid.SetRows(_run.Bulk);
                    _counts.Text=$"{_run.Bulk.Length:N0} vstupů · {_run.Bulk.Count(b=>b.Match is {Evaluated:true}):N0} ověřeno v dostupném rozsahu · {CoverageText(_run)}";
                    _status.Text=_run.Diagnostic switch
                    {
                        "NoUsableIndex"=>"Rozsah nemá použitelný index. Úplné ověření vstupů není dostupné.",
                        "Canceled"=>"Hromadný dotaz byl zrušen. Dokončené položky zůstávají zobrazené.",
                        "Timeout"=>"Hromadný dotaz dosáhl časového limitu.",
                        "DatabaseError"=>"Hromadný dotaz byl přerušen chybou databáze.",
                        _=>"Vyberte vstup pro zobrazení jednotlivých shod."
                    };
                }
                else if(opened.First!=null) PresentPage(_run,opened.First,0);
            }
            catch(OperationCanceledException) { if(Current(revision)) _status.Text="Dotaz byl zrušen."; }
            catch(InvalidOperationException error) { if(Current(revision)) _status.Text=error.Message; }
            catch(Exception error) { if(Current(revision)) _status.Text=SearchPresentation.Error(error); }
            finally
            {
                if(owned!=null) await Task.Run(owned.Session.Dispose);
                if(ReferenceEquals(_workCancel,source)) { _workCancel=null; if(!_stopping) SetControls(); }
                source.Dispose();
            }
        }
    }

    private bool TryFilter(out ValueFilter filter)
    {
        var target=SelectedTarget;
        filter=new(target.Field is Guid field?[field]:null,target.Category is string category?[category]:null,
            target.Structural && _path!=null?[_path]:null,_interpreted.Checked);
        if(!target.Structural || _path!=null) return true;
        _status.Text="Vyberte strukturální cestu XML.";
        return false;
    }

    private static (SearchRun Run,SearchPage? First) OpenQuery(FeedCatalog catalog,Request request,Dictionary<Guid,string> names,
        Dictionary<string,Guid> columns,Dictionary<Guid,string> labels,CancellationToken token)
    {
        var pinned=catalog.OpenSearch(request.Scope,request.Filter,request.Mode==MatchMode.Substring,Lease);
        try
        {
            var run=new SearchRun(pinned,request);
            if(!request.Bulk)
            {
                var first=pinned.Query(request.Input,new(request.Mode,request.Case,PageSize:40,Maximum:10000));
                run.Pages=[first];
                return (run,ReadPage(run,first,names,columns,labels,token));
            }
            var rows=request.Input.Replace("\r\n","\n",StringComparison.Ordinal).Replace('\r','\n').Split('\n');
            var inputs=rows.Select((line,i)=>
            {
                string value=request.Trim?line.Trim():line;
                return new BulkRow(Guid.NewGuid(),i+1,line,
                    string.IsNullOrWhiteSpace(value) || value.Length>2048 || value.Any(char.IsControl)?null:value,null);
            }).ToArray();
            var unique=inputs.Select(i=>i.Input).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
            if(pinned.Generations.Count==0)
            {
                run.Bulk=inputs;
                run.Diagnostic="NoUsableIndex";
                return (run,null);
            }
            var results=pinned.Bulk(unique,request.Case,cancellation:token);
            var byValue=results.Items.ToDictionary(r=>r.Input,StringComparer.Ordinal);
            run.Bulk=inputs.Select(i=>i.Input!=null?i with {Match=byValue.GetValueOrDefault(i.Input),Interruption=results.Diagnostic}:i).ToArray();
            run.Diagnostic=results.Diagnostic;
            return (run,null);
        }
        catch { pinned.Dispose(); throw; }
    }

    private static SearchPage ReadPage(SearchRun run,IndexSearch.SearchPages start,Dictionary<Guid,string> names,
        Dictionary<string,Guid> columns,Dictionary<Guid,string> labels,CancellationToken cancellation)
    {
        var cursor=start.Fork();
        var hits=cursor.Next(cancellation);
        var keys=hits.Select(h=>new SearchRecord(h.Identity,h.Ordinal)).Distinct().ToArray();
        var values=run.Session.Project(keys,run.Request.Fields,cancellation).Rows.ToLookup(v=>v.Record);
        var machineKeys=columns.ToDictionary(k=>k.Value,k=>k.Key);
        return new(hits.Select(hit=>
        {
            var record=new SearchRecord(hit.Identity,hit.Ordinal);
            var projection=values[record];
            var available=projection.ToDictionary(v=>machineKeys[v.Field!.Value],v=>v.Omitted?ViewerPresentation.TruncatedMark.Trim():v.Text??"—");
            string matched=hit.Field is Guid field && labels.TryGetValue(field,out string? name)?name:
                hit.PathOmitted?"[Cesta vynechána]":SearchPresentation.ExpandedPath(hit.Path);
            return new ResultRow(Guid.NewGuid(),hit,names.GetValueOrDefault(hit.Identity.FeedId,ShortId(hit.Identity.FeedId)),
                matched,available,hit.ValueOmitted || hit.PathOmitted || projection.Any(v=>v.Omitted));
        }).ToArray(),cursor);
    }

    private void PresentPage(SearchRun run,SearchPage page,int index)
    {
        _page=index;
        var pages=run.Pages!;
        if(index==run.CountedPages)
        {
            run.CountedPages++;
            run.Hits+=page.Rows.Length;
            foreach(var row in page.Rows) run.Records.Add(row.Record);
            if(page.Continuation.End==SearchEnd.More) pages.Add(page.Continuation);
        }
        run.PageEnd=page.Continuation.End;
        _rows=page.Rows;
        _grid.SetRows(_rows);
        _= _detail.Clear();
        if(_rows.Length>0)
        {
            if(_grid.SelectionMode==DataGridViewSelectionMode.CellSelect) _grid.CurrentCell=_grid[0,0];
            else _grid.SelectId(_rows[0].Id);
        }
        SelectResult();
        string state=page.Continuation.End switch
        {
            SearchEnd.Maximum=>"· dosažen limit výsledků",
            SearchEnd.More=>"· další výsledky",
            _ when run.Session.Generations.Count==0=>"· Žádný použitelný index",
            _=>run.Records.Count==0 ? (run.Session.MissingIndexes.Count==0?"· Bez shody":"· Bez shody v prohledané části") :
                $"· {run.Records.Count:N0} záznamů v prohledané části"
        };
        _counts.Text=(run.Request.Bulk?$"{run.Bulk.Length:N0} vstupů · ":"")+
            $"Strana {index+1:N0} · {run.Hits:N0} načtených shod hodnot {state} · {CoverageText(run)}";
        _status.Text=run.Newer?"Některé feedy mají novější generaci. Nový dotaz ji použije.":"Řazení záhlavím platí pro aktuální stránku.";
        SetControls();
    }

    private static string CoverageText(SearchRun run)=>$"{run.Session.Generations.Count}/{run.Session.Coverage.Count} prohledáno · " +
        (run.Session.MissingIndexes.Count==0?"úplné pokrytí":$"neúplné pokrytí {run.Session.MissingIndexes.Count} feedů");

    private void ChangePage(int delta)
    {
        if(_run is { Pages:{ } pages } run && _page+delta>=0 && _page+delta<pages.Count)
            LoadPage(run,_page+delta);
    }

    private void LoadPage(SearchRun run,int index)
    {
        var cursor=run.Pages![index];
        var names=_library.Feeds.ToDictionary(f=>f.Id,f=>f.Name);
        var columns=_columns.ToDictionary();
        var labels=_schema.Fields.ToDictionary(f=>f.Id,f=>f.Name);
        Begin(async token=>
        {
            var page=await Task.Run(()=>ReadPage(run,cursor,names,columns,labels,token),token);
            token.ThrowIfCancellationRequested();
            if(ReferenceEquals(run,_run)) PresentPage(run,page,index);
        });
    }

    private void PickBulk()
    {
        if(_run is not {Request.Bulk:true} run) return;
        if(!_work.IsCompleted)
        {
            if(_bulkGrid.SelectedItems.Count==0) return;
            _workCancel?.Cancel();
            _grid.SetRows(_rows=[]);
            _= _detail.Clear();
            if(_queuedBulkSelection.IsCompleted) _queuedBulkSelection=AfterPage(_work);
            return;
        }
        if(_bulkGrid.SelectedItems.FirstOrDefault() is not {Input:string input,Match.Evaluated:true})
        {
            _grid.SetRows(_rows=[]); _= _detail.Clear(); run.Pages=null; SetControls();
            return;
        }
        run.Pages=[run.Session.Query(input,new(MatchMode.Exact,run.Request.Case,PageSize:40,Maximum:10000))];
        run.Records.Clear(); run.Hits=0; run.CountedPages=0; _page=0;
        LoadPage(run,0);

        async Task AfterPage(Task earlier)
        {
            await earlier;
            if(!_stopping && ReferenceEquals(run,_run)) PickBulk();
        }
    }

    private async Task Renew(CancellationToken cancellation)
    {
        if(_run is not { } run) return;
        try
        {
            bool newer=await Task.Run(()=>
            {
                run.Session.Renew(Lease);
                return run.Session.HasNewerGenerations(cancellation);
            },cancellation);
            if(!ReferenceEquals(run,_run) || cancellation.IsCancellationRequested) return;
            run.Newer=newer;
            if(newer) _status.Text="Některé feedy mají novější generaci. Spusťte nové hledání pro aktuální data.";
        }
        catch(InvalidOperationException e) when(e.Message=="SearchExpiredRepeatSearch")
        {
            if(ReferenceEquals(run,_run)) InvalidateResults();
            _status.Text=SearchPresentation.Error(e);
        }
    }

    private void Begin(Func<Task> action)=>Begin(_=>action());

    private void Begin(Func<CancellationToken,Task> action)
    {
        if(_stopping || !_work.IsCompleted) return;
        var source=CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        long revision=_revision;
        _workCancel=source;
        SetControls();
        _work=Perform();
        async Task Perform()
        {
            await Task.Yield();
            try { await action(source.Token); }
            catch(OperationCanceledException) { if(Current(revision)) _status.Text="Operace byla zrušena."; }
            catch(InvalidOperationException error) when(error.Message=="SearchExpiredRepeatSearch")
            {
                if(Current(revision)) { InvalidateResults(); _status.Text=SearchPresentation.Error(error); }
            }
            catch(Exception error) { if(Current(revision)) _status.Text=SearchPresentation.Error(error); }
            finally
            {
                if(ReferenceEquals(_workCancel,source)) { _workCancel=null; if(!_stopping) SetControls(); }
                source.Dispose();
            }
        }
    }

    private void InvalidateResults()
    {
        _revision++;
        _workCancel?.Cancel();
        _workCancel=null;
        var run=_run;
        _run=null;
        var previous=_work;
        var clear=_detail.Clear();
        _work=Release();
        _grid.SetRows(_rows=[]); _bulkGrid.SetRows([]);
        _bulkPanel.Visible=false;
        _counts.Text="";
        SetControls();
        async Task Release()
        {
            try { await Task.WhenAll(previous,clear); }
            finally { if(run!=null) await Task.Run(run.Session.Dispose); }
        }
    }
}
