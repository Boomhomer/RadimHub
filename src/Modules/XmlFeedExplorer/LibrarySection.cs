using RadimHub.Controls;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal enum LibraryUpdateScope { All, Selected, Group }

internal sealed class LibrarySection : ExplorerSectionView
{
    private sealed record GroupFilter(Guid? Group, bool Ungrouped, string Text)
    {
        public string? Key => Ungrouped ? "ungrouped" : Group?.ToString();
    }
    private sealed record StateFilter(UpdateState? State, bool All, bool Attention, string Text);
    private sealed record Row(Guid Id, UpdateState? State, string Name, string Groups, string Kind, string Source,
        DateTimeOffset? Checked, DateTimeOffset? Updated, bool Automatic, string Mode, long? Bytes,
        long? Records, string Index, string Addresses, FeedAttentionItem? Attention,FeedStructureAlert? Structure, bool WaitingForFirst);

    private static readonly UpdateOperation[] Operations =
        [UpdateOperation.Check, UpdateOperation.IfChanged, UpdateOperation.Fetch, UpdateOperation.Reindex, UpdateOperation.Full];
    private readonly ExplorerOperations _operations;
    private readonly FluentComboBox _groups = ExplorerUi.Choice("FilterGroup", "Skupina");
    private readonly FluentComboBox _states = ExplorerUi.Choice("FilterFeedState", "Stav feedu");
    private readonly FluentTextBox _search = ExplorerUi.TextBox("SearchFeeds", maxLength: 256);
    private readonly Label _message = ExplorerUi.Label("Načítání katalogu…");
    private readonly ExplorerGrid<Row> _grid;
    private readonly FluentButton _add, _manage, _detail, _structure;
    private readonly FluentSplitButton _update;
    private readonly ToolTip _updateTip = new();
    private readonly ContextMenuStrip _updateMenu = new() { ShowImageMargin = false, ShowCheckMargin = true };
    private readonly Dictionary<LibraryUpdateScope, ToolStripMenuItem> _scopeItems = [];
    private readonly ContextMenuStrip _actions = new() { ShowImageMargin = false };
    private FeedLibrary? _library;
    private UpdateQueueItem[] _queue = [];
    private long _detailRequest, _detailNavigation;
    private Guid? _selectedFeed;
    private Guid? _restoreFeed;
    private bool _dark, _busy, _groupLoading;
    // Výběr změněný programem (obnovení, filtr, obnovení dat) není volbou uživatele.
    private int _programmatic;

    public event EventHandler? RefreshRequested;
    public event EventHandler? GroupChanged;
    public event EventHandler? FeedPreferenceChanged;
    /// <summary>Uživatel vybral feed v tabulce (změnou výběru nebo kliknutím na vybraný řádek).</summary>
    public event EventHandler<Guid>? FeedChosen;
    public event EventHandler? UpdateScopeChanged;
    public string? PreferredGroup { get; private set; }
    public Guid? PreferredFeed { get; private set; }
    public LibraryUpdateScope UpdateScope { get; private set; }

    public LibrarySection(ExplorerOperations operations,Action<Guid> openStructure) : base("Knihovna", "Správa XML feedů, zdrojů a aktualizací.", fill: true)
    {
        _operations = operations;
        _grid = new("FeedLibraryGrid", "Knihovna XML feedů", row => row.Id,
        [
            new("Stav", 166, row => row.WaitingForFirst ? "Čeká na první stažení" : FeedText.State(row.State)),
            new("Název feedu", 177, row => row.Name),
            new("Skupiny", 136, row => row.Groups),
            new("Typ zdroje", 100, row => row.Kind),
            new("Prioritní zdroj", 160, row => row.Source),
            new("Poslední kontrola", 149, row => FeedText.Date(row.Checked), row => row.Checked),
            new("Úspěšná aktualizace", 163, row => FeedText.Date(row.Updated), row => row.Updated),
            new("Automatika", 92, row => row.Automatic ? "Zapnutá" : "Vypnutá"),
            new("Režim indexace", 110, row => row.Mode),
            new("Snapshot", 112, row => row.Bytes is long bytes ? FeedText.Bytes(bytes) : FeedText.Never, row => row.Bytes),
            new("Záznamů", 110, row => row.Records?.ToString("N0") ?? FeedText.Unavailable, row => row.Records),
            new("Index", 174, row => row.Index),
            new("Nové změny XML",146,row=>row.Structure is {} alert?$"{alert.Unreviewed:N0}  ·  {StructurePresentation.Importance(alert.Highest??StructureImportance.Unknown)}":"—",
                row=>row.Structure?.Unreviewed??0)
        ], (row, dark) => FeedText.StateInk(row.State, dark));
        ExplorerUi.ColumnKeys(_grid, "status", "feed-name", "groups", "source-type", "source", "checked", "updated",
            "automatic", "index-mode", "snapshot", "records", "index-status","structure-changes");
        var structureColumn=_grid.Columns["structure-changes"]!;
        structureColumn.DisplayIndex=2;
        _grid.CellToolTipTextNeeded+=(_,e)=>
        {
            if (!_grid.TryItemAt(e.RowIndex, out var row)) return;
            if (e.ColumnIndex == _grid.Columns["source"]!.Index) e.ToolTipText = row.Addresses.Split('\n')[0];
            if(e.ColumnIndex==structureColumn.Index && row.Structure is {} alert)
                e.ToolTipText=$"Nezkontrolované {alert.Unreviewed:N0} · kritické {alert.Critical:N0} · poslední pozorování {FeedText.Date(alert.LastObserved)}";
        };
        _grid.MultiSelect = true;
        _grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await OpenDetail(); };
        // Klik na už vybraný řádek výběr nemění, ale je volbou feedu (např. po zrušení pracovního feedu).
        _grid.CellMouseClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.Button == MouseButtons.Left && _programmatic == 0 && _grid.SelectedItems is [var row])
                FeedChosen?.Invoke(this, row.Id);
        };
        _grid.SelectionUpdated += (_, _) =>
        {
            Guid? selected = _grid.SelectedRows.Count == 1 ? _grid.SelectedItems.FirstOrDefault()?.Id : null;
            bool changed = _selectedFeed != selected;
            if (changed) _detailRequest++;
            _selectedFeed = selected;
            if (changed && _programmatic == 0 && selected is Guid chosen) FeedChosen?.Invoke(this, chosen);
            if (selected is not null && PreferredFeed != selected)
            {
                _restoreFeed = null;
                PreferredFeed = selected;
                FeedPreferenceChanged?.Invoke(this, EventArgs.Empty);
            }
            EnableActions();
        };
        _message.Name = "LibraryMessage";
        Content.SizeChanged += (_, _) => _message.MaximumSize = new(Math.Max(100, Content.ClientSize.Width), 0);
        VisibleChanged += (_, _) => { if (!Visible) _detailNavigation++; else SelectRestoredFeed(); };
        _grid.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.Handled = e.SuppressKeyPress = true;
            await OpenDetail();
        };

        var actions = ExplorerUi.Actions();
        _add = ExplorerUi.Button("Přidat feed", "AddFeed", 112, primary: true);
        _manage = ExplorerUi.Button("Správa skupin", "ManageGroups", 128);
        _detail = ExplorerUi.Button("Detail feedu", "OpenFeedDetail", 114);
        _update = new("⟳  Aktualizovat", "Rozsah a pokročilé operace aktualizace")
            { Name = "FeedUpdateSplit", Margin = new(0, 0, 6, 4) };
        _update.ActionButton.Name = "FeedOperations";
        _update.ActionButton.AccessibleName = "Aktualizovat";
        _update.MenuButton.Name = "FeedUpdateMenu";
        _structure = MappingPresentation.MappingButton("Strukturální změny","LibraryStructure",143);
        _structure.Click+=(_,_)=>OpenStructure();
        actions.Controls.AddRange([_add, _manage, _detail, _update,_structure]);
        _add.Click += async (_, _) => await Create();
        _manage.Click += (_, _) =>
        {
            if (_library is not null && GroupEditor.Show(this, _operations, _dark, _library))
                RefreshRequested?.Invoke(this, EventArgs.Empty);
        };
        _detail.Click += async (_, _) => await OpenDetail();
        _update.ActionButton.Click += async (_, _) =>
        {
            var feeds = StandardFeeds();
            await Queue(new(Feeds: feeds.Select(feed => feed.Id).ToArray()), UpdateOperation.IfChanged, feeds);
        };
        _update.MenuButton.Click += (_, _) => _updateMenu.Show(_update, new Point(0, _update.Height));
        _update.MenuButton.ContextMenuStrip = _updateMenu;
        _updateMenu.Items.Add(new ToolStripLabel("Rozsah aktualizace"));
        foreach (var scope in Enum.GetValues<LibraryUpdateScope>())
        {
            var item = new ToolStripMenuItem(ScopeLabel(scope)) { Name = $"UpdateScope{scope}" };
            item.Click += (_, _) =>
            {
                if (UpdateScope == scope) return;
                RestoreUpdateScope(scope);
                UpdateScopeChanged?.Invoke(this, EventArgs.Empty);
            };
            _scopeItems.Add(scope, item);
            _updateMenu.Items.Add(item);
        }
        var advanced = new ToolStripMenuItem("Pokročilé operace") { Name = "AdvancedFeedOperations" };
        var advancedScopes = AdvancedMenus(Operations.Where(op => op != UpdateOperation.IfChanged));
        advanced.DropDownItems.AddRange(advancedScopes);
        _updateMenu.Items.AddRange([new ToolStripSeparator(), advanced]);
        _updateMenu.Opening += (_, _) => EnableScopes(advancedScopes);
        var contextScopes = AdvancedMenus(Operations);
        var detail = new ToolStripMenuItem("Otevřít detail");
        var history = new ToolStripMenuItem("Otevřít historii");
        var review = new ToolStripMenuItem("Důvod kontroly…");
        var structure = new ToolStripMenuItem("Strukturální změny");
        detail.Click += async (_, _) => await OpenDetail();
        history.Click += async (_, _) => await OpenDetail("Historie");
        review.Click += async (_, _) => await OpenDetail("Aktualizace");
        structure.Click+=(_,_)=>OpenStructure();
        _actions.Items.AddRange([detail, history, review, new ToolStripSeparator(), ..contextScopes, structure]);
        _actions.Opening += (_, _) =>
        {
            detail.Enabled = _detail.Enabled;
            history.Enabled = _detail.Enabled;
            review.Visible = _grid.SelectedItems.Count == 1 && _grid.SelectedItems[0].State == UpdateState.Review;
            structure.Enabled=_structure.Enabled;
            EnableScopes(contextScopes);
        };
        _grid.ContextMenuStrip = _actions;

        var filters = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new(0, 2, 0, 7), ColumnCount = 3, RowCount = 2 };
        filters.ColumnStyles.Add(new(SizeType.Percent, 36));
        filters.ColumnStyles.Add(new(SizeType.Percent, 34));
        filters.ColumnStyles.Add(new(SizeType.Percent, 30));
        filters.Controls.Add(ExplorerUi.Label("Název nebo zdroj"), 0, 0);
        filters.Controls.Add(ExplorerUi.Label("Skupina"), 1, 0);
        filters.Controls.Add(ExplorerUi.Label("Stav"), 2, 0);
        _search.AccessibleName = "Vyhledat název nebo zdroj feedu";
        _search.Dock = DockStyle.Fill;
        _search.Margin = new(0, 0, 8, 5);
        filters.Controls.Add(_search, 0, 1);
        filters.Controls.Add(_groups, 1, 1);
        filters.Controls.Add(_states, 2, 1);
        _groups.DisplayMember = nameof(GroupFilter.Text);
        _states.DisplayMember = nameof(StateFilter.Text);
        _states.Items.Add(new StateFilter(null, All: true, Attention: false, "Všechny stavy"));
        _states.Items.Add(new StateFilter(null, All: false, Attention: true, "Vyžaduje pozornost"));
        _states.Items.Add(new StateFilter(null, All: false, Attention: false, FeedText.State(null)));
        foreach (var state in Enum.GetValues<UpdateState>()) _states.Items.Add(new StateFilter(state, false, false, FeedText.State(state)));
        _states.SelectedIndex = 0;
        _states.SelectedIndexChanged += (_, _) => Present();
        _search.TextChanged += (_, _) => Present();
        _groups.SelectedIndexChanged += (_, _) =>
        {
            if (_groupLoading || _groups.SelectedItem is not GroupFilter group) return;
            PreferredGroup = group.Key;
            GroupChanged?.Invoke(this, EventArgs.Empty);
            Present();
        };
        Append(actions);
        Append(filters);
        Append(_grid, fill: true);
        Append(_message);
        EnableActions();

        void OpenStructure()
        {
            if(_grid.SelectedItems is [var row]) openStructure(row.Id);
        }
    }

    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        if (key == (Keys.Control | Keys.F)) { _search.Focus(); return true; }
        return base.ProcessCmdKey(ref message, key);
    }

    public void ShowAttention() => Programmatic(() =>
    {
        _search.Clear();
        if (_groups.Items.Count > 0) _groups.SelectedIndex = 0;
        else PreferredGroup = null;
        _states.SelectedIndex = 1;
    });

    private void Programmatic(Action action)
    {
        _programmatic++;
        try { action(); }
        finally { _programmatic--; }
    }

    public void RestoreGroup(string? key)
    {
        PreferredGroup = key;
        if (_groups.Items.Count == 0) return;
        _groupLoading = true;
        _groups.SelectedIndex = Math.Max(0, Array.FindIndex(_groups.Items.Cast<GroupFilter>().ToArray(), group => group.Key == key));
        _groupLoading = false;
        Present();
    }

    public string? FeedName(Guid id) => _library?.Feeds.FirstOrDefault(feed => feed.Id == id)?.Name;

    public void RestoreFeed(Guid? id)
    {
        PreferredFeed = _restoreFeed = id;
        SelectRestoredFeed();
    }

    public void RestoreUpdateScope(LibraryUpdateScope? scope)
    {
        UpdateScope = scope is {} value && Enum.IsDefined(value) ? value : LibraryUpdateScope.All;
        EnableActions();
    }

    public void ShowFeed(Guid id) => Programmatic(() =>
    {
        _search.Clear();
        RestoreGroup(null);
        _states.SelectedIndex=0;
        RestoreFeed(id);
    });

    private void SelectRestoredFeed()
    {
        if (_restoreFeed is not Guid id || !Visible) return;
        Programmatic(() => _grid.SelectId(id));
        if (_grid.SelectedItems.FirstOrDefault()?.Id == id) _restoreFeed = null;
    }

    public void ShowSnapshot(FeedLibrary library, UpdateQueueItem[] queue)
    {
        bool first = _library is null;
        _library = library;
        _queue = queue;
        var counts = library.Feeds.SelectMany(feed => feed.Groups).CountBy(id => id).ToDictionary();
        var groups = new[] { new GroupFilter(null, false, $"Všechny ({library.Feeds.Length:N0})"),
            new GroupFilter(null, true, $"Bez skupiny ({library.Feeds.Count(feed => feed.Groups.Length == 0):N0})") }
            .Concat(library.Groups.OrderBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(group => new GroupFilter(group.Id, false, $"{group.Name} ({counts.GetValueOrDefault(group.Id):N0})"))).ToArray();
        if (!_groups.Items.Cast<GroupFilter>().SequenceEqual(groups))
        {
            _groupLoading = true;
            _groups.Items.Clear();
            _groups.Items.AddRange(groups);
            _groups.SelectedIndex = Math.Max(0, Array.FindIndex(groups, group => group.Key == PreferredGroup));
            _groupLoading = false;
            if (_groups.SelectedItem is GroupFilter chosen && chosen.Key != PreferredGroup)
            {
                PreferredGroup = chosen.Key;
                GroupChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        Present();
        if (first || _message.Tag is null)
            _message.Text = library.Feeds.Length == 0 ? "Katalog je prázdný. Začněte přidáním feedu." : "Dvojklikem otevřete detail feedu.";
    }

    private void Present()
    {
        _programmatic++;
        try { PresentRows(); }
        finally { _programmatic--; }
    }

    private void PresentRows()
    {
        if (_library is null) return;
        string keyword = _search.Text.Trim();
        var groupNames = _library.Groups.ToDictionary(group => group.Id, group => group.Name);
        var queue = _queue.GroupBy(job => job.Feed).ToDictionary(jobs => jobs.Key,
            jobs => jobs.Any(job => job.State == UpdateState.Running) ? UpdateState.Running : UpdateState.Queued);
        var filter = (StateFilter?)_states.SelectedItem;
        var rows = GroupFeeds().Select(feed =>
        {
            var state = queue.TryGetValue(feed.Id, out var scheduled) ? scheduled : feed.State;
            var source = feed.Sources.FirstOrDefault();
            string index = feed.ActiveGeneration is null ? "Bez aktivní generace"
                : feed.State is UpdateState.Failed or UpdateState.Unavailable or UpdateState.Review or UpdateState.Stale or UpdateState.PendingIndex
                    ? "Předchozí dostupný" : feed.ActiveOverflow != null ? "Aktivní s upozorněním" : "Aktivní";
            return new Row(feed.Id, state, feed.Name, feed.Groups.Length == 0 ? "Bez skupiny" :
                string.Join(", ", feed.Groups.Select(id => groupNames.GetValueOrDefault(id)).Where(name => name is not null).Order()),
                source is null ? FeedText.Unavailable : FeedText.SourceType(source),
                source is null ? FeedText.Unavailable : FeedText.ShortLocation(source),
                feed.LastChecked, feed.LastSuccessfulUpdate, feed.Enabled && feed.Policy.Automatic, feed.Policy.Definition.Mode.ToString(),
                feed.Snapshot?.Bytes, feed.ActiveRecords, index, string.Join('\n', feed.Sources.Select(FeedText.Location)),
                FeedAttention.Of(feed),
                feed.StructureAlert, state is null && feed.Snapshot is null);
        }).Where(row => (filter is null || filter.All || (filter.Attention ? NeedsAttention(row) : filter.State == row.State)) &&
            (keyword.Length == 0 || row.Name.Contains(keyword, StringComparison.CurrentCultureIgnoreCase) ||
             row.Addresses.Contains(keyword, StringComparison.CurrentCultureIgnoreCase)))
            .OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(row => row.Id).ToArray();
        _grid.SetRows(rows);
        SelectRestoredFeed();
        EnableActions();
    }

    // Stejné pravidlo jako fronta práce v Přehledu.
    private static bool NeedsAttention(Row row) => row.Attention is not null;

    private LibraryFeed[] SelectedFeeds()
    {
        var ids = _grid.SelectedItems.Select(row => row.Id).ToHashSet();
        return _library?.Feeds.Where(feed => ids.Contains(feed.Id)).ToArray() ?? [];
    }

    private LibraryFeed[] GroupFeeds() => _groups.SelectedItem switch
    {
        GroupFilter { Ungrouped: true } => _library?.Feeds.Where(feed => feed.Groups.Length == 0).ToArray() ?? [],
        GroupFilter { Group: Guid id } => _library?.Feeds.Where(feed => feed.Groups.Contains(id)).ToArray() ?? [],
        _ => _library?.Feeds ?? []
    };

    private FeedScope GroupScope() => _groups.SelectedItem is GroupFilter { Group: Guid id }
        ? new(Groups: [id]) : new(Feeds: GroupFeeds().Select(feed => feed.Id).ToArray());

    private bool HasGroup => _groups.SelectedItem is GroupFilter { Ungrouped: true } or GroupFilter { Group: not null };

    private LibraryFeed[] StandardFeeds() => UpdateScope switch
    {
        LibraryUpdateScope.Selected => SelectedFeeds(),
        LibraryUpdateScope.Group => HasGroup ? GroupFeeds() : [],
        _ => _library?.Feeds.Where(feed => feed.Enabled).ToArray() ?? []
    };

    private static string ScopeLabel(LibraryUpdateScope scope) => scope switch
    {
        LibraryUpdateScope.Selected => "Vybrané feedy",
        LibraryUpdateScope.Group => "Aktuální skupina",
        _ => "Všechny feedy"
    };

    private ToolStripMenuItem[] AdvancedMenus(IEnumerable<UpdateOperation> operations)
    {
        var available = operations.ToArray();
        return [
            ScopeMenu(LibraryUpdateScope.Selected, SelectedFeeds, () => new(Feeds: SelectedFeeds().Select(feed => feed.Id).ToArray()), available),
            ScopeMenu(LibraryUpdateScope.Group, () => HasGroup ? GroupFeeds() : [], GroupScope, available),
            ScopeMenu(LibraryUpdateScope.All, () => _library?.Feeds ?? [], () => new(All: true), available)
        ];
    }

    private void EnableScopes(IList<ToolStripMenuItem> menus)
    {
        menus[0].Enabled = !_busy && SelectedFeeds().Length > 0;
        menus[1].Enabled = !_busy && HasGroup && GroupFeeds().Length > 0;
        menus[2].Enabled = !_busy && _library?.Feeds.Length > 0;
    }

    private ToolStripMenuItem ScopeMenu(LibraryUpdateScope kind, Func<LibraryFeed[]> feeds, Func<FeedScope> scope, UpdateOperation[] operations)
    {
        var menu = new ToolStripMenuItem(ScopeLabel(kind)) { Name = $"Operations{kind}" };
        foreach (var operation in operations)
        {
            var item = new ToolStripMenuItem(FeedText.Operation(operation))
                { Name = $"Run{operation}", ToolTipText = FeedText.OperationHint(operation) };
            item.Click += async (_, _) => await Queue(scope(), operation, feeds());
            menu.DropDownItems.Add(item);
        }
        menu.DropDownOpening += (_, _) =>
        {
            var candidates = feeds();
            for (int i = 0; i < operations.Length; i++)
                menu.DropDownItems[i].Enabled = !_busy && candidates.Any(feed => CanQueue(feed, operations[i]));
        };
        return menu;
    }

    private static bool CanQueue(LibraryFeed feed, UpdateOperation operation) => operation switch
    {
        UpdateOperation.Full or UpdateOperation.Reindex => feed.IndexReady && feed.Snapshot is not null && feed.SnapshotState != "Missing",
        UpdateOperation.Check => FeedText.HasUsableSource(feed.Sources, feed.Fallback),
        _ => feed.IndexReady && FeedText.HasUsableSource(feed.Sources, feed.Fallback)
    };

    private async Task Queue(FeedScope scope, UpdateOperation operation, LibraryFeed[] feeds)
    {
        if (_busy) return;
        Guid[] eligible = feeds.Where(feed => CanQueue(feed, operation)).Select(feed => feed.Id).ToArray();
        if (eligible.Length == 0) return;
        await Perform(async () =>
        {
            int count = await _operations.Queue(eligible.Length == feeds.Length ? scope : new(Feeds: eligible), operation);
            Notify(count == 0 ? "Fronta nepřijala žádný požadavek. Ověřte stav feedů a kapacitu v Úlohách."
                : $"Přijato nebo již ve frontě: {count:N0} požadavků z {feeds.Length:N0}. Průběh najdete v Úlohách.");
            RefreshRequested?.Invoke(this, EventArgs.Empty);
        });
    }

    private async Task Create()
    {
        if (_busy || _library is null) return;
        var groups = _library.Groups;
        await Perform(async () =>
        {
            var edit = FeedEditor.Show(this, new(null, new(new(RadimHub.XmlProcessing.IndexMode.Structural)), groups, []), _dark, _operations);
            if (edit is not null) await Save(edit);
        });
    }

    internal async Task<bool> RegisterDocument(Control owner, SourceDraft draft)
    {
        if (_busy) return false;
        bool saved = false;
        await Perform(async () =>
        {
            var library = await _operations.Read(catalog => catalog.ReadLibrary());
            if (owner.IsDisposed || !owner.Visible || _operations.IsStopping) return;
            if (library.Feeds.Any(feed => feed.Sources.Any(source => SameLocation(source, draft.Source))))
            {
                MessageBox.Show(owner, "Zdroj se stejnou adresou už je v Knihovně. Jeho nastavení lze otevřít v detailu feedu.",
                    "Registrace dokumentu", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (FeedEditor.Show(owner, new(null, new(new(RadimHub.XmlProcessing.IndexMode.Structural)), library.Groups, []), _dark, _operations, draft) is {} edit)
            {
                await Save(edit, owner);
                saved = true;
            }
        });
        return saved;

        static bool SameLocation(Source a, Source b) => a.Kind == b.Kind &&
            (a.Kind == SourceKind.Http
                ? Uri.TryCreate(a.Location, UriKind.Absolute, out var first) && Uri.TryCreate(b.Location, UriKind.Absolute, out var second) &&
                    first.AbsoluteUri.Equals(second.AbsoluteUri, StringComparison.Ordinal)
                : Path.TrimEndingDirectorySeparator(a.Location).Equals(Path.TrimEndingDirectorySeparator(b.Location), StringComparison.OrdinalIgnoreCase));
    }

    internal Task OpenIssue(Guid feed, string initialTab) => OpenDetailFor(feed, initialTab, fromIssue: true);

    private Task OpenDetail(string? initialTab = null) =>
        _grid.SelectedItems is [var row] ? OpenDetailFor(row.Id, initialTab) : Task.CompletedTask;

    private async Task OpenDetailFor(Guid feed, string? initialTab, bool fromIssue = false)
    {
        if (_busy) return;
        long navigation = ++_detailNavigation, selection = _detailRequest;
        try
        {
            var data = await _operations.Read(catalog => FeedDetail.Load(catalog, feed));
            if (!Current()) return;
            if (fromIssue) ShowFeed(feed);
            await Perform(() =>
            {
                FeedDetail.Show(this, _operations, data, _dark, initialTab);
                RefreshRequested?.Invoke(this, EventArgs.Empty);
                return Task.CompletedTask;
            });
        }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException error) { if (Current()) Notify(error.Message); }

        bool Current() => !_operations.IsStopping && !IsDisposed && Visible && navigation == _detailNavigation &&
            (fromIssue || selection == _detailRequest);
    }

    private async Task Save(FeedEdit edit, Control? owner = null)
    {
        await _operations.Change("uložení feedu", scheduler => scheduler.Catalog.ConfigureFeed(edit.Feed, edit.Policy, edit.Revision, edit.Secrets));
        RefreshRequested?.Invoke(this, EventArgs.Empty);
        owner ??= this;
        var operation = edit.RunAfter;
        if (edit.Revision is null)
        {
            var details = await _operations.Read(catalog => FeedDetail.Load(catalog, edit.Feed.Id));
            var saved = details.Editor.State!.Definition;
            if (!FeedText.HasUsableSource(saved.Sources, saved.Fallback) && saved.Sources.Any(source => source.ApprovalRequired) &&
                MessageBox.Show(owner, "Feed byl uložen. Chcete otevřít zdroje a zkontrolovat požadovaná schválení?",
                    "První stažení", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                FeedDetail.Show(owner, _operations, details, _dark, "Zdroje");
                saved = await _operations.Read(catalog => catalog.Load(saved.Id).Definition);
                RefreshRequested?.Invoke(this, EventArgs.Empty);
            }
            if (!FeedText.HasUsableSource(saved.Sources, saved.Fallback))
            {
                Notify("Feed byl uložen. Před prvním stažením zkontrolujte schválení a přístup na záložce Zdroje.");
                return;
            }
            if (operation is null && !owner.IsDisposed && !_operations.IsStopping && MessageBox.Show(owner, "Feed byl uložen. Chcete nyní poprvé získat a ověřit XML?",
                "První stažení", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                operation = UpdateOperation.IfChanged;
        }
        if (operation is {} selected)
        {
            var saved = await _operations.Read(catalog => catalog.Load(edit.Feed.Id).Definition);
            if (!FeedText.HasUsableSource(saved.Sources, saved.Fallback))
            {
                Notify("Feed byl uložen. Schvalte zdroj nebo doplňte přístupové údaje v jeho konfiguraci.");
                return;
            }
            int count = await _operations.Queue(new(Feeds: [edit.Feed.Id]), selected);
            Notify(count == 0 ? "Feed byl uložen. Fronta teď nepřijala požadavek." :
                "Požadavek byl zařazen. Průběh najdete v Úlohách, výsledek ve stavu feedu a v jeho Historii.");
            RefreshRequested?.Invoke(this, EventArgs.Empty);
        }
        else Notify(edit.Revision is null ? "Feed byl uložen a čeká na první stažení. Spusťte ho akcí Aktualizovat." : "Feed byl uložen.");
    }

    private async Task Perform(Func<Task> work)
    {
        _busy = true;
        EnableActions();
        try { await work(); }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException error) { if (!IsDisposed) Notify(error.Message); }
        finally { _busy = false; if (!IsDisposed && !_operations.IsStopping) EnableActions(); }
    }

    private void EnableActions()
    {
        _add.Enabled = _manage.Enabled = !_busy && _library is not null;
        _detail.Enabled = !_busy && _grid.SelectedRows.Count == 1;
        _structure.Enabled=_detail.Enabled;
        bool eligible = StandardFeeds().Any(feed => CanQueue(feed, UpdateOperation.IfChanged));
        _update.ActionButton.Enabled = !_busy && eligible;
        _update.MenuButton.Enabled = _library is not null;
        foreach (var (scope, item) in _scopeItems) item.Checked = UpdateScope == scope;
        string scopeLabel = UpdateScope switch
        {
            LibraryUpdateScope.Group when HasGroup => $"Aktuální skupina · {_groups.Text}",
            LibraryUpdateScope.All => "Všechny aktivní feedy bez ohledu na filtr",
            _ => ScopeLabel(UpdateScope)
        };
        string tip = $"Aktualizovat při změně · {scopeLabel}." + (eligible ? "" :
            " V tomto rozsahu není žádný feed připravený k aktualizaci.");
        _update.ActionButton.AccessibleDescription = tip;
        _updateTip.SetToolTip(_update.ActionButton, tip);
        _updateTip.SetToolTip(_update, tip);
    }

    private void Notify(string message)
    {
        if (IsDisposed || _operations.IsStopping) return;
        _message.Tag = true;
        _message.Text = message;
    }

    public override void ApplyTheme(ControlTokens colors, bool dark)
    {
        _dark = dark;
        ExplorerUi.Theme(Content, dark);
        base.ApplyTheme(colors, dark);
        _message.ForeColor = colors.Muted;
        _grid.UseTheme(dark);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _updateTip.Dispose();
            _updateMenu.Dispose();
            _actions.Dispose();
        }
        base.Dispose(disposing);
    }
}
