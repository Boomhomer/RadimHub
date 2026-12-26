using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Controls;

namespace RadimHub.Mastermind;

/// <summary>
/// Řádek otevřených map. FluentTabControl zde nejde použít: vlastní stránky by vyžadovaly editor v každé z nich,
/// neumí zavírací tlačítko a Shell mu přenechává Ctrl+Tab.
/// </summary>
internal sealed class DocumentTabStrip : Panel
{
    private readonly ToolTip tips = new() { ShowAlways = true };
    private readonly ToolActionButton add = new(UiIcon.Plus, "", "Nová mapa") { Height = 28 };
    private readonly List<DocumentTab> tabs = [];

    public event Action<int>? Activated;
    public event Action<int>? CloseRequested;
    public event Action? NewRequested;

    public DocumentTabStrip()
    {
        Dock = DockStyle.Top;
        Height = 36;
        DoubleBuffered = true;
        AccessibleName = "Otevřené mapy";
        AccessibleRole = AccessibleRole.PageTabList;
        tips.SetToolTip(add, "Nová mapa (Ctrl+N)");
        add.Click += (_, _) => NewRequested?.Invoke();
        Controls.Add(add);
        Resize += (_, _) => Arrange();
    }

    public void SetTabs(IReadOnlyList<(string Label, string Path, bool Dirty)> items, int active)
    {
        bool changed = false;
        while (tabs.Count > items.Count)
        {
            var last = tabs[^1];
            tabs.RemoveAt(tabs.Count - 1);
            Controls.Remove(last);
            last.Dispose();
            changed = true;
        }
        while (tabs.Count < items.Count)
        {
            int index = tabs.Count;
            var tab = new DocumentTab { BackColor = BackColor, ForeColor = ForeColor, Accent = add.Accent, TabIndex = index };
            tab.Click += (_, _) => Activated?.Invoke(index);
            tab.CloseClicked += () => CloseRequested?.Invoke(index);
            tabs.Add(tab);
            Controls.Add(tab);
            changed = true;
        }
        add.TabIndex = tabs.Count;
        for (int i = 0; i < items.Count; i++)
        {
            var (label, path, dirty) = items[i];
            changed |= tabs[i].Active != (i == active);
            if (tabs[i].Set(label, dirty, i == active))
                tips.SetToolTip(tabs[i], (path.Length > 0 ? path : "Neuložená mapa") + (dirty ? "\nNeuložené změny" : "")
                    + "\nCtrl+PageUp a Ctrl+PageDown přepínají, Ctrl+F4 zavírá");
        }
        if (changed) Arrange();
    }

    public void ApplyTheme(ControlTokens tokens, Color accent)
    {
        BackColor = tokens.Panel;
        ForeColor = tokens.Text;
        foreach (var button in tabs.Cast<FluentButton>().Append(add))
        {
            button.BackColor = tokens.Panel;
            button.ForeColor = tokens.Text;
            button.Accent = accent;
        }
        Invalidate(true);
    }

    private void Arrange()
    {
        int pad = LogicalToDeviceUnits(6), gap = LogicalToDeviceUnits(3), top = LogicalToDeviceUnits(4);
        int height = Math.Max(1, Height - top - LogicalToDeviceUnits(3));
        int room = Width - 2 * pad - add.Width - gap;
        int width = tabs.Count == 0 ? 0 : Math.Clamp(room / tabs.Count - gap, LogicalToDeviceUnits(48), LogicalToDeviceUnits(210));
        // V úzkém okně dostane aktivní mapa víc místa, aby byl vedle křížku čitelný i její název.
        int activeWidth = Math.Max(width, LogicalToDeviceUnits(120));
        if (activeWidth > width && tabs.Count > 1)
            width = Math.Max(LogicalToDeviceUnits(40), (room - activeWidth - gap) / (tabs.Count - 1) - gap);
        int x = pad;
        foreach (var tab in tabs)
        {
            int own = tab.Active ? activeWidth : width;
            tab.Bounds = new(x, top, own, height);
            x += own + gap;
        }
        add.Location = new(x, top + (height - add.Height) / 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(ControlTokens.For(BackColor.GetBrightness() < .5f).Border);
        e.Graphics.DrawLine(pen, 0, Height - 1, Width, Height - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tips.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class DocumentTab : FluentButton
{
    private string label = "";
    private bool dirty, active, closing;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Active => active;
    public event Action? CloseClicked;

    public DocumentTab() => AccessibleRole = AccessibleRole.PageTab;

    public bool Set(string newLabel, bool newDirty, bool newActive)
    {
        if (label == newLabel && dirty == newDirty && active == newActive && Text.Length > 0) return false;
        (label, dirty, active) = (newLabel, newDirty, newActive);
        Text = label;
        AccessibleName = $"Mapa {label}" + (active ? ", aktivní" : "") + (dirty ? ", neuložené změny" : "");
        Invalidate();
        return true;
    }

    private Rectangle CloseBox
    {
        get
        {
            int side = LogicalToDeviceUnits(18);
            return new(Width - side - LogicalToDeviceUnits(5), (Height - side) / 2, side, side);
        }
    }

    private bool ShowsClose => Width >= LogicalToDeviceUnits(84) || active;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        closing = e.Button == MouseButtons.Left && ShowsClose && CloseBox.Contains(e.Location);
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        closing = false;
        if (e.Button == MouseButtons.Middle && ClientRectangle.Contains(e.Location)) CloseClicked?.Invoke();
    }

    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Invalidate(CloseBox); }

    protected override void OnClick(EventArgs e)
    {
        if (closing)
        {
            closing = false;
            CloseClicked?.Invoke();
        }
        else base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color back = Parent?.BackColor ?? BackColor;
        bool dark = back.GetBrightness() < .5f, contrast = SystemInformation.HighContrast;
        var tokens = ControlTokens.For(dark);
        g.Clear(contrast ? SystemColors.Control : back);
        Color ink = contrast ? SystemColors.ControlText : active ? tokens.Text : tokens.Muted;
        var box = Rectangle.Inflate(ClientRectangle, -1, -1);
        int curve = Math.Min(LogicalToDeviceUnits(9), Math.Max(2, box.Height));
        if (active || Hovered || Focused && ShowFocusCues || contrast)
        {
            using var fill = new SolidBrush(contrast ? SystemColors.Control
                : UiChrome.Blend(tokens.Raised, Accent, active ? 18 : 8));
            g.FillRoundedRectangle(fill, box, new Size(curve, curve));
            using var edge = new Pen(contrast ? SystemColors.ControlText : active || Focused ? Accent : tokens.Border,
                Focused && ShowFocusCues ? 2 : 1);
            g.DrawRoundedRectangle(edge, box, new Size(curve, curve));
        }
        int x = LogicalToDeviceUnits(10);
        if (dirty)
        {
            int dot = LogicalToDeviceUnits(7);
            using var fill = new SolidBrush(contrast ? SystemColors.Highlight : Accent);
            g.FillEllipse(fill, x, (Height - dot) / 2, dot, dot);
            x += dot + LogicalToDeviceUnits(6);
        }
        int right = ShowsClose ? CloseBox.Left - LogicalToDeviceUnits(2) : Width - LogicalToDeviceUnits(6);
        TextRenderer.DrawText(g, label, Font, new Rectangle(x, 0, Math.Max(1, right - x), Height), ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (!ShowsClose) return;
        var close = CloseBox;
        if (Hovered && close.Contains(PointToClient(MousePosition)))
        {
            using var fill = new SolidBrush(UiChrome.Blend(tokens.Raised, Accent, 32));
            g.FillRoundedRectangle(fill, close, new Size(curve / 2, curve / 2));
        }
        UiChrome.DrawIcon(g, UiIcon.Close, RectangleF.Inflate(close, -LogicalToDeviceUnits(4), -LogicalToDeviceUnits(4)), ink,
            LogicalToDeviceUnits(13) / 10f);
    }
}
