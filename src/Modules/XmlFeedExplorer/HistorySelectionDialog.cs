using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed record HistoryPreferences(Guid Feed,HistoryIdentity Identity,bool Candidates=false,HistoryValueOptions? Values=null);
internal sealed record HistorySelection(HistoryRequest Request,FeedLibrary Library,SemanticSchema Schema);

internal sealed class HistorySelectionDialog : Form
{
    private readonly ExplorerOperations operations;
    private readonly CancellationTokenSource closing;
    private readonly FluentComboBox feed,before,after;
    private readonly FluentButton more,accept;
    private readonly FluentCheckBox candidates,ignoreCase,trim,conditional;
    private readonly FluentComboBox[] keys;
    private readonly Label notice;
    private readonly ExplorerGrid<HistoryGeneration> inventory;
    private readonly ExplorerGrid<FeedAcquisitionEntry> receipts;
    private readonly ExplorerGrid<UpdateAttempt> attempts;
    private readonly List<HistoryGeneration> generations=[];
    private readonly HistoryValueSettings? valueSettings;
    private CancellationTokenSource? read;
    private long? cursor;
    private bool loading;
    private string? reason;
    internal HistoryRequest? Selection {get;private set;}
    /// <summary>Čitelný popis vybrané dvojice podle času získání, např. pro řádek rozsahu.</summary>
    internal string PairText=>Selection is {} chosen?$"{Acquired(chosen.Before)} → {Acquired(chosen.After)}":"";
    private string Acquired(Guid id)=>generations.FirstOrDefault(g=>g.Id==id) is {} g?When(g.Acquired):HistorySection.Short(id);

    internal HistorySelectionDialog(ExplorerOperations operations,Control owner,FeedLibrary library,SemanticSchema schema,
        HistoryPreferences? prefs,HistoryRequest? last,bool dark,CancellationToken token,bool values=false,Guid? workingFeed=null)
    {
        this.operations=operations;
        closing=CancellationTokenSource.CreateLinkedTokenSource(token);
        Name="HistoryScopeWindow";Text="Historické generace a identita";StartPosition=FormStartPosition.CenterParent;
        ClientSize=new(1080,655);MinimumSize=new(850,585);ShowInTaskbar=false;MaximizeBox=false;MinimizeBox=false;Padding=new(12);
        Font=owner.Font;
        AutoScaleDimensions=new(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        ExplorerUi.FitDialog(this,owner,new(850,585));
        feed=Options("HistoryFeed","Feed",library.Feeds,library.Feeds.FirstOrDefault(f=>f.Id==(prefs?.Feed??workingFeed))??library.Feeds.First(),f=>f.Name);
        before=ExplorerUi.Choice("HistoryBefore","Výchozí generace");
        after=ExplorerUi.Choice("HistoryAfter","Cílová generace");
        foreach(var box in new[]{feed,before,after}) {box.Dock=DockStyle.Fill;box.Margin=new(5,0,0,3);}
        notice=ExplorerUi.Label("");notice.Name="HistoryInventoryNotice";
        candidates=Check("Zahrnout kandidáty a Review","HistoryCandidates",prefs?.Candidates==true);
        ignoreCase=Check("Nerozlišovat velikost písmen","HistoryIgnoreCase",prefs?.Identity.IgnoreCase==true);
        trim=Check("Oříznout okrajové mezery","HistoryTrim",prefs?.Identity.Trim==true);
        conditional=Check("Povolit podmíněnou shodu identity","HistoryConditional",prefs?.Identity.AllowConditional==true);
        var ids=new Guid?[]{null}.Concat(schema.Fields.Where(f=>!f.Archived && f.Type==Interpretation.Text).Select(f=>(Guid?)f.Id)).ToArray();
        var previous=prefs?.Identity.Fields??schema.Fields.Where(f=>!f.Archived && f.Key=="gtin").Select(f=>f.Id).ToArray();
        keys=Enumerable.Range(0,4).Select(i=>
        {
            var box=Options($"HistoryKey{i+1}",$"Část klíče {i+1}",ids,i<previous.Length?previous[i]:null,
                id=>id==null?"Bez pole":schema.Fields.First(f=>f.Id==id).Name);
            box.Dock=DockStyle.None;box.Width=200;box.SelectedIndexChanged+=(_,_)=>UpdateButtons();return box;
        }).ToArray();
        var keyRow=ExplorerUi.Actions();keyRow.Controls.AddRange(keys);
        var settings=ExplorerUi.Actions();settings.Controls.AddRange([candidates,ignoreCase,trim,conditional]);
        inventory=new("HistoryGenerations","Indexové generace",g=>g.Id,
            [new("Akvizice",130,g=>When(g.Acquired),g=>g.Acquired),new("Indexace",130,g=>When(g.Index.Created),g=>g.Index.Created),
             new("Aktivace",130,g=>When(g.Index.Activated),g=>g.Index.Activated),new("Stav",136,g=>Kind(g.Kind)),
             new("Režim",85,g=>FeedText.Index(g.Index.Definition.Mode)),
             new("Záznamy",78,g=>g.Index.Completed==null?"—":g.Index.Records.ToString("N0"),g=>g.Index.Records),
             new("Generace",91,g=>HistorySection.Short(g.Id)),
             new("Revize",91,g=>g.Index.Identity.RevisionId is Guid revision?HistorySection.Short(revision):"—"),
             new("Snapshot",103,g=>g.SnapshotAvailable?"Dostupný":"Nedostupný")]);
        inventory.CellToolTipTextNeeded+=(_,e)=>
        {
            if(!inventory.TryItemAt(e.RowIndex,out var item)) return;
            if(e.ColumnIndex==6) e.ToolTipText=item.Id.ToString();
            if(e.ColumnIndex==7) e.ToolTipText=item.Index.Identity.RevisionId?.ToString();
        };
        receipts=new("HistoryReceipts","Poslední akvizice",r=>r.Id,
            [new("Čas akvizice",174,r=>When(r.Acquired)),new("Akvizice",276,r=>r.Id.ToString()),
             new("Stav indexu",345,r=>Receipt(r.Id)),new("Snapshot",116,r=>r.Availability=="Available"?"Dostupný":"Nedostupný")]);
        attempts=new("HistoryAttempts","Dokončené pokusy o aktualizaci",a=>a.Id,
            [new("Zahájení",174,a=>When(a.Started)),new("Dokončení",174,a=>When(a.Ended)),
             new("Operace",176,a=>FeedText.Operation(a.Operation)),new("Výsledek",185,a=>FeedText.State(a.State))]);
        var evidence=MappingTabs("HistoryInventoryTabs","Dostupná historická evidence");
        evidence.TabPages.Add(ExplorerUi.Tab("Indexové generace",inventory));
        evidence.TabPages.Add(ExplorerUi.Tab("Poslední akvizice",receipts));
        evidence.TabPages.Add(ExplorerUi.Tab("Pokusy o aktualizaci",attempts));
        if(values)
        {
            valueSettings=new("HistoryPair",schema,prefs?.Values);
            valueSettings.AddTabs(evidence);
        }
        var controls=ExplorerUi.Actions();
        more=HistorySection.Add(controls,"Starší generace","HistoryOlder",125,()=>LoadInventory(false,null));
        accept=HistorySection.Add(controls,"Použít výběr","HistoryAccept",122,Confirm,true);
        CancelButton=HistorySection.Add(controls,"Zavřít","HistoryScopeClose",86,Close);AcceptButton=accept;
        Controls.Add(ExplorerUi.Rows((Field("Feed",feed),false),(Field("Výchozí generace",before),false),
            (Field("Cílová generace",after),false),(ExplorerUi.Label("Identifikační klíč · až čtyři textová pole v pořadí"),false),
            (keyRow,false),(settings,false),(notice,false),(evidence,true),(controls,false)));
        candidates.CheckedChanged+=(_,_)=>Fill(null,false);
        feed.SelectedIndexChanged+=(_,_)=>LoadInventory(true,null);
        before.SelectedIndexChanged+=(_,_)=>UpdateButtons();
        after.SelectedIndexChanged+=(_,_)=>UpdateButtons();
        Shown+=(_,_)=>LoadInventory(true,last);
        FormClosed+=(_,_)=>closing.Cancel();
        ExplorerUi.Theme(this,dark);ExplorerUi.Theme(evidence,dark);
        inventory.UseTheme(dark);receipts.UseTheme(dark);attempts.UseTheme(dark);
        UpdateButtons();
    }

    private string Receipt(Guid id)
    {
        var matches=generations.Where(g=>g.Index.Identity.AcquisitionId==id).ToArray();
        if(matches.Any(g=>g.Activated)) return "Aktivovaná generace";
        if(matches.Any(g=>g.Available)) return "Kandidátní generace";
        if(matches.Any(g=>g.Kind==HistoryGenerationKind.Deleted)) return "Generace odstraněna";
        return cursor==null?"Bez doloženého indexu":"Bez indexu v načteném přehledu";
    }

    private static Control Field(string caption,Control control)
    {
        var row=new TableLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,ColumnCount=2};
        row.ColumnStyles.Add(new(SizeType.Absolute,137));row.ColumnStyles.Add(new(SizeType.Percent,100));
        row.Controls.Add(ExplorerUi.Label(caption),0,0);row.Controls.Add(control,1,0);return row;
    }
    private static FluentCheckBox Check(string label,string name,bool value)=>new(){Text=label,Name=name,AutoSize=true,Checked=value,
        Margin=new(4,5,12,4),AccessibleName=label};

    private async void LoadInventory(bool reset,HistoryRequest? last)
    {
        if(closing.IsCancellationRequested || feed.SelectedItem is not Option<LibraryFeed> choice) return;
        read?.Cancel();
        using var pending=CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
        read=pending;loading=true;
        if(reset)
        {
            generations.Clear();cursor=null;reason=null;inventory.SetRows([]);receipts.SetRows([]);attempts.SetRows([]);Fill(null,false);
        }
        UpdateButtons();notice.Text="Načítám historickou evidenci…";
        try
        {
            long start=cursor??long.MaxValue;
            var result=await operations.Read(c=>(Inventory:c.ReadHistoryInventory(choice.Value.Id,start,cancellation:pending.Token),
                Default:reset?c.DefaultHistoryPair(choice.Value.Id,pending.Token):default));
            pending.Token.ThrowIfCancellationRequested();
            var page=result.Inventory;
            generations.AddRange(page.Generations.Where(g=>generations.All(p=>p.Id!=g.Id)));
            cursor=page.NextGeneration;reason=page.DefaultUnavailable;
            inventory.SetRows(generations.ToArray());
            if(reset) {receipts.SetRows(page.Acquisitions.ToArray());attempts.SetRows(page.Attempts.ToArray());}
            (Guid? Before,Guid? After)? preferred=last?.Feed==choice.Value.Id?(last.Before,last.After):
                reset?(result.Default.Before?.Id,result.Default.After?.Id):null;
            Fill(preferred,reset);
        }
        catch(OperationCanceledException) { }
        catch(Exception) when(pending.IsCancellationRequested) { }
        catch(Exception error) {notice.Text=HistorySection.Error(error);}
        finally
        {
            if(read==pending)
            {
                read=null;loading=false;
                if(!closing.IsCancellationRequested) UpdateButtons();
            }
        }
    }

    private void Fill((Guid? Before,Guid? After)? preferred,bool reset)
    {
        Guid? first=preferred?.Before??Selected(before)?.Id;
        Guid? second=preferred?.After??Selected(after)?.Id;
        var list=generations.Where(g=>g.Available && (g.Activated || candidates.Checked)).ToArray();
        Fill(before,list,first);Fill(after,list,second);
        if(reset || reason!=null) notice.Text=reason switch
        {
            "HistoryNoActive"=>"Feed nemá aktivní index. Dostupné generace lze vybrat ručně.",
            "HistoryRetainedAway"=>"Předchozí odlišná aktivovaná generace už není v úložišti.",
            "HistoryNoEarlier"=>"Chybí předchozí dostupná aktivovaná generace s odlišnými zdrojovými daty.",
            _=>"Výchozí výběr používá aktivní a předchozí dostupnou generaci s odlišnými daty."
        };
        UpdateButtons();

        static void Fill(ComboBox box,HistoryGeneration[] items,Guid? selection)
        {
            box.BeginUpdate();
            try
            {
                box.Items.Clear();
                box.Items.AddRange(items.Select(g=>new Option<HistoryGeneration>(g,Description(g))).Cast<object>().ToArray());
                box.SelectedIndex=Array.FindIndex(items,g=>g.Id==selection);
                if(box.SelectedIndex<0) box.Text="";
            }
            finally {box.EndUpdate();}
        }
    }

    private Guid[] Keys()=>keys.Select(k=>(k.SelectedItem as Option<Guid?>)?.Value).OfType<Guid>().ToArray();
    private void UpdateButtons()
    {
        Guid[] parts=Keys();
        more.Enabled=!loading && cursor!=null;
        accept.Enabled=!loading && Selected(before) is {} a && Selected(after) is {} b && a.Id!=b.Id &&
            parts.Length>0 && parts.Distinct().Count()==parts.Length;
    }
    private void Confirm()
    {
        if(!accept.Enabled || feed.SelectedItem is not Option<LibraryFeed> f || Selected(before) is not {} a || Selected(after) is not {} b) return;
        var values=valueSettings?.Read();
        if(valueSettings!=null && values==null) {notice.Text="Zvolte 1 až 12 sledovaných polí a nezáporné tolerance.";return;}
        Selection=new(f.Value.Id,a.Id,b.Id,new(Keys(),ignoreCase.Checked,trim.Checked,conditional.Checked),candidates.Checked,values);
        DialogResult=DialogResult.OK;
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing) {closing.Cancel();closing.Dispose();}
        base.Dispose(disposing);
    }

    private static HistoryGeneration? Selected(ComboBox box)=>(box.SelectedItem as Option<HistoryGeneration>)?.Value;
    internal static string When(DateTimeOffset? time)=>time?.ToLocalTime().ToString("g")??"—";
    internal static string Kind(HistoryGenerationKind kind)=>kind switch
    {
        HistoryGenerationKind.Active=>"Aktivní",HistoryGenerationKind.Historical=>"Dříve aktivovaná",HistoryGenerationKind.Candidate=>"Kandidát",
        HistoryGenerationKind.Review=>"Review",HistoryGenerationKind.Deleted=>"Odstraněná",_=>"Nedostupná"
    };
    private static string Description(HistoryGeneration g)=>$"{When(g.Acquired)}  ·  {Kind(g.Kind)}  ·  {FeedText.Index(g.Index.Definition.Mode)}  ·  {g.Index.Records:N0} záznamů  ·  {g.Id.ToString()[..8]}";
}
