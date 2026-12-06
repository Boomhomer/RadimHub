using RadimHub.Controls;
using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

public sealed class HubStatusBar : UserControl
{
    public Label StateLabel { get; } = new() { Text = "Připraveno", AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _task = new() { AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _count = new() { AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight };
    private readonly HubIconButton _detailsButton = new(HubIcon.Details, "Úplné podrobnosti stavu a úloh") { Name = "StatusDetails", Chrome = true };
    private readonly ToolTip _tips = new() { AutoPopDelay = 30000 };
    private ShellPalette _palette = ShellPalette.For(HubTheme.Dark);
    private string _details = "";
    private bool _warning;
    public HubStatusBar()
    {
        Dock = DockStyle.Fill; DoubleBuffered = true; TabStop = false;
        Controls.AddRange([StateLabel, _task, _count, _detailsButton]);
        _detailsButton.Click += (_, _) => ShowDetails();
        _tips.SetToolTip(_detailsButton, "Zobrazit úplné znění stavu a chyb");
    }
    public void SetStatus(string state, int running, string task, string details, bool warning = false)
    {
        StateLabel.Text = state; _count.Text = "Běžící úlohy: " + running;
        _task.Text = task; _details = details; _warning = warning;
        StateLabel.AccessibleName = state; _task.AccessibleName = task;
        _detailsButton.Enabled = !string.IsNullOrEmpty(details);
        _detailsButton.AccessibleDescription = details;
        _tips.SetToolTip(StateLabel, state); _tips.SetToolTip(_task, details);
        StateLabel.ForeColor = warning ? _palette.Error : _palette.Text;
        PerformLayout(); Invalidate();
    }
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
        bool expanded = string.IsNullOrEmpty(_task.Text);
        StateLabel.SetBounds(Px(38), 1, Math.Max(0, expanded ? _count.Left - Px(58) : Px(118)), Height - 1);
        _task.SetBounds(StateLabel.Right + Px(20), 1, Math.Max(0, _count.Left - StateLabel.Right - Px(40)), Height - 1);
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
    /// <summary>Opens the full task and status overview; shared by the status bar and the header (RN-02).</summary>
    internal void ShowDetails()
    {
        using var dialog = new Form { Text = "Stav a úlohy RadimNexusu", StartPosition = FormStartPosition.CenterParent,
            Size = new Size(680, 420), MinimumSize = new Size(400, 260), BackColor = _palette.Canvas,
            Font = Font, AutoScaleMode = AutoScaleMode.Dpi, MinimizeBox = false };
        var text = new FluentTextBox { Name = "StatusDetailsText", Dock = DockStyle.Fill, Multiline = true,
            ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = true, BorderStyle = BorderStyle.None,
            BackColor = _palette.Canvas, ForeColor = _palette.Text, Text = _details, AccessibleName = "Úplné znění stavu a chyb" };
        dialog.Padding = new Padding(24); dialog.Controls.Add(text);
        dialog.ShowDialog(FindForm());
    }
    protected override void Dispose(bool disposing) { if (disposing) _tips.Dispose(); base.Dispose(disposing); }
}
