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
    Dock,
    Line
}

internal sealed record HomeCardMetrics(HomeCards Options, CardPresentation Presentation)
{
    internal float Tier => (int)Options.Size / 2f;
    internal bool IsCompact => Options.Style == HomeCardStyle.Compact;
    internal bool DockItem => Presentation == CardPresentation.Dock;
    internal bool Full => Presentation == CardPresentation.Card && !IsCompact;
    internal float TitleSize => (DockItem ? 14 : Full ? 18 : 16) + 3 * Tier;
    internal float Pad => ModuleLayoutTokens.NavigationPadding + 4 * Tier;

    internal int Height(float scale)
    {
        float height = DockItem ? (56 + 12 * Tier) - (IsCompact ? 10 : 0)
            : IsCompact ? 58 + 18 * Tier : Full ? 104 + 28 * Tier : 76 + 20 * Tier;
        return (int)Math.Ceiling(height * scale);
    }

    internal int DockWidth(string title, float scale, bool live = false)
    {
        using var font = HubDrawing.Font(TitleSize, FontStyle.Bold);
        float name = ModuleCard.MeasureGraphics.MeasureString(title, font).Width;
        if (live) name = Math.Max(name, 138);
        return (int)Math.Ceiling((Pad * 2 + name + (IsCompact ? 44 : 68)) * scale);
    }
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

    private Bitmap? _rasterSource, _rasterScaled;
    private (Size Size, bool Dark) _rasterKey;
    /// <summary>Settings and modules with raster artwork (Memoir) draw an image instead of the vector Hero motif.</summary>
    private bool HasRaster => IsSettings || ModuleArtworkImage.Has(Module.Id);
    /// <summary>
    /// The raster artwork rendered once per device size and theme, so hover repaints do not resample the source.
    /// </summary>
    private Bitmap RasterSource => _rasterSource ??= IsSettings ? BrandingAssets.CreateSettingsArtwork() : ModuleArtworkImage.CreateSource(Module.Id)!;
    private Bitmap RasterArtwork(SizeF logical)
    {
        var size = new Size(Math.Max(1, (int)Math.Round(logical.Width * DpiScale)), Math.Max(1, (int)Math.Round(logical.Height * DpiScale)));
        bool dark = Palette.IsDark;
        if (_rasterScaled is not null && _rasterKey == (size, dark)) return _rasterScaled;
        _rasterScaled?.Dispose();
        _rasterKey = (size, dark);
        return _rasterScaled = ModuleArtworkImage.Render(RasterSource, size, dark);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _rasterScaled?.Dispose(); _rasterSource?.Dispose(); _rasterScaled = _rasterSource = null; }
        base.Dispose(disposing);
    }

    internal int HeightForWidth(int width) => Metrics.Height(DpiScale);
    internal int DockWidth() => Metrics.DockWidth(Module.Name, DpiScale, _liveText is not null);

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
            if (HasRaster)
            {
                // The source artwork has a wide transparent margin, so it fills the art box slightly beyond the square fit.
                RectangleF target = ModuleArtworkImage.Target(art, RasterSource.Size);
                g.DrawImage(RasterArtwork(target.Size), target);
            }
            else ModuleIllustration.DrawFitted(g, art, VisualProfile, Palette, active);
            float opacity = (watermark ? .38f : 1f) * (1 - Metrics.Options.Transparency / 100f);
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

    private static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100,
        (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);
}
