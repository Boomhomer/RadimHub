using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using RadimHub.ImageProcessing;
using RadimHub.Profiles;

namespace RadimHub.Modules.ImageConverter;

// Payload version 1 of the Image Converter profile family and of the workspace draft. The fields are an explicit
// allowlist: engine records can grow without silently changing stored profiles (see ConverterRules.Classified).

internal sealed record ConverterColor(byte R, byte G, byte B, byte A)
{
    internal static ConverterColor Of(RgbaColor color) => new(color.R, color.G, color.B, color.A);
    internal RgbaColor ToColor() => new(R, G, B, A);
}

internal sealed record ConverterResize(
    [property: JsonConverter(typeof(JsonStringEnumConverter<ImageResizeMode>))] ImageResizeMode Mode,
    int? Width, int? Height, double? Percent, bool AllowUpscale,
    [property: JsonConverter(typeof(JsonStringEnumConverter<CropAnchor>))] CropAnchor Anchor,
    ConverterColor PaddingColor);

internal sealed record ConverterTrim(bool Enabled, byte Threshold, int Padding);

internal sealed record ConverterConversion(
    [property: JsonConverter(typeof(JsonStringEnumConverter<ImageFileFormat>))] ImageFileFormat Format,
    int Quality,
    [property: JsonConverter(typeof(JsonStringEnumConverter<TiffCompression>))] TiffCompression TiffCompression,
    int PngCompression, bool WebPLossless, bool JpegProgressive, int AvifSpeed, int GifColors,
    ConverterColor JpegBackground, ConverterResize Resize, ConverterTrim Trim,
    [property: JsonConverter(typeof(JsonStringEnumConverter<ImageMetadataMode>))] ImageMetadataMode Metadata,
    bool PreserveGps);

internal sealed record ConverterOutput(
    [property: JsonConverter(typeof(JsonStringEnumConverter<BatchOutputMode>))] BatchOutputMode Mode,
    string? Directory, string Subfolder, bool RememberTree,
    [property: JsonConverter(typeof(JsonStringEnumConverter<BatchCollisionPolicy>))] BatchCollisionPolicy Collision);

/// <summary>A conversion and output setup: the content of a saved profile and of the working draft.</summary>
internal sealed record ConverterProfile(ConverterConversion Conversion, ConverterOutput Output)
{
    internal static ConverterProfile From(ImageBatchSettings settings)
    {
        var c = settings.Conversion;
        return new(
            new(c.Format, c.Quality, c.TiffCompression, c.PngCompression, c.WebPLossless, c.JpegProgressive, c.AvifSpeed,
                c.GifColors, ConverterColor.Of(c.JpegBackground),
                new(c.Resize.Mode, c.Resize.Width, c.Resize.Height, c.Resize.Percent, c.Resize.AllowUpscale, c.Resize.Anchor,
                    ConverterColor.Of(c.Resize.PaddingColor)),
                new(c.WhiteBorderTrim.Enabled, c.WhiteBorderTrim.Threshold, c.WhiteBorderTrim.Padding),
                c.Metadata, c.PreserveGps),
            new(settings.OutputMode, settings.OutputDirectory, settings.SubfolderName, settings.RememberTree, settings.CollisionPolicy));
    }

    internal ImageBatchSettings ToSettings(ConverterBatch batch)
    {
        var c = Conversion;
        return new()
        {
            Conversion = new()
            {
                Format = c.Format, Quality = c.Quality, TiffCompression = c.TiffCompression, PngCompression = c.PngCompression,
                WebPLossless = c.WebPLossless, JpegProgressive = c.JpegProgressive, AvifSpeed = c.AvifSpeed, GifColors = c.GifColors,
                JpegBackground = c.JpegBackground.ToColor(),
                Resize = new()
                {
                    Mode = c.Resize.Mode, Width = c.Resize.Width, Height = c.Resize.Height, Percent = c.Resize.Percent,
                    AllowUpscale = c.Resize.AllowUpscale, Anchor = c.Resize.Anchor, PaddingColor = c.Resize.PaddingColor.ToColor()
                },
                WhiteBorderTrim = new() { Enabled = c.Trim.Enabled, Threshold = c.Trim.Threshold, Padding = c.Trim.Padding },
                Metadata = c.Metadata, PreserveGps = c.PreserveGps
            },
            OutputMode = Output.Mode, OutputDirectory = Output.Directory, SubfolderName = Output.Subfolder,
            RememberTree = Output.RememberTree, CollisionPolicy = Output.Collision,
            Workers = batch.Workers, QueueCapacity = batch.QueueCapacity, MaxSources = batch.MaxSources,
            ValidateBeforeProcessing = batch.ValidateBeforeProcessing
        };
    }
}

/// <summary>Engine batch parameters. Kept unchanged in the workspace; not part of a profile.</summary>
internal sealed record ConverterBatch(int Workers, int QueueCapacity, int MaxSources, bool ValidateBeforeProcessing)
{
    internal static ConverterBatch Default { get; } = Of(new ImageBatchSettings());
    internal static ConverterBatch Of(ImageBatchSettings settings) =>
        new(settings.Workers, settings.QueueCapacity, settings.MaxSources, settings.ValidateBeforeProcessing);
}

/// <summary>Preview visibility and preferred sizes in logical pixels.</summary>
internal sealed record PreviewLayout(bool Visible = true, double? Width = null, double? Height = null);

/// <summary>Shared validation and normalization for loading, profiles and restore.</summary>
internal static class ConverterRules
{
    internal const string ComponentId = "ImageConverter";
    internal const string ProfileKind = "conversion";
    internal const int PayloadVersion = 1;
    internal const string InitialProfileName = "Výchozí";

    internal static ProfileFamily<ConverterProfile> Family { get; } =
        new(ComponentId, ProfileKind, PayloadVersion, ValidateProfile);

    /// <summary>Values of a module that has never been saved: the settings panel defaults.</summary>
    internal static ConverterProfile Factory { get; } = Effective(new ImageBatchSettings
    {
        OutputMode = BatchOutputMode.ConvertedBesideSource, CollisionPolicy = BatchCollisionPolicy.Overwrite
    });

    // Every engine setting is either stored in a profile, kept as a batch parameter, or derived.
    internal static readonly IReadOnlyDictionary<Type, string[]> Classified = new Dictionary<Type, string[]>
    {
        [typeof(ImageBatchSettings)] = ["Conversion", "OutputMode", "OutputDirectory", "SubfolderName", "RememberTree",
            "CollisionPolicy", "Workers", "QueueCapacity", "MaxSources", "ValidateBeforeProcessing", "UsesOutputDirectory"],
        [typeof(ImageConversionOptions)] = ["Format", "Quality", "TiffCompression", "PngCompression", "WebPLossless",
            "JpegProgressive", "AvifSpeed", "GifColors", "JpegBackground", "Resize", "WhiteBorderTrim", "Metadata", "PreserveGps"],
        [typeof(ImageResizeOptions)] = ["Mode", "Width", "Height", "Percent", "AllowUpscale", "Anchor", "PaddingColor"],
        [typeof(WhiteBorderTrimOptions)] = ["Enabled", "Threshold", "Padding"],
    };

    private static readonly ImageProcessor Processor = new();

    internal static void ValidateProfile(ConverterProfile profile)
    {
        ValidateDraft(profile);
        if (!ImageBatchSettings.ValidSubfolder(profile.Output.Subfolder))
            throw new InvalidDataException("Profil Image Converteru má neplatný název podsložky.");
    }

    /// <summary>A draft may hold a subfolder name the user is still typing; everything else must be usable.</summary>
    internal static void ValidateDraft(ConverterProfile? profile)
    {
        ValidateValues(profile);
        var o = profile!.Output;
        Require(o.Subfolder is { Length: <= 255 } && !o.Subfolder.Contains('\0'), "neplatný název podsložky.");
        Require(o.Directory is null || (o.Directory.Length <= 32767 && !string.IsNullOrWhiteSpace(o.Directory) &&
            !o.Directory.Contains('\0')), "neplatná výstupní složka.");
    }

    /// <summary>Choices, ranges of the editing controls and engine validation of the conversion; no path checks.</summary>
    internal static void ValidateValues(ConverterProfile? profile)
    {
        Require(profile is { Conversion: { JpegBackground: not null, Resize.PaddingColor: not null, Trim: not null }, Output: not null },
            "chybí část nastavení.");
        var c = profile!.Conversion;
        var o = profile.Output;
        Require(Enum.IsDefined(c.Format) && Enum.IsDefined(c.TiffCompression) && Enum.IsDefined(c.Resize.Mode) &&
            Enum.IsDefined(c.Resize.Anchor) && Enum.IsDefined(c.Metadata) && Enum.IsDefined(o.Mode) && Enum.IsDefined(o.Collision),
            "neznámá volba.");
        // Ranges of the editing controls: values outside them cannot be shown or edited.
        Require(c.Quality is >= 1 and <= 100 && c.PngCompression is >= 0 and <= 9, "kvalita nebo komprese mimo rozsah.");
        Require(c.Resize.Width is null or (>= 1 and <= 16384) && c.Resize.Height is null or (>= 1 and <= 16384) &&
            c.Resize.Percent is null or (>= 1 and <= 10000), "rozměry mimo rozsah.");
        Require(c.Trim.Threshold >= 1 && c.Trim.Padding is >= 0 and <= 16384, "ořez mimo rozsah.");
        Require(Processor.ValidateOptions(profile.ToSettings(ConverterBatch.Default).Conversion) is null,
            "parametry konverze nejsou platné.");
    }

    private static void Require([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition) throw new InvalidDataException("Nastavení Image Converteru: " + message);
    }

    internal static void ValidateBatch(ConverterBatch? batch)
    {
        if (batch is not { Workers: > 0 and <= 1024, QueueCapacity: > 0 and <= 1_000_000, MaxSources: > 0 and <= 10_000_000 })
            throw new InvalidDataException("Nastavení Image Converteru: neplatné parametry dávky.");
    }

    internal static void ValidateLayout(PreviewLayout? layout)
    {
        static bool Size(double? value) => value is null || (double.IsFinite(value.Value) && value > 0 && value <= 1_000_000);
        if (layout is null || !Size(layout.Width) || !Size(layout.Height))
            throw new InvalidDataException("Nastavení Image Converteru: neplatné rozložení náhledu.");
    }

    /// <summary>
    /// The values the settings panel keeps after restoring <paramref name="saved"/>, as stored by the workspace.
    /// Mirrors ConverterSettingsPanel.Restore and UpdateSettings; a test keeps both in step.
    /// </summary>
    internal static ConverterProfile Effective(ImageBatchSettings saved)
    {
        var conversion = saved.Conversion;
        var resize = conversion.Resize;
        var mode = resize.Mode;
        bool width = mode is ImageResizeMode.Fit or ImageResizeMode.Pad or ImageResizeMode.FillCrop or ImageResizeMode.Width;
        bool height = mode is ImageResizeMode.Fit or ImageResizeMode.Pad or ImageResizeMode.FillCrop or ImageResizeMode.Height;
        bool tree = saved.OutputMode == BatchOutputMode.PreserveDirectoryTree || saved.RememberTree;
        var location = saved.OutputMode switch
        {
            BatchOutputMode.ConvertedBesideSource or BatchOutputMode.BesideSource => saved.OutputMode,
            _ => tree ? BatchOutputMode.PreserveDirectoryTree : BatchOutputMode.CommonDirectory
        };
        var padding = resize.PaddingColor == RgbaColor.Transparent ? RgbaColor.Transparent
            : resize.PaddingColor == RgbaColor.White ? RgbaColor.White : new RgbaColor(0, 0, 0);
        return From(new ImageBatchSettings
        {
            Conversion = conversion with
            {
                TiffCompression = conversion.Format == ImageFileFormat.Tiff ? conversion.TiffCompression : TiffCompression.Lzw,
                WebPLossless = conversion.Format == ImageFileFormat.WebP && conversion.WebPLossless,
                JpegProgressive = conversion.Format == ImageFileFormat.Jpeg && conversion.JpegProgressive,
                Resize = resize with
                {
                    PaddingColor = padding,
                    Width = width ? resize.Width ?? 1000 : null,
                    Height = height ? resize.Height ?? 1000 : null,
                    Percent = mode == ImageResizeMode.Percentage ? (double)(decimal)(resize.Percent ?? 100) : null,
                    AllowUpscale = mode != ImageResizeMode.None && resize.AllowUpscale
                },
                WhiteBorderTrim = conversion.WhiteBorderTrim with { },
                PreserveGps = conversion.Metadata == ImageMetadataMode.Preserve && conversion.PreserveGps
            },
            OutputMode = location,
            OutputDirectory = string.IsNullOrWhiteSpace(saved.OutputDirectory) ? null : saved.OutputDirectory,
            SubfolderName = ImageBatchSettings.ValidSubfolder(saved.SubfolderName) ? saved.SubfolderName : "Converted",
            RememberTree = tree,
            CollisionPolicy = saved.CollisionPolicy
        });
    }

    private static ConverterProfile From(ImageBatchSettings settings) => ConverterProfile.From(settings);
}
