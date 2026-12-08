namespace RadimHub.ImageProcessing;

internal sealed class ProcessingFailure(ImageErrorCode code, string message, string? detail = null) : Exception(message)
{
    internal ImageProcessingError Error { get; } = new(code, message, detail);
}

internal static class Validation
{
    internal static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, ImageErrorCode code, string message)
    {
        if (!condition) throw new ProcessingFailure(code, message);
    }
    internal static void Limits(ImageProcessingLimits limits)
    {
        if (limits.MaxInputBytes is < 1 or > 64L * 1024 * 1024 ||
            limits.MaxOutputBytes is < 1 or > 128L * 1024 * 1024 ||
            limits.MaxPixels is < 1 or > 32_000_000 || limits.MaxDimension is < 1 or > 16_384 ||
            limits.MaxProfileBytes is < 128 or > 4 * 1024 * 1024 ||
            limits.MaxMetadataBytes < limits.MaxProfileBytes || limits.MaxMetadataBytes > 8 * 1024 * 1024 ||
            limits.MaxContainerEntries is < 1 or > 4096)
            throw new ArgumentOutOfRangeException(nameof(limits), "Limity mohou pouze zpřísnit procesové maximum.");
    }
    internal static void Dimensions(long width, long height, ImageProcessingLimits limits)
    {
        Require(width > 0 && height > 0, ImageErrorCode.InvalidImage, "Obrázek nemá platné rozměry.");
        Require(width <= limits.MaxDimension && height <= limits.MaxDimension && width <= limits.MaxPixels / height,
            ImageErrorCode.ResourceLimit, "Rozměry obrázku překračují povolený limit.");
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
        Require(o.WhiteBorderTrim!.Padding is >= 0 and <= 16_384 && o.WhiteBorderTrim.Threshold > 0,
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
