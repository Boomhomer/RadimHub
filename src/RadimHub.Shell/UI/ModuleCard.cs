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
    internal const float Pad = 12, Radius = 8, ArtRatio = .62f, ArtMin = 86, ArtMax = 150, NameSize = 17, BodySize = 13,
        FooterSize = 12, Footer = 20, TextGap = 12;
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
    internal int HeightForWidth(int width) => MeasureHeight(Module.Name, Module.Description, width, DpiScale);

    /// <summary>Logical height of the artwork area for a logical card width.</summary>
    internal static float ArtHeight(float width) => Math.Clamp((width - Pad * 2) * ArtRatio, ArtMin, ArtMax);

    internal static int MeasureHeight(string name, string description, int width, float scale)
    {
        float w = width / scale, text = Math.Max(60, w - Pad * 2 - 4);
        using var title = HubDrawing.Font(NameSize, FontStyle.Bold); using var body = HubDrawing.Font(BodySize);
        float titleHeight = Measure(name, title, text, 1), bodyHeight = Measure(description, body, text, 2);
        return (int)Math.Ceiling((Pad + ArtHeight(w) + TextGap + titleHeight + 3 + bodyHeight + TextGap + Footer + Pad) * scale);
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
        bool focus = Focused, active = Hovered || focus;
        Color ink = contrast ? SystemColors.WindowText : VisualProfile.Ink(Palette);
        Color text = contrast ? SystemColors.WindowText : Palette.Text, muted = contrast ? SystemColors.WindowText : Palette.Muted;
        using var shape = HubDrawing.Rounded(new(1, 1, w - 2, h - 2), Radius);
        using (var fill = new SolidBrush(contrast ? SystemColors.Window : VisualProfile.Surface(Palette, Hovered, Pressed)))
            g.FillPath(fill, shape);

        // Framed artwork area with a faint tint of the module accent; the artwork keeps its aspect ratio.
        var art = new RectangleF(Pad, Pad, w - Pad * 2, ArtHeight(w));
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
        using var title = HubDrawing.Font(NameSize, FontStyle.Bold); using var body = HubDrawing.Font(BodySize);
        using var small = HubDrawing.Font(FooterSize);
        float titleHeight = Measure(Module.Name, title, width, 1);
        HubDrawing.Text(g, Module.Name, title, text, new(x, y, width, titleHeight));
        y += titleHeight + 3;
        float footerTop = h - Pad - Footer;
        HubDrawing.Text(g, Module.Description, body, muted, new(x, y, width, Math.Max(0, Math.Min(Measure(Module.Description, body, width, 2), footerTop - TextGap - y))),
            wrap: true, top: true);
        HubDrawing.Text(g, "v" + Module.Version, small, muted, new(x, footerTop, width - 30, Footer));
        HubDrawing.Icon(g, HubIcon.Arrow, new(w - Pad - 20 + (active ? 2 : 0), footerTop + 1, 18, 18), ink, 1.6f);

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
