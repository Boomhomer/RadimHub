using ImageMagick;

namespace RadimHub.ImageProcessing;

/// <summary>Resampling filter of one resize step (RH-051). Lanczos is the default and the only filter of fixed options.</summary>
public enum ResampleFilter { Lanczos, Mitchell, Bicubic, Bilinear, NearestNeighbor }

/// <summary>How a resize step reaches a target aspect ratio.</summary>
public enum AspectFit
{
    /// <summary>Keeps all content inside the target box; the output keeps the input ratio. Needs a target size.</summary>
    Contain,
    /// <summary>Covers the target box and crops the excess by the anchor.</summary>
    Crop,
    /// <summary>Fits inside the target box and fills the rest of the canvas by the anchor.</summary>
    Pad,
    /// <summary>Explicit distortion to the exact box.</summary>
    Stretch,
}

/// <summary>Target aspect ratio <c>Width : Height</c>; both terms are positive finite numbers, presets are just numbers.</summary>
public readonly record struct AspectRatio(double Width, double Height)
{
    internal const double MaxRatio = 100;
    internal bool IsValid => double.IsFinite(Width) && double.IsFinite(Height) && Width > 0 && Height > 0 &&
        Width / Height is >= 1 / MaxRatio and <= MaxRatio;
    internal double Value => Width / Height;
}

/// <summary>Shared geometry of resize, crop, canvas and border steps: one anchor model and one placement function.</summary>
internal static class ImageGeometry
{
    internal static bool IsLegacyAnchor(CropAnchor anchor) => anchor is CropAnchor.Center or CropAnchor.TopLeft or CropAnchor.BottomRight;

    /// <summary>
    /// Offset of the content inside a box (positive excess) or of the cut-out inside the content (negative excess is
    /// mirrored by the caller). Left/top = 0, centre = excess / 2 rounded towards zero, right/bottom = excess.
    /// For the three legacy anchors this is exactly the historical FillCrop offset.
    /// </summary>
    internal static (int X, int Y) Offset(CropAnchor anchor, int excessX, int excessY)
    {
        int horizontal = anchor switch
        {
            CropAnchor.TopLeft or CropAnchor.Left or CropAnchor.BottomLeft => 0,
            CropAnchor.TopRight or CropAnchor.Right or CropAnchor.BottomRight => excessX,
            _ => excessX / 2,
        };
        int vertical = anchor switch
        {
            CropAnchor.TopLeft or CropAnchor.Top or CropAnchor.TopRight => 0,
            CropAnchor.BottomLeft or CropAnchor.Bottom or CropAnchor.BottomRight => excessY,
            _ => excessY / 2,
        };
        return (horizontal, vertical);
    }

    internal static FilterType Filter(ResampleFilter filter) => filter switch
    {
        ResampleFilter.Mitchell => FilterType.Mitchell,
        ResampleFilter.Bicubic => FilterType.Catrom,
        ResampleFilter.Bilinear => FilterType.Triangle,
        ResampleFilter.NearestNeighbor => FilterType.Point,
        _ => FilterType.Lanczos,
    };

    /// <summary>
    /// Puts the image on a <paramref name="width"/> × <paramref name="height"/> canvas placed by the anchor; parts outside
    /// the canvas are cut off. The size is checked against the limits before allocation. Transparent fill enables alpha.
    /// </summary>
    /// <param name="flatten">
    /// True for Pad: like the historical centred Pad, transparent parts of the content are composed over the fill colour.
    /// False for canvas and border: the content and its alpha are kept unchanged.
    /// </param>
    internal static void Place(MagickImage image, int width, int height, CropAnchor anchor, RgbaColor fill, ImageProcessingLimits limits, bool flatten = false)
    {
        var (x, y) = Offset(anchor, width - (int)image.Width, height - (int)image.Height);
        Extend(image, width, height, x, y, fill, limits, flatten);
    }

    /// <summary>
    /// The one canvas function of resize, canvas and border: the content's top left corner goes to (<paramref name="x"/>,
    /// <paramref name="y"/>) of the new canvas (negative = cut off), the rest is filled.
    /// </summary>
    internal static void Extend(MagickImage image, int width, int height, int x, int y, RgbaColor fill, ImageProcessingLimits limits, bool flatten = false)
    {
        Validation.Dimensions(width, height, limits);
        if (fill.A < 255 && !image.HasAlpha) image.Alpha(AlphaAction.Set);
        if (width == image.Width && height == image.Height && x == 0 && y == 0) return;
        var compose = image.Compose;
        // Extent composes the image over the fill; Copy keeps the content's own pixels (and alpha) exactly.
        if (!flatten) image.Compose = CompositeOperator.Copy;
        try { image.Extent(new MagickGeometry(-x, -y, (uint)width, (uint)height), ImageTransforms.Color(fill)); }
        finally { image.Compose = compose; }
        image.ResetPage();
    }

    /// <summary>Pixels of a value in <paramref name="unit"/>: percent of <paramref name="size"/> rounded half away from zero.</summary>
    internal static int Pixels(double value, int size, GeometryUnit unit) =>
        unit == GeometryUnit.Pixels ? (int)value : (int)Math.Round(value * size / 100, MidpointRounding.AwayFromZero);

    /// <summary>The largest box of ratio <paramref name="q"/> (width / height) inside the input, at least 1 px.</summary>
    internal static (int Width, int Height) InnerBox(int width, int height, double q) => width / (double)height > q
        ? ((int)Math.Min(width, Round(height * q)), height)
        : (width, (int)Math.Min(height, Round(width / q)));

    /// <summary>The smallest box of ratio <paramref name="q"/> containing the input.</summary>
    internal static (long Width, long Height) OuterBox(int width, int height, double q) => width / (double)height > q
        ? (width, Math.Max(height, Round(width / q)))
        : (Math.Max(width, Round(height * q)), height);

    /// <summary>
    /// Resolves an aspect-ratio step into the concrete resize options it means for an input of <paramref name="width"/> ×
    /// <paramref name="height"/>. With a target width or height the box follows from the ratio; without one the crop and
    /// stretch strategies use the largest box of the ratio inside the input and the pad strategy the smallest box of the
    /// ratio containing the input, all at scale 1.
    /// </summary>
    internal static ImageResizeOptions ResolveAspect(int width, int height, ImageResizeOptions resize, AspectRatio ratio, AspectFit fit, ImageProcessingLimits limits)
    {
        double q = ratio.Value;
        long w, h;
        bool target = resize.Width is not null || resize.Height is not null;
        if (resize.Width is int targetWidth) { w = targetWidth; h = Round(targetWidth / q); }
        else if (resize.Height is int targetHeight) { h = targetHeight; w = Round(targetHeight * q); }
        else
        {
            Validation.Require(fit != AspectFit.Contain, ImageErrorCode.InvalidOptions,
                "Zachování obsahu bez cílového rozměru nic nemění; zadejte šířku nebo výšku.");
            (w, h) = fit == AspectFit.Pad ? OuterBox(width, height, q) : InnerBox(width, height, q);
        }
        Validation.Require(w <= limits.MaxDimension && h <= limits.MaxDimension, ImageErrorCode.ResourceLimit,
            "Rozměr vypočtený z poměru stran překračuje limit.");
        var mode = fit switch
        {
            AspectFit.Contain => ImageResizeMode.Fit,
            AspectFit.Crop => ImageResizeMode.FillCrop,
            AspectFit.Pad => ImageResizeMode.Pad,
            _ => ImageResizeMode.Stretch,
        };
        // At scale 1 nothing is enlarged, so the no-upscale rule cannot reject the box derived from the input.
        return resize with { Mode = mode, Width = (int)w, Height = (int)h, Percent = null, AllowUpscale = resize.AllowUpscale || !target };
    }

    internal static long Round(double value) => Math.Max(1, (long)Math.Min(int.MaxValue, Math.Round(value, MidpointRounding.AwayFromZero)));
}
