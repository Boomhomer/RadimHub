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
    private readonly ModuleIdentity _identity = ModuleIdentity.For(XmlFeedExplorerModule.Id);
    private readonly ExplorerBrand _brand = new();
    private readonly OverviewSection _overview = new();
    private readonly ExplorerSectionView[] _sections;
    private readonly ExplorerNavigationButton[] _buttons;
    private readonly TableLayoutPanel _navigation = new() { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new(10, 7, 10, 8), Margin = Padding.Empty };
    private readonly Panel _page = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly TableLayoutPanel _notice = new() { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty, Padding = new(22, 5, 14, 5) };
    private readonly Label _status = new() { AutoSize = true, Anchor = AnchorStyles.Left, Margin = Padding.Empty };
    private readonly FluentButton _retry = new() { Text = "Zkusit znovu", Primary = true, Anchor = AnchorStyles.Right, Margin = new(8, 0, 0, 0) };
    private readonly Label _settingsWarning = new() { AutoSize = true, Margin = new(22, 6, 22, 6), Visible = false };
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 250 };
    private bool _started, _stopping, _noticeError, _noticeRetry, _userSelected;
    private ExplorerSection _selected;
    private UpdateScheduler? _scheduler;
    private int _dirty = 1;
    private long _refreshAfter;
    private Task _initialization = Task.CompletedTask, _refresh = Task.CompletedTask, _settingsWork = Task.CompletedTask;
    private Task? _shutdown;
    private ControlTokens _colors = ControlTokens.Dark;

    public ExplorerWorkspace(ModuleContext context)
    {
        _context = context;
        _lifetime = CancellationTokenSource.CreateLinkedTokenSource(context.Lifetime);
        _settings = new(context.DataDirectory);
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Dock = DockStyle.Fill;
        SuspendLayout();

        _sections = [_overview, new LibrarySection(), new ViewerSection(), new MappingSection(),
            new SearchSection(), new AnalysisSection(), new TasksSection()];
        string[] glyphs = ["\uE80F", "\uE8B7", "\uE943", "\uE81E", "\uE721", "\uE9D2", "\uE9F5"];
        _buttons = new ExplorerNavigationButton[_sections.Length];
        _navigation.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _navigation.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        _navigation.Controls.Add(_brand, 0, _navigation.RowCount++);
        for (int i = 0; i < _sections.Length; i++)
        {
            ExplorerSection section = (ExplorerSection)i;
            var button = new ExplorerNavigationButton(_sections[i].AccessibleName!, glyphs[i])
                { TabIndex = i, Name = $"Navigate{section}" };
            button.Click += (_, _) =>
            {
                if (_stopping || _lifetime.IsCancellationRequested) return;
                _userSelected = true;
                SelectSection(section);
                _settingsWork = SaveSettingsAsync(_settingsWork, section);
            };
            _buttons[i] = button;
            _navigation.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
            _navigation.Controls.Add(button, 0, _navigation.RowCount++);
        }
        _navigation.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _navigation.RowCount++;
        _page.Controls.AddRange(_sections);
        _notice.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _notice.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _notice.Controls.Add(_status, 0, 0);
        _notice.Controls.Add(_retry, 1, 0);
        _notice.SizeChanged += (_, _) => FitNotice();
        _retry.Click += (_, _) =>
        {
            if (_scheduler is null) StartInitialization();
            else StartRefresh();
        };

        var work = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 1, RowCount = 3, TabIndex = 1 };
        work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        work.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        work.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        work.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        work.Controls.Add(_notice, 0, 0);
        work.Controls.Add(_settingsWarning, 0, 1);
        work.Controls.Add(_page, 0, 2);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 186));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(_navigation, 0, 0);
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
        if (_started) UpdatePolling();
    }

    private void SelectSection(ExplorerSection section)
    {
        _selected = section;
        if (_scheduler is not null && section != ExplorerSection.Overview) ShowNotice(null);
        for (int i = 0; i < _sections.Length; i++)
        {
            bool selected = i == (int)section;
            _sections[i].Visible = selected;
            _buttons[i].SelectSection(selected);
        }
        UpdatePolling();
    }

    private void StartInitialization()
    {
        if (_stopping || _lifetime.IsCancellationRequested || _scheduler is not null || !_initialization.IsCompleted) return;
        _initialization = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        ShowNotice("Otevírání katalogu XML feedů…");
        var opened = new TaskCompletionSource<UpdateScheduler>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            _context.Tasks.Start(XmlFeedExplorerModule.Id, "XML Feed Explorer · otevření katalogu", async (token, _) =>
            {
                using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, _lifetime.Token);
                try
                {
                    string worker = Path.Combine(AppContext.BaseDirectory, "XmlWorker", "RadimHub.XmlWorker.exe");
                    if (!File.Exists(worker)) throw new FileNotFoundException("Chybí RadimHub.XmlWorker.exe.");
                    opened.SetResult(await UpdateScheduler.OpenAsync(_context.DataDirectory, new WorkerClient(worker),
                        cancellation.Token).ConfigureAwait(false));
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
            _scheduler = await opened.Task;
            if (_stopping || _lifetime.IsCancellationRequested) return;
            _scheduler.Progress += OnProgress;
            ShowNotice(null);
            UpdatePolling();
        }
        catch (OperationCanceledException)
        {
            if (!_stopping && !_lifetime.IsCancellationRequested)
                ShowNotice("Otevírání katalogu bylo zrušeno.", error: true, retry: true);
        }
        catch (Exception error)
        {
            if (!_stopping && !_lifetime.IsCancellationRequested)
                ShowNotice(error.Message, error: true, retry: true);
        }
    }

    private static string InitializationError(Exception error) => error switch
    {
        FileNotFoundException => "Chybí XML worker. Otevřete úplné sestavení RadimHubu.",
        { Message: "UnknownCatalog" or "DamagedCatalog" } => "Katalog je poškozený nebo používá nepodporovaný formát.",
        { Message: "LocalFixedVolumeRequired" } => "Katalog vyžaduje místní pevný disk.",
        UnauthorizedAccessException => "RadimHub nemá přístup k datům katalogu.",
        _ => "Katalog se nepodařilo otevřít. Ověřte dostupnost dat a případné použití katalogu jinou instancí."
    };

    // The worker thread only marks a bounded flag. The UI timer consumes it and
    // also observes queue and audit changes that do not produce a progress event.
    private void OnProgress(UpdateProgress progress)
    {
        if (progress.Stage is "SourceCheck" or "Index" or "Activation" or "MaintenanceBatch")
            Interlocked.Exchange(ref _dirty, 1);
    }

    private bool OverviewVisible => Visible && _selected == ExplorerSection.Overview;

    private void UpdatePolling()
    {
        bool active = !_stopping && !_lifetime.IsCancellationRequested && _scheduler is not null && OverviewVisible;
        _poll.Enabled = active;
        if (active)
        {
            Interlocked.Exchange(ref _dirty, 1);
            StartRefresh();
        }
    }

    private void StartRefresh()
    {
        if (_stopping || _lifetime.IsCancellationRequested || _scheduler is null || !_refresh.IsCompleted) return;
        Interlocked.Exchange(ref _dirty, 0);
        _refreshAfter = Environment.TickCount64 + 5_000;
        _refresh = RefreshAsync(_scheduler);
    }

    private async Task RefreshAsync(UpdateScheduler scheduler)
    {
        CancellationToken token = _lifetime.Token;
        try
        {
            var (snapshot, queue) = await Task.Run(() => (scheduler.Catalog.ReadOverview(token), scheduler.Queue()), token);
            if (_stopping || token.IsCancellationRequested || !OverviewVisible) return;
            _overview.ShowSnapshot(snapshot, queue);
            ShowNotice(null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            System.Diagnostics.Debug.WriteLine(error);
            if (!_stopping && !token.IsCancellationRequested && OverviewVisible)
                ShowNotice("Přehled katalogu se nepodařilo obnovit.", error: true, retry: true);
        }
    }

    private async Task LoadSettingsAsync()
    {
        var (section, warning) = await Task.Run(_settings.Load);
        if (_stopping || _lifetime.IsCancellationRequested) return;
        if (!_userSelected) SelectSection(section);
        ShowSettingsWarning(warning);
    }

    private async Task SaveSettingsAsync(Task earlier, ExplorerSection section)
    {
        await earlier;
        string? warning = await Task.Run(() => _settings.Save(section));
        if (!_stopping && warning is not null) ShowSettingsWarning(warning);
    }

    private void ShowSettingsWarning(string? message)
    {
        _settingsWarning.Text = message;
        _settingsWarning.Visible = message is not null;
    }

    private void ShowNotice(string? message, bool error = false, bool retry = false)
    {
        _noticeError = error;
        _noticeRetry = retry;
        _status.Text = message;
        _status.ForeColor = error ? _colors.Error : _colors.Muted;
        _retry.Visible = retry;
        _notice.Visible = message is not null;
        FitNotice();
    }

    private void FitNotice() => _status.MaximumSize = new(Math.Max(1, _notice.Width - _notice.Padding.Horizontal -
        (_noticeRetry ? _retry.Width + _retry.Margin.Horizontal : 0)), 0);

    public void ApplyTheme(HubTheme theme)
    {
        bool dark = theme == HubTheme.Dark;
        _colors = ControlTokens.For(dark);
        ForeColor = _colors.Text;
        BackColor = _colors.Canvas;
        _navigation.BackColor = _notice.BackColor = _colors.Panel;
        _status.ForeColor = _noticeError ? _colors.Error : _colors.Muted;
        _settingsWarning.ForeColor = _colors.Muted;
        _retry.Accent = dark ? _identity.Accent : _identity.LightInk;
        _retry.ForeColor = dark ? Color.Black : Color.White;
        _retry.Invalidate();
        _brand.ApplyTheme(_colors, dark);
        foreach (var button in _buttons) button.ApplyTheme(_colors, _identity.AccentFor(dark), _identity.Ink(dark));
        foreach (var section in _sections) section.ApplyTheme(_colors, dark);
    }

    public Task StopAsync() => _shutdown ??= StopCoreAsync();

    private async Task StopCoreAsync()
    {
        _stopping = true;
        _poll.Stop();
        Task cancellation = _lifetime.CancelAsync();
        await _initialization;
        Task schedulerStop = Task.CompletedTask;
        if (_scheduler is UpdateScheduler scheduler)
        {
            scheduler.Progress -= OnProgress;
            schedulerStop = Task.Run(scheduler.StopAsync);
        }
        await Task.WhenAll(schedulerStop, cancellation, _refresh, _settingsWork);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _poll.Dispose();
            _lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
