using System.Drawing.Drawing2D;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Controls;

namespace RadimHub.Shell.UI;

/// <summary>How a module or a placeholder is presented by the current home layout (RN-03.1).</summary>
internal enum CardPresentation
{
    Card,
    Row,
    /// <summary>SET-03: a launcher tile of the Application Dock – the module glyph above its name.</summary>
    Dock,
    /// <summary>SET-02: a typographic row of Editorial Workspace – name, description and a hairline, no artwork.</summary>
    Line
}

internal sealed record HomeCardMetrics(HomeCards Options, CardPresentation Presentation)
{
    internal float Tier => (int)Options.Size / 2f;
    internal bool IsCompact => Options.Style == HomeCardStyle.Compact;
    internal bool DockItem => Presentation == CardPresentation.Dock;
    internal bool LineItem => Presentation == CardPresentation.Line;
    internal bool RowItem => Presentation == CardPresentation.Row;
    /// <summary>SET-R16: the glyph of a Dashboard row, 36–40 logical px.</summary>
    internal float RowIcon => 36 + 4 * Tier;
    /// <summary>The launcher glyph of the dock: 36–44 logical px (SET-03 asks for 32–48).</summary>
    internal float DockIcon => (IsCompact ? 34 : 36) + 8 * Tier;
    internal bool Full => Presentation == CardPresentation.Card && !IsCompact;
    internal float TitleSize => (DockItem ? 14 : Full ? 18 : 16) + 3 * Tier;
    internal float Pad => ModuleLayoutTokens.NavigationPadding + 4 * Tier;

    internal int Height(float scale)
    {
        float height = DockItem ? DockIcon + 36 + 2 * Tier
            : LineItem ? (IsCompact ? 50 : 64) + 12 * Tier
            : IsCompact ? 58 + 18 * Tier : Full ? 104 + 28 * Tier : 76 + 20 * Tier;
        return (int)Math.Ceiling(height * scale);
    }

    /// <summary>The narrowest launcher tile of the dock; the layout widens all tiles to the longest name.</summary>
    internal int DockWidth(float scale) => (int)Math.Ceiling((DockIcon + 36 + 8 * Tier) * scale);
    /// <summary>SET-R12: the dock label, a step larger than in SET-03; the glyph size is unchanged.</summary>
    internal float DockFont => 12f + Tier;
}

/// <summary>
/// Home item of a registered module (RH-066 RN-03, presentations since RN-03.1). The same control serves every home
/// layout, so a layout switch creates and disposes nothing: the module's existing Hero artwork or identity glyph, its
/// name, short description, version from <see cref="ModuleInfo.Version"/> and a quiet open arrow. The whole item is one
/// named push button: a click, Enter or Space opens the module through the Shell navigation.
/// </summary>
public sealed class ModuleCard : HubButton
{
    internal const float Radius = 8;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal HomeCardMetrics Metrics { get; set { field = value; Invalidate(); } } = new(new(), CardPresentation.Card);
    internal CardPresentation Presentation => Metrics.Presentation;
    public ModuleInfo Module { get; }
    public ModuleVisualProfile VisualProfile { get; }
    internal bool IsSettings { get; }
    internal const float WatermarkOpacity = .55f, WatermarkInset = 8;
    internal ModuleCard() : this(new ModuleInfo("ShellSettings", "Nastavení", "Vzhled, moduly a zálohování.", "", "", ModuleApi.Version))
    {
        IsSettings = true;
        AccessibleDescription = Module.Description;
    }

    public ModuleCard(ModuleInfo module)
    {
        Module = module; Name = "Card" + module.Id; Text = module.Name;
        VisualProfile = ModuleVisualProfile.For(module.Id);
        AccessibleName = "Otevřít " + module.Name;
        AccessibleDescription = module.Description + " Verze " + module.Version;
        Size = new(240, 280);
    }
    private string? _liveText;
    internal bool SetLiveText(string? text)
    {
        if (_liveText == text) return false;
        bool resize = (_liveText is null) != (text is null);
        _liveText = text;
        AccessibleDescription = (text ?? Module.Description) + " Verze " + Module.Version;
        Invalidate();
        return resize;
    }

    internal int HeightForWidth(int width) => Metrics.Height(DpiScale);
    internal int DockWidth() => Metrics.DockWidth(DpiScale);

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
        if (w < 8 || h < 8) return;
        bool active = Hovered || Focused;
        if (Metrics.DockItem || Metrics.LineItem || Metrics.RowItem)
        {
            if (Metrics.DockItem) PaintLauncher(g, w, h, contrast, active);
            else if (Metrics.LineItem) PaintLine(g, w, h, contrast, active);
            else PaintRow(g, w, h, contrast, active);
            return;
        }
        bool watermark = Metrics.Options.Style == HomeCardStyle.Watermark;
        Color surface = contrast ? SystemColors.Window : VisualProfile.Surface(Palette, Hovered, Pressed);
        Color ink = contrast ? SystemColors.WindowText : VisualProfile.Ink(Palette);
        Color text = contrast ? SystemColors.WindowText : Palette.Text;
        Color muted = contrast ? text : Palette.Muted;
        using var shape = HubDrawing.Rounded(new(1, 1, w - 2, h - 2), Radius);
        using var fill = new SolidBrush(surface);
        g.FillPath(fill, shape);

        float pad = Metrics.Full ? Math.Min(Metrics.Pad - 2, h / 11) : Metrics.Pad, artWidth = Metrics.DockItem ? (Metrics.IsCompact ? 38 : 60) : Math.Min(w * .36f, h * 1.36f);
        float available = Math.Max(1, w - pad * 2 - artWidth);
        if (!contrast)
        {
            var clip = g.Save();
            g.SetClip(shape, CombineMode.Intersect);
            var art = watermark
                ? new RectangleF(w * .4f, 2, w * .6f, h - 4)
                : new RectangleF(w - artWidth - pad / 2, 6, artWidth, h - 12);
            if (watermark)
            {
                // SET-R17: the watermark sits at the right edge, 8 px in, behind the text of unchanged width.
                art = ModuleIllustration.Fit(art, ModuleIllustration.Ratio(VisualProfile));
                art.X = w - WatermarkInset - art.Width;
            }
            // Settings has its own motif too; hover and focus stay with the surface and the border of the card.
            ModuleIllustration.DrawFitted(g, art, VisualProfile, Palette, active);
            // The Hero is opaque at full coverage; only the transparency option (and the watermark style) lowers it.
            float opacity = (watermark ? WatermarkOpacity : 1f) * (1 - Metrics.Options.Transparency / 100f);
            if (opacity < 1)
            {
                using var veil = new SolidBrush(Color.FromArgb((int)(255 * (1 - opacity)), surface));
                g.FillPath(veil, shape);
            }
            g.Restore(clip);
        }

        using var title = HubDrawing.Font(Metrics.TitleSize, FontStyle.Bold);
        using var body = HubDrawing.Font(13 + 2 * Metrics.Tier);
        float titleHeight = title.GetHeight(MeasureGraphics) + 2;
        float bodyHeight = body.GetHeight(MeasureGraphics) + 1;
        bool liveDock = Metrics.DockItem && _liveText is not null;
        float y = Metrics.DockItem ? (h - titleHeight - (liveDock ? bodyHeight : 0)) / 2 : Metrics.Full ? pad - 1 :
            (h - titleHeight - 2 - bodyHeight * (Metrics.IsCompact ? 1 : 2)) / 2;
        HubDrawing.Text(g, Module.Name, title, text, new(pad, y, available, titleHeight));
        if (!Metrics.DockItem || liveDock)
        {
            y += titleHeight + (Metrics.Full ? 3 : 2);
            HubDrawing.Text(g, _liveText ?? Module.Description, body, muted,
                new(pad, y, available, bodyHeight * (Metrics.IsCompact || liveDock ? 1 : 2)), wrap: !Metrics.IsCompact && !liveDock, top: true);
        }
        if (Metrics.Full)
        {
            using var small = HubDrawing.Font(12 + Metrics.Tier);
            if (!IsSettings) HubDrawing.Text(g, "v" + Module.Version, small, muted, new(pad, h - pad - 18, available - 22, 18));
            HubDrawing.Icon(g, HubIcon.Arrow, new(pad + available - 18, h - pad - 17, 16, 16), ink, 1.6f);
        }
        Color edge = contrast ? active ? SystemColors.Highlight : text
            : Focused ? ink : Hovered ? Blend(Palette.Border, ink, 45) : Palette.Border;
        using var border = new Pen(edge, Focused ? 2 : 1);
        g.DrawPath(border, shape);
    }

    /// <summary>SET-03: the glyph above the name; a quiet surface only on hover, press and focus.</summary>
    private void PaintLauncher(Graphics g, float w, float h, bool contrast, bool active)
    {
        using var shape = HubDrawing.Rounded(new(1, 1, w - 2, h - 2), Radius);
        if (active || Pressed)
        {
            using var fill = new SolidBrush(contrast ? SystemColors.Window : VisualProfile.Surface(Palette, Hovered, Pressed));
            g.FillPath(fill, shape);
        }
        float icon = Math.Min(Metrics.DockIcon, h - 30);
        var box = new RectangleF((w - icon) / 2, 7, icon, icon);
        if (contrast) ModuleIllustration.DrawContrastGlyph(g, box, VisualProfile, icon / 10);
        else ModuleIllustration.DrawGlyph(g, box, VisualProfile, Palette);
        using var font = HubDrawing.Font(Metrics.DockFont);
        HubDrawing.Text(g, Module.Name, font, contrast ? SystemColors.WindowText : Palette.Text,
            new(3, box.Bottom + 5, w - 6, font.GetHeight(MeasureGraphics) + 2), alignment: StringAlignment.Center);
        if (Focused || (contrast && active))
        {
            using var focus = new Pen(contrast ? SystemColors.Highlight : VisualProfile.Ink(Palette), 2);
            g.DrawPath(focus, shape);
        }
    }

    /// <summary>
    /// SET-R16: a Dashboard row – a vertical bar in the module's color, the compact glyph on the left, the name and a short
    /// description; a quiet surface and border, stronger on hover and focus. No artwork, so nothing overlaps the text.
    /// </summary>
    private void PaintRow(Graphics g, float w, float h, bool contrast, bool active)
    {
        Color surface = contrast ? SystemColors.Window : VisualProfile.Surface(Palette, Hovered, Pressed);
        Color ink = contrast ? SystemColors.WindowText : VisualProfile.Ink(Palette);
        Color text = contrast ? SystemColors.WindowText : Palette.Text;
        Color muted = contrast ? text : Blend(Palette.Muted, Palette.Text, 20);
        using var shape = HubDrawing.Rounded(new(1, 1, w - 2, h - 2), Radius);
        using (var fill = new SolidBrush(surface)) g.FillPath(fill, shape);
        var clip = g.Save();
        g.SetClip(shape, CombineMode.Intersect);
        using (var bar = new SolidBrush(ink)) g.FillRectangle(bar, 1, 1, RowBar, h - 2);
        g.Restore(clip);

        float pad = Metrics.Pad, icon = Math.Min(Metrics.RowIcon, h - 12);
        var box = new RectangleF(RowBar + pad - 2, (h - icon) / 2, icon, icon);
        if (contrast) ModuleIllustration.DrawContrastGlyph(g, box, VisualProfile, icon / 10);
        else ModuleIllustration.DrawGlyph(g, box, VisualProfile, Palette);
        float x = box.Right + 12, available = Math.Max(1, w - x - pad);
        using var title = HubDrawing.Font(Metrics.TitleSize, FontStyle.Bold);
        using var body = HubDrawing.Font(13 + Metrics.Tier);
        float titleHeight = title.GetHeight(MeasureGraphics) + 1, bodyHeight = body.GetHeight(MeasureGraphics) + 1;
        int lines = Metrics.IsCompact ? 1 : 2;
        string description = _liveText ?? Module.Description;
        if (lines == 2 && MeasureGraphics.MeasureString(description, body).Width <= available) lines = 1;
        float y = (h - titleHeight - bodyHeight * lines) / 2;
        HubDrawing.Text(g, Module.Name, title, text, new(x, y, available, titleHeight));
        HubDrawing.Text(g, description, body, muted, new(x, y + titleHeight, available, bodyHeight * lines), wrap: lines > 1, top: true);
        Color edge = contrast ? active ? SystemColors.Highlight : text
            : Focused ? ink : Hovered ? Blend(Palette.Border, ink, 45) : Palette.Border;
        using var border = new Pen(edge, Focused ? 2 : 1);
        g.DrawPath(border, shape);
    }

    internal const float RowBar = 4;

    /// <summary>
    /// SET-02 (direction A): a typographic row – a small identity glyph, the name, one line of description, the version on
    /// the right and a hairline below; no box and no artwork. Hover and focus add a quiet surface.
    /// </summary>
    private void PaintLine(Graphics g, float w, float h, bool contrast, bool active)
    {
        // SET-R11: the description and version read a step stronger than the muted text elsewhere.
        Color text = contrast ? SystemColors.WindowText : Palette.Text, muted = contrast ? text : Blend(Palette.Muted, Palette.Text, 30);
        using var shape = HubDrawing.Rounded(new(1, 1, w - 2, h - 3), 6);
        if (active || Pressed)
        {
            using var fill = new SolidBrush(contrast ? SystemColors.Window : VisualProfile.Surface(Palette, Hovered, Pressed));
            g.FillPath(fill, shape);
        }
        using (var rule = new Pen(contrast ? SystemColors.GrayText : Palette.Border)) g.DrawLine(rule, 6, h - 1, w - 6, h - 1);
        float icon = EditorialIcon(Metrics), pad = 10, x = pad + icon + 14;
        var box = new RectangleF(pad, (h - icon) / 2, icon, icon);
        if (contrast) ModuleIllustration.DrawContrastGlyph(g, box, VisualProfile);
        else ModuleIllustration.DrawGlyph(g, box, VisualProfile, Palette);
        using var title = HubDrawing.Font(EditorialTitle(Metrics), FontStyle.Bold);
        using var body = HubDrawing.Font(EditorialBody(Metrics));
        using var small = HubDrawing.Font(12.5f + Metrics.Tier);
        float version = IsSettings ? 0 : MeasureGraphics.MeasureString("v" + Module.Version, small).Width + 4;
        float available = Math.Max(1, w - x - pad - version - (active ? 26 : 8));
        float titleHeight = title.GetHeight(MeasureGraphics) + 1, bodyHeight = body.GetHeight(MeasureGraphics) + 1;
        bool description = !Metrics.IsCompact;
        float y = (h - titleHeight - (description ? bodyHeight : 0)) / 2;
        HubDrawing.Text(g, Module.Name, title, text, new(x, y, available, titleHeight));
        if (description) HubDrawing.Text(g, _liveText ?? Module.Description, body, muted, new(x, y + titleHeight, available, bodyHeight));
        float right = w - pad - (active ? 22 : 0);
        if (!IsSettings) HubDrawing.Text(g, "v" + Module.Version, small, muted, new(right - version, 0, version, h), alignment: StringAlignment.Far);
        if (active) HubDrawing.Icon(g, HubIcon.Arrow, new(w - pad - 16, (h - 16) / 2, 16, 16), contrast ? text : VisualProfile.Ink(Palette), 1.6f);
        if (Focused)
        {
            using var focus = new Pen(contrast ? SystemColors.Highlight : VisualProfile.Ink(Palette), 2);
            g.DrawPath(focus, shape);
        }
    }

    /// <summary>SET-R11: the editorial row – glyph, name and description slightly larger than in SET-02.</summary>
    internal static float EditorialIcon(HomeCardMetrics metrics) => 28 + 4 * metrics.Tier;
    internal static float EditorialTitle(HomeCardMetrics metrics) => 17 + 2 * metrics.Tier;
    internal static float EditorialBody(HomeCardMetrics metrics) => 14 + metrics.Tier;

    internal static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100,
        (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);
}
