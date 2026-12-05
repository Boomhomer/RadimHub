using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.VisualIdentity;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed class ExplorerWorkspace : UserControl
{
    private readonly ModuleContext _context;
    private readonly CancellationTokenSource _lifetime;
    private readonly ExplorerSettings _settings;
    private readonly ExplorerWorkLayout _workLayout;
    private readonly ModuleIdentity _identity = ModuleIdentity.For(XmlFeedExplorerModule.Id);
    private readonly OverviewSection _overview;
    private readonly ExplorerOperations _operations;
    private readonly LibrarySection _library;
    private readonly ViewerSection _viewer;
    private readonly MappingSection _mapping;
    private readonly SearchSection _search;
    private readonly AnalyticsSection _analysis;
    private readonly TasksSection _tasks;
    private readonly ExplorerSectionView[] _sections;
    private readonly ModuleNavigationItem[] _buttons;
    private readonly ModuleSidebar _sidebar;
    private readonly FluentButton _resetLayout = ExplorerUi.Button("Výchozí rozložení", "ResetExplorerLayout");
    private readonly Panel _page = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly TableLayoutPanel _notice = new() { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 3, Margin = Padding.Empty, Padding = new(22, 5, 14, 5) };
    private readonly Label _status = new() { AutoSize = true, Anchor = AnchorStyles.Left, Margin = Padding.Empty };
    private readonly FluentButton _retry = new() { Text = "Zkusit znovu", Primary = true, Anchor = AnchorStyles.Right, Margin = new(8, 0, 0, 0) };
    private readonly FluentButton _cancelOpen = ExplorerUi.Button("Zrušit otevírání", "CancelCatalogOpen", 150);
    private readonly System.Windows.Forms.Timer _openClock = new() { Interval = 1000 };
    private readonly Func<CatalogUpgrade>? _upgrade;
    private CancellationTokenSource? _opening;
    private CancellationTokenRegistration _openJob;
    private CatalogOpenProgress? _openPhase;
    private long _openStarted;
    private readonly Label _settingsWarning = new() { AutoSize = true, Margin = new(22, 6, 22, 6), Visible = false };
    private readonly TableLayoutPanel _contextBar = new() { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty,
        Padding = new(22, 4, 14, 4), Name = "WorkingFeedBar", Visible = false };
    private readonly Label _contextText = new() { AutoSize = true, Anchor = AnchorStyles.Left, Margin = Padding.Empty, Name = "WorkingFeedText", UseMnemonic = false };
    private readonly FluentButton _contextClear = ExplorerUi.Button("Všechny feedy", "ClearWorkingFeed", 112);
    private WorkingFeed? _workingFeed;
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 250 };
    private readonly System.Windows.Forms.Timer _saveDelay = new() { Interval = 350 };
    private bool _started, _stopping, _noticeError, _noticeRetry, _userSelected;
    private ExplorerSection _selected;
    private UpdateScheduler? _scheduler;
    private UpdateProgress? _progress;
    private int _dirty = 1;
    private long _refreshAfter;
    private long _viewRevision;
    private bool _unsavedSettings;
    private int _savesInFlight;
    private Task _initialization = Task.CompletedTask, _refresh = Task.CompletedTask, _settingsWork = Task.CompletedTask;
    private Task? _shutdown;
    private ControlTokens _colors = ControlTokens.Dark;

    public ExplorerWorkspace(ModuleContext context) : this(context, null) { }

    /// <param name="upgrade">Migration of a v14 catalog to v15 when the catalog opens; null keeps v14.</param>
    internal ExplorerWorkspace(ModuleContext context, Func<CatalogUpgrade>? upgrade)
    {
        _context = context;
        _upgrade = upgrade;
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(context.Lifetime);
        _settings = new(context.DataDirectory, upgrade is null ? null : () => upgrade().EnterWriter());
        _workLayout = new(SaveSettings);
        _saveDelay.Tick += (_, _) => FlushSettings();
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Dock = DockStyle.Fill;
        SuspendLayout();

        _operations = new(context, _lifetime.Token);
        _operations.ExportProfilesChanged+=(_,_)=>SaveSettings();
        _library = new(_operations,feed=>OpenStructure(feed));
        _viewer = new(_operations, _lifetime.Token, _library.RegisterDocument);
        _mapping = new(_operations, _lifetime.Token, _workLayout);
        _search = new(_operations, _lifetime.Token, (identity,path,occurrence) =>
        {
            Navigate(ExplorerSection.Viewer);
            _viewer.OpenSearchRecord(identity,path,occurrence);
        },OpenProductHistory);
        _search.PreferencesChanged += (_, _) => SaveSettings();
        _analysis = new(_operations, _lifetime.Token, (identity,path,occurrence) =>
        {
            Navigate(ExplorerSection.Viewer);
            _viewer.OpenSearchRecord(identity,path,occurrence);
        },feed=>
        {
            _library.ShowFeed(feed);
            Navigate(ExplorerSection.Library);
        },(entry,revision)=>
        {
            Navigate(ExplorerSection.Mapping);
            _mapping.OpenStructureEvent(entry,revision);
        },RequestRefresh);
        _analysis.PreferencesChanged += (_, _) => SaveSettings();
        _analysis.WorkspaceChanged+=(_,_)=>UpdatePolling();
        _analysis.Comparison.PreferencesChanged += (_, _) => SaveSettings();
        _tasks = new(_operations);
        _overview = new(async (feed, tab) =>
        {
            Navigate(ExplorerSection.Library);
            await _library.OpenIssue(feed, tab);
        }, () => OpenStructure(null), ActOnAttention, () =>
        {
            Navigate(ExplorerSection.Library);
            _library.ShowAttention();
        });
        _library.RefreshRequested += (_, _) => RequestRefresh();
        _library.GroupChanged += (_, _) => SaveSettings();
        _library.FeedPreferenceChanged += (_, _) => SaveSettings();
        // Pracovním feedem se stane jen feed, který uživatel vybral v Knihovně. Obnovení výběru programem se nepočítá.
        _library.FeedChosen += (_, id) =>
        {
            if (_selected == ExplorerSection.Library && _workingFeed?.Id != id && _library.FeedName(id) is string name)
                SetWorkingFeed(new(id, name));
        };
        _library.UpdateScopeChanged += (_, _) => SaveSettings();
        _tasks.RefreshRequested += (_, _) => RequestRefresh();
        _sections = [_overview, _library, _viewer, _mapping,
            _search, _analysis, _tasks];
        string[] glyphs = ["\uE80F", "\uE8B7", "\uE943", "\uE81E", "\uE721", "\uE9D2", "\uE9F5"];
        _buttons = new ModuleNavigationItem[_sections.Length];
        var navigation = new ModuleSidebarStack { AccessibleName = "Sekce XML Feed Exploreru" };
        _resetLayout.Click += (_, _) =>
        {
            _workLayout.Reset();
            _viewer.RefreshLayout();
            _viewer.SetPageSize(_workLayout.ViewerPageSize);
            _search.ResetLayout();
            ShowSettingsWarning(null);
        };
        _sidebar = new ModuleSidebar(new ModuleBrandHeader(XmlFeedExplorerModule.Id, "XML Feed Explorer", null, wrapTitle: true), navigation, _resetLayout);
        for (int i = 0; i < _sections.Length; i++)
        {
            ExplorerSection section = (ExplorerSection)i;
            var button = new ModuleNavigationItem(_sections[i].AccessibleName!, glyphs[i])
                { TabIndex = i, Name = $"Navigate{section}" };
            button.Click += (_, _) => Navigate(section);
            _buttons[i] = button;
            navigation.Controls.Add(button);
        }
        _page.Controls.AddRange(_sections);
        _workLayout.Bind(_page);
        _viewer.PageSizeChanged += (_, _) => _workLayout.SetViewerPageSize(_viewer.RowsPerPage);
        _notice.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _notice.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _notice.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _notice.Controls.Add(_status, 0, 0);
        _notice.Controls.Add(_cancelOpen, 1, 0);
        _notice.Controls.Add(_retry, 2, 0);
        _cancelOpen.Anchor = AnchorStyles.Right;
        _cancelOpen.Margin = new(8, 0, 0, 0);
        _cancelOpen.Visible = false;
        _cancelOpen.Click += (_, _) =>
        {
            if (_opening is not { IsCancellationRequested: false } opening) return;
            opening.Cancel();
            ShowOpening();
        };
        _openClock.Tick += (_, _) => ShowOpening();
        _notice.SizeChanged += (_, _) => FitNotice();
        _contextBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _contextBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _contextBar.Controls.Add(_contextText, 0, 0);
        _contextBar.Controls.Add(_contextClear, 1, 0);
        _contextClear.Anchor = AnchorStyles.Right;
        _contextClear.Margin = new(8, 0, 0, 0);
        _contextClear.Click += (_, _) => SetWorkingFeed(null);
        _contextBar.SizeChanged += (_, _) => _contextText.MaximumSize =
            new(Math.Max(1, _contextBar.Width - _contextBar.Padding.Horizontal - _contextClear.Width - _contextClear.Margin.Horizontal), 0);
        _retry.Click += (_, _) =>
        {
            if (_scheduler is null) StartInitialization();
            else StartRefresh();
        };

        var work = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 1, RowCount = 4, TabIndex = 1 };
        work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        work.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        work.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        work.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        work.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        work.Controls.Add(_notice, 0, 0);
        work.Controls.Add(_settingsWarning, 0, 1);
        work.Controls.Add(_contextBar, 0, 2);
        work.Controls.Add(_page, 0, 3);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ModuleLayoutTokens.SidebarWidth));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(_sidebar, 0, 0);
        layout.Controls.Add(work, 1, 0);
        Controls.Add(layout);
        _poll.Tick += (_, _) =>
        {
            if (Volatile.Read(ref _dirty) != 0 || Environment.TickCount64 >= _refreshAfter)
                StartRefresh();
        };
        ShowNotice("Otevírání katalogu XML feedů…");
        SelectSection(ExplorerSection.Overview);
        ResumeLayout();
    }

    private void OpenProductHistory(HistoryProductSeed seed)
    {
        Navigate(ExplorerSection.Analysis);
        _analysis.OpenProductHistory(seed);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (_started || _stopping) return;
        _started = true;
        _settingsWork = LoadSettingsAsync();
        StartInitialization();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (_started && _selected == ExplorerSection.Search)
        {
            if (Visible) _search.ActivateView();
            else _search.DeactivateView();
        }
        if (_started) { _viewRevision++; UpdatePolling(); }
    }

    private void Navigate(ExplorerSection section)
    {
        if (_stopping || _lifetime.IsCancellationRequested) return;
        _userSelected = true;
        SelectSection(section);
        SaveSettings();
    }

    private void SelectSection(ExplorerSection section)
    {
        if (_selected == ExplorerSection.Search && section != ExplorerSection.Search) _search.DeactivateView();
        _viewRevision++;
        _selected = section;
        if (_scheduler is not null) ShowNotice(null);
        for (int i = 0; i < _sections.Length; i++)
        {
            bool selected = i == (int)section;
            _sections[i].Visible = selected;
            _buttons[i].IsSelected = selected;
        }
        UpdatePolling();
        ShowWorkingFeed();
        if (section == ExplorerSection.Mapping) _mapping.RefreshData();
        if (section == ExplorerSection.Search) _search.ActivateView();
        if (section == ExplorerSection.Analysis) _analysis.RefreshAvailability();
    }

    /// <summary>
    /// Nastaví pracovní feed. Při změně uživatelem (<paramref name="apply"/>) předvyplní rozsah sekcí,
    /// při obnovení nastavení jen připomene kontext a vlastní volby sekcí ponechá.
    /// </summary>
    private void SetWorkingFeed(WorkingFeed? feed, bool apply = true)
    {
        if (apply && _workingFeed == feed) return;
        _workingFeed = feed;
        _viewer.UseWorkingFeed(feed);
        _mapping.UseWorkingFeed(feed, apply);
        _search.UseWorkingFeed(feed, apply);
        _analysis.UseWorkingFeed(feed, apply);
        ShowWorkingFeed();
        if (apply) SaveSettings();
    }

    /// <summary>
    /// Udrží pracovní feed v souladu s katalogem: přejmenovaný feed ukáže nový název, odstraněný feed
    /// pracovní kontext zruší a rozsahy sekcí vrátí na všechny feedy (jako „Všechny feedy“).
    /// </summary>
    private void ReconcileWorkingFeed(IReadOnlyDictionary<Guid, string> names)
    {
        if (_workingFeed is not { } working) return;
        if (!names.TryGetValue(working.Id, out var name)) SetWorkingFeed(null);
        else if (name != working.Name)
        {
            SetWorkingFeed(working with { Name = name }, apply: false);
            SaveSettings();
        }
    }

    private static IReadOnlyDictionary<Guid, string> Names(FeedLibrary library) =>
        library.Feeds.ToDictionary(feed => feed.Id, feed => feed.Name);

    /// <summary>Doporučený krok z fronty v Přehledu: otevře příslušné místo, nebo zařadí úlohu do stávající fronty.</summary>
    private async Task ActOnAttention(FeedAttentionItem item)
    {
        if (_stopping || _lifetime.IsCancellationRequested) return;
        _overview.ShowStatus(null);
        if (item.Queues)
        {
            // Zařazení nemění pracovní feed: v Přehledu lze postupně spustit více aktualizací.
            bool reindex = item.Step == AttentionStep.Reindex;
            string message;
            try
            {
                int count = await _operations.Queue(new(Feeds: [item.Feed]), reindex ? UpdateOperation.Reindex : UpdateOperation.IfChanged);
                message = count == 0 ? $"{item.Name}: fronta požadavek nepřijala. Ověřte stav feedu a kapacitu v Úlohách."
                    : $"{item.Name}: {(reindex ? "indexace" : "aktualizace")} je ve frontě. Průběh najdete v Úlohách.";
            }
            catch (Exception error)
            {
                if (_stopping || _lifetime.IsCancellationRequested) return;
                message = $"{item.Name}: požadavek se nepodařilo zařadit. {error.Message}";
            }
            if (_stopping || _lifetime.IsCancellationRequested) return;
            _overview.ShowStatus(message);
            RequestRefresh();
            return;
        }
        SetWorkingFeed(new(item.Feed, item.Name));
        if (item.Step == AttentionStep.Structure) OpenStructure(item.Feed);
        else if (item.Step == AttentionStep.Mapping) Navigate(ExplorerSection.Mapping);
        else if (item.DetailTab is string tab)
        {
            Navigate(ExplorerSection.Library);
            await _library.OpenIssue(item.Feed, tab);
        }
    }

    private void ShowWorkingFeed()
    {
        _contextText.Text = _workingFeed is { } feed
            ? $"Pracovní feed: {feed.Name}   ·   předvyplňuje rozsah sekcí, ten lze dál měnit"
            : "";
        _contextBar.Visible = _workingFeed is not null && _selected is ExplorerSection.Viewer or ExplorerSection.Mapping
            or ExplorerSection.Search or ExplorerSection.Analysis;
    }

    private void StartInitialization()
    {
        if (_stopping || _lifetime.IsCancellationRequested || _scheduler is not null || !_initialization.IsCompleted) return;
        _initialization = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        // The steps of the open come from the catalog as they start (SPB-07D.5.3): no estimated percentage, only the step,
        // its place in the migration and the elapsed time. Cancelling is honoured at the safe points of the open.
        var opening = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _opening = opening;
        _openPhase = null;
        _openStarted = Environment.TickCount64;
        var progress = new Progress<CatalogOpenProgress>(step =>
        {
            if (_opening != opening) return;
            _openPhase = step;
            ShowOpening();
        });
        ShowOpening();
        _openClock.Start();
        var opened = new TaskCompletionSource<UpdateScheduler>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            Guid job = _context.Tasks.Start(XmlFeedExplorerModule.Id, "XML Feed Explorer · otevření katalogu", async (token, _) =>
            {
                using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, opening.Token);
                try
                {
                    string worker = Path.Combine(AppContext.BaseDirectory, "XmlWorker", "RadimHub.XmlWorker.exe");
                    if (!File.Exists(worker)) throw new FileNotFoundException("Chybí RadimHub.XmlWorker.exe.");
                    opened.SetResult(await UpdateScheduler.OpenAsync(_context.DataDirectory, new WorkerClient(worker),
                        _upgrade?.Invoke(), progress, cancellation.Token).ConfigureAwait(false));
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                    opened.SetCanceled(cancellation.Token);
                    throw;
                }
                catch (Exception error)
                {
                    System.Diagnostics.Debug.WriteLine(error);
                    var message = new IOException(InitializationError(error), error);
                    opened.SetException(message);
                    throw message;
                }
            });
            // A cancelled open (by the user, a restore or the shutdown) ends its task as cancelled, not as failed.
            _openJob = opening.Token.Register(() => _context.Tasks.Cancel(job));
            _scheduler = await opened.Task;
            EndOpening(opening);
            if (_stopping || _lifetime.IsCancellationRequested) return;
            _operations.Scheduler = _scheduler;
            _analysis.RefreshAvailability();
            if (_selected == ExplorerSection.Mapping) _mapping.RefreshData();
            if (_selected == ExplorerSection.Search) _search.ActivateView();
            _scheduler.Progress += OnProgress;
            ShowNotice(null);
            UpdatePolling();
            _ = VerifyWorkingFeedAsync();
        }
        catch (OperationCanceledException)
        {
            EndOpening(opening);
            if (!_stopping && !_lifetime.IsCancellationRequested)
                ShowNotice("Otevírání katalogu bylo zrušeno.", error: true, retry: true);
        }
        catch (Exception error)
        {
            EndOpening(opening);
            if (!_stopping && !_lifetime.IsCancellationRequested)
                ShowNotice(error.Message, error: true, retry: true);
        }
    }

    private void EndOpening(CancellationTokenSource opening)
    {
        if (_opening != opening) return;
        _opening = null;
        _openJob.Dispose();
        _openJob = default;
        _openClock.Stop();
        _cancelOpen.Visible = false;
        opening.Dispose();
    }

    private void ShowOpening()
    {
        if (_stopping || _opening is not { } opening) return;
        string text = opening.IsCancellationRequested ? CancellingOpen : OpeningText(_openPhase);
        var elapsed = TimeSpan.FromMilliseconds(Environment.TickCount64 - _openStarted);
        if (elapsed >= TimeSpan.FromSeconds(2)) text += $" Uplynulo {(int)elapsed.TotalMinutes}:{elapsed.Seconds:00}.";
        ShowNotice(text, cancel: true);
    }

    internal const string CancellingOpen = "Otevírání katalogu se ruší. Rozpracovaný krok se nejdřív bezpečně dokončí nebo vrátí.";

    /// <summary>The text of the current step of the open; the five steps of the migration are numbered.</summary>
    internal static string OpeningText(CatalogOpenProgress? progress) => progress switch
    {
        null => "Otevírání katalogu XML feedů…",
        { Phase: CatalogOpenPhase.Verifying } => "Ověřování katalogu XML feedů…",
        { Phase: CatalogOpenPhase.Initializing } => "Příprava katalogu XML feedů…",
        { Phase: CatalogOpenPhase.CheckingSource } => Migration(1, "kontrola původního katalogu"),
        { Phase: CatalogOpenPhase.Copying } => Migration(2, "vytváření ochranné kopie"),
        { Phase: CatalogOpenPhase.VerifyingCopy } => Migration(3, "ověřování ochranné kopie"),
        { Phase: CatalogOpenPhase.Migrating } => Migration(4, "úprava katalogu"),
        { Phase: CatalogOpenPhase.VerifyingMigration } => Migration(5, "závěrečná kontrola"),
        { Phase: CatalogOpenPhase.Recovering } => "Dokončování přerušené práce v katalogu…",
        { Phase: CatalogOpenPhase.Maintaining } p => $"Údržba historie feedů, feed {p.Done + 1} z {p.Total}…",
        _ => "Otevírání katalogu XML feedů…"
    };

    private static string Migration(int step, string name) =>
        $"Převod katalogu na novou verzi, krok {step} z 5: {name}. U velkého katalogu může převod trvat několik minut. " +
        "Do jeho dokončení zůstává původní katalog beze změny.";

    /// <summary>Obnovený pracovní feed ověří proti katalogu i tehdy, když se začíná v sekci bez Knihovny.</summary>
    private async Task VerifyWorkingFeedAsync()
    {
        try
        {
            await _settingsWork;
            if (_workingFeed is null || _stopping || _lifetime.IsCancellationRequested) return;
            var names = await _operations.Read(catalog => catalog.ReadFeedNames());
            if (!_stopping && !_lifetime.IsCancellationRequested) ReconcileWorkingFeed(names);
        }
        catch (Exception error)
        {
            // Ověření je doplňkové; zopakuje se při dalším načtení Přehledu, Knihovny nebo Úloh.
            System.Diagnostics.Debug.WriteLine(error);
        }
    }

    private static string InitializationError(Exception error) => error switch
    {
        FileNotFoundException => "Chybí XML worker. Otevřete úplné sestavení RadimHubu.",
        { Message: "UnknownCatalog" or "DamagedCatalog" } => "Katalog je poškozený nebo používá nepodporovaný formát.",
        { Message: "LocalFixedVolumeRequired" } => "Katalog vyžaduje místní pevný disk.",
        UnauthorizedAccessException => "RadimHub nemá přístup k datům katalogu.",
        { Message: "CatalogWriterGate" } => "Převod katalogu nemohl začít, protože probíhá jiný zápis dat nebo obnova. Zkuste to znovu později.",
        { Message: "CatalogCopyCapacity" } => "Na disku není dost místa pro ochrannou kopii katalogu. Katalog zůstal beze změny.",
        { Message: "CatalogCopyInvalid" or "CatalogCopyChanged" } => "Ochrannou kopii katalogu se nepodařilo ověřit. Katalog zůstal beze změny.",
        _ => "Katalog se nepodařilo otevřít. Ověřte dostupnost dat a případné použití katalogu jinou instancí."
    };

    private void OnProgress(UpdateProgress progress)
    {
        var previous = Interlocked.Exchange(ref _progress, progress);
        if (previous?.Attempt != progress.Attempt || previous?.Stage != progress.Stage)
            Interlocked.Exchange(ref _dirty, 1);
    }

    private bool CatalogSectionVisible => Visible && (_selected is ExplorerSection.Overview or ExplorerSection.Library or ExplorerSection.Tasks ||
        _selected==ExplorerSection.Analysis && _analysis.StructureActive);

    private void OpenStructure(Guid? feed)
    {
        _analysis.ShowStructure(feed);
        Navigate(ExplorerSection.Analysis);
    }

    private void UpdatePolling()
    {
        bool active = !_stopping && !_lifetime.IsCancellationRequested && _scheduler is not null && CatalogSectionVisible;
        _poll.Enabled = active;
        if (active) RequestRefresh();
    }

    private void RequestRefresh()
    {
        _viewRevision++;
        Interlocked.Exchange(ref _dirty, 1);
        StartRefresh();
    }

    private void StartRefresh()
    {
        if (_stopping || _lifetime.IsCancellationRequested || !CatalogSectionVisible || _scheduler is null || !_refresh.IsCompleted) return;
        Interlocked.Exchange(ref _dirty, 0);
        _refreshAfter = Environment.TickCount64 + (_selected == ExplorerSection.Tasks ? 750 : 4_000);
        _refresh = RefreshAsync(_scheduler, _selected, _viewRevision);
    }

    private async Task RefreshAsync(UpdateScheduler scheduler, ExplorerSection section, long revision)
    {
        CancellationToken token = _lifetime.Token;
        bool Current() => !_stopping && !token.IsCancellationRequested && CatalogSectionVisible && _viewRevision == revision;
        try
        {
            switch (section)
            {
                case ExplorerSection.Overview:
                    // Fronta práce vychází ze stejného stavu jako Knihovna; nevzniká další úložiště ani plánovač.
                    var (overview, overviewLibrary, overviewQueue) = await Task.Run(() => (scheduler.Catalog.ReadOverview(token),
                        scheduler.Catalog.ReadLibrary(token, includeStructureAlerts: true), scheduler.Queue()), token);
                    if (Current())
                    {
                        _overview.ShowSnapshot(overview, overviewQueue, overviewLibrary);
                        ReconcileWorkingFeed(Names(overviewLibrary));
                    }
                    break;
                case ExplorerSection.Library:
                    var (library, libraryQueue) = await Task.Run(() => (scheduler.Catalog.ReadLibrary(token,includeStructureAlerts:true), scheduler.Queue()), token);
                    if (Current())
                    {
                        _library.ShowSnapshot(library, libraryQueue);
                        ReconcileWorkingFeed(Names(library));
                    }
                    break;
                case ExplorerSection.Tasks:
                    var (names, jobs, recent) = await Task.Run(() => (scheduler.Catalog.ReadFeedNames(), scheduler.Queue(),
                        scheduler.Catalog.RecentUpdates()), token);
                    if (Current())
                    {
                        _tasks.ShowSnapshot(names, jobs, recent, Volatile.Read(ref _progress));
                        ReconcileWorkingFeed(names);
                    }
                    break;
                case ExplorerSection.Analysis:
                    if(Current()) _analysis.RefreshHistory();
                    break;
            }
            if (Current()) ShowNotice(null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            System.Diagnostics.Debug.WriteLine(error);
            if (Current()) ShowNotice("Data z katalogu se nepodařilo obnovit.", error: true, retry: true);
        }
    }

    private async Task LoadSettingsAsync()
    {
        var (section, group, warning) = await Task.Run(_settings.Load);
        if (_stopping || _lifetime.IsCancellationRequested) return;
        _search.Restore(_settings.Search);
        _analysis.Comparison.Restore(_settings.Layout?.Analysis);
        _analysis.Restore(_settings.Layout?.Analytics);
        if(_settings.Layout?.Analytics?.Exports is {Length:<=64} profiles) _operations.ExportProfiles.AddRange(profiles);
        if(_settings.Layout?.Analytics?.ImageProfiles is {Length:<=32} imageProfiles)
            foreach(var profile in imageProfiles.Where(ProductImageProfile.Valid)) _operations.ImageProfiles.Add(profile);
        _workLayout.Load(_settings.Layout ?? _search.LegacyLayout(_settings.Search));
        _search.RefreshLayout();
        _viewer.SetPageSize(_workLayout.ViewerPageSize);
        _viewer.RefreshLayout();
        _library.RestoreUpdateScope(_settings.Layout?.UpdateScope);
        if (_settings.Layout?.WorkingFeed is { Name.Length: > 0 and <= 512 } working) SetWorkingFeed(working, apply: false);
        if (!_userSelected)
        {
            _library.RestoreGroup(group);
            _library.RestoreFeed(_settings.Layout?.LibraryFeed);
            SelectSection(section);
        }
        ShowSettingsWarning(warning);
    }

    private void SaveSettings()
    {
        if (!_stopping && !_lifetime.IsCancellationRequested)
        {
            _saveDelay.Stop();
            _saveDelay.Start();
        }
    }

    private void FlushSettings()
    {
        _saveDelay.Stop();
        var layout = _workLayout.Snapshot() with
        { LibraryFeed = _library.PreferredFeed, UpdateScope = _library.UpdateScope, Analysis = _analysis.Comparison.Preferences,
            WorkingFeed = _workingFeed,
            Analytics = _analysis.Preferences with {Exports=_operations.ExportProfiles.ToArray(),ImageProfiles=_operations.ImageProfiles.ToArray()} };
        _settingsWork = SaveSettingsAsync(_settingsWork, _selected, _library.PreferredGroup, _search.Preferences(), layout);
    }

    private async Task SaveSettingsAsync(Task earlier, ExplorerSection section, string? group, SearchPreferences search, WorkLayout layout)
    {
        _savesInFlight++;
        try
        {
            await earlier;
            var (warning, blocked) = await Task.Run(() => (_settings.Save(section, group, search, layout), _settings.LastSaveBlocked));
            // A save the restore gate refused stays pending (SPB-07E): the next flush or the shutdown repeats it, and a
            // restore freeze refuses until it is saved, so the change is never dropped silently.
            _unsavedSettings = blocked;
            if (!_stopping && warning is not null) ShowSettingsWarning(warning);
        }
        finally { _savesInFlight--; }
    }

    /// <summary>A change of the workspace settings that is waiting, being saved or was refused by the restore gate.</summary>
    internal bool HasUnsavedSettings => _saveDelay.Enabled || _savesInFlight > 0 || _unsavedSettings;

    /// <summary>
    /// Saves a pending change of the workspace settings before a restore takes the writers (SPB-07E). Returns the reason when
    /// it stays unsaved.
    /// </summary>
    internal async Task<string?> FlushForRestoreAsync()
    {
        if (_stopping) return null;
        if (_saveDelay.Enabled || _unsavedSettings) FlushSettings();
        try { await _settingsWork; }
        catch (Exception error) { System.Diagnostics.Debug.WriteLine(error); }
        return HasUnsavedSettings ? "Nastavení pracovní plochy XML Feed Explorer se zatím nepodařilo uložit." : null;
    }

    private void ShowSettingsWarning(string? message)
    {
        _settingsWarning.Text = message;
        _settingsWarning.Visible = message is not null;
    }

    private void ShowNotice(string? message, bool error = false, bool retry = false, bool cancel = false)
    {
        _noticeError = error;
        _noticeRetry = retry;
        _status.Text = message;
        _status.ForeColor = error ? _colors.Error : _colors.Muted;
        _retry.Visible = retry;
        _cancelOpen.Visible = cancel;
        _cancelOpen.Enabled = cancel && _opening is { IsCancellationRequested: false };
        _notice.Visible = message is not null;
        FitNotice();
    }

    private void FitNotice() => _status.MaximumSize = new(Math.Max(1, _notice.Width - _notice.Padding.Horizontal -
        (_noticeRetry ? _retry.Width + _retry.Margin.Horizontal : 0) -
        (_cancelOpen.Visible ? _cancelOpen.Width + _cancelOpen.Margin.Horizontal : 0)), 0);

    public void ApplyTheme(HubTheme theme)
    {
        bool dark = theme == HubTheme.Dark;
        _colors = ControlTokens.For(dark);
        ForeColor = _colors.Text;
        BackColor = _colors.Canvas;
        _notice.BackColor = _colors.Panel;
        _status.ForeColor = _noticeError ? _colors.Error : _colors.Muted;
        _settingsWarning.ForeColor = _colors.Muted;
        _contextBar.BackColor = _colors.Panel;
        _contextText.ForeColor = _colors.Text;
        ExplorerUi.Theme(_contextClear, dark);
        ExplorerUi.Theme(_cancelOpen, dark);
        _retry.Accent = dark ? _identity.Accent : _identity.LightInk;
        _retry.ForeColor = dark ? Color.Black : Color.White;
        _retry.Invalidate();
        _sidebar.ApplyTheme(dark);
        ExplorerUi.Theme(_resetLayout, dark);
        foreach (var button in _buttons) button.ApplyTheme(XmlFeedExplorerModule.Id, dark);
        foreach (var section in _sections) section.ApplyTheme(_colors, dark);
    }

    public Task StopAsync() => _shutdown ??= StopCoreAsync();

    internal const string ClosedForRestore = "XML Feed Explorer je uzavřený kvůli obnově dat a nic neukládá. " +
        "Po vrácení obnovy se znovu otevře, po dokončené obnově až po restartu RadimHubu.";

    /// <summary>
    /// Closes this instance for a data restore (SPB-07D.5). The view shows the closed state at once. A pending save completes
    /// as accepted work, then admission closes and every read, section, the catalog open and the scheduler with its watchers,
    /// pins and handles stop exactly as at shutdown. Afterwards the settings store and the catalog instance retire, so this
    /// instance never writes again. It stays closed; a released freeze replaces it with a new instance.
    /// </summary>
    internal Task CloseForRestoreAsync()
    {
        _page.Visible = false;
        _contextBar.Visible = false;
        // Only the commands are disabled; the module title stays legible.
        foreach (var button in _buttons) button.Enabled = false;
        _resetLayout.Enabled = false;
        ShowSettingsWarning(null);
        ShowNotice(ClosedForRestore);
        return StopAsync();
    }

    private async Task StopCoreAsync()
    {
        if (_saveDelay.Enabled || _unsavedSettings) FlushSettings();
        _stopping = true;
        _poll.Stop();
        _openClock.Stop();
        Task cancellation = _lifetime.CancelAsync();
        Task reads = _operations.DrainReadsAsync();
        Task viewer = _viewer.StopAsync();
        Task mapping = _mapping.StopAsync();
        Task search = _search.StopAsync();
        Task analysis = _analysis.StopAsync();
        await _initialization;
        Task schedulerStop = Task.CompletedTask;
        if (_scheduler is UpdateScheduler scheduler)
        {
            scheduler.Progress -= OnProgress;
            schedulerStop = Task.Run(scheduler.StopAsync);
        }
        try { await Task.WhenAll(schedulerStop, cancellation, reads, viewer, mapping, search, analysis, _refresh, _settingsWork); }
        finally
        {
            // Everything of this instance has ended. Nothing of it may write again: not a late callback, a timer or the
            // shutdown after a restore (SPB-07D.5).
            _settings.Retire();
            _scheduler?.Catalog.Retire();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _poll.Dispose();
            _saveDelay.Dispose();
            _openClock.Dispose();
            _lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
