using System.Drawing.Drawing2D;

namespace RadimHub.VisualIdentity;

/// <summary>
/// A course of the compass motif. It leaves the dial at <see cref="Anchor"/> degrees (clockwise from north) and runs
/// through <see cref="Points"/>; the last point is the centre of its pad. Hero draws every course, Compact only the
/// <see cref="Primary"/> one; <see cref="HeroOnly"/> courses belong to the rear layer.
/// </summary>
internal sealed record CompassTrace(float Anchor, IReadOnlyList<PointF> Points, float Pad, bool Primary = false, bool HeroOnly = false);

// The compass motif of Pathfinder (RN-05, SET-R17). The dial, the needle and the courses live in this one model, in the
// coordinates shared by the Hero frame (x −6…46, y 0…40) and the Compact square (CompactFrame). Every mode only
// projects and styles it: Compact keeps the course but ends it at x = 35 at most; the small variant derives its slightly
// larger dial, needle and straight course from the same values.
internal sealed record CompassGeometry(PointF Center, float Radius, float Needle, float NeedleWidth, float NeedleAngle,
    float Hub, IReadOnlyList<CompassTrace> Traces, RectangleF CompactFrame)
{
    public static CompassGeometry Default { get; } = new(new(18.5f, 23), 14.2f, 10.2f, 3.49f, 45, 1.5f,
        Array.AsReadOnly<CompassTrace>([
            // The found path: it continues the needle's course out of the dial to a pad above the map.
            new(45, Array.AsReadOnly<PointF>([new(31.74f, 9.76f), new(41, 9.76f), new(41, 6.36f)]), 1.8f, Primary: true),
            new(273.9f, Array.AsReadOnly<PointF>([new(-1.5f, 22), new(-1.5f, 31.3f)]), 1.1f, HeroOnly: true)]),
        new(0, 0, 40, 40));

    public PointF OnDial(float degrees, float radius) => On(Center, degrees, radius);

    internal static PointF On(PointF center, float degrees, float radius)
    {
        double angle = degrees * Math.PI / 180;
        return new(center.X + (float)Math.Sin(angle) * radius, center.Y - (float)Math.Cos(angle) * radius);
    }
}

internal static class CompassArtwork
{
    // The tray tile of the module icon (RN-05); the mark on it uses the dark colours of Pathfinder.
    internal static readonly Color TileColor = Color.FromArgb(15, 42, 51);
    // The end of the course in the Compact square.
    private const float CompactReach = 35;

    public static void Draw(Graphics g, RectangleF bounds, CompassGeometry model, ArtworkMode mode,
        Color ink, Color accent, bool emphasized = false)
    {
        ArtworkPalette palette = ArtworkPalette.For(ModuleMotif.Compass, ArtworkPalette.IsDarkInk(ink));
        ModuleArtworkDrawing.Paint(g, bounds, mode, palette, (graphics, variant, p) => Paint(graphics, model, variant, p));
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
            using var shape = Shape.Rect(tile.X, tile.Y, side, side, side * .22f);
            ArtworkInk.Fill(g, shape, TileColor);
            float inset = side * .08f;
            Draw(g, RectangleF.Inflate(tile, -inset, -inset), CompassGeometry.Default, ArtworkMode.Compact, ink, accent);
        }
        finally { g.Restore(state); }
    }

    internal static void Paint(Graphics g, CompassGeometry model, ArtworkVariant variant, ArtworkPalette p)
    {
        bool hero = variant == ArtworkVariant.Hero, small = variant == ArtworkVariant.Small;
        float line = hero ? 1.25f : small ? 2.7f : 1.9f, detail = hero ? .95f : small ? 2.2f : 1.5f;
        // The small variant: a slightly larger dial and needle, without the recess and the hub.
        PointF center = small ? new(model.Center.X - .5f, model.Center.Y - 1) : model.Center;
        float radius = small ? model.Radius + .3f : model.Radius;
        float needle = small ? model.Needle + .3f : model.Needle;
        float half = model.NeedleWidth * (hero ? 1 : small ? 1.32f : 1.175f);

        if (hero)
        {
            // The map behind the dial: a tilted sheet with contour lines.
            ArtworkInk.Rotated(g, -7, 24, 17, () =>
            {
                using var sheet = Shape.Rect(5, 4, 36, 25, 3);
                ArtworkInk.Fill(g, sheet, p.Back);
                ArtworkInk.Stroke(g, sheet, p.BackLine, .8f);
                using var contours = new GraphicsPath();
                contours.AddBezier(24, 9, 29, 5, 33, 13, 41, 9); contours.StartFigure();
                contours.AddBezier(33, 18, 36, 15, 38, 19, 41, 17); contours.StartFigure();
                contours.AddBezier(33, 24, 36, 21, 38, 25, 41, 23);
                ArtworkInk.Stroke(g, contours, p.BackLine, .8f);
            });
        }
        foreach (CompassTrace trace in model.Traces)
        {
            if (!trace.Primary && !hero) continue;
            PointF pad = trace.Points[^1];
            if (!trace.Primary)
            {
                // A rear connector of the hero: a thin line ending in a dot.
                var rear = new List<PointF> { CompassGeometry.On(center, trace.Anchor, radius) };
                rear.AddRange(trace.Points.Take(trace.Points.Count - 1));
                rear.Add(Toward(pad, rear[^1], trace.Pad * 1.18f));
                ArtworkInk.Connector(g, p, pad, [.. rear]);
                continue;
            }
            float padRadius = hero ? trace.Pad : small ? 2.2f : 2.1f;
            PointF start = CompassGeometry.On(center, trace.Anchor, radius);
            if (small)
            {
                pad = new(Math.Min(pad.X, CompactReach), pad.Y - 1.16f);
                ArtworkInk.Line(g, p.Line, line, start, Toward(pad, start, padRadius * .77f));
            }
            else
            {
                var points = new List<PointF> { start };
                points.AddRange(trace.Points.Take(trace.Points.Count - 1));
                if (!hero) { points = [.. points.Select(point => new PointF(Math.Min(point.X, CompactReach), point.Y))]; pad.X = Math.Min(pad.X, CompactReach); }
                points.Add(Toward(pad, points[^1], padRadius * .89f));
                ArtworkInk.Line(g, p.Line, line, [.. points]);
            }
            using var ring = Shape.Circle(pad.X, pad.Y, padRadius);
            ArtworkInk.Key(g, ring, p);
            ArtworkInk.Stroke(g, ring, p.Line, line);
        }

        using (var dial = Shape.Circle(center.X, center.Y, radius))
        {
            ArtworkInk.Body(g, dial, p);
            ArtworkInk.Stroke(g, dial, p.Line, line);
        }
        if (!small)
        {
            using var recess = Shape.Circle(center.X, center.Y, radius - 3.1f);
            ArtworkInk.Fill(g, recess, p.Recess);
        }
        if (hero)
            for (int k = 0; k < 8; k++)
            {
                float inner = radius - (k % 2 == 0 ? 3.4f : 2.6f);
                ArtworkInk.Line(g, p.Line, detail, CompassGeometry.On(center, k * 45, radius - 1.82f), CompassGeometry.On(center, k * 45, inner));
            }

        PointF tip = CompassGeometry.On(center, model.NeedleAngle, needle), tail = CompassGeometry.On(center, model.NeedleAngle + 180, needle);
        PointF left = CompassGeometry.On(center, model.NeedleAngle - 90, half), right = CompassGeometry.On(center, model.NeedleAngle + 90, half);
        using (var south = Shape.Polygon(tail, left, right))
        {
            ArtworkInk.Fill(g, south, p.Body2);
            ArtworkInk.Stroke(g, south, p.Line, detail);
        }
        using (var north = Shape.Polygon(tip, right, left))
        {
            ArtworkInk.Key(g, north, p);
            ArtworkInk.Stroke(g, north, p.Line, detail);
        }
        if (!small)
        {
            using var hub = Shape.Circle(center.X, center.Y, hero ? model.Hub : model.Hub + .2f);
            ArtworkInk.Fill(g, hub, p.Recess);
            ArtworkInk.Stroke(g, hub, p.Line, detail);
        }
    }

    // The point at the given distance from `from` towards `to` (a negative distance moves away from `to`).
    private static PointF Toward(PointF from, PointF to, float distance)
    {
        float dx = to.X - from.X, dy = to.Y - from.Y, length = MathF.Sqrt(dx * dx + dy * dy);
        return length < 1e-4f ? from : new(from.X + dx / length * distance, from.Y + dy / length * distance);
    }
}
