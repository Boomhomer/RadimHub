using System.Security.Cryptography;
using ImageMagick;

namespace RadimHub.ImageProcessing;

/// <summary>
/// Limits of a graphic asset (IC-D, RH-026). Assets are logos and labels, so they are far smaller than the process
/// maxima; a caller may only tighten these defaults.
/// </summary>
public sealed record ImageAssetLimits
{
    public const long DefaultMaxEncodedBytes = 4L * 1024 * 1024;
    public const int DefaultMaxDimension = 4096;
    public const long DefaultMaxPixels = 4096L * 4096;

    public long MaxEncodedBytes { get; init; } = DefaultMaxEncodedBytes;
    public int MaxDimension { get; init; } = DefaultMaxDimension;
    public long MaxPixels { get; init; } = DefaultMaxPixels;

    internal void Validate()
    {
        if (MaxEncodedBytes is < 1 or > DefaultMaxEncodedBytes || MaxDimension is < 1 or > DefaultMaxDimension ||
            MaxPixels is < 1 or > DefaultMaxPixels)
            throw new ArgumentOutOfRangeException(nameof(ImageAssetLimits), "Limity podkladu mohou výchozí hodnoty pouze zpřísnit.");
    }
}

/// <summary>Result of loading a graphic asset; exactly one of the values is set.</summary>
public sealed record ImageAssetResult(ImageAsset? Asset, ImageProcessingError? Error)
{
    public bool Succeeded => Asset is not null && Error is null;
}

/// <summary>
/// A decoded graphic asset for the <see cref="OverlayOperation"/> (IC-D). It is created only by <see cref="LoadAsync"/>,
/// which uses the same preflight, decoders, warning checks, orientation and sRGB conversion as a conversion. The asset is
/// immutable and safe to share between threads: it keeps the decoded sRGB RGBA 8-bit pixels in a private array, and every
/// use creates its own native image from them, so no mutable native object is shared and the file is decoded only once.
/// </summary>
public sealed class ImageAsset
{
    private readonly byte[] _pixels;

    private ImageAsset(string sha256, ImageFileFormat format, int width, int height, bool hasTransparency, long encodedBytes, byte[] pixels)
    {
        Sha256 = sha256; Format = format; Width = width; Height = height; HasTransparency = hasTransparency;
        EncodedBytes = encodedBytes; _pixels = pixels;
    }

    /// <summary>SHA-256 of the encoded file content, lower-case hexadecimal; the content identity of the asset.</summary>
    public string Sha256 { get; }
    /// <summary>The real format detected from the content, never from a file name.</summary>
    public ImageFileFormat Format { get; }
    /// <summary>Oriented width in pixels.</summary>
    public int Width { get; }
    /// <summary>Oriented height in pixels.</summary>
    public int Height { get; }
    /// <summary>True when at least one pixel is not fully opaque.</summary>
    public bool HasTransparency { get; }
    /// <summary>Size of the encoded content in bytes.</summary>
    public long EncodedBytes { get; }
    /// <summary>Decoded pixels the asset keeps in memory (4 bytes each, sRGB RGBA 8-bit).</summary>
    public long DecodedPixels => (long)Width * Height;

    /// <summary>SHA-256 of content as lower-case hexadecimal, the same value as <see cref="Sha256"/> of its asset.</summary>
    public static string HashOf(ReadOnlySpan<byte> content) => Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>
    /// Validates and decodes an asset. Only single-frame raster images of the supported formats within the asset limits
    /// are accepted; animation, multiple pages, higher bit depth and unknown colour spaces are refused with an error.
    /// </summary>
    public static async Task<ImageAssetResult> LoadAsync(ReadOnlyMemory<byte> content, ImageAssetLimits? limits = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        limits ??= new();
        limits.Validate();
        bool admitted = false;
        try
        {
            Validation.Require(content.Length > 0, ImageErrorCode.InvalidImage, "Soubor podkladu je prázdný.");
            Validation.Require(content.Length <= limits.MaxEncodedBytes, ImageErrorCode.ResourceLimit,
                $"Soubor podkladu je větší než {limits.MaxEncodedBytes / 1024 / 1024} MiB.");
            // An own copy: the caller's buffer may change after the call returns or while the decoder runs.
            byte[] bytes = content.ToArray();
            EngineRuntime.EnsureInitialized();
            await EngineRuntime.Admission.WaitAsync(cancellationToken).ConfigureAwait(false); admitted = true;
            return new(await Task.Run(() => Decode(bytes, limits, cancellationToken), CancellationToken.None).ConfigureAwait(false), null);
        }
        catch (Exception exception) when (ImageProcessor.Handleable(exception))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new(null, ImageProcessor.Map(exception));
        }
        finally { if (admitted) EngineRuntime.Admission.Release(); }
    }

    private static ImageAsset Decode(byte[] bytes, ImageAssetLimits assetLimits, CancellationToken token)
    {
        var limits = new ImageProcessingLimits();
        using var input = new MemoryStream(bytes, writable: false);
        ContainerInfo header = Preflight.Inspect(input, limits, token);
        Validation.Require(header.Pages == 1, ImageErrorCode.UnsupportedFeature, "Vícestránkový soubor nelze použít jako grafický podklad.");
        Size(header.Width, header.Height, assetLimits);
        input.Position = 0;
        int nativeWarnings = 0;
        using var image = new MagickImage();
        image.Warning += (_, warning) => { if (NativeWarnings.Counts(warning)) Interlocked.Increment(ref nativeWarnings); };
        image.Progress += (_, progress) => progress.Cancel = token.IsCancellationRequested;
        var settings = new MagickReadSettings { Format = ImageProcessor.NativeFormat(header.Format) };
        settings.SetDefine(MagickFormat.Png, "preserve-iCCP", true);
        image.Read(input, settings);
        token.ThrowIfCancellationRequested();
        Validation.Require(nativeWarnings == 0, ImageErrorCode.InvalidImage, "Obrazová data podkladu byla načtena s upozorněním na chybu.");
        Validation.Require(image.Depth <= 8, ImageErrorCode.UnsupportedBitDepth, "Dekódovaná data podkladu mají vyšší bitovou hloubku.");
        image.AutoOrient(); image.ResetPage(); token.ThrowIfCancellationRequested();
        Size((int)image.Width, (int)image.Height, assetLimits);
        ImageTransforms.NormalizeColors(image, limits); token.ThrowIfCancellationRequested();
        Validation.Require(nativeWarnings == 0, ImageErrorCode.InvalidImage, "Převod podkladu do sRGB skončil s upozorněním na chybu.");
        if (!image.HasAlpha) image.Alpha(AlphaAction.Opaque);
        byte[] pixels;
        using (var access = image.GetPixelsUnsafe()) pixels = access.ToByteArray(PixelMapping.RGBA)!;
        int width = (int)image.Width, height = (int)image.Height;
        Validation.Require(pixels.Length == (long)width * height * 4, ImageErrorCode.InvalidImage, "Pixely podkladu nelze převést do RGBA.");
        bool transparent = false;
        for (int i = 3; i < pixels.Length; i += 4) if (pixels[i] != byte.MaxValue) { transparent = true; break; }
        return new(HashOf(bytes), header.Format, width, height, transparent, bytes.LongLength, pixels);
    }

    private static void Size(long width, long height, ImageAssetLimits limits)
    {
        Validation.Require(width > 0 && height > 0, ImageErrorCode.InvalidImage, "Podklad nemá platné rozměry.");
        Validation.Require(width <= limits.MaxDimension && height <= limits.MaxDimension && width * height <= limits.MaxPixels,
            ImageErrorCode.ResourceLimit, $"Podklad {width} × {height} px překračuje limit {limits.MaxDimension} px na stranu nebo {limits.MaxPixels / 1_000_000} Mpx.");
    }

    /// <summary>A new native sRGB image with alpha owned by the caller; the shared pixels are only read.</summary>
    internal MagickImage CreateImage()
    {
        var image = new MagickImage();
        try
        {
            image.ReadPixels(_pixels, new PixelReadSettings((uint)Width, (uint)Height, StorageType.Char, PixelMapping.RGBA));
            image.ColorSpace = ColorSpace.sRGB;
            image.ResetPage();
            return image;
        }
        catch { image.Dispose(); throw; }
    }
}
