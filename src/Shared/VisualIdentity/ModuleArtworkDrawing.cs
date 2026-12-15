using System.Drawing.Drawing2D;

namespace RadimHub.VisualIdentity;

internal static class ModuleArtworkDrawing
{
    // Decorative artwork has no child controls, hit targets, tasks or animation timers.
    // The three compositions share a 224 x 144 coordinate space and scale with the card.
    public static void DrawIllustration(Graphics g, RectangleF bounds, ModuleMotif motif, Color ink, bool emphasized)
        => Draw(g, bounds, motif, ink, ink, ArtworkMode.Hero, emphasized);

    public static void Draw(Graphics g, RectangleF bounds, ModuleMotif motif, Color ink, Color accent, ArtworkMode mode, bool emphasized = false)
    {
        if (motif == ModuleMotif.Compass)
            CompassArtwork.Draw(g, bounds, CompassGeometry.Default, mode, ink, accent, emphasized);
        else if (motif == ModuleMotif.XmlDocument)
            XmlDocumentArtwork.Draw(g, bounds, mode, ink, accent, emphasized);
        else if (motif == ModuleMotif.DeskCalendar)
            CalendarArtwork.Draw(g, bounds, CalendarGeometry.Default, mode, ink, accent, emphasized);
        else if (motif == ModuleMotif.Notebook)
            MemoirArtwork.Draw(g, bounds, mode, ink, accent, emphasized);
        else if (mode == ArtworkMode.Compact) DrawCompact(g, bounds, motif, ink, accent);
        else if (mode == ArtworkMode.Background)
        {
            var state = g.Save();
            try { g.SetClip(bounds, CombineMode.Intersect); DrawLarge(g, bounds, motif, ink, 64); }
            finally { g.Restore(state); }
        }
        else DrawLarge(g, bounds, motif, ink, emphasized ? 255 : 245);
    }
    private static void DrawLarge(Graphics g, RectangleF bounds, ModuleMotif motif, Color ink, int opacity)
    {
        var state = g.Save();
        try
        {
            g.TranslateTransform(bounds.X, bounds.Y); g.ScaleTransform(bounds.Width / 224, bounds.Height / 144);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            switch (motif)
            {
                case ModuleMotif.ImageLayers: Images(g, ink, opacity); break;
                default: Workspace(g, ink, opacity); break;
            }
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
    private static void Images(Graphics g, Color ink, int opacity)
    {
        Frame(g, new(31, 30, 119, 86), -12, ink, opacity / 3, false);
        Frame(g, new(58, 26, 119, 86), -3, ink, opacity / 2, false);
        Frame(g, new(82, 37, 119, 86), 9, ink, opacity, true);
        using var line = Stroke(ink, opacity / 2, 1.3f);
        g.DrawBezier(line, 23, 112, 22, 136, 57, 136, 69, 133);
        g.DrawLines(line, [new(63, 129), new(70, 133), new(65, 139)]);
        g.DrawLine(line, 194, 15, 204, 15); g.DrawLine(line, 199, 10, 199, 20);
    }
    private static void Frame(Graphics g, RectangleF rect, float angle, Color ink, int opacity, bool image)
    {
        var state = g.Save();
        g.TranslateTransform(rect.X + rect.Width / 2, rect.Y + rect.Height / 2); g.RotateTransform(angle);
        var frame = new RectangleF(-rect.Width / 2, -rect.Height / 2, rect.Width, rect.Height);
        using var path = Rounded(frame, 8);
        using var fill = new LinearGradientBrush(frame, Color.FromArgb(opacity < 100 ? opacity / 9 : opacity * 2 / 3, ink), Color.FromArgb(opacity < 100 ? opacity / 12 : opacity / 4, ink), 65f);
        using var line = Stroke(ink, opacity, 2.6f);
        g.FillPath(fill, path); g.DrawPath(line, path);
        if (image)
        {
            using var mountainFill = new SolidBrush(Color.FromArgb(opacity * 3 / 5, ink));
            PointF[] ridge = [new(frame.X + 12, frame.Bottom - 13), new(frame.X + 44, frame.Y + 31),
                new(frame.X + 66, frame.Y + 53), new(frame.X + 82, frame.Y + 39), new(frame.Right - 12, frame.Bottom - 13)];
            g.FillPolygon(mountainFill, ridge); g.DrawLines(line, ridge);
            using var sun = new SolidBrush(Color.FromArgb(opacity / 2, ink));
            g.FillEllipse(sun, frame.Right - 35, frame.Y + 15, 11, 11);
        }
        g.Restore(state);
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
    // Compact marks retain the large illustration's motif, without its text-like
    // strokes, orbit, pins or other decorative details. A 40-unit square scales
    // uniformly and stays inside its bounds at every supported DPI.
    public static void DrawCompact(Graphics g, RectangleF bounds, ModuleMotif motif, Color ink, Color accent)
    {
        if (motif == ModuleMotif.Compass)
        {
            CompassArtwork.Draw(g, bounds, CompassGeometry.Default, ArtworkMode.Compact, ink, accent);
            return;
        }
        if (motif == ModuleMotif.XmlDocument)
        {
            XmlDocumentArtwork.Draw(g, bounds, ArtworkMode.Compact, ink, accent);
            return;
        }
        if (motif == ModuleMotif.DeskCalendar)
        {
            CalendarArtwork.Draw(g, bounds, CalendarGeometry.Default, ArtworkMode.Compact, ink, accent);
            return;
        }
        if (motif == ModuleMotif.Notebook)
        {
            MemoirArtwork.Draw(g, bounds, ArtworkMode.Compact, ink, accent);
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
            if (motif == ModuleMotif.ImageLayers)
            {
                using var back = Rounded(new(4, 7, 25, 23), 3);
                using var front = Rounded(new(11, 12, 25, 23), 3);
                using var backFill = new SolidBrush(Color.FromArgb(110, accent));
                using var frontFill = new LinearGradientBrush(new RectangleF(11, 12, 25, 23), Color.FromArgb(225, accent), Color.FromArgb(100, accent), 65f);
                g.FillPath(backFill, back); g.DrawPath(line, back); g.FillPath(frontFill, front); g.DrawPath(line, front);
                g.DrawLines(line, [new(14, 30), new(21, 22), new(26, 27), new(30, 23), new(34, 30)]);
                g.FillEllipse(fill, 28, 17, 3, 3);
            }
            else
            {
                g.DrawLine(line, 11, 11, 29, 11); g.DrawLine(line, 11, 11, 11, 29); g.DrawLine(line, 11, 29, 29, 29);
                foreach (PointF point in new PointF[] { new(6, 6), new(24, 6), new(6, 24), new(24, 24) })
                {
                    using var tile = Rounded(new(point.X, point.Y, 10, 10), 2.5f);
                    g.FillPath(fill, tile); g.DrawPath(line, tile);
                }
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
