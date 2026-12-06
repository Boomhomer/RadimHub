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
    private readonly HubHeader _header = new();
    private readonly HubStatusBar _statusBar = new();
    private readonly HubButton _homeButton;
    private readonly Label _status;
    private readonly TableLayoutPanel _root = new() { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = Padding.Empty, Margin = Padding.Empty };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 150 };
    private Icon _applicationIcon = BrandingAssets.CreateIcon(32);
    private HubTheme _theme;
    private readonly SettingsAdapters? _settingsAdapters;
    private readonly IReadOnlyList<SettingsFamily> _profileFamilies;
    private SettingsWorkspace? _settings;
    private Control? _previousFocus;
    private bool _closing;
    private bool _closeRetryRequested;
    private bool _shutdownRequested;
    private bool _canClose;
    private bool _resourcesDisposed;
    private TaskCompletionSource<bool>? _closeWithoutSaving;
    public string? ActiveModuleId => _host.ActiveId;
    public MainForm(ModuleHost host, TaskService tasks, ShellSettingsStore settingsStore)
        : this(host, tasks, settingsStore, null) { }

    internal MainForm(ModuleHost host, TaskService tasks, ShellSettingsStore settingsStore, SettingsAdapters? settingsAdapters,
        IReadOnlyList<SettingsFamily>? profileFamilies = null)
    {
        _profileFamilies = profileFamilies ?? [];
        _host = host; _tasks = tasks; _settingsStore = settingsStore;
        _settingsAdapters = settingsAdapters;
        _home = new HubHome(host.Available, OpenModule, PlannedModules.Except(host.Available));
        _header.SetModules(host.Available);
        _header.ModuleRequested += OpenModule;
        _homeButton = _header.HomeButton; _status = _statusBar.StateLabel;
        _host.ActivationRequested += OpenModule;
        SettingsLoad loaded = settingsStore.Load();
        _theme = loaded.Settings.Theme;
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
        _homeButton.Click += (_, _) => { if (_settings?.Visible == true) LeaveSettings(); else ShowHome(); };
        _header.SettingsButton.Click += (_, _) => ShowSettings();
        _header.TasksButton.Click += (_, _) => _statusBar.ShowDetails();
        _header.AboutButton.Click += (_, _) =>
        {
            using var dialog = new AboutDialog(_host.Available, _theme);
            dialog.ShowDialog(this);
        };
        _header.Margin = _workspace.Margin = _statusBar.Margin = Padding.Empty;
        _root.Controls.Add(_header,0,0); _root.Controls.Add(_workspace,0,1); _root.Controls.Add(_statusBar,0,2);
        Controls.Add(_root);
        _workspace.Controls.Add(_home);
        ApplyTheme();
        UpdateChromeScale();
        ShowHome(); // Never restore an active module from persistent settings.
        RefreshStatus();
        _timer.Tick += (_, _) => RefreshStatus();
        _timer.Start();
        Shown += (_, _) =>
        {
            if (loaded.Warning is not null)
                MessageBox.Show(this, loaded.Warning, "Nastavení Shellu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        };
        FormClosing += ClosingAsync;
    }
    public void ShowHome()
    {
        if (_closing || _shutdownRequested) return;
        if (_settings?.Visible == true && !LeaveSettings()) return;
        foreach (Control control in _workspace.Controls) control.Visible = false;
        _home.Visible = true; _home.BringToFront(); _host.Home(); _header.ShowModule(null);
        MinimumSize = new Size(840, 600);
    }
    public void OpenModule(string id)
    {
        if (_closing || _shutdownRequested) return;
        if (_settings?.Visible == true && !LeaveSettings()) return;
        try
        {
            UserControl screen = _host.Open(id);
            if (!_workspace.Controls.Contains(screen)) { screen.Dock = DockStyle.Fill; _workspace.Controls.Add(screen); }
            foreach (Control control in _workspace.Controls) control.Visible = control == screen;
            screen.BringToFront();
            PerformLayout();
            MinimumSize = new Size(Math.Max(840, screen.MinimumSize.Width + Width - _workspace.ClientSize.Width),
                Math.Max(600, screen.MinimumSize.Height + Height - _workspace.ClientSize.Height));
            ModuleInfo info = _host.Available.Single(module => module.Id == id);
            _header.ShowModule(info);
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
        _header.ApplyPalette(palette); _home.ApplyPalette(palette); _statusBar.ApplyPalette(palette);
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
        previous.Dispose();
    }
    private void ShowSettings()
    {
        if (_closing || _shutdownRequested) return;
        if (_settings?.Visible == true) { LeaveSettings(); return; }
        _previousFocus = FocusedControl(this);
        if (_settings is null)
        {
            _settings = new SettingsWorkspace(_host.Available, _tasks, _settingsAdapters, _profileFamilies, ChangeSettingsTheme, RefreshStatus)
                { Dock = DockStyle.Fill };
            _workspace.Controls.Add(_settings);
        }
        _settings.ApplyTheme(_theme);
        _settings.Visible = true;
        _settings.BringToFront();
        foreach (Control control in _workspace.Controls)
            if (control != _settings) control.Visible = false;
        _header.ShowSettings();
        _settings.FocusNavigation();
    }

    private void ChangeSettingsTheme(HubTheme theme)
    {
        SetTheme(theme);
        if (!_settingsStore.Save(CaptureSettings(), out string? error) && error is not null)
            MessageBox.Show(this, error, "Nastavení nebylo uloženo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private bool LeaveSettings()
    {
        if (_settings?.Visible != true) return true;
        if (!_settings.CanLeave()) return false;
        _settings.Hide();
        if (_host.ActiveId is { } id) OpenModule(id);
        else ShowHome();
        if (_previousFocus is { CanFocus: true }) _previousFocus.Focus();
        else _header.SettingsButton.Focus();
        return true;
    }

    private static Control? FocusedControl(Control parent) =>
        parent.Focused ? parent : parent.Controls.Cast<Control>().Where(control => control.ContainsFocus)
            .Select(FocusedControl).FirstOrDefault();

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.Escape || _settings?.Visible != true) return base.ProcessCmdKey(ref msg, keyData);
        LeaveSettings();
        return true;
    }

    private ShellSettings CaptureSettings()
    {
        Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        return new() { Theme = _theme, X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height,
            Maximized = WindowState == FormWindowState.Maximized };
    }
    private void RefreshStatus()
    {
        if (_shutdownRequested)
        {
            if (!_closing) ShowShutdownStatus();
            return;
        }
        IReadOnlyList<WorkInfo> jobs = _tasks.Snapshot;
        WorkInfo[] running = jobs.Where(job => job.State == WorkState.Running).ToArray();
        WorkInfo? last = jobs.LastOrDefault();
        string details = string.Join(Environment.NewLine + Environment.NewLine, jobs.Select(WorkSummary));
        _statusBar.SetStatus(running.Length > 0 ? "Pracuji" : jobs.Any(job => job.State == WorkState.Failed) ? "Chyba úlohy" : "Připraveno", running.Length,
            last is null ? "Vše je připraveno k práci" : WorkSummary(last),
            details, jobs.Any(job => job.State == WorkState.Failed));
        _header.SetTasks(running.Length, jobs.Any(job => job.State == WorkState.Failed), details.Length > 0);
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
        if (_canClose) return Task.FromResult(true);
        if (_closing || IsDisposed) return Task.FromResult(false);
        var completion = _closeWithoutSaving = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Close();
        return completion.Task;
    }

    private async void ClosingAsync(object? sender, FormClosingEventArgs e)
    {
        if (_canClose) return;
        e.Cancel = true;
        if (_closing) { _closeRetryRequested = true; return; }
        if (_closeWithoutSaving is null && !_shutdownRequested && _settings?.Visible == true && !_settings.ConfirmDraft()) return;
        _closing = true; Enabled = false; _timer.Stop(); _status.Text = "Ukončuji úlohy a moduly…";
        _shutdownRequested = true;
        bool stopped = false;
        try
        {
            stopped = await _tasks.StopAsync(TimeSpan.FromSeconds(2)) &&
                await _host.ShutdownAsync(TimeSpan.FromSeconds(2));
        }
        catch (Exception exception) { System.Diagnostics.Debug.WriteLine(exception); }
        finally
        {
            if (!stopped)
            {
                _closeWithoutSaving?.TrySetResult(false);
                _closeWithoutSaving = null;
                ShowShutdownStatus();
                Enabled = true; _workspace.Enabled = false; _homeButton.Enabled = false; _closing = false;
                foreach (HubButton tab in _header.ModuleButtons) tab.Enabled = false;
                // Close can be vetoed while the tray initiated it from a hidden window.
                Show();
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Activate();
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
                _host.Dispose(); _tasks.Dispose();
                _canClose = true;
                BeginInvoke((Action)Close); // Let the current canceled FormClosing finish first.
                _closeWithoutSaving?.TrySetResult(true);
            }
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_resourcesDisposed)
        {
            if (!_host.CanDispose)
                throw new InvalidOperationException("Nejdříve dokončete řízené ukončení okna přes Close().");
            _resourcesDisposed = true;
            _host.ActivationRequested -= OpenModule;
            _timer.Dispose(); _host.Dispose(); _tasks.Dispose();
        }
        base.Dispose(disposing);
        if (disposing) _applicationIcon.Dispose();
    }
}
