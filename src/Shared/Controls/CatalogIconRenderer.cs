using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace RadimHub.Controls;

/// <summary>Colors and stroke of a catalog icon. <paramref name="Paper"/> is the surface the icon lies on.</summary>
public sealed record CatalogIconStyle(Color Ink, Color Paper, bool Dark)
{
    /// <summary>Stroke width in units of the 16-unit grid.</summary>
    public float Stroke { get; init; } = 1.5f;
    /// <summary>A chosen color for the layers without a fixed one, for example a colored flag.</summary>
    public Color? Tint { get; init; }
    /// <summary>High contrast: only <see cref="Ink"/> and <see cref="Paper"/> are used, symbols on badges stay readable.</summary>
    public bool Mono { get; init; }
}

/// <summary>Draws icons of <see cref="IconCatalog"/> with GDI+. Safe to call from several threads, each with its own Graphics.</summary>
public static class CatalogIconRenderer
{
    private const float Grid = 16f;
    // A stroke this short is a dot; GDI+ does not draw round caps on it reliably.
    private const float DotLength = .05f;
    private static readonly CatalogIconLayer[] Missing = [new(false, "M3 3h10v10H3zM6 8h4")];

    private sealed record Shape(PointF[] Points, byte[] Types, PointF[] Dots);

    // Only catalog layers are cached, so the size is bounded by the catalog.
    private static readonly ConcurrentDictionary<string, Shape> Shapes = new(StringComparer.Ordinal);

    /// <summary>Draws the icon centered in the box as a square. An unknown ID draws a neutral placeholder and returns false.</summary>
    public static bool Draw(Graphics g, string? id, RectangleF box, CatalogIconStyle style)
    {
        ArgumentNullException.ThrowIfNull(g);
        ArgumentNullException.ThrowIfNull(style);
        var icon = IconCatalog.Find(id);
        float size = Math.Min(box.Width, box.Height);
        if (!(size > 0)) return icon != null;
        float unit = size / Grid;
        var state = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using var matrix = new Matrix(unit, 0, 0, unit, box.X + (box.Width - size) / 2f, box.Y + (box.Height - size) / 2f);
            foreach (var layer in icon?.Layers ?? Missing)
            {
                var shape = Shapes.GetOrAdd(layer.Data, Build);
                var color = ColorOf(layer.Tone, icon?.Accent ?? default, style);
                using var brush = new SolidBrush(color);
                if (shape.Points.Length > 0)
                {
                    using var path = new GraphicsPath(shape.Points, shape.Types, FillMode.Winding);
                    path.Transform(matrix);
                    if (layer.Filled) g.FillPath(brush, path);
                    else
                    {
                        using var pen = new Pen(color, style.Stroke * layer.Weight * unit)
                            { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                        g.DrawPath(pen, path);
                    }
                }
                if (layer.Filled || shape.Dots.Length == 0) continue;
                var dots = (PointF[])shape.Dots.Clone();
                matrix.TransformPoints(dots);
                float d = style.Stroke * layer.Weight * unit;
                foreach (var p in dots) g.FillEllipse(brush, p.X - d / 2f, p.Y - d / 2f, d, d);
            }
        }
        finally { g.Restore(state); }
        return icon != null;
    }

    private static Color ColorOf(CatalogTone tone, CatalogTone accent, CatalogIconStyle style)
    {
        if (style.Mono) return tone.Kind is CatalogToneKind.Paper or CatalogToneKind.On ? style.Paper : style.Ink;
        if (tone.Kind == CatalogToneKind.Ink)
        {
            if (style.Tint is { } tint) return tint;
            tone = accent;
        }
        return tone.Kind switch
        {
            CatalogToneKind.Paper => style.Paper,
            CatalogToneKind.On => Color.White,
            CatalogToneKind.Fixed => Color.FromArgb(255, Color.FromArgb(style.Dark ? tone.Dark : tone.Light)),
            _ => style.Ink
        };
    }

    /// <summary>Converts SVG path data to a path in the same units; the caller disposes it.
    /// Commands M, L, H, V, C, S, Q, A and Z are supported, anything else throws <see cref="FormatException"/>.</summary>
    public static GraphicsPath CreatePath(string data)
    {
        var path = new GraphicsPath(FillMode.Winding);
        try
        {
            foreach (var figure in Parse(data)) figure.AddTo(path);
            return path;
        }
        catch { path.Dispose(); throw; }
    }

    private static Shape Build(string data)
    {
        using var path = new GraphicsPath(FillMode.Winding);
        var dots = new List<PointF>();
        foreach (var figure in Parse(data))
        {
            if (figure.IsDot) dots.Add(figure.Start);
            else figure.AddTo(path);
        }
        return path.PointCount == 0 ? new([], [], [.. dots]) : new(path.PathPoints, path.PathTypes, [.. dots]);
    }

    /// <summary>A figure as a start point and cubic or straight segments.</summary>
    private sealed class Figure(PointF start)
    {
        public PointF Start { get; } = start;
        public List<PointF[]> Segments { get; } = [];
        public bool Closed { get; set; }
        public bool IsDot => !Closed && Segments.All(s => s.All(p =>
            Math.Abs(p.X - Start.X) <= DotLength && Math.Abs(p.Y - Start.Y) <= DotLength));

        public void AddTo(GraphicsPath path)
        {
            path.StartFigure();
            var from = Start;
            foreach (var s in Segments)
            {
                if (s.Length == 1) path.AddLine(from, s[0]);
                else path.AddBezier(from, s[0], s[1], s[2]);
                from = s[^1];
            }
            if (Closed) path.CloseFigure();
        }
    }

    private static List<Figure> Parse(string data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var figures = new List<Figure>();
        Figure? figure = null;
        int i = 0;
        char command = '\0', previous = '\0';
        double x = 0, y = 0, startX = 0, startY = 0, controlX = 0, controlY = 0;

        FormatException Bad(string what) => new($"Neplatná data ikony na pozici {i}: {what}.");
        void Skip() { while (i < data.Length && (data[i] is ' ' or ',' or '\t' or '\r' or '\n')) i++; }
        double Number()
        {
            Skip();
            int from = i;
            if (i < data.Length && data[i] is '-' or '+') i++;
            int digits = 0;
            while (i < data.Length && char.IsAsciiDigit(data[i])) { i++; digits++; }
            if (i < data.Length && data[i] == '.')
            {
                i++;
                while (i < data.Length && char.IsAsciiDigit(data[i])) { i++; digits++; }
            }
            if (digits == 0) throw Bad("chybí číslo");
            return double.Parse(data.AsSpan(from, i - from), NumberStyles.Float, CultureInfo.InvariantCulture);
        }
        bool Flag()
        {
            Skip();
            if (i >= data.Length || data[i] is not ('0' or '1')) throw Bad("příznak oblouku musí být 0 nebo 1");
            return data[i++] == '1';
        }
        static PointF P(double px, double py) => new((float)px, (float)py);
        Figure Open()
        {
            if (figure != null) return figure;
            // After Z a drawing command continues from the start of the closed figure.
            figures.Add(figure = new Figure(P(x, y)));
            return figure;
        }

        Skip();
        if (i >= data.Length) throw Bad("prázdná data");
        while (true)
        {
            Skip();
            if (i >= data.Length) break;
            if (char.IsAsciiLetter(data[i])) command = data[i++];
            else if (command is '\0' or 'Z' or 'z') throw Bad("chybí příkaz");
            // Coordinates repeated after a move are lines.
            else if (command == 'M') command = 'L';
            else if (command == 'm') command = 'l';
            char kind = char.ToUpperInvariant(command);
            if (previous == '\0' && kind != 'M') throw Bad("data musí začínat příkazem M");
            bool relative = char.IsAsciiLetterLower(command);
            double bx = relative ? x : 0, by = relative ? y : 0;
            switch (kind)
            {
                case 'M':
                    x = startX = bx + Number(); y = startY = by + Number();
                    figures.Add(figure = new Figure(P(x, y)));
                    break;
                case 'L':
                    Open(); x = bx + Number(); y = by + Number(); figure!.Segments.Add([P(x, y)]);
                    break;
                case 'H':
                    Open(); x = bx + Number(); figure!.Segments.Add([P(x, y)]);
                    break;
                case 'V':
                    Open(); y = by + Number(); figure!.Segments.Add([P(x, y)]);
                    break;
                case 'C':
                case 'S':
                {
                    Open();
                    double x1 = x, y1 = y;
                    if (kind == 'C') { x1 = bx + Number(); y1 = by + Number(); }
                    else if (previous is 'C' or 'S') { x1 = 2 * x - controlX; y1 = 2 * y - controlY; }
                    controlX = bx + Number(); controlY = by + Number();
                    x = bx + Number(); y = by + Number();
                    figure!.Segments.Add([P(x1, y1), P(controlX, controlY), P(x, y)]);
                    break;
                }
                case 'Q':
                {
                    Open();
                    double qx = bx + Number(), qy = by + Number(), ex = bx + Number(), ey = by + Number();
                    figure!.Segments.Add([P(x + (qx - x) * 2 / 3, y + (qy - y) * 2 / 3), P(ex + (qx - ex) * 2 / 3, ey + (qy - ey) * 2 / 3), P(ex, ey)]);
                    x = ex; y = ey;
                    break;
                }
                case 'A':
                {
                    Open();
                    double rx = Math.Abs(Number()), ry = Math.Abs(Number()), angle = Number();
                    bool large = Flag(), sweep = Flag();
                    double ex = bx + Number(), ey = by + Number();
                    AddArc(figure!.Segments, x, y, rx, ry, angle, large, sweep, ex, ey);
                    x = ex; y = ey;
                    break;
                }
                case 'Z':
                    if (figure == null) throw Bad("není co uzavřít");
                    figure.Closed = true; figure = null; x = startX; y = startY;
                    break;
                default:
                    throw Bad($"nepodporovaný příkaz {command}");
            }
            previous = kind;
        }
        return figures;
    }

    /// <summary>Endpoint to center conversion of SVG 1.1 (F.6.5, F.6.6), then one cubic per quarter turn at most.</summary>
    private static void AddArc(List<PointF[]> segments, double x1, double y1, double rx, double ry, double angle,
        bool large, bool sweep, double x2, double y2)
    {
        if (x1 == x2 && y1 == y2) return;
        if (rx == 0 || ry == 0) { segments.Add([new((float)x2, (float)y2)]); return; }
        double phi = angle * Math.PI / 180, cos = Math.Cos(phi), sin = Math.Sin(phi);
        double dx = (x1 - x2) / 2, dy = (y1 - y2) / 2;
        double px = cos * dx + sin * dy, py = -sin * dx + cos * dy;
        double scale = px * px / (rx * rx) + py * py / (ry * ry);
        if (scale > 1) { rx *= Math.Sqrt(scale); ry *= Math.Sqrt(scale); }
        double a = rx * rx * py * py + ry * ry * px * px;
        double k = Math.Sqrt(Math.Max(0, (rx * rx * ry * ry - a) / a)) * (large == sweep ? -1 : 1);
        double cxp = k * rx * py / ry, cyp = -k * ry * px / rx;
        double cx = cos * cxp - sin * cyp + (x1 + x2) / 2, cy = sin * cxp + cos * cyp + (y1 + y2) / 2;
        double from = Math.Atan2((py - cyp) / ry, (px - cxp) / rx);
        double turn = Math.Atan2((-py - cyp) / ry, (-px - cxp) / rx) - from;
        if (sweep && turn < 0) turn += 2 * Math.PI;
        else if (!sweep && turn > 0) turn -= 2 * Math.PI;
        int parts = Math.Max(1, (int)Math.Ceiling(Math.Abs(turn) / (Math.PI / 2) - 1e-3));
        double step = turn / parts, t = 4.0 / 3 * Math.Tan(step / 4);
        PointF At(double u, double v) => new((float)(cx + cos * rx * u - sin * ry * v), (float)(cy + sin * rx * u + cos * ry * v));
        for (int n = 0; n < parts; n++)
        {
            double a1 = from + n * step, a2 = a1 + step;
            double c1 = Math.Cos(a1), s1 = Math.Sin(a1), c2 = Math.Cos(a2), s2 = Math.Sin(a2);
            segments.Add([At(c1 - t * s1, s1 + t * c1), At(c2 + t * s2, s2 - t * c2),
                n == parts - 1 ? new((float)x2, (float)y2) : At(c2, s2)]);
        }
    }
}
