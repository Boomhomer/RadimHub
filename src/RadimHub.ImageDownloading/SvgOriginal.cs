using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using RadimHub.ImageProcessing;

namespace RadimHub.ImageDownloading;

internal static partial class SvgOriginal
{
    private const string SvgNamespace = "http://www.w3.org/2000/svg";
    private const int CharacterBudget = 1 << 20;

    internal static bool LooksLikeXml(Stream source)
    {
        Span<byte> prefix = stackalloc byte[512];
        int count = source.ReadAtLeast(prefix, (int)Math.Min(source.Length, prefix.Length), throwOnEndOfStream: false);
        source.Position = 0;
        var bytes = prefix[..count];
        if (bytes.StartsWith(new byte[] { 255, 254 }) || bytes.StartsWith(new byte[] { 254, 255 }) ||
            bytes.StartsWith(new byte[] { 0, 60 }) || bytes.StartsWith(new byte[] { 60, 0 })) return true;
        if (bytes.StartsWith(new byte[] { 239, 187, 191 })) bytes = bytes[3..];
        foreach (byte value in bytes)
        {
            if (value is 9 or 10 or 13 or 32) continue;
            return value == '<';
        }
        return false;
    }

    internal static OriginalImageInformation Validate(Stream stream, ImageProcessingLimits limits, CancellationToken token)
    {
        if (stream.Length > 4L * CharacterBudget) throw new DownloadFailure(Failure.ByteLimit, "SvgByteBudget");
        using var xml = XmlReader.Create(stream, new XmlReaderSettings
        {
            XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit,
            MaxCharactersInDocument = CharacterBudget, MaxCharactersFromEntities = 1024,
            ConformanceLevel = ConformanceLevel.Document, CloseInput = false
        });
        int nodes = 0, operations = 0;
        bool root = false;
        double? width = null, height = null;
        try
        {
            while (xml.Read())
            {
                token.ThrowIfCancellationRequested();
                if (++nodes > 2048 || xml.Depth > 32 || xml.AttributeCount > 32) throw new DownloadFailure(Failure.ByteLimit, "SvgStructureBudget");
                switch (xml.NodeType)
                {
                    case XmlNodeType.Element:
                        if (!root)
                        {
                            Need(xml.LocalName == "svg" && xml.NamespaceURI == SvgNamespace, "SvgRoot");
                            root = true;
                            width = Dimension(xml.GetAttribute("width"));
                            height = Dimension(xml.GetAttribute("height"));
                            if (xml.GetAttribute("viewBox") is string viewBox)
                            {
                                var size = viewBox.Split([' ', '\t', '\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries);
                                Need(size.Length == 4 && size.All(IsNumber), "SvgViewBox");
                                CheckSize(Number(size[2]), Number(size[3]));
                            }
                            CheckSize(width ?? 1, height ?? 1);
                        }
                        else Need(xml.NamespaceURI == SvgNamespace && xml.LocalName is
                            "g" or "defs" or "path" or "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon" or "title" or "desc",
                            "SvgElement:" + xml.LocalName[..Math.Min(xml.LocalName.Length, 48)]);
                        while (xml.MoveToNextAttribute())
                        {
                            if (xml.NamespaceURI == "http://www.w3.org/2000/xmlns/") continue;
                            string name = xml.LocalName, value = xml.Value.Trim();
                            Need(xml.NamespaceURI.Length == 0 && value.Length <= 8192, "SvgAttributeNamespaceOrLength");
                            if (name is "fill" or "stroke") Need(Paint().IsMatch(value), "SvgPaintReferenceOrSyntax");
                            else if (name is "d" or "points" or "transform")
                            {
                                Need((name == "transform" ? Transform() : name == "d" ? PathData() : NumberList()).IsMatch(value), "SvgGeometrySyntax");
                                foreach (Match number in Numbers().Matches(value))
                                {
                                    if (++operations > 8192) throw new DownloadFailure(Failure.ByteLimit, "SvgGeometryBudget");
                                    Need(IsNumber(number.Value), "SvgGeometryRange");
                                }
                            }
                            else if (name is "width" or "height") _ = Dimension(value);
                            else if (name is "x" or "y" or "x1" or "y1" or "x2" or "y2" or "cx" or "cy" or "r" or "rx" or "ry" or
                                "opacity" or "fill-opacity" or "stroke-opacity" or "stroke-width" or "stroke-miterlimit" or "stroke-dashoffset")
                                Need(IsNumber(value), "SvgNumber");
                            else if (name is "fill-rule" or "clip-rule") Need(value is "nonzero" or "evenodd", "SvgFillRule");
                            else if (name == "stroke-linecap") Need(value is "butt" or "round" or "square", "SvgLinecap");
                            else if (name == "stroke-linejoin") Need(value is "miter" or "round" or "bevel", "SvgLinejoin");
                            else if (name != "viewBox" || xml.Depth != 1)
                                Need(name == "id" && Identifier().IsMatch(value) || name == "version" && value is "1.0" or "1.1" or "2.0",
                                    "SvgAttribute:" + name[..Math.Min(name.Length, 48)]);
                        }
                        xml.MoveToElement();
                        break;
                    case XmlNodeType.ProcessingInstruction:
                    case XmlNodeType.DocumentType:
                    case XmlNodeType.EntityReference:
                        throw new DownloadFailure(Failure.Invalid, "SvgActiveXml");
                }
            }
        }
        catch (XmlException) { throw new DownloadFailure(Failure.Invalid, "SvgXmlRejected"); }
        if (!root) throw new DownloadFailure(Failure.Format, "UnrecognizedImage");
        return new(OriginalImageFormat.Svg, width.HasValue ? (int)Math.Ceiling(width.Value) : null,
            height.HasValue ? (int)Math.Ceiling(height.Value) : null, 1, OriginalValidationLevel.SafeSvg);

        void CheckSize(double w, double h)
        {
            if (w <= 0 || h <= 0 || Math.Ceiling(w) > limits.MaxDimension || Math.Ceiling(h) > limits.MaxDimension ||
                Math.Ceiling(w) * Math.Ceiling(h) > limits.MaxPixels) throw new DownloadFailure(Failure.ByteLimit, "SvgDimensionBudget");
        }
    }

    private static double? Dimension(string? value)
    {
        if (value is null) return null;
        value = value.Trim();
        if (value.EndsWith("px", StringComparison.Ordinal)) value = value[..^2];
        Need(IsNumber(value) && Number(value) > 0, "SvgDimension");
        return Number(value);
    }

    private static double Number(string value) => double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
    private static bool IsNumber(string value) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double result) && Math.Abs(result) <= 1_000_000;
    private static void Need(bool condition, string code)
    {
        if (!condition) throw new DownloadFailure(Failure.Invalid, code);
    }

    [GeneratedRegex(@"\A(?:[a-zA-Z]{1,24}|#[0-9a-fA-F]{3,8}|rgba?\([0-9.,% ]{1,40}\))\z", RegexOptions.NonBacktracking)]
    private static partial Regex Paint();
    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_.-]{0,127}\z", RegexOptions.NonBacktracking)]
    private static partial Regex Identifier();
    [GeneratedRegex(@"\A[MmZzLlHhVvCcSsQqTtAa0-9eE+,.\s-]*\z", RegexOptions.NonBacktracking)]
    private static partial Regex PathData();
    [GeneratedRegex(@"\A[0-9eE+,.\s-]*\z", RegexOptions.NonBacktracking)]
    private static partial Regex NumberList();
    [GeneratedRegex(@"\A(?:\s*(?:matrix|translate|scale|rotate|skewX|skewY)\s*\([0-9eE+, .\s-]+\)\s*,?)*\s*\z", RegexOptions.NonBacktracking)]
    private static partial Regex Transform();
    [GeneratedRegex(@"[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?", RegexOptions.NonBacktracking)]
    private static partial Regex Numbers();
}
