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

    internal void Validate(ImageProcessingLimits? limits = null)
    {
        limits ??= new();
        Validation.Require(Enum.IsDefined(Mode) && Enum.IsDefined(Unit) && Enum.IsDefined(Anchor), ImageErrorCode.InvalidOptions, "neznámý režim, jednotka nebo kotva ořezu.");
        bool percent = Unit == GeometryUnit.Percent;
        double[] values = [.. Margins.All, X, Y, Width, Height];
        Validation.Require(values.All(v => double.IsFinite(v) && v >= 0 && (percent ? v <= 100 : v <= limits.MaxDimension && v == Math.Floor(v))),
            ImageErrorCode.InvalidOptions, percent ? "hodnoty ořezu v % musí být 0–100." : $"hodnoty ořezu v px musí být celá čísla 0–{limits.MaxDimension:N0}.");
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

    internal void Validate(ImageProcessingLimits? limits = null)
    {
        limits ??= new();
        Validation.Require(Enum.IsDefined(Mode), ImageErrorCode.InvalidOptions, "neznámý režim automatického ořezu.");
        Validation.Require(Padding >= 0 && Padding <= limits.MaxDimension, ImageErrorCode.InvalidOptions, $"odsazení automatického ořezu musí být 0–{limits.MaxDimension:N0} px.");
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

    internal void Validate(ImageProcessingLimits? limits = null)
    {
        limits ??= new();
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

    internal void Validate(ImageProcessingLimits? limits = null)
    {
        limits ??= new();
        Validation.Require(Enum.IsDefined(Unit), ImageErrorCode.InvalidOptions, "neznámá jednotka okrajů.");
        bool percent = Unit == GeometryUnit.Percent;
        Validation.Require(Edges.All.All(v => double.IsFinite(v) && v >= 0 && (percent ? v <= 100 : v <= limits.MaxDimension && v == Math.Floor(v))),
            ImageErrorCode.InvalidOptions, percent ? "okraje v % musí být 0–100." : $"okraje v px musí být celá čísla 0–{limits.MaxDimension:N0}.");
    }

    /// <summary>Left and top offset of the content and the new size.</summary>
    internal (int X, int Y, int Width, int Height) Layout(int width, int height, ImageProcessingLimits limits)
    {
        long left = ImageGeometry.Pixels(Edges.Left, width, Unit), right = ImageGeometry.Pixels(Edges.Right, width, Unit);
        long top = ImageGeometry.Pixels(Edges.Top, height, Unit), bottom = ImageGeometry.Pixels(Edges.Bottom, height, Unit);
        long w = checked(width + left + right), h = checked(height + top + bottom);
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

/// <summary>How the size of an inserted graphic is given. The ratio of the asset is always kept; it is never distorted.</summary>
public enum OverlaySizeMode
{
    /// <summary>The size of the asset.</summary>
    Original,
    /// <summary>A width and/or height in pixels; with both, the largest size of the asset ratio inside that box.</summary>
    Pixels,
    /// <summary>The measured dimension of the graphic is a percentage of a dimension of the image.</summary>
    PercentOfImage,
    /// <summary>Both dimensions are a percentage of the asset.</summary>
    PercentOfAsset,
}

/// <summary>Dimension of the image a percentage refers to.</summary>
public enum OverlayReference { ImageWidth, ImageHeight, ShorterSide, LongerSide }

/// <summary>Which dimension of the graphic a percentage of the image determines; the other follows from the ratio.</summary>
public enum OverlayDimension { Width, Height }

/// <summary>Reference of percentage offsets: the matching dimension (horizontal of the width) or the shorter side for both.</summary>
public enum OverlayOffsetReference { MatchingSide, ShorterSide }

/// <summary>What a graphic reaching outside the image does.</summary>
public enum OverlayOverflow
{
    /// <summary>The item fails with an explanation; nothing is moved, scaled or cut silently.</summary>
    Reject,
    /// <summary>The part outside the image is cut off.</summary>
    Clip,
}

/// <summary>
/// Inserts a graphic asset (logo, watermark, label) over the image (IC-D, RH-026). Coordinates refer to the current input
/// of the step. The graphic is placed by the anchor and shifted by the offsets: a positive offset moves it inwards from the
/// anchored edge (from the left or top edge to the right or down, from the right or bottom edge to the left or up) and on a
/// centred axis to the right or down from the centre. Its alpha is multiplied by the opacity and it is composed over the
/// image; the canvas never changes. The asset itself is resolved by <see cref="AssetId"/> from
/// <see cref="ImageEditPipeline.WithAssets"/>.
/// </summary>
public sealed record OverlayOperation : ImageEditOperation
{
    public const double MaxPercent = 1000;

    public OverlayOperation(Guid id, Guid assetId, bool enabled = true) : base(id, enabled) => AssetId = assetId;
    /// <summary>Identity of the asset in the caller's library.</summary>
    public Guid AssetId { get; init; }
    public OverlaySizeMode SizeMode { get; init; }
    /// <summary>Used by <see cref="OverlaySizeMode.Pixels"/>: at least one of them; null otherwise.</summary>
    public int? Width { get; init; }
    public int? Height { get; init; }
    /// <summary>Used by the percentage modes: greater than 0 and at most <see cref="MaxPercent"/>; zero otherwise.</summary>
    public double Percent { get; init; }
    /// <summary>Used by <see cref="OverlaySizeMode.PercentOfImage"/>; the image width otherwise.</summary>
    public OverlayReference Reference { get; init; }
    /// <summary>Used by <see cref="OverlaySizeMode.PercentOfImage"/>; the width otherwise.</summary>
    public OverlayDimension Measured { get; init; }
    public CropAnchor Anchor { get; init; }
    public GeometryUnit OffsetUnit { get; init; }
    /// <summary>Horizontal and vertical offsets; whole pixels, or percent between −100 and 100.</summary>
    public double OffsetX { get; init; }
    public double OffsetY { get; init; }
    /// <summary>Used by percentage offsets; the matching side otherwise.</summary>
    public OverlayOffsetReference OffsetReference { get; init; }
    /// <summary>0–100; multiplies the alpha of the asset.</summary>
    public int Opacity { get; init; } = 100;
    /// <summary>Resampling filter, used only when the size of the graphic differs from the asset.</summary>
    public ResampleFilter Filter { get; init; }
    public OverlayOverflow Overflow { get; init; }
    public override ImageEditOperationType Type => ImageEditOperationType.Overlay;

    internal void Validate(ImageProcessingLimits? limits = null)
    {
        limits ??= new();
        Validation.Require(AssetId != Guid.Empty, ImageErrorCode.InvalidOptions, "není vybrán grafický podklad.");
        Validation.Require(Enum.IsDefined(SizeMode) && Enum.IsDefined(Reference) && Enum.IsDefined(Measured) && Enum.IsDefined(Anchor) &&
            Enum.IsDefined(OffsetUnit) && Enum.IsDefined(OffsetReference) && Enum.IsDefined(Filter) && Enum.IsDefined(Overflow),
            ImageErrorCode.InvalidOptions, "neznámý režim, reference, kotva, filtr nebo chování grafiky.");
        bool percent = SizeMode is OverlaySizeMode.PercentOfImage or OverlaySizeMode.PercentOfAsset;
        Validation.Require(SizeMode == OverlaySizeMode.Pixels || Width is null && Height is null, ImageErrorCode.InvalidOptions,
            "rozměry v px patří jen k režimu Pixely.");
        Validation.Require(percent || Percent == 0, ImageErrorCode.InvalidOptions, "procenta patří jen k procentním režimům velikosti.");
        Validation.Require(SizeMode == OverlaySizeMode.PercentOfImage || Reference == OverlayReference.ImageWidth && Measured == OverlayDimension.Width,
            ImageErrorCode.InvalidOptions, "reference obrázku patří jen k režimu Procenta obrázku.");
        if (SizeMode == OverlaySizeMode.Pixels)
            Validation.Require((Width is not null || Height is not null) && Width is null or (> 0 and <= ImageProcessingLimits.DefaultMaxDimension) && Height is null or (> 0 and <= ImageProcessingLimits.DefaultMaxDimension)
                && (Width ?? 1) <= limits.MaxDimension && (Height ?? 1) <= limits.MaxDimension,
                ImageErrorCode.InvalidOptions, $"velikost grafiky v px potřebuje šířku nebo výšku 1–{limits.MaxDimension} px.");
        if (percent)
            Validation.Require(double.IsFinite(Percent) && Percent is > 0 and <= MaxPercent, ImageErrorCode.InvalidOptions,
                "velikost grafiky v % musí být větší než 0 a nejvýše 1 000 %.");
        bool pixels = OffsetUnit == GeometryUnit.Pixels;
        Validation.Require(new[] { OffsetX, OffsetY }.All(v => double.IsFinite(v) && (pixels ? Math.Abs(v) <= limits.MaxDimension && v == Math.Floor(v) : Math.Abs(v) <= 100)),
            ImageErrorCode.InvalidOptions, pixels ? $"odsazení v px musí být celé číslo v rozsahu ±{limits.MaxDimension:N0}." : "odsazení v % musí být v rozsahu ±100.");
        Validation.Require(!pixels || OffsetReference == OverlayOffsetReference.MatchingSide, ImageErrorCode.InvalidOptions,
            "reference odsazení patří jen k odsazení v %.");
        Validation.Require(Opacity is >= 0 and <= 100, ImageErrorCode.InvalidOptions, "krytí musí být 0–100 %.");
    }

    /// <summary>Size of the graphic for an image of <paramref name="width"/> × <paramref name="height"/>, aspect ratio of the asset kept.</summary>
    internal (int Width, int Height) Size(int width, int height, int assetWidth, int assetHeight, ImageProcessingLimits limits)
    {
        double ratio = assetWidth / (double)assetHeight;
        long w, h;
        switch (SizeMode)
        {
            case OverlaySizeMode.Original: w = assetWidth; h = assetHeight; break;
            case OverlaySizeMode.Pixels:
                if (Width is int bw && Height is int bh)
                {
                    // The largest size of the asset ratio inside the box, like ImageGeometry.InnerBox.
                    if (bw / (double)bh > ratio) { h = bh; w = Math.Min(bw, ImageGeometry.Round(bh * ratio)); }
                    else { w = bw; h = Math.Min(bh, ImageGeometry.Round(bw / ratio)); }
                }
                else if (Width is int onlyWidth) { w = onlyWidth; h = ImageGeometry.Round(onlyWidth / ratio); }
                else { h = Height!.Value; w = ImageGeometry.Round(h * ratio); }
                break;
            case OverlaySizeMode.PercentOfImage:
                int reference = Reference switch
                {
                    OverlayReference.ImageHeight => height,
                    OverlayReference.ShorterSide => Math.Min(width, height),
                    OverlayReference.LongerSide => Math.Max(width, height),
                    _ => width,
                };
                long measured = ImageGeometry.Round(reference * Percent / 100);
                if (Measured == OverlayDimension.Width) { w = measured; h = ImageGeometry.Round(measured / ratio); }
                else { h = measured; w = ImageGeometry.Round(measured * ratio); }
                break;
            default: w = ImageGeometry.Round(assetWidth * Percent / 100); h = ImageGeometry.Round(assetHeight * Percent / 100); break;
        }
        Validation.Require(w <= limits.MaxDimension && h <= limits.MaxDimension && w <= limits.MaxPixels / h, ImageErrorCode.ResourceLimit,
            $"Vkládaná grafika {w} × {h} px překračuje limit rozměrů.");
        return ((int)w, (int)h);
    }

    /// <summary>Top left corner of a graphic of <paramref name="w"/> × <paramref name="h"/> in the image; may lie outside.</summary>
    internal (int X, int Y) Position(int width, int height, int w, int h)
    {
        int Offset(double value, int side) => OffsetUnit == GeometryUnit.Pixels ? (int)value
            : (int)Math.Round(value * (OffsetReference == OverlayOffsetReference.ShorterSide ? Math.Min(width, height) : side) / 100, MidpointRounding.AwayFromZero);
        var (x, y) = ImageGeometry.Offset(Anchor, width - w, height - h);
        int dx = Offset(OffsetX, width), dy = Offset(OffsetY, height);
        x += Anchor is CropAnchor.TopRight or CropAnchor.Right or CropAnchor.BottomRight ? -dx : dx;
        y += Anchor is CropAnchor.BottomLeft or CropAnchor.Bottom or CropAnchor.BottomRight ? -dy : dy;
        return (x, y);
    }
}
