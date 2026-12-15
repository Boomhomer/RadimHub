using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace RadimHub.Shell.UI;

/// <summary>
/// The home layout choice of Settings → Vzhled (RH-066 RN-03.1): four options, each with a drawn preview, name, Czech
/// description and a selection indicator. The options form one radio group: only the selected option is a Tab stop, the
/// arrow keys, Home and End move the selection, Space selects. User selections notify the page immediately. Loading a saved value is silent.
/// </summary>
internal sealed class HomeLayoutPicker : Control
{
    private const float Gap = 12, MinTile = 210, MaxTile = 300;
    private readonly List<HomeLayoutOption> _options = [];
    private ShellPalette _palette = ShellPalette.For(Contracts.HubTheme.Dark);
    public IReadOnlyList<HomeLayoutOption> Options => _options;
    public event EventHandler? SelectionChanged;
    private float DpiScale => DeviceDpi / 96f;

    public HomeLayoutPicker()
    {
        Name = "SettingsHomeLayout";
        AccessibleName = "Domovská obrazovka";
        AccessibleRole = AccessibleRole.Grouping;
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        foreach (HomeLayoutCatalog.Entry entry in HomeLayoutCatalog.All)
        {
            var option = new HomeLayoutOption(entry);
            option.Chosen += (_, _) => Select(option, focus: true);
            option.Stepped += (_, step) => Step(option, step);
            _options.Add(option);
            Controls.Add(option);
        }
        Selected = HomeLayoutKind.ClassicGrid;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public HomeLayoutKind Selected
    {
        get;
        set
        {
            field = value;
            foreach (HomeLayoutOption option in _options) option.Checked = option.Entry.Kind == value;
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ShellPalette Palette
    {
        get => _palette;
        set { _palette = value; foreach (HomeLayoutOption option in _options) option.Palette = value; }
    }

    private void Select(HomeLayoutOption option, bool focus)
    {
        bool changed = Selected != option.Entry.Kind;
        Selected = option.Entry.Kind;
        if (focus) option.Focus();
        if (changed) SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Step(HomeLayoutOption option, int step)
    {
        int index = _options.IndexOf(option);
        int next = step switch
        {
            int.MinValue => 0,
            int.MaxValue => _options.Count - 1,
            _ => (index + step + _options.Count) % _options.Count
        };
        Select(_options[next], focus: true);
    }

    /// <summary>Tile columns for a width: four side by side when they fit, otherwise two or one (physical px).</summary>
    internal int ColumnsFor(int width)
    {
        float gap = Gap * DpiScale;
        int columns = 4;
        while (columns > 1 && (width - (columns - 1) * gap) / columns < MinTile * DpiScale) columns = columns == 4 ? 2 : 1;
        return columns;
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        int gap = (int)Math.Round(Gap * DpiScale), columns = ColumnsFor(ClientSize.Width);
        int width = Math.Min((int)(MaxTile * DpiScale), (ClientSize.Width - (columns - 1) * gap) / columns);
        int height = _options.Max(option => option.HeightForWidth(width)), y = 0;
        for (int i = 0; i < _options.Count; i++)
        {
            int column = i % columns, row = i / columns;
            y = row * (height + gap);
            _options[i].SetBounds(column * (width + gap), y, width, height);
        }
        int total = y + height + (int)Math.Round(4 * DpiScale);
        if (Height != total) Height = total;
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); PerformLayout(); }
}

/// <summary>One option of <see cref="HomeLayoutPicker"/>: a radio button drawn as a tile with a schematic preview.</summary>
internal sealed class HomeLayoutOption : Control
{
    private const float Pad = 10, PreviewRatio = .58f, NameSize = 14, BodySize = 12.5f;
    private ShellPalette _palette = ShellPalette.For(Contracts.HubTheme.Dark);
    private bool _hover;
    internal HomeLayoutCatalog.Entry Entry { get; }
    internal event EventHandler? Chosen;
    internal event EventHandler<int>? Stepped;
    private float DpiScale => DeviceDpi / 96f;

    internal HomeLayoutOption(HomeLayoutCatalog.Entry entry)
    {
        Entry = entry;
        Name = "SettingsHomeLayout" + entry.Kind;
        Text = entry.Name;
        AccessibleName = entry.Name;
        AccessibleDescription = entry.Description;
        AccessibleRole = AccessibleRole.RadioButton;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = false; // only the checked option is a Tab stop
        Cursor = Cursors.Hand;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            // Roving Tab stop: Tab reaches the group once, on the selected option.
            TabStop = value;
            Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ShellPalette Palette { get => _palette; set { _palette = value; Invalidate(); } }

    internal int HeightForWidth(int width)
    {
        float w = width / DpiScale, text = w - Pad * 2 - 24;
        using var name = HubDrawing.Font(NameSize, FontStyle.Bold); using var body = HubDrawing.Font(BodySize);
        float description = ModuleCard.Measure(Entry.Description, body, Math.Max(40, text), 2);
        float preview = (w - Pad * 2) * PreviewRatio;
        return (int)Math.Ceiling((Pad + preview + 10 + name.GetHeight(ModuleCard.MeasureGraphics) + 2 + description + Pad) * DpiScale);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new OptionAccessible(this);

    private sealed class OptionAccessible(HomeLayoutOption owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleStates State => base.State | (owner.Checked ? AccessibleStates.Checked : AccessibleStates.None);
        public override string DefaultAction => "Vybrat";
        public override void DoDefaultAction() => owner.Chosen?.Invoke(owner, EventArgs.Empty);
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int? step = e.KeyCode switch
        {
            Keys.Left or Keys.Up => -1,
            Keys.Right or Keys.Down => 1,
            Keys.Home => int.MinValue,
            Keys.End => int.MaxValue,
            _ => null
        };
        if (step is int value) { Stepped?.Invoke(this, value); e.Handled = true; }
        else if (e.KeyCode == Keys.Space) { Chosen?.Invoke(this, EventArgs.Empty); e.Handled = true; }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) Chosen?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(DpiScale, DpiScale);
        float w = Width / DpiScale, h = Height / DpiScale;
        Color text = contrast ? SystemColors.WindowText : Palette.Text;
        Color muted = contrast ? SystemColors.WindowText : Palette.Muted;
        Color accent = contrast ? SystemColors.Highlight : Palette.Accent;
        Color border = contrast ? SystemColors.WindowText : Palette.Border;

        using (var shape = HubDrawing.Rounded(new(1, 1, w - 2, h - 2), 10))
        {
            using var fill = new SolidBrush(contrast ? SystemColors.Window : _hover ? Palette.Hover : Palette.Surface);
            g.FillPath(fill, shape);
            using var pen = new Pen(Checked ? accent : border, Checked ? 2 : 1);
            g.DrawPath(pen, shape);
        }
        var preview = new RectangleF(Pad, Pad, w - Pad * 2, (w - Pad * 2) * PreviewRatio);
        PaintPreview(g, preview, contrast);

        // Selection indicator: a radio circle before the name.
        float y = preview.Bottom + 10;
        using var name = HubDrawing.Font(NameSize, FontStyle.Bold); using var body = HubDrawing.Font(BodySize);
        float nameHeight = name.GetHeight(ModuleCard.MeasureGraphics);
        var radio = new RectangleF(Pad + 1, y + (nameHeight - 16) / 2, 16, 16);
        using (var ring = new Pen(Checked ? accent : muted, 1.5f)) g.DrawEllipse(ring, radio);
        if (Checked)
        {
            using var dot = new SolidBrush(accent);
            g.FillEllipse(dot, RectangleF.Inflate(radio, -4, -4));
        }
        float textX = radio.Right + 8, textWidth = w - textX - Pad;
        HubDrawing.Text(g, Entry.Name, name, text, new(textX, y, textWidth, nameHeight));
        float description = ModuleCard.Measure(Entry.Description, body, Math.Max(40, textWidth), 2);
        HubDrawing.Text(g, Entry.Description, body, muted, new(textX, y + nameHeight + 2, textWidth, description), wrap: true, top: true);

        if (Focused && ShowFocusCues)
        {
            using var focus = HubDrawing.Rounded(new(4, 4, w - 8, h - 8), 8);
            using var pen = new Pen(contrast ? SystemColors.WindowText : Palette.AccentLight, 1.5f) { DashStyle = DashStyle.Dot };
            g.DrawPath(pen, focus);
        }
    }

    /// <summary>A schematic of the layout in the current theme: no real data, only shapes.</summary>
    private void PaintPreview(Graphics g, RectangleF r, bool contrast)
    {
        Color canvas = contrast ? SystemColors.Window : Palette.Canvas;
        Color block = contrast ? SystemColors.Window : Palette.Surface;
        Color line = contrast ? SystemColors.WindowText : Palette.Border;
        Color ink = contrast ? SystemColors.WindowText : Palette.Muted;
        Color accent = contrast ? SystemColors.Highlight : Palette.Accent;
        using (var frame = HubDrawing.Rounded(r, 6))
        {
            using var fill = new SolidBrush(canvas);
            using var pen = new Pen(line, 1);
            g.FillPath(fill, frame); g.DrawPath(pen, frame);
        }
        using var blockBrush = new SolidBrush(block);
        using var blockPen = new Pen(line, .8f);
        using var inkBrush = new SolidBrush(Color.FromArgb(contrast ? 255 : 150, ink));
        using var accentBrush = new SolidBrush(Color.FromArgb(contrast ? 255 : 200, accent));
        using var tint = new SolidBrush(Color.FromArgb(contrast ? 255 : 60, accent));
        void Box(float x, float y, float width, float height, Brush? fill = null)
        {
            using var path = HubDrawing.Rounded(new(x, y, width, height), Math.Min(3, height / 2));
            g.FillPath(fill ?? blockBrush, path);
            if (fill is null) g.DrawPath(blockPen, path);
        }
        void Bar(float x, float y, float width, float height, Brush brush) => g.FillRectangle(brush, x, y, width, height);
        float u = r.Width / 100f, x0 = r.X, y0 = r.Y, ww = r.Width, hh = r.Height;
        // The clock in the bottom right corner is the same in every layout.
        void Clock()
        {
            Bar(x0 + ww - 22 * u, y0 + hh - 15 * u, 16 * u, 5 * u, accentBrush);
            Bar(x0 + ww - 26 * u, y0 + hh - 8 * u, 20 * u, 2 * u, inkBrush);
        }
        switch (Entry.Kind)
        {
            case HomeLayoutKind.DashboardWorkspace:
            {
                using var band = new SolidBrush(contrast ? SystemColors.Window : Palette.Chrome);
                g.FillRectangle(band, x0 + 1, y0 + 1, 26 * u, hh - 2);
                g.DrawLine(blockPen, x0 + 27 * u, y0 + 1, x0 + 27 * u, y0 + hh - 1);
                for (int i = 0; i < 5; i++)
                {
                    Box(x0 + 4 * u, y0 + 6 * u + i * 8 * u, 5 * u, 5 * u, tint);
                    Bar(x0 + 11 * u, y0 + 7.5f * u + i * 8 * u, 12 * u, 2 * u, inkBrush);
                }
                Bar(x0 + 33 * u, y0 + 6 * u, 30 * u, 4 * u, inkBrush);
                for (int i = 0; i < 4; i++) Box(x0 + 33 * u + (i % 2) * 31 * u, y0 + 14 * u + (i / 2) * 15 * u, 29 * u, 13 * u);
                Clock();
                break;
            }
            case HomeLayoutKind.ApplicationDock:
            {
                // SET-03: the overview above, the clock on its own and a centered launcher with separators at the bottom.
                Bar(x0 + 8 * u, y0 + 6 * u, 32 * u, 4 * u, inkBrush);
                for (int i = 0; i < 3; i++) Box(x0 + 8 * u + i * 29 * u, y0 + 14 * u, 26 * u, 14 * u);
                Bar(x0 + ww - 22 * u, y0 + hh - 28 * u, 16 * u, 5 * u, accentBrush);
                Bar(x0 + ww - 26 * u, y0 + hh - 21 * u, 20 * u, 2 * u, inkBrush);
                float plate = 66 * u, px = x0 + (ww - plate) / 2, py = y0 + hh - 15 * u;
                Box(px, py, plate, 11 * u);
                for (int i = 0; i < 7; i++)
                {
                    float x = px + 4 * u + i * 8.6f * u + (i >= 3 ? 2 * u : 0) + (i >= 6 ? 2 * u : 0);
                    Box(x, py + 3 * u, 5 * u, 5 * u, i is 2 or 5 ? null : tint);
                }
                g.DrawLine(blockPen, px + 30.5f * u, py + 2 * u, px + 30.5f * u, py + 9 * u);
                g.DrawLine(blockPen, px + 58.5f * u, py + 2 * u, px + 58.5f * u, py + 9 * u);
                break;
            }
            case HomeLayoutKind.EditorialWorkspace:
                Bar(x0 + 8 * u, y0 + 6 * u, 40 * u, 7 * u, inkBrush);
                for (int i = 0; i < 5; i++)
                {
                    Bar(x0 + 8 * u, y0 + 19 * u + i * 6.5f * u, 22 * u, 2 * u, inkBrush);
                    g.DrawLine(blockPen, x0 + 8 * u, y0 + 23.5f * u + i * 6.5f * u, x0 + 50 * u, y0 + 23.5f * u + i * 6.5f * u);
                }
                for (int i = 0; i < 3; i++)
                {
                    Bar(x0 + 60 * u, y0 + 19 * u + i * 9 * u, 4 * u, 2 * u, accentBrush);
                    Bar(x0 + 66 * u, y0 + 19 * u + i * 9 * u, 26 * u, 2 * u, inkBrush);
                }
                Clock();
                break;
            default:
                Bar(x0 + 8 * u, y0 + 6 * u, 34 * u, 4 * u, inkBrush);
                for (int i = 0; i < 8; i++) Box(x0 + 8 * u + (i % 4) * 21.5f * u, y0 + 15 * u + (i / 4) * 14 * u, 19.5f * u, 12 * u);
                for (int i = 0; i < 3; i++) Box(x0 + 8 * u + i * 16 * u, y0 + hh - 13 * u, 14 * u, 7 * u, tint);
                Clock();
                break;
        }
    }
}
