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
        internal PointD Point(double x,double y)=>new(Bound(A*x+C*y+E),Bound(B*x+D*y+F));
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
        var cost = OperationCost.ForImage(checked((long)width * height), verified.Length, EngineRuntime.Budget.NativeMemoryCeiling,
            hasOutputSpool: true, hasTargetSearch: false, label: "rasterizace SVG");
        using var budget = await EngineRuntime.Budget.AcquireAsync(cost, token).ConfigureAwait(false);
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
                    image.ColorSpace = ColorSpace.sRGB;
                    image.ColorType = ColorType.TrueColorAlpha;
                    image.Depth = 8;
                    image.Settings.SetDefine(MagickFormat.Png,"color-type","6");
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
                        var fill=Color(style.Fill);
                        var stroke=Color(style.Stroke);
                        double strokeScale=Math.Sqrt(Math.Abs(next.A*next.D-next.B*next.C));
                        Need(style.StrokeWidth*strokeScale<=1024,"SvgStrokeScaleBudget");
                        draw.FillColor(fill).StrokeColor(stroke).StrokeWidth(style.StrokeWidth*strokeScale)
                            .FillOpacity(new Percentage(100 * opacity * style.FillAlpha*fill.A/255d))
                            .StrokeOpacity(new Percentage(100 * opacity * style.StrokeAlpha*stroke.A/255d))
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
                                draw.Path(Rectangle(next,x,y,ew,eh,Math.Min(rx,ew/2),Math.Min(ry,eh/2)));
                                break;
                            case "circle":
                                Need(At("r") >= 0, "SvgCircle");
                                draw.Path(Ellipse(next,At("cx"),At("cy"),At("r"),At("r")));break;
                            case "ellipse":
                                Need(At("rx") >= 0 && At("ry") >= 0, "SvgEllipse");
                                draw.Path(Ellipse(next,At("cx"),At("cy"),At("rx"),At("ry")));break;
                            case "line": draw.Path([Move(next,At("x1"),At("y1")),Line(next,At("x2"),At("y2"))]);break;
                            case "polygon": case "polyline":
                                var points = Numbers(Attribute(element, "points") ?? "");
                                Need(points.Length is >= 4 and <= 2048 && points.Length % 2 == 0, "SvgPoints");
                                var path = new List<IPath>{Move(next,points[0],points[1])};
                                for(int i=2;i<points.Length;i+=2)path.Add(Line(next,points[i],points[i+1]));
                                if(name=="polygon")path.Add(new PathClose());
                                draw.Path(path);
                                break;
                            case "path": draw.Path(ParsePath(Attribute(element, "d") ?? "",next)); break;
                            default: throw new DownloadFailure(Failure.Invalid, "SvgRasterElement:" + name);
                        }
                        draw.Draw(image);
                    }
                }
                catch { scratch.Dispose(); throw; }
            }, CancellationToken.None).ConfigureAwait(false);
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

    private const double Quadrant = 0.5522847498307936;
    private static IPath Move(Matrix m,double x,double y){var p=m.Point(x,y);return new PathMoveToAbs(p.X,p.Y);}
    private static IPath Line(Matrix m,double x,double y){var p=m.Point(x,y);return new PathLineToAbs(p.X,p.Y);}
    private static IPath Curve(Matrix m,double x1,double y1,double x2,double y2,double x,double y)=>
        new PathCurveToAbs(m.Point(x1,y1),m.Point(x2,y2),m.Point(x,y));
    private static IPath[] Ellipse(Matrix m,double x,double y,double rx,double ry) =>
    [
        Move(m,x+rx,y),Curve(m,x+rx,y+ry*Quadrant,x+rx*Quadrant,y+ry,x,y+ry),
        Curve(m,x-rx*Quadrant,y+ry,x-rx,y+ry*Quadrant,x-rx,y),
        Curve(m,x-rx,y-ry*Quadrant,x-rx*Quadrant,y-ry,x,y-ry),
        Curve(m,x+rx*Quadrant,y-ry,x+rx,y-ry*Quadrant,x+rx,y),new PathClose()
    ];
    private static IPath[] Rectangle(Matrix m,double x,double y,double width,double height,double rx,double ry)
    {
        double r=x+width, b=y+height, dx=rx*Quadrant, dy=ry*Quadrant;
        if(rx<=0 || ry<=0)return [Move(m,x,y),Line(m,r,y),Line(m,r,b),Line(m,x,b),new PathClose()];
        return [Move(m,x+rx,y),Line(m,r-rx,y),Curve(m,r-rx+dx,y,r,y+ry-dy,r,y+ry),Line(m,r,b-ry),
            Curve(m,r,b-ry+dy,r-rx+dx,b,r-rx,b),Line(m,x+rx,b),Curve(m,x+rx-dx,b,x,b-ry+dy,x,b-ry),Line(m,x,y+ry),
            Curve(m,x,y+ry-dy,x+rx-dx,y,x+rx,y),new PathClose()];
    }

    private static List<IPath> ParsePath(string value,Matrix transform)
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
                case 'M': x = startX = X(); y = startY = Y(); path.Add(Move(transform,x,y)); command = relative ? 'l' : 'L'; break;
                case 'L': x = X(); y = Y(); path.Add(Line(transform,x,y)); break;
                case 'H': x = X(); path.Add(Line(transform,x,y)); break;
                case 'V': y = Y(); path.Add(Line(transform,x,y)); break;
                case 'C': case 'S': case 'Q': case 'T':
                    double firstX = kind == 'S' && previous is 'C' or 'S' || kind == 'T' && previous is 'Q' or 'T'
                        ? Bound(2 * x - controlX) : kind is 'C' or 'Q' ? X() : x;
                    double firstY = kind == 'S' && previous is 'C' or 'S' || kind == 'T' && previous is 'Q' or 'T'
                        ? Bound(2 * y - controlY) : kind is 'C' or 'Q' ? Y() : y;
                    bool quad = kind is 'Q' or 'T';
                    controlX = quad ? firstX : X(); controlY = quad ? firstY : Y();
                    double endX = X(), endY = Y();
                    path.Add(quad ? Curve(transform,x + (firstX - x) * 2 / 3, y + (firstY - y) * 2 / 3,
                        endX + (firstX - endX) * 2 / 3, endY + (firstY - endY) * 2 / 3, endX, endY) :
                        Curve(transform,firstX, firstY, controlX, controlY, endX, endY));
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
