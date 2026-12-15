using System.Drawing.Drawing2D;

namespace RadimHub.VisualIdentity;

// The desk calendar motif of the Kalendar module. All positions, sizes, rings and
// grid cells live in this one model, in a 40-unit square. Hero and Background add
// decoration around the same body; Compact draws only the body, band, rings and the
// highlighted day. Changing the model changes all three modes.
internal sealed record CalendarGeometry(RectangleF Body, float Radius, float BandHeight,
    float[] Rings, float RingTop, float RingHeight, RectangleF Grid, int Columns, int Rows, int Highlight)
{
    public static CalendarGeometry Default { get; } = new(new(5, 9, 30, 26), 3.5f, 7,
        [11.5f, 17.5f, 23.5f, 29.5f], 5, 7.5f, new(9, 19.5f, 22, 12), 4, 3, 6);

    public RectangleF Band => new(Body.X, Body.Y, Body.Width, BandHeight);

    public RectangleF Cell(int index)
    {
        float w = Grid.Width / Columns, h = Grid.Height / Rows;
        int column = index % Columns, row = index / Columns;
        return new(Grid.X + column * w + w * .14f, Grid.Y + row * h + h * .14f, w * .72f, h * .72f);
    }
}

internal static class CalendarArtwork
{
    public static void Draw(Graphics graphics, RectangleF bounds, CalendarGeometry model, ArtworkMode mode,
        Color ink, Color accent, bool emphasized = false)
    {
        bool compact = mode == ArtworkMode.Compact;
        int opacity = mode switch { ArtworkMode.Compact => 255, ArtworkMode.Background => 72, _ => emphasized ? 255 : 245 };
        // Hero and Background reserve room for the side decoration; Compact fills its square.
        float scale = Math.Min(bounds.Width / (compact ? 40 : 59), bounds.Height / 40);
        if (scale <= 0) return;
        GraphicsState state = graphics.Save();
        try
        {
            graphics.SetClip(bounds, CombineMode.Intersect);
            graphics.TranslateTransform(bounds.X + (bounds.Width - 40 * scale) / 2, bounds.Y + (bounds.Height - 40 * scale) / 2);
            graphics.ScaleTransform(scale, scale);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float width = compact ? 1.6f : 1.05f;
            using var line = Stroke(ink, opacity, width);
            using var detail = Stroke(accent, opacity, width);
            using var paper = new LinearGradientBrush(model.Body, Color.FromArgb(mode == ArtworkMode.Background ? opacity / 8 : opacity * 2 / 3, accent), Color.FromArgb(mode == ArtworkMode.Background ? opacity / 12 : opacity / 3, accent), 70f);
            using var band = new SolidBrush(Color.FromArgb(mode == ArtworkMode.Background ? opacity / 3 : opacity, accent));
            using var day = new SolidBrush(Color.FromArgb(opacity, accent));

            if (!compact)
            {
                using var layer = Stroke(ink, opacity / 3, .55f);
                // Earlier pages behind the calendar and the desk stand below it.
                // The front page is translucent, so the earlier page is clipped away behind it.
                GraphicsState behind = graphics.Save();
                using (var front = Rounded(model.Body, model.Radius))
                using (var cut = new Region(front)) graphics.ExcludeClip(cut);
                using (var back = Rounded(Offset(model.Body, 5, -2.5f), model.Radius)) { graphics.FillPath(paper, back); graphics.DrawPath(layer, back); }
                graphics.Restore(behind);
                graphics.DrawLine(layer, model.Body.X - 3, model.Body.Bottom + 2.5f, model.Body.Right + 9, model.Body.Bottom + 2.5f);
                graphics.DrawLine(layer, model.Body.Right - 2, model.Body.Bottom, model.Body.Right + 5, model.Body.Bottom + 2.5f);
                graphics.DrawLines(layer, new PointF[] { new(-7, 14), new(-2, 14), new(-2, 22), new(1.5f, 22) });
                graphics.DrawEllipse(layer, -9, 13, 2, 2);
                graphics.DrawLines(layer, new PointF[] { new(46, 6), new(42, 6), new(42, 12) });
                graphics.DrawEllipse(layer, 46, 5, 2, 2);
            }

            using (var body = Rounded(model.Body, model.Radius))
            {
                graphics.FillPath(paper, body);
                GraphicsState inner = graphics.Save();
                graphics.SetClip(body, CombineMode.Intersect);
                graphics.FillRectangle(band, model.Band);
                graphics.Restore(inner);
                graphics.DrawPath(line, body);
            }
            if (!compact)
            {
                graphics.DrawLine(line, model.Body.X, model.Band.Bottom, model.Body.Right, model.Band.Bottom);
                using var cell = Stroke(ink, opacity / 2, .5f);
                for (int i = 0; i < model.Columns * model.Rows; i++)
                {
                    if (i == model.Highlight) continue;
                    using var path = Rounded(model.Cell(i), .8f);
                    using var cellFill = new SolidBrush(Color.FromArgb(mode == ArtworkMode.Background ? opacity / 8 : opacity / 3, ink));
                    graphics.FillPath(cellFill, path); graphics.DrawPath(cell, path);
                }
            }
            using (var highlight = Rounded(model.Cell(model.Highlight), compact ? 1.2f : .8f))
            {
                if (compact) graphics.FillPath(day, Inflate(model.Cell(model.Highlight), .8f));
                else { graphics.FillPath(day, highlight); graphics.DrawPath(detail, highlight); }
            }
            foreach (float x in model.Rings)
            {
                // Each ring passes through a punched hole in the band.
                var ring = new RectangleF(x - 1.1f, model.RingTop, 2.2f, model.RingHeight);
                using var path = Rounded(ring, 1.1f);
                graphics.DrawPath(line, path);
            }
        }
        finally { graphics.Restore(state); }
    }

    private static RectangleF Offset(RectangleF r, float x, float y) => new(r.X + x, r.Y + y, r.Width, r.Height);

    private static GraphicsPath Inflate(RectangleF r, float by)
    {
        var grown = RectangleF.Inflate(r, by, by);
        return Rounded(grown, 1.4f);
    }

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
        new(Color.FromArgb(opacity, color), width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
}
