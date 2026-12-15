using System.Drawing.Drawing2D;

namespace RadimHub.VisualIdentity;

internal static class XmlDocumentArtwork
{
    private static readonly PointF[] Document = [new(5, 3), new(23, 3), new(29, 9), new(29, 33), new(5, 33)];
    private static readonly PointF[] Fold = [new(23, 3), new(23, 9), new(29, 9)];
    private static readonly PointF[] OpenTag = [new(12, 13), new(8.5f, 16.5f), new(12, 20)];
    private static readonly PointF[] CloseTag = [new(21, 13), new(24.5f, 16.5f), new(21, 20)];
    private static readonly PointF Lens = new(28, 26);
    private const float Radius = 6;

    public static void Draw(Graphics graphics, RectangleF bounds, ArtworkMode mode, Color ink, Color accent,
        bool emphasized = false)
    {
        bool compact = mode == ArtworkMode.Compact;
        int opacity = mode switch { ArtworkMode.Compact => 255, ArtworkMode.Background => 72, _ => emphasized ? 255 : 245 };
        float scale = Math.Min(bounds.Width / (compact ? 40 : 59), bounds.Height / 40);
        if (scale <= 0) return;
        var transform = graphics.Save();
        try
        {
            graphics.SetClip(bounds, CombineMode.Intersect);
            graphics.TranslateTransform(bounds.X + (bounds.Width - 40 * scale) / 2,
                bounds.Y + (bounds.Height - 40 * scale) / 2);
            graphics.ScaleTransform(scale, scale);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var detail = Stroke(accent, opacity, compact ? 1.6f : 1.1f);
            using var line = Stroke(ink, opacity, compact ? 1.6f : 1.05f);
            using var paper = new SolidBrush(Color.FromArgb(mode == ArtworkMode.Background ? opacity / 8 : opacity * 2 / 3, accent));
            using var glass = new LinearGradientBrush(new RectangleF(Lens.X - Radius, Lens.Y - Radius, Radius * 2, Radius * 2), Color.FromArgb(mode == ArtworkMode.Background ? opacity / 6 : opacity, accent), Color.FromArgb(mode == ArtworkMode.Background ? opacity / 8 : opacity * 2 / 3, ink), 70f);
            if (!compact)
            {
                using var layer = Stroke(ink, opacity / 3, .55f);
                DrawOffsetPage(graphics, layer, paper, -6, 3);
                DrawOffsetPage(graphics, layer, paper, 6, -2);
                graphics.DrawLines(layer, [new(-6, 11), new(-2, 11), new(-2, 17), new(2, 17)]);
                graphics.DrawLines(layer, [new(37, 8), new(43, 8), new(43, 20), new(47, 20)]);
                graphics.DrawEllipse(layer, 46.5f, 19, 2, 2);
                graphics.DrawEllipse(layer, -8, 10, 2, 2);
            }
            graphics.FillPolygon(paper, Document);
            // The right and bottom edges leave space where the lens covers the page.
            graphics.DrawLines(line, Document.AsSpan(0, 3).ToArray());
            graphics.DrawLines(line, [Document[2], new(29, 20)]);
            graphics.DrawLines(line, [new(24, 33), Document[4], Document[0]]);
            graphics.DrawLines(line, Fold);
            graphics.DrawLines(detail, OpenTag);
            graphics.DrawLines(detail, CloseTag);
            graphics.DrawLine(detail, 18.5f, 12.5f, 14.5f, 20.5f);
            if (!compact)
            {
                graphics.DrawLine(line, 9, 25, 17, 25);
                graphics.DrawLine(line, 9, 28, 15, 28);
            }
            graphics.FillEllipse(glass, Lens.X - Radius, Lens.Y - Radius, Radius * 2, Radius * 2);
            graphics.DrawEllipse(detail, Lens.X - Radius, Lens.Y - Radius, Radius * 2, Radius * 2);
            graphics.DrawLine(detail, Lens.X + 4.3f, Lens.Y + 4.3f, 38, 36);
        }
        finally { graphics.Restore(transform); }
    }

    private static void DrawOffsetPage(Graphics graphics, Pen line, Brush fill, float x, float y)
    {
        PointF[] page = Document.Select(point => new PointF(point.X + x, point.Y + y)).ToArray();
        graphics.FillPolygon(fill, page);
        graphics.DrawPolygon(line, page);
    }

    private static Pen Stroke(Color color, int opacity, float width) =>
        new(Color.FromArgb(opacity, color), width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
}
