using ImageMagick;

namespace RadimHub.ImageProcessing;

/// <summary>Unit of crop and border values: pixels, or percent of the operation's input (horizontal of the width, vertical of the height).</summary>
public enum GeometryUnit { Pixels, Percent }

/// <summary>Four distances, one per side.</summary>
public readonly record struct ImageEdges(double Left, double Top, double Right, double Bottom)
{
    internal IEnumerable<double> All => [Left, Top, Right, Bottom];
}

/// <summary>How a manual crop is given.</summary>
public enum CropMode
{
    /// <summary>Distances cut from each side.</summary>
    Margins,
    /// <summary>A rectangle X, Y, width, height with the origin at the top left corner of the input.</summary>
    Rectangle,
    /// <summary>The largest area of the ratio inside the input, placed by the anchor.</summary>
    AspectRatio,
}

/// <summary>Numeric manual crop (RH-006). A crop outside the image or leaving nothing fails; it is never shifted or shrunk.</summary>
public sealed record CropOperation : ImageEditOperation
{
    public CropOperation(Guid id, bool enabled = true) : base(id, enabled) { }
    public CropMode Mode { get; init; }
    public GeometryUnit Unit { get; init; }
    /// <summary>Used by <see cref="CropMode.Margins"/>; zero otherwise.</summary>
    public ImageEdges Margins { get; init; }
    /// <summary>Used by <see cref="CropMode.Rectangle"/>: left, top, width, height; zero otherwise.</summary>
    public double X { get; init; }
    public double Y { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }
    /// <summary>Used by <see cref="CropMode.AspectRatio"/>; null otherwise.</summary>
    public AspectRatio? Ratio { get; init; }
    /// <summary>Used by <see cref="CropMode.AspectRatio"/>; centre otherwise.</summary>
    public CropAnchor Anchor { get; init; }
    public override ImageEditOperationType Type => ImageEditOperationType.Crop;

    internal void Validate()
    {
        Validation.Require(Enum.IsDefined(Mode) && Enum.IsDefined(Unit) && Enum.IsDefined(Anchor), ImageErrorCode.InvalidOptions, "neznámý režim, jednotka nebo kotva ořezu.");
        bool percent = Unit == GeometryUnit.Percent;
        double[] values = [.. Margins.All, X, Y, Width, Height];
        Validation.Require(values.All(v => double.IsFinite(v) && v >= 0 && (percent ? v <= 100 : v <= 16_384 && v == Math.Floor(v))),
            ImageErrorCode.InvalidOptions, percent ? "hodnoty ořezu v % musí být 0–100." : "hodnoty ořezu v px musí být celá čísla 0–16 384.");
        switch (Mode)
        {
            case CropMode.Margins:
                Validation.Require(X == 0 && Y == 0 && Width == 0 && Height == 0 && Ratio is null && Anchor == CropAnchor.Center,
                    ImageErrorCode.InvalidOptions, "ořez okraji nemá obdélník ani poměr stran.");
                Validation.Require(!percent || Margins.Left + Margins.Right < 100 && Margins.Top + Margins.Bottom < 100,
                    ImageErrorCode.InvalidOptions, "protilehlé okraje ořezu musí dohromady být menší než 100 %.");
                break;
            case CropMode.Rectangle:
                Validation.Require(Margins == default && Ratio is null && Anchor == CropAnchor.Center, ImageErrorCode.InvalidOptions,
                    "ořez obdélníkem nemá okraje ani poměr stran.");
                Validation.Require(Width > 0 && Height > 0 && (!percent || X + Width <= 100 && Y + Height <= 100), ImageErrorCode.InvalidOptions,
                    "obdélník ořezu musí mít kladnou šířku i výšku a ležet uvnitř obrázku.");
                break;
            default:
                Validation.Require(Margins == default && X == 0 && Y == 0 && Width == 0 && Height == 0 && Unit == GeometryUnit.Pixels,
                    ImageErrorCode.InvalidOptions, "ořez poměrem stran nemá okraje ani obdélník.");
                Validation.Require(Ratio is { IsValid: true }, ImageErrorCode.InvalidOptions, "poměr stran musí být kladný a nejvýše 100 : 1.");
                break;
        }
    }

    /// <summary>The cut-out (x, y, width, height) for an input; fails when it leaves the image or nothing remains.</summary>
    internal (int X, int Y, int Width, int Height) Area(int width, int height)
    {
        int Horizontal(double v) => ImageGeometry.Pixels(v, width, Unit);
        int Vertical(double v) => ImageGeometry.Pixels(v, height, Unit);
        switch (Mode)
        {
            case CropMode.Margins:
            {
                int left = Horizontal(Margins.Left), top = Vertical(Margins.Top);
                int w = width - left - Horizontal(Margins.Right), h = height - top - Vertical(Margins.Bottom);
                Validation.Require(w >= 1 && h >= 1, ImageErrorCode.InvalidOptions, $"Ořez okraji by z obrázku {width} × {height} px nic neponechal.");
                return (left, top, w, h);
            }
            case CropMode.Rectangle:
            {
                int x = Horizontal(X), y = Vertical(Y), w = Math.Max(1, Horizontal(Width)), h = Math.Max(1, Vertical(Height));
                Validation.Require((long)x + w <= width && (long)y + h <= height, ImageErrorCode.InvalidOptions,
                    $"Výřez {x}, {y}, {w} × {h} px přesahuje obrázek {width} × {height} px.");
                return (x, y, w, h);
            }
            default:
            {
                var (w, h) = ImageGeometry.InnerBox(width, height, Ratio!.Value.Value);
                var (x, y) = ImageGeometry.Offset(Anchor, width - w, height - h);
                return (x, y, w, h);
            }
        }
    }
}

/// <summary>What the automatic crop treats as border.</summary>
public enum AutoCropMode
{
    /// <summary>Uniform border of the colour of the top left pixel.</summary>
    UniformColor,
    /// <summary>Border of a given colour.</summary>
    ReferenceColor,
    /// <summary>Transparent border (alpha up to the tolerance).</summary>
    Transparent,
}

/// <summary>
/// Automatic crop of uniform borders (RH-006). A visible pixel is border when every RGBA channel differs from a visible
/// reference by at most the tolerance. The hidden RGB of fully transparent pixels never matters: against a transparent
/// reference only alpha is compared (alpha up to the tolerance), and a fully transparent pixel never matches a visible
/// reference, whatever the tolerance – a transparent pixel never counts as white. When everything is border the image
/// stays unchanged with a warning.
/// </summary>
public sealed record AutoCropOperation : ImageEditOperation
{
    public AutoCropOperation(Guid id, bool enabled = true) : base(id, enabled) { }
    public AutoCropMode Mode { get; init; }
    /// <summary>Used by <see cref="AutoCropMode.ReferenceColor"/>; transparent otherwise.</summary>
    public RgbaColor Color { get; init; } = RgbaColor.Transparent;
    public byte Tolerance { get; init; } = 8;
    /// <summary>Pixels of border kept around the content, limited by the image.</summary>
    public int Padding { get; init; }
    public override ImageEditOperationType Type => ImageEditOperationType.AutoCrop;

    internal void Validate()
    {
        Validation.Require(Enum.IsDefined(Mode), ImageErrorCode.InvalidOptions, "neznámý režim automatického ořezu.");
        Validation.Require(Padding is >= 0 and <= 16_384, ImageErrorCode.InvalidOptions, "odsazení automatického ořezu musí být 0–16 384 px.");
        Validation.Require(Mode == AutoCropMode.ReferenceColor || Color == RgbaColor.Transparent, ImageErrorCode.InvalidOptions,
            "barvu okraje lze zadat jen v režimu Referenční barva.");
    }
}

/// <summary>How the canvas size is given.</summary>
public enum CanvasMode
{
    /// <summary>Width × height in pixels.</summary>
    Exact,
    /// <summary>Pixels added to (or, when negative, taken from) the width and height.</summary>
    Relative,
    /// <summary>Percent of the input width and height.</summary>
    Percent,
    /// <summary>The smallest canvas of the ratio containing the input; never smaller, never distorted.</summary>
    AspectRatio,
}

/// <summary>What a canvas smaller than the image does.</summary>
public enum CanvasShrink { Reject, Crop }

/// <summary>Changes the canvas without scaling the content (RH-028); the content is placed by the anchor.</summary>
public sealed record CanvasOperation : ImageEditOperation
{
    public CanvasOperation(Guid id, bool enabled = true) : base(id, enabled) { }
    public CanvasMode Mode { get; init; }
    /// <summary>Exact: pixels ≥ 1; Relative: pixels, may be negative; Percent: percent &gt; 0; zero for AspectRatio.</summary>
    public double Width { get; init; }
    public double Height { get; init; }
    /// <summary>Used by <see cref="CanvasMode.AspectRatio"/>; null otherwise.</summary>
    public AspectRatio? Ratio { get; init; }
    public CropAnchor Anchor { get; init; }
    public RgbaColor Fill { get; init; } = RgbaColor.Transparent;
    public CanvasShrink Shrink { get; init; }
    public override ImageEditOperationType Type => ImageEditOperationType.Canvas;

    internal void Validate(ImageProcessingLimits limits)
    {
        Validation.Require(Enum.IsDefined(Mode) && Enum.IsDefined(Anchor) && Enum.IsDefined(Shrink), ImageErrorCode.InvalidOptions,
            "neznámý režim, kotva nebo chování plátna.");
        Validation.Require(double.IsFinite(Width) && double.IsFinite(Height), ImageErrorCode.InvalidOptions, "rozměr plátna musí být číslo.");
        bool whole = Width == Math.Floor(Width) && Height == Math.Floor(Height);
        switch (Mode)
        {
            case CanvasMode.Exact:
                Validation.Require(whole && Width >= 1 && Height >= 1 && Ratio is null, ImageErrorCode.InvalidOptions, "přesné plátno potřebuje celé rozměry v px.");
                Validation.Dimensions((long)Width, (long)Height, limits);
                break;
            case CanvasMode.Relative:
                Validation.Require(whole && Math.Abs(Width) <= limits.MaxDimension && Math.Abs(Height) <= limits.MaxDimension && Ratio is null,
                    ImageErrorCode.InvalidOptions, $"změna plátna musí být celé číslo v rozsahu ±{limits.MaxDimension} px.");
                break;
            case CanvasMode.Percent:
                Validation.Require(Width is > 0 and <= 10_000 && Height is > 0 and <= 10_000 && Ratio is null, ImageErrorCode.InvalidOptions,
                    "plátno v % musí být větší než 0 a nejvýše 10 000 %.");
                break;
            default:
                Validation.Require(Width == 0 && Height == 0 && Ratio is { IsValid: true }, ImageErrorCode.InvalidOptions,
                    "plátno podle poměru stran potřebuje platný poměr a žádné rozměry.");
                break;
        }
    }

    internal (int Width, int Height) Size(int width, int height, ImageProcessingLimits limits)
    {
        long w, h;
        switch (Mode)
        {
            case CanvasMode.Exact: w = (long)Width; h = (long)Height; break;
            case CanvasMode.Relative: w = width + (long)Width; h = height + (long)Height; break;
            case CanvasMode.Percent: w = ImageGeometry.Round(width * Width / 100); h = ImageGeometry.Round(height * Height / 100); break;
            default: (w, h) = ImageGeometry.OuterBox(width, height, Ratio!.Value.Value); break;
        }
        Validation.Require(w >= 1 && h >= 1, ImageErrorCode.InvalidOptions, $"Plátno by z obrázku {width} × {height} px nic neponechalo.");
        Validation.Dimensions(w, h, limits);
        Validation.Require(Shrink == CanvasShrink.Crop || w >= width && h >= height, ImageErrorCode.InvalidOptions,
            $"Plátno {w} × {h} px je menší než obrázek {width} × {height} px; zvolte oříznutí nebo větší plátno.");
        return ((int)w, (int)h);
    }
}

/// <summary>Adds a border on each side (RH-028), through the same canvas function.</summary>
public sealed record BorderOperation : ImageEditOperation
{
    public BorderOperation(Guid id, bool enabled = true) : base(id, enabled) { }
    public GeometryUnit Unit { get; init; }
    public ImageEdges Edges { get; init; }
    public RgbaColor Fill { get; init; } = RgbaColor.White;
    public override ImageEditOperationType Type => ImageEditOperationType.Border;

    internal void Validate()
    {
        Validation.Require(Enum.IsDefined(Unit), ImageErrorCode.InvalidOptions, "neznámá jednotka okrajů.");
        bool percent = Unit == GeometryUnit.Percent;
        Validation.Require(Edges.All.All(v => double.IsFinite(v) && v >= 0 && (percent ? v <= 100 : v <= 16_384 && v == Math.Floor(v))),
            ImageErrorCode.InvalidOptions, percent ? "okraje v % musí být 0–100." : "okraje v px musí být celá čísla 0–16 384.");
    }

    /// <summary>Left and top offset of the content and the new size.</summary>
    internal (int X, int Y, int Width, int Height) Layout(int width, int height, ImageProcessingLimits limits)
    {
        long left = ImageGeometry.Pixels(Edges.Left, width, Unit), right = ImageGeometry.Pixels(Edges.Right, width, Unit);
        long top = ImageGeometry.Pixels(Edges.Top, height, Unit), bottom = ImageGeometry.Pixels(Edges.Bottom, height, Unit);
        long w = width + left + right, h = height + top + bottom;
        Validation.Dimensions(w, h, limits);
        return ((int)left, (int)top, (int)w, (int)h);
    }
}

internal interface IBorderTest { bool IsBorder(byte r, byte g, byte b, byte a); }

/// <summary>The historical white trim: fully transparent, or opaque with every channel at least the threshold.</summary>
internal readonly struct WhiteBorder(byte threshold) : IBorderTest
{
    public bool IsBorder(byte r, byte g, byte b, byte a) => a == 0 || a == byte.MaxValue && r >= threshold && g >= threshold && b >= threshold;
}

/// <summary>
/// Border of a reference colour. The RGB of a fully transparent pixel is hidden and never compared:
/// a fully transparent reference matches pixels whose alpha is at most the tolerance (like <see cref="TransparentBorder"/>),
/// a fully transparent pixel never matches a visible reference whatever the tolerance, and two visible colours match when
/// every RGBA channel differs by at most the tolerance.
/// </summary>
internal readonly struct ColorBorder(RgbaColor reference, byte tolerance) : IBorderTest
{
    public bool IsBorder(byte r, byte g, byte b, byte a)
    {
        if (reference.A == 0) return a <= tolerance;
        if (a == 0) return false;
        return Math.Abs(r - reference.R) <= tolerance && Math.Abs(g - reference.G) <= tolerance &&
            Math.Abs(b - reference.B) <= tolerance && Math.Abs(a - reference.A) <= tolerance;
    }
}

internal readonly struct TransparentBorder(byte tolerance) : IBorderTest
{
    public bool IsBorder(byte r, byte g, byte b, byte a) => a <= tolerance;
}
