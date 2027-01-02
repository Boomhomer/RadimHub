using RadimHub.Controls;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell.UI;

namespace RadimHub.Shell;

public sealed class MainForm : Form
{
    private readonly ModuleHost _host;
    private readonly TaskService _tasks;
    private readonly ShellSettingsStore _settingsStore;
    private readonly Panel _workspace = new() { Dock = DockStyle.Fill };
    private readonly HubHome _home;
    private readonly RatioSplitContainer _desktop = new()
    {
        Name = "HomeDesktop", Dock = DockStyle.Fill, FirstMinimum = 660, SecondMinimum = 280,
        SplitterName = "Šířka InfoCentra", Panels = RatioSplitPanels.First
    };
    private readonly HomeDashboard _info;
    private readonly HubButton _hideInfo = new() { Name = "HideInfoCenter", Text = "Skrýt", AccessibleName = "Skrýt InfoCenter", Chrome = true };
    private readonly Label _infoTitle = new() { Text = "InfoCenter", AutoSize = true };
    /// <summary>RH-080: the InfoCenter content scrolls on its own below the fixed title and Skrýt.</summary>
    private readonly Panel _infoScroll = new() { Name = "InfoCenterScroll", AccessibleName = "Obsah InfoCenteru" };
    private HomeAppearance _appearance = new();
    private readonly HubHeader _header = new();
    private readonly HubStatusBar _statusBar = new();
    private readonly HubButton _homeButton;
    private readonly Label _status;
    private readonly TableLayoutPanel _root = new() { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = Padding.Empty, Margin = Padding.Empty };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 150 };
    private Icon _applicationIcon = BrandingAssets.CreateIcon(32);
    internal NotifyIcon TrayIcon { get; } = new();
    private readonly ContextMenuStrip _trayMenu = new() { ShowImageMargin = false };
    private FormWindowState _restoreState;
    private bool _exitRequested;
    private bool _startHidden;
    private TraySettings _tray = new();
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<Task<string?>>? PrepareEditorsClose { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal ShellShutdownPlan? ShutdownPlan { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal TimeSpan ShutdownTimeout { get; set; } = TimeSpan.FromSeconds(2);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal LoginStartup? LoginStartup { get; set; }
    private enum ShutdownState
    {
        Idle,
        PreparingPhaseA,
        WaitingForTasks,
        ShuttingDownPhaseB,
        ShutdownFailedRetryable,
        ReadyToDispose
    }

    private ShutdownState _shutdownState = ShutdownState.Idle;
    private bool _waitingForTasksToClose => _shutdownState == ShutdownState.WaitingForTasks;
    private CancellationTokenSource? _waitCloseCts;
    private string? _stickyNotice;
    private bool _stickyNoticeWarning;
    private long _stickyNoticeUntilTick;
    private long _lastStatusTaskVersion = -1;
    private bool _lastStatusStickyActive;
    private string? _lastStatusStickyText;
    private bool _lastStatusStickyWarning;
    private int _lastStatusOpenTabs = -1;
    private int _lastStatusFaulted = -1;
    internal void RequireVisibleStartup() => _startHidden = false;
    private HubTheme _theme;
    // The stored home layout ID (RN-03.1); an unknown well-formed ID of a newer build is kept until the user picks another.
    private string? _homeLayoutId;
    private bool _restoreTabs;
    private string[]? _pendingRestoreTabs;
    private readonly SettingsAdapters? _settingsAdapters;
    private readonly IReadOnlyList<SettingsFamily> _profileFamilies;
    private SettingsWorkspace? _settings;
    private Control? _previousFocus;
    // The view active before the settings tab (MEM-01B): Escape returns to it while its tab is still open.
    private string? _beforeSettings;
    private bool _closing;
    private bool _closeRetryRequested;
    // Tab closes in progress (RN-02.1): a second request for the same module joins the running close.
    private readonly Dictionary<string, Task<bool>> _tabCloses = new(StringComparer.Ordinal);
    private readonly HomeNotes? _homeNotes;
    private bool _shutdownRequested;
    private bool _canClose;
    private bool _resourcesDisposed;
    private TaskCompletionSource<bool>? _closeWithoutSaving;
    public string? ActiveModuleId => _host.ActiveId;
    /// <summary>The active tab: the settings tab, a module or null for Home.</summary>
    internal string? ActiveView => _settings?.Visible == true ? HubHeader.SettingsId : _host.ActiveId;
    public MainForm(ModuleHost host, TaskService tasks, ShellSettingsStore settingsStore)
        : this(host, tasks, settingsStore, null) { }

    internal MainForm(ModuleHost host, TaskService tasks, ShellSettingsStore settingsStore, SettingsAdapters? settingsAdapters,
        IReadOnlyList<SettingsFamily>? profileFamilies = null, HomeSources? homeSources = null, HomeNotes? homeNotes = null)
    {
        _homeNotes = homeNotes;
        _profileFamilies = profileFamilies ?? [];
        _host = host; _tasks = tasks; _settingsStore = settingsStore;
        _settingsAdapters = settingsAdapters;
        _home = new HubHome(host.Available, OpenModule, PlannedModules.Except(host.Available), showSettings: ShowSettings);
        _header.ModuleRequested += OpenModule;
        _header.CloseRequested += id => _ = CloseModulesAsync([id]);
        _header.CloseOthersRequested += id => _ = CloseModulesAsync(_header.TabOrder.Where(other => other != id).ToArray());
        _header.CloseAllRequested += () => _ = CloseModulesAsync(_header.TabOrder);
        _homeButton = _header.HomeButton; _status = _statusBar.StateLabel;
        _statusBar.ShowTasksHandler = ShowTasksDialog;
        _host.ActivationRequested += ActivateModule;
        SettingsLoad loaded = settingsStore.Load();
        _tray = loaded.Settings.Tray ?? new();
        _startHidden = _tray.StartHidden && loaded.Warning is null;
        _theme = loaded.Settings.Theme;
        _homeLayoutId = HomeLayouts.Stored(loaded.Settings.HomeLayout);
        _restoreTabs = loaded.Settings.RestoreTabs;
        _pendingRestoreTabs = loaded.Settings.LastTabs;
        _appearance = loaded.Settings.Appearance ?? new();
        _home.SetCards(loaded.Settings.Cards ?? new());
        _home.Mode = HomeLayoutCatalog.FromId(_homeLayoutId);
        _home.ShowTasks = () => _statusBar.ShowDetails();
        _home.ShowBackups = () => ShowSettingsSection(4);
        _home.SetSources(homeSources);
        Text = BrandingAssets.ProductName; Icon = _applicationIcon; MinimumSize = new Size(840,600);
        Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.Manual;
        Rectangle requested = new(loaded.Settings.X, loaded.Settings.Y, loaded.Settings.Width, loaded.Settings.Height);
        if (!Screen.AllScreens.Any(screen => Rectangle.Intersect(screen.WorkingArea, requested) is { Width: >= 100, Height: >= 100 }))
            requested.Location = Screen.PrimaryScreen!.WorkingArea.Location + new Size(40,40);
        Bounds = requested;
        if (loaded.Settings.Maximized) WindowState = FormWindowState.Maximized;
        _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, HubHeader.BarHeight));
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        _homeButton.Click += (_, _) => ShowHome();
        _header.SearchButton.Click += (_, _) => ShowCommandPalette();
        _header.ThemeButton.Click += (_, _) => ChangeSettingsTheme(_theme == HubTheme.Dark ? HubTheme.Light : HubTheme.Dark);
        _header.SettingsButton.Click += (_, _) => ShowSettings();
        _header.TasksButton.Click += (_, _) => _statusBar.ShowDetails();
        _header.AboutButton.Click += (_, _) => ShowAboutDialog();
        _header.Margin = _workspace.Margin = _statusBar.Margin = Padding.Empty;
        _root.Controls.Add(_header,0,0); _root.Controls.Add(_workspace,0,1); _root.Controls.Add(_statusBar,0,2);
        Controls.Add(_root);
        _info = new HomeDashboard(_home.Data, host.Available.Any(m => m.Id == "Kalendar"),
            () => _statusBar.ShowDetails(), () => OpenModule("Kalendar"), infoCenter: true, openBackups: () => ShowSettingsSection(4));
        _desktop.First.Controls.Add(_home);
        _infoScroll.Controls.Add(_info);
        PanelScroll.Attach(_infoScroll);
        _desktop.Second.Controls.AddRange([_infoTitle, _hideInfo, _infoScroll]);
        _hideInfo.Click += (_, _) =>
        {
            _homeButton.Focus();
            ChangeAppearance(_appearance with { InfoCenter = false });
        };
        _desktop.RatioCommitted += (_, _) =>
        {
            int width = (int)Math.Round(_desktop.Second.Width * 96d / _desktop.DeviceDpi);
            ChangeAppearance(_appearance with { PanelWidth = Math.Clamp(width, 280, 600) });
        };
        // WinForms does not forward a hidden ancestor's visibility change to every descendant.
        _desktop.VisibleChanged += (_, _) => _home.UpdateVisibility();
        _desktop.SizeChanged += (_, _) => ArrangeDesktop();
        _desktop.DpiChangedAfterParent += (_, _) => ArrangeDesktop();
        _desktop.Second.VisibleChanged += (_, _) => ArrangeInfo();
        _desktop.Second.SizeChanged += (_, _) => ArrangeInfo();
        _info.HeightChanged += (_, _) => ArrangeInfo();
        _workspace.Controls.Add(_desktop);
        ArrangeDesktop();
        ApplyTheme();
        UpdateChromeScale();
        ShowHome(); // Never restore an active module from persistent settings.
        RefreshStatus();
        _timer.Tick += (_, _) => RefreshStatus();
        Shown += (_, _) =>
        {
            if (loaded.Warning is not null)
                MessageBox.Show(this, loaded.Warning, "Nastavení Shellu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (_restoreTabs && _pendingRestoreTabs is { Length: > 0 } pending)
            {
                _pendingRestoreTabs = null;
                var available = _host.Available.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
                foreach (string id in pending)
                    if (available.Contains(id)) OpenModule(id);
            }
        };
        FormClosing += ClosingAsync;
        _trayMenu.Items.Add("Otevřít RadimNexus", null, (_, _) => RestoreWindow());
        _trayMenu.Items.Add("Přehled úloh", null, (_, _) =>
        {
            if (!RestoreWindow()) return;
            RefreshStatus();
            _statusBar.ShowDetails();
        });
        _trayMenu.Items.Add("Nastavení", null, (_, _) => { if (RestoreWindow()) ShowSettings(); });
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add("Ukončit RadimNexus", null, (_, _) => ExitFromTray());
        foreach (ToolStripMenuItem item in _trayMenu.Items.OfType<ToolStripMenuItem>())
            item.Padding = new Padding(8, 5, 10, 5);
        TrayIcon.Text = BrandingAssets.ProductName;
        TrayIcon.Icon = _applicationIcon;
        TrayIcon.ContextMenuStrip = _trayMenu;
        TrayIcon.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) RestoreWindow(); };
        TrayIcon.Visible = true;
    }

    private void ActivateModule(string id)
    {
        if (RestoreWindow()) OpenModule(id);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(nint window);

    internal bool RestoreWindow()
    {
        if (_closing || _shutdownState is ShutdownState.PreparingPhaseA or ShutdownState.ShuttingDownPhaseB or ShutdownState.ReadyToDispose ||
            IsDisposed || Disposing) return false;
        _startHidden = false;
        if (WindowState == FormWindowState.Minimized) WindowState = _restoreState;
        if (!Visible) Show();
        Activate();
        return Enabled && IsWindowEnabled(Handle);
    }

    private void EnsureWindowVisibleForShutdown()
    {
        if (IsDisposed || Disposing) return;
        _startHidden = false;
        if (WindowState == FormWindowState.Minimized) WindowState = _restoreState;
        if (!Visible) Show();
        Activate();
    }

    private void ExitFromTray()
    {
        if (_shutdownState is ShutdownState.PreparingPhaseA or ShutdownState.ShuttingDownPhaseB)
        {
            try
            {
                if (WindowState == FormWindowState.Minimized) WindowState = _restoreState;
                if (!Visible) Show();
                Activate();
            }
            catch { }
            return;
        }
        if (!RestoreWindow()) return;
        _exitRequested = true;
        try { Close(); }
        finally { _exitRequested = false; }
    }

    protected override void SetVisibleCore(bool value)
    {
        // Consume only the first Show requested by the WinForms application loop. Keep a window handle for activation.
        if (value && _startHidden)
        {
            _startHidden = false;
            _ = Handle;
            return;
        }
        base.SetVisibleCore(value);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (_resourcesDisposed || _closing || _shutdownRequested) return;
        _timer.Enabled = Visible;
        if (Visible) RefreshStatus();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState != FormWindowState.Minimized) _restoreState = WindowState;
        else if (_tray.Minimize && Visible && !_shutdownRequested && !_exitRequested) Hide();
    }
    /// <summary>The Home appearance; setting it applies and saves it like the Settings page does.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal HomeAppearance HomeAppearance { get => _appearance; set => ChangeAppearance(value); }

    private void ChangeAppearance(HomeAppearance appearance)
    {
        if (_shutdownRequested || appearance == _appearance) return;
        _appearance = appearance;
        ArrangeDesktop();
        _settings?.RefreshAppearance();
        SaveShellSettings();
    }

    private void ArrangeDesktop()
    {
        // MEM-02B: the pinned notes are created the first time they are shown; hiding keeps the board and every pin.
        if (_appearance.Notes && _homeNotes is { } notes && _home.Board is null)
            _home.SetBoard(notes.Module.CreateHomeBoard(notes.Directory, () => OpenModule(notes.Module.Info.Id)));
        bool show = _appearance.InfoCenter && _desktop.Fits;
        if (!show && _desktop.Second.ContainsFocus) _homeButton.Focus();
        _desktop.Panels = show ? RatioSplitPanels.Both : RatioSplitPanels.First;
        if (show)
        {
            double unit = _desktop.DeviceDpi / (96d * _desktop.Available);
            _desktop.MinimumRatio = Math.Max(0, 1 - 600 * unit);
            _desktop.DefaultRatio = 1 - 320 * unit;
            _desktop.Ratio = 1 - _appearance.PanelWidth * unit;
            ArrangeInfo();
        }
        _home.SetAppearance(_appearance, show);
    }

    private void ArrangeInfo()
    {
        Panel panel = _desktop.Second;
        if (_desktop.Panels != RatioSplitPanels.Both || panel.Width == 0) return;
        int Px(int value) => (int)Math.Round(value * panel.DeviceDpi / 96d);
        int width = Math.Max(1, panel.Width - SystemInformation.VerticalScrollBarWidth - Px(32));
        // The title row stays in place; only the content below it scrolls.
        _infoTitle.Location = new Point(Px(16), Px(16));
        _hideInfo.SetBounds(Px(16) + width - Px(76), Px(8), Px(76), Px(34));
        _infoScroll.SetBounds(0, Px(48), panel.ClientSize.Width, Math.Max(1, panel.ClientSize.Height - Px(48)));
        int y = _infoScroll.AutoScrollPosition.Y;
        _info.SetBounds(Px(16), y + Px(4), width, _info.HeightForWidth(width));
        _infoScroll.AutoScrollMinSize = new Size(0, _info.Bottom - y + Px(16));
        // Recompute the scroll range after the split has resized a previously hidden panel.
        if (_infoScroll.HorizontalScroll.Visible) _infoScroll.PerformLayout();
    }

    public void ShowHome()
    {
        if (_closing || _shutdownRequested) return;
        HideSettings();
        foreach (Control control in _workspace.Controls)
            if (control.Visible != (control == _desktop)) control.Visible = control == _desktop;
        _desktop.BringToFront(); _host.Home(); _header.ShowModule(null); _statusBar.SetModule(null);
        var homeMin = new Size(840, 600);
        if (MinimumSize != homeMin) MinimumSize = homeMin;
    }
    public void OpenModule(string id)
    {
        if (id == HubHeader.SettingsId) { ShowSettings(); return; }
        if (_closing || _shutdownRequested || _host.IsClosing(id)) return;
        HideSettings();
        try
        {
            UserControl screen = _host.Open(id);
            bool added = !_workspace.Controls.Contains(screen);
            if (added) { screen.Dock = DockStyle.Fill; _workspace.Controls.Add(screen); }
            foreach (Control control in _workspace.Controls)
                if (control.Visible != (control == screen)) control.Visible = control == screen;
            screen.BringToFront();
            if (added) PerformLayout();
            var nextMin = new Size(Math.Max(840, screen.MinimumSize.Width + Width - _workspace.ClientSize.Width),
                Math.Max(600, screen.MinimumSize.Height + Height - _workspace.ClientSize.Height));
            if (MinimumSize != nextMin) MinimumSize = nextMin;
            ModuleInfo info = _host.Available.Single(module => module.Id == id);
            _header.ShowModule(info);
            _statusBar.SetModule(info);
        }
        catch (Exception exception)
        { MessageBox.Show(this, exception.Message, "Modul nelze otevřít", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
    public void SetTheme(HubTheme theme)
    {
        if (_shutdownRequested) return;
        _theme = theme; ApplyTheme();
    }
    private void ApplyTheme()
    {
        ShellPalette palette = ShellPalette.For(_theme);
        BackColor = _workspace.BackColor = _root.BackColor = palette.Canvas;
        ForeColor = palette.Text;
        HubMenuRenderer.Apply(_trayMenu, palette);
        _header.ApplyPalette(palette); _home.ApplyPalette(palette); _statusBar.ApplyPalette(palette);
        _desktop.ApplyTheme(ControlTokens.For(palette.IsDark), palette.Accent);
        _info.Palette = _hideInfo.Palette = palette;
        _infoTitle.ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : palette.Text;
        PanelScroll.ApplyTheme(_infoScroll, palette.IsDark);
        _desktop.Second.BackColor = _infoScroll.BackColor = _info.BackColor = _hideInfo.BackColor =
            SystemInformation.HighContrast ? SystemColors.Window : palette.Chrome;
        _settings?.ApplyTheme(_theme);
        _host.ApplyTheme(_theme);
    }
    private void UpdateChromeScale()
    {
        _root.RowStyles[0].Height = HubHeader.BarHeight * DeviceDpi / 96f;
        _root.RowStyles[2].Height = 34 * DeviceDpi / 96f;
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e); UpdateChromeScale();
        UpdateBrandIcon();
        if (_settings?.Visible != true && _host.ActiveId is string id && !_shutdownRequested) OpenModule(id);
    }
    protected override void OnHandleCreated(EventArgs e)
    { base.OnHandleCreated(e); UpdateBrandIcon(); }
    private void UpdateBrandIcon()
    {
        Icon previous = _applicationIcon;
        _applicationIcon = BrandingAssets.CreateIcon(Math.Clamp((int)Math.Round(32 * DeviceDpi / 96f), 16, 256));
        Icon = _applicationIcon;
        TrayIcon.Icon = _applicationIcon;
        previous.Dispose();
    }
    /// <summary>
    /// Opens or activates the single settings tab (MEM-01B, ADX-F05) from the home card, the header button or the tab.
    /// A new instance starts on Vzhled; an existing one keeps its section and drafts.
    /// </summary>
    private void ShowSettings()
    {
        if (_closing || _shutdownRequested) return;
        if (_settings?.Visible == true) { _header.ShowSettings(ComponentVersion.Of(typeof(MainForm))); return; }
        _previousFocus = FocusedControl(this);
        _beforeSettings = _host.ActiveId;
        bool created = _settings is null;
        if (_settings is null)
        {
            _settings = new SettingsWorkspace(_host.Available, _tasks, _settingsAdapters, _profileFamilies, ChangeSettingsTheme, RefreshStatus, _tray, SaveTray, LoginStartup)
                { Dock = DockStyle.Fill, CurrentLayout = () => _home.Mode, ChangeLayout = ChangeSettingsLayout,
                    CurrentAppearance = () => _appearance, ChangeAppearance = ChangeAppearance,
                    CurrentRestoreTabs = () => _restoreTabs, ChangeRestoreTabs = ChangeRestoreTabs,
                    CurrentCards = () => _home.Options, ChangeCards = cards =>
                    {
                        if (_shutdownRequested) return;
                        _home.SetCards(cards);
                        SaveShellSettings();
                    } };
            _workspace.Controls.Add(_settings);
        }
        _settings.ApplyTheme(_theme);
        _settings.Visible = true;
        _settings.BringToFront();
        foreach (Control control in _workspace.Controls)
            if (control != _settings) control.Visible = false;
        _host.Home();
        MinimumSize = new Size(840, 600);
        _header.ShowSettings(ComponentVersion.Of(typeof(MainForm)));
        _statusBar.SetModule(null);
        if (created) _settings.OpenAppearance();
    }

    /// <summary>Switching to another tab only hides the settings: their section and any draft stay as they are.</summary>
    private void HideSettings()
    {
        if (_settings?.Visible == true) _settings.Hide();
    }

    /// <summary>
    /// Closes the settings tab: the usual draft confirmation and the running-work check first, then the instance is released
    /// so the next opening starts afresh. A refusal keeps the tab and its state.
    /// </summary>
    private bool CloseSettings()
    {
        if (_settings is null) { _header.RemoveTab(HubHeader.SettingsId); return true; }
        bool visible = _settings.Visible;
        if (!_settings.CanLeave()) return false;
        if (visible) LeaveClosingTab(HubHeader.SettingsId);
        SettingsWorkspace settings = _settings;
        _settings = null;
        _workspace.Controls.Remove(settings);
        settings.Dispose();
        _header.RemoveTab(HubHeader.SettingsId);
        return true;
    }

    private void ChangeSettingsTheme(HubTheme theme)
    {
        SetTheme(theme);
        SaveShellSettings();
    }

    private void ChangeRestoreTabs(bool enabled)
    {
        if (_shutdownRequested || _restoreTabs == enabled) return;
        _restoreTabs = enabled;
        SaveShellSettings();
    }

    internal void ShowSettingsSection(int sectionId)
    {
        if (_closing || _shutdownRequested) return;
        ShowSettings();
        _settings?.OpenSectionById(sectionId);
    }

    private void ShowAboutDialog()
    {
        using var dialog = new AboutDialog(_host.Available, _theme);
        dialog.ShowDialog(this);
    }

    internal CommandPaletteDialog CreateCommandPalette()
    {
        var entries = new List<PaletteEntry>
        {
            new("shell:home", "Akce", "Domů", "Přepnout na domovskou obrazovku", "Ctrl+1", ShowHome, Priority: 20)
        };
        foreach (ModuleInfo module in _host.Available)
            entries.Add(new("mod:" + module.Id, "Modul", module.Name, module.Description, null, () => OpenModule(module.Id), module.Id, Priority: 30));
        entries.Add(new("shell:theme", "Akce",
            _theme == HubTheme.Dark ? "Přepnout na světlý motiv" : "Přepnout na tmavý motiv",
            "Okamžitě změní barevný motiv v celé aplikaci", null,
            () => ChangeSettingsTheme(_theme == HubTheme.Dark ? HubTheme.Light : HubTheme.Dark), Priority: 15));
        entries.Add(new("shell:settings", "Akce", "Nastavení", "Vzhled, obecné volby, zálohy a o aplikaci", null, ShowSettings, Priority: 14));
        entries.Add(new("shell:backups", "Akce", "Zálohování a údržba", "Zálohy V2, obnova dat, diagnostika a úložiště", null, () => ShowSettingsSection(4), Priority: 13));
        entries.Add(new("shell:tasks", "Akce", "Přehled úloh", "Běžící a dokončené úlohy modulů", null, () => _statusBar.ShowDetails(), Priority: 12));
        entries.Add(new("shell:about", "Akce", "O aplikaci", "Verze modulů a historie změn", null, ShowAboutDialog, Priority: 11));
        foreach (HomeLayoutCatalog.Entry layout in HomeLayoutCatalog.All)
        {
            HomeLayoutKind kind = layout.Kind;
            entries.Add(new("layout:" + layout.Id, "Vzhled", "Rozložení Domů: " + layout.Name, layout.Description, null, () => ChangeSettingsLayout(kind), Priority: 5));
        }
        IReadOnlyList<string> openTabs = _header.TabOrder;
        if (openTabs.Count > 0)
        {
            entries.Add(new("tabs:close-all", "Akce", "Zavřít všechny záložky", $"Zavře otevřené záložky ({openTabs.Count})", null,
                () => _ = CloseModulesAsync(openTabs), Priority: 8));
            if (ActiveView is { } active && openTabs.Any(id => id != active))
                entries.Add(new("tabs:close-others", "Akce", "Zavřít ostatní záložky", "Ponechá otevřenou jen aktivní záložku", null,
                    () => _ = CloseModulesAsync(openTabs.Where(id => id != active).ToArray()), Priority: 9));
        }

        HashSet<string> availableIds = _host.Available.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
        string? dataRoot = _settingsAdapters?.DataRoot;
        void OpenMemoirPage(Guid pageId)
        {
            OpenModule("Memoir");
            _homeNotes?.Module.OpenPageById(pageId);
        }

        return new CommandPaletteDialog(
            ShellPalette.For(_theme),
            entries,
            (query, ct) => CommandPaletteSearch.SearchLocalContent(dataRoot, availableIds.Contains, OpenModule, OpenMemoirPage, query, ct, _settingsAdapters?.ReadPathfinder));
    }

    internal void ShowCommandPalette()
    {
        if (_closing || _shutdownRequested || !Enabled || IsDisposed) return;
        using var dialog = CreateCommandPalette();
        dialog.PositionOver(this);
        if (dialog.ShowDialog(this) == DialogResult.OK)
            dialog.SelectedEntry?.Run();
    }

    /// <summary>
    /// Applies a home layout chosen in Settings (RN-03.1) without a restart: the home rearranges its existing controls, open
    /// tabs, modules and tasks are untouched. The choice is saved like the theme.
    /// </summary>
    internal void ChangeSettingsLayout(HomeLayoutKind layout)
    {
        if (_shutdownRequested) return;
        _homeLayoutId = HomeLayouts.Stored(HomeLayoutCatalog.Of(layout).Id);
        // Returning focus to a moved card would scroll the newly selected layout past its overview.
        if (_previousFocus is ModuleCard && _home.Mode != layout) _previousFocus = _homeButton;
        _home.Mode = layout;
        SaveShellSettings();
    }

    private bool SaveTray(TraySettings options)
    {
        if (_shutdownRequested) return false;
        var settings = CaptureSettings() with { Tray = options == new TraySettings() ? null : options };
        if (!_settingsStore.Save(settings, out string? error))
        {
            MessageBox.Show(this, error ?? "Nastavení nelze nyní uložit.", "Nastavení nebylo uloženo",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        _tray = options;
        return true;
    }

    private void SaveShellSettings()
    {
        if (!_settingsStore.Save(CaptureSettings(), out string? error) && error is not null)
            MessageBox.Show(this, error, "Nastavení nebylo uloženo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    /// <summary>Escape in the settings: returns to the view opened before them; the settings tab stays open.</summary>
    private void LeaveSettings()
    {
        if (_settings?.Visible != true) return;
        string? back = _beforeSettings is { } id && _host.IsOpen(id) && _header.Tab(id) is { Closing: false } ? id : null;
        ActivateTab(back);
        if (_previousFocus is { CanFocus: true }) _previousFocus.Focus();
        else _header.SettingsButton.Focus();
    }

    private static Control? FocusedControl(Control parent) =>
        parent.Focused ? parent : parent.Controls.Cast<Control>().Where(control => control.ContainsFocus)
            .Select(FocusedControl).FirstOrDefault();

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && _settings?.Visible == true) { LeaveSettings(); return true; }
        if (TabShortcut(keyData)) return true;
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>
    /// Tab shortcuts (RN-02.1). They reach the window only after the focused control and its parents declined the key, so a
    /// module's own handling wins; modal dialogs are separate windows and never see them. A tabbed panel of a module keeps
    /// Ctrl+Tab while it holds the focus, as everywhere in Windows. Unused combinations pass on unchanged.
    /// </summary>
    private bool TabShortcut(Keys keyData)
    {
        if (_closing || _shutdownRequested || !Enabled) return false;
        Keys key = keyData & Keys.KeyCode, modifiers = keyData & Keys.Modifiers;
        if (key == Keys.Tab && modifiers is Keys.Control or (Keys.Control | Keys.Shift))
        {
            for (Control? control = FocusedControl(this); control is not null && control != this; control = control.Parent)
                if (control is TabControl) return false;
            CycleTabs(modifiers.HasFlag(Keys.Shift) ? -1 : 1);
            return true;
        }
        if (key == Keys.P && modifiers is Keys.Control or (Keys.Control | Keys.Shift))
        {
            ShowCommandPalette();
            return true;
        }
        if (modifiers != Keys.Control) return false;
        if (key == Keys.W)
        {
            // Closes the active tab, the settings included; on Home nothing closes, least of all the application.
            if (ActiveView is not { } active) return false;
            _ = CloseModulesAsync([active]);
            return true;
        }
        int number = key is >= Keys.D1 and <= Keys.D9 ? key - Keys.D0 : key is >= Keys.NumPad1 and <= Keys.NumPad9 ? key - Keys.NumPad0 : 0;
        if (number == 0) return false;
        string?[] items = [null, .. _header.TabOrder];
        if (number > items.Length) return false;
        ActivateTab(items[number - 1]);
        return true;
    }

    private void CycleTabs(int step)
    {
        string?[] items = [null, .. _header.TabOrder];
        int current = Math.Max(0, Array.IndexOf(items, ActiveView));
        // A tab that is closing cannot be activated; the cycle passes over it. Home is always available.
        for (int offset = 1; offset <= items.Length; offset++)
        {
            string? candidate = items[(current + step * offset % items.Length + items.Length) % items.Length];
            if (candidate is null || !IsTabClosing(candidate)) { ActivateTab(candidate); return; }
        }
    }

    private bool IsTabClosing(string id) => _header.Tab(id)?.Closing == true || _host.IsClosing(id);

    private void ActivateTab(string? id)
    {
        if (id is null) ShowHome(); else OpenModule(id);
    }

    /// <summary>
    /// Closes module tabs in the given order and stops at the first one that stays open (RN-02.1); tabs closed before stay
    /// closed. Returns true when every tab closed.
    /// </summary>
    internal async Task<bool> CloseModulesAsync(IReadOnlyList<string> ids)
    {
        foreach (string id in ids.ToArray())
            if (!await CloseModuleAsync(id)) return false;
        return true;
    }

    /// <summary>
    /// Closes one module tab. Requests may overlap (a bulk close, the close button of another tab, Ctrl+W): a request for a
    /// module whose close already runs waits for that close and returns its outcome, so a bulk close neither stops early
    /// nor closes a module twice. A tab that no longer exists counts as closed.
    /// </summary>
    private Task<bool> CloseModuleAsync(string id)
    {
        if (_tabCloses.TryGetValue(id, out Task<bool>? running)) return running;
        if (_closing || _shutdownRequested) return Task.FromResult(false);
        if (_header.Tab(id) is null) return Task.FromResult(true);
        Task<bool> close = TrackCloseAsync(id);
        // Registered right after the synchronous start; the entry goes when the close ends (TrackCloseAsync).
        if (!close.IsCompleted) _tabCloses[id] = close;
        return close;
    }

    private async Task<bool> TrackCloseAsync(string id)
    {
        try { return await CloseTabAsync(id); }
        finally { _tabCloses.Remove(id); }
    }

    private async Task<bool> CloseTabAsync(string id)
    {
        if (id == HubHeader.SettingsId) return CloseSettings();
        if (_host.IsClosing(id)) return false;
        _header.SetClosing(id, true);
        ModuleCloseResult result;
        try { result = await _host.CloseAsync(id, () => LeaveClosingTab(id)); }
        catch (Exception exception)
        {
            if (IsDisposed) return false;
            _header.SetClosing(id, false);
            MessageBox.Show(this, "Modul se nepodařilo zavřít: " + exception.Message, "Modul nelze zavřít",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        if (IsDisposed) return result.Closed;
        if (result.Faulted)
        {
            // The release failed after the module agreed: its context is gone, so is its tab. The module stays closed.
            _header.RemoveTab(id);
            string module = _host.Available.Single(item => item.Id == id).Name;
            if (!_shutdownRequested)
                MessageBox.Show(this, result.Reason, module + " – zavření se nepodařilo dokončit", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        if (!result.Closed)
        {
            _header.SetClosing(id, false);
            string name = _host.Available.Single(module => module.Id == id).Name;
            if (result.RunningWork.Count > 0)
            {
                if (MessageBox.Show(this, result.Reason + "\n\nZobrazit přehled úloh?", name + " – záložka zůstává otevřená",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) _statusBar.ShowDetails();
            }
            else if (!_shutdownRequested)
                MessageBox.Show(this, result.Reason, name + " – záložka zůstává otevřená", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }
        _header.RemoveTab(id);
        return true;
    }

    /// <summary>
    /// Runs when the module agreed to close, before its context is released: the closing screen must not stay on view. The
    /// nearest tab on the left that is not closing too becomes active, else such a tab on the right, else Home. An inactive
    /// tab changes nothing.
    /// </summary>
    private void LeaveClosingTab(string id)
    {
        if (ActiveView != id) return;
        // Tabs closing at the same time are skipped: they cannot be activated and are about to go.
        List<string> order = [.. _header.TabOrder];
        int index = order.IndexOf(id);
        string? next = order.Take(Math.Max(0, index)).LastOrDefault(other => !IsTabClosing(other))
            ?? order.Skip(index + 1).FirstOrDefault(other => !IsTabClosing(other));
        ActivateTab(next);
        if (ActiveView == id) ShowHome();
    }

    private ShellSettings CaptureSettings()
    {
        Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        string[]? lastTabs = _restoreTabs
            ? _header.TabOrder.Where(id => id != HubHeader.SettingsId).ToArray() is { Length: > 0 } tabs ? tabs : null
            : null;
        return new() { Theme = _theme, X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height,
            Maximized = (WindowState == FormWindowState.Minimized ? _restoreState : WindowState) == FormWindowState.Maximized,
            HomeLayout = _homeLayoutId, Tray = _tray == new TraySettings() ? null : _tray,
            Appearance = _appearance == new HomeAppearance() ? null : _appearance,
            Cards = _home.Options == new HomeCards() ? null : _home.Options,
            RestoreTabs = _restoreTabs, LastTabs = lastTabs };
    }
    private void ShowStickyNotice(string message, bool warning = true, int durationMs = 6000)
    {
        _stickyNotice = message;
        _stickyNoticeWarning = warning;
        _stickyNoticeUntilTick = durationMs <= 0 ? long.MaxValue : Environment.TickCount64 + durationMs;
        RefreshStatus();
    }

    private void ClearStickyNotice()
    {
        _stickyNotice = null;
        _stickyNoticeUntilTick = 0;
    }

    internal void CancelWaitingToClose()
    {
        if (_shutdownState != ShutdownState.WaitingForTasks) return;
        _shutdownState = ShutdownState.Idle;
        _waitCloseCts?.Cancel();
        _waitCloseCts?.Dispose();
        _waitCloseCts = null;
        ClearStickyNotice();
        RefreshStatus();
    }

    private string ResolveModuleDisplayName(string moduleId)
    {
        if (string.Equals(moduleId, Backup.BackupComponentIds.Shell, StringComparison.OrdinalIgnoreCase))
            return "Zálohování a nastavení";
        if (string.Equals(moduleId, Integration.RecoveryLifecycle.ControlOwnerId, StringComparison.OrdinalIgnoreCase))
            return "Obnova dat";
        foreach (ModuleInfo info in _host.Available)
            if (string.Equals(info.Id, moduleId, StringComparison.OrdinalIgnoreCase))
                return info.Name;
        return string.IsNullOrWhiteSpace(moduleId) ? "RadimNexus" : moduleId;
    }

    internal TasksDialog CreateTasksDialog() => new(
        _tasks,
        ResolveModuleDisplayName,
        () =>
        {
            bool active = _stickyNotice is not null && Environment.TickCount64 < _stickyNoticeUntilTick;
            return active ? (_stickyNotice, _stickyNoticeWarning) : (null, false);
        },
        ShellPalette.For(_theme),
        Font);

    internal void ShowTasksDialog()
    {
        if (IsDisposed) return;
        using var dialog = CreateTasksDialog();
        dialog.ShowDialog(this);
        RefreshStatus(force: true);
    }

    private void RefreshStatus() => RefreshStatus(force: false);

    private void RefreshStatus(bool force)
    {
        if (_shutdownRequested)
        {
            if (!_closing) ShowShutdownStatus();
            return;
        }
        bool stickyActive = _stickyNotice is not null && Environment.TickCount64 < _stickyNoticeUntilTick;
        if (!stickyActive) _stickyNotice = null;
        long taskVersion = _tasks.Version;
        int openTabs = _header.TabOrder.Count(id => id != HubHeader.SettingsId);
        int faultedCount = _host.FaultedModules.Count;
        if (!force &&
            taskVersion == _lastStatusTaskVersion &&
            stickyActive == _lastStatusStickyActive &&
            _stickyNotice == _lastStatusStickyText &&
            _stickyNoticeWarning == _lastStatusStickyWarning &&
            openTabs == _lastStatusOpenTabs &&
            faultedCount == _lastStatusFaulted)
            return;

        _lastStatusTaskVersion = taskVersion;
        _lastStatusStickyActive = stickyActive;
        _lastStatusStickyText = _stickyNotice;
        _lastStatusStickyWarning = _stickyNoticeWarning;
        _lastStatusOpenTabs = openTabs;
        _lastStatusFaulted = faultedCount;

        IReadOnlyList<WorkInfo> jobs = _tasks.Snapshot;
        WorkInfo[] running = jobs.Where(job => job.State == WorkState.Running).ToArray();
        WorkInfo? last = jobs.LastOrDefault();
        string details = string.Join(Environment.NewLine + Environment.NewLine, jobs.Select(WorkSummary));
        bool failed = jobs.Any(job => job.State == WorkState.Failed);
        string state = stickyActive ? _stickyNotice! : running.Length > 0 ? "Pracuji" : failed ? "Chyba úlohy" : "Připraveno";
        bool warning = stickyActive ? _stickyNoticeWarning : failed;
        _statusBar.SetStatus(state, running.Length,
            last is null ? "Vše je připraveno k práci" : WorkSummary(last),
            details, warning);
        _header.SetTasks(running.Length, failed, details.Length > 0);
        // The home overview reuses this snapshot (RN-03.1): no second timer, no second task query.
        WorkInfo? lastFailed = jobs.LastOrDefault(job => job.State == WorkState.Failed);
        WorkInfo? first = running.FirstOrDefault();
        _home.SetOverview(new ShellOverview(state, warning, _host.Available.Count, openTabs, _host.FaultedModules,
            running.Length, first?.Name, first?.Progress is double progress ? (int)Math.Round(progress * 100) : null,
            lastFailed is null ? null : WorkSummary(lastFailed), details.Length > 0));
    }
    private string WorkSummary(WorkInfo job) => job.Name + ": " + (_tasks.GetDetail(job.Id) ?? job.Error ?? job.State switch
    {
        WorkState.Running => job.Progress is double progress ? $"Probíhá {progress:P0}" : "Probíhá",
        WorkState.Completed => "Dokončeno", WorkState.Canceled => "Zrušeno", _ => "Chyba"
    });
    private void ShowShutdownStatus()
    {
        _status.Text = _host.ShutdownError is string error
            ? error + " Prostředky zůstávají zachovány; aplikaci nelze bezpečně uzavřít."
            : "Ukončení čeká na úlohy nebo modul. Prostředky zůstávají zachovány. Zkuste okno zavřít znovu.";
        IReadOnlyList<WorkInfo> jobs = _tasks.Snapshot;
        string details = _status.Text + Environment.NewLine + Environment.NewLine +
            string.Join(Environment.NewLine + Environment.NewLine, jobs.Select(WorkSummary));
        _statusBar.SetStatus(_status.Text, jobs.Count(job => job.State == WorkState.Running), "", details, warning: true);
    }
    /// <summary>
    /// Closes the Shell for the controlled restart after a committed restore (SPB-07E.4): no draft prompt, and the stores
    /// retired by the restore save nothing. True when the window has stopped every task and module and is closing; false
    /// when the shutdown did not finish, and the window then stays in its failed-shutdown state.
    /// </summary>
    internal Task<bool> CloseWithoutSavingAsync()
    {
        if (_canClose || _shutdownState == ShutdownState.ReadyToDispose) return Task.FromResult(true);
        if (_closing || _shutdownState is ShutdownState.PreparingPhaseA or ShutdownState.ShuttingDownPhaseB || IsDisposed)
            return Task.FromResult(false);
        if (_shutdownState == ShutdownState.WaitingForTasks) CancelWaitingToClose();
        var completion = _closeWithoutSaving = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Close();
        return completion.Task;
    }

    private async void ClosingAsync(object? sender, FormClosingEventArgs e)
    {
        if (_canClose || _shutdownState == ShutdownState.ReadyToDispose) return;
        e.Cancel = true;

        // SB-RV-02: re-entrancy guard before any await or prompt.
        // While preparing Phase A, ignore duplicate close requests so dialogs/saves never double-fire.
        if (_shutdownState == ShutdownState.PreparingPhaseA) return;
        // While Phase B is actively draining, coalesce a retry request in case Phase B times out.
        if (_shutdownState == ShutdownState.ShuttingDownPhaseB || _closing) { _closeRetryRequested = true; return; }

        if (_tray.Close && e.CloseReason == CloseReason.UserClosing && !_exitRequested &&
            _shutdownState == ShutdownState.Idle && _closeWithoutSaving is null)
        {
            Hide();
            return;
        }
        if (_shutdownState == ShutdownState.WaitingForTasks)
        {
            CancelWaitingToClose();
        }

        // Phase A (PLAT-F01 / SB-RV-01 / SB-RV-01B / SB-RV-02): non-destructive checks and user decisions BEFORE irreversible shutdown.
        if (_closeWithoutSaving is null && _shutdownState == ShutdownState.Idle)
        {
            _shutdownState = ShutdownState.PreparingPhaseA;
            _closing = true;
            try
            {
                if (ShutdownPlan is { } plan)
                {
                    if (!await RunShutdownPhaseAAsync(plan))
                    {
                        if (_shutdownState == ShutdownState.PreparingPhaseA) _shutdownState = ShutdownState.Idle;
                        _closing = false;
                        _exitRequested = false;
                        return;
                    }
                }
                else
                {
                    if (_settings is not null && !_settings.ConfirmDraft())
                    {
                        _shutdownState = ShutdownState.Idle;
                        _closing = false;
                        _exitRequested = false;
                        return;
                    }
                    if (PrepareEditorsClose is { } prepare && await prepare() is { } reason)
                    {
                        _shutdownState = ShutdownState.Idle;
                        _closing = false;
                        _exitRequested = false;
                        EnsureWindowVisibleForShutdown();
                        ShowStickyNotice(reason, warning: true);
                        return;
                    }
                }
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine(exception);
                _shutdownState = ShutdownState.Idle;
                _closing = false;
                _exitRequested = false;
                string err = "Příprava ukončení selhala: " + exception.Message;
                try { EnsureWindowVisibleForShutdown(); ShowStickyNotice(err, warning: true); ShutdownPlan?.NotifyRefusal(err); }
                catch { }
                return;
            }
        }

        // Phase B (PLAT-F01): irreversible managed shutdown with guaranteed flag recovery and reliable retry.
        ClearStickyNotice();
        _shutdownState = ShutdownState.ShuttingDownPhaseB;
        _closing = true; Enabled = false; _timer.Stop(); _status.Text = "Ukončuji úlohy a moduly…";
        _shutdownRequested = true;
        // MEM-02: notes typed on Home are saved even when the Memoir tab was never opened (the host stops opened modules only).
        _homeNotes?.Module.StopNotes();
        bool tasksStopped = false, hostStopped = false;
        try
        {
            tasksStopped = await _tasks.StopAsync(ShutdownTimeout);
            if (tasksStopped)
                hostStopped = await _host.ShutdownAsync(ShutdownTimeout);
        }
        catch (Exception exception) { System.Diagnostics.Debug.WriteLine(exception); }
        finally
        {
            bool stopped = tasksStopped && hostStopped;
            if (!stopped)
            {
                _closeWithoutSaving?.TrySetResult(false);
                _closeWithoutSaving = null;
                // Always reset _closing and Enabled before UI updates so a retry Close() can never be permanently trapped.
                _shutdownState = ShutdownState.ShutdownFailedRetryable;
                _closing = false;
                Enabled = true;
                _workspace.Enabled = false;
                _homeButton.Enabled = false;
                foreach (HubTab tab in _header.Tabs) tab.Enabled = false;
                try { ShowShutdownStatus(); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
                // Close can be vetoed while the tray initiated it from a hidden window.
                try
                {
                    Show();
                    if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                    Activate();
                }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
                _timer.Start();
                if (_closeRetryRequested)
                {
                    _closeRetryRequested = false;
                    BeginInvoke((Action)Close);
                }
            }
            else
            {
                // A store retired after a committed restore declines silently: no stale write, no prompt.
                if (!_settingsStore.Save(CaptureSettings(), out string? error) && error is not null)
                    MessageBox.Show(this, error, "Nastavení nebylo uloženo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _home.Data.Stop();
                _host.Dispose(); _tasks.Dispose();
                _canClose = true;
                _shutdownState = ShutdownState.ReadyToDispose;
                _closing = false;
                BeginInvoke((Action)Close); // Let the current canceled FormClosing finish first.
                _closeWithoutSaving?.TrySetResult(true);
            }
        }
    }

    private async Task<bool> RunShutdownPhaseAAsync(ShellShutdownPlan plan)
    {
        bool admissionSealed = false;
        bool handoffToPhaseB = false;
        try
        {
            // Step A1: non-destructive check of active TaskService jobs and blocking module dialogs/operations.
            WorkInfo[] running = _tasks.Snapshot.Where(w => w.State == WorkState.Running).ToArray();
            var blockers = plan.CheckBlockers().ToList();
            if (_settings?.IsBusy == true && running.Length == 0)
                blockers.Add("Nastavení provádí operaci.");

            if (running.Length > 0 || blockers.Count > 0)
            {
                bool hasCritical = running.Any(ShellShutdownPlan.IsCriticalTask);
                EnsureWindowVisibleForShutdown();
                ShutdownWorkChoice choice = plan.ChooseWorkAction(new ShutdownWorkPrompt(running, blockers, hasCritical));
                if (choice == ShutdownWorkChoice.KeepWorking)
                {
                    ShowStickyNotice("Ukončení odloženo – můžete pokračovat v práci.", warning: false);
                    return false;
                }
                if (choice == ShutdownWorkChoice.WaitForCompletion)
                {
                    StartWaitForWorkThenClose(plan);
                    return false;
                }
                if (choice == ShutdownWorkChoice.CancelAndExit)
                {
                    if (hasCritical || blockers.Count > 0)
                    {
                        string refusal = "Kritický zápis nebo otevřené blokující okno nelze násilně přerušit. Počkejte na dokončení.";
                        ShowStickyNotice(refusal, warning: true);
                        plan.NotifyRefusal(refusal);
                        return false;
                    }
                    foreach (WorkInfo work in running) _tasks.Cancel(work.Id);
                    ShowStickyNotice("Ruším běžící úlohy před ukončením…", warning: false, durationMs: 0);
                    var drainSw = System.Diagnostics.Stopwatch.StartNew();
                    while (drainSw.Elapsed < ShutdownTimeout &&
                        _tasks.Snapshot.Any(w => w.State == WorkState.Running))
                    {
                        await Task.Delay(50);
                        if (IsDisposed) return false;
                    }
                    if (_tasks.Snapshot.Any(w => w.State == WorkState.Running) || plan.CheckBlockers().Count > 0)
                    {
                        string stillRunning = "Některé úlohy se ještě bezpečně ukončují. Počkejte na jejich doběh a ukončete RadimNexus znovu.";
                        ShowStickyNotice(stillRunning, warning: true);
                        plan.NotifyRefusal(stillRunning);
                        return false;
                    }
                    ClearStickyNotice();
                }
            }

            // Step A2: flush auto-saved stores (Memoir tab + Home, Prism working draft, Synapse workspace) before any discard decision.
            // Task admission stays open here so async save routines can execute normally.
            if (_settings is not null && !_settings.ConfirmDraft()) return false;
            if (await plan.FlushAutoSavedAsync() is { } autoErr)
            {
                EnsureWindowVisibleForShutdown();
                ShowStickyNotice(autoErr, warning: true);
                plan.NotifyRefusal(autoErr);
                return false;
            }

            // Step A3: inspect all interactive unsaved editors non-destructively in one unified decision.
            bool discardPending = false;
            IReadOnlyList<string> dirty = plan.InspectDirtyEditors();
            if (dirty.Count > 0)
            {
                EnsureWindowVisibleForShutdown();
                ShutdownDraftChoice draftChoice = plan.ChooseDraftAction(new ShutdownDraftPrompt(dirty));
                if (draftChoice == ShutdownDraftChoice.KeepWorking)
                {
                    ShowStickyNotice("Ukončení zrušeno – neuložené změny zůstávají zachovány.", warning: false);
                    return false;
                }
                if (draftChoice == ShutdownDraftChoice.SaveAllAndExit)
                {
                    if (await plan.SaveDirtyEditorsAsync() is { } saveErr)
                    {
                        EnsureWindowVisibleForShutdown();
                        ShowStickyNotice(saveErr, warning: true);
                        plan.NotifyRefusal(saveErr);
                        return false;
                    }
                }
                else if (draftChoice == ShutdownDraftChoice.DiscardAllAndExit)
                {
                    // Do NOT discard yet! Defer until Step A4 atomically seals task admission.
                    discardPending = true;
                }
            }

            // Step A4 (SB-RV-01 / SB-RV-01B): atomically check for any newly started tasks and seal TaskService admission
            // BEFORE discarding drafts or transitioning to irreversible Phase B.
            // Ownership of the admission seal stays inside this try/finally until handoffToPhaseB = true.
            if (!_tasks.TryEnterShutdown(out WorkInfo[] lateTasks))
            {
                bool lateCritical = lateTasks.Any(ShellShutdownPlan.IsCriticalTask);
                string lateErr = lateCritical
                    ? "Během přípravy ukončení začala kritická operace (zálohování nebo obnova) a nelze ji automaticky přerušit. Neuložené změny zůstávají zachovány; ukončete RadimNexus po jejím dokončení."
                    : "Během přípravy ukončení začala nová úloha. Neuložené změny zůstávají zachovány; ukončete RadimNexus po jejím dokončení.";
                EnsureWindowVisibleForShutdown();
                ShowStickyNotice(lateErr, warning: true);
                plan.NotifyRefusal(lateErr);
                return false;
            }
            admissionSealed = true;

            // Verify no synchronous UI blocker appeared while sealing admission.
            if (plan.CheckBlockers().Count > 0 || _settings?.IsBusy == true)
            {
                string blockerErr = "Během přípravy ukončení se otevřelo blokující okno nebo operace. Neuložené změny zůstávají zachovány.";
                EnsureWindowVisibleForShutdown();
                ShowStickyNotice(blockerErr, warning: true);
                plan.NotifyRefusal(blockerErr);
                return false;
            }

            // Admission is now atomically closed with 0 running tasks and 0 blockers: safe to discard drafts if requested.
            if (discardPending)
                plan.DiscardDirtyEditors();

            handoffToPhaseB = true;
            return true;
        }
        finally
        {
            if (admissionSealed && !handoffToPhaseB)
                _tasks.AbortShutdownAdmission();
        }
    }

    private async void StartWaitForWorkThenClose(ShellShutdownPlan plan)
    {
        CancelWaitingToClose();
        _shutdownState = ShutdownState.WaitingForTasks;
        var cts = _waitCloseCts = new CancellationTokenSource();
        ShowStickyNotice("Čekám na dokončení běžících úloh před ukončením…", warning: false, durationMs: 0);
        try
        {
            while (!cts.IsCancellationRequested && !IsDisposed && !_shutdownRequested)
            {
                bool anyRunning = _tasks.Snapshot.Any(w => w.State == WorkState.Running);
                bool anyBlocker = plan.CheckBlockers().Count > 0 || _settings?.IsBusy == true;
                if (!anyRunning && !anyBlocker)
                {
                    _shutdownState = ShutdownState.Idle;
                    _waitCloseCts = null;
                    cts.Dispose();
                    ClearStickyNotice();
                    _exitRequested = true;
                    try { Close(); }
                    finally { _exitRequested = false; }
                    return;
                }
                await Task.Delay(100, cts.Token);
            }
        }
        catch (OperationCanceledException) { }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_resourcesDisposed)
        {
            if (!_host.CanDispose)
                throw new InvalidOperationException("Nejdříve dokončete řízené ukončení okna přes Close().");
            _resourcesDisposed = true;
            _waitCloseCts?.Cancel();
            _waitCloseCts?.Dispose();
            _waitCloseCts = null;
            TrayIcon.Visible = false;
            TrayIcon.Dispose();
            _trayMenu.Dispose();
            _host.ActivationRequested -= ActivateModule;
            _timer.Dispose(); _host.Dispose(); _tasks.Dispose();
        }
        base.Dispose(disposing);
        if (disposing) _applicationIcon.Dispose();
    }
}

/// <summary>MEM-02B: the Memoir module and its data folder for the pinned notes on Home.</summary>
internal sealed record HomeNotes(RadimHub.Modules.Memoir.MemoirModule Module, string Directory);
