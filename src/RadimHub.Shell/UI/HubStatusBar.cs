using RadimHub.Controls;
using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

/// <summary>
/// SET-R08: a status text on exactly one line of the fixed bar: the first line of the message, cut with an ellipsis when
/// there is no room. The full text stays in the tooltip and the details dialog.
/// </summary>
internal sealed class StatusText : Label
{
    public StatusText() { AutoEllipsis = true; UseMnemonic = false; }

    /// <summary>The first non-empty line of a message, trimmed (a multi-line result reads as its headline).</summary>
    internal static string Line(string text)
    {
        foreach (string line in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            return line;
        return "";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
            (TextAlign == ContentAlignment.MiddleRight ? TextFormatFlags.Right : TextFormatFlags.Left);
        TextRenderer.DrawText(e.Graphics, Line(Text), Font, ClientRectangle, Enabled ? ForeColor : SystemColors.GrayText, flags);
    }
}

public sealed class HubStatusBar : UserControl
{
    public Label StateLabel { get; } = new StatusText { Text = "Připraveno", TextAlign = ContentAlignment.MiddleLeft };
    private readonly StatusText _task = new() { Name = "StatusTask", TextAlign = ContentAlignment.MiddleLeft };
    private readonly StatusText _count = new() { TextAlign = ContentAlignment.MiddleRight };
    // RN-06: name and version of the active module; empty on Home and in Settings.
    private readonly StatusText _module = new() { Name = "StatusModule", TextAlign = ContentAlignment.MiddleRight };
    private readonly HubIconButton _detailsButton = new(HubIcon.Details, "Úplné podrobnosti stavu a úloh") { Name = "StatusDetails", Chrome = true };
    private readonly ToolTip _tips = new() { AutoPopDelay = 30000 };
    private ShellPalette _palette = ShellPalette.For(HubTheme.Dark);
    private string _details = "";
    private bool _warning;
    private bool _statusInitialized;
    private string _lastState = "";
    private int _lastRunning = -1;
    private string _lastTask = "";
    /// <summary>Optional delegate injected by MainForm to open the live central task overview (PLAT-F03).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action? ShowTasksHandler { get; set; }
    public HubStatusBar()
    {
        Dock = DockStyle.Fill; DoubleBuffered = true; TabStop = false;
        Controls.AddRange([StateLabel, _task, _module, _count, _detailsButton]);
        _detailsButton.Click += (_, _) => ShowDetails();
        _tips.SetToolTip(_detailsButton, "Zobrazit úplné znění stavu a chyb");
    }
    public void SetStatus(string state, int running, string task, string details, bool warning = false)
    {
        if (_statusInitialized && state == _lastState && running == _lastRunning && task == _lastTask &&
            details == _details && warning == _warning)
            return;
        bool layoutAffected = !_statusInitialized || string.IsNullOrEmpty(task) != string.IsNullOrEmpty(_lastTask);
        bool warningChanged = !_statusInitialized || warning != _warning;
        bool stateChanged = !_statusInitialized || state != _lastState;
        bool taskChanged = !_statusInitialized || task != _lastTask;
        bool detailsChanged = !_statusInitialized || details != _details;
        bool runningChanged = !_statusInitialized || running != _lastRunning;

        _statusInitialized = true;
        _lastState = state;
        _lastRunning = running;
        _lastTask = task;
        _details = details;
        _warning = warning;

        if (stateChanged)
        {
            StateLabel.Text = state;
            StateLabel.AccessibleName = state;
            _tips.SetToolTip(StateLabel, state);
        }
        if (runningChanged) _count.Text = "Běžící úlohy: " + running;
        if (taskChanged)
        {
            _task.Text = task;
            _task.AccessibleName = task;
        }
        if (taskChanged || detailsChanged)
        {
            _tips.SetToolTip(_task, task.Length > 0 ? task : details);
        }
        if (detailsChanged)
        {
            _detailsButton.Enabled = !string.IsNullOrEmpty(details);
            _detailsButton.AccessibleDescription = details;
        }
        if (warningChanged)
            StateLabel.ForeColor = warning ? _palette.Error : _palette.Text;

        if (layoutAffected) PerformLayout();
        if (layoutAffected || warningChanged) Invalidate();
    }
    /// <summary>Shows the active module's name and version, or nothing when no module is active.</summary>
    public void SetModule(ModuleInfo? module)
    {
        string text = module is null ? "" : $"{module.Name} · v{module.Version}";
        if (_module.Text == text) return;
        _module.Text = text;
        _module.AccessibleName = module is null ? "" : $"Aktivní modul {module.Name}, verze {module.Version}";
        _tips.SetToolTip(_module, module is null ? "" : $"{module.Name} – verze {module.Version}");
        PerformLayout(); Invalidate();
    }
    internal string ModuleText => _module.Text;
    public void ApplyPalette(ShellPalette palette)
    {
        _palette = palette; BackColor = palette.Chrome;
        foreach (Label label in Controls.OfType<Label>()) { label.BackColor = BackColor; label.ForeColor = palette.Muted; }
        StateLabel.ForeColor = _warning ? palette.Error : palette.Text;
        _detailsButton.BackColor = BackColor; _detailsButton.Palette = palette; Invalidate();
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        float s = DeviceDpi / 96f;
        int Px(int n) => (int)Math.Round(n * s);
        _detailsButton.SetBounds(Width - Px(46), (Height - Px(28)) / 2, Px(28), Px(28));
        _count.SetBounds(Width - Px(192), 1, Px(130), Height - 1);
        // The module takes its text width (at most 260 px) left of the task count; the task text gives way first.
        int module = _module.Text.Length == 0 ? 0 : Math.Min(Px(260), TextRenderer.MeasureText(_module.Text, _module.Font).Width + Px(8));
        module = Math.Min(module, Math.Max(0, _count.Left - Px(38) - Px(140)));
        _module.Visible = module > 0;
        _module.SetBounds(_count.Left - Px(16) - module, 1, module, Height - 1);
        int right = module > 0 ? _module.Left - Px(4) : _count.Left;
        bool expanded = string.IsNullOrEmpty(_task.Text);
        StateLabel.SetBounds(Px(38), 1, Math.Max(0, expanded ? right - Px(58) : Px(118)), Height - 1);
        _task.SetBounds(StateLabel.Right + Px(20), 1, Math.Max(0, right - StateLabel.Right - Px(40)), Height - 1);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        float s = DeviceDpi / 96f;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var border = new Pen(_palette.Border); e.Graphics.DrawLine(border, 0, 0, Width, 0);
        using var dot = new SolidBrush(_warning ? _palette.Error : _palette.Accent);
        e.Graphics.FillEllipse(dot, 24 * s, (Height - 6 * s) / 2, 6 * s, 6 * s);
    }
    /// <summary>Opens the full task and status overview; shared by the status bar, header, InfoCenter and Tray (RN-02, PLAT-F03).</summary>
    internal void ShowDetails()
    {
        if (ShowTasksHandler is { } open)
        {
            open();
            return;
        }
        using var dialog = new Form { Text = "Stav a úlohy RadimNexusu", StartPosition = FormStartPosition.CenterParent,
            Size = new Size(680, 420), MinimumSize = new Size(400, 260), BackColor = _palette.Canvas,
            Font = Font, AutoScaleMode = AutoScaleMode.Dpi, MinimizeBox = false };
        var text = new FluentTextBox { Name = "StatusDetailsText", Dock = DockStyle.Fill, Multiline = true,
            ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = true, BorderStyle = BorderStyle.None,
            BackColor = _palette.Canvas, ForeColor = _palette.Text, Text = string.IsNullOrEmpty(_details) ? "Žádné úlohy." : _details, AccessibleName = "Úplné znění stavu a chyb" };
        dialog.Padding = new Padding(24); dialog.Controls.Add(text);
        dialog.ShowDialog(FindForm());
    }
    protected override void Dispose(bool disposing) { if (disposing) _tips.Dispose(); base.Dispose(disposing); }
}
