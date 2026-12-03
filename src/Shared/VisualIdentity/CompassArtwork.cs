using System.Drawing.Drawing2D;

namespace RadimHub.VisualIdentity;

internal enum ArtworkMode { Hero, Background, Compact }

// The "compass and route" motif of the Rozcestnik module. Everything lives in this one
// model, in a 40-unit square: the dial, its bezel, the four cardinal notches, the needle
// pointing to the destination and the route ending in a pin. Hero and Background add the
// bezel, inner ring and route around the same dial; Compact and the application icon draw
// only the dial, notches and needle. Changing the model changes every representation.
internal sealed record CompassGeometry(PointF Center, float Radius, float Bezel, float InnerRing,
    float NotchDepth, float NotchSpread, float NeedleAngle, float NeedleInset, float NeedleWidth,
    float Hub, PointF Pin, float PinRadius)
{
    public static CompassGeometry Default { get; } = new(new(20, 20), 14, 2.2f, 3,
        2.2f, 6, 40, 3, 2.8f, 1.4f, new(45.5f, 5), 3.2f);

    // Clockwise degrees from north, the way a compass reads.
    public PointF At(float distance, float degrees)
    {
        double angle = degrees * Math.PI / 180;
        return new(Center.X + distance * (float)Math.Sin(angle), Center.Y - distance * (float)Math.Cos(angle));
    }
}

internal static class CompassArtwork
{
    public static void Draw(Graphics graphics, RectangleF bounds, CompassGeometry model, ArtworkMode mode,
        Color ink, Color accent, bool emphasized = false)
    {
        bool compact = mode == ArtworkMode.Compact;
        int opacity = mode switch { ArtworkMode.Compact => 255, ArtworkMode.Background => 72, _ => emphasized ? 250 : 218 };
        // Hero and Background reserve room for the route; Compact fills its square.
        float scale = Math.Min(bounds.Width / (compact ? 40 : 59), bounds.Height / 40);
        if (scale <= 0) return;
        GraphicsState state = graphics.Save();
        try
        {
            graphics.SetClip(bounds, CombineMode.Intersect);
            graphics.TranslateTransform(bounds.X + (bounds.Width - 40 * scale) / 2, bounds.Y + (bounds.Height - 40 * scale) / 2);
            graphics.ScaleTransform(scale, scale);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float width = compact ? 1.7f : .8f;
            using var line = Stroke(ink, opacity, width);
            using var paper = new SolidBrush(Color.FromArgb(compact ? opacity / 6 : opacity / 8, ink));
            using var solid = new SolidBrush(Color.FromArgb(opacity, ink));
            using var north = new SolidBrush(Color.FromArgb(compact ? opacity : opacity * 2 / 3, accent));
            float r = model.Radius;
            PointF c = model.Center;

            if (!compact)
            {
                using var layer = Stroke(ink, opacity / 3, .55f);
                float outer = r + model.Bezel;
                graphics.FillEllipse(paper, c.X - outer, c.Y - outer, outer * 2, outer * 2);
                graphics.DrawEllipse(layer, c.X - outer, c.Y - outer, outer * 2, outer * 2);
                // Ground line and a small connector on the left, as in the other motifs.
                graphics.DrawLine(layer, -6, 38.6f, 42, 38.6f);
                graphics.DrawLines(layer, new PointF[] { new(-2, 33), new(-7, 33), new(-7, 26) });
                graphics.DrawEllipse(layer, -8, 24, 2, 2);
            }
            graphics.FillEllipse(paper, c.X - r, c.Y - r, r * 2, r * 2);
            graphics.DrawEllipse(line, c.X - r, c.Y - r, r * 2, r * 2);
            if (!compact)
            {
                using var inner = Stroke(ink, opacity * 2 / 5, .6f);
                float ring = r - model.InnerRing;
                graphics.DrawEllipse(inner, c.X - ring, c.Y - ring, ring * 2, ring * 2);
            }
            // Translucent modes keep the notches off the dial ring: overlapping strokes would
            // add up to full opacity and break the Hero/Background/Compact hierarchy.
            GraphicsState rim = graphics.Save();
            if (!compact)
                using (var dial = new GraphicsPath())
                {
                    float edge = r + width / 2;
                    dial.AddEllipse(c.X - edge, c.Y - edge, edge * 2, edge * 2);
                    using var cut = new Region(dial);
                    graphics.ExcludeClip(cut);
                }
            foreach (PointF[] notch in Notches(model, compact)) graphics.FillPolygon(solid, notch);
            graphics.Restore(rim);

            (PointF[] head, PointF[] tail) = Needle(model);
            graphics.FillPolygon(north, head);
            graphics.FillPolygon(paper, tail);
            if (compact)
            {
                using var headLine = Stroke(accent, opacity, width * .6f);
                using var tailLine = Stroke(ink, opacity, width * .6f);
                graphics.DrawPolygon(headLine, head);
                graphics.DrawPolygon(tailLine, tail);
            }
            else
            {
                // Translucent modes trace the needle once as a single diamond: separate
                // head and tail outlines would overlap and add up to full opacity.
                using var outline = Stroke(ink, opacity, width * 1.25f);
                graphics.DrawPolygon(outline, [head[0], head[1], tail[0], head[2]]);
            }
            graphics.FillEllipse(solid, c.X - model.Hub, c.Y - model.Hub, model.Hub * 2, model.Hub * 2);

            if (!compact)
            {
                // The needle shows the way: a route leaves the bezel towards the destination pin.
                using var route = Stroke(accent, opacity * 3 / 4, .8f);
                route.DashPattern = [1.6f, 1.8f];
                PointF from = model.At(r + model.Bezel + .8f, model.NeedleAngle);
                // The route runs into the pin; it is clipped there so the strokes do not stack.
                using var pin = Pin(model);
                PointF end = new(model.Pin.X - 1, model.Pin.Y + 2.5f);
                GraphicsState underPin = graphics.Save();
                using (var cut = new Region(pin)) graphics.ExcludeClip(cut);
                graphics.DrawBezier(route, from, new(from.X + 5, from.Y - 4), new(end.X - 5.5f, end.Y - 3.5f), end);
                graphics.Restore(underPin);
                graphics.FillPath(north, pin);
                using var pinLine = Stroke(ink, opacity, width);
                graphics.DrawPath(pinLine, pin);
                using var hole = new SolidBrush(Color.FromArgb(opacity, Color.White));
                graphics.FillEllipse(hole, model.Pin.X - 1, model.Pin.Y - 1, 2, 2);
            }
        }
        finally { graphics.Restore(state); }
    }

    // Application and tray icon: the compact dial in white on a rounded accent tile.
    // Strokes grow at small pixel sizes so the dial and needle stay readable at 16 px.
    public static void DrawIcon(Graphics graphics, RectangleF bounds, CompassGeometry model, Color light, Color dark)
    {
        float size = Math.Min(bounds.Width, bounds.Height);
        if (size <= 0) return;
        GraphicsState state = graphics.Save();
        try
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float pad = size <= 16 ? 0 : size * .03f;
            var tile = new RectangleF(bounds.X + pad, bounds.Y + pad, size - 2 * pad, size - 2 * pad);
            using (var shape = Rounded(tile, size * .22f))
            using (var gradient = new LinearGradientBrush(tile, light, dark, 60f))
                graphics.FillPath(gradient, shape);
            float inset = size <= 16 ? .5f : size * .12f;
            var face = RectangleF.Inflate(tile, -inset, -inset);
            float scale = Math.Min(face.Width, face.Height) / 40;
            graphics.TranslateTransform(face.X + (face.Width - 40 * scale) / 2, face.Y + (face.Height - 40 * scale) / 2);
            graphics.ScaleTransform(scale, scale);
            float width = size <= 16 ? 3.6f : size <= 32 ? 2.8f : 2.1f;
            float r = model.Radius;
            PointF c = model.Center;
            using var ring = Stroke(Color.White, 255, width);
            graphics.DrawEllipse(ring, c.X - r, c.Y - r, r * 2, r * 2);
            foreach (PointF[] notch in Notches(model, compact: true)) graphics.FillPolygon(Brushes.White, notch);
            (PointF[] head, PointF[] tail) = Needle(model);
            graphics.FillPolygon(Brushes.White, head);
            using (var soft = new SolidBrush(Color.FromArgb(150, Color.White))) graphics.FillPolygon(soft, tail);
            using var hub = new SolidBrush(Blend(light, dark));
            graphics.FillEllipse(hub, c.X - model.Hub, c.Y - model.Hub, model.Hub * 2, model.Hub * 2);
        }
        finally { graphics.Restore(state); }
    }

    private static IEnumerable<PointF[]> Notches(CompassGeometry model, bool compact)
    {
        float depth = model.NotchDepth * (compact ? 1.1f : 1);
        foreach (float d in new[] { 0f, 90f, 180f, 270f })
            yield return [model.At(model.Radius - 1.2f, d), model.At(model.Radius + depth, d - model.NotchSpread),
                model.At(model.Radius + depth, d + model.NotchSpread)];
    }

    private static (PointF[] Head, PointF[] Tail) Needle(CompassGeometry model)
    {
        float length = model.Radius - model.NeedleInset, angle = model.NeedleAngle;
        PointF left = model.At(model.NeedleWidth, angle - 90), right = model.At(model.NeedleWidth, angle + 90);
        return ([model.At(length, angle), right, left], [model.At(length, angle + 180), right, left]);
    }

    private static GraphicsPath Pin(CompassGeometry model)
    {
        float r = model.PinRadius; PointF top = model.Pin;
        var path = new GraphicsPath();
        path.AddArc(top.X - r, top.Y - r, r * 2, r * 2, 150, 240);
        path.AddLine(top.X + r * .866f, top.Y + r * .5f, top.X, top.Y + r * 1.9f);
        path.CloseFigure();
        return path;
    }

    private static Color Blend(Color a, Color b) => Color.FromArgb((a.R + b.R) / 2, (a.G + b.G) / 2, (a.B + b.B) / 2);

    private static GraphicsPath Rounded(RectangleF rect, float radius)
    {
        var path = new GraphicsPath(); float d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        path.AddArc(rect.X, rect.Y, d, d, 180, 90); path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90); path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure(); return path;
    }

    private static Pen Stroke(Color color, int opacity, float width) =>
        new(Color.FromArgb(Math.Clamp(opacity, 0, 255), color), width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
}
