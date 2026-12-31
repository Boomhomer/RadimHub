using System.Globalization;

namespace RadimHub.ImageProcessing;

internal sealed class ProcessingFailure(ImageErrorCode code, string message, string? detail = null) : Exception(message)
{
    internal ImageProcessingError Error { get; } = new(code, message, detail);
}

internal static class Validation
{
    private static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");

    internal static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024 * 1024)).ToString("0.##", Czech) + " GiB";
        if (bytes >= 1024L * 1024) return (bytes / (1024.0 * 1024)).ToString("0.##", Czech) + " MiB";
        if (bytes >= 1024L) return (bytes / 1024.0).ToString("0.#", Czech) + " KiB";
        return bytes.ToString("N0", Czech) + " B";
    }

    internal static string FormatMpx(long pixels) => (pixels / 1_000_000.0).ToString("0.#", Czech) + " Mpx";

    internal static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, ImageErrorCode code, string message, string? detail = null)
    {
        if (!condition) throw new ProcessingFailure(code, message, detail);
    }

    /// <summary>A 16-bit PNG is reduced to 8 bits by the engine; every other deep input stays refused.</summary>
    internal static void Depth(ContainerInfo header, uint decoded, string message) =>
        Require(decoded <= 8 || header is { Format: ImageFileFormat.Png, Depth: 16 }, ImageErrorCode.UnsupportedBitDepth, message);

    internal static void Limits(ImageProcessingLimits limits)
    {
        if (limits.MaxInputBytes is < 1 or > ImageProcessingLimits.DefaultMaxInputBytes ||
            limits.MaxOutputBytes is < 1 or > ImageProcessingLimits.DefaultMaxOutputBytes ||
            limits.MaxPixels is < 1 or > ImageProcessingLimits.DefaultMaxPixels ||
            limits.MaxDimension is < 1 or > ImageProcessingLimits.DefaultMaxDimension ||
            limits.MaxProfileBytes is < 128 or > ImageProcessingLimits.DefaultMaxProfileBytes ||
            limits.MaxMetadataBytes < limits.MaxProfileBytes || limits.MaxMetadataBytes > ImageProcessingLimits.DefaultMaxMetadataBytes ||
            limits.MaxContainerEntries is < 1 or > ImageProcessingLimits.DefaultMaxContainerEntries)
            throw new ArgumentOutOfRangeException(nameof(limits), "Limity mohou pouze zpřísnit procesové maximum.");
    }

    internal static void Dimensions(long width, long height, ImageProcessingLimits limits)
    {
        Require(width > 0 && height > 0, ImageErrorCode.InvalidImage, "Obrázek nemá platné rozměry.");
        if (width > limits.MaxDimension || height > limits.MaxDimension)
        {
            throw new ProcessingFailure(ImageErrorCode.ResourceLimit,
                $"Rozměry obrázku ({width.ToString("N0", Czech)} × {height.ToString("N0", Czech)} px) překračují limit {limits.MaxDimension.ToString("N0", Czech)} px na jednu stranu. Zmenšete obrázek nebo upravte cílové rozměry.");
        }
        long pixels;
        try
        {
            pixels = checked(width * height);
            _ = checked(width * 4L);
            _ = checked(pixels * 4L);
        }
        catch (OverflowException)
        {
            throw new ProcessingFailure(ImageErrorCode.ResourceLimit,
                $"Rozměry obrázku ({width.ToString("N0", Czech)} × {height.ToString("N0", Czech)} px) překračují povolený pixelový limit {FormatMpx(limits.MaxPixels)}.");
        }
        if (pixels > limits.MaxPixels)
        {
            throw new ProcessingFailure(ImageErrorCode.ResourceLimit,
                $"Počet pixelů obrázku ({FormatMpx(pixels)}, {width.ToString("N0", Czech)} × {height.ToString("N0", Czech)} px) překračuje limit {FormatMpx(limits.MaxPixels)}. Zmenšete rozměry obrázku.");
        }
    }

    internal static void CodecDimensions(long width, long height, ImageFileFormat format)
    {
        if (format == ImageFileFormat.WebP && (width > ImageProcessingLimits.WebPMaxDimension || height > ImageProcessingLimits.WebPMaxDimension))
        {
            throw new ProcessingFailure(ImageErrorCode.ResourceLimit,
                $"Formát WebP podporuje rozměry nejvýše {ImageProcessingLimits.WebPMaxDimension.ToString("N0", Czech)} × {ImageProcessingLimits.WebPMaxDimension.ToString("N0", Czech)} px (obrázek má {width.ToString("N0", Czech)} × {height.ToString("N0", Czech)} px). Zmenšete rozměry nebo zvolte PNG, JPEG či TIFF.");
        }
    }
    /// <summary>A pipeline replaces the fixed trim and resize of the options; both at once would be ambiguous.</summary>
    /// <param name="conversion">True before a conversion: the assets of enabled overlay steps must be resolved.</param>
    internal static void Pipeline(ImageConversionOptions options, ImageEditPipeline? pipeline, ImageProcessingLimits limits, bool conversion = false)
    {
        Require(pipeline is not null, ImageErrorCode.InvalidOptions, "Chybí pipeline úprav.");
        Require(options.Resize.Mode == ImageResizeMode.None && !options.WhiteBorderTrim.Enabled, ImageErrorCode.InvalidOptions,
            "Při použití pipeline se rozměry a ořez nastavují jen v jejích krocích.");
        pipeline!.Validate(limits);
        if (conversion) pipeline.ValidateAssets();
    }

    internal static void Options(ImageConversionOptions? options, ImageProcessingLimits limits)
    {
        Require(options is not null, ImageErrorCode.InvalidOptions, "Chybí nastavení konverze.");
        var o = options!;
        Require(Enum.IsDefined(o.Format) && Enum.IsDefined(o.Metadata) && Enum.IsDefined(o.TiffCompression), ImageErrorCode.InvalidOptions, "Neznámý formát nebo režim metadat.");
        Require(o.Quality is >= 1 and <= 100 && o.PngCompression is >= 0 and <= 9,
            ImageErrorCode.InvalidOptions, "Kvalita musí být 1–100 a komprese PNG 0–9.");
        Require(!o.WebPLossless || o.Format == ImageFileFormat.WebP, ImageErrorCode.InvalidOptions, "Bezztrátový WebP vyžaduje formát WebP.");
        Require((!o.JpegProgressive || o.Format == ImageFileFormat.Jpeg) && o.AvifSpeed is >= 0 and <= 9 &&
            o.GifColors is >= 2 and <= 256, ImageErrorCode.InvalidOptions, "Neplatná volba JPEG, AVIF nebo GIF.");
        Require(o.JpegBackground.A == 255, ImageErrorCode.InvalidOptions, "Pozadí JPEG musí být neprůhledné.");
        Require(!o.PreserveGps || o.Metadata == ImageMetadataMode.Preserve, ImageErrorCode.InvalidOptions, "Zachování GPS vyžaduje zachování metadat.");
        Require(o.WhiteBorderTrim is not null && o.Resize is not null, ImageErrorCode.InvalidOptions, "Chybí nastavení rozměrů nebo ořezu.");
        Require(o.WhiteBorderTrim!.Padding >= 0 && o.WhiteBorderTrim.Padding <= limits.MaxDimension && o.WhiteBorderTrim.Threshold > 0,
            ImageErrorCode.InvalidOptions, "Neplatný práh nebo odsazení bílého ořezu.");
        Resize(o.Resize!, limits, pipeline: false);
    }

    /// <summary>
    /// Resize settings. Fixed options (Prism's collapsed default order, Synapse, downloads) accept only the modes and
    /// anchors that existed before IC-C, so a newer value is rejected there instead of being ignored.
    /// </summary>
    internal static void Resize(ImageResizeOptions r, ImageProcessingLimits limits, bool pipeline)
    {
        Require(Enum.IsDefined(r.Mode) && Enum.IsDefined(r.Anchor), ImageErrorCode.InvalidOptions, "Neznámý režim změny rozměrů.");
        Require(pipeline || r.Mode <= ImageResizeMode.FillCrop && ImageGeometry.IsLegacyAnchor(r.Anchor), ImageErrorCode.InvalidOptions,
            "Tento režim rozměrů nebo kotva je dostupná jen v krocích pipeline úprav.");
        bool valid = r.Mode switch
        {
            ImageResizeMode.None => r.Width is null && r.Height is null && r.Percent is null && !r.AllowUpscale,
            ImageResizeMode.Fit or ImageResizeMode.Pad or ImageResizeMode.FillCrop or ImageResizeMode.Cover or ImageResizeMode.Stretch
                => r.Width > 0 && r.Height > 0 && r.Percent is null,
            ImageResizeMode.Width => r.Width > 0 && r.Height is null && r.Percent is null,
            ImageResizeMode.Height => r.Height > 0 && r.Width is null && r.Percent is null,
            ImageResizeMode.Percentage => r.Width is null && r.Height is null && r.Percent is > 0 && double.IsFinite(r.Percent.Value),
            ImageResizeMode.AspectRatio => r.Percent is null && (r.Width is null || r.Height is null) && (r.Width ?? 1) > 0 && (r.Height ?? 1) > 0,
            _ => false,
        };
        Require(valid, ImageErrorCode.InvalidOptions, "Konfliktní nebo neúplné nastavení změny rozměrů.");
        Require((r.Width ?? 1) <= limits.MaxDimension && (r.Height ?? 1) <= limits.MaxDimension,
            ImageErrorCode.ResourceLimit, "Cílový rozměr překračuje limit.");
        if (r.Mode is ImageResizeMode.Pad or ImageResizeMode.FillCrop or ImageResizeMode.Stretch) Dimensions(r.Width!.Value, r.Height!.Value, limits);
    }
}
