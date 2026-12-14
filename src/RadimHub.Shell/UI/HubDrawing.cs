using System.Drawing.Drawing2D;

namespace RadimHub.Shell.UI;

// Simple glyphs of planned modules are temporary, not final module artwork.
public enum HubIcon { Hub, Links, Image, Back, Arrow, Settings, Info, Details, Document, Archive, Contacts, MindMap, Home, Tasks, More, Postcard, Cookbook }

internal static class HubDrawing
{
    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
    public static Font Font(float pixels, FontStyle style = FontStyle.Regular) =>
        new("Segoe UI", pixels, style, GraphicsUnit.Pixel);
    public static void Text(Graphics g, string text, Font font, Color color, RectangleF bounds,
        bool wrap = false, StringAlignment alignment = StringAlignment.Near, bool top = false)
    {
        using var brush = new SolidBrush(color);
        using var format = new StringFormat
        {
            Alignment = alignment, LineAlignment = top ? StringAlignment.Near : StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            // A top-aligned wrapped block shows only whole lines; the last visible one ends with an ellipsis.
            FormatFlags = wrap ? top ? StringFormatFlags.LineLimit : 0 : StringFormatFlags.NoWrap
        };
        g.DrawString(text, font, brush, bounds, format);
    }
    private static PointF[] GearOutline()
    {
        const float tip = 10.4f, root = 7.7f, tipHalf = 9 * MathF.PI / 180, rootHalf = 15 * MathF.PI / 180;
        var points = new PointF[32];
        for (int i = 0; i < 8; i++)
        {
            float a = i * MathF.PI / 4 - MathF.PI / 2;
            PointF At(float radius, float angle) => new(12 + radius * MathF.Cos(angle), 12 + radius * MathF.Sin(angle));
            points[i * 4] = At(root, a - rootHalf); points[i * 4 + 1] = At(tip, a - tipHalf);
            points[i * 4 + 2] = At(tip, a + tipHalf); points[i * 4 + 3] = At(root, a + rootHalf);
        }
        return points;
    }
    // All icons share a 24-unit grid, round strokes and no font/glyph dependency.
    public static void Icon(Graphics g, HubIcon icon, RectangleF bounds, Color color, float stroke = 1.7f)
    {
        var state = g.Save();
        g.TranslateTransform(bounds.X, bounds.Y);
        g.ScaleTransform(bounds.Width / 24, bounds.Height / 24);
        using var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(color);
        switch (icon)
        {
            case HubIcon.Hub:
                g.DrawLine(pen, 7, 7, 17, 7); g.DrawLine(pen, 7, 7, 7, 17); g.DrawLine(pen, 7, 17, 17, 17);
                g.FillRectangle(brush, 3, 3, 7, 7); g.FillRectangle(brush, 14, 3, 7, 7);
                g.FillRectangle(brush, 3, 14, 7, 7); g.FillRectangle(brush, 14, 14, 7, 7);
                break;
            case HubIcon.Links:
                g.DrawLine(pen, 5, 5, 5, 19); g.DrawLine(pen, 5, 8, 12, 8); g.DrawLine(pen, 5, 17, 12, 17);
                using (var top = Rounded(new(13, 4, 8, 7), 2)) g.DrawPath(pen, top);
                using (var bottom = Rounded(new(13, 13, 8, 7), 2)) g.DrawPath(pen, bottom);
                break;
            case HubIcon.Image:
                using (var frame = Rounded(new(3, 4, 18, 16), 3)) g.DrawPath(pen, frame);
                g.DrawEllipse(pen, 13.5f, 7, 3, 3);
                g.DrawLines(pen, [new(4, 17), new(9, 12), new(13, 16), new(16, 13), new(21, 18)]);
                break;
            case HubIcon.Back:
                g.DrawLines(pen, [new(10, 5), new(3, 12), new(10, 19)]); g.DrawLine(pen, 3, 12, 21, 12); break;
            case HubIcon.Arrow:
                g.DrawLine(pen, 4, 12, 20, 12); g.DrawLines(pen, [new(14, 6), new(20, 12), new(14, 18)]); break;
            case HubIcon.Settings:
                // One closed outline of 8 tapered teeth (like the Settings card artwork) and a hub ring; reads at 16 px.
                g.DrawPolygon(pen, GearOutline());
                g.DrawEllipse(pen, 8.6f, 8.6f, 6.8f, 6.8f); break;
            case HubIcon.Info:
                g.DrawEllipse(pen, 3, 3, 18, 18); g.FillEllipse(brush, 11, 6.5f, 2, 2);
                g.DrawLine(pen, 12, 11, 12, 17); break;
            case HubIcon.Details:
                g.DrawLine(pen, 5, 6, 19, 6); g.DrawLine(pen, 5, 12, 19, 12); g.DrawLine(pen, 5, 18, 14, 18); break;
            case HubIcon.Document:
                g.DrawPolygon(pen, [new(6, 3), new(14, 3), new(19, 8), new(19, 21), new(6, 21)]);
                g.DrawLines(pen, [new(14, 3), new(14, 8), new(19, 8)]);
                g.DrawLine(pen, 9, 13, 16, 13); g.DrawLine(pen, 9, 17, 14, 17); break;
            case HubIcon.Archive:
                using (var lid = Rounded(new(3, 4, 18, 5), 1.5f)) g.DrawPath(pen, lid);
                using (var box = Rounded(new(4.5f, 9, 15, 11), 2)) g.DrawPath(pen, box);
                g.DrawLine(pen, 10, 13, 14, 13); break;
            case HubIcon.Contacts:
                using (var card = Rounded(new(3, 5, 18, 14), 2.5f)) g.DrawPath(pen, card);
                g.DrawEllipse(pen, 6.8f, 8, 4.4f, 4.4f);
                g.DrawBezier(pen, 5.5f, 16.5f, 6.5f, 13.8f, 11.5f, 13.8f, 12.5f, 16.5f);
                g.DrawLine(pen, 14.5f, 10, 18, 10); g.DrawLine(pen, 14.5f, 14, 17, 14); break;
            case HubIcon.MindMap:
                g.DrawEllipse(pen, 2.5f, 9.5f, 7, 5);
                g.DrawBezier(pen, 9.5f, 12, 12.5f, 12, 12, 5, 15, 5);
                g.DrawLine(pen, 9.5f, 12, 15, 12);
                g.DrawBezier(pen, 9.5f, 12, 12.5f, 12, 12, 19, 15, 19);
                foreach (float y in new[] { 3.5f, 10.5f, 17.5f })
                    using (var node = Rounded(new(15, y, 6, 3), 1.5f)) g.DrawPath(pen, node);
                break;
            case HubIcon.Postcard:
                using (var card = Rounded(new(2.5f, 5, 19, 14), 2)) g.DrawPath(pen, card);
                g.DrawLine(pen, 12, 6, 12, 18);
                g.DrawEllipse(pen, 15, 8, 3.5f, 3.5f);
                g.DrawLine(pen, 14.5f, 15, 19, 15);
                g.DrawLines(pen, [new PointF(4.5f, 15), new PointF(7.5f, 11), new PointF(11, 16)]);
                break;
            case HubIcon.Cookbook:
                g.DrawLines(pen, [new PointF(12, 6), new PointF(9, 4), new PointF(3, 4), new PointF(3, 18),
                    new PointF(9, 18), new PointF(12, 20)]);
                g.DrawLines(pen, [new PointF(12, 6), new PointF(15, 4), new PointF(21, 4), new PointF(21, 18),
                    new PointF(15, 18), new PointF(12, 20)]);
                g.DrawLine(pen, 12, 6, 12, 20);
                g.DrawLine(pen, 6, 9, 9, 9);
                g.DrawLine(pen, 6, 12, 9, 12);
                g.DrawEllipse(pen, 15.5f, 7.5f, 2.5f, 3.5f);
                g.DrawLine(pen, 16.75f, 11, 16.75f, 15);
                break;
            case HubIcon.Home:
                g.DrawLines(pen, [new PointF(3.5f, 11.5f), new PointF(12, 4), new PointF(20.5f, 11.5f)]);
                g.DrawLines(pen, [new PointF(6, 9.5f), new PointF(6, 20), new PointF(18, 20), new PointF(18, 9.5f)]);
                g.DrawLines(pen, [new PointF(10, 20), new PointF(10, 14.5f), new PointF(14, 14.5f), new PointF(14, 20)]); break;
            case HubIcon.More:
                g.DrawLines(pen, [new PointF(6, 9.5f), new PointF(12, 15.5f), new PointF(18, 9.5f)]); break;
            case HubIcon.Tasks:
                g.DrawLines(pen, [new PointF(3.5f, 6.5f), new PointF(5.5f, 8.5f), new PointF(9, 5)]); g.DrawLine(pen, 12, 7, 20.5f, 7);
                g.DrawLines(pen, [new PointF(3.5f, 13.5f), new PointF(5.5f, 15.5f), new PointF(9, 12)]); g.DrawLine(pen, 12, 14, 20.5f, 14);
                g.DrawEllipse(pen, 4, 18.5f, 3, 3); g.DrawLine(pen, 12, 20, 18, 20); break;
        }
        g.Restore(state);
    }
}
