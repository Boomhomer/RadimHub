using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class SearchSection
{
    private sealed class SearchRun(IndexSearch session,Request request)
    {
        public CancellationTokenSource PinStop {get;}=new();
        public Task PinWork {get;set;}=Task.CompletedTask;
        public IndexSearch Session {get;}=session;
        public Request Request {get;}=request;
        public List<IndexSearch.SearchPages>? Pages {get;set;}
        public SearchEnd PageEnd {get;set;}
        public HashSet<SearchRecord> Records {get;}=[];
        public Dictionary<GenerationIdentity,HashSet<Guid>> NumericFields {get;}=[];
        public int Hits {get;set;}
        public BulkRow[] Bulk {get;set;}=[];
        public string? Diagnostic {get;set;}
        public bool Newer {get;set;}

        public async Task Release()
        {
            PinStop.Cancel();
            try { await PinWork.ConfigureAwait(false); }
            finally
            {
                PinStop.Dispose();
                await Task.Run(Session.Dispose).ConfigureAwait(false);
            }
        }
    }
    private enum PinNotice { NewerGeneration, RenewalInterrupted, Expired }
    private sealed record SearchPage(ResultRow[] Rows,IndexSearch.SearchPages Continuation);
    private static readonly TimeSpan Lease=TimeSpan.FromMinutes(3);
    private TimeSpan _pinInterval=TimeSpan.FromSeconds(30);
    private Func<IndexSearch,TimeSpan,CancellationToken,bool> _renewPins=(search,lease,token)=>search.TryRenew(lease,token);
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
        _status.Text="Prohledávám indexy feedů…";
        var names=_library.Feeds.ToDictionary(f=>f.Id,f=>f.Name);
        var fields=_columns.ToDictionary();
        var fieldNames=_schema.Fields.ToDictionary(f=>f.Id,f=>f.Name);
        var progress=new Progress<(SearchRun Run,PinNotice Notice)>(change=>ReportPins(change.Run,change.Notice));
        var interval=_pinInterval;
        var renew=_renewPins;
        _work=Work();
        async Task Work()
        {
            SearchRun? owned=null;
            try
            {
                await prior;
                source.Token.ThrowIfCancellationRequested();
                var opened=await _operations.Run("vyhledávání v XML indexech",(scheduler,ct)=>
                    OpenQuery(scheduler.Catalog,request,names,fields,fieldNames,interval,renew,progress,ct),source.Token,SearchPresentation.Error);
                owned=opened.Run;
                if(!Current(revision)) return;
                if(owned.PinWork.IsCompleted || owned.Session.LeaseExpired)
                    throw new InvalidOperationException(SearchPresentation.Expired);
                _run=owned; owned=null;
                _status.Text="";
                _inputCollapsed=request.Bulk;
                UpdateSearchLayout();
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
                        FeedCatalog.ValuesOmitted=>"Hromadný dotaz zahrnuje pole s vynechanými hodnotami. Vstupy bez shody zůstávají neověřené.",
                        _=>"Vyberte vstup pro zobrazení jednotlivých shod."
                    };
                }
                else if(opened.First!=null) PresentPage(_run,opened.First,false);
            }
            catch(OperationCanceledException) { if(Current(revision)) _status.Text="Dotaz byl zrušen."; }
            catch(InvalidOperationException error) { if(Current(revision)) _status.Text=error.Message; }
            catch(Exception error) { if(Current(revision)) _status.Text=SearchPresentation.Error(error); }
            finally
            {
                if(owned!=null) await owned.Release();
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

    private static async Task<(SearchRun Run,SearchPage? First)> OpenQuery(FeedCatalog catalog,Request request,Dictionary<Guid,string> names,
        Dictionary<string,Guid> columns,Dictionary<Guid,string> labels,TimeSpan interval,
        Func<IndexSearch,TimeSpan,CancellationToken,bool> renew,IProgress<(SearchRun,PinNotice)> progress,CancellationToken token)
    {
        var pinned=catalog.OpenSearch(request.Scope,request.Filter,request.Mode==MatchMode.Substring,Lease,token);
        var run=new SearchRun(pinned,request);
        run.PinWork=KeepPins(run,interval,renew,progress);
        try
        {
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
        catch { await run.Release().ConfigureAwait(false); throw; }
    }

    private static SearchPage ReadPage(SearchRun run,IndexSearch.SearchPages start,Dictionary<Guid,string> names,
        Dictionary<string,Guid> columns,Dictionary<Guid,string> labels,CancellationToken cancellation)
    {
        var cursor=start.Fork();
        var hits=cursor.Next(cancellation);
        var keys=hits.Select(h=>new SearchRecord(h.Identity,h.Ordinal)).Distinct().ToArray();
        var page=run.Session.Project(keys,run.Request.Fields,cancellation);
        var values=page.Rows.ToLookup(v=>v.Record);
        var omissions=page.Omissions.Where(o=>o.Field==o.Owner).ToLookup(o=>o.Record);
        var machineKeys=columns.ToDictionary(k=>k.Value,k=>k.Key);
        return new(hits.Select(hit=>
        {
            var record=new SearchRecord(hit.Identity,hit.Ordinal);
            var projection=values[record];
            var available=projection.GroupBy(v=>machineKeys[v.Field!.Value]).ToDictionary(g=>g.Key,
                g=>g.Select(v=>v.Omitted?ViewerPresentation.TruncatedMark.Trim():v.Text??"—").ToArray());
            var omitted=omissions[record].ToDictionary(v=>machineKeys[v.Field],v=>v.Evidence);
            string matched=hit.Field is Guid field && labels.TryGetValue(field,out string? name)?name:
                hit.PathOmitted?"[Cesta vynechána]":SearchPresentation.ExpandedPath(hit.Path);
            var numbers=projection.Where(v=>v.Interpreted && !v.Omitted && IsNumber(v.Field) &&
                available[machineKeys[v.Field!.Value]].Length==1 && !omitted.ContainsKey(machineKeys[v.Field.Value]))
                .Select(v=>machineKeys[v.Field!.Value]).ToHashSet();
            return new ResultRow(Guid.NewGuid(),hit,names.GetValueOrDefault(hit.Identity.FeedId,ShortId(hit.Identity.FeedId)),
                matched,available,numbers,projection.Where(v=>v.Omitted).Select(v=>machineKeys[v.Field!.Value]).ToHashSet(),
                omitted,run.Request.Filter.Interpreted && !hit.ValueOmitted && IsNumber(hit.Field));

            bool IsNumber(Guid? id)
            {
                if(id is not Guid fieldId) return false;
                if(!run.NumericFields.TryGetValue(hit.Identity,out var numeric))
                {
                    var mapping=run.Session.Origin(hit.Identity,cancellation).Revision;
                    numeric=mapping?.Plan.Fields.Where(f=>f.Type==Interpretation.Number).Select(f=>f.FieldId).ToHashSet()??[];
                    run.NumericFields.Add(hit.Identity,numeric);
                }
                return numeric.Contains(fieldId);
            }
        }).ToArray(),cursor);
    }

    /// <summary>Zobrazí první stránku shod, nebo při posunu připojí další.</summary>
    private void PresentPage(SearchRun run,SearchPage page,bool append)
    {
        run.Hits+=page.Rows.Length;
        foreach(var row in page.Rows) run.Records.Add(row.Record);
        if(page.Continuation.End==SearchEnd.More) run.Pages!.Add(page.Continuation);
        run.PageEnd=page.Continuation.End;
        if(append)
        {
            _rows=[.._rows,..page.Rows];
            _grid.AppendRows(page.Rows);
        }
        else
        {
            _rows=page.Rows;
            _grid.SetRows(_rows);
            _= _detail.Clear();
            if(_rows.Length>0)
            {
                if(_grid.SelectionMode==DataGridViewSelectionMode.CellSelect) _grid.CurrentCell=_grid[0,0];
                else _grid.SelectId(_rows[0].Id);
            }
            SelectResult();
        }
        string state=page.Continuation.End switch
        {
            SearchEnd.Maximum=>"· dosažen limit výsledků",
            SearchEnd.More=>"· další se načtou při posunu",
            _ when run.Session.Generations.Count==0=>"· Žádný použitelný index",
            _=>run.Records.Count==0 ? (run.Session.MissingIndexes.Count==0 && !run.Session.HasOmissions?"· Bez shody":"· Bez shody v prohledané části") :
                $"· záznamy v prohledané části: {run.Records.Count:N0}"
        };
        _counts.Text=(run.Request.Bulk?$"{run.Bulk.Length:N0} vstupů · ":"")+
            $"Načtené shody hodnot: {run.Hits:N0} {state} · {CoverageText(run)}";
        _status.Text=run.Newer?"Některé feedy mají novější generaci. Nový dotaz ji použije.":"";
        SetControls();
    }

    private static string CoverageText(SearchRun run)=>$"prohledané feedy: {run.Session.Generations.Count} z {run.Session.Coverage.Count} · " +
        (run.Session.MissingIndexes.Count==0?(run.Session.HasOmissions?"neúplné hodnoty":"úplné pokrytí"):
            $"neúplné pokrytí, bez indexu: {run.Session.MissingIndexes.Count}"+(run.Session.HasOmissions?" · vynechané hodnoty":""));

    /// <summary>Při posunu na konec výsledků připojí další stránku shod.</summary>
    private void LoadMore()
    {
        if(_run is {Pages:{Count:>0}, PageEnd:SearchEnd.More} run && _work.IsCompleted && !_stopping)
            LoadPage(run,true);
    }

    private void LoadPage(SearchRun run,bool append)
    {
        var cursor=append?run.Pages![^1]:run.Pages![0];
        var names=_library.Feeds.ToDictionary(f=>f.Id,f=>f.Name);
        var columns=_columns.ToDictionary();
        var labels=_schema.Fields.ToDictionary(f=>f.Id,f=>f.Name);
        Begin(async token=>
        {
            var page=await Task.Run(()=>ReadPage(run,cursor,names,columns,labels,token),token);
            token.ThrowIfCancellationRequested();
            if(ReferenceEquals(run,_run)) PresentPage(run,page,append);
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
        run.Records.Clear(); run.Hits=0;
        LoadPage(run,false);

        async Task AfterPage(Task earlier)
        {
            await earlier;
            if(!_stopping && ReferenceEquals(run,_run)) PickBulk();
        }
    }

    private static async Task KeepPins(SearchRun run,TimeSpan interval,Func<IndexSearch,TimeSpan,CancellationToken,bool> renew,
        IProgress<(SearchRun,PinNotice)> progress)
    {
        var cancellation=run.PinStop.Token;
        TimeSpan delay=interval;
        bool newer=false, interrupted=false;
        try
        {
            while(true)
            {
                await Task.Delay(delay,cancellation).ConfigureAwait(false);
                try
                {
                    bool renewed=renew(run.Session,Lease,cancellation);
                    delay=renewed?interval:TimeSpan.FromSeconds(1);
                    if(!renewed) continue;
                    interrupted=false;
                    if(!newer && run.Session.HasNewerGenerations(cancellation))
                    {
                        newer=true;
                        progress.Report((run,PinNotice.NewerGeneration));
                    }
                }
                catch(Exception error) when(error is not OperationCanceledException &&
                    error is not InvalidOperationException {Message:"SearchExpiredRepeatSearch"})
                {
                    delay=TimeSpan.FromSeconds(1);
                    if(!interrupted) progress.Report((run,PinNotice.RenewalInterrupted));
                    interrupted=true;
                }
            }
        }
        catch(InvalidOperationException e) when(e.Message=="SearchExpiredRepeatSearch")
        {
            progress.Report((run,PinNotice.Expired));
        }
        catch(OperationCanceledException) when(cancellation.IsCancellationRequested) { }
    }

    private void ReportPins(SearchRun run,PinNotice notice)
    {
        if(_stopping || IsDisposed || !ReferenceEquals(run,_run)) return;
        switch(notice)
        {
            case PinNotice.Expired:
                ExpireResults();
                break;
            case PinNotice.NewerGeneration:
                run.Newer=true;
                _status.Text="Některé feedy mají novější generaci. Spusťte nové hledání pro aktuální data.";
                break;
            case PinNotice.RenewalInterrupted:
                _status.Text="Udržení výsledků se přerušilo. Zkouším to znovu.";
                break;
        }
    }

    private void ExpireResults()
    {
        InvalidateResults();
        _status.Text=SearchPresentation.Expired;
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
            bool done=false;
            try { await action(source.Token); done=true; }
            catch(OperationCanceledException) { if(Current(revision)) _status.Text="Operace byla zrušena."; }
            catch(InvalidOperationException error) when(error.Message=="SearchExpiredRepeatSearch")
            {
                if(Current(revision)) ExpireResults();
            }
            catch(Exception error) { if(Current(revision)) _status.Text=SearchPresentation.Error(error); }
            finally
            {
                if(ReferenceEquals(_workCancel,source)) { _workCancel=null; if(!_stopping) SetControls(); }
                source.Dispose();
                // Po chybě nebo zrušení se další shody samy znovu nenačítají.
                if(done && !_stopping && Current(revision)) GridPaging.Check(_grid);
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
        run?.PinStop.Cancel();
        if(_stopping || _expanded is {Name:"SearchRecordWindow"}) _expanded?.Close();
        var clear=_detail.Clear();
        _work=Release();
        _grid.SetRows(_rows=[]); _bulkGrid.SetRows([]);
        _maximized=false;
        UpdateSearchLayout();
        _counts.Text="";
        SetControls();
        async Task Release()
        {
            try { await Task.WhenAll(previous,clear); }
            finally { if(run!=null) await run.Release(); }
        }
    }
}
