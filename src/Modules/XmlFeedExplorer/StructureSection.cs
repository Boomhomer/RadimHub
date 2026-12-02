using System.Globalization;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class StructurePresentation
{
    internal static string Importance(StructureImportance value)=>value switch
    {
        StructureImportance.Critical=>"Kritická",StructureImportance.Warning=>"Upozornění",
        StructureImportance.Information=>"Informace",_=>"Neurčený dopad"
    };

    internal static string Kind(StructureChangeKind value)=>value switch
    {
        StructureChangeKind.ElementAdded=>"Přidaný element",StructureChangeKind.ElementRemoved=>"Odstraněný element",
        StructureChangeKind.AttributeAdded=>"Přidaný atribut",StructureChangeKind.AttributeRemoved=>"Odstraněný atribut",
        StructureChangeKind.Namespace=>"Změna namespace URI",StructureChangeKind.NodeKind=>"Jiný druh uzlu",
        StructureChangeKind.Multiplicity=>"Změna násobnosti",StructureChangeKind.Coverage=>"Změna pokrytí",
        StructureChangeKind.RecordPath=>"Změna kandidátní záznamové cesty",StructureChangeKind.PossibleMove=>"Možné přesunutí",
        _=>"Možné přejmenování"
    };

    internal static string Impact(StructureImpact impact)=>impact==StructureImpact.None?"Bez zjištěného dopadu":
        string.Join(" · ",Enum.GetValues<StructureImpact>().Where(flag=>flag!=StructureImpact.None && impact.HasFlag(flag)).Select(OneImpact));

    private static string OneImpact(StructureImpact value)=>value switch
    {
        StructureImpact.Unmapped=>"Nová nemapovaná cesta",StructureImpact.Optional=>"Volitelná vazba",
        StructureImpact.Required=>"Povinná vazba",StructureImpact.UsedPath=>"Používaná cesta",StructureImpact.RecordPath=>"Záznamová cesta",
        StructureImpact.Identity=>"Klíč záznamu",StructureImpact.Multiplicity=>"Násobnost",StructureImpact.UnitContext=>"Kontext jednotky",
        _=>"Neznámý dopad"
    };

    internal static string Role(StructureRevisionRole roles)=>string.Join(" · ",Enum.GetValues<StructureRevisionRole>()
        .Where(role=>roles.HasFlag(role)).Select(role=>role switch
        {
            StructureRevisionRole.ActiveIndex=>"Aktivní index",StructureRevisionRole.UpdatePolicy=>"Aktualizační politika",
            StructureRevisionRole.LatestConfirmed=>"Poslední potvrzená",StructureRevisionRole.Draft=>"Koncept",_=>"Při pozorování"
        }));

    internal static string Path(StructureEvent row)=>CanonicalDisplay(row.After??row.Before??"",namespaced:true);
    internal static string Review(StructureReviewFilter value)=>value switch
    {
        StructureReviewFilter.All=>"Celá historie",StructureReviewFilter.Reviewed=>"Zkontrolované",_=>"Nezkontrolované"
    };
}

internal sealed class StructureSection : ExplorerSectionView
{
    private readonly ExplorerOperations operations;
    private readonly CancellationToken lifetime;
    private readonly Action<Guid> library;
    private readonly Action<StructureEventDetail,StructureRevisionImpact?> map;
    private readonly Action invalidated;
    private readonly ExplorerGrid<StructureEvent> events;
    private readonly ExplorerGrid<StructureRevisionImpact> revisions;
    private readonly ExplorerGrid<StructurePathHistory> occurrences;
    private readonly FluentComboBox review,importance,kind,impact;
    private readonly FluentTextBox path=ExplorerUi.TextBox("StructurePathFilter",maxLength:1024);
    private readonly FluentButton scopeButton,apply,reviewButton,openMap;
    private readonly Label summary=ExplorerUi.Label(""),status=ExplorerUi.Label(""),detailTitle=ExplorerUi.Label("Vyberte strukturální změnu.");
    private readonly Label scopeSummary=ExplorerUi.Label("Všechny feedy · bez časového omezení");
    private readonly TextBox information=new() {Name="StructureDetails",Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,WordWrap=true,ScrollBars=ScrollBars.Vertical};
    private StructureMonitorCursor? nextCursor;
    private int loadedPages;
    private StructureMonitorQuery filter=new();
    private StructureEventDetail? current;
    private CancellationTokenSource? loadToken,detailToken;
    private Task load=Task.CompletedTask,detail=Task.CompletedTask,mutation=Task.CompletedTask;
    private Task exportWork=Task.CompletedTask;
    private bool dark,stopping,filling,seen,scopeBusy;
    private Form? dialog;

    internal event EventHandler? PreferencesChanged;
    internal StructureMonitorQuery Preferences=>filter with {Review=StructureReviewFilter.Unreviewed};

    internal StructureSection(ExplorerOperations operations,CancellationToken lifetime,Action<Guid> library,
        Action<StructureEventDetail,StructureRevisionImpact?> map,Action invalidated)
        :base("Strukturální změny","Sledování XML cest a jejich dopadu na mapování",fill:true)
    {
        this.operations=operations;this.lifetime=lifetime;this.library=library;this.map=map;this.invalidated=invalidated;
        HideTitle();
        Padding=new(6,9,6,4);
        status.Name="StructureStatus";summary.Name="StructureSummary";scopeSummary.Name="StructureScopeSummary";
        detailTitle.Name="StructureDetailHeading";
        var bar=ExplorerUi.Actions();
        Add(bar,"Exportovat…","StructureExport",110,()=>{if(exportWork.IsCompleted)exportWork=ExportEvents();});
        scopeButton=Add(bar,"Rozsah a období…","StructureScope",143,()=>ManageScope());
        Add(bar,"Obnovit","StructureRefresh",77,()=>Reload());
        bar.Controls.Add(scopeSummary);
        Append(bar);Append(summary);

        var filters=ExplorerUi.Actions();
        review=Box(Options("StructureReviewFilter","Stav kontroly",Enum.GetValues<StructureReviewFilter>(),filter.Review,StructurePresentation.Review),170);
        importance=Box(Any<StructureImportance>("StructureImportanceFilter","Všechny závažnosti",StructurePresentation.Importance),185);
        kind=Box(Any<StructureChangeKind>("StructureKindFilter","Všechny druhy",StructurePresentation.Kind),205);
        impact=Box(Any<StructureImpact>("StructureImpactFilter","Všechny dopady",StructurePresentation.Impact),174);
        path.Width=178;path.Dock=DockStyle.None;path.PlaceholderText="Cesta nebo název uzlu";
        path.AccessibleName="Filtrovat čitelnou nebo kanonickou XML cestu";
        path.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Apply();}};
        filters.Controls.AddRange([review,importance,kind,impact,path]);
        apply=Add(filters,"Použít filtr","StructureApply",96,Apply,true);
        review.SelectedIndexChanged+=(_,_)=>{if(!filling && seen) Apply();};

        events=new("StructureEvents","Události strukturálního monitoringu",r=>r.Id,
            [new("Pozorováno",141,r=>r.ObservedAt==null?"Nedoloženo":FeedText.Date(r.ObservedAt)),new("Feed",155,r=>r.FeedName),
             new("Závažnost",115,r=>StructurePresentation.Importance(r.Importance)),new("Změna",183,r=>StructurePresentation.Kind(r.Kind)),
             new("Cesta",225,StructurePresentation.Path),new("Dopad",223,r=>StructurePresentation.Impact(r.Impact)),
             new("Kontrola",116,r=>r.ReviewedAt.HasValue?"Zkontrolovaná":"Nová")],
            (row,theme)=>row.Importance==StructureImportance.Critical?ControlTokens.For(theme).Error:null) {MultiSelect=true};
        ExplorerUi.ColumnKeys(events,"observed","feed","severity","kind","path","impact","review");
        foreach(DataGridViewColumn column in events.Columns) column.SortMode=DataGridViewColumnSortMode.NotSortable;
        events.SelectionUpdated+=(_,_)=>Selection();
        events.CellToolTipTextNeeded+=(_,e)=>
        {
            if(e.RowIndex>=0 && e.ColumnIndex>=0 && events.TryItemAt(e.RowIndex,out var row))
                e.ToolTipText=e.ColumnIndex==4?row.After??row.Before:events[e.ColumnIndex,e.RowIndex].Value?.ToString();
        };

        var commands=ExplorerUi.Actions();
        // Další změny se dočtou při posunu na konec seznamu.
        GridPaging.LoadOnScroll(events,()=>Reload(append:true));
        reviewButton=Add(commands,"Zkontrolováno","StructureMark",112,()=>Mark(false,false,true));
        // Hromadné a méně časté akce nese kontextová nabídka; dvojklik otevře mapování vybrané události.
        bool Idle()=>!stopping && operations.Scheduler!=null && loadToken==null && mutation.IsCompleted;
        events.AddCommands(
            new("Otevřít mapování","StructureOpenMapping",OpenMapping,()=>Idle() && current!=null),
            new("Otevřít v Knihovně","StructureLibrary",()=>{if(current!=null) library(current.Event.Feed);},()=>Idle() && current!=null),
            new("Označit výběr jako zkontrolovaný","StructureMarkSelected",()=>Mark(false,false,true),
                ()=>Idle() && events.SelectedItems.Any(x=>x.ReviewedAt==null)),
            new("Znovu otevřít výběr","StructureUnmark",()=>Mark(false,false,false),()=>Idle() && events.SelectedItems.Any(x=>x.ReviewedAt!=null)),
            new("Zkontrolovat celé pozorování…","StructureMarkObservation",()=>Mark(true,false,true),()=>Idle() && events.SelectedItems.Count>0),
            new("Znovu otevřít celé pozorování…","StructureUnmarkObservation",()=>Mark(true,false,false),()=>Idle() && events.SelectedItems.Count>0),
            new("Zkontrolovat všechny načtené…","StructureMarkPage",()=>Mark(false,true,true),()=>Idle() && events.RowCount>0),
            new("Kopírovat diagnostiku","StructureCopy",CopyDetail,()=>current!=null));
        events.AddCopy("StructureCopyPaths",CopyPaths,"Kopírovat kanonické cesty");

        revisions=new("StructureRevisions","Dopady na konkrétní mapovací revize",r=>r.Revision,
            [new("Revize",68,r=>$"r{r.Number}"),new("Role",254,r=>StructurePresentation.Role(r.Role)),
             new("Dopad před",210,r=>StructurePresentation.Impact(r.Before)),new("Závažnost",100,r=>StructurePresentation.Importance(r.Importance)),
             new("Sémantická pole",173,r=>string.Join(" · ",r.Fields.Select(FieldName))),
             new("Dopad po",212,r=>StructurePresentation.Impact(r.After))]) {MultiSelect=false};
        ExplorerUi.ColumnKeys(revisions,"revision","role","impact","severity","fields","after-impact");
        revisions.CellToolTipTextNeeded+=(_,e)=>
        {
            if(e.RowIndex<0 || e.ColumnIndex<0 || !revisions.TryItemAt(e.RowIndex,out var revision)) return;
            var fields=e.ColumnIndex==2?revision.BeforeFields:e.ColumnIndex==5?revision.AfterFields:null;
            e.ToolTipText=revisions[e.ColumnIndex,e.RowIndex].Value?.ToString()+
                (fields is {Length:>0}?" · "+string.Join(", ",fields.Select(FieldName)):"");
        };
        occurrences=new("StructurePathHistory","Doložené výskyty XML cesty",_=>Guid.NewGuid(),
            [new("Cesta",255,r=>CanonicalDisplay(r.CanonicalPath,namespaced:true)),new("První známý výskyt",158,r=>Date(r.First)),
             new("Poslední výskyt",158,r=>Date(r.Last)),new("První doložená absence",176,r=>Date(r.FirstAbsentAfterPresence)),
             new("Návrat",145,r=>Date(r.Returned)),new("Historie",163,r=>r.Limited?"Omezený výřez":"Dostupná pozorování")]) {MultiSelect=false};
        ExplorerUi.ColumnKeys(occurrences,"path","first","last","absent","returned","coverage");
        occurrences.ColumnHeadersDefaultCellStyle.WrapMode=DataGridViewTriState.False;
        occurrences.CellToolTipTextNeeded+=(_,e)=>
        {
            if(e.RowIndex<0 || !occurrences.TryItemAt(e.RowIndex,out var row)) return;
            var occurrence=e.ColumnIndex switch
            {1=>row.First,2=>row.Last,3=>row.FirstAbsentAfterPresence,4=>row.Returned,_=>null};
            if(occurrence!=null) e.ToolTipText=$"Akvizice {Moment(occurrence.AcquiredAt)} · pozorování {Moment(occurrence.ObservedAt)}";
        };
        var detailTabs=MappingTabs("StructureDetailTabs","Detail strukturální události");
        detailTabs.TabPages.Add(ExplorerUi.Tab("Událost",information));
        detailTabs.TabPages.Add(ExplorerUi.Tab("Dopad na mapování",revisions));
        detailTabs.TabPages.Add(ExplorerUi.Tab("Výskyty",occurrences));
        var navigation=ExplorerUi.Actions();
        openMap=Add(navigation,"Otevřít mapování","StructureMapping",138,OpenMapping,true);
        var split=new ExplorerSplit("StructureMonitorSplit",Orientation.Horizontal,201,163,48);
        split.Panel1.Controls.Add(ExplorerUi.Rows((events,true),(commands,false)));
        split.Panel2.Controls.Add(ExplorerUi.Rows((detailTitle,false),(detailTabs,true),(navigation,false)));
        Append(filters);Append(split,true);Append(status);
        Content.SizeChanged+=(_,_)=>status.MaximumSize=summary.MaximumSize=detailTitle.MaximumSize=new(Math.Max(150,Content.Width-12),0);
        VisibleChanged+=(_,_)=>{if(Visible) {if(seen) Reload(preserveSelection:true);else Activate();}
            else {loadToken?.Cancel();detailToken?.Cancel();}};
        Enable();
    }

    private static FluentButton Add(FlowLayoutPanel area,string title,string key,int width,Action action,bool primary=false)
    {
        var button=MappingButton(title,key,width,primary);
        button.Click+=(_,_)=>action();
        area.Controls.Add(button);
        return button;
    }

    private static FluentComboBox Box(FluentComboBox box,int width)
    {
        box.Dock=DockStyle.None;box.Width=width;return box;
    }

    private static FluentComboBox Any<T>(string key,string empty,Func<T,string> label) where T:struct,Enum =>
        Options<T?>(key,empty,[null,..Enum.GetValues<T>().Select(value=>(T?)value)],null,value=>value is T row?label(row):empty);

    internal void Restore(StructureMonitorQuery? query)
    {
        if(query==null || seen) return;
        filter=query with {Review=StructureReviewFilter.Unreviewed};
        ResetSelectors();
    }

    internal void ShowScope(Guid? feed)
    {
        filter=new(feed is Guid id?new([id]):null);
        ResetSelectors();
        if(Visible) Reload();
    }

    private void ResetSelectors()
    {
        filling=true;
        try
        {
            review.SelectedItem=new Option<StructureReviewFilter>(filter.Review,StructurePresentation.Review(filter.Review));
            SelectFilter(importance,filter.Importance);SelectFilter(kind,filter.Kind);SelectFilter(impact,filter.Impact);
            path.Text=filter.CanonicalPath??"";
            UpdateScopeLabel();
        }
        finally {filling=false;}
    }

    private static void SelectFilter<T>(ComboBox combo,T? value) where T:struct =>
        combo.SelectedIndex=Math.Max(0,Array.FindIndex(combo.Items.Cast<Option<T?>>().ToArray(),x=>EqualityComparer<T?>.Default.Equals(x.Value,value)));

    internal void Activate()
    {
        if(stopping || !Visible) return;
        Enable();
        if(operations.Scheduler!=null && !seen) Reload();
    }

    internal void RefreshHistory()
    {
        if(Visible && operations.Scheduler!=null && seen && load.IsCompleted && detail.IsCompleted && mutation.IsCompleted && loadedPages<=1)
            Reload(preserveSelection:true);
    }

    private void Apply()
    {
        if(stopping || operations.Scheduler==null) return;
        filter=filter with {Review=Value<StructureReviewFilter>(review),Importance=Value<StructureImportance?>(importance),
            Kind=Value<StructureChangeKind?>(kind),Impact=Value<StructureImpact?>(impact),CanonicalPath=path.Text.Trim()};
        PreferencesChanged?.Invoke(this,EventArgs.Empty);
        Reload();
    }

    private async void ManageScope()
    {
        if(stopping || operations.Scheduler==null || scopeBusy || !mutation.IsCompleted) return;
        scopeBusy=true;
        Enable();
        try
        {
            var available=await operations.Read(c=>(c.ReadFeedNames(),c.LoadGroups()));
            if(stopping || !Visible) return;
            var scope=StructureScopeDialog.Show(this,available.Item1,available.Item2,filter,dark,form=>
            {
                dialog=form;
                try {return form.ShowDialog(this);}
                finally {dialog=null;}
            });
            if(scope==null || stopping) return;
            filter=scope;
            UpdateScopeLabel();
            Apply();
        }
        catch(Exception error) {if(!stopping) status.Text=Error(error);}
        finally {scopeBusy=false;if(!stopping) Enable();}
    }

    private void UpdateScopeLabel()
    {
        var scope=filter.Scope;
        string selection=scope is null or {All:true}?"Všechny feedy":$"Vybrané feedy {scope.Feeds?.Length??0} · skupiny {scope.Groups?.Length??0}";
        string dates=filter.From==null && filter.To==null?"bez časového omezení":
            $"{(filter.From?.ToLocalTime().ToString("d")??"…")} – {(filter.To?.ToLocalTime().ToString("d")??"…")}";
        scopeSummary.Text=selection+" · "+dates;
    }

    /// <summary>Načte první stránku znovu (reset) nebo připojí další stránku při posunu (append).</summary>
    private void Reload(bool append=false,bool preserveSelection=false)
    {
        if(stopping || operations.Scheduler==null) return;
        if(append && (nextCursor==null || loadToken!=null || !mutation.IsCompleted)) return;
        loadToken?.Cancel();
        if(!preserveSelection && !append) ClearDetail();
        var prior=load;
        var source=CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        var criteria=filter;
        var cursor=append?nextCursor:null;
        var selected=preserveSelection?events.SelectedItems.Select(x=>x.Id).ToArray():[];
        loadToken=source;
        seen=true;
        if(append) status.Text="Načítám další změny…";
        else if(!preserveSelection) status.Text="Načítám strukturální změny…";
        load=Read();
        Enable();

        async Task Read()
        {
            await Task.Yield();
            await prior;
            bool done=false;
            try
            {
                source.Token.ThrowIfCancellationRequested();
                var data=await operations.Read(c=>c.ReadStructureMonitor(criteria,cursor,cancellation:source.Token));
                if(stopping || loadToken!=source || source.IsCancellationRequested || !Visible) return;
                loadedPages=append?loadedPages+1:1;
                nextCursor=data.Page.Next;
                bool same=preserveSelection && current!=null && data.Page.Rows.Any(r=>r==current.Event);
                filling=true;
                try
                {
                    if(append) events.AppendRows(data.Page.Rows.ToArray());
                    else
                    {
                        events.SetRows(data.Page.Rows.ToArray());
                        if(selected.Length>0) foreach(var row in events.Rows.Cast<DataGridViewRow>())
                            if(events.TryItemAt(row.Index,out var item) && selected.Contains(item.Id)) row.Selected=true;
                        if(events.SelectedItems.Count==0 && data.Page.Rows.Count>0)
                            events.SelectId((data.Page.Rows.FirstOrDefault(row=>row.Importance==StructureImportance.Critical)??data.Page.Rows[0]).Id);
                    }
                }
                finally {filling=false;}
                var totals=data.Summary;
                summary.Text=$"Feedy {N(totals.Feeds)} · Pozorování s akvizicí {N(totals.Observations)} · Starší přechody {N(totals.LegacyTransitions)} · Rozdíly {N(totals.Differences)} · Nezkontrolované {N(totals.Unreviewed)}"+
                    $"\nKritické {N(totals.Critical)} · Upozornění {N(totals.Warnings)} · Informace {N(totals.Information)} · Neurčený dopad {N(totals.Unknown)}";
                status.Text=$"Načteno {N(events.LoadedCount)} z {N(totals.Differences)} změn splňujících filtr"+
                    (nextCursor!=null?" · další se načtou při posunu":"");
                if(!append && !same) Selection();
                done=true;
            }
            catch(Exception error) when(!stopping && !source.IsCancellationRequested && loadToken==source) {status.Text=Error(error);}
            catch(Exception) when(stopping || source.IsCancellationRequested || loadToken!=source) { }
            finally
            {
                if(loadToken==source) loadToken=null;source.Dispose();
                if(!stopping) Enable();
                // Po chybě se další stránka sama znovu nenačítá.
                if(!stopping && done) GridPaging.Check(events);
            }
        }
    }

    private void Selection()
    {
        if(filling || stopping) return;
        ClearDetail();
        if(events.SelectedItems.FirstOrDefault() is not {} item) {Enable();return;}
        var prior=detail;
        var source=CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        detailToken=source;
        detailTitle.Text="Načítám detail…";
        detail=Read();
        Enable();

        async Task Read()
        {
            await Task.Yield();
            await prior;
            try
            {
                source.Token.ThrowIfCancellationRequested();
                var loaded=await operations.Read(c=>c.ReadStructureEvent(item.Id,source.Token));
                if(stopping || detailToken!=source || source.IsCancellationRequested || !Visible) return;
                if(loaded==null) {detailTitle.Text="Pozorování se mezitím změnilo. Obnovte seznam.";return;}
                current=loaded;
                DisplayDetail(loaded);
            }
            catch(Exception error) when(!stopping && !source.IsCancellationRequested && detailToken==source)
            {detailTitle.Text=Error(error);}
            catch(Exception) when(stopping || source.IsCancellationRequested || detailToken!=source) { }
            finally {if(detailToken==source) detailToken=null;source.Dispose();if(!stopping) Enable();}
        }
    }

    private void DisplayDetail(StructureEventDetail value)
    {
        var row=value.Event;
        detailTitle.Text=$"{row.FeedName} · {StructurePresentation.Kind(row.Kind)} · {StructurePresentation.Importance(row.Importance)}";
        var info=new List<string>
        {
            $"Pozorováno {Moment(row.ObservedAt)} · "+(row.ReviewedAt==null?"Nezkontrolovaná":"Zkontrolováno "+Moment(row.ReviewedAt)),
            "Dopad při zjištění  "+StructurePresentation.Impact(row.Impact),
            "Původní cesta  "+(row.Before==null?"—":CanonicalDisplay(row.Before,namespaced:true)),
            "Nová cesta  "+(row.After==null?"—":CanonicalDisplay(row.After,namespaced:true)),
            "Předchozí pozorování  "+Observation(value.PreviousObservation),
            "Nové pozorování  "+Observation(value.CurrentObservation)
        };
        if(value.PreviousPath!=null || value.CurrentPath!=null)
            info.Add($"Násobnost a pokrytí  {Counts(value.PreviousPath)}  →  {Counts(value.CurrentPath)}");
        if(row.Uncertain) info.Add("Strukturální důkaz je omezený. Pozorování může vycházet z malého vzorku.");
        if(row.Kind is StructureChangeKind.PossibleMove or StructureChangeKind.PossibleRename)
            info.Add("Možná souvislost podle uložených struktur. Samostatné přidání a odstranění jsou v historii.");
        if(value.UpdateState is {} state && Enum.TryParse<UpdateState>(state,out var update))
            info.Add("Aktualizace  "+FeedText.State(update)+(value.Compatibility is bool compatible?
                compatible?" · zjištěna kompatibilita při aktualizaci":" · aktualizace zjistila nekompatibilní mapování":""));
        if(value.Revisions.Count!=0)
            info.Add("Dotčené vazby  "+string.Join(" · ",value.Revisions.Where(r=>r.Impact!=StructureImpact.None)
                .Take(4).Select(r=>$"r{r.Number} {StructurePresentation.Impact(r.Impact)}")));
        if(!value.SnapshotAvailable) info.Add("XML snapshot tohoto pozorování není dostupný.");
        // Identifikátory struktur a akvizic jsou pro dohledání pod „Podrobnosti“, ne v hlavních řádcích.
        info.AddRange(["","Podrobnosti",
            "Předchozí struktura  "+Technical(value.PreviousObservation,row.Previous),
            "Nová struktura  "+Technical(value.CurrentObservation,row.Current)]);
        information.Lines=info.ToArray();
        revisions.SetRows(value.Revisions.OrderByDescending(r=>r.Importance).ThenBy(r=>r.Number).ToArray());
        occurrences.SetRows(value.History.ToArray());
    }

    private static string Counts(PathStatistics? path)=>path==null?"—":
        $"{N(path.Minimum)}–{N(path.Maximum)} na rodiče · {N(path.ParentsContaining)}/{N(path.ParentCount)} rodičů";
    private static string Observation(StructurePathOccurrence? value)=>value is {} item?
        $"získáno {Moment(item.AcquiredAt)} · pozorováno {Moment(item.ObservedAt)}":"čas získání a pozorování nedoložen";
    private static string Technical(StructurePathOccurrence? value,Guid structure)=>
        $"{structure}"+(value is {} item?$" · akvizice {item.Acquisition}":"");
    private static string Date(StructurePathOccurrence? value)=>value==null?"Nedoloženo":FeedText.Date(value.ObservedAt);
    private static string Moment(DateTimeOffset? value)=>value?.ToLocalTime().ToString("G",CultureInfo.CurrentCulture)??"—";
    private string FieldName(Guid id)=>current?.FieldNames.GetValueOrDefault(id)??ShortId(id);
    private static string N(long value)=>value.ToString("N0",CultureInfo.CurrentCulture);

    private void ClearDetail()
    {
        detailToken?.Cancel();current=null;
        detailTitle.Text="Vyberte strukturální změnu.";
        information.Clear();revisions.SetRows([]);occurrences.SetRows([]);
    }

    private void Mark(bool sameObservation,bool wholePage,bool reviewed)
    {
        if(stopping || operations.Scheduler==null || !mutation.IsCompleted) return;
        var items=wholePage?events.Rows.Cast<DataGridViewRow>().Select(row=>events.TryItemAt(row.Index,out var item)?item:null).OfType<StructureEvent>().ToArray():
            events.SelectedItems.ToArray();
        if(items.Length==0) return;
        var entry=current?.Event??items[0];
        string label=reviewed?"Označit jako zkontrolované":"Označit jako nezkontrolované";
        if((sameObservation || wholePage) && !Confirm(this,sameObservation?
            $"{label} všechny změny stejného pozorování feedu {entry.FeedName}? Rozsah zahrnuje také změny mimo aktuální filtr.":
            $"{label} {items.Length:N0} načtených událostí?",label)) return;
        mutation=Save();
        Enable();
        async Task Save()
        {
            await Task.Yield();
            try
            {
                int count=await operations.Read(c=>sameObservation?c.MarkStructureObservation(entry.Id,reviewed,lifetime):
                    c.MarkStructureEvents(items.Select(x=>x.Id).ToArray(),reviewed,lifetime));
                if(stopping) return;
                invalidated();
                Reload();
                status.Text=$"Změněný stav u {N(count)} událostí.";
            }
            catch(Exception error) {if(!stopping) status.Text=Error(error);}
            finally {if(!stopping) EnableAfterMutation();}
        }
    }

    private void EnableAfterMutation()
    {
        if(IsHandleCreated && !IsDisposed) BeginInvoke(() => {if(!stopping) Enable();});
    }

    private void OpenMapping()
    {
        if(current is not {} value) return;
        var revision=revisions.SelectedItems.FirstOrDefault(r=>r.Impact!=StructureImpact.None)??value.Revisions
            .OrderByDescending(r=>r.Role.HasFlag(StructureRevisionRole.ActiveIndex)).ThenByDescending(r=>r.Importance)
            .FirstOrDefault(r=>r.Impact!=StructureImpact.None);
        map(value,revision);
    }

    private void CopyPaths()
    {
        var rows=events.SelectedItems.SelectMany(row=>new[]{row.Before,row.After}.OfType<string>().Distinct()).Take(128)
            .Select(text=>new SearchClipboardCell?[]{new SearchClipboardCell(text)}).ToArray();
        Publish(rows);
    }

    private void CopyDetail()
    {
        if(current is not {} value) return;
        Publish(information.Lines.Concat(new[]{value.Event.Before,value.Event.After}.OfType<string>())
            .Select(text=>new SearchClipboardCell?[]{new SearchClipboardCell(text)}).ToArray());
    }

    private void Publish(SearchClipboardCell?[][] rows)
    {
        try {status.Text=SearchClipboard.Encode(rows).Publish(SearchClipboard.Write);}
        catch(InvalidDataException error) {status.Text=error.Message;}
        catch(System.Runtime.InteropServices.ExternalException) {status.Text=SearchClipboard.Unavailable;}
    }

    private void Enable()
    {
        bool available=!stopping && operations.Scheduler!=null;
        bool idle=available && loadToken==null && mutation.IsCompleted;
        scopeButton.Enabled=available && !scopeBusy && mutation.IsCompleted;apply.Enabled=available;
        var selected=events.SelectedItems;
        reviewButton.Enabled=idle && selected.Any(x=>x.ReviewedAt==null);
        openMap.Enabled=idle && current!=null;
    }

    private static string Error(Exception error)=>error.Message switch
    {
        "StructureMonitorFilter"=>"Zkontrolujte rozsah, období a délku kanonické cesty.",
        "StructureMonitorTime"=>"Dotaz překročil časový limit. Zužte rozsah.",
        _=>FeedText.Error(error)
    };

    internal async Task StopAsync()
    {
        stopping=true;dialog?.Close();loadToken?.Cancel();detailToken?.Cancel();
        await Task.WhenAll(load,detail,mutation,exportWork);
    }

    private async Task ExportEvents()
    {
        try {if(operations.Scheduler is not {} scheduler)return;
            await ExportCenter.Show(this,operations,lifetime,dark,new Dictionary<string,ExportSource>
                {["Všechny události aktuálního filtru"]=ExportSources.Structure(scheduler.Catalog,filter)});}
        catch(Exception e) when(e is not OutOfMemoryException){status.Text="Export se nezdařil: "+e.Message;}
    }

    public override void ApplyTheme(ControlTokens colors,bool isDark)
    {
        base.ApplyTheme(colors,isDark);
        dark=isDark;
        ExplorerUi.Theme(Content,isDark);
        status.ForeColor=scopeSummary.ForeColor=colors.Muted;
        information.BackColor=colors.Panel;information.ForeColor=colors.Text;
    }
}
