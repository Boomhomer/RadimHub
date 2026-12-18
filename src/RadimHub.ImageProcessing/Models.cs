using System.Collections.Immutable;

namespace RadimHub.ImageProcessing;

public enum ImageFileFormat { Jpeg, Png, WebP, Avif, Tiff, Bmp, Gif }
public enum TiffCompression { None, Lzw, Zip }
/// <summary>Resize modes. Cover, Stretch and AspectRatio (IC-C) exist only in editing pipeline steps; fixed options reject them.</summary>
public enum ImageResizeMode { None, Fit, Width, Height, Percentage, Pad, FillCrop, Cover, Stretch, AspectRatio }
/// <summary>Nine anchors of one model; values after BottomRight (IC-C) exist only in editing pipeline steps.</summary>
public enum CropAnchor { Center, TopLeft, BottomRight, Top, TopRight, Left, Right, BottomLeft, Bottom }
public enum ImageMetadataMode { Remove, Preserve }
public enum ImageErrorCode
{
    InvalidOptions, InvalidStream, InvalidImage, UnsupportedFormat, UnsupportedAnimation,
    UnsupportedBitDepth, UnsupportedColorSpace, UnsupportedFeature, ResourceLimit,
    MissingColorProfile, Io, Collision, SourceDestinationConflict, UnsupportedPlatform,
    PublicationUncertain,
    /// <summary>No encoding attempt reached the target size and the policy refuses saving a larger result (IC-D).</summary>
    TargetSizeNotMet,
}

public readonly record struct RgbaColor(byte R, byte G, byte B, byte A = 255)
{
    public static RgbaColor White => new(255, 255, 255);
    public static RgbaColor Transparent => new(0, 0, 0, 0);
}

public sealed record ImageResizeOptions
{
    public ImageResizeMode Mode { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public double? Percent { get; init; }
    public bool AllowUpscale { get; init; }
    public CropAnchor Anchor { get; init; }
    public RgbaColor PaddingColor { get; init; } = RgbaColor.White;
}

public sealed record WhiteBorderTrimOptions
{
    public bool Enabled { get; init; }
    public byte Threshold { get; init; } = 250;
    public int Padding { get; init; } = 2;
}

public sealed record ImageConversionOptions
{
    public ImageFileFormat Format { get; init; } = ImageFileFormat.Jpeg;
    public int Quality { get; init; } = 90;
    public TiffCompression TiffCompression { get; init; } = TiffCompression.Lzw;
    public int PngCompression { get; init; } = 6;
    public bool WebPLossless { get; init; }
    public bool JpegProgressive { get; init; }
    public int AvifSpeed { get; init; } = 8;
    public int GifColors { get; init; } = 256;
    public RgbaColor JpegBackground { get; init; } = RgbaColor.White;
    public ImageResizeOptions Resize { get; init; } = new();
    public WhiteBorderTrimOptions WhiteBorderTrim { get; init; } = new();
    public ImageMetadataMode Metadata { get; init; } = ImageMetadataMode.Remove;
    // GPS is removed even in Preserve mode unless explicitly opted in.
    public bool PreserveGps { get; init; }
}

/// <summary>Request limits may only tighten the process-wide native ceiling.
/// They do not reconfigure the native engine or other processors.</summary>
public sealed record ImageProcessingLimits
{
    public const long DefaultMaxInputBytes = 1L * 1024 * 1024 * 1024;
    public const long DefaultMaxOutputBytes = 2L * 1024 * 1024 * 1024;
    public const long DefaultMaxPixels = 250_000_000;
    public const int DefaultMaxDimension = 32_768;
    public const int DefaultMaxProfileBytes = 4 * 1024 * 1024;
    public const int DefaultMaxMetadataBytes = 8 * 1024 * 1024;
    public const int DefaultMaxContainerEntries = 4096;
    public const int DefaultMaxFrames = 32;
    /// <summary>Native VP8/VP8L 14-bit bitstream dimension ceiling of WebP.</summary>
    public const int WebPMaxDimension = 16_383;

    /// <summary>Separated preview limits: handles large photos (up to 100 Mpx / 512 MiB) while staying tighter than full conversion.</summary>
    public static ImageProcessingLimits PreviewDefault { get; } = new()
    {
        MaxInputBytes = 512L * 1024 * 1024,
        MaxOutputBytes = 256L * 1024 * 1024,
        MaxPixels = 100_000_000,
        MaxDimension = DefaultMaxDimension,
    };

    public long MaxInputBytes { get; init; } = DefaultMaxInputBytes;
    public long MaxOutputBytes { get; init; } = DefaultMaxOutputBytes;
    public long MaxPixels { get; init; } = DefaultMaxPixels;
    public int MaxDimension { get; init; } = DefaultMaxDimension;
    public int MaxProfileBytes { get; init; } = DefaultMaxProfileBytes;
    public int MaxMetadataBytes { get; init; } = DefaultMaxMetadataBytes;
    public int MaxContainerEntries { get; init; } = DefaultMaxContainerEntries;
}

public sealed record ImageProcessingError(ImageErrorCode Code, string Message, string? Detail = null);
public sealed record ImageInformation(ImageFileFormat Format, int Width, int Height, int BitDepth,
    bool HasAlpha, int Orientation, string ColorSpace, bool HasColorProfile)
{
    public int OrientedWidth => Orientation is >= 5 and <= 8 ? Height : Width;
    public int OrientedHeight => Orientation is >= 5 and <= 8 ? Width : Height;
    public int FrameCount { get; init; } = 1;
}
public sealed record ConvertedImage(ImageFileFormat Format, int Width, int Height, long BytesWritten,
    TimeSpan Elapsed, ImmutableArray<string> Warnings, string? OutputPath = null)
{
    /// <summary>Diagnostics of the compression to a target size, or null when none was requested (IC-D).</summary>
    public ImageTargetSizeReport? TargetSize { get; init; }
}
public sealed record ImageInspectionResult(ImageInformation? Image, ImageProcessingError? Error)
{
    public bool Succeeded => Image is not null && Error is null;
}
public sealed record ImageConversionResult(ConvertedImage? Image, ImageProcessingError? Error)
{
    public bool Succeeded => Image is not null && Error is null;
}

/// <summary>Configurations shared by a converter or a future downloader. No downloading/rendering occurs here.</summary>
public static class ImageConversionPresets
{
    public static ImageConversionOptions ProductPhoto => new()
    {
        Format = ImageFileFormat.Jpeg, Quality = 90,
        WhiteBorderTrim = new() { Enabled = true, Threshold = 250, Padding = 2 },
        Resize = new() { Mode = ImageResizeMode.Fit, Width = 1000, Height = 1000 },
    };
    public static ImageConversionOptions EnergyLabel => new() { Format = ImageFileFormat.Jpeg, Quality = 80 };
}
