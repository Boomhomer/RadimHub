using RadimHub.Contracts;
using RadimHub.Core;

namespace RadimHub.Shell;

public sealed class MainForm : Form
{
    private readonly ModuleHost _host;
    private readonly TaskService _tasks;
    private readonly ShellSettingsStore _settingsStore;
    private readonly Panel _workspace = new() { Dock = DockStyle.Fill };
    private readonly FlowLayoutPanel _home = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(36) };
    private readonly Label _active = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Label _status = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private readonly ToolTip _statusToolTip = new();
    private readonly Button _homeButton = new() { Text = "RH  /  Domů", Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 150 };
    private HubTheme _theme;
    private bool _closing;
    private bool _closeRetryRequested;
    private bool _shutdownRequested;
    private bool _canClose;
    private bool _resourcesDisposed;
    public string? ActiveModuleId => _host.ActiveId;
    public MainForm(ModuleHost host, TaskService tasks, ShellSettingsStore settingsStore)
    {
        _host = host; _tasks = tasks; _settingsStore = settingsStore;
        _host.ActivationRequested += OpenModule;
        SettingsLoad loaded = settingsStore.Load();
        _theme = loaded.Settings.Theme;
        Text = "RadimHub"; MinimumSize = new Size(840,600);
        Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.Manual;
        Rectangle requested = new(loaded.Settings.X, loaded.Settings.Y, loaded.Settings.Width, loaded.Settings.Height);
        if (!Screen.AllScreens.Any(screen => Rectangle.Intersect(screen.WorkingArea, requested) is { Width: >= 100, Height: >= 100 }))
            requested.Location = Screen.PrimaryScreen!.WorkingArea.Location + new Size(40,40);
        Bounds = requested;
        if (loaded.Settings.Maximized) WindowState = FormWindowState.Maximized;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = Padding.Empty };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, Padding = new Padding(20,14,20,14) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 168));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,125));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,112));
        var settings = new Button { Text = "Nastavení", Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat };
        var about = new Button { Text = "O aplikaci", Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat };
        _homeButton.Click += (_, _) => ShowHome();
        settings.Click += (_, _) => ShowSettings();
        about.Click += (_, _) => MessageBox.Show(this,
            "RadimHub Shell  " + ComponentVersion.Of(typeof(MainForm)) + "\n" +
            "Core  " + ComponentVersion.Of(typeof(ModuleHost)) + "\nContracts  " + ComponentVersion.Of(typeof(IModule)) +
            "\n\n" + string.Join("\n", _host.Available.Select(module => module.Name + "  " + module.Version)) +
            "\n\nSpolečné API: " + ModuleApi.Version, "O aplikaci", MessageBoxButtons.OK, MessageBoxIcon.Information);
        header.Controls.Add(_homeButton,0,0); header.Controls.Add(_active,1,0);
        header.Controls.Add(settings,2,0); header.Controls.Add(about,3,0);
        _status.Padding = new Padding(24,0,12,0);
        root.Controls.Add(header,0,0); root.Controls.Add(_workspace,0,1); root.Controls.Add(_status,0,2);
        Controls.Add(root);
        var welcome = new Panel { Width = 900, Height = 155, Margin = new Padding(0,12,0,24) };
        welcome.Controls.Add(new Label { Text = "Váš pracovní prostor.", Font = new Font("Segoe UI",29,FontStyle.Bold),
            AutoSize = true, Location = new Point(0,0) });
        welcome.Controls.Add(new Label { Text = "Vyberte si, čemu se chcete věnovat.\nRozpracovaná práce zůstane při přepínání zachována.",
            AutoSize = true, Location = new Point(3,76) });
        _home.Controls.Add(welcome); _home.SetFlowBreak(welcome,true);
        foreach (ModuleInfo module in host.Available)
        {
            var card = new Button { Name = "Card" + module.Id, Width = 350, Height = 220,
                Text = module.Icon + "    " + module.Name + "\n\n" + module.Description + "\n\nVerze  " + module.Version + "     → Otevřít",
                TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(24),
                Margin = new Padding(0,0,20,20), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                AccessibleName = "Otevřít " + module.Name };
            card.Click += (_, _) => OpenModule(module.Id);
            _home.Controls.Add(card);
        }
        _home.SizeChanged += (_, _) =>
        {
            int width = Math.Max(1, _home.ClientSize.Width - _home.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
            welcome.Width = width;
            foreach (Button card in _home.Controls.OfType<Button>())
                card.Width = Math.Min(380, Math.Max(240, width - card.Margin.Horizontal));
        };
        _workspace.Controls.Add(_home);
        ApplyTheme();
        ShowHome(); // Never restore an active module from persistent settings.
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
        foreach (Control control in _workspace.Controls) control.Visible = false;
        _home.Visible = true; _home.BringToFront(); _host.Home(); _active.Text = "Výběr modulů";
        MinimumSize = new Size(840, 600);
    }
    public void OpenModule(string id)
    {
        if (_closing || _shutdownRequested) return;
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
            _active.Text = info.Name + "   /   " + info.Version;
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
        ThemeColors colors = ThemeColors.For(_theme);
        void Paint(Control control)
        {
            control.BackColor = control is Button ? colors.Surface : colors.Background;
            control.ForeColor = colors.Text;
            if (control is Button button)
            {
                button.FlatAppearance.BorderColor = colors.Accent;
                button.FlatAppearance.MouseOverBackColor = _theme == HubTheme.Dark ? Color.FromArgb(46,91,109) : Color.FromArgb(211,242,238);
                button.FlatAppearance.MouseDownBackColor = colors.Accent;
            }
            // Only the home screen belongs to Shell inside the shared workspace.
            foreach (Control child in control.Controls)
                if (control != _workspace || child == _home) Paint(child);
        }
        Paint(this); _host.ApplyTheme(_theme);
    }
    private void ShowSettings()
    {
        if (_shutdownRequested) return;
        using var dialog = new Form { Text = "Nastavení RadimHubu", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(380,180), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false };
        var choice = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(28,55), Width = 320 };
        ThemeColors colors = ThemeColors.For(_theme);
        dialog.BackColor = colors.Background; dialog.ForeColor = colors.Text;
        choice.BackColor = colors.Surface; choice.ForeColor = colors.Text;
        choice.Items.AddRange(["Tmavý motiv", "Světlý motiv"]); choice.SelectedIndex = (int)_theme;
        var save = new Button { Text = "Použít", Location = new Point(235,115), Size = new Size(112,36), DialogResult = DialogResult.OK };
        dialog.Controls.Add(new Label { Text = "Barevný motiv", AutoSize = true, Location = new Point(28,22) });
        dialog.Controls.Add(choice); dialog.Controls.Add(save); dialog.AcceptButton = save;
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            SetTheme((HubTheme)choice.SelectedIndex);
            if (!_settingsStore.Save(CaptureSettings(), out string? error))
                MessageBox.Show(this, error, "Nastavení nebylo uloženo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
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
        _status.Text = $"Připraveno   •   Běžící úlohy: {running.Length}" +
            (running.Length > 0 ? "   •   " + running[0].Name + (running[0].Progress is double progress ? $"  {progress:P0}" : "") :
            last is null ? "   •   Vítejte v RadimHubu" : "   •   " + last.Name + ": " + (last.Error ?? last.State.ToString()));
    }
    private void ShowShutdownStatus()
    {
        _status.Text = _host.ShutdownError is string error
            ? error + " Prostředky zůstávají zachovány; aplikaci nelze bezpečně uzavřít."
            : "Ukončení čeká na úlohy nebo modul. Prostředky zůstávají zachovány. Zkuste okno zavřít znovu.";
        _statusToolTip.SetToolTip(_status, _status.Text);
    }
    private async void ClosingAsync(object? sender, FormClosingEventArgs e)
    {
        if (_canClose) return;
        e.Cancel = true;
        if (_closing) { _closeRetryRequested = true; return; }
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
                ShowShutdownStatus();
                Enabled = true; _workspace.Enabled = false; _homeButton.Enabled = false; _closing = false;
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
                if (!_settingsStore.Save(CaptureSettings(), out string? error))
                    MessageBox.Show(this, error, "Nastavení nebylo uloženo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _host.Dispose(); _tasks.Dispose();
                _canClose = true;
                BeginInvoke((Action)Close); // Let the current canceled FormClosing finish first.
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
            _timer.Dispose(); _statusToolTip.Dispose(); _host.Dispose(); _tasks.Dispose();
        }
        base.Dispose(disposing);
    }
}
