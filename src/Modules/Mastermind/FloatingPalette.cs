using System.Drawing.Drawing2D;
using RadimHub.Controls;

namespace RadimHub.Mastermind;

/// <summary>
/// Non-focusable floating context palette shown near the selected node(s) on the canvas.
/// Never steals keyboard focus from the canvas.
/// </summary>
internal sealed class FloatingPalette : Control
{
    private readonly record struct PaletteItem(string Id, string Tooltip, Rectangle Bounds, int? SwatchRgb = null, string? Label = null);

    private static readonly int[] QuickFills = [0xffffff, 0x2563eb, 0x16a34a, 0xd97706, 0xdc2626, 0x7c3aed];
    private PaletteItem[] items = [];
    private int hoveredIndex = -1;
    private bool dark;
    private Color accent = SystemColors.Highlight;
    private bool isBold;
    private Shape currentShape;
    private readonly ToolTip tip = new() { ShowAlways = true };
    private string lastTip = "";

    public event Action<int>? FillPicked;
    public event Action? CustomFillRequested;
    public event Action? InkColorRequested;
    public event Action? ShapeCycled;
    public event Action? BoldToggled;
    public event Action<Point>? PresetMenuRequested;
    public event Action? IconGalleryRequested;

    public FloatingPalette()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Visible = false;
        Cursor = Cursors.Hand;
        AccessibleName = "Rychlá kontextová paleta";
        RebuildLayout();
    }

    public void ApplyTheme(bool isDark, Color accentColor)
    {
        dark = isDark;
        accent = accentColor;
        Invalidate();
    }

    public void SyncState(Style style)
    {
        isBold = style.Bold;
        currentShape = style.Shape;
        Invalidate();
    }

    private void RebuildLayout()
    {
        int h = LogicalToDeviceUnits(34);
        int pad = LogicalToDeviceUnits(6);
        int btn = LogicalToDeviceUnits(22);
        int gap = LogicalToDeviceUnits(4);
        int x = pad;
        int y = (h - btn) / 2;
        var list = new List<PaletteItem>();

        for (int i = 0; i < QuickFills.Length; i++)
        {
            list.Add(new($"fill:{i}", "Barva výplně", new Rectangle(x, y, btn, btn), SwatchRgb: QuickFills[i]));
            x += btn + gap;
        }
        list.Add(new("fill:custom", "Jiná barva výplně…", new Rectangle(x, y, btn, btn), Label: "…"));
        x += btn + gap * 2;

        list.Add(new("ink", "Barva textu…", new Rectangle(x, y, btn + 4, btn), Label: "A"));
        x += btn + 4 + gap;

        list.Add(new("bold", "Tučně", new Rectangle(x, y, btn + 2, btn), Label: "B"));
        x += btn + 2 + gap;

        list.Add(new("shape", "Přepnout tvar uzlu", new Rectangle(x, y, btn + 6, btn), Label: "▢"));
        x += btn + 6 + gap;

        list.Add(new("preset", "Použít preset uzlu", new Rectangle(x, y, LogicalToDeviceUnits(54), btn), Label: "Preset ▾"));
        x += LogicalToDeviceUnits(54) + gap;

        list.Add(new("icon", "Vybrat ikonu…", new Rectangle(x, y, LogicalToDeviceUnits(46), btn), Label: "Ikona"));
        x += LogicalToDeviceUnits(46) + pad;

        items = list.ToArray();
        Size = new Size(x, h);
    }

    /// <summary>Velikost vychází z už přepočtených tlačítek, hromadný přepočet měřítka by ji zvětšil podruhé.</summary>
    protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
    {
        base.ScaleControl(factor, specified);
        RebuildLayout();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); RebuildLayout(); }

    public void PositionNear(RectangleF screenNodeRect, Size canvasSize, Rectangle? minimapBounds)
    {
        int margin = LogicalToDeviceUnits(10);
        int x = (int)Math.Round(screenNodeRect.Left + screenNodeRect.Width / 2f - Width / 2f);
        int yAbove = (int)Math.Round(screenNodeRect.Top - Height - margin);
        int yBelow = (int)Math.Round(screenNodeRect.Bottom + margin);

        int y = yAbove >= margin ? yAbove : yBelow;
        x = Math.Clamp(x, margin, Math.Max(margin, canvasSize.Width - Width - margin));
        y = Math.Clamp(y, margin, Math.Max(margin, canvasSize.Height - Height - margin));

        var candidate = new Rectangle(x, y, Width, Height);
        if (minimapBounds is { IsEmpty: false } mm && candidate.IntersectsWith(mm))
        {
            int altY = y == yAbove ? yBelow : yAbove;
            altY = Math.Clamp(altY, margin, Math.Max(margin, canvasSize.Height - Height - margin));
            candidate = new Rectangle(x, altY, Width, Height);
            if (candidate.IntersectsWith(mm))
                candidate.X = Math.Max(margin, mm.Left - Width - margin);
        }

        Location = candidate.Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit = -1;
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i].Bounds.Contains(e.Location)) { hit = i; break; }
        }
        if (hit != hoveredIndex)
        {
            hoveredIndex = hit;
            Invalidate();
            string nextTip = hit >= 0 ? items[hit].Tooltip : "";
            if (nextTip != lastTip) { lastTip = nextTip; tip.SetToolTip(this, nextTip); }
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hoveredIndex = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        for (int i = 0; i < items.Length; i++)
        {
            if (!items[i].Bounds.Contains(e.Location)) continue;
            var id = items[i].Id;
            if (id.StartsWith("fill:", StringComparison.Ordinal))
            {
                if (id == "fill:custom") CustomFillRequested?.Invoke();
                else if (int.TryParse(id.AsSpan(5), out int idx) && idx >= 0 && idx < QuickFills.Length)
                    FillPicked?.Invoke(QuickFills[idx]);
            }
            else if (id == "ink") InkColorRequested?.Invoke();
            else if (id == "bold") BoldToggled?.Invoke();
            else if (id == "shape") ShapeCycled?.Invoke();
            else if (id == "preset") PresetMenuRequested?.Invoke(new Point(items[i].Bounds.Left, Height));
            else if (id == "icon") IconGalleryRequested?.Invoke();
            return;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var t = ControlTokens.For(dark);

        var card = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var bg = new SolidBrush(t.Raised)) g.FillRoundedRectangle(bg, card, new Size(10, 10));
        using (var pen = new Pen(t.Border, 1f)) g.DrawRoundedRectangle(pen, card, new Size(10, 10));

        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            bool hov = i == hoveredIndex;
            bool active = item.Id == "bold" && isBold;

            if (item.SwatchRgb is int rgb)
            {
                var sw = Rectangle.Inflate(item.Bounds, -2, -2);
                using var fill = new SolidBrush(Color.FromArgb(255, Color.FromArgb(rgb)));
                g.FillEllipse(fill, sw);
                using var ring = new Pen(hov ? accent : t.Border, hov ? 1.8f : 1f);
                g.DrawEllipse(ring, sw);
            }
            else
            {
                if (active || hov)
                {
                    using var hi = new SolidBrush(UiChrome.Blend(t.Raised, accent, active ? 28 : 14));
                    g.FillRoundedRectangle(hi, item.Bounds, new Size(5, 5));
                }
                string txt = item.Id == "shape"
                    ? currentShape switch
                    {
                        Shape.Rectangle => "▭",
                        Shape.Capsule => "⬭",
                        Shape.Ellipse => "◯",
                        Shape.Decision => "◇",
                        Shape.Data => "▱",
                        Shape.Preparation => "⬡",
                        Shape.Database => "⌸",
                        Shape.Document => "▭",
                        _ => "▢"
                    }
                    : item.Label ?? "";
                using var font = new Font("Segoe UI", 8.5f, item.Id == "bold" || active ? FontStyle.Bold : FontStyle.Regular);
                TextRenderer.DrawText(g, txt, font, item.Bounds, active ? accent : t.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }
}
