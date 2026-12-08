namespace RadimHub.ImageProcessing;

/// <summary>What happens when no attempt reaches the target size.</summary>
public enum TargetSizePolicy
{
    /// <summary>The smallest result is saved and the item gets a warning; it is never reported as meeting the target.</summary>
    SaveBestWithWarning,
    /// <summary>Nothing is saved and the item fails with <see cref="ImageErrorCode.TargetSizeNotMet"/>.</summary>
    Fail,
}

/// <summary>
/// Compression to a maximum file size (IC-D, RH-024). It is part of the fixed final phase: the editing operations run once,
/// and every encoding attempt starts from the same finished, not yet encoded image. Supported only by lossy encoders whose
/// quality changes the size: JPEG, lossy WebP and AVIF. The format and the lossless mode are never changed.
/// <para>
/// The search first encodes at the start quality (<see cref="MaxQuality"/>, or the quality of the conversion). When that is
/// too large it checks <see cref="MinQuality"/> and then halves the interval between them, keeping the highest quality that
/// fits; it records every attempt, so it does not rely on the size falling monotonically with quality. With
/// <see cref="AllowDownscale"/> and nothing fitting at full size, the finished image is reduced in steps estimated from the
/// measured sizes (aspect ratio kept, never enlarged, never below <see cref="MinScalePercent"/>) and searched again. The
/// number of attempts is bounded by <see cref="MaxAttempts"/>; the same input and settings always give the same result.
/// </para>
/// </summary>
public sealed record ImageTargetSize
{
    /// <summary>Upper bound of encoding attempts of one image.</summary>
    public const int MaxAttempts = 30;
    /// <summary>Smallest accepted limit; smaller files cannot hold an image header.</summary>
    public const long MinimumBytes = 1000;

    /// <summary>Maximum size of the encoded file in bytes (1 kB = 1 000 B, 1 MB = 1 000 000 B in the user interface).</summary>
    public long MaxBytes { get; init; }
    /// <summary>Lowest quality the search may use, 1–100.</summary>
    public int MinQuality { get; init; } = 40;
    /// <summary>Start (highest) quality, 1–100; null uses the quality of the conversion.</summary>
    public int? MaxQuality { get; init; }
    /// <summary>Allows reducing the dimensions when no quality fits; off by default.</summary>
    public bool AllowDownscale { get; init; }
    /// <summary>Smallest scale of the fallback reduction in percent of the finished image, 1–100.</summary>
    public int MinScalePercent { get; init; } = 50;
    public TargetSizePolicy Policy { get; init; }

    /// <summary>True for formats whose encoder can trade quality for size.</summary>
    public static bool Supports(ImageConversionOptions options) => options.Format switch
    {
        ImageFileFormat.Jpeg or ImageFileFormat.Avif => true,
        ImageFileFormat.WebP => !options.WebPLossless,
        _ => false,
    };

    internal int StartQuality(ImageConversionOptions options) => MaxQuality ?? options.Quality;

    internal void Validate(ImageConversionOptions options, ImageProcessingLimits limits)
    {
        Validation.Require(Supports(options), ImageErrorCode.InvalidOptions,
            "Cílovou velikost lze nastavit jen pro JPEG, ztrátový WebP a AVIF; bezztrátové formáty se zmenšovat kvalitou nedají.");
        Validation.Require(MaxBytes >= MinimumBytes && MaxBytes <= limits.MaxOutputBytes, ImageErrorCode.InvalidOptions,
            $"Cílová velikost musí být {MinimumBytes} B až {limits.MaxOutputBytes} B.");
        Validation.Require(MinQuality is >= 1 and <= 100 && MaxQuality is null or (>= 1 and <= 100), ImageErrorCode.InvalidOptions,
            "Kvalita cílové komprese musí být 1–100.");
        Validation.Require(StartQuality(options) >= MinQuality, ImageErrorCode.InvalidOptions,
            "Minimální kvalita je vyšší než počáteční kvalita.");
        Validation.Require(MinScalePercent is >= 1 and <= 100, ImageErrorCode.InvalidOptions, "Minimální měřítko zmenšení musí být 1–100 %.");
        Validation.Require(Enum.IsDefined(Policy), ImageErrorCode.InvalidOptions, "Neznámé chování při nesplnění cílové velikosti.");
    }
}

/// <summary>Diagnostics of a compression to a target size, part of the converted image.</summary>
/// <param name="MaxBytes">The limit.</param>
/// <param name="Bytes">Size of the saved result.</param>
/// <param name="Quality">Quality of the saved result.</param>
/// <param name="Width">Width of the saved result.</param>
/// <param name="Height">Height of the saved result.</param>
/// <param name="Attempts">Encoding attempts made.</param>
/// <param name="Scale">Scale of the saved result relative to the finished image; 1 without reduction.</param>
/// <param name="Met">True when the saved result is within the limit.</param>
public sealed record ImageTargetSizeReport(long MaxBytes, long Bytes, int Quality, int Width, int Height, int Attempts, double Scale, bool Met)
{
    public bool Downscaled => Scale < 1;
}
