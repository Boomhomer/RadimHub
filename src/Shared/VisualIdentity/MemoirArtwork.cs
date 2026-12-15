using System.Drawing.Drawing2D;

namespace RadimHub.VisualIdentity;

/// <summary>
/// Memoir (RH-079): a spiral notebook with a tilted sticky note. One geometry in a 40-unit square for all three modes:
/// Hero adds a page behind, text lines and a second small note; Background is the same at low opacity; Compact keeps
/// the notebook, its rings and the accent note only.
/// </summary>
internal static class MemoirArtwork
{
    private static readonly RectangleF Notebook = new(8, 4, 21, 30);
    private static readonly float[] Rings = [9, 15, 21, 27];
    private static readonly RectangleF Note = new(20, 19, 15, 15);
    private const float NoteAngle = 8, Fold = 4.5f;

    public static void Draw(Graphics graphics, RectangleF bounds, ArtworkMode mode, Color ink, Color accent, bool emphasized = false)
    {
        bool compact = mode == ArtworkMode.Compact;
        int opacity = mode switch { ArtworkMode.Compact => 255, ArtworkMode.Background => 72, _ => emphasized ? 255 : 245 };
        float scale = Math.Min(bounds.Width / (compact ? 40 : 59), bounds.Height / 40);
        if (scale <= 0) return;
        var transform = graphics.Save();
        try
        {
            graphics.SetClip(bounds, CombineMode.Intersect);
            graphics.TranslateTransform(bounds.X + (bounds.Width - 40 * scale) / 2, bounds.Y + (bounds.Height - 40 * scale) / 2);
            graphics.ScaleTransform(scale, scale);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var line = Stroke(ink, opacity, compact ? 1.6f : 1.05f);
            using var paper = new LinearGradientBrush(Notebook, Color.FromArgb(mode == ArtworkMode.Background ? opacity / 8 : opacity * 3 / 4, accent), Color.FromArgb(mode == ArtworkMode.Background ? opacity / 12 : opacity / 3, accent), 75f);
            if (!compact)
            {
                using var layer = Stroke(ink, opacity / 3, .55f);
                using var back = Rounded(new(Notebook.X + 6, Notebook.Y - 2, Notebook.Width, Notebook.Height), 2.5f);
                graphics.FillPath(paper, back); graphics.DrawPath(layer, back);
                DrawNote(graphics, new(-7, 22, 10, 10), -10, ink, opacity / 3, .55f, lines: false);
                graphics.DrawLines(layer, [new(3, 27), new(5, 27), new(5, 31), new(8, 31)]);
            }
            using (var page = Rounded(Notebook, 2.5f)) { graphics.FillPath(paper, page); graphics.DrawPath(line, page); }
            foreach (float y in Rings) graphics.DrawLine(line, Notebook.X - 2.5f, y, Notebook.X + 2.5f, y);
            if (!compact)
            {
                graphics.DrawLine(line, 13, 11, 25, 11);
                graphics.DrawLine(line, 13, 15, 23, 15);
                graphics.DrawLine(line, 13, 19, 18, 19);
            }
            DrawNote(graphics, Note, NoteAngle, accent, opacity, compact ? 1.6f : .75f, lines: true, compact);
        }
        finally { graphics.Restore(transform); }
    }

    private static void DrawNote(Graphics graphics, RectangleF note, float angle, Color color, int opacity, float width, bool lines, bool compact = false)
    {
        var state = graphics.Save();
        graphics.TranslateTransform(note.X + note.Width / 2, note.Y + note.Height / 2);
        graphics.RotateTransform(angle);
        float l = -note.Width / 2, t = -note.Height / 2, r = note.Width / 2, b = note.Height / 2;
        PointF[] outline = [new(l, t), new(r, t), new(r, b - Fold), new(r - Fold, b), new(l, b)];
        using var fill = new SolidBrush(Color.FromArgb(opacity < 100 ? opacity / 4 : opacity * 3 / 4, color));
        using var pen = Stroke(color, opacity, width);
        graphics.FillPolygon(fill, outline);
        graphics.DrawPolygon(pen, outline);
        graphics.DrawLines(pen, new PointF[] { new(r, b - Fold), new(r - Fold, b - Fold), new(r - Fold, b) });
        if (lines)
        {
            graphics.DrawLine(pen, l + 3, t + 4.5f, r - 3, t + 4.5f);
            if (!compact) graphics.DrawLine(pen, l + 3, t + 8.5f, r - 6, t + 8.5f);
        }
        graphics.Restore(state);
    }

    private static GraphicsPath Rounded(RectangleF rect, float radius)
    {
        var path = new GraphicsPath(); float d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure(); return path;
    }

    private static Pen Stroke(Color color, int opacity, float width) =>
        new(Color.FromArgb(opacity, color), width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
}
