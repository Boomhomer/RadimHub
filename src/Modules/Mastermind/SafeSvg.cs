using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using SkiaSharp;

namespace RadimHub.Mastermind;

internal readonly record struct SafeSvgColor(bool IsNone, bool IsCurrentColor, SKColor Color)
{
    public static SafeSvgColor None => new(true, false, SKColors.Transparent);
    public static SafeSvgColor CurrentColor => new(false, true, SKColors.Black);
    public static SafeSvgColor Solid(SKColor c) => new(false, false, c);

    public SKColor Resolve(SKColor currentColor, float opacity)
    {
        var baseColor = IsCurrentColor ? currentColor : Color;
        byte alpha = (byte)Math.Clamp((int)MathF.Round(baseColor.Alpha * Math.Clamp(opacity, 0f, 1f)), 0, 255);
        return new SKColor(baseColor.Red, baseColor.Green, baseColor.Blue, alpha);
    }
}

internal sealed record SafeSvgPrimitive(
    SKPath Path,
    SKMatrix Transform,
    SafeSvgColor Fill,
    float FillOpacity,
    SKPathFillType FillRule,
    SafeSvgColor Stroke,
    float StrokeOpacity,
    float StrokeWidth,
    SKStrokeCap StrokeCap,
    SKStrokeJoin StrokeJoin,
    float[]? DashArray);

internal sealed record SafeSvgDocument(
    SKRect ViewBox,
    int NominalWidth,
    int NominalHeight,
    SafeSvgPrimitive[] Primitives);

/// <summary>
/// Bezpečný statický parser a skutečný SkiaSharp vektorový renderer pro omezenou podmnožinu SVG.
/// Nepoužívá cizí knihovny, zakazuje DTD, skripty, události, foreignObject i externí reference
/// a vykresluje čistou vektorovou geometrii (ostrou při zoomu, v PDF i SVG exportu).
/// </summary>
internal static class SafeSvg
{
    internal const int MaxIconBytes = CustomIconRef.MaxBytes; // 256 KiB
    internal const int MaxPictureBytes = 512 * 1024;          // 512 KiB
    internal const int MaxDepth = 16;
    internal const int MaxElements = 512;
    internal const int MaxPathDataLength = 64 * 1024;
    internal const float MaxViewBoxDimension = 4096f;

    private static readonly ConcurrentDictionary<string, SafeSvgDocument> Cache = new(StringComparer.Ordinal);
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly HashSet<string> ForbiddenSubstrings = new(StringComparer.OrdinalIgnoreCase)
    {
        "url(", "http:", "https:", "file:", "data:", "javascript:", "vbscript:", "expression("
    };

    private static readonly Dictionary<string, uint> NamedColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["transparent"] = 0x00000000,
        ["black"] = 0xff000000,
        ["white"] = 0xffffffff,
        ["red"] = 0xffff0000,
        ["green"] = 0xff008000,
        ["blue"] = 0xff0000ff,
        ["yellow"] = 0xffffff00,
        ["cyan"] = 0xff00ffff,
        ["magenta"] = 0xffff00ff,
        ["gray"] = 0xff808080,
        ["grey"] = 0xff808080,
        ["silver"] = 0xffc0c0c0,
        ["maroon"] = 0xff800000,
        ["olive"] = 0xff808000,
        ["lime"] = 0xff00ff00,
        ["aqua"] = 0xff00ffff,
        ["teal"] = 0xff008080,
        ["navy"] = 0xff000080,
        ["fuchsia"] = 0xffff00ff,
        ["purple"] = 0xff800080,
        ["orange"] = 0xffffa500,
        ["gold"] = 0xffffd700,
        ["coral"] = 0xffff7f50,
        ["crimson"] = 0xffdc143c,
        ["indigo"] = 0xff4b0082,
        ["violet"] = 0xffee82ee,
        ["pink"] = 0xffffc0cb,
        ["brown"] = 0xffa52a2a,
        ["tan"] = 0xffd2b48c,
        ["beige"] = 0xfff5f5dc,
        ["ivory"] = 0xfffffff0,
        ["lightgray"] = 0xffd3d3d3,
        ["lightgrey"] = 0xffd3d3d3,
        ["darkgray"] = 0xffa9a9a9,
        ["darkgrey"] = 0xffa9a9a9,
        ["dimgray"] = 0xff696969,
        ["dimgrey"] = 0xff696969,
        ["slategray"] = 0xff708090,
        ["slategrey"] = 0xff708090,
        ["steelblue"] = 0xff4682b4,
        ["royalblue"] = 0xff4169e1,
        ["dodgerblue"] = 0xff1e90ff,
        ["skyblue"] = 0xff87ceeb,
        ["forestgreen"] = 0xff228b22,
        ["seagreen"] = 0xff2e8b57,
        ["mediumseagreen"] = 0xff3cb371,
        ["darkgreen"] = 0xff006400,
        ["darkblue"] = 0xff00008b,
        ["darkred"] = 0xff8b0000,
        ["tomato"] = 0xffff6347,
        ["salmon"] = 0xfffa8072,
        ["khaki"] = 0xfff0e68c,
        ["plum"] = 0xffdda0dd,
        ["orchid"] = 0xffda70d6,
        ["turquoise"] = 0xff40e0d0
    };

    private sealed record InheritedState(
        SKMatrix Transform,
        SafeSvgColor Fill,
        float FillOpacity,
        SKPathFillType FillRule,
        SafeSvgColor Stroke,
        float StrokeOpacity,
        float StrokeWidth,
        SKStrokeCap StrokeCap,
        SKStrokeJoin StrokeJoin,
        float[]? DashArray,
        float Opacity);

    public static bool LooksLikeSvg(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 10) return false;
        // PNG / JPEG signatures are never SVG
        if (bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47) return false;
        if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return false;

        int i = 0;
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) i = 3;
        while (i < bytes.Length && (bytes[i] == (byte)' ' || bytes[i] == (byte)'\t' || bytes[i] == (byte)'\r' || bytes[i] == (byte)'\n'))
            i++;
        if (i >= bytes.Length || bytes[i] != (byte)'<') return false;

        int sampleLen = Math.Min(bytes.Length - i, 512);
        string head = Encoding.ASCII.GetString(bytes.Slice(i, sampleLen));
        return head.Contains("<svg", StringComparison.OrdinalIgnoreCase)
            || head.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase)
            || head.StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase)
            || head.StartsWith("<!--", StringComparison.Ordinal);
    }

    public static SafeSvgDocument GetOrParse(string cacheKey, byte[] bytes, int maxBytes) =>
        Cache.GetOrAdd(cacheKey, _ => Parse(bytes, maxBytes));

    public static SafeSvgDocument Parse(byte[] bytes, int maxBytes)
    {
        if (bytes == null || bytes.Length < 12 || bytes.Length > maxBytes)
            throw new InvalidDataException($"SVG soubor musí mít velikost nejvýše {maxBytes / 1024} KiB.");
        if (bytes.AsSpan().IndexOf((byte)0) >= 0)
            throw new InvalidDataException("SVG soubor obsahuje neplatné binární znaky.");

        string xml;
        try
        {
            var span = bytes.AsSpan();
            if (span.Length >= 3 && span[0] == 0xEF && span[1] == 0xBB && span[2] == 0xBF)
                span = span[3..];
            xml = StrictUtf8.GetString(span);
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException("SVG soubor není platné kódování UTF-8.");
        }

        XDocument doc;
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = maxBytes * 2L,
                MaxCharactersFromEntities = 0,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true
            };
            using var reader = XmlReader.Create(new StringReader(xml), settings);
            doc = XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"SVG soubor nelze bezpečně přečíst (neplatné XML nebo zakázané DTD): {ex.Message}");
        }

        var root = doc.Root ?? throw new InvalidDataException("SVG soubor je prázdný.");
        string ns = root.Name.NamespaceName;
        if (root.Name.LocalName != "svg" || (ns.Length > 0 && ns != "http://www.w3.org/2000/svg"))
            throw new InvalidDataException("Kořenovým prvkem souboru musí být platný prvek <svg>.");

        var viewBox = ParseViewBox(root, out int nomW, out int nomH);
        var primitives = new List<SafeSvgPrimitive>(32);
        int elementCount = 0;

        var initial = new InheritedState(
            SKMatrix.CreateIdentity(),
            SafeSvgColor.Solid(SKColors.Black),
            1f,
            SKPathFillType.Winding,
            SafeSvgColor.None,
            1f,
            1f,
            SKStrokeCap.Butt,
            SKStrokeJoin.Miter,
            null,
            1f);

        WalkElement(root, initial, depth: 0, ref elementCount, primitives);
        if (primitives.Count == 0)
            throw new InvalidDataException("SVG soubor neobsahuje žádnou podporovanou vektorovou grafiku.");

        return new SafeSvgDocument(viewBox, nomW, nomH, primitives.ToArray());
    }

    private static SKRect ParseViewBox(XElement root, out int nomW, out int nomH)
    {
        float? attrW = TryParseLength(root.Attribute("width")?.Value);
        float? attrH = TryParseLength(root.Attribute("height")?.Value);

        SKRect vb;
        string? vbText = root.Attribute("viewBox")?.Value;
        if (!string.IsNullOrWhiteSpace(vbText))
        {
            var nums = ParseNumberList(vbText, 4);
            if (nums.Length != 4 || nums[2] <= 0f || nums[3] <= 0f
                || nums[2] > MaxViewBoxDimension || nums[3] > MaxViewBoxDimension
                || !nums.All(float.IsFinite))
                throw new InvalidDataException("SVG má neplatný nebo nadlimitní atribut viewBox.");
            vb = SKRect.Create(nums[0], nums[1], nums[2], nums[3]);
        }
        else if (attrW is > 0f and <= MaxViewBoxDimension && attrH is > 0f and <= MaxViewBoxDimension)
        {
            vb = SKRect.Create(0f, 0f, attrW.Value, attrH.Value);
        }
        else
        {
            throw new InvalidDataException("SVG musí definovat platný atribut viewBox nebo rozměry width a height.");
        }

        float w = attrW is > 0f and <= MaxViewBoxDimension ? attrW.Value : vb.Width;
        float h = attrH is > 0f and <= MaxViewBoxDimension ? attrH.Value : vb.Height;
        float maxSide = MathF.Max(w, h);
        float scale = maxSide > CustomIconRef.MaxDimension ? CustomIconRef.MaxDimension / maxSide : 1f;
        nomW = Math.Clamp((int)MathF.Round(w * scale), 1, CustomIconRef.MaxDimension);
        nomH = Math.Clamp((int)MathF.Round(h * scale), 1, CustomIconRef.MaxDimension);
        return vb;
    }

    private static void WalkElement(XElement el, InheritedState parent, int depth, ref int elementCount, List<SafeSvgPrimitive> output)
    {
        if (depth > MaxDepth)
            throw new InvalidDataException($"SVG překračuje maximální povolenou hloubku zanoření ({MaxDepth}).");
        if (++elementCount > MaxElements)
            throw new InvalidDataException($"SVG překračuje maximální povolený počet prvků ({MaxElements}).");

        string ns = el.Name.NamespaceName;
        if (ns.Length > 0 && ns != "http://www.w3.org/2000/svg")
            throw new InvalidDataException($"SVG obsahuje nepodporovaný jmenný prostor: {ns}");

        string tag = el.Name.LocalName;
        if (tag is "title" or "desc")
            return;

        ValidateAttributes(el);

        if (tag is "defs")
        {
            if (el.HasElements)
                throw new InvalidDataException("SVG prvek <defs> s pokročilými definicemi není podporován v bezpečné statické podmnožině.");
            return;
        }

        var state = ApplyPresentation(el, parent);

        switch (tag)
        {
            case "svg":
                if (depth > 0)
                    throw new InvalidDataException("Vnořený prvek <svg> není podporován.");
                foreach (var child in el.Elements())
                    WalkElement(child, state, depth + 1, ref elementCount, output);
                break;

            case "g":
                foreach (var child in el.Elements())
                    WalkElement(child, state, depth + 1, ref elementCount, output);
                break;

            case "path":
            case "rect":
            case "circle":
            case "ellipse":
            case "line":
            case "polyline":
            case "polygon":
                if (el.HasElements && el.Elements().Any(c => c.Name.LocalName is not ("title" or "desc")))
                    throw new InvalidDataException($"Prvek <{tag}> nesmí obsahovat vnořené aktivní nebo neznámé prvky.");
                var path = BuildShapePath(el, tag, state.FillRule);
                if (path != null)
                {
                    _ = path.Bounds;
                    output.Add(new SafeSvgPrimitive(
                        path,
                        state.Transform,
                        state.Fill,
                        state.FillOpacity * state.Opacity,
                        state.FillRule,
                        state.Stroke,
                        state.StrokeOpacity * state.Opacity,
                        state.StrokeWidth,
                        state.StrokeCap,
                        state.StrokeJoin,
                        state.DashArray));
                }
                break;

            default:
                throw new InvalidDataException($"Nepodporovaný nebo nepovolený prvek SVG: <{tag}>.");
        }
    }

    private static void ValidateAttributes(XElement el)
    {
        foreach (var attr in el.Attributes())
        {
            if (attr.IsNamespaceDeclaration) continue;
            string name = attr.Name.LocalName;
            string val = attr.Value;
            if (name.StartsWith("on", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"SVG obsahuje zakázaný atribut události: {name}.");
            if (name.Equals("href", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("SVG nesmí obsahovat odkazy href.");
            foreach (var bad in ForbiddenSubstrings)
            {
                if (val.Contains(bad, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"SVG obsahuje zakázanou externí nebo aktivní referenci v atributu {name}.");
            }
        }
    }

    private static InheritedState ApplyPresentation(XElement el, InheritedState parent)
    {
        var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        static void CopyAttr(XElement element, Dictionary<string, string> target, string name)
        {
            var a = element.Attribute(name);
            if (a != null && !string.IsNullOrWhiteSpace(a.Value))
                target[name] = a.Value.Trim();
        }

        string[] presentationKeys =
        [
            "fill", "fill-opacity", "fill-rule",
            "stroke", "stroke-opacity", "stroke-width", "stroke-linecap", "stroke-linejoin", "stroke-dasharray",
            "opacity"
        ];
        foreach (var k in presentationKeys) CopyAttr(el, props, k);

        if (el.Attribute("style")?.Value is { Length: > 0 } styleText)
        {
            foreach (var part in styleText.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int colon = part.IndexOf(':');
                if (colon <= 0 || colon >= part.Length - 1)
                    throw new InvalidDataException("Neplatný inline atribut style v SVG.");
                string key = part[..colon].Trim();
                string value = part[(colon + 1)..].Trim();
                if (presentationKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
                    props[key] = value;
            }
        }

        var transform = parent.Transform;
        if (el.Attribute("transform")?.Value is { Length: > 0 } tf)
        {
            var local = ParseTransform(tf);
            transform = transform.PreConcat(local);
        }

        var fill = props.TryGetValue("fill", out var fv) ? ParseColor(fv) : parent.Fill;
        var stroke = props.TryGetValue("stroke", out var sv) ? ParseColor(sv) : parent.Stroke;
        float opacity = props.TryGetValue("opacity", out var ov) ? ParseUnitFloat(ov, parent.Opacity) * parent.Opacity : parent.Opacity;
        float fillOpacity = props.TryGetValue("fill-opacity", out var fov) ? ParseUnitFloat(fov, parent.FillOpacity) : parent.FillOpacity;
        float strokeOpacity = props.TryGetValue("stroke-opacity", out var sov) ? ParseUnitFloat(sov, parent.StrokeOpacity) : parent.StrokeOpacity;
        float strokeWidth = props.TryGetValue("stroke-width", out var swv)
            ? Math.Clamp(TryParseLength(swv) ?? parent.StrokeWidth, 0f, 128f)
            : parent.StrokeWidth;

        var fillRule = parent.FillRule;
        if (props.TryGetValue("fill-rule", out var frv))
            fillRule = frv.Equals("evenodd", StringComparison.OrdinalIgnoreCase) ? SKPathFillType.EvenOdd : SKPathFillType.Winding;

        var cap = parent.StrokeCap;
        if (props.TryGetValue("stroke-linecap", out var capv))
            cap = capv.ToLowerInvariant() switch
            {
                "round" => SKStrokeCap.Round,
                "square" => SKStrokeCap.Square,
                _ => SKStrokeCap.Butt
            };

        var join = parent.StrokeJoin;
        if (props.TryGetValue("stroke-linejoin", out var joinv))
            join = joinv.ToLowerInvariant() switch
            {
                "round" => SKStrokeJoin.Round,
                "bevel" => SKStrokeJoin.Bevel,
                _ => SKStrokeJoin.Miter
            };

        var dash = parent.DashArray;
        if (props.TryGetValue("stroke-dasharray", out var dashv))
        {
            if (dashv.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                dash = null;
            }
            else
            {
                var nums = ParseNumberList(dashv, 16);
                if (nums.Length > 0 && nums.All(n => float.IsFinite(n) && n >= 0f) && nums.Any(n => n > 0f))
                    dash = nums.Length % 2 == 1 ? [.. nums, .. nums] : nums;
            }
        }

        return new InheritedState(transform, fill, fillOpacity, fillRule, stroke, strokeOpacity, strokeWidth, cap, join, dash, opacity);
    }

    private static SKPath? BuildShapePath(XElement el, string tag, SKPathFillType fillRule)
    {
        var path = new SKPath { FillType = fillRule };
        switch (tag)
        {
            case "path":
            {
                string d = el.Attribute("d")?.Value?.Trim() ?? "";
                if (d.Length == 0) { path.Dispose(); return null; }
                if (d.Length > MaxPathDataLength)
                {
                    path.Dispose();
                    throw new InvalidDataException("SVG cesta <path> překračuje povolenou délku.");
                }
                var parsed = SKPath.ParseSvgPathData(d);
                if (parsed == null)
                {
                    path.Dispose();
                    throw new InvalidDataException("Neplatná geometrie v SVG prvku <path>.");
                }
                parsed.FillType = fillRule;
                path.Dispose();
                return parsed;
            }
            case "rect":
            {
                float x = TryParseLength(el.Attribute("x")?.Value) ?? 0f;
                float y = TryParseLength(el.Attribute("y")?.Value) ?? 0f;
                float w = TryParseLength(el.Attribute("width")?.Value) ?? 0f;
                float h = TryParseLength(el.Attribute("height")?.Value) ?? 0f;
                if (w <= 0f || h <= 0f) { path.Dispose(); return null; }
                float? rxAttr = TryParseLength(el.Attribute("rx")?.Value);
                float? ryAttr = TryParseLength(el.Attribute("ry")?.Value);
                float rx = Math.Clamp(rxAttr ?? ryAttr ?? 0f, 0f, w / 2f);
                float ry = Math.Clamp(ryAttr ?? rxAttr ?? 0f, 0f, h / 2f);
                var r = SKRect.Create(x, y, w, h);
                if (rx > 0f || ry > 0f) path.AddRoundRect(r, rx, ry);
                else path.AddRect(r);
                return path;
            }
            case "circle":
            {
                float cx = TryParseLength(el.Attribute("cx")?.Value) ?? 0f;
                float cy = TryParseLength(el.Attribute("cy")?.Value) ?? 0f;
                float r = TryParseLength(el.Attribute("r")?.Value) ?? 0f;
                if (r <= 0f) { path.Dispose(); return null; }
                path.AddCircle(cx, cy, r);
                return path;
            }
            case "ellipse":
            {
                float cx = TryParseLength(el.Attribute("cx")?.Value) ?? 0f;
                float cy = TryParseLength(el.Attribute("cy")?.Value) ?? 0f;
                float rx = TryParseLength(el.Attribute("rx")?.Value) ?? 0f;
                float ry = TryParseLength(el.Attribute("ry")?.Value) ?? 0f;
                if (rx <= 0f || ry <= 0f) { path.Dispose(); return null; }
                path.AddOval(new SKRect(cx - rx, cy - ry, cx + rx, cy + ry));
                return path;
            }
            case "line":
            {
                float x1 = TryParseLength(el.Attribute("x1")?.Value) ?? 0f;
                float y1 = TryParseLength(el.Attribute("y1")?.Value) ?? 0f;
                float x2 = TryParseLength(el.Attribute("x2")?.Value) ?? 0f;
                float y2 = TryParseLength(el.Attribute("y2")?.Value) ?? 0f;
                path.MoveTo(x1, y1);
                path.LineTo(x2, y2);
                return path;
            }
            case "polyline":
            case "polygon":
            {
                string ptsText = el.Attribute("points")?.Value?.Trim() ?? "";
                if (ptsText.Length == 0) { path.Dispose(); return null; }
                var nums = ParseNumberList(ptsText, 4096);
                if (nums.Length < 4 || nums.Length % 2 != 0)
                {
                    path.Dispose();
                    throw new InvalidDataException($"Neplatný seznam bodů v SVG prvku <{tag}>.");
                }
                path.MoveTo(nums[0], nums[1]);
                for (int i = 2; i < nums.Length; i += 2)
                    path.LineTo(nums[i], nums[i + 1]);
                if (tag == "polygon") path.Close();
                return path;
            }
            default:
                path.Dispose();
                return null;
        }
    }

    private static SKMatrix ParseTransform(string text)
    {
        var result = SKMatrix.CreateIdentity();
        int pos = 0;
        while (pos < text.Length)
        {
            while (pos < text.Length && (char.IsWhiteSpace(text[pos]) || text[pos] == ',')) pos++;
            if (pos >= text.Length) break;
            int open = text.IndexOf('(', pos);
            if (open < 0) throw new InvalidDataException("Neplatný atribut transform v SVG.");
            string fn = text[pos..open].Trim().ToLowerInvariant();
            int close = text.IndexOf(')', open + 1);
            if (close < 0) throw new InvalidDataException("Neuzavřená transformace v SVG.");
            var args = ParseNumberList(text[(open + 1)..close], 6);
            SKMatrix step = fn switch
            {
                "translate" when args.Length is 1 or 2 =>
                    SKMatrix.CreateTranslation(args[0], args.Length == 2 ? args[1] : 0f),
                "scale" when args.Length is 1 or 2 =>
                    SKMatrix.CreateScale(args[0], args.Length == 2 ? args[1] : args[0]),
                "rotate" when args.Length == 1 =>
                    SKMatrix.CreateRotationDegrees(args[0]),
                "rotate" when args.Length == 3 =>
                    SKMatrix.CreateRotationDegrees(args[0], args[1], args[2]),
                "matrix" when args.Length == 6 =>
                    new SKMatrix(args[0], args[2], args[4], args[1], args[3], args[5], 0f, 0f, 1f),
                _ => throw new InvalidDataException($"Nepodporovaná SVG transformace: {fn}.")
            };
            result = result.PreConcat(step);
            pos = close + 1;
        }
        return result;
    }

    private static SafeSvgColor ParseColor(string raw)
    {
        string s = raw.Trim();
        if (s.Equals("none", StringComparison.OrdinalIgnoreCase)) return SafeSvgColor.None;
        if (s.Equals("currentColor", StringComparison.OrdinalIgnoreCase)) return SafeSvgColor.CurrentColor;
        if (s.StartsWith('#'))
        {
            string hex = s[1..];
            if (hex.Length == 3 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint h3))
            {
                byte r = (byte)(((h3 >> 8) & 0xF) * 17);
                byte g = (byte)(((h3 >> 4) & 0xF) * 17);
                byte b = (byte)((h3 & 0xF) * 17);
                return SafeSvgColor.Solid(new SKColor(r, g, b));
            }
            if (hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint h6))
            {
                return SafeSvgColor.Solid(new SKColor(h6 | 0xff000000u));
            }
            if (hex.Length == 8 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint h8))
            {
                byte r = (byte)((h8 >> 24) & 0xFF);
                byte g = (byte)((h8 >> 16) & 0xFF);
                byte b = (byte)((h8 >> 8) & 0xFF);
                byte a = (byte)(h8 & 0xFF);
                return SafeSvgColor.Solid(new SKColor(r, g, b, a));
            }
            throw new InvalidDataException($"Neplatná hexadecimální barva v SVG: {s}.");
        }
        if (s.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) && s.EndsWith(')'))
        {
            var inner = s[4..^1].Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (inner.Length == 3)
            {
                byte ParseChan(string tok)
                {
                    if (tok.EndsWith('%') && float.TryParse(tok[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out float pct))
                        return (byte)Math.Clamp((int)MathF.Round(pct * 2.55f), 0, 255);
                    if (float.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
                        return (byte)Math.Clamp((int)MathF.Round(v), 0, 255);
                    throw new InvalidDataException($"Neplatná hodnota RGB barvy v SVG: {s}.");
                }
                return SafeSvgColor.Solid(new SKColor(ParseChan(inner[0]), ParseChan(inner[1]), ParseChan(inner[2])));
            }
        }
        if (NamedColors.TryGetValue(s, out uint argb))
            return SafeSvgColor.Solid(new SKColor(argb));

        throw new InvalidDataException($"Nepodporovaná barva v SVG: {s}.");
    }

    private static float? TryParseLength(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string s = raw.Trim();
        if (s.EndsWith("px", StringComparison.OrdinalIgnoreCase)) s = s[..^2].Trim();
        return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v)
            ? v
            : null;
    }

    private static float ParseUnitFloat(string raw, float fallback)
    {
        return float.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v)
            ? Math.Clamp(v, 0f, 1f)
            : fallback;
    }

    private static float[] ParseNumberList(string text, int maxCount)
    {
        var tokens = text.Split([' ', '\t', '\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length > maxCount)
            throw new InvalidDataException("SVG obsahuje příliš mnoho číselných souřadnic.");
        var result = new float[tokens.Length];
        for (int i = 0; i < tokens.Length; i++)
        {
            if (!float.TryParse(tokens[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) || !float.IsFinite(v))
                throw new InvalidDataException($"Neplatné číslo v SVG: {tokens[i]}.");
            result[i] = v;
        }
        return result;
    }

    public static void Draw(SKCanvas canvas, SafeSvgDocument doc, SKRect targetRect, SKColor currentColor)
    {
        if (targetRect.Width <= 0f || targetRect.Height <= 0f || doc.ViewBox.Width <= 0f || doc.ViewBox.Height <= 0f)
            return;

        float scale = MathF.Min(targetRect.Width / doc.ViewBox.Width, targetRect.Height / doc.ViewBox.Height);
        float drawW = doc.ViewBox.Width * scale;
        float drawH = doc.ViewBox.Height * scale;
        float offsetX = targetRect.Left + (targetRect.Width - drawW) * 0.5f;
        float offsetY = targetRect.Top + (targetRect.Height - drawH) * 0.5f;

        int outer = canvas.Save();
        canvas.ClipRect(targetRect);
        canvas.Translate(offsetX, offsetY);
        canvas.Scale(scale);
        canvas.Translate(-doc.ViewBox.Left, -doc.ViewBox.Top);

        using var paint = new SKPaint { IsAntialias = true };
        foreach (var prim in doc.Primitives)
        {
            int state = canvas.Save();
            if (!prim.Transform.IsIdentity)
            {
                var m = prim.Transform;
                canvas.Concat(in m);
            }

            if (!prim.Fill.IsNone && prim.FillOpacity > 0f)
            {
                paint.Style = SKPaintStyle.Fill;
                paint.PathEffect = null;
                paint.Color = prim.Fill.Resolve(currentColor, prim.FillOpacity);
                if (paint.Color.Alpha > 0)
                    canvas.DrawPath(prim.Path, paint);
            }

            if (!prim.Stroke.IsNone && prim.StrokeOpacity > 0f && prim.StrokeWidth > 0f)
            {
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = prim.StrokeWidth;
                paint.StrokeCap = prim.StrokeCap;
                paint.StrokeJoin = prim.StrokeJoin;
                paint.Color = prim.Stroke.Resolve(currentColor, prim.StrokeOpacity);
                SKPathEffect? dashEffect = prim.DashArray is { Length: >= 2 }
                    ? SKPathEffect.CreateDash(prim.DashArray, 0f)
                    : null;
                try
                {
                    paint.PathEffect = dashEffect;
                    if (paint.Color.Alpha > 0)
                        canvas.DrawPath(prim.Path, paint);
                }
                finally
                {
                    paint.PathEffect = null;
                    dashEffect?.Dispose();
                }
            }

            canvas.RestoreToCount(state);
        }

        canvas.RestoreToCount(outer);
    }

    public static byte[] RenderPreviewPng(SafeSvgDocument doc, int maxWidth, int maxHeight, SKColor currentColor)
    {
        float aspect = doc.ViewBox.Width / MathF.Max(1f, doc.ViewBox.Height);
        int w, h;
        if (aspect >= (float)maxWidth / maxHeight)
        {
            w = maxWidth;
            h = Math.Max(1, (int)MathF.Round(maxWidth / aspect));
        }
        else
        {
            h = maxHeight;
            w = Math.Max(1, (int)MathF.Round(maxHeight * aspect));
        }

        using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.Clear(SKColors.Transparent);
        Draw(surface.Canvas, doc, SKRect.Create(w, h), currentColor);
        using var img = surface.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
