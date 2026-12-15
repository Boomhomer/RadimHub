using System.Drawing.Drawing2D;

namespace RadimHub.VisualIdentity;

internal enum ArtworkMode { Hero, Background, Compact }

/// <summary>
/// A printed-circuit trace of the compass motif. It leaves the dial at <see cref="Anchor"/> degrees (clockwise from
/// north) and runs through <see cref="Points"/> to a round pad. Hero draws every trace; Background only the main and
/// secondary ones; Compact only the <see cref="Primary"/> course.
/// </summary>
internal sealed record CompassTrace(float Anchor, IReadOnlyList<PointF> Points, float Pad, bool Primary = false, bool HeroOnly = false);

// The compass motif of the Pathfinder module (RN-05). All positions, sizes, angles and traces live in this model on the
// common 224 x 144 canvas. Compact projects the square CompactFrame of the same canvas into 40 units, so the dial,
// the needle and the course keep their relative geometry. Render modes only project and style it.
internal sealed record CompassGeometry(SizeF Canvas, PointF Center, float Radius, SizeF Ghost, float Needle,
    float NeedleWidth, float NeedleAngle, float Hub, float Tick, IReadOnlyList<CompassTrace> Traces, RectangleF CompactFrame)
{
    public static CompassGeometry Default { get; } = new(new(224, 144), new(112, 74), 43, new(15, -10), 30, 8.5f, 45, 11, 6.5f,
        Array.AsReadOnly<CompassTrace>([
            // The found path: it continues the needle's course out of the dial.
            new(45, Array.AsReadOnly<PointF>([new(153, 32.6f), new(176, 32.6f), new(176, 24)]), 4, Primary: true),
            new(270, Array.AsReadOnly<PointF>([new(48, 74), new(48, 106), new(30, 106)]), 4),
            new(104, Array.AsReadOnly<PointF>([new(164, 84.4f), new(164, 120), new(178, 120)]), 3.2f, HeroOnly: true)]),
        new(64, 10, 126, 126));

    public PointF OnDial(float degrees, float radius)
    {
        double angle = degrees * Math.PI / 180;
        return new(Center.X + (float)Math.Sin(angle) * radius, Center.Y - (float)Math.Cos(angle) * radius);
    }
}

internal static class CompassArtwork
{
    // Below this many device pixels the compact mark keeps only the dial, the needle and the course, with heavier strokes.
    internal const float SmallMark = 22;
    // The tray tile of the module icon (RN-05); the mark on it uses the dark-surface colours of Pathfinder.
    internal static readonly Color TileColor = Color.FromArgb(15, 42, 51);

    public static void Draw(Graphics g, RectangleF bounds, CompassGeometry model, ArtworkMode mode,
        Color ink, Color accent, bool emphasized = false)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        bool compact = mode == ArtworkMode.Compact;
        RectangleF frame = compact ? model.CompactFrame : new(PointF.Empty, model.Canvas);
        float scale = Math.Min(bounds.Width / frame.Width, bounds.Height / frame.Height);
        // The device size of the compact square decides the small rule, independent of the caller's transform.
        bool small = compact && Math.Min(bounds.Width, bounds.Height) * Math.Max(Math.Abs(g.Transform.Elements[0]), 1e-3f) < SmallMark;
        int opacity = mode switch { ArtworkMode.Compact => 255, ArtworkMode.Background => 72, _ => emphasized ? 255 : 245 };
        GraphicsState state = g.Save();
        try
        {
            g.SetClip(bounds, CombineMode.Intersect);
            g.TranslateTransform(bounds.X + (bounds.Width - frame.Width * scale) / 2 - frame.X * scale,
                bounds.Y + (bounds.Height - frame.Height * scale) / 2 - frame.Y * scale);
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Compact stroke widths are given in the 40-unit square and converted back to canvas units.
            float unit = compact ? frame.Width / 40 : 1;
            float width = compact ? (small ? 2.7f : 1.9f) * unit : 3.2f;
            float detail = compact ? (small ? 1.9f : 1.5f) * unit : width;

            if (mode == ArtworkMode.Hero)
            {
                // The muted copy of the dial behind it, as the earlier pages of Calendar and the documents of Synapse.
                var ghost = new PointF(model.Center.X + model.Ghost.Width, model.Center.Y + model.Ghost.Height);
                using var ghostFill = new SolidBrush(Color.FromArgb(opacity / 10, accent));
                using var ghostLine = Stroke(accent, opacity * 35 / 100, width);
                g.FillEllipse(ghostFill, Circle(ghost, model.Radius));
                g.DrawEllipse(ghostLine, Circle(ghost, model.Radius));
            }
            foreach (CompassTrace trace in model.Traces)
            {
                if (compact ? !trace.Primary : trace.HeroOnly && mode != ArtworkMode.Hero) continue;
                int alpha = trace.Primary ? opacity : trace.HeroOnly ? opacity * 45 / 100 : opacity * 70 / 100;
                using var line = Stroke(ink, alpha, width);
                float pad = compact ? 2.4f * unit : trace.Pad;
                var points = new List<PointF> { model.OnDial(trace.Anchor, model.Radius) };
                points.AddRange(trace.Points);
                // The trace ends on the rim of its pad, so the pad stays an open ring.
                PointF end = points[^1], before = points[^2];
                float dx = end.X - before.X, dy = end.Y - before.Y, length = MathF.Sqrt(dx * dx + dy * dy);
                if (length > pad) points[^1] = new(end.X - dx / length * pad, end.Y - dy / length * pad);
                g.DrawLines(line, [.. points]);
                g.DrawEllipse(line, Circle(end, pad));
            }
            using (var dialFill = new LinearGradientBrush(Circle(model.Center, model.Radius), Color.FromArgb(mode == ArtworkMode.Background ? opacity / 6 : opacity * 3 / 4, accent), Color.FromArgb(mode == ArtworkMode.Background ? opacity / 10 : opacity, Tint(accent, true)), 65f))
            using (var dialLine = Stroke(ink, opacity, width))
            {
                g.FillEllipse(dialFill, Circle(model.Center, model.Radius));
                g.DrawEllipse(dialLine, Circle(model.Center, model.Radius));
            }
            if (!compact)
            {
                for (int k = 0; k < 4; k++)
                {
                    using var tick = Stroke(ink, k == 0 ? opacity : opacity * 65 / 100, width);
                    g.DrawLine(tick, model.OnDial(k * 90, model.Radius - 6), model.OnDial(k * 90, model.Radius - 6 - model.Tick));
                }
            }
            // The compact needle is wider so that its two halves stay apart in a few pixels.
            DrawNeedle(g, model, compact ? 1.4f : 1, ink, accent, opacity, detail);
            if (!small)
            {
                float hub = compact ? model.Hub * .62f : model.Hub;
                using var hubShape = Rounded(Square(model.Center, hub), hub * .28f);
                // The hub covers the joint of the needle halves: an opaque tint of the accent towards the surface.
                using var hubFill = new SolidBrush(Color.FromArgb(opacity, Tint(accent, ink.GetBrightness() > .5f)));
                using var hubLine = Stroke(ink, opacity, detail);
                g.FillPath(hubFill, hubShape); g.DrawPath(hubLine, hubShape);
                if (!compact)
                {
                    float core = hub * .3f;
                    using var coreShape = Rounded(Square(model.Center, core), core * .3f);
                    using var coreFill = new SolidBrush(Color.FromArgb(opacity, ink));
                    g.FillPath(coreFill, coreShape);
                }
            }
        }
        finally { g.Restore(state); }
    }

    /// <summary>The module icon: the compact mark on the dark tile. The ICO of Pathfinder is derived from it.</summary>
    public static void DrawTile(Graphics g, RectangleF bounds, Color ink, Color accent)
    {
        GraphicsState state = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float side = Math.Min(bounds.Width, bounds.Height);
            var tile = new RectangleF(bounds.X + (bounds.Width - side) / 2, bounds.Y + (bounds.Height - side) / 2, side, side);
            using var shape = Rounded(tile, side * .22f);
            using var fill = new SolidBrush(TileColor);
            g.FillPath(fill, shape);
            float inset = side * .08f;
            Draw(g, RectangleF.Inflate(tile, -inset, -inset), CompassGeometry.Default, ArtworkMode.Compact, ink, accent);
        }
        finally { g.Restore(state); }
    }

    private static void DrawNeedle(Graphics g, CompassGeometry model, float widen, Color ink, Color accent, int opacity, float width)
    {
        PointF tip = model.OnDial(model.NeedleAngle, model.Needle), tail = model.OnDial(model.NeedleAngle + 180, model.Needle);
        float half = model.NeedleWidth * widen;
        PointF left = model.OnDial(model.NeedleAngle - 90, half), right = model.OnDial(model.NeedleAngle + 90, half);
        using var outline = Stroke(ink, opacity, width);
        using var north = new SolidBrush(Color.FromArgb(opacity, accent));
        using var south = new SolidBrush(Color.FromArgb(opacity, ink));
        g.FillPolygon(south, [model.Center, right, tail, left]);
        g.DrawPolygon(outline, [tip, right, tail, left]);
        g.FillPolygon(north, [tip, right, model.Center, left]);
        g.DrawPolygon(outline, [tip, right, model.Center, left]);
    }

    // Light ink means a dark surface: darken the accent; dark ink means a light surface: lighten it.
    private static Color Tint(Color accent, bool darkSurface)
    {
        float keep = darkSurface ? .45f : .4f;
        int target = darkSurface ? 0 : 255;
        return Color.FromArgb((int)(accent.R * keep + target * (1 - keep)), (int)(accent.G * keep + target * (1 - keep)),
            (int)(accent.B * keep + target * (1 - keep)));
    }

    private static RectangleF Circle(PointF center, float radius) => new(center.X - radius, center.Y - radius, radius * 2, radius * 2);
    private static RectangleF Square(PointF center, float side) => new(center.X - side / 2, center.Y - side / 2, side, side);

    private static GraphicsPath Rounded(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        float diameter = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Pen Stroke(Color color, int opacity, float width) =>
        new(Color.FromArgb(Math.Clamp(opacity, 0, 255), color), width)
        { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
}
