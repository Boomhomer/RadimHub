using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>Rozsah výchozí historie produktu podle EAN: feedy s EAN v aktivním indexu a výchozí období.</summary>
internal sealed record ProductHistoryScope(HistoryTimelineRequest? Request,int FeedsFound);

/// <summary>Produkt, jehož historii má karta načíst. EAN se čte až při otevření záložky.</summary>
internal sealed record ProductHistorySubject(Guid Feed,Guid Field,Func<CancellationToken,string?> ReadKey,FeedLibrary Library);

internal static class ProductHistory
{
    internal const int Days=90;

    internal static SemanticField? KeyField(SemanticSchema schema)=>
        schema.Fields.FirstOrDefault(f=>!f.Archived && f.Key=="gtin" && f.Type==Interpretation.Text);

    /// <summary>
    /// Ceny, sklad a dostupnost, které feedy skutečně mapují; bez nich alespoň název, aby karta měla co ukázat.
    /// </summary>
    internal static Guid[] DefaultFields(SemanticSchema schema,IReadOnlySet<Guid> mapped)
    {
        string[] keys=["sale_price","purchase_price","stock","availability"];
        var known=keys.Select(k=>schema.Fields.FirstOrDefault(f=>!f.Archived && f.Key==k)).OfType<SemanticField>().ToArray();
        var chosen=known.Where(f=>mapped.Contains(f.Id)).Select(f=>f.Id).ToArray();
        if(chosen.Length>0) return chosen;
        var name=schema.Fields.Where(f=>!f.Archived && f.Key=="name").Select(f=>f.Id).ToArray();
        return name.Any(mapped.Contains)?name:known.Select(f=>f.Id).Concat(name).Take(ComparisonSession.FieldLimit).ToArray();
    }

    internal static DateTimeOffset DefaultStart=>new(DateTime.Today.AddDays(-Days));

    /// <summary>
    /// Najde feedy, jejichž aktivní index obsahuje přesně tento EAN. Feed vybraného záznamu je první,
    /// časová historie unese nejvýše <see cref="HistoryTimeline.FeedLimit"/> feedů.
    /// </summary>
    internal static ProductHistoryScope Locate(FeedCatalog catalog,SemanticSchema schema,Guid key,string ean,Guid? current,
        HistoryValueOptions? values,ComparisonPriceContext? price,CancellationToken token)
    {
        var found=new List<Guid>();
        var revisions=new Dictionary<Guid,Guid>();
        using(var search=catalog.OpenSearch(new(All:true),new(Fields:[key]),false,TimeSpan.FromMinutes(2),token))
        {
            foreach(var generation in search.Generations)
                if(generation.RevisionId is Guid revision) revisions[generation.FeedId]=revision;
            if(search.Generations.Count>0)
            {
                var pages=search.Query(ean,new(MatchMode.Exact,CaseSensitive:true,PageSize:500,Maximum:20000));
                while(!pages.IsComplete)
                {
                    token.ThrowIfCancellationRequested();
                    var hits=pages.Next(token);
                    if(hits.Count==0) break;
                    foreach(var hit in hits) if(!found.Contains(hit.Identity.FeedId)) found.Add(hit.Identity.FeedId);
                }
            }
        }
        var feeds=new List<Guid>();
        if(current is Guid feed) feeds.Add(feed);
        feeds.AddRange(found.Where(f=>f!=current));
        if(feeds.Count==0) return new(null,0);
        var shown=feeds.Take(HistoryTimeline.FeedLimit).ToArray();
        var fields=values is {Fields.Length:>0} chosen?chosen:new HistoryValueOptions(DefaultFields(schema,Mapped(catalog,shown,revisions)),Price:price);
        if(fields.Fields.Length==0) return new(null,feeds.Count);
        return new(new(shown,new([key]),[ean],DefaultStart,null,fields),feeds.Count);
    }

    private static HashSet<Guid> Mapped(FeedCatalog catalog,Guid[] feeds,Dictionary<Guid,Guid> revisions)
    {
        var mapped=new HashSet<Guid>();
        foreach(var feed in feeds)
            if(revisions.TryGetValue(feed,out var revision))
                mapped.UnionWith(catalog.LoadRevision(revision).Plan.Fields.Select(f=>f.FieldId));
        return mapped;
    }

    internal static string Describe(HistoryTimelineRequest request,int found,Func<Guid,string> feed)
    {
        string feeds=request.Feeds.Length==1?feed(request.Feeds[0]):$"{request.Feeds.Length} feedy";
        return $"EAN {request.Product[0]}   ·   {feeds}   ·   od {request.From?.LocalDateTime.ToString("d")??"…"}"+
            (found>request.Feeds.Length?$"   ·   zobrazeny {request.Feeds.Length} z {found} feedů":"");
    }
}

/// <summary>Záložka Historie v detailu produktu. Načte se sama při otevření, relaci uvolní hned po načtení.</summary>
internal sealed class ProductHistoryPane : UserControl
{
    private readonly ExplorerOperations _operations;
    private readonly CancellationToken _lifetime;
    private readonly Action<HistoryProductSeed>? _advanced;
    private readonly Label _summary=ExplorerUi.Label("");
    private readonly Label _status=ExplorerUi.Label("");
    private readonly FluentComboBox _field=ExplorerUi.Choice("SearchHistoryChartField","Číselné pole grafu");
    private readonly FluentButton? _open;
    private readonly HistoryChart _chart=new() {Name="SearchHistoryChart"};
    private readonly ExplorerGrid<Row> _rows;
    private readonly Dictionary<Guid,string> _names=[];
    private ProductHistorySubject? _subject,_loaded;
    private HistoryPoint[] _points=[];
    private HistoryProductSeed? _seed;
    private CancellationTokenSource? _cancel;
    private Task _work=Task.CompletedTask;
    private long _version;
    private bool _active,_stopping,_updating;

    private sealed record Row(Guid Id,HistoryPoint Point,HistoryTimelineValue? Value);
    private sealed record Loaded(string? Ean,ProductHistoryScope? Scope,HistoryPoint[] Points,bool Partial);

    internal ProductHistoryPane(ExplorerOperations operations,CancellationToken lifetime,Action<HistoryProductSeed>? advanced)
    {
        _operations=operations;_lifetime=lifetime;_advanced=advanced;
        Name="SearchProductHistory";
        Dock=DockStyle.Fill;
        _summary.Name="SearchHistorySummary";_status.Name="SearchHistoryStatus";
        _field.Dock=DockStyle.None;_field.Width=190;
        _field.SelectedIndexChanged+=(_,_)=>{if(!_updating) DrawChart();};
        var actions=ExplorerUi.Actions();
        actions.Controls.Add(_field);
        if(advanced!=null)
        {
            _open=MappingButton("Upřesnit v Analýze…","SearchOpenHistory",152);
            _open.Click+=(_,_)=>{if(_seed is {} seed) _advanced!(seed);};
            actions.Controls.Add(_open);
        }
        _rows=new("SearchHistoryValues","Hodnoty produktu v jednotlivých akvizicích",r=>r.Id,
            [new("Akvizice",128,r=>HistorySelectionDialog.When(r.Point.Acquired),r=>r.Point.Acquired),
             new("Feed",130,r=>_names.GetValueOrDefault(r.Point.Feed,"—")),new("Pole",120,r=>r.Value?.Name??"—"),
             new("Hodnota",120,r=>r.Value==null?"—":HistoryValuePresentation.SideValues(r.Value.Value)),
             new("Stav",150,r=>HistoryTimelineSection.ObservationState(r.Point,r.Value))]);
        ExplorerUi.ColumnKeys(_rows,"time","feed","field","value","state");
        _rows.CellToolTipTextNeeded+=(_,e)=>
        {
            if(e.RowIndex>=0 && e.ColumnIndex==3) e.ToolTipText=_rows[3,e.RowIndex].Value?.ToString();
        };
        HistorySection.EnableClipboard(_rows,[],_status);
        var split=new ExplorerSplit("SearchHistorySplit",Orientation.Horizontal,110,90,45);
        split.Panel1.Controls.Add(_chart);split.Panel2.Controls.Add(_rows);
        Controls.Add(ExplorerUi.Rows((_summary,false),(actions,false),(split,true),(_status,false)));
        Resize+=(_,_)=>_summary.MaximumSize=_status.MaximumSize=new(Math.Max(150,Width-12),0);
        Blank();
    }

    /// <summary>Záložka je vidět. Načte historii aktuálního produktu, pokud ještě není načtená.</summary>
    internal void Activate(bool active)
    {
        _active=active;
        if(active && _subject!=null && !ReferenceEquals(_subject,_loaded)) LoadHistory(_subject);
    }

    /// <summary>Nastaví produkt karty; bez produktu zobrazí důvod, proč historie není k dispozici.</summary>
    internal void SetProduct(ProductHistorySubject? subject,string reason="")
    {
        if(subject!=null && ReferenceEquals(subject,_subject)) return;
        Stop();
        _subject=subject;_loaded=null;
        Blank();
        if(subject==null) _status.Text=reason;
        else if(_active) LoadHistory(subject);
        else _status.Text="Historie se načte po otevření záložky.";
    }

    internal Task StopAsync()
    {
        _stopping=true;
        Stop();
        return _work;
    }

    internal void UseTheme(bool dark)
    {
        ExplorerUi.Theme(this,dark);
        var colors=ControlTokens.For(dark);
        _rows.UseTheme(dark);
        _chart.UseTheme(colors,dark);
        _status.ForeColor=colors.Muted;
    }

    private void Stop()
    {
        _version++;
        _cancel?.Cancel();
        _cancel=null;
    }

    private void Blank()
    {
        _points=[];_seed=null;
        _summary.Text="";
        _rows.SetRows([]);
        PopulateFields();
        if(_open!=null) _open.Enabled=false;
    }

    private void LoadHistory(ProductHistorySubject subject)
    {
        if(_stopping || _lifetime.IsCancellationRequested || _operations.Scheduler==null) return;
        Stop();
        long version=_version;
        var stop=CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _cancel=stop;
        _loaded=subject;
        _status.Text="Načítám historii produktu…";
        var price=_operations.HistoryPrice;
        var prior=_work;
        _work=Run();

        async Task Run()
        {
            var token=stop.Token;
            try
            {
                await prior;
                token.ThrowIfCancellationRequested();
                var result=await _operations.Read(catalog=>
                {
                    var schema=catalog.ReadSemanticSchema();
                    string? ean=subject.ReadKey(token);
                    if(ean==null) return new Loaded(null,null,[],false);
                    var scope=ProductHistory.Locate(catalog,schema,subject.Field,ean,subject.Feed,null,price,token);
                    if(scope.Request==null) return new Loaded(ean,scope,[],false);
                    var timeline=catalog.OpenHistoryTimeline(scope.Request,null,token);
                    try {return new Loaded(ean,scope,timeline.Points.OrderBy(p=>p.Acquired).ThenBy(p=>p.Sequence).ToArray(),timeline.Partial);}
                    finally {timeline.DisposeAsync().AsTask().GetAwaiter().GetResult();}
                });
                if(!Current()) return;
                Show(subject,result);
            }
            catch(Exception) when(token.IsCancellationRequested) {if(Current()) {_status.Text="Načítání historie bylo zrušeno.";_loaded=null;}}
            catch(Exception error) {if(Current()) {_status.Text=HistorySection.Error(error);_loaded=null;}}
            finally
            {
                if(ReferenceEquals(_cancel,stop)) _cancel=null;
                stop.Dispose();
            }
            bool Current()=>!_stopping && !IsDisposed && version==_version;
        }
    }

    private void Show(ProductHistorySubject subject,Loaded loaded)
    {
        var (ean,scope,points,partial)=loaded;
        _names.Clear();
        foreach(var feed in subject.Library.Feeds) _names[feed.Id]=feed.Name;
        if(ean==null)
        {
            _status.Text="Záznam nemá jednoznačný EAN, historii nelze načíst automaticky.";
            return;
        }
        _seed=new(subject.Feed,subject.Field,ean,scope?.Request?.Feeds);
        if(_open!=null) _open.Enabled=true;
        if(scope?.Request is not {} request)
        {
            _summary.Text=$"EAN {ean}";
            _status.Text="Schéma nemá sledovaná pole pro historii. Upřesněte je v Analýze.";
            return;
        }
        _summary.Text=ProductHistory.Describe(request,scope.FeedsFound,id=>_names.GetValueOrDefault(id,"Feed"));
        _points=points;
        _rows.SetRows(points.SelectMany(p=>p.Values.Count==0?[new Row(Guid.NewGuid(),p,null)]:p.Values.Select(v=>new Row(Guid.NewGuid(),p,v))).Reverse().ToArray());
        PopulateFields();
        int found=points.Count(p=>p.Presence==HistoryPresence.Present);
        _status.Text=points.Length==0?$"Za posledních {ProductHistory.Days} dní není doložená žádná akvizice.":
            $"Pozorování {points.Length:N0} · z toho s produktem {found:N0}"+
            (partial?" · Omezené pokrytí, podrobnosti v Analýze.":"");
    }

    private void PopulateFields()
    {
        var numbers=_points.SelectMany(p=>p.Values).Where(v=>v.Number!=null).Select(v=>(v.Field,v.Name)).Distinct().ToArray();
        _updating=true;
        _field.Items.Clear();
        _field.Items.AddRange(numbers.Select(n=>new Option<Guid>(n.Field,n.Name)).Cast<object>().ToArray());
        _field.SelectedIndex=numbers.Length==0?-1:0;
        _field.Enabled=numbers.Length>0;
        _updating=false;
        DrawChart();
    }

    private void DrawChart()
    {
        Guid id=(_field.SelectedItem as Option<Guid>)?.Value??Guid.Empty;
        // Graf kreslí jednu jednotku nebo cenový základ; karta zvolí nejčastější, ostatní ukáže Analýza.
        string? basis=_points.SelectMany(p=>p.Values).Where(v=>v.Field==id && v.Number!=null)
            .GroupBy(v=>v.Basis).OrderByDescending(g=>g.Count()).Select(g=>g.Key).FirstOrDefault();
        _chart.SetSeries(_points,id,basis,_names,id==Guid.Empty?"":(_field.SelectedItem as Option<Guid>)!.Caption);
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing) Stop();
        base.Dispose(disposing);
    }
}
