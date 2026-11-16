using System.Drawing.Drawing2D;

namespace RadimHub.Shell.UI;

internal static class ModuleIllustration
{
    // Decorative artwork has no child controls, hit targets, tasks or animation timers.
    // The three compositions share a 224 x 144 coordinate space and scale with the card.
    public static void Draw(Graphics g, RectangleF bounds, ModuleVisualProfile profile, ShellPalette palette, bool emphasized)
    {
        var state = g.Save();
        try
        {
            g.TranslateTransform(bounds.X, bounds.Y); g.ScaleTransform(bounds.Width / 224, bounds.Height / 144);
            Color ink = profile.Ink(palette);
            int opacity = emphasized ? 210 : 140;
            switch (profile.Artwork)
            {
                case ModuleArtwork.Connections: Connections(g, ink, opacity); break;
                case ModuleArtwork.ImageLayers: Images(g, ink, opacity); break;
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
        g.DrawBezier(route, 40, 35, 76, 35, 57, 79, 104, 79);
        g.DrawBezier(route, 104, 79, 142, 79, 136, 30, 181, 30);
        g.DrawBezier(route, 104, 79, 151, 79, 154, 118, 194, 118);
        g.DrawBezier(route, 104, 79, 71, 79, 78, 127, 35, 127);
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
        using var path = HubDrawing.Rounded(rect, center ? 10 : 7);
        using var fill = new SolidBrush(Color.FromArgb(center ? opacity / 4 : opacity / 12, ink));
        using var border = Stroke(ink, center ? opacity : opacity * 3 / 4);
        g.FillPath(fill, path); g.DrawPath(border, path);
        if (center) HubDrawing.Icon(g, HubIcon.Hub, new(rect.X + 10, rect.Y + 10, 20, 20), Color.FromArgb(opacity, ink));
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
        using var path = HubDrawing.Rounded(frame, 8);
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
}
