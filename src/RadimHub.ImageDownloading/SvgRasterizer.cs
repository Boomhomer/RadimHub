using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using ImageMagick;
using ImageMagick.Drawing;
using RadimHub.ImageProcessing;

namespace RadimHub.ImageDownloading;

public sealed record SvgRasterOptions(int? Width = null, int? Height = null, bool KeepAspect = true);

// Render typed drawing commands only. No SVG coder, stylesheet engine, delegate or URI is passed to Magick.
internal static partial class SvgRasterizer
{
    private const int MaxSide = 2048;
    private const int MaxShapes = 256;
    private record Style(string Fill = "black", string Stroke = "none", double FillAlpha = 1,
        double StrokeAlpha = 1, double StrokeWidth = 1, FillRule Rule = FillRule.NonZero);

    private readonly record struct Matrix(double A, double B, double C, double D, double E, double F)
    {
        internal static Matrix Identity => new(1, 0, 0, 1, 0, 0);
        internal Matrix Then(Matrix n)
        {
            var combined = new Matrix(A * n.A + C * n.B, B * n.A + D * n.B, A * n.C + C * n.D, B * n.C + D * n.D,
                A * n.E + C * n.F + E, B * n.E + D * n.F + F);
            Need(new[] { combined.A, combined.B, combined.C, combined.D }.All(x => Math.Abs(x) <= 256) &&
                Math.Abs(combined.E) <= 65_536 && Math.Abs(combined.F) <= 65_536, "SvgTransformBudget");
            return combined;
        }
    }

    internal static async Task<TemporaryFile> RenderAsync(Stream verified, SvgRasterOptions options, ImageProcessingLimits limits, CancellationToken token)
    {
        verified.Position = 0;
        SvgOriginal.Validate(verified, limits, token);
        verified.Position = 0;
        using var reader = XmlReader.Create(verified, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null, MaxCharactersInDocument = 1 << 20, MaxCharactersFromEntities = 1024 });
        var root = XDocument.Load(reader).Root!;
        token.ThrowIfCancellationRequested();
        var box = root.Attribute("viewBox") is { } viewBox ? Numbers(viewBox.Value) :
            [0, 0, Length(root, "width", 0), Length(root, "height", 0)];
        Need(box.Length == 4 && box[2] > 0 && box[3] > 0, "SvgViewportRequired");
        double ratio = box[2] / box[3];
        double w = options.Width ?? (options.Height is int onlyHeight ? onlyHeight * ratio : Length(root, "width", box[2]));
        double h = options.Height ?? (options.Width is int onlyWidth ? onlyWidth / ratio : Length(root, "height", box[3]));
        Need(w >= 1 && h >= 1 && w <= MaxSide && h <= MaxSide, "SvgRasterDimensions");
        var width = (uint)Math.Round(w);
        var height = (uint)Math.Round(h);
        Validation.Dimensions(width, height, limits);
        double sx = width / box[2], sy = height / box[3];
        if (options.KeepAspect) sx = sy = Math.Min(sx, sy);
        var viewport = Matrix.Identity.Then(new(sx, 0, 0, sy, (width - box[2] * sx) / 2 - box[0] * sx,
            (height - box[3] * sy) / 2 - box[1] * sy));

        EngineRuntime.EnsureInitialized();
        await EngineRuntime.Admission.WaitAsync(token).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                var scratch = new TemporaryFile();
                try
                {
                    using var image = new MagickImage(MagickColors.Transparent, width, height);
                    int count = 0;
                    var clock = Stopwatch.StartNew();
                    Draw(root, new(), viewport);
                    Check();
                    image.ColorType = ColorType.TrueColorAlpha;
                    image.Depth = 8;
                    image.Write(scratch.Stream, MagickFormat.Png);
                    Check();
                    scratch.Stream.Position = 0;
                    return scratch;

                    void Check()
                    {
                        token.ThrowIfCancellationRequested();
                        Need(clock.Elapsed <= TimeSpan.FromSeconds(8), "SvgRasterTimeBudget");
                    }

                    void Draw(XElement element, Style inherited, Matrix transform)
                    {
                        Check();
                        string name = element.Name.LocalName;
                        if (name is "defs" or "title" or "desc") return;
                        double opacity = Length(element, "opacity", 1);
                        Need(opacity is >= 0 and <= 1, "SvgOpacity");
                        var style = inherited with
                        {
                            Fill = Attribute(element, "fill") ?? inherited.Fill,
                            Stroke = Attribute(element, "stroke") ?? inherited.Stroke,
                            FillAlpha = Length(element, "fill-opacity", inherited.FillAlpha),
                            StrokeAlpha = Length(element, "stroke-opacity", inherited.StrokeAlpha),
                            StrokeWidth = Length(element, "stroke-width", inherited.StrokeWidth),
                            Rule = Attribute(element, "fill-rule") switch { "evenodd" => FillRule.EvenOdd, "nonzero" => FillRule.NonZero, _ => inherited.Rule }
                        };
                        var next = transform.Then(Transforms(Attribute(element, "transform")));
                        if (name is "svg" or "g")
                        {
                            Need(opacity == 1, "SvgGroupOpacityUnsupported");
                            foreach (var child in element.Elements()) Draw(child, style, next);
                            return;
                        }
                        Need(!element.Elements().Any() && ++count <= MaxShapes && style.StrokeWidth is >= 0 and <= 1024 &&
                            style.FillAlpha is >= 0 and <= 1 && style.StrokeAlpha is >= 0 and <= 1, "SvgShapeBudget");
                        var draw = new Drawables();
                        draw.Affine(next.A, next.D, next.C, next.B, next.E, next.F)
                            .FillColor(Color(style.Fill)).StrokeColor(Color(style.Stroke)).StrokeWidth(style.StrokeWidth)
                            .FillOpacity(new Percentage(100 * opacity * style.FillAlpha)).StrokeOpacity(new Percentage(100 * opacity * style.StrokeAlpha))
                            .FillRule(style.Rule);
                        if (Attribute(element, "stroke-linecap") is { } cap) draw.StrokeLineCap(Enum.Parse<LineCap>(cap, true));
                        if (Attribute(element, "stroke-linejoin") is { } join) draw.StrokeLineJoin(Enum.Parse<LineJoin>(join, true));
                        Need(element.Attribute("stroke-dashoffset") == null && element.Attribute("stroke-miterlimit") == null,
                            "SvgStrokeSettingUnsupported");
                        double At(string attribute) => Length(element, attribute, 0);
                        switch (name)
                        {
                            case "rect":
                                double x = At("x"), y = At("y"), ew = At("width"), eh = At("height");
                                Need(ew >= 0 && eh >= 0, "SvgRectangle");
                                double rx = Length(element, "rx", At("ry")), ry = Length(element, "ry", At("rx"));
                                Need(rx >= 0 && ry >= 0, "SvgRectangleRadius");
                                if (rx == 0 || ry == 0) draw.Rectangle(x, y, x + ew, y + eh);
                                else draw.RoundRectangle(x, y, x + ew, y + eh, Math.Min(rx, ew / 2), Math.Min(ry, eh / 2));
                                break;
                            case "circle":
                                Need(At("r") >= 0, "SvgCircle");
                                draw.Circle(At("cx"), At("cy"), At("cx") + At("r"), At("cy")); break;
                            case "ellipse":
                                Need(At("rx") >= 0 && At("ry") >= 0, "SvgEllipse");
                                draw.Ellipse(At("cx"), At("cy"), At("rx"), At("ry"), 0, 360); break;
                            case "line": draw.Line(At("x1"), At("y1"), At("x2"), At("y2")); break;
                            case "polygon": case "polyline":
                                var points = Numbers(Attribute(element, "points") ?? "");
                                Need(points.Length is >= 4 and <= 2048 && points.Length % 2 == 0, "SvgPoints");
                                var pairs = points.Chunk(2).Select(p => new PointD(p[0], p[1]));
                                if (name == "polygon") draw.Polygon(pairs); else draw.Polyline(pairs);
                                break;
                            case "path": draw.Path(ParsePath(Attribute(element, "d") ?? "")); break;
                            default: throw new DownloadFailure(Failure.Invalid, "SvgRasterElement:" + name);
                        }
                        draw.Draw(image);
                    }
                }
                catch { scratch.Dispose(); throw; }
            }, CancellationToken.None).ConfigureAwait(false);
        }
        finally { EngineRuntime.Admission.Release(); }
    }

    private static Matrix Transforms(string? value)
    {
        if (value == null) return Matrix.Identity;
        var result = Matrix.Identity;
        int count = 0, offset = 0;
        foreach (Match match in TransformPattern().Matches(value))
        {
            Need(++count <= 16 && Separators(value.AsSpan(offset, match.Index - offset)), "SvgTransformSyntax");
            offset = match.Index + match.Length;
            var p = Numbers(match.Groups[2].Value);
            Matrix operation = (match.Groups[1].Value, p.Length) switch
            {
                ("matrix", 6) => new(p[0], p[1], p[2], p[3], p[4], p[5]),
                ("translate", 1 or 2) => new(1, 0, 0, 1, p[0], p.Length == 2 ? p[1] : 0),
                ("scale", 1 or 2) => new(p[0], 0, 0, p.Length == 2 ? p[1] : p[0], 0, 0),
                ("rotate", 1 or 3) => Rotate(p),
                ("skewX", 1) => new(1, 0, Math.Tan(p[0] * Math.PI / 180), 1, 0, 0),
                ("skewY", 1) => new(1, Math.Tan(p[0] * Math.PI / 180), 0, 1, 0, 0),
                _ => throw new DownloadFailure(Failure.Invalid, "SvgTransformSyntax")
            };
            result = result.Then(operation);
        }
        Need(Separators(value.AsSpan(offset)), "SvgTransformSyntax");
        return result;

        static Matrix Rotate(double[] p)
        {
            double radians = p[0] * Math.PI / 180, c = Math.Cos(radians), s = Math.Sin(radians);
            double x = p.Length == 3 ? p[1] : 0, y = p.Length == 3 ? p[2] : 0;
            return new(c, s, -s, c, x - c * x + s * y, y - s * x - c * y);
        }
    }

    private static List<IPath> ParsePath(string value)
    {
        var parts = Tokens(value, true);
        var path = new List<IPath>();
        char command = '\0', previous = '\0';
        double x = 0, y = 0, startX = 0, startY = 0, controlX = 0, controlY = 0;
        for (int i = 0; i < parts.Count;)
        {
            Need(path.Count < 1024, "SvgPathBudget");
            if (parts[i].Length == 1 && char.IsAsciiLetter(parts[i][0])) command = parts[i++][0];
            char kind = char.ToUpperInvariant(command);
            Need(path.Count != 0 || kind == 'M', "SvgPathMoveRequired");
            bool relative = char.IsLower(command);
            double Next()
            {
                if (i >= parts.Count) throw new DownloadFailure(Failure.Invalid, "SvgPathSyntax");
                return Number(parts[i++]);
            }
            double X() => Bound(Next() + (relative ? x : 0));
            double Y() => Bound(Next() + (relative ? y : 0));
            switch (kind)
            {
                case 'M': x = startX = X(); y = startY = Y(); path.Add(new PathMoveToAbs(x, y)); command = relative ? 'l' : 'L'; break;
                case 'L': x = X(); y = Y(); path.Add(new PathLineToAbs(x, y)); break;
                case 'H': x = X(); path.Add(new PathLineToAbs(x, y)); break;
                case 'V': y = Y(); path.Add(new PathLineToAbs(x, y)); break;
                case 'C': case 'S': case 'Q': case 'T':
                    double firstX = kind == 'S' && previous is 'C' or 'S' || kind == 'T' && previous is 'Q' or 'T'
                        ? Bound(2 * x - controlX) : kind is 'C' or 'Q' ? X() : x;
                    double firstY = kind == 'S' && previous is 'C' or 'S' || kind == 'T' && previous is 'Q' or 'T'
                        ? Bound(2 * y - controlY) : kind is 'C' or 'Q' ? Y() : y;
                    bool quad = kind is 'Q' or 'T';
                    controlX = quad ? firstX : X(); controlY = quad ? firstY : Y();
                    double endX = X(), endY = Y();
                    path.Add(quad ? new PathCurveToAbs(x + (firstX - x) * 2 / 3, y + (firstY - y) * 2 / 3,
                        endX + (firstX - endX) * 2 / 3, endY + (firstY - endY) * 2 / 3, endX, endY) :
                        new PathCurveToAbs(firstX, firstY, controlX, controlY, endX, endY));
                    x = endX; y = endY; break;
                case 'Z': path.Add(new PathClose()); x = startX; y = startY; command = '\0'; break;
                default: throw new DownloadFailure(Failure.Invalid, "SvgPathCommandUnsupported");
            }
            previous = kind;
        }
        Need(path.Count > 0, "SvgPathEmpty");
        return path;
    }

    private static string? Attribute(XElement e, string key) => e.Attribute(key)?.Value.Trim();
    private static double Length(XElement e, string key, double fallback)
    {
        string? value = Attribute(e, key);
        return value == null ? fallback : Number(value.EndsWith("px", StringComparison.Ordinal) ? value[..^2] : value);
    }
    private static double[] Numbers(string value) => Tokens(value, false).Select(Number).ToArray();
    private static double Number(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
        ? Bound(v) : throw new DownloadFailure(Failure.Invalid, "SvgRasterNumber");
    private static double Bound(double v) { Need(double.IsFinite(v) && Math.Abs(v) <= 32768, "SvgRasterGeometryRange"); return v; }
    private static bool Separators(ReadOnlySpan<char> value) => value.IndexOfAnyExcept(" ,\t\r\n") < 0;
    private static List<string> Tokens(string value, bool commands)
    {
        int offset = 0;
        var result = new List<string>();
        foreach (Match match in ValuePattern().Matches(value))
        {
            Need(Separators(value.AsSpan(offset, match.Index - offset)) && (commands || !char.IsAsciiLetter(match.Value[0])), "SvgRasterSyntax");
            result.Add(match.Value);
            offset = match.Index + match.Length;
        }
        Need(Separators(value.AsSpan(offset)), "SvgRasterSyntax");
        return result;
    }
    private static MagickColor Color(string value) => value.Equals("none", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("transparent", StringComparison.OrdinalIgnoreCase) ? new MagickColor(0, 0, 0, 0) : new MagickColor(value);
    private static void Need(bool condition, string diagnostic)
    { if (!condition) throw new DownloadFailure(Failure.Invalid, diagnostic); }

    [GeneratedRegex(@"[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?|[A-Za-z]", RegexOptions.NonBacktracking)]
    private static partial Regex ValuePattern();
    [GeneratedRegex(@"([A-Za-z]+)\s*\(([^()]*)\)", RegexOptions.NonBacktracking)]
    private static partial Regex TransformPattern();
}
