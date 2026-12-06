using System.Drawing.Drawing2D;
using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

/// <summary>How a module or a placeholder is presented by the current home layout (RN-03.1).</summary>
internal enum CardPresentation
{
    /// <summary>Classic Grid: framed artwork, name, description, version and arrow.</summary>
    Card,
    /// <summary>Dashboard Workspace application panel: a small artwork thumbnail with name and description in one row.</summary>
    Row,
    /// <summary>Application Dock: the module glyph and name in a compact strip item.</summary>
    Dock,
    /// <summary>Editorial Workspace: a typographic list line with a quiet glyph, version and arrow.</summary>
    Line
}

/// <summary>
/// Home item of a registered module (RH-066 RN-03, presentations since RN-03.1). The same control serves every home
/// layout, so a layout switch creates and disposes nothing: the module's existing Hero artwork or identity glyph, its
/// name, short description, version from <see cref="ModuleInfo.Version"/> and a quiet open arrow. The whole item is one
/// named push button: a click, Enter or Space opens the module through the Shell navigation.
/// </summary>
public sealed class ModuleCard : HubButton
{
    internal const float Radius = 8, ArtRatio = .62f, ArtMin = 86;
    /// <summary>Adaptive tier of the home (0 compact … 1 large, above 1 only on very large logical areas).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal float Tier { get; set { if (field == value) return; field = value; Invalidate(); } }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal CardPresentation Presentation { get; set { if (field == value) return; field = value; Invalidate(); } }
    internal CardMetrics Metrics => CardMetrics.For(Tier);
    public ModuleInfo Module { get; }
    public ModuleVisualProfile VisualProfile { get; }
    public ModuleCard(ModuleInfo module)
    {
        Module = module; Name = "Card" + module.Id; Text = module.Name;
        VisualProfile = ModuleVisualProfile.For(module.Id);
        AccessibleName = "Otevřít " + module.Name;
        AccessibleDescription = module.Description + " Verze " + module.Version;
        Size = new(240, 280);
    }
    /// <summary>Height for a width in the current presentation (physical px).</summary>
    internal int HeightForWidth(int width) => Presentation switch
    {
        CardPresentation.Row => RowMetrics.For(Tier).Height(Module.Description, width / DpiScale, DpiScale),
        CardPresentation.Dock => (int)Math.Ceiling(DockMetrics.For(Tier).Height * DpiScale),
        CardPresentation.Line => LineMetrics.For(Tier).Height(Module.Description, width / DpiScale, DpiScale),
        _ => MeasureHeight(Module.Name, Module.Description, width, DpiScale, Metrics)
    };

    /// <summary>Preferred width of a dock item: glyph, gap and the whole name (physical px).</summary>
    internal int DockWidth()
    {
        DockMetrics m = DockMetrics.For(Tier);
        using var font = HubDrawing.Font(m.Name, FontStyle.Bold);
        float name = MeasureGraphics.MeasureString(Module.Name, font).Width;
        return (int)Math.Ceiling((m.Pad * 2 + m.Tile + m.Gap + name + 4) * DpiScale);
    }

    internal static int MeasureHeight(string name, string description, int width, float scale, CardMetrics m)
    {
        float w = width / scale, text = Math.Max(60, w - m.Pad * 2 - 4);
        using var title = HubDrawing.Font(m.Name, FontStyle.Bold); using var body = HubDrawing.Font(m.Body);
        float titleHeight = Measure(name, title, text, 1), bodyHeight = Measure(description, body, text, 2);
        return (int)Math.Ceiling((m.Pad + m.ArtHeight(w) + m.TextGap + titleHeight + 3 + bodyHeight + m.TextGap + m.Footer + m.Pad) * scale);
    }

    /// <summary>Measured height of at most <paramref name="lines"/> wrapped lines.</summary>
    internal static float Measure(string text, Font font, float width, int lines)
    {
        float height = MeasureGraphics.MeasureString(text, font, (int)Math.Max(1, width)).Height;
        return Math.Min(height, font.GetHeight(MeasureGraphics) * lines + 1);
    }
    internal static readonly Graphics MeasureGraphics = Graphics.FromImage(new Bitmap(1, 1));

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        g.Clear(contrast ? SystemColors.Window : BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(DpiScale, DpiScale);
        float w = Width / DpiScale, h = Height / DpiScale;
        switch (Presentation)
        {
            case CardPresentation.Row: PaintRow(g, w, h, contrast); break;
            case CardPresentation.Dock: PaintDock(g, w, h, contrast); break;
            case CardPresentation.Line: PaintLine(g, w, h, contrast); break;
            default: PaintCard(g, w, h, contrast); break;
        }
    }

    private Color Ink(bool contrast) => contrast ? SystemColors.WindowText : VisualProfile.Ink(Palette);
    private Color Strong(bool contrast) => contrast ? SystemColors.WindowText : Palette.Text;
    private Color Quiet(bool contrast) => contrast ? SystemColors.WindowText : Palette.Muted;
    private bool Active => Hovered || Focused;

    private void PaintCard(Graphics g, float w, float h, bool contrast)
    {
        CardMetrics m = Metrics;
        float Pad = m.Pad, TextGap = m.TextGap, Footer = m.Footer;
        bool focus = Focused, active = Active;
        Color ink = Ink(contrast), text = Strong(contrast), muted = Quiet(contrast);
        using var shape = HubDrawing.Rounded(new(1, 1, w - 2, h - 2), Radius);
        using (var fill = new SolidBrush(contrast ? SystemColors.Window : VisualProfile.Surface(Palette, Hovered, Pressed)))
            g.FillPath(fill, shape);

        // Framed artwork area with a faint tint of the module accent; the artwork keeps its aspect ratio.
        var art = new RectangleF(Pad, Pad, w - Pad * 2, m.ArtHeight(w));
        PaintArtwork(g, art, Radius - 2, contrast, active, -10, -8);

        float x = Pad + 2, width = w - Pad * 2 - 4, y = art.Bottom + TextGap;
        using var title = HubDrawing.Font(m.Name, FontStyle.Bold); using var body = HubDrawing.Font(m.Body);
        using var small = HubDrawing.Font(m.FooterText);
        float titleHeight = Measure(Module.Name, title, width, 1);
        HubDrawing.Text(g, Module.Name, title, text, new(x, y, width, titleHeight));
        y += titleHeight + 3;
        float footerTop = h - Pad - Footer;
        HubDrawing.Text(g, Module.Description, body, muted, new(x, y, width, Math.Max(0, Math.Min(Measure(Module.Description, body, width, 2), footerTop - TextGap - y))),
            wrap: true, top: true);
        HubDrawing.Text(g, "v" + Module.Version, small, muted, new(x, footerTop, width - m.Arrow - 12, Footer));
        HubDrawing.Icon(g, HubIcon.Arrow, new(w - Pad - m.Arrow - 2 + (active ? 2 : 0), footerTop + (Footer - m.Arrow) / 2, m.Arrow, m.Arrow), ink, 1.6f);

        Color edge = contrast ? focus || Hovered ? SystemColors.Highlight : SystemColors.WindowText
            : focus ? ink : Hovered ? Blend(Palette.Border, ink, 35) : Palette.Border;
        using var border = new Pen(edge, focus ? 2 : 1);
        g.DrawPath(border, shape);
    }

    private void PaintArtwork(Graphics g, RectangleF art, float radius, bool contrast, bool active, float insetX, float insetY)
    {
        using var frame = HubDrawing.Rounded(art, radius);
        if (!contrast)
        {
            using var tint = new SolidBrush(Color.FromArgb(Palette.IsDark ? Hovered ? 22 : 13 : Hovered ? 26 : 16, VisualProfile.Accent));
            g.FillPath(tint, frame);
        }
        var clip = g.Save();
        g.SetClip(frame, CombineMode.Intersect);
        ModuleIllustration.DrawFitted(g, RectangleF.Inflate(art, insetX, insetY), VisualProfile, Palette, active);
        g.Restore(clip);
    }

    /// <summary>Quiet rounded fill for hover and press and a focus ring; nothing at rest (open layouts, RN-03.1).</summary>
    private void PaintState(Graphics g, RectangleF bounds, float radius, bool contrast)
    {
        using var shape = HubDrawing.Rounded(bounds, radius);
        if (Hovered || Pressed)
        {
            using var fill = new SolidBrush(contrast ? SystemColors.Highlight : VisualProfile.Surface(Palette, true, Pressed));
            if (!contrast) g.FillPath(fill, shape);
        }
        if (Focused)
        {
            using var pen = new Pen(contrast ? SystemColors.Highlight : Ink(contrast), 1.6f);
            g.DrawPath(pen, shape);
        }
    }

    private void PaintRow(Graphics g, float w, float h, bool contrast)
    {
        RowMetrics m = RowMetrics.For(Tier);
        PaintState(g, new(1, 1, w - 2, h - 2), 7, contrast);
        var thumb = new RectangleF(m.Pad, (h - m.ThumbHeight) / 2, m.Thumb, m.ThumbHeight);
        PaintArtwork(g, thumb, 6, contrast, Active, -3, -3);
        float x = thumb.Right + m.Gap, width = Math.Max(10, w - x - m.Pad - m.Arrow - m.Gap);
        using var title = HubDrawing.Font(m.Name, FontStyle.Bold); using var body = HubDrawing.Font(m.Body);
        float titleHeight = title.GetHeight(MeasureGraphics), bodyHeight = Measure(Module.Description, body, width, 2);
        float y = (h - titleHeight - 2 - bodyHeight) / 2;
        HubDrawing.Text(g, Module.Name, title, Strong(contrast), new(x, y, width, titleHeight));
        HubDrawing.Text(g, Module.Description, body, Quiet(contrast), new(x, y + titleHeight + 2, width, bodyHeight), wrap: true, top: true);
        HubDrawing.Icon(g, HubIcon.Arrow, new(w - m.Pad - m.Arrow + (Active ? 2 : 0), (h - m.Arrow) / 2, m.Arrow, m.Arrow),
            Active ? Ink(contrast) : Blend(Quiet(contrast), Ink(contrast), 50), 1.6f);
    }

    private void PaintDock(Graphics g, float w, float h, bool contrast)
    {
        DockMetrics m = DockMetrics.For(Tier);
        PaintState(g, new(1, 1, w - 2, h - 2), 8, contrast);
        var tile = new RectangleF(m.Pad, (h - m.Tile) / 2, m.Tile, m.Tile);
        using (var shape = HubDrawing.Rounded(tile, 8))
        using (var fill = new SolidBrush(contrast ? SystemColors.Window : Color.FromArgb(Palette.IsDark ? 34 : 26, VisualProfile.Accent)))
            g.FillPath(fill, shape);
        ModuleIllustration.DrawGlyph(g, RectangleF.Inflate(tile, -m.Tile * .2f, -m.Tile * .2f), VisualProfile, Palette);
        using var font = HubDrawing.Font(m.Name, FontStyle.Bold);
        float x = tile.Right + m.Gap;
        HubDrawing.Text(g, Module.Name, font, Strong(contrast), new(x, 0, Math.Max(10, w - x - m.Pad + 4), h));
        if (Active && !contrast)
        {
            // A short accent line under the name marks the item the keyboard or the pointer is on.
            using var line = new Pen(Ink(contrast), 2) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(line, x, h - 6, x + Math.Min(28, w - x - m.Pad), h - 6);
        }
    }

    private void PaintLine(Graphics g, float w, float h, bool contrast)
    {
        LineMetrics m = LineMetrics.For(Tier);
        bool active = Active;
        if (Hovered || Pressed)
        {
            using var fill = new SolidBrush(contrast ? SystemColors.Window : Color.FromArgb(Pressed ? 26 : 14, VisualProfile.Accent));
            g.FillRectangle(fill, 0, 0, w, h - 1);
        }
        using (var rule = new Pen(contrast ? SystemColors.WindowText : Palette.Border, 1))
            g.DrawLine(rule, 0, h - .5f, w, h - .5f);
        var glyph = new RectangleF(2, m.Pad + 3, m.Glyph, m.Glyph);
        ModuleIllustration.DrawGlyph(g, glyph, VisualProfile, Palette);
        using var title = HubDrawing.Font(m.Name, FontStyle.Bold); using var body = HubDrawing.Font(m.Body);
        using var small = HubDrawing.Font(m.Small);
        float right = m.Arrow + m.Gap + m.Version;
        float x = glyph.Right + m.Gap, width = Math.Max(10, w - x - right - m.Gap);
        float titleHeight = title.GetHeight(MeasureGraphics), bodyHeight = Measure(Module.Description, body, width, 2);
        HubDrawing.Text(g, Module.Name, title, active ? Ink(contrast) : Strong(contrast), new(x, m.Pad, width, titleHeight));
        HubDrawing.Text(g, Module.Description, body, Quiet(contrast), new(x, m.Pad + titleHeight + 2, width, bodyHeight), wrap: true, top: true);
        HubDrawing.Text(g, "v" + Module.Version, small, Quiet(contrast), new(w - right, m.Pad, m.Version, titleHeight),
            alignment: StringAlignment.Far);
        HubDrawing.Icon(g, HubIcon.Arrow, new(w - m.Arrow - 2 + (active ? 3 : 0), m.Pad + (titleHeight - m.Arrow) / 2, m.Arrow, m.Arrow),
            Ink(contrast), 1.6f);
        if (Focused)
        {
            using var pen = new Pen(contrast ? SystemColors.Highlight : Ink(contrast), 1.6f);
            using var ring = HubDrawing.Rounded(new(1, 1, w - 2, h - 3), 4);
            g.DrawPath(pen, ring);
        }
    }

    private static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100,
        (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);
}

/// <summary>
/// Logical metrics of a module card for an adaptive tier (RN-03.1). Text, spacing and the artwork grow less than the
/// card itself, so the hierarchy stays the same on a small and a large home.
/// </summary>
internal readonly record struct CardMetrics(float Pad, float Name, float Body, float FooterText, float Footer, float Arrow,
    float TextGap, float ArtMax)
{
    public static CardMetrics For(float tier) => new(12 + 4 * tier, 17 + 5 * tier, 13 + 3 * tier, 12 + 2 * tier,
        20 + 4 * tier, 18 + 4 * tier, 12 + 4 * tier, 150 + 130 * tier);
    /// <summary>Height of the artwork frame for a logical card width; its width/height ratio stays 1 : 0.62 until the cap.</summary>
    public float ArtHeight(float width) => Math.Clamp((width - Pad * 2) * ModuleCard.ArtRatio, ModuleCard.ArtMin, ArtMax);
}

/// <summary>Application panel row of Dashboard Workspace (logical px); the thumbnail keeps the artwork ratio 1 : 0.62.</summary>
internal readonly record struct RowMetrics(float Pad, float Thumb, float Gap, float Name, float Body, float Arrow)
{
    public static RowMetrics For(float tier) => new(10 + 3 * tier, 76 + 20 * tier, 14 + 2 * tier, 15 + 2.5f * tier, 12.5f + 1.5f * tier, 16 + 2 * tier);
    public float ThumbHeight => Thumb * ModuleCard.ArtRatio;
    public int Height(string description, float width, float scale)
    {
        using var title = HubDrawing.Font(Name, FontStyle.Bold); using var body = HubDrawing.Font(Body);
        float text = Math.Max(40, width - Pad * 2 - Thumb - Gap * 2 - Arrow);
        float content = title.GetHeight(ModuleCard.MeasureGraphics) + 2 + ModuleCard.Measure(description, body, text, 2);
        return (int)Math.Ceiling((Math.Max(ThumbHeight, content) + Pad * 2) * scale);
    }
}

/// <summary>Application Dock item (logical px): a tinted glyph tile and the name.</summary>
internal readonly record struct DockMetrics(float Pad, float Tile, float Gap, float Name, float Height)
{
    public static DockMetrics For(float tier) => new(8 + 2 * tier, 36 + 8 * tier, 10 + 2 * tier, 14 + 2 * tier, 56 + 12 * tier);
}

/// <summary>Editorial Workspace list line (logical px).</summary>
internal readonly record struct LineMetrics(float Pad, float Glyph, float Gap, float Name, float Body, float Small, float Arrow, float Version)
{
    public static LineMetrics For(float tier) => new(11 + 4 * tier, 22 + 6 * tier, 16 + 4 * tier, 18 + 4 * tier, 13.5f + 2 * tier,
        12 + 1.5f * tier, 18 + 3 * tier, 64 + 10 * tier);
    public int Height(string description, float width, float scale)
    {
        using var title = HubDrawing.Font(Name, FontStyle.Bold); using var body = HubDrawing.Font(Body);
        float text = Math.Max(40, width - Glyph - Gap * 3 - Arrow - Version - 2);
        float content = title.GetHeight(ModuleCard.MeasureGraphics) + 2 + ModuleCard.Measure(description, body, text, 2);
        return (int)Math.Ceiling((content + Pad * 2 + 1) * scale);
    }
}
