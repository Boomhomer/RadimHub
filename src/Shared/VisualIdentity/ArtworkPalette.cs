using System.Drawing.Drawing2D;

namespace RadimHub.VisualIdentity;

/// <summary>
/// SET-R17 (variant B): the fixed, opaque colours of one motif in one theme. Line draws contours, Body1 → Body2 and
/// Key1 → Key2 are the gradients of the body and of the brightest element, Back and BackLine the rear surfaces and
/// their connectors, Recess the recessed places, Soft the outline of the middle frame of Prism and OnKey the lines on
/// the note of Memoir. The colours do not depend on the drawing surface.
/// </summary>
internal sealed record ArtworkPalette(Color Line, Color Body1, Color Body2, Color Key1, Color Key2, Color Back,
    Color BackLine, Color Recess, Color Soft, Color OnKey)
{
    /// <summary>Prism: the middle frame and the rear mountain.</summary>
    public Color Mid { get; init; }
    public Color Ridge { get; init; }
    /// <summary>Settings: the hole of the small rear gear.</summary>
    public Color Hole { get; init; }
    /// <summary>Calendar: the grid cells (the recess in colour, the foreground in high contrast).</summary>
    public Color Cell { get; init; }
    /// <summary>Mastermind: optional chip glow in dark colour mode (empty in Light and Mono).</summary>
    public Color Glow { get; init; }
    public bool Dark { get; init; }
    public bool Mono { get; init; }

    // Theme of the surface the caller draws on: identities give a light ink on dark surfaces and a dark ink on light ones.
    public static bool IsDarkInk(Color ink) => ink.GetBrightness() > .5f;

    public static ArtworkPalette For(ModuleMotif motif, bool dark) => (motif, dark) switch
    {
        (ModuleMotif.Compass, true) => Make(true, 0x70DDD0, 0x148E87, 0x0E5C61, 0x58D2C5, 0x21B7AA, 0x194757, 0x448086, 0x18374B, 0x4E9798, 0x0F3039),
        (ModuleMotif.Compass, false) => Make(false, 0x086D65, 0xCEEFEC, 0x8CDAD3, 0x21B7AA, 0x0E8D84, 0xD3F1EE, 0x7AAEB0, 0xFFFFFF, 0x66A4A0, 0xFFFFFF),
        (ModuleMotif.ImageLayers, true) => Make(true, 0xBEBEFF, 0x6563C3, 0x3C3C83, 0xAFAFFD, 0x8B8CF8, 0x333D6A, 0x6A719E, 0x263255, 0x7F83B5, 0x222847)
            with { Mid = Rgb(0x383C79), Ridge = Rgb(0x6060B8) },
        (ModuleMotif.ImageLayers, false) => Make(false, 0x524BAE, 0xE5E6FD, 0xC3C3FB, 0x8B8CF8, 0x605BC0, 0xE8E8FE, 0x9F9ED4, 0xFFFFFF, 0x948FCD, 0xFFFFFF)
            with { Mid = Rgb(0xD2D2FC), Ridge = Rgb(0x9B99E0) },
        (ModuleMotif.XmlDocument, true) => Make(true, 0xFCD34D, 0xC16E0E, 0x78411D, 0xFAC339, 0xF59E0B, 0x4C4131, 0x8A7C45, 0x343436, 0xA59047, 0x352B1C),
        (ModuleMotif.XmlDocument, false) => Make(false, 0x92400E, 0xFDEAC9, 0xFACD80, 0xF59E0B, 0xC4660A, 0xFDECCE, 0xBF9884, 0xFFFFFF, 0xBB896A, 0xFFFFFF),
        (ModuleMotif.DeskCalendar, true) => Make(true, 0xF9C6EA, 0xB93D9B, 0x711E6A, 0xF6AAE0, 0xEE6AC8, 0x4B355E, 0x887594, 0x332D4F, 0xA388A8, 0x34223E),
        (ModuleMotif.DeskCalendar, false) => Make(false, 0x87156C, 0xFBDEF3, 0xF6B2E2, 0xEE6AC8, 0xBA2F96, 0xFCE1F4, 0xBA82B3, 0xFFFFFF, 0xB56EA4, 0xFFFFFF),
        (ModuleMotif.MindMap, true) => Make(true, 0x7CC8FF, 0x1E6FE0, 0x0B2F7A, 0x2EC5FF, 0x1B6BFF, 0x14244A, 0x3A62A8, 0x060B1E, 0x3A62A8, 0xE8F6FF)
            with { Glow = Rgb(0x2EC5FF) },
        (ModuleMotif.MindMap, false) => Make(false, 0x0B3D91, 0xE3F1FF, 0x9CCBFF, 0x36B6FF, 0x1C5FE0, 0xDCEBFF, 0x8FB3E6, 0xFFFFFF, 0x8FB3E6, 0xFFFFFF),
        (ModuleMotif.Notebook, true) => Make(true, 0xC9F08F, 0x6A9A2D, 0x3A5922, 0xBBE97A, 0x9BD94A, 0x374F40, 0x708A66, 0x283C3F, 0x85A270, 0x253628),
        (ModuleMotif.Notebook, false) => Make(false, 0x3F6410, 0xE9F7D7, 0xCBEBA1, 0x9BD94A, 0x629220, 0xEBF7DB, 0x96AA85, 0xFFFFFF, 0x889F6B, 0xFFFFFF),
        (ModuleMotif.Gear, true) => Make(true, 0x8FDDF5, 0x2581A9, 0x175577, 0x75CCEA, 0x38A6D0, 0x1F4360, 0x538099, 0x1B3550, 0x6197AF, 0x132D40)
            with { Hole = Rgb(0x17243D) },
        (ModuleMotif.Gear, false) => Make(false, 0x125C7C, 0xD3EBF5, 0x98D1E7, 0x38A6D0, 0x1F80A8, 0xD7EDF6, 0x7FA6BB, 0xFFFFFF, 0x6C9AAE, 0xFFFFFF)
            with { Hole = Rgb(0xECF0FA) },
        (ModuleMotif.Singularity, true) => Make(true, 0xFFA8A8, 0xB83B3B, 0x6E1F27, 0xFF8585, 0xE85D5D, 0x4A262E, 0x8F535C, 0x2F1B22, 0xA86870, 0xFFF2F2)
            with { Glow = Rgb(0xFF6B6B) },
        (ModuleMotif.Singularity, false) => Make(false, 0x8F1D1D, 0xFCDADA, 0xF4A8A8, 0xE85D5D, 0xB82E2E, 0xFDE4E4, 0xC47E7E, 0xFFFFFF, 0xB86E6E, 0xFFFFFF),
        (ModuleMotif.Postcard, true) => Make(true, 0xFFC2AE, 0xB9523A, 0x6E2F2C, 0xFFB39B, 0xE9795D, 0x4A3542, 0x94757B, 0x33293F, 0xAB8582, 0x381E22),
        (ModuleMotif.Postcard, false) => Make(false, 0x8F3520, 0xFCE5DD, 0xF7C1B0, 0xE9795D, 0xBD4B31, 0xFDE9E2, 0xC2998D, 0xFFFFFF, 0xBD8777, 0xFFFFFF),
        (ModuleMotif.Scribe, true) => Make(true, 0xE3C8FF, 0x7E4CB8, 0x432A6B, 0xCDA3F9, 0xB57CF2, 0x332F55, 0x7F68A8, 0x282845, 0x9A80C4, 0x24183A),
        (ModuleMotif.Scribe, false) => Make(false, 0x5B2596, 0xF1E6FC, 0xD3B5F3, 0xB57CF2, 0x7A35C2, 0xF4ECFC, 0xAF95CB, 0xFFFFFF, 0xA081C4, 0xFFFFFF),
        (ModuleMotif.CookingPot, true) => Make(true, 0xA8F0BC, 0x2E9A53, 0x195735, 0x82EB9F, 0x46CF74, 0x1E4A3C, 0x528D70, 0x173B34, 0x519A73, 0x10331C)
            with { Glow = Rgb(0x46CF74) },
        (ModuleMotif.CookingPot, false) => Make(false, 0x14602B, 0xD9F6DF, 0x9FE0AE, 0x46CF74, 0x1F8A3B, 0xE2F8E7, 0x8AB996, 0xFFFFFF, 0x70AE80, 0xFFFFFF),
        (ModuleMotif.Crate, true) => Make(true, 0xFFF3A0, 0xA39217, 0x5A5216, 0xFFF06B, 0xE3CF1F, 0x3F4230, 0x87855A, 0x2C2F2A, 0xA19D5F, 0x302C08)
            with { Glow = Rgb(0xE3CF1F) },
        (ModuleMotif.Crate, false) => Make(false, 0x5C5305, 0xFBF6CC, 0xEFE383, 0xF2DF35, 0xC2AE0C, 0xFBF7D6, 0xB3AA6B, 0xFFFFFF, 0xA39A52, 0xFFFFFF),
        (ModuleMotif.Arcade, true) => Make(true, 0xFFBB9E, 0xC94B22, 0x732818, 0xFF8B5E, 0xFF6B35, 0x452A34, 0x8F5E5B, 0x2B1E30, 0xB07368, 0x2C140A)
            with { Glow = Rgb(0xFF7043) },
        (ModuleMotif.Arcade, false) => Make(false, 0xA3310C, 0xFFE6DC, 0xFBBDA6, 0xFF7043, 0xD64816, 0xFFF0EA, 0xCC9180, 0xFFFFFF, 0xC47E6A, 0xFFFFFF),
        _ => throw new ArgumentOutOfRangeException(nameof(motif), motif, "The motif has no SET-R17 palette.")
    };

    /// <summary>High contrast (<c>*-mono.svg</c>): contours and the brightest element in the foreground, surfaces in the background.</summary>
    public static ArtworkPalette Monochrome(Color fore, Color back) =>
        new(fore, back, back, fore, fore, back, fore, back, fore, back)
        { Mid = back, Ridge = back, Hole = back, Cell = fore, Mono = true, Dark = IsDarkInk(fore) };

    private static ArtworkPalette Make(bool dark, params int[] v) =>
        new(Rgb(v[0]), Rgb(v[1]), Rgb(v[2]), Rgb(v[3]), Rgb(v[4]), Rgb(v[5]), Rgb(v[6]), Rgb(v[7]), Rgb(v[8]), Rgb(v[9]))
        { Dark = dark, Cell = Rgb(v[7]), Mid = Rgb(v[5]), Ridge = Rgb(v[2]), Hole = Rgb(v[7]) };

    private static Color Rgb(int rgb) => Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
}

/// <summary>The three drawings of one motif: Hero (52 × 40 frame), Compact and its small variant (40 × 40).</summary>
internal enum ArtworkVariant { Hero, Compact, Small }

/// <summary>Shared painting primitives of the SET-R17 motifs: round pens, opaque fills and the two gradients.</summary>
internal static class ArtworkInk
{
    public static Pen Pen(Color color, float width) =>
        new(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

    public static void Stroke(Graphics g, GraphicsPath path, Color color, float width)
    {
        using Pen pen = Pen(color, width);
        g.DrawPath(pen, path);
    }

    public static void Line(Graphics g, Color color, float width, params PointF[] points)
    {
        using Pen pen = Pen(color, width);
        if (points.Length == 2) g.DrawLine(pen, points[0], points[1]); else g.DrawLines(pen, points);
    }

    public static void Fill(Graphics g, GraphicsPath path, Color color)
    {
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    /// <summary>
    /// A gradient from the top left corner of the element towards 35 % of its width at its bottom. GDI+ repeats a
    /// gradient at its edge, so the brush mirrors and spans one unit more than the element.
    /// </summary>
    public static void Gradient(Graphics g, GraphicsPath path, Color from, Color to)
    {
        if (from.ToArgb() == to.ToArgb()) { Fill(g, path, from); return; }
        RectangleF b = RectangleF.Inflate(path.GetBounds(), .5f, .5f);
        using var brush = new LinearGradientBrush(new PointF(b.X, b.Y), new PointF(b.X + b.Width * .35f, b.Bottom), from, to)
        { WrapMode = WrapMode.TileFlipXY };
        g.FillPath(brush, path);
    }

    public static void Body(Graphics g, GraphicsPath path, ArtworkPalette p) => Gradient(g, path, p.Body1, p.Body2);
    public static void Key(Graphics g, GraphicsPath path, ArtworkPalette p) => Gradient(g, path, p.Key1, p.Key2);

    /// <summary>A small connector: a polyline of the rear layer ending in a filled dot.</summary>
    public static void Connector(Graphics g, ArtworkPalette p, PointF dot, params PointF[] points)
    {
        Line(g, p.BackLine, .8f, points);
        using var path = Shape.Circle(dot.X, dot.Y, 1.1f);
        Fill(g, path, p.BackLine);
    }

    /// <summary>Runs <paramref name="draw"/> rotated by <paramref name="degrees"/> around a point, as <c>rotate(a x y)</c>.</summary>
    public static void Rotated(Graphics g, float degrees, float x, float y, Action draw)
    {
        GraphicsState state = g.Save();
        try { g.TranslateTransform(x, y); g.RotateTransform(degrees); g.TranslateTransform(-x, -y); draw(); }
        finally { g.Restore(state); }
    }
}

/// <summary>A small path builder for the transcribed geometry: absolute moves, lines, circular arcs and rounded shapes.</summary>
internal sealed class Shape : IDisposable
{
    private readonly GraphicsPath _path = new();
    private PointF _at, _start;

    public static implicit operator GraphicsPath(Shape shape) => shape._path;
    public GraphicsPath Path => _path;
    public void Dispose() => _path.Dispose();

    public Shape M(float x, float y) { _path.StartFigure(); _at = _start = new(x, y); return this; }
    public Shape L(float x, float y) { _path.AddLine(_at, new PointF(x, y)); _at = new(x, y); return this; }
    public Shape H(float x) => L(x, _at.Y);
    public Shape V(float y) => L(_at.X, y);
    public Shape C(float x1, float y1, float x2, float y2, float x, float y)
    {
        _path.AddBezier(_at, new PointF(x1, y1), new PointF(x2, y2), new PointF(x, y));
        _at = new(x, y);
        return this;
    }
    public Shape Z() { _path.CloseFigure(); _at = _start; return this; }

    /// <summary>A circular arc of the smaller sweep to (x, y), as SVG <c>A r r 0 0 sweep x y</c>.</summary>
    public Shape A(float r, bool sweep, float x, float y)
    {
        float hx = (_at.X - x) / 2, hy = (_at.Y - y) / 2, half = MathF.Sqrt(hx * hx + hy * hy);
        if (half < 1e-4f) return this;
        r = Math.Max(r, half);
        float k = MathF.Sqrt(Math.Max(0, r * r - half * half)) / half * (sweep ? 1 : -1);
        float cx = (_at.X + x) / 2 + k * hy, cy = (_at.Y + y) / 2 - k * hx;
        float start = Degrees(_at.Y - cy, _at.X - cx), end = Degrees(y - cy, x - cx);
        float angle = end - start;
        if (sweep) { while (angle <= 0) angle += 360; } else { while (angle >= 0) angle -= 360; }
        _path.AddArc(cx - r, cy - r, 2 * r, 2 * r, start, angle);
        _at = new(x, y);
        return this;
    }

    public static Shape Polygon(params PointF[] points)
    {
        var shape = new Shape();
        shape._path.AddPolygon(points);
        return shape;
    }

    public static Shape Circle(float cx, float cy, float r)
    {
        var shape = new Shape();
        shape._path.AddEllipse(cx - r, cy - r, 2 * r, 2 * r);
        return shape;
    }

    public static Shape Rect(float x, float y, float w, float h, float r)
    {
        var shape = new Shape();
        float d = Math.Min(2 * r, Math.Min(w, h));
        GraphicsPath p = shape._path;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return shape;
    }

    /// <summary>A gear of eight trapezoid teeth between the root and the tip radius (Settings).</summary>
    public static Shape Gear(float cx, float cy, float root, float tip)
    {
        var points = new List<PointF>();
        for (int i = 0; i < 8; i++)
            foreach ((float offset, float radius) in new[] { (-16.67f, root), (-10.35f, tip), (10.35f, tip), (16.67f, root) })
            {
                double a = (i * 45 + offset) * Math.PI / 180;
                points.Add(new(cx + radius * (float)Math.Sin(a), cy - radius * (float)Math.Cos(a)));
            }
        return Polygon([.. points]);
    }

    private static float Degrees(float y, float x) => MathF.Atan2(y, x) * 180 / MathF.PI;
}
