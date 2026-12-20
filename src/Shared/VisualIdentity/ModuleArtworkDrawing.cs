using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace RadimHub.VisualIdentity;

internal enum ArtworkMode { Hero, Background, Compact }

internal static class ModuleArtworkDrawing
{
    /// <summary>Below this many device pixels a compact mark uses its small variant with heavier strokes (SET-R17).</summary>
    internal const float SmallMark = 24;
    /// <summary>The Hero frame shared by every SET-R17 motif (x −6…46, y 0…40) and the Compact square.</summary>
    internal static readonly RectangleF HeroFrame = new(-6, 0, 52, 40), CompactFrame = new(0, 0, 40, 40);
    /// <summary>The whole opaque Hero is laid over a workspace at this opacity, so its layers never show through.</summary>
    internal const float BackgroundOpacity = .16f;

    // Decorative artwork has no child controls, hit targets, tasks or animation timers.
    public static void DrawIllustration(Graphics g, RectangleF bounds, ModuleMotif motif, Color ink, bool emphasized)
        => Draw(g, bounds, motif, ink, ink, ArtworkMode.Hero, emphasized);

    /// <summary>
    /// The module artwork. The SET-R17 motifs take their fixed colours from <see cref="ArtworkPalette"/> by the theme of
    /// <paramref name="ink"/>; hover and focus belong to the caller's surface, so <paramref name="emphasized"/> only
    /// affects the neutral motif of unknown modules.
    /// </summary>
    public static void Draw(Graphics g, RectangleF bounds, ModuleMotif motif, Color ink, Color accent, ArtworkMode mode, bool emphasized = false)
    {
        if (motif == ModuleMotif.Compass)
            CompassArtwork.Draw(g, bounds, CompassGeometry.Default, mode, ink, accent, emphasized);
        else if (motif != ModuleMotif.Workspace)
            Paint(g, bounds, mode, ArtworkPalette.For(motif, ArtworkPalette.IsDarkInk(ink)), (graphics, variant, p) => Motif(graphics, motif, variant, p));
        else if (mode == ArtworkMode.Compact) DrawCompact(g, bounds, motif, ink, accent);
        else if (mode == ArtworkMode.Background)
        {
            var state = g.Save();
            try { g.SetClip(bounds, CombineMode.Intersect); DrawLarge(g, bounds, motif, ink, 64); }
            finally { g.Restore(state); }
        }
        else DrawLarge(g, bounds, motif, ink, emphasized ? 210 : 140);
    }

    /// <summary>The high-contrast compact mark (<c>*-mono.svg</c>) in the system colours; the neutral motif has none.</summary>
    public static void DrawMono(Graphics g, RectangleF bounds, ModuleMotif motif, Color fore, Color back)
    {
        ArtworkPalette palette = ArtworkPalette.Monochrome(fore, back);
        if (motif == ModuleMotif.Compass)
            Paint(g, bounds, ArtworkMode.Compact, palette, (graphics, variant, p) => CompassArtwork.Paint(graphics, CompassGeometry.Default, variant, p));
        else if (motif != ModuleMotif.Workspace)
            Paint(g, bounds, ArtworkMode.Compact, palette, (graphics, variant, p) => Motif(graphics, motif, variant, p));
    }

    private static void Motif(Graphics g, ModuleMotif motif, ArtworkVariant variant, ArtworkPalette p)
    {
        switch (motif)
        {
            case ModuleMotif.ImageLayers: PrismArtwork.Paint(g, variant, p); break;
            case ModuleMotif.XmlDocument: XmlDocumentArtwork.Paint(g, variant, p); break;
            case ModuleMotif.DeskCalendar: CalendarArtwork.Paint(g, variant, p); break;
            case ModuleMotif.MindMap:
                using (var edge = new Pen(p.Line, variant == ArtworkVariant.Small ? 3 : 2))
                using (var fill = new LinearGradientBrush(new Rectangle(0,0,40,40), p.Body1, p.Body2, 65f))
                using (var key = new SolidBrush(p.Key1))
                {
                    float reach = variant == ArtworkVariant.Hero ? 19 : 14;
                    foreach (int i in new[] { -1, 1 })
                    foreach (int j in new[] { -1, 1 })
                    {
                        float x = 20 + i * reach, y = 20 + j * 12;
                        g.DrawBezier(edge, 20,20,x,20,20,y,x,y);
                        g.FillEllipse(fill,x-4,y-4,8,8);
                        g.DrawEllipse(edge,x-4,y-4,8,8);
                    }
                    g.FillEllipse(key,13,13,14,14);
                    g.DrawEllipse(edge,13,13,14,14);
                }
                break;
            case ModuleMotif.Notebook: MemoirArtwork.Paint(g, variant, p); break;
            case ModuleMotif.Gear: GearArtwork.Paint(g, variant, p); break;
            case ModuleMotif.Singularity: SingularityArtwork.Paint(g, variant, p); break;
        }
    }

    /// <summary>
    /// Projects one motif into <paramref name="bounds"/>: the frame scales uniformly and is centred, Compact switches to
    /// the small variant below <see cref="SmallMark"/> device pixels (including the caller's transform), and Background
    /// is the opaque Hero rendered in device pixels and laid over at <see cref="BackgroundOpacity"/>.
    /// </summary>
    internal static void Paint(Graphics g, RectangleF bounds, ArtworkMode mode, ArtworkPalette palette,
        Action<Graphics, ArtworkVariant, ArtworkPalette> draw)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        (float sx, float sy) = DeviceScale(g);
        if (mode == ArtworkMode.Background) { Background(g, bounds, sx, sy, palette, draw); return; }
        ArtworkVariant variant = mode == ArtworkMode.Hero ? ArtworkVariant.Hero
            : Math.Min(bounds.Width * sx, bounds.Height * sy) < SmallMark ? ArtworkVariant.Small : ArtworkVariant.Compact;
        Project(g, bounds, variant, palette, draw);
    }

    private static void Project(Graphics g, RectangleF bounds, ArtworkVariant variant, ArtworkPalette palette,
        Action<Graphics, ArtworkVariant, ArtworkPalette> draw)
    {
        RectangleF frame = variant == ArtworkVariant.Hero ? HeroFrame : CompactFrame;
        float scale = Math.Min(bounds.Width / frame.Width, bounds.Height / frame.Height);
        if (scale <= 0) return;
        GraphicsState state = g.Save();
        try
        {
            g.SetClip(bounds, CombineMode.Intersect);
            g.TranslateTransform(bounds.X + (bounds.Width - frame.Width * scale) / 2 - frame.X * scale,
                bounds.Y + (bounds.Height - frame.Height * scale) / 2 - frame.Y * scale);
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            draw(g, variant, palette);
        }
        finally { g.Restore(state); }
    }

    private static void Background(Graphics g, RectangleF bounds, float sx, float sy, ArtworkPalette palette,
        Action<Graphics, ArtworkVariant, ArtworkPalette> draw)
    {
        // Device pixels of the bounds; a very large workspace is rendered coarser rather than with a huge bitmap.
        float limit = Math.Min(1, 4096 / Math.Max(bounds.Width * sx, bounds.Height * sy));
        int width = Math.Max(1, (int)Math.Ceiling(bounds.Width * sx * limit)), height = Math.Max(1, (int)Math.Ceiling(bounds.Height * sy * limit));
        using var image = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (Graphics canvas = Graphics.FromImage(image))
        {
            canvas.Clear(Color.Transparent);
            canvas.ScaleTransform(width / bounds.Width, height / bounds.Height);
            Project(canvas, new RectangleF(0, 0, bounds.Width, bounds.Height), ArtworkVariant.Hero, palette, draw);
        }
        using var attributes = new ImageAttributes();
        attributes.SetColorMatrix(new ColorMatrix { Matrix33 = BackgroundOpacity });
        GraphicsState state = g.Save();
        try
        {
            g.SetClip(bounds, CombineMode.Intersect);
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(image, [new PointF(bounds.X, bounds.Y), new PointF(bounds.Right, bounds.Y), new PointF(bounds.X, bounds.Bottom)],
                new RectangleF(0, 0, width, height), GraphicsUnit.Pixel, attributes);
        }
        finally { g.Restore(state); }
    }

    private static (float X, float Y) DeviceScale(Graphics g)
    {
        using Matrix transform = g.Transform;
        float[] m = transform.Elements;
        return (Math.Max(MathF.Sqrt(m[0] * m[0] + m[1] * m[1]), 1e-3f), Math.Max(MathF.Sqrt(m[2] * m[2] + m[3] * m[3]), 1e-3f));
    }

    private static void DrawLarge(Graphics g, RectangleF bounds, ModuleMotif motif, Color ink, int opacity)
    {
        var state = g.Save();
        try
        {
            g.TranslateTransform(bounds.X, bounds.Y); g.ScaleTransform(bounds.Width / 224, bounds.Height / 144);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Workspace(g, ink, opacity);
        }
        finally { g.Restore(state); }
    }
    private static Pen Stroke(Color ink, int opacity, float width = 1.5f) =>
        new(Color.FromArgb(opacity, ink), width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
    private static void Node(Graphics g, RectangleF rect, Color ink, int opacity, bool center)
    {
        using var path = Rounded(rect, center ? 10 : 7);
        using var fill = new SolidBrush(Color.FromArgb(center ? opacity / 4 : opacity / 12, ink));
        using var border = Stroke(ink, center ? opacity : opacity * 3 / 4);
        g.FillPath(fill, path); g.DrawPath(border, path);
        if (center) HubDetail(g, new(rect.X + 10, rect.Y + 10, 20, 20), Color.FromArgb(opacity, ink));
        else
        {
            using var line = Stroke(ink, opacity / 2, 1.2f);
            g.DrawLine(line, rect.X + 8, rect.Y + 10, rect.Right - 8, rect.Y + 10);
            g.DrawLine(line, rect.X + 8, rect.Y + 16, rect.Right - 12, rect.Y + 16);
        }
    }
    private static void Workspace(Graphics g, Color ink, int opacity)
    {
        using var orbit = Stroke(ink, opacity / 4, 1);
        g.DrawEllipse(orbit, 44, 3, 145, 138);
        Node(g, new(56, 27, 48, 38), ink, opacity / 2, false);
        Node(g, new(122, 27, 48, 38), ink, opacity / 2, false);
        Node(g, new(56, 83, 48, 38), ink, opacity / 2, false);
        Node(g, new(122, 83, 48, 38), ink, opacity, true);
    }
    // The compact mark. The SET-R17 motifs project their Compact drawing; the neutral motif of unknown modules keeps its
    // tiles in a 40-unit square that scales uniformly and stays inside its bounds at every supported DPI.
    public static void DrawCompact(Graphics g, RectangleF bounds, ModuleMotif motif, Color ink, Color accent)
    {
        if (motif != ModuleMotif.Workspace)
        {
            Draw(g, bounds, motif, ink, accent, ArtworkMode.Compact);
            return;
        }
        float scale = Math.Min(bounds.Width, bounds.Height) / 40;
        if (scale <= 0) return;
        var state = g.Save();
        try
        {
            g.TranslateTransform(bounds.X + (bounds.Width - 40 * scale) / 2, bounds.Y + (bounds.Height - 40 * scale) / 2);
            g.ScaleTransform(scale, scale); g.SmoothingMode = SmoothingMode.AntiAlias;
            using var line = Stroke(ink, 255, 1.8f);
            using var fill = new SolidBrush(accent);
            g.DrawLine(line, 11, 11, 29, 11); g.DrawLine(line, 11, 11, 11, 29); g.DrawLine(line, 11, 29, 29, 29);
            foreach (PointF point in new PointF[] { new(6, 6), new(24, 6), new(6, 24), new(24, 24) })
            {
                using var tile = Rounded(new(point.X, point.Y, 10, 10), 2.5f);
                g.FillPath(fill, tile); g.DrawPath(line, tile);
            }
        }
        finally { g.Restore(state); }
    }
    private static GraphicsPath Rounded(RectangleF rect, float radius)
    {
        var path = new GraphicsPath(); float diameter = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure(); return path;
    }
    private static void HubDetail(Graphics g, RectangleF bounds, Color ink)
    {
        var state = g.Save();
        try
        {
            g.TranslateTransform(bounds.X, bounds.Y); g.ScaleTransform(bounds.Width / 24, bounds.Height / 24);
            using var pen = Stroke(ink, ink.A, 1.7f); using var brush = new SolidBrush(ink);
            g.DrawLine(pen, 7, 7, 17, 7); g.DrawLine(pen, 7, 7, 7, 17); g.DrawLine(pen, 7, 17, 17, 17);
            g.FillRectangle(brush, 3, 3, 7, 7); g.FillRectangle(brush, 14, 3, 7, 7);
            g.FillRectangle(brush, 3, 14, 7, 7); g.FillRectangle(brush, 14, 14, 7, 7);
        }
        finally { g.Restore(state); }
    }
}
