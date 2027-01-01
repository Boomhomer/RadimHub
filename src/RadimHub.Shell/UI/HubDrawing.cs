using System.Drawing.Drawing2D;

namespace RadimHub.Shell.UI;

// Simple glyphs of planned modules are temporary, not final module artwork.
public enum HubIcon { Hub, Links, Image, Back, Arrow, Settings, Info, Details, Document, Archive, Contacts, MindMap, Home, Tasks, More, Postcard, Cookbook, Harvester,
    Palette, Clock, Window, Power, Restore, Pulse, Storage, History, Folder, Shield, Cards, Warning, Singularity, Search, Sun, Moon, Arcade }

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
    /// <summary>The Settings gear on the 24-unit grid: eight trapezoid teeth between the root and tip radius.</summary>
    internal static GraphicsPath Gear(float cx = 12, float cy = 12, float root = 7.4f, float tip = 10.4f, int teeth = 8)
    {
        var points = new List<PointF>();
        double step = 2 * Math.PI / teeth;
        (double Offset, float Radius)[] profile = [(-.36, root), (-.2, tip), (.2, tip), (.36, root)];
        for (int i = 0; i < teeth; i++)
        {
            double a = i * step - Math.PI / 2;
            foreach (var (offset, radius) in profile)
                points.Add(new(cx + radius * (float)Math.Cos(a + offset * step), cy + radius * (float)Math.Sin(a + offset * step)));
        }
        var path = new GraphicsPath();
        path.AddPolygon(points.ToArray());
        return path;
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
                // SET-A: one geometric gear (eight trapezoid teeth, round hub) for the header, the Settings tab and module
                // cards; a single closed outline stays readable at 16 px and uses the same stroke as the other icons.
                using (var gear = Gear()) g.DrawPath(pen, gear);
                g.DrawEllipse(pen, 8.6f, 8.6f, 6.8f, 6.8f); break;
            case HubIcon.Palette:
                g.DrawBezier(pen, 12, 3.5f, 6, 3.5f, 3, 7.5f, 3, 12);
                g.DrawBezier(pen, 3, 12, 3, 17.5f, 7.5f, 20.5f, 11.5f, 20.5f);
                g.DrawBezier(pen, 11.5f, 20.5f, 14, 20.5f, 13.5f, 17, 15.5f, 16);
                g.DrawBezier(pen, 15.5f, 16, 18, 15, 21, 16, 21, 11.5f);
                g.DrawBezier(pen, 21, 11.5f, 21, 7, 17.5f, 3.5f, 12, 3.5f);
                g.FillEllipse(brush, 7, 10, 2.4f, 2.4f); g.FillEllipse(brush, 10.3f, 6.4f, 2.4f, 2.4f); g.FillEllipse(brush, 14.8f, 7.6f, 2.4f, 2.4f);
                break;
            case HubIcon.Search:
                g.DrawEllipse(pen, 4.5f, 4.5f, 11.5f, 11.5f);
                g.DrawLine(pen, 14.5f, 14.5f, 20, 20);
                break;
            case HubIcon.Sun:
                g.DrawEllipse(pen, 8, 8, 8, 8);
                for (int r = 0; r < 8; r++)
                {
                    double ang = r * Math.PI / 4;
                    g.DrawLine(pen, 12 + (float)(6.2 * Math.Cos(ang)), 12 + (float)(6.2 * Math.Sin(ang)),
                        12 + (float)(9.2 * Math.Cos(ang)), 12 + (float)(9.2 * Math.Sin(ang)));
                }
                break;
            case HubIcon.Moon:
                g.DrawArc(pen, 5, 4.5f, 14, 15, 35, 225);
                g.DrawArc(pen, 9.5f, 5.5f, 11, 11.5f, 70, 175);
                break;
            case HubIcon.Clock:
                g.DrawEllipse(pen, 3, 3, 18, 18); g.DrawLines(pen, [new PointF(12, 7), new PointF(12, 12), new PointF(15.5f, 14)]); break;
            case HubIcon.Window:
                using (var window = Rounded(new(3, 4.5f, 18, 15), 2.5f)) g.DrawPath(pen, window);
                g.DrawLine(pen, 3, 8.5f, 21, 8.5f); g.FillEllipse(brush, 5.2f, 5.8f, 1.6f, 1.6f); g.FillEllipse(brush, 7.8f, 5.8f, 1.6f, 1.6f); break;
            case HubIcon.Power:
                g.DrawArc(pen, 4, 4.5f, 16, 16, -60, 300); g.DrawLine(pen, 12, 3, 12, 11); break;
            case HubIcon.Restore:
                g.DrawArc(pen, 4, 4, 16, 16, 200, 290);
                g.DrawLines(pen, [new PointF(3.2f, 4.5f), new PointF(4.6f, 9.2f), new PointF(9.2f, 8)]);
                g.DrawLines(pen, [new PointF(12, 8), new PointF(12, 12), new PointF(14.8f, 13.8f)]); break;
            case HubIcon.Pulse:
                g.DrawLines(pen, [new PointF(2.5f, 12.5f), new PointF(7, 12.5f), new PointF(9.5f, 6), new PointF(13.5f, 18.5f),
                    new PointF(16, 12.5f), new PointF(21.5f, 12.5f)]); break;
            case HubIcon.Storage:
                using (var upper = Rounded(new(3.5f, 4, 17, 7), 2)) g.DrawPath(pen, upper);
                using (var lower = Rounded(new(3.5f, 13, 17, 7), 2)) g.DrawPath(pen, lower);
                g.FillEllipse(brush, 15.5f, 6.7f, 1.8f, 1.8f); g.FillEllipse(brush, 15.5f, 15.7f, 1.8f, 1.8f); break;
            case HubIcon.History:
                g.DrawLine(pen, 7, 4, 7, 20); g.FillEllipse(brush, 5, 5, 4, 4); g.FillEllipse(brush, 5, 15, 4, 4);
                g.DrawLine(pen, 11, 7, 20, 7); g.DrawLine(pen, 11, 10.5f, 17, 10.5f); g.DrawLine(pen, 11, 17, 20, 17); break;
            case HubIcon.Folder:
                g.DrawLines(pen, [new PointF(3, 18), new PointF(3, 6), new PointF(9, 6), new PointF(11, 8.5f), new PointF(21, 8.5f),
                    new PointF(21, 18), new PointF(3, 18)]); break;
            case HubIcon.Shield:
                g.DrawLines(pen, [new PointF(12, 3), new PointF(19.5f, 6), new PointF(19.5f, 11.5f)]);
                g.DrawBezier(pen, 19.5f, 11.5f, 19.5f, 16.5f, 16, 19.5f, 12, 21);
                g.DrawBezier(pen, 12, 21, 8, 19.5f, 4.5f, 16.5f, 4.5f, 11.5f);
                g.DrawLines(pen, [new PointF(4.5f, 11.5f), new PointF(4.5f, 6), new PointF(12, 3)]);
                g.DrawLines(pen, [new PointF(8.8f, 12), new PointF(11.2f, 14.4f), new PointF(15.4f, 9.6f)]); break;
            case HubIcon.Cards:
                using (var c1 = Rounded(new(3, 4, 8, 7), 2)) g.DrawPath(pen, c1);
                using (var c2 = Rounded(new(13, 4, 8, 7), 2)) g.DrawPath(pen, c2);
                using (var c3 = Rounded(new(3, 13, 8, 7), 2)) g.DrawPath(pen, c3);
                using (var c4 = Rounded(new(13, 13, 8, 7), 2)) g.DrawPath(pen, c4); break;
            case HubIcon.Warning:
                g.DrawPolygon(pen, [new PointF(12, 3.5f), new PointF(21, 19.5f), new PointF(3, 19.5f)]);
                g.DrawLine(pen, 12, 9.5f, 12, 13.5f); g.FillEllipse(brush, 11, 15.6f, 2, 2); break;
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
            case HubIcon.Singularity:
                // SG-ART: event horizon disk, center chip and four swirling PCB traces on the 24x24 grid.
                g.DrawEllipse(pen, 3.5f, 3.5f, 17f, 17f);
                g.DrawRectangle(pen, 10.25f, 10.25f, 3.5f, 3.5f);
                g.DrawLines(pen, [new PointF(9f, 3.5f), new PointF(9f, 6f), new PointF(10.6f, 7.6f), new PointF(10.6f, 10.25f)]);
                g.DrawLines(pen, [new PointF(20.5f, 9f), new PointF(18f, 9f), new PointF(16.4f, 10.6f), new PointF(13.75f, 10.6f)]);
                g.DrawLines(pen, [new PointF(15f, 20.5f), new PointF(15f, 18f), new PointF(13.4f, 16.4f), new PointF(13.4f, 13.75f)]);
                g.DrawLines(pen, [new PointF(3.5f, 15f), new PointF(6f, 15f), new PointF(7.6f, 13.4f), new PointF(10.25f, 13.4f)]);
                break;
            case HubIcon.Contacts:
                using (var card = Rounded(new(3, 5, 18, 14), 2.5f)) g.DrawPath(pen, card);
                g.DrawEllipse(pen, 6.8f, 8, 4.4f, 4.4f);
                g.DrawBezier(pen, 5.5f, 16.5f, 6.5f, 13.8f, 11.5f, 13.8f, 12.5f, 16.5f);
                g.DrawLine(pen, 14.5f, 10, 18, 10); g.DrawLine(pen, 14.5f, 14, 17, 14); break;
            case HubIcon.MindMap:
                // MM-ART: two brain hemispheres with lobe creases on the 24x24 grid (no chip/traces at 16 px).
                foreach (bool mirror in new[] { false, true })
                {
                    float X(float x) => mirror ? 24f - x : x;
                    using var hemi = new GraphicsPath();
                    hemi.AddBezier(X(11f), 4.5f, X(9.5f), 3.5f, X(7f), 3.8f, X(6.2f), 5.6f);
                    hemi.AddBezier(X(6.2f), 5.6f, X(4.3f), 5.6f, X(3f), 7.4f, X(3.6f), 9.2f);
                    hemi.AddBezier(X(3.6f), 9.2f, X(2.2f), 10.2f, X(2f), 12.6f, X(3.4f), 13.8f);
                    hemi.AddBezier(X(3.4f), 13.8f, X(2.6f), 15.6f, X(3.6f), 17.8f, X(5.6f), 18.2f);
                    hemi.AddBezier(X(5.6f), 18.2f, X(6f), 20.2f, X(8.4f), 21.2f, X(10.2f), 20.2f);
                    hemi.AddLine(X(10.2f), 20.2f, X(11f), 19.6f);
                    hemi.CloseFigure();
                    g.DrawPath(pen, hemi);
                    g.DrawBezier(pen, X(6.2f), 5.6f, X(6.4f), 7f, X(7.4f), 7.8f, X(8.6f), 7.8f);
                    g.DrawBezier(pen, X(3.6f), 9.2f, X(4.6f), 10f, X(6f), 10.1f, X(7f), 9.4f);
                    g.DrawBezier(pen, X(3.4f), 13.8f, X(4.6f), 13.6f, X(5.6f), 14.2f, X(6f), 15.4f);
                    g.DrawLine(pen, X(11f), 12f, X(8.6f), 12f);
                }
                break;
            case HubIcon.Postcard:
                using (var card = Rounded(new(2.5f, 5, 19, 14), 2)) g.DrawPath(pen, card);
                g.DrawLine(pen, 12, 6, 12, 18);
                g.DrawEllipse(pen, 15, 8, 3.5f, 3.5f);
                g.DrawLine(pen, 14.5f, 15, 19, 15);
                g.DrawLines(pen, [new PointF(4.5f, 15), new PointF(7.5f, 11), new PointF(11, 16)]);
                break;
            case HubIcon.Cookbook:
                // docs/evidence/cookbook-artwork/cookbook-hubicon.svg
                using (var pot = new GraphicsPath())
                {
                    pot.AddLine(19, 11.5f, 19, 18);
                    pot.AddArc(14, 15.5f, 5, 5, 0, 90);
                    pot.AddArc(5, 15.5f, 5, 5, 90, 90);
                    pot.AddLine(5, 18, 5, 11.5f);
                    g.DrawPath(pen, pot);
                }
                g.DrawLine(pen, 3.5f, 11.5f, 20.5f, 11.5f);
                g.DrawLine(pen, 5, 14.5f, 2.8f, 14.5f);
                g.DrawLine(pen, 19, 14.5f, 21.2f, 14.5f);
                g.DrawRectangle(pen, 10.25f, 14.25f, 3.5f, 3.5f);
                g.DrawLines(pen, [new PointF(8, 8.5f), new PointF(8, 7), new PointF(6.5f, 5.5f), new PointF(6.5f, 3.5f)]);
                g.DrawLine(pen, 12, 8.5f, 12, 3.5f);
                g.DrawLines(pen, [new PointF(16, 8.5f), new PointF(16, 7), new PointF(17.5f, 5.5f), new PointF(17.5f, 3.5f)]);
                break;
            case HubIcon.Harvester:
                // docs/evidence/harvester-artwork/harvester-hubicon.svg: a crate with a collected document and picture.
                g.DrawPolygon(pen, [new PointF(3, 12), new PointF(21, 12), new PointF(19.5f, 20.5f), new PointF(4.5f, 20.5f)]);
                g.DrawRectangle(pen, 10.25f, 14.5f, 3.5f, 3);
                using (var sheets = new GraphicsPath())
                {
                    sheets.AddLine(5, 12, 5, 5.5f);
                    sheets.AddArc(5, 4, 3, 3, 180, 90);
                    sheets.AddLine(6.5f, 4, 9.5f, 4);
                    sheets.StartFigure();
                    sheets.AddLine(9.5f, 12, 9.5f, 4.5f);
                    sheets.AddArc(9.5f, 3, 3, 3, 180, 90);
                    sheets.AddArc(16, 3, 3, 3, 270, 90);
                    sheets.AddLine(19, 4.5f, 19, 12);
                    g.DrawPath(pen, sheets);
                }
                g.DrawLines(pen, [new PointF(11.8f, 9.5f), new PointF(14, 6.5f), new PointF(16.7f, 9.5f)]);
                break;
            case HubIcon.Arcade:
                using (var pad = Rounded(new RectangleF(3, 7, 18, 11), 4)) g.DrawPath(pen, pad);
                g.DrawLine(pen, 6.5f, 12.5f, 10.5f, 12.5f);
                g.DrawLine(pen, 8.5f, 10.5f, 8.5f, 14.5f);
                g.DrawEllipse(pen, 14.5f, 10.2f, 1.8f, 1.8f);
                g.DrawEllipse(pen, 16.5f, 12.4f, 1.8f, 1.8f);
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
