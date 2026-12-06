using System.Drawing.Drawing2D;
using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

/// <summary>
/// Compact home card of a registered module (RH-066 RN-03): the module's existing Hero artwork in a framed area at the
/// top, its name, short description, version from <see cref="ModuleInfo.Version"/> and a quiet open arrow. The whole
/// card is one named push button: a click, Enter or Space opens the module through the Shell navigation.
/// </summary>
public sealed class ModuleCard : HubButton
{
    internal const float Radius = 8, ArtRatio = .62f, ArtMin = 86;
    /// <summary>Adaptive tier of the home (0 compact … 1 large, above 1 only on very large logical areas).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal float Tier { get; set { if (field == value) return; field = value; Invalidate(); } }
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
    internal int HeightForWidth(int width) => MeasureHeight(Module.Name, Module.Description, width, DpiScale, Metrics);

    internal static int MeasureHeight(string name, string description, int width, float scale, CardMetrics m)
    {
        float w = width / scale, text = Math.Max(60, w - m.Pad * 2 - 4);
        using var title = HubDrawing.Font(m.Name, FontStyle.Bold); using var body = HubDrawing.Font(m.Body);
        float titleHeight = Measure(name, title, text, 1), bodyHeight = Measure(description, body, text, 2);
        return (int)Math.Ceiling((m.Pad + m.ArtHeight(w) + m.TextGap + titleHeight + 3 + bodyHeight + m.TextGap + m.Footer + m.Pad) * scale);
    }

    /// <summary>Measured height of at most <paramref name="lines"/> wrapped lines.</summary>
    private static float Measure(string text, Font font, float width, int lines)
    {
        float height = MeasureGraphics.MeasureString(text, font, (int)width).Height;
        return Math.Min(height, font.GetHeight(MeasureGraphics) * lines + 1);
    }
    private static readonly Graphics MeasureGraphics = Graphics.FromImage(new Bitmap(1, 1));

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        g.Clear(contrast ? SystemColors.Window : BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(DpiScale, DpiScale);
        float w = Width / DpiScale, h = Height / DpiScale;
        CardMetrics m = Metrics;
        float Pad = m.Pad, TextGap = m.TextGap, Footer = m.Footer;
        bool focus = Focused, active = Hovered || focus;
        Color ink = contrast ? SystemColors.WindowText : VisualProfile.Ink(Palette);
        Color text = contrast ? SystemColors.WindowText : Palette.Text, muted = contrast ? SystemColors.WindowText : Palette.Muted;
        using var shape = HubDrawing.Rounded(new(1, 1, w - 2, h - 2), Radius);
        using (var fill = new SolidBrush(contrast ? SystemColors.Window : VisualProfile.Surface(Palette, Hovered, Pressed)))
            g.FillPath(fill, shape);

        // Framed artwork area with a faint tint of the module accent; the artwork keeps its aspect ratio.
        var art = new RectangleF(Pad, Pad, w - Pad * 2, m.ArtHeight(w));
        using (var frame = HubDrawing.Rounded(art, Radius - 2))
        {
            if (!contrast)
            {
                using var tint = new SolidBrush(Color.FromArgb(Palette.IsDark ? Hovered ? 22 : 13 : Hovered ? 26 : 16, VisualProfile.Accent));
                g.FillPath(tint, frame);
            }
            var clip = g.Save();
            g.SetClip(frame, CombineMode.Intersect);
            ModuleIllustration.DrawFitted(g, RectangleF.Inflate(art, -10, -8), VisualProfile, Palette, active);
            g.Restore(clip);
        }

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
