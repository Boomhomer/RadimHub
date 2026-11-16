using System.Drawing.Drawing2D;

namespace RadimHub.VisualIdentity;

internal enum ArtworkMode { Hero, Background, Compact }
internal sealed record ConnectionNode(PointF Position, float Size, float Radius, bool IsHub = false);
internal sealed record ConnectionLink(int From, int To, bool Secondary = false);

// All positions, sizes, corners, topology and curve shape live in this model.
// Render modes only project/style it; none keeps its own node coordinates.
internal sealed record ConnectionGeometry(SizeF Canvas, IReadOnlyList<ConnectionNode> Nodes,
    IReadOnlyList<ConnectionLink> Links, float Bend)
{
    public static ConnectionGeometry Default { get; } = new(new(224, 144),
        Array.AsReadOnly<ConnectionNode>([
            new(new(112, 72), 40, 10, true),
            new(new(28, 28), 24, 6), new(new(196, 28), 24, 6),
            new(new(196, 116), 24, 6), new(new(28, 116), 24, 6)]),
        Array.AsReadOnly<ConnectionLink>([
            new(0, 1), new(0, 2), new(0, 3), new(0, 4),
            new(1, 4, true), new(2, 3, true)]), .5f);
}

internal static class ConnectionArtwork
{
    public static void Draw(Graphics g, RectangleF bounds, ConnectionGeometry geometry,
        ArtworkMode mode, Color ink, Color accent, bool emphasized = false)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        bool compact = mode == ArtworkMode.Compact;
        SizeF canvas = compact ? new(40, 40) : geometry.Canvas;
        float scale = mode == ArtworkMode.Background
            ? Math.Max(bounds.Width / canvas.Width, bounds.Height / canvas.Height)
            : Math.Min(bounds.Width / canvas.Width, bounds.Height / canvas.Height);
        var state = g.Save();
        try
        {
            g.SetClip(bounds, CombineMode.Intersect);
            g.TranslateTransform(bounds.X + (bounds.Width - canvas.Width * scale) / 2,
                bounds.Y + (bounds.Height - canvas.Height * scale) / 2);
            g.ScaleTransform(scale, scale); g.SmoothingMode = SmoothingMode.AntiAlias;
            PointF Position(ConnectionNode node) => compact
                ? new(node.Position.X / geometry.Canvas.Width * 40, node.Position.Y / geometry.Canvas.Height * 40)
                : node.Position;
            float NodeSize(ConnectionNode node) => node.Size * (compact ? .3f : 1);
            int opacity = compact ? 255 : mode == ArtworkMode.Background ? 114 : emphasized ? 235 : 190;
            using var primary = new Pen(Color.FromArgb(opacity, ink), 1.8f)
                { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            using var secondary = new Pen(Color.FromArgb(opacity / 3, ink), 1)
                { StartCap = LineCap.Round, EndCap = LineCap.Round };
            foreach (ConnectionLink link in geometry.Links)
            {
                if (compact && link.Secondary) continue;
                ConnectionNode from = geometry.Nodes[link.From], to = geometry.Nodes[link.To];
                PointF a = Position(from), b = Position(to);
                float dx = Math.Sign(b.X - a.X), dy = Math.Sign(b.Y - a.Y);
                if (link.Secondary)
                {
                    PointF Port(PointF center, PointF target, float side)
                    {
                        float x = target.X - center.X, y = target.Y - center.Y;
                        float distance = Math.Max(Math.Abs(x), Math.Abs(y));
                        return distance == 0 ? center : new(center.X + x * side / (2 * distance), center.Y + y * side / (2 * distance));
                    }
                    g.DrawLine(secondary, Port(a, b, NodeSize(from)), Port(b, a, NodeSize(to)));
                    continue;
                }
                PointF start = new(a.X + dx * NodeSize(from) / 2, a.Y + dy * NodeSize(from) * .24f);
                PointF end = new(b.X - dx * NodeSize(to) / 2, b.Y);
                float middle = start.X + (end.X - start.X) * geometry.Bend;
                g.DrawBezier(primary, start, new(middle, start.Y), new(middle, end.Y), end);
            }
            foreach (ConnectionNode node in geometry.Nodes)
            {
                PointF center = Position(node); float size = NodeSize(node);
                float radius = node.Radius * (compact ? .3f : 1);
                using var shape = Rounded(new(center.X - size / 2, center.Y - size / 2, size, size), radius);
                int fillOpacity = compact ? 255 : node.IsHub ? opacity / 3 : opacity / 7;
                using var fill = new SolidBrush(Color.FromArgb(fillOpacity, accent));
                using var outline = new Pen(Color.FromArgb(opacity, ink), compact || node.IsHub ? 1.8f : 1.4f);
                g.FillPath(fill, shape); g.DrawPath(outline, shape);
                if (!compact && node.IsHub)
                {
                    float core = size * .25f;
                    using var coreShape = Rounded(new(center.X - core / 2, center.Y - core / 2, core, core), radius / 3);
                    using var coreFill = new SolidBrush(Color.FromArgb(opacity, ink)); g.FillPath(coreFill, coreShape);
                }
            }
        }
        finally { g.Restore(state); }
    }
    private static GraphicsPath Rounded(RectangleF rect, float radius)
    {
        var path = new GraphicsPath(); float d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        path.AddArc(rect.X, rect.Y, d, d, 180, 90); path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90); path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure(); return path;
    }
}
