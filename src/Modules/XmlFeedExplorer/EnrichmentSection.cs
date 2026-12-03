using System.Text.Json;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed class EnrichmentSection : ExplorerSectionView
{
    private readonly ExplorerOperations operations;
    private readonly CancellationToken lifetime;
    private readonly Action<GenerationIdentity,string,long> viewer;
    private readonly FluentTabControl steps=MappingTabs("EnrichmentSteps","Obohacování dat – pracovní kroky");
    private readonly FluentTextBox inputText=ExplorerUi.TextBox("EnrichmentInput",maxLength:EnrichmentLimits.InputBytes,height:180);
    private readonly FluentCheckBox header=new(){Text="První řádek obsahuje záhlaví",Checked=true,AutoSize=true},
        all=new(){Text="Všechny feedy (nejvýše 32)",Checked=true,AutoSize=true},
        ignoreCase=new(){Text="Ignorovat velikost písmen",AutoSize=true},trim=new(){Text="Oříznout okrajové mezery",AutoSize=true},
        assumed=new(){Text="Povolit předpokládané jednotky (podmíněně)",AutoSize=true},
        historical=new(){Text="Povolit historické nedoložené jednotky (podmíněně)",AutoSize=true};
    private readonly FluentComboBox delimiter=ExplorerUi.Choice("EnrichmentDelimiter","Oddělovač"),
        strategy=ExplorerUi.Choice("EnrichmentStrategy","Strategie"),filter=ExplorerUi.Choice("EnrichmentFilter","Globální filtr"),
        presetsBox=ExplorerUi.Choice("EnrichmentPresets","Předvolby");
    // Editable tabular mapping needs native grid cells; there is no equivalent shared Fluent grid editor.
    private readonly DataGridView preview=Grid("EnrichmentPreview"),keys=Grid("EnrichmentKeys",false),fields=Grid("EnrichmentFields",false),
        results=Grid("EnrichmentResults");
    private readonly CheckedListBox feeds=new(){Dock=DockStyle.Fill,CheckOnClick=true,IntegralHeight=false},
        groups=new(){Dock=DockStyle.Fill,CheckOnClick=true,IntegralHeight=false};
    private readonly ListBox priority=new(){Dock=DockStyle.Fill,IntegralHeight=false};
    private readonly Label status=ExplorerUi.Label("Vložte tabulku nebo otevřete CSV/TSV. Původní data se nepřepisují."),summary=ExplorerUi.Label("");
    private readonly Dictionary<Guid,Guid[]> fieldPriorities=[];
    private readonly FluentTextBox assumeCurrency=ExplorerUi.TextBox("EnrichmentAssumeCurrency",maxLength:64),
        assumeTax=ExplorerUi.TextBox("EnrichmentAssumeTax",maxLength:64),assumeQuantity=ExplorerUi.TextBox("EnrichmentAssumeQuantity",maxLength:64);
    private readonly FluentCheckBox preserve=new(){Text="Zachovat původní vstupní sloupce v exportu",Checked=true,AutoSize=true};
    private readonly FluentComboBox reference=ExplorerUi.Choice("EnrichmentReference","Referenční zdroj");
    private readonly FluentTextBox emptyMarkers=ExplorerUi.TextBox("EnrichmentEmptyMarkers",maxLength:512);
    private EnrichmentPreset? restored;
    private List<EnrichmentPreset> presets=[];
    private FeedLibrary library=new([],[]);
    private SemanticSchema schema=new(1,[],[]);
    private EnrichmentInput? input;
    internal EnrichmentSession? Session {get;private set;}
    private EnrichmentRow[] loaded=[];
    private long? next;private EnrichmentFilter shownFilter;private string limit="";
    private Task work=Task.CompletedTask;private CancellationTokenSource? cancellation;private bool stopping,dark,ready;
    private Form? dialog;
    private readonly FluentButton cancelButton;
    internal event EventHandler? PreferencesChanged;
    internal event EventHandler? ExportRequested;
    internal EnrichmentPreset[] Preferences=>presets.ToArray();
    internal void Restore(EnrichmentPreset[]? value) {if(value is {Length:<=64}) {presets=value.ToList();RefreshPresets();}}
    internal EnrichmentFilter CurrentFilter=>filter.SelectedItem is EnrichmentFilter f?f:EnrichmentFilter.All;
    internal EnrichmentRow[] CurrentRows=>loaded;
    internal long[] SelectedRows=>results.SelectedCells.Cast<DataGridViewCell>().Select(c=>loaded[c.RowIndex].Position).Distinct().ToArray();

    internal EnrichmentSection(ExplorerOperations operations,CancellationToken lifetime,Action<GenerationIdentity,string,long> viewer)
        :base("Obohacování dat","",fill:true)
    {
        this.operations=operations;this.lifetime=lifetime;this.viewer=viewer;HideTitle();HideDescription();
        feeds.Name="EnrichmentFeeds";groups.Name="EnrichmentGroups";priority.Name="EnrichmentPriority";
        all.Name="EnrichmentAllFeeds";assumed.Name="EnrichmentAssumedUnits";historical.Name="EnrichmentHistoricalUnits";
        status.Name="EnrichmentStatus";summary.Name="EnrichmentSummary";
        filter.FormattingEnabled=true;filter.Format+=(_,e)=>{if(e.ListItem is EnrichmentFilter f)e.Value=f switch
            {EnrichmentFilter.All=>"Všechny vstupy",EnrichmentFilter.Found=>"Nalezené",EnrichmentFilter.NotFound=>"Nenalezené",
                EnrichmentFilter.Unverified=>"Neověřitelné",EnrichmentFilter.Ambiguous=>"Nejednoznačné",EnrichmentFilter.Conflicts=>"S konflikty",
                EnrichmentFilter.Missing=>"S chybějícími údaji",EnrichmentFilter.Conditional=>"S podmíněnými údaji",_=>"Ručně upravené"};};
        strategy.FormattingEnabled=true;strategy.Format+=(_,e)=>{if(e.ListItem is EnrichmentStrategy s)e.Value=s switch
            {EnrichmentStrategy.NoConflict=>"Bez výběru při konfliktu",EnrichmentStrategy.Priority=>"První použitelná hodnota podle priority",
                EnrichmentStrategy.Agreement=>"Pouze při shodě zdrojů",EnrichmentStrategy.SelectedSource=>"Pouze první vybraný zdroj",_=>"Pouze ruční výběr"};};
        delimiter.Items.AddRange(["Tabulátor","Středník","Čárka"]);delimiter.SelectedIndex=0;delimiter.Width=150;delimiter.Dock=DockStyle.None;
        strategy.Items.AddRange(Enum.GetValues<EnrichmentStrategy>().Cast<object>().ToArray());strategy.SelectedItem=EnrichmentStrategy.NoConflict;
        filter.Items.AddRange(Enum.GetValues<EnrichmentFilter>().Cast<object>().ToArray());filter.SelectedIndex=0;filter.Width=150;filter.Dock=DockStyle.None;
        var importActions=ExplorerUi.Actions();importActions.Controls.AddRange([header,delimiter]);
        Button(importActions,"Vložit schránku","EnrichmentPaste",()=>Begin(_=>{inputText.Text=Clipboard.GetText();return Import();}));
        Button(importActions,"Otevřít CSV/TSV…","EnrichmentFile",()=>Begin(LoadInput));
        Button(importActions,"Načíst náhled","EnrichmentPreviewRun",()=>Begin(_=>Import()));
        inputText.Dock=DockStyle.Fill;
        steps.TabPages.Add(ExplorerUi.Tab("1 · Vstup",ExplorerUi.Rows((importActions,false),(inputText,false),(preview,true))));
        keys.Columns.Add(new DataGridViewCheckBoxColumn{Name="Used",HeaderText="Použít",Width=65});
        keys.Columns.Add(new DataGridViewComboBoxColumn{Name="Column",HeaderText="Vstupní sloupec",Width=220});
        keys.Columns.Add(new DataGridViewComboBoxColumn{Name="Field",HeaderText="Sémantická identita",Width=260});
        keys.Height=145;keys.Dock=DockStyle.Top;
        var scope=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=2};
        scope.ColumnStyles.Add(new(SizeType.Percent,60));scope.ColumnStyles.Add(new(SizeType.Percent,40));
        scope.RowStyles.Add(new(SizeType.AutoSize));scope.RowStyles.Add(new(SizeType.Percent,100));
        scope.Controls.Add(ExplorerUi.Label("Jednotlivé feedy"),0,0);scope.Controls.Add(ExplorerUi.Label("Skupiny feedů"),1,0);
        scope.Controls.Add(feeds,0,1);scope.Controls.Add(groups,1,1);
        var identityActions=ExplorerUi.Actions();identityActions.Controls.AddRange([all,ignoreCase,trim]);
        steps.TabPages.Add(ExplorerUi.Tab("2 · Zdroje a klíč",ExplorerUi.Rows((keys,false),(identityActions,false),(scope,true))));
        fields.Columns.Add(new DataGridViewCheckBoxColumn{Name="Used",HeaderText="Použít",Width=65});
        fields.Columns.Add(new DataGridViewTextBoxColumn{Name="Name",HeaderText="Pole",Width=180,ReadOnly=true});
        fields.Columns.Add(new DataGridViewCheckBoxColumn{Name="Raw",HeaderText="Původní",Width=75});
        fields.Columns.Add(new DataGridViewComboBoxColumn{Name="Strategy",HeaderText="Strategie pole",Width=130,DataSource=new[]{"Výchozí"}.Concat(Enum.GetNames<EnrichmentStrategy>()).ToArray()});
        fields.Columns.Add(new DataGridViewComboBoxColumn{Name="InputColumn",HeaderText="Vstupní sloupec",Width=150});
        fields.Columns.Add(new DataGridViewComboBoxColumn{Name="InputMode",HeaderText="Zachování vstupu",Width=130,DataSource=Enum.GetNames<EnrichmentInputMode>()});
        fields.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name="Union",HeaderText="Sjednotit",Width=70,
            ToolTipText="Sjednocení respektuje strategii pole. Pouze ruční výběr nic nesjednocuje. První vybraný zdroj zůstává jediným zdrojem. Priorita omezuje sjednocení na zdroje v pořadí."
        });
        fields.Columns.Add(new DataGridViewCheckBoxColumn{Name="Deduplicate",HeaderText="Bez duplicit",Width=85});
        var fieldActions=ExplorerUi.Actions();Button(fieldActions,"Pole výše","EnrichmentFieldUp",()=>MoveItem(fields,-1));
        Button(fieldActions,"Pole níže","EnrichmentFieldDown",()=>MoveItem(fields,1));
        Button(fieldActions,"Priorita pro pole…","EnrichmentFieldPriority",FieldPriority);
        steps.TabPages.Add(ExplorerUi.Tab("3 · Výstupní pole",ExplorerUi.Rows((fieldActions,false),(fields,true))));
        var priorityActions=ExplorerUi.Actions();Button(priorityActions,"Zdroj výše","EnrichmentPriorityUp",()=>MoveItem(priority,-1));
        Button(priorityActions,"Zdroj níže","EnrichmentPriorityDown",()=>MoveItem(priority,1));
        var notes=ExplorerUi.Label("Při sjednocení platí stejná pravidla jako při výběru hodnoty. Priorita povoluje jen zdroje ve zvoleném pořadí.\nJediný zdroj nepřidává další přispěvatele a ruční režim ponechává výběr na vás.");
        steps.TabPages.Add(ExplorerUi.Tab("4 · Strategie",ExplorerUi.Rows((strategy,false),(notes,false),(assumed,false),(historical,false),
            (PriceOptions(),false),(preserve,false),(priorityActions,false),(priority,true))));
        var resultActions=ExplorerUi.Actions();resultActions.Controls.Add(filter);
        Button(resultActions,"Použít filtr","EnrichmentApply",()=>Begin(ct=>ShowPage(false,ct)));
        Button(resultActions,"Exportovat…","EnrichmentExport",()=>ExportRequested?.Invoke(this,EventArgs.Empty));
        Button(resultActions,"Obrázky…","EnrichmentImages",()=>Begin(async ct=>
        {
            if(Session is not {} session)return;
            var selected=SelectedRows.ToHashSet();var current=loaded;
            var filter=CurrentFilter;var definitions=schema;
            string[] scopes=selected.Count==0?["Načtené řádky","Všechny výsledky aktuálního filtru","Celý výsledek dohledání"]:
                ["Načtené řádky","Všechny výsledky aktuálního filtru","Celý výsledek dohledání","Vybrané řádky"];
            int range=ProductImageManager.Scope(this,dark,scopes);if(range<0)return;
            var snapshot=await session.WithExport(t=>Task.Run(()=>ProductImageSnapshots.FromEnrichment(session,definitions,Rows(t),t),t),ct);
            await ProductImageManager.Show(this,operations,snapshot,dark,ct);

            IEnumerable<EnrichmentRow> Rows(CancellationToken token)
            {
                if(range is 0 or 3)
                {
                    foreach(var row in current)if(range==0 || selected.Contains(row.Position))yield return row;
                    yield break;
                }
                long cursor=0;
                while(true)
                {
                    var fetched=session.Page(range==1?filter:EnrichmentFilter.All,cursor,cancellation:token);
                    foreach(var row in fetched.Rows)yield return row;
                    if(fetched.Next is not long after)yield break;
                    cursor=after;
                }
            }
        }));
        ExportRequested+=(_,_)=>Begin(async ct=>
        {
            if(Session is not {} session)return;
            var scopes=new Dictionary<string,ExportSource>
            {
                ["Celý výsledek dohledání"]=ExportSources.Enrichment(session),
                ["Všechny výsledky aktuálního filtru"]=ExportSources.Enrichment(session,CurrentFilter),
                ["Načtené řádky"]=ExportSources.Enrichment(session,currentPage:loaded)
            };
            if(SelectedRows.Length>0)scopes["Vybrané řádky"]=ExportSources.Enrichment(session,selected:SelectedRows);
            await ExportCenter.Show(this,operations,ct,dark,scopes,session.WithExport);
        });
        // Detail řádku otevře dvojklik nebo kontextová nabídka.
        GridMenu.Commands(results,[new("Kandidáti / upravit…","EnrichmentDetail",()=>Begin(Detail),
            ()=>work.IsCompleted && Session!=null && results.CurrentCell is {RowIndex:>=0} cell && cell.RowIndex<loaded.Length)],bold:true);
        results.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0) Begin(Detail);};
        // Další řádky výsledku se dočtou při posunu na konec tabulky.
        GridPaging.LoadOnScroll(results,()=>{if(next!=null && Session!=null && work.IsCompleted && !stopping) Begin(ct=>ShowPage(true,ct));});
        steps.TabPages.Add(ExplorerUi.Tab("5 · Výsledky",ExplorerUi.Rows((resultActions,false),(summary,false),(results,true))));
        var actions=ExplorerUi.Actions();
        Button(actions,"Dohledat produkty","EnrichmentRun",()=>Begin(Run),true);
        // Předvolby: výběr, použití a jedna nabídka pro správu místo pěti tlačítek.
        presetsBox.Width=180;presetsBox.Dock=DockStyle.None;actions.Controls.Add(presetsBox);
        Button(actions,"Použít předvolbu","EnrichmentPresetLoad",()=>{if(presetsBox.SelectedItem is Named p) Apply(presets.Single(x=>x.Id==p.Id));});
        var manage=ExplorerUi.Button("Předvolby ▾","EnrichmentPresetMenu",110);
        var menu=new ContextMenuStrip{Name="EnrichmentPresetActions"};
        bool Chosen()=>presetsBox.SelectedItem is Named;
        foreach(var (text,name,action,available) in new (string,string,Action,Func<bool>?)[]
        {
            ("Uložit předvolbu…","EnrichmentPresetSave",()=>SavePreset(false),null),
            ("Duplikovat…","EnrichmentPresetCopy",()=>SavePreset(true),Chosen),
            ("Přejmenovat…","EnrichmentPresetRename",RenamePreset,Chosen),
            ("Odstranit","EnrichmentPresetDelete",()=>{if(presetsBox.SelectedItem is Named p) {presets.RemoveAll(x=>x.Id==p.Id);Changed();}},Chosen)
        })
            menu.Items.Add(new ToolStripMenuItem(text,null,(_,_)=>action()){Name=name,Tag=available});
        menu.Opening+=(_,_)=>{menu.Font=manage.Font;foreach(ToolStripItem item in menu.Items) if(item.Tag is Func<bool> ready) item.Enabled=ready();};
        manage.ContextMenuStrip=menu;
        manage.Click+=(_,_)=>menu.Show(manage,new Point(0,manage.Height));
        Disposed+=(_,_)=>menu.Dispose();
        actions.Controls.Add(manage);
        cancelButton=ExplorerUi.Button("Zrušit","EnrichmentCancel",90);cancelButton.Click+=(_,_)=>cancellation?.Cancel();
        cancelButton.Visible=false;actions.Controls.Add(cancelButton);
        Append(ExplorerUi.Rows((actions,false),(status,false),(steps,true)),true);
        HistorySection.EnableClipboard(results,[0,3,4,5,6,7],status);
    }

    private static DataGridView Grid(string name,bool readOnly=true)=>new(){Name=name,AccessibleName=name,Dock=DockStyle.Fill,
        ReadOnly=readOnly,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoGenerateColumns=false,RowHeadersVisible=false,
        BackgroundColor=Color.White,BorderStyle=BorderStyle.None,SelectionMode=DataGridViewSelectionMode.CellSelect,EnableHeadersVisualStyles=false,
        AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.None,RowTemplate={Height=30},ClipboardCopyMode=DataGridViewClipboardCopyMode.Disable};
    private static void Button(FlowLayoutPanel bar,string text,string name,Action action,bool primary=false)
    {var b=ExplorerUi.Button(text,name,Math.Max(90,text.Length*7+18),primary);b.Click+=(_,_)=>action();bar.Controls.Add(b);}
    private sealed record Named(Guid Id,string Name) {public override string ToString()=>Name;}
    private sealed record Column(int Index,string Name) {public override string ToString()=>Name;}
    private async Task Import()
    {
        string text=inputText.Text;char sep=delimiter.SelectedIndex==0?'\t':delimiter.SelectedIndex==1?';':',';bool hasHeader=header.Checked;
        input=await Task.Run(()=>TabularInput.Read(text,sep,hasHeader),lifetime);
        preview.Columns.Clear();foreach(var label in input.Headers) preview.Columns.Add(Guid.NewGuid().ToString(),label);
        preview.Rows.Clear();foreach(var row in input.Rows.Take(50)) preview.Rows.Add(row.Select(x=>(object)(x??"" )).ToArray());
        ConfigureColumns();status.Text=$"Načteno {input.Rows.Length:N0} řádků, {input.Headers.Length} sloupců. Náhled prvních 50 řádků.";
    }
    private async Task LoadInput(CancellationToken ct)
    {
        using var file=new OpenFileDialog{Filter="Tabulka CSV/TSV/XLSX|*.csv;*.tsv;*.txt;*.xlsx",CheckFileExists=true};
        if(file.ShowDialog(this)!=DialogResult.OK) return;
        if(new FileInfo(file.FileName).Length>EnrichmentLimits.InputBytes) throw new InvalidDataException("InputBudget");
        if(Path.GetExtension(file.FileName).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))
        {
            var sheets=await Task.Run(()=>XlsxInput.Sheets(file.FileName),ct);
            using var chooser=ExplorerUi.Dialog(this,"List sešitu XLSX",new(500,180));var sheet=ExplorerUi.Choice("EnrichmentSheet","List XLSX");
            sheet.Items.AddRange(sheets.Cast<object>().ToArray());if(sheet.Items.Count>0)sheet.SelectedIndex=0;
            bool accepted=false;var bar=ExplorerUi.Actions();Button(bar,"Načíst list","EnrichmentSheetAccept",()=>{accepted=true;chooser.Close();});
            chooser.Controls.Add(ExplorerUi.Rows((sheet,false),(bar,false)));ExplorerUi.Theme(chooser,dark);chooser.ShowDialog(this);
            if(!accepted || sheet.SelectedItem is not string selected)return;
            bool hasHeader=header.Checked;input=await Task.Run(()=>XlsxInput.Read(file.FileName,selected,hasHeader),ct);
            preview.Columns.Clear();foreach(var h in input.Headers)preview.Columns.Add(Guid.NewGuid().ToString(),h);
            preview.Rows.Clear();foreach(var row in input.Rows.Take(50))preview.Rows.Add(row.Select(x=>(object)(x??"")).ToArray());
            ConfigureColumns();status.Text=$"XLSX: {input.Rows.Length:N0} řádků. "+string.Join(" ",input.Warnings.Take(3));return;
        }
        inputText.Text=await File.ReadAllTextAsync(file.FileName,ct);await Import();
    }
    internal void RefreshAvailability()
    {
        if(stopping || operations.Scheduler==null) return;
        Begin(async ct=>
        {
            var (newLibrary,newSchema)=await operations.Read(c=>(c.ReadLibrary(ct),c.ReadSemanticSchema()));
            if(ready && newLibrary.Feeds.Select(f=>(f.Id,f.Name)).SequenceEqual(library.Feeds.Select(f=>(f.Id,f.Name))) &&
                JsonSerializer.Serialize(newSchema)==JsonSerializer.Serialize(schema))return;
            library=newLibrary;schema=newSchema;
            if(!schema.Fields.Any(f=>!f.Archived && f.Type==RadimHub.XmlProcessing.Interpretation.Text))
            {status.Text="Nejprve nastavte sémantické schéma v sekci Mapování.";return;}
            ready=true;feeds.Items.Clear();groups.Items.Clear();priority.Items.Clear();keys.Rows.Clear();fields.Rows.Clear();
            reference.Items.Clear();reference.Items.Add(new Named(Guid.Empty,"Dle pořadí zdrojů"));reference.SelectedIndex=0;
            foreach(var f in library.Feeds) {feeds.Items.Add(new Named(f.Id,f.Name));priority.Items.Add(new Named(f.Id,f.Name));}
            foreach(var f in library.Feeds)reference.Items.Add(new Named(f.Id,f.Name));
            foreach(var g in library.Groups) groups.Items.Add(new Named(g.Id,g.Name));
            var identities=schema.Fields.Where(f=>!f.Archived && f.Type==RadimHub.XmlProcessing.Interpretation.Text).Select(f=>new Named(f.Id,f.Name)).ToArray();
            var keyFields=(DataGridViewComboBoxColumn)keys.Columns[2];keyFields.DataSource=identities;keyFields.ValueMember="Id";keyFields.DisplayMember="Name";
            Guid key=schema.Fields.FirstOrDefault(f=>f.Key=="gtin")?.Id??identities[0].Id;
            for(int i=0;i<4;i++) keys.Rows.Add(i==0,0,key);
            foreach(var f in schema.Fields.Where(f=>!f.Archived))
            {
                int at=fields.Rows.Add(new[]{"name","gtin","mpn","stock","gallery","net_height"}.Contains(f.Key),f.Name,false,"Výchozí",-1,
                    EnrichmentInputMode.Append.ToString(),false,false);fields.Rows[at].Tag=f.Id;
            }
            ConfigureColumns();
        });
    }
    private void ConfigureColumns()
    {
        var columns=new[]{new Column(-1,"Žádný")}.Concat((input?.Headers??["Sloupec 1"]).Select((h,i)=>new Column(i,h))).ToArray();
        foreach(var combo in new[]{(DataGridViewComboBoxColumn)keys.Columns[1],(DataGridViewComboBoxColumn)fields.Columns[4]})
        {combo.DataSource=columns;combo.ValueMember="Index";combo.DisplayMember="Name";}
        foreach(DataGridViewRow row in keys.Rows) if(row.Cells[1].Value==null) row.Cells[1].Value=0;
    }
    private EnrichmentPreset Configuration(Guid id,string name)
    {
        fields.EndEdit();keys.EndEdit();
        var output=fields.Rows.Cast<DataGridViewRow>().Where(r=>r.Cells[0].Value is true).Select(r=>
            new EnrichmentField((Guid)r.Tag!,r.Cells[2].Value is true,
                Enum.TryParse<EnrichmentStrategy>(r.Cells[3].Value?.ToString(),out var mode)?mode:null,
                fieldPriorities.GetValueOrDefault((Guid)r.Tag!),Convert.ToInt32(r.Cells[4].Value) is int col && col>=0?col:null,
                Enum.Parse<EnrichmentInputMode>(r.Cells[5].Value!.ToString()!),r.Cells[6].Value is true,r.Cells[7].Value is true)).ToArray();
        return new(id,name,new(feeds.CheckedItems.Cast<Named>().Select(x=>x.Id).ToArray(),groups.CheckedItems.Cast<Named>().Select(x=>x.Id).ToArray(),all.Checked),
            keys.Rows.Cast<DataGridViewRow>().Where(r=>r.Cells[0].Value is true).Select(r=>new EnrichmentKey(Convert.ToInt32(r.Cells[1].Value),(Guid)r.Cells[2].Value!)).ToArray(),
            output,priority.Items.Cast<Named>().Select(x=>x.Id).ToArray(),(EnrichmentStrategy)strategy.SelectedItem!,IgnoreCase:ignoreCase.Checked,
            Trim:trim.Checked,AllowAssumedUnits:assumed.Checked,AllowHistoricalUnits:historical.Checked,
            Reference:reference.SelectedItem is Named {Id:var referenceId} && referenceId!=Guid.Empty?referenceId:null,
            PreserveInputs:preserve.Checked,EmptyMarkers:emptyMarkers.Text.Length==0?null:emptyMarkers.Text.Split(';'),
            Price:new(restored?.Price?.Currency,restored?.Price?.TaxBasis,restored?.Price?.QuantityBasis,
                string.IsNullOrEmpty(assumeCurrency.Text)?null:assumeCurrency.Text,string.IsNullOrEmpty(assumeTax.Text)?null:assumeTax.Text,
                string.IsNullOrEmpty(assumeQuantity.Text)?null:assumeQuantity.Text));
    }
    private async Task Run(CancellationToken ct)
    {
        if(input==null) await Import();var preset=Configuration(Guid.NewGuid(),"Aktuální");
        if(Session!=null) {await Session.DisposeAsync();Session=null;}
        Session=await operations.Run("obohacování dat",(s,t)=>Task.Run(()=>s.Catalog.Enrich(input!,preset,cancellation:t),t),ct);
        await ShowPage(false,ct);steps.SelectedIndex=4;
    }
    /// <summary>Načte první stránku výsledků použitého filtru, nebo při posunu připojí další.</summary>
    private async Task ShowPage(bool append,CancellationToken ct)
    {
        if(Session==null || append && next==null) return;
        var run=Session;
        if(!append) shownFilter=CurrentFilter;
        var chosen=shownFilter;long cursor=append?next!.Value:0;
        if(append) status.Text="Načítám další řádky…";
        var data=await Task.Run(()=>run.Page(chosen,cursor,cancellation:ct),ct);
        ct.ThrowIfCancellationRequested();
        next=data.Next;
        if(!append)
        {
            var totals=await Task.Run(()=>run.Summary(ct),ct);
            loaded=[];
            results.Rows.Clear();results.Columns.Clear();
            foreach(string label in new[]{"Vstupní řádek","Identita","Stav","Feedů","Záznamů","Konfliktů","Chybí","Podmíněné"}
                .Concat(run.Preset.Fields.Select(f=>schema.Fields.First(x=>x.Id==f.Field).Name))) results.Columns.Add(Guid.NewGuid().ToString(),label);
            foreach(DataGridViewColumn c in results.Columns){c.Width=c.Index switch{0=>95,1=>125,2=>225,3 or 4 or 5 or 6 or 7=>75,_=>170};
                c.SortMode=DataGridViewColumnSortMode.NotSortable;}
            summary.Text=$"Vstupy {totals.Inputs:N0} · identity {totals.UniqueIdentities:N0} · nalezené {totals.Found:N0} · nenalezené {totals.NotFound:N0} · neověřitelné {totals.Unverified:N0} · nejednoznačné {totals.Ambiguous:N0}\n"+
                $"Vybrané buňky {totals.Selected:N0} · konflikty {totals.Conflicts:N0} · chybějící {totals.Missing:N0} · ruční {totals.Manual:N0}";
            limit=totals.Limit==null?"":" · Neúplný výsledek ("+AnalysisSection.LimitText(totals.Limit)+")";
        }
        loaded=[..loaded,..data.Rows];
        foreach(var row in data.Rows) results.Rows.Add(new object[]{row.Position,row.Identity,StatusText(row.Status)+
            (!row.Complete && row.Status is EnrichmentStatus.Found or EnrichmentStatus.MultipleFeeds?" · neúplný důkaz":""),row.Feeds,row.Records,row.Conflicts,row.Missing,row.Conditional}
            .Concat(row.Cells.Select(c=>(object)(IndexedValuePresentation.Display(c.Values,c.Omissions)+(c.Conflict?" ⚠":"")+(c.Conditional?" *":"")))).ToArray());
        status.Text=$"Načtené řádky: {loaded.Length:N0}"+(next!=null?" · další se načtou při posunu":"")+
            limit;
    }
    private async Task Detail(CancellationToken ct)
    {
        if(Session==null || results.CurrentCell is not {} current || current.RowIndex>=loaded.Length) return;
        var run=Session;var row=loaded[current.RowIndex];int fieldIndex=Math.Clamp(current.ColumnIndex-8,0,run.Preset.Fields.Length-1);
        Guid field=run.Preset.Fields[fieldIndex].Field;
        using var window=ExplorerUi.Dialog(this,"Kandidáti · "+schema.Fields.First(f=>f.Id==field).Name,new(1080,680));dialog=window;
        window.Name="EnrichmentCandidateWindow";
        var grid=Grid("EnrichmentCandidates");foreach(string label in new[]{"Zdroj","Původní","Interpretovaná","Stav","Jednotka"}) grid.Columns.Add(label,label);
        var info=ExplorerUi.Label("Priorita zdroje není důkaz správnosti. Výběr ponechá konflikt viditelný.");
        var manual=ExplorerUi.TextBox("EnrichmentManualValue",height:74,maxLength:EnrichmentLimits.ValueCharacters);manual.Dock=DockStyle.Top;
        EnrichmentCandidate[] candidates=[];long after=0;Task detailWork=Task.CompletedTask;
        var choose=ExplorerUi.Button("Vybrat kandidáta","EnrichmentChooseCandidate",132);
        void Selectable()=>choose.Enabled=grid.CurrentCell is {RowIndex:>=0} cell && cell.RowIndex<candidates.Length && candidates[cell.RowIndex].CanSelect;
        grid.SelectionChanged+=(_,_)=>Selectable();
        async Task ReadCandidates() {candidates=await Task.Run(()=>run.Candidates(row.Key,field,after),ct);grid.Rows.Clear();
            foreach(var c in candidates) grid.Rows.Add(library.Feeds.FirstOrDefault(f=>f.Id==c.Record.Identity.FeedId)?.Name??c.Record.Identity.FeedId.ToString(),
                IndexedValuePresentation.Display(c.Original,IndexedValueEvidence.Select(c.Omissions,true)),
                IndexedValuePresentation.Display(c.Interpreted,c.Omissions),AnalysisSection.CellStatus(c.Cell),c.Cell.Unit??"");
            Selectable();}
        var actions=ExplorerUi.Actions();
        choose.Click+=(_,_)=>{if(choose.Enabled && grid.CurrentCell is {} cell){run.Edit(row.Position,field,candidates[cell.RowIndex].Cursor);window.Close();}};
        actions.Controls.Add(choose);
        Button(actions,"Zadat ručně","EnrichmentEnterValue",()=>{run.Edit(row.Position,field,entered:manual.Text);window.Close();});
        Button(actions,"Obnovit automaticky","EnrichmentResetValue",()=>{run.Edit(row.Position,field,reset:true);window.Close();});
        AsyncButton("Další kandidáti","EnrichmentMoreCandidates",async ()=>{if(candidates.Length>0){after=candidates[^1].Cursor;await ReadCandidates();}});
        AsyncButton("Otevřít záznam","EnrichmentOpenRecord",async ()=>
        {
            if(grid.CurrentCell is not {} cell) return;var candidate=candidates[cell.RowIndex];
            await HistorySection.OpenHistoricalRecord(window,operations,lifetime,viewer,f=>f.ShowDialog(window),dark,run.RecordNavigation,candidate.Record,
                candidate.Path,candidate.Occurrence,schema,library,ct);
        });
        Button(actions,"Zavřít","EnrichmentDetailClose",window.Close);
        window.Controls.Add(ExplorerUi.Rows((info,false),(grid,true),(manual,false),(actions,false)));ExplorerUi.Theme(window,dark);
        try {await ReadCandidates();window.ShowDialog(this);}finally {dialog=null;await detailWork;}
        await ShowPage(false,ct);
        void AsyncButton(string text,string name,Func<Task> action)
        {Button(actions,text,name,()=>{if(!detailWork.IsCompleted)return;detailWork=Execute();
            async Task Execute(){try{await action();}catch(OperationCanceledException){}catch(Exception e){if(!info.IsDisposed)info.Text=e.Message;}}});}
    }
    private void FieldPriority()
    {
        if(fields.CurrentCell==null) return;Guid id=(Guid)fields.Rows[fields.CurrentCell.RowIndex].Tag!;
        using var window=ExplorerUi.Dialog(this,"Priorita zdrojů pro pole",new(560,480));
        var list=new ListBox{Dock=DockStyle.Fill};var ordered=fieldPriorities.GetValueOrDefault(id)??priority.Items.Cast<Named>().Select(x=>x.Id).ToArray();
        foreach(Guid feed in ordered) if(library.Feeds.FirstOrDefault(f=>f.Id==feed) is {} f) list.Items.Add(new Named(f.Id,f.Name));
        var bar=ExplorerUi.Actions();Button(bar,"Výše","FieldPriorityUp",()=>MoveItem(list,-1));Button(bar,"Níže","FieldPriorityDown",()=>MoveItem(list,1));
        Button(bar,"Použít","FieldPrioritySave",()=>{fieldPriorities[id]=list.Items.Cast<Named>().Select(x=>x.Id).ToArray();window.Close();});
        Button(bar,"Globální priorita","FieldPriorityReset",()=>{fieldPriorities.Remove(id);window.Close();});
        window.Controls.Add(ExplorerUi.Rows((list,true),(bar,false)));ExplorerUi.Theme(window,dark);window.ShowDialog(this);
    }
    private void SavePreset(bool duplicate)
    {
        string? name=Ask("Název předvolby",presetsBox.SelectedItem?.ToString()??"Moje obohacování");if(name==null)return;
        Guid id=!duplicate && presetsBox.SelectedItem is Named old?old.Id:Guid.NewGuid();
        var p=Configuration(id,name);presets.RemoveAll(x=>x.Id==id);presets.Add(p);Changed();
    }
    private void RenamePreset() {if(presetsBox.SelectedItem is not Named p)return;string? name=Ask("Přejmenovat předvolbu",p.Name);
        if(name!=null){int at=presets.FindIndex(x=>x.Id==p.Id);presets[at]=presets[at] with {Name=name};Changed();}}
    private string? Ask(string title,string initial)
    {using var form=ExplorerUi.Dialog(this,title,new(500,160));form.Name="EnrichmentPresetWindow";var text=ExplorerUi.TextBox("PresetName",initial,maxLength:100);string? value=null;
        var bar=ExplorerUi.Actions();Button(bar,"Uložit","PresetAccept",()=>{if(!string.IsNullOrWhiteSpace(text.Text)){value=text.Text;form.Close();}});
        form.Controls.Add(ExplorerUi.Rows((text,false),(bar,false)));ExplorerUi.Theme(form,dark);form.ShowDialog(this);return value;}
    private void Apply(EnrichmentPreset p)
    {
        restored=p;preserve.Checked=p.PreserveInputs;assumeCurrency.Text=p.Price?.AssumeCurrency??"";assumeTax.Text=p.Price?.AssumeTaxBasis??"";
        assumeQuantity.Text=p.Price?.AssumeQuantityBasis??"";
        emptyMarkers.Text=string.Join(';',p.EmptyMarkers??[]);reference.SelectedItem=reference.Items.Cast<Named>().FirstOrDefault(f=>f.Id==(p.Reference??Guid.Empty));
        all.Checked=p.Scope.All;ignoreCase.Checked=p.IgnoreCase;trim.Checked=p.Trim;assumed.Checked=p.AllowAssumedUnits;historical.Checked=p.AllowHistoricalUnits;
        strategy.SelectedItem=p.Strategy;fieldPriorities.Clear();
        for(int i=0;i<feeds.Items.Count;i++) feeds.SetItemChecked(i,p.Scope.Feeds?.Contains(((Named)feeds.Items[i]).Id)==true);
        for(int i=0;i<groups.Items.Count;i++) groups.SetItemChecked(i,p.Scope.Groups?.Contains(((Named)groups.Items[i]).Id)==true);
        var names=priority.Items.Cast<Named>().ToArray();priority.Items.Clear();
        foreach(var item in names.OrderBy(f=>{int at=Array.IndexOf(p.Priority,f.Id);return at<0?int.MaxValue:at;})) priority.Items.Add(item);
        for(int i=0;i<keys.Rows.Count;i++){keys.Rows[i].Cells[0].Value=i<p.Keys.Length;if(i<p.Keys.Length){keys.Rows[i].Cells[1].Value=p.Keys[i].Column;keys.Rows[i].Cells[2].Value=p.Keys[i].Field;}}
        foreach(DataGridViewRow row in fields.Rows)
        {var f=p.Fields.FirstOrDefault(x=>x.Field==(Guid)row.Tag!);row.Cells[0].Value=f!=null;if(f==null)continue;
            row.Cells[2].Value=f.Raw;row.Cells[3].Value=f.Strategy?.ToString()??"Výchozí";row.Cells[4].Value=f.InputColumn??-1;
            row.Cells[5].Value=f.InputMode.ToString();row.Cells[6].Value=f.Union;row.Cells[7].Value=f.Deduplicate;if(f.Priority!=null)fieldPriorities[f.Field]=f.Priority;}
        var ordered=fields.Rows.Cast<DataGridViewRow>().OrderBy(r=>{int at=Array.FindIndex(p.Fields,f=>f.Field==(Guid)r.Tag!);return at<0?int.MaxValue:at;}).ToArray();
        fields.Rows.Clear();fields.Rows.AddRange(ordered);
    }
    private Control PriceOptions()
    {var form=ExplorerUi.FormFields();ExplorerUi.Field(form,"Referenční zdroj",reference);ExplorerUi.Field(form,"Předpokládaná měna",assumeCurrency);
        ExplorerUi.Field(form,"Předpokládaný daňový základ",assumeTax);ExplorerUi.Field(form,"Předpokládaný množstevní základ",assumeQuantity);
        ExplorerUi.Field(form,"Prázdné značky (oddělené ;)",emptyMarkers);return form;}
    private void Changed(){RefreshPresets();PreferencesChanged?.Invoke(this,EventArgs.Empty);}
    private static string StatusText(EnrichmentStatus status)=>status switch{EnrichmentStatus.Found=>"Nalezeno",EnrichmentStatus.MultipleFeeds=>"Více dodavatelů",
        EnrichmentStatus.Ambiguous=>"Nejednoznačné",EnrichmentStatus.NotFound=>"Nenalezeno",EnrichmentStatus.Unverified=>"Neověřitelné",_=>"Prázdná identita"};
    private void RefreshPresets(){presetsBox.Items.Clear();foreach(var p in presets)presetsBox.Items.Add(new Named(p.Id,p.Name));if(presetsBox.Items.Count>0)presetsBox.SelectedIndex=0;}
    private static void MoveItem(ListBox list,int delta){int at=list.SelectedIndex;if(at<0 || at+delta<0 || at+delta>=list.Items.Count)return;var item=list.Items[at];list.Items.RemoveAt(at);list.Items.Insert(at+delta,item);list.SelectedIndex=at+delta;}
    private static void MoveItem(DataGridView grid,int delta){int at=grid.CurrentCell?.RowIndex??-1;if(at<0 || at+delta<0 || at+delta>=grid.Rows.Count)return;
        var row=grid.Rows[at];grid.Rows.RemoveAt(at);grid.Rows.Insert(at+delta,row);grid.CurrentCell=row.Cells[1];}
    private void Begin(Func<CancellationToken,Task> action)
    {if(stopping || !work.IsCompleted)return;cancellation?.Dispose();cancellation=CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        ExplorerUi.Running(cancelButton,true);
        work=Execute();async Task Execute(){bool done=false;try{await action(cancellation.Token);done=true;}catch(OperationCanceledException){status.Text="Operace zrušena.";}
            catch(Exception e){status.Text="Operace se nezdařila: "+e.Message;}
            finally{if(!stopping) ExplorerUi.Running(cancelButton,false);
                // Po chybě nebo zrušení se další řádky samy znovu nenačítají.
                if(!stopping && done) GridPaging.Check(results);}}}
    internal async Task StopAsync(){stopping=true;dialog?.Close();cancellation?.Cancel();await work;if(Session!=null){await Session.DisposeAsync();Session=null;}}
    public override void ApplyTheme(ControlTokens colors,bool dark){base.ApplyTheme(colors,dark);this.dark=dark;ExplorerUi.Theme(Content,dark);}
}
