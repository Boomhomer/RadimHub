using System.Drawing.Drawing2D;

namespace RadimHub.VisualIdentity;

internal static class ModuleArtworkDrawing
{
    private static readonly PointF Center = new(104, 79);
    private static readonly PointF[] Satellites = [new(40, 35), new(181, 30), new(194, 118), new(35, 127)];
    // Decorative artwork has no child controls, hit targets, tasks or animation timers.
    // The three compositions share a 224 x 144 coordinate space and scale with the card.
    public static void DrawIllustration(Graphics g, RectangleF bounds, ModuleMotif motif, Color ink, bool emphasized)
    {
        var state = g.Save();
        try
        {
            g.TranslateTransform(bounds.X, bounds.Y); g.ScaleTransform(bounds.Width / 224, bounds.Height / 144);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int opacity = emphasized ? 210 : 140;
            switch (motif)
            {
                case ModuleMotif.Connections: Connections(g, ink, opacity); break;
                case ModuleMotif.ImageLayers: Images(g, ink, opacity); break;
                default: Workspace(g, ink, opacity); break;
            }
        }
        finally { g.Restore(state); }
    }
    private static Pen Stroke(Color ink, int opacity, float width = 1.5f) =>
        new(Color.FromArgb(opacity, ink), width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
    private static void Connections(Graphics g, Color ink, int opacity)
    {
        using var route = Stroke(ink, opacity, 1.8f);
        using var faint = Stroke(ink, opacity / 4, 1);
        g.DrawBezier(route, Satellites[0], new(76, 35), new(57, 79), Center);
        g.DrawBezier(route, Center, new(142, 79), new(136, 30), Satellites[1]);
        g.DrawBezier(route, Center, new(151, 79), new(154, 118), Satellites[2]);
        g.DrawBezier(route, Center, new(71, 79), new(78, 127), Satellites[3]);
        g.DrawBezier(faint, 43, 35, 109, -9, 171, -2, 194, 118);
        g.DrawBezier(faint, 35, 127, 115, 155, 154, 151, 194, 118);
        Node(g, new(24, 21, 30, 28), ink, opacity, false);
        Node(g, new(166, 16, 30, 28), ink, opacity, false);
        Node(g, new(179, 104, 30, 28), ink, opacity, false);
        Node(g, new(21, 113, 28, 26), ink, opacity, false);
        Node(g, new(84, 59, 40, 40), ink, opacity, true);
        using var dot = new SolidBrush(Color.FromArgb(opacity, ink));
        g.FillEllipse(dot, 66, 50, 4, 4); g.FillEllipse(dot, 143, 47, 4, 4);
        g.FillEllipse(dot, 151, 99, 4, 4);
        using var pin = Stroke(ink, opacity / 2, 1);
        g.DrawLine(pin, 208, 57, 216, 57); g.DrawLine(pin, 212, 53, 212, 61);
    }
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
        using var fill = new SolidBrush(Color.FromArgb(opacity / 9, ink));
        using var line = Stroke(ink, opacity);
        g.FillPath(fill, path); g.DrawPath(line, path);
        if (image)
        {
            using var mountainFill = new SolidBrush(Color.FromArgb(opacity / 5, ink));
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
        float scale = Math.Min(bounds.Width, bounds.Height) / 40;
        if (scale <= 0) return;
        var state = g.Save();
        try
        {
            g.TranslateTransform(bounds.X + (bounds.Width - 40 * scale) / 2, bounds.Y + (bounds.Height - 40 * scale) / 2);
            g.ScaleTransform(scale, scale); g.SmoothingMode = SmoothingMode.AntiAlias;
            using var line = Stroke(ink, 255, 1.8f);
            using var fill = new SolidBrush(accent);
            if (motif == ModuleMotif.Connections)
            {
                // The same five anchors as the large composition, rebalanced into
                // a square. Connections remain visible; the central node is dominant.
                PointF Compact(PointF point) => new(point.X / 224 * 40, point.Y / 144 * 40);
                PointF center = Compact(Center);
                foreach (PointF anchor in Satellites)
                {
                    PointF point = Compact(anchor);
                    g.DrawBezier(line, point, new(center.X, point.Y), new(point.X, center.Y), center);
                }
                foreach (PointF anchor in Satellites)
                {
                    PointF point = Compact(anchor);
                    using var node = Rounded(new(point.X - 3, point.Y - 3, 6, 6), 1.7f);
                    g.FillPath(fill, node); g.DrawPath(line, node);
                }
                using var hub = Rounded(new(center.X - 6, center.Y - 6, 12, 12), 3);
                g.FillPath(fill, hub); g.DrawPath(line, hub);
            }
            else if (motif == ModuleMotif.ImageLayers)
            {
                using var back = Rounded(new(4, 7, 25, 23), 3);
                using var front = Rounded(new(11, 12, 25, 23), 3);
                g.DrawPath(line, back); g.DrawPath(line, front);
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
