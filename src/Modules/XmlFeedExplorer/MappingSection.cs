using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class MappingSection : ExplorerSectionView
{
    private readonly ExplorerOperations _operations;
    private readonly CancellationToken _lifetime;
    private readonly FluentTabControl _tabs = MappingTabs("MappingTabs", "Pracovní záložky mapování");
    private readonly Label _status = ExplorerUi.Label("");
    private readonly ExplorerGrid<MappingFeedSummary> _feeds;
    private MappingFeedSummary[] _feedRows = [];
    private MappingEditor? _editor;
    private Task _loading = Task.CompletedTask, _action = Task.CompletedTask;
    private bool _dark, _stopping;
    private SemanticSchema _schema = new(1, [], [], false);
    private readonly ExplorerWorkLayout _workLayout;

    public MappingSection(ExplorerOperations operations, CancellationToken lifetime, ExplorerWorkLayout workLayout)
        : base("Mapování", "Vazby mezi XML feedy a společnými poli.", fill: true)
    {
        _operations = operations;
        _lifetime = lifetime;
        _workLayout = workLayout;
        _feeds = new("MappingFeeds", "Mapovací profily registrovaných feedů", f => f.Id,
        [
            new("Feed", 230, f => f.Name),
            new("Skupiny", 148, f => f.Groups.Length == 0 ? "Bez skupiny" : f.Groups),
            new("Stav", 132, f => f.Latest == null ? "Bez mapování" : f.Drafts > 0 ? $"Koncepty · {f.Drafts}" : "Potvrzeno"),
            new("Potvrzená revize", 155, Confirmed),
            new("Vazby", 66, f => f.Latest?.Fields.ToString() ?? "—", f => f.Latest?.Fields),
            new("Poslední změna", 142, f => FeedText.Date(f.Latest?.Created), f => f.Latest?.Created),
            new("Aktuální struktura", 154, Compatibility),
            new("Snapshot", 86, f => f.SnapshotAvailable ? "Dostupný" : "Nedostupný")
        ]);
        ExplorerUi.ColumnKeys(_feeds,"feed","groups","state","confirmed","bindings","changed","structure","snapshot");
        _feeds.MultiSelect = false;

        var actions = ExplorerUi.Actions();
        Action(actions, "Otevřít editor", "MappingOpenEditor", 122, () => Begin(() => OpenSelected()), primary: true);
        Action(actions, "Historie revizí", "MappingRevisions", 116, () => Begin(Revisions));
        Action(actions, "Kopírovat profil", "MappingCopy", 124, () => Begin(Copy));
        Action(actions, "Import JSON", "MappingImportProfile", 106, () => Begin(ImportProfile));
        Action(actions, "Export JSON", "MappingExportProfile", 104, () => Begin(ExportProfile));
        Action(actions, "Obnovit", "MappingRefresh", 81, RefreshData);
        _feeds.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Begin(() => OpenSelected()); };
        _tabs.TabPages.Add(ExplorerUi.Tab("Mapovací profily", ExplorerUi.Rows((actions, false), (_feeds, true))));
        _tabs.TabPages.Add(ExplorerUi.Tab("Sémantické schéma", SchemaView()));
        Append(_tabs, fill: true);
        Append(_status);
    }

    private WorkingFeed? _workingFeed;
    private bool _selectWorking;

    /// <summary>Pracovní feed se v seznamu profilů vybere při další obnově, pokud ho uživatel změnil.</summary>
    internal void UseWorkingFeed(WorkingFeed? feed, bool apply)
    {
        bool rename = !apply && feed is not null && feed.Id == _workingFeed?.Id;
        _workingFeed = feed;
        if (rename) return; // přejmenování nemění čekající předvýběr
        _selectWorking = apply && feed is not null;
        if (_selectWorking && _feedRows.Any(row => row.Id == feed!.Id)) { _feeds.SelectId(feed!.Id); _selectWorking = false; }
    }

    internal void RefreshData()
    {
        if (!_stopping && _operations.Scheduler != null && _loading.IsCompleted) _loading = LoadSection();
    }

    private async Task LoadSection()
    {
        try
        {
            var data = await _operations.Read(c => (c.ReadMappingFeeds(), c.PrepareSemanticSchema()));
            if (_stopping || IsDisposed) return;
            _feedRows = data.Item1;
            _feeds.SetRows(_feedRows);
            if (_selectWorking && _workingFeed is { } working && _feedRows.Any(row => row.Id == working.Id))
            {
                _feeds.SelectId(working.Id);
                _selectWorking = false;
            }
            if (_feedRows.Length == 0 && _status.Text.Length == 0) _status.Text = "Mapování vyžaduje feed registrovaný v Knihovně.";
            _schema = data.Item2;
            ShowSchema();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { if (!_stopping && !IsDisposed) _status.Text = e.Message; }
    }

    private static string Confirmed(MappingFeedSummary row) => row.Confirmed is not { } r ? "—" :
        $"r{r.Number} · " + (row.ActiveRevision == r.Revision ? "v indexu" :
            row.PolicyRevision == r.Revision ? "v politice" : "poslední");

    private static string Compatibility(MappingFeedSummary row) =>
        row.Review ? "Vyžaduje kontrolu" :
        row.Compatible == false ? "Nekompatibilní" :
        row.Compatible == true ? "Kompatibilní" :
        row.Confirmed?.EvidenceHash is not { } known || row.CurrentHash == null ? "Neověřena" :
        known == row.CurrentHash ? "Potvrzený snapshot" :
        row.StructureObserved ? "Porovnejte struktury" : "Čeká na analýzu";

    private void Begin(Func<Task> work)
    {
        if (_stopping || !_action.IsCompleted) return;
        if (_operations.Scheduler == null) { _status.Text = "Katalog se inicializuje."; return; }
        _action = Act(work);
    }

    private async Task Act(Func<Task> work)
    {
        _status.Text = "";
        try { await work(); }
        catch (OperationCanceledException) { }
        catch (Exception e) { if (!_stopping && !IsDisposed) _status.Text = Error(e); }
        finally { if (!_stopping && !IsDisposed) RefreshData(); }
    }

    private MappingFeedSummary? SelectedFeed()
    {
        var feed = _feeds.SelectedItems.FirstOrDefault();
        if (feed == null) _status.Text = "Vyberte registrovaný feed.";
        return feed;
    }

    private async Task OpenSelected()
    {
        if (SelectedFeed() is not { } feed) return;
        var revision = feed.Latest is { } head ? await _operations.Read(c => c.LoadRevision(head.Revision)) : null;
        await Open(feed, revision, false);
    }

    internal void OpenStructureEvent(StructureEventDetail entry,StructureRevisionImpact? impact)=>Begin(async ()=>
    {
        var feed=await _operations.Read(c=>c.ReadMappingFeeds().SingleOrDefault(f=>f.Id==entry.Event.Feed));
        if(_stopping || !Visible) return;
        if(feed==null) {_status.Text="Feed pozorování už v katalogu není.";return;}
        bool useCurrent=!entry.SnapshotAvailable;
        if(useCurrent && !Confirm(this,"Snapshot tohoto pozorování není dostupný. Otevřít mapování s aktuálním dostupným snapshotem?",
            "Historický snapshot")) return;
        var selected=impact?.Revision??feed.Latest?.Revision;
        var data=selected is Guid id?await _operations.Read(c=>c.Revisions(feed.Id).FirstOrDefault(r=>r.RevisionId==id)):null;
        if(selected!=null && data==null) {_status.Text="Mapovací revize už není dostupná.";return;}
        _feeds.SelectId(feed.Id);
        await Open(feed,data,false,monitor:new(entry.Event,impact?.Fields.FirstOrDefault(),useCurrent));
    });

    private async Task Open(MappingFeedSummary feed, MappingRevision? revision, bool readOnly, MappingConfiguration? starting = null,
        MappingMonitorContext? monitor=null)
    {
        var data = await _operations.Read(c => (c.PrepareSemanticSchema(),
            revision is not null ? c.ReadMappingKeys(revision.RevisionId) : [],
            feed.Confirmed is { } confirmed ? c.LoadRevision(confirmed.Revision) : null));
        if (_stopping || IsDisposed || !Visible) return;
        using var editor = new MappingEditor(this, _operations, _lifetime, feed, data.Item1, revision, data.Item2,
            readOnly, data.Item3, starting, _dark,monitor);
        _workLayout.Bind(editor);
        _editor = editor;
        try { editor.ShowDialog(this); }
        finally
        {
            await editor.StopAsync();
            _editor = null;
        }
    }

    private async Task Revisions()
    {
        if (SelectedFeed() is not { } feed) return;
        var revisions = await _operations.Read(c => c.Revisions(feed.Id).OrderByDescending(r => r.Created).ToArray());
        if (_stopping || !Visible) return;
        using var dialog = ExplorerUi.Dialog(this, "Revize · " + feed.Name, new(877, 495));
        dialog.Name = "MappingRevisionHistory";
        var table = new ExplorerGrid<MappingRevision>("MappingRevisionRows", "Historie revizí", r => r.RevisionId,
        [
            new("Revize", 72, r => $"r{r.Number}"), new("Profil", 96, r => ShortId(r.ProfileId)),
            new("Stav", 145, r => r.Confirmed == null ? "Koncept" : r.Evidence == null ? "Historická" : "Potvrzená"),
            new("Vytvořena", 153, r => FeedText.Date(r.Created), r => r.Created),
            new("Potvrzena", 153, r => FeedText.Date(r.Confirmed), r => r.Confirmed),
            new("Vazby", 68, r => r.Plan.Fields.Length.ToString()),
            new("Snapshot", 95, r => r.Evidence?.Hash[..12] ?? "—")
        ]);
        table.MultiSelect = false;
        table.SetRows(revisions);
        if (revisions.Length > 0) table.SelectId(revisions[0].RevisionId);
        var actions = ExplorerUi.Actions();
        string? command = null;
        void Choose(string value)
        {
            if (table.SelectedItems.Count == 0) return;
            command = value;
            dialog.DialogResult = DialogResult.OK;
        }
        Action(actions, "Otevřít", "MappingOpenRevision", 86, () => Choose("open"), primary: true);
        Action(actions, "Upravit jako koncept", "MappingEditRevision", 151, () => Choose("edit"));
        Action(actions, "Zahodit koncept", "MappingDiscardRevision", 126, () => Choose("discard"));
        Action(actions, "Nastavit pro indexaci", "MappingUseRevision", 154, () => Choose("index"));
        Action(actions, "Export JSON", "MappingExportRevision", 100, () => Choose("export"));
        Action(actions, "Porovnat jednotky", "MappingCompareUnits",126,()=>Choose("units"));
        Action(actions, "Zavřít", "MappingCloseRevisions", 76, dialog.Close);
        table.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Choose("open"); };
        dialog.Controls.Add(ExplorerUi.Rows((table, true), (actions, false)));
        ExplorerUi.Theme(dialog, _dark);
        if (dialog.ShowDialog(this) != DialogResult.OK || table.SelectedItems.FirstOrDefault() is not { } selected) return;
        switch (command)
        {
            case "discard" when selected.Confirmed == null:
                if (Confirm(this, "Trvale odstranit uložený nepotvrzený koncept této revize?", "Zahodit koncept"))
                    await Run("odstranění konceptu", c => { c.DiscardEditorDraft(selected.RevisionId); return true; });
                break;
            case "discard":
                _status.Text = "Potvrzené revize jsou neměnné.";
                break;
            case "index" when selected.Evidence != null:
                if (Confirm(this, "Použít tuto revizi a její klíč při příští sémantické indexaci feedu? Aktuální generace zůstane k dispozici do bezpečné aktivace další generace.",
                    "Nastavení aktualizační politiky"))
                    await Run("nastavení sémantické indexace", c => { c.ConfigureSemanticIndex(selected.RevisionId); return true; });
                break;
            case "index":
                _status.Text = "Vyberte revizi potvrzenou se strukturálním důkazem.";
                break;
            case "export":
                await Export(selected.RevisionId);
                break;
            case "units":
                var previous=revisions.Where(r=>r.ProfileId==selected.ProfileId && r.Number<selected.Number)
                    .MaxBy(r=>r.Number);
                if(previous==null) _status.Text="Tato revize nemá předchozí revizi ve stejném profilu.";
                else CompareUnits(previous,selected);
                break;
            default:
                await Open(feed, selected, command == "open" && selected.Confirmed != null);
                break;
        }
    }

    private sealed record UnitChange(Guid Id,string Name,string Before,string After);

    private void CompareUnits(MappingRevision previous,MappingRevision current)
    {
        var before=previous.Plan.Fields.ToDictionary(f=>f.FieldId);
        var after=current.Plan.Fields.ToDictionary(f=>f.FieldId);
        var rows=before.Keys.Union(after.Keys).Select(id=>(Id:id,Before:before.GetValueOrDefault(id),After:after.GetValueOrDefault(id)))
            .Where(p=>p.Before?.Normalization!=null || p.After?.Normalization!=null)
            .Where(p=>!MappingWire.Encode(p.Before?.Normalization).AsSpan().SequenceEqual(MappingWire.Encode(p.After?.Normalization)) ||
                p.Before?.Culture!=p.After?.Culture)
            .Select(p=>new UnitChange(p.Id,p.After?.Name??p.Before!.Name,Describe(p.Before),Describe(p.After))).ToArray();
        using var dialog=ExplorerUi.Dialog(this,$"Normalizace jednotek · r{previous.Number} a r{current.Number}",new(970,580));
        var grid=new ExplorerGrid<UnitChange>("MappingUnitChanges","Změny normalizace",row=>row.Id,
            [new("Pole",160,row=>row.Name),new($"r{previous.Number}",360,row=>row.Before),new($"r{current.Number}",360,row=>row.After)]);
        grid.SetRows(rows);
        var details=new TextBox {Name="MappingUnitChangeDetails",Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical};
        grid.SelectionUpdated+=(_,_)=>details.Text=grid.SelectedItems.FirstOrDefault() is { } row?
            $"r{previous.Number}{Environment.NewLine}{row.Before}{Environment.NewLine}{Environment.NewLine}r{current.Number}{Environment.NewLine}{row.After}":"";
        var split=new ExplorerSplit("MappingUnitDiff",Orientation.Horizontal,124,110,43);
        split.Panel1.Controls.Add(grid);
        split.Panel2.Controls.Add(details);
        var actions=ExplorerUi.Actions();
        Action(actions,"Zavřít","MappingCloseUnitChanges",83,dialog.Close);
        if(rows.Length>0) grid.SelectId(rows[0].Id);
        dialog.Controls.Add(ExplorerUi.Rows((ExplorerUi.Label(rows.Length==0?"Pravidla jednotek jsou shodná.":$"Změněná pole · {rows.Length}"),false),
            (split,true),(actions,false)));
        ExplorerUi.Theme(dialog,_dark);
        dialog.ShowDialog(this);

        static string Describe(MappingField? field)=>UnitPresentation.Describe(field?.Normalization)+
            (field?.Normalization!=null?Environment.NewLine+"Kultura · "+(field.Culture.Length==0?"invariantní":field.Culture):"");
    }

    private async Task Copy()
    {
        if (SelectedFeed() is not { } target) return;
        var choices = _feedRows.Where(f => f.Id != target.Id && f.Latest != null).ToArray();
        if (choices.Length == 0) { _status.Text = "Žádný jiný feed nemá uloženou mapovací revizi."; return; }
        using var dialog = ExplorerUi.Dialog(this, "Kopírovat mapování do „" + target.Name + "“", new(630, 405));
        dialog.Name = "MappingCopyDialog";
        var feed = Options("MappingCopyFrom", "Zdrojový feed", choices, choices[0], f => f.Name);
        var from = new FluentComboBox { Name = "MappingCopyRevision", Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        long generation = 0;
        async Task LoadRevisions()
        {
            long request = ++generation;
            from.Items.Clear();
            try
            {
                Guid id = Value<MappingFeedSummary>(feed).Id;
                var list = await _operations.Read(c => c.Revisions(id).OrderByDescending(r => r.Created).ToArray());
                if (dialog.IsDisposed || request != generation || _stopping) return;
                from.Items.AddRange(list.Select(r => new Option<MappingRevision>(r,
                    $"{ShortId(r.ProfileId)} · r{r.Number} · {(r.Confirmed == null ? "koncept" : "potvrzená")}")).ToArray());
                if (from.Items.Count > 0) from.SelectedIndex = 0;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!dialog.IsDisposed && !_stopping) _status.Text = ex.Message; }
        }
        feed.SelectedIndexChanged += async (_, _) => await LoadRevisions();
        dialog.Shown += async (_, _) => await LoadRevisions();
        var fields = ExplorerUi.FormFields();
        ExplorerUi.Field(fields, "Zdrojový feed", feed);
        ExplorerUi.Field(fields, "Mapovací revize", from);
        var status = ExplorerUi.Label("Kopie se otevře jako nový koncept k ověření nad snapshotem cílového feedu.");
        if (!FinishDialog(dialog, fields, status, () => from.SelectedIndex >= 0, _dark)) return;
        var revision = Value<MappingRevision>(from);
        var data = await _operations.Read(c => (c.ReadMappingKeys(revision.RevisionId), c.ReadSemanticSchema()));
        var ids = data.Item2.Fields.Select(f => f.Id).ToHashSet();
        if (revision.Plan.Fields.Any(f => !ids.Contains(f.FieldId)))
        {
            _status.Text = Error(new InvalidDataException("MappingLegacyFields"));
            return;
        }
        await Open(target, null, false, new(1, revision.Plan, data.Item1, []));
    }

    private async Task<T> Run<T>(string name, Func<FeedCatalog, T> action)
    {
        try { return await _operations.Run(name, (scheduler, _) => Task.FromResult(action(scheduler.Catalog)), _lifetime, Error); }
        catch (InvalidOperationException error) { throw new MappingUiException(error.Message); }
    }

    private async Task ExportProfile()
    {
        if (SelectedFeed()?.Latest is not { } latest) return;
        await Export(latest.Revision);
    }

    private async Task Export(Guid revision)
    {
        if (ConfigurationFile(this, true, "mapovaci-profil.json") is not { } path) return;
        await Run("export konfigurace profilu", c => { File.WriteAllText(path, c.ExportMappingConfiguration(revision)); return true; });
        _status.Text = "Konfigurace profilu byla uložena.";
    }

    private async Task ImportProfile()
    {
        if (SelectedFeed() is not { } feed || ConfigurationFile(this, false) is not { } path) return;
        var json = await ReadConfigurationAsync(path, _lifetime);
        bool exclude = false, presentation = false;
        while (!_stopping)
        {
            var result = await Run("kontrola konfigurace profilu", c =>
            {
                try { return (Config: (MappingConfiguration?)c.ReadMappingConfiguration(json, presentation, exclude), Problem: ""); }
                catch (InvalidDataException e) when (e.Message is "SemanticPresentationConflict" or "SemanticConflict") { return (null, e.Message); }
            });
            if (_stopping) return;
            if (result.Config != null) { await Open(feed, null, false, result.Config); return; }
            if (result.Problem == "SemanticConflict")
            {
                if (!Confirm(this, "Některé identifikátory ve společném schématu chybí nebo mají jiný význam. " +
                    "Otevřít koncept bez těchto vazeb a odpovídajících částí klíče?", "Konflikt sémantických polí")) return;
                exclude = true;
            }
            else
            {
                if (!Confirm(this, "Stejné identifikátory mají místně jiné zobrazované údaje. " +
                    "Použít místní údaje a otevřít koncept?", "Konflikt názvů")) return;
                presentation = true;
            }
        }
    }

    public override void ApplyTheme(ControlTokens colors, bool dark)
    {
        base.ApplyTheme(colors, dark);
        _dark = dark;
        ExplorerUi.Theme(_tabs, dark);
        _feeds.UseTheme(dark);
        _status.ForeColor = colors.Muted;
        ApplySchemaTheme(dark);
    }

    public async Task StopAsync()
    {
        _stopping = true;
        if (_editor != null) await _editor.StopAsync();
        await Task.WhenAll(_action, _loading);
    }
}
