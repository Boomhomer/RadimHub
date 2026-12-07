using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using RadimHub.ImageProcessing;
using RadimHub.Profiles;

namespace RadimHub.Modules.ImageConverter;

// Payload version 2 of the Image Converter profile family and of the workspace draft (IC-B B3): the fixed conversion
// settings, the ordered editing operations and the output. Version 1 kept one trim and one resize inside the conversion;
// it is read through ConverterRules.UpgradeProfile. The fields are an explicit allowlist: engine records can grow without
// silently changing stored profiles (see ConverterRules.Classified).

internal sealed record ConverterColor(byte R, byte G, byte B, byte A)
{
    internal static ConverterColor Of(RgbaColor color) => new(color.R, color.G, color.B, color.A);
    internal RgbaColor ToColor() => new(R, G, B, A);
}

internal sealed record ConverterResize(
    [property: JsonConverter(typeof(JsonStringEnumConverter<ImageResizeMode>))] ImageResizeMode Mode,
    int? Width, int? Height, double? Percent, bool AllowUpscale,
    [property: JsonConverter(typeof(JsonStringEnumConverter<CropAnchor>))] CropAnchor Anchor,
    ConverterColor PaddingColor)
{
    internal static ConverterResize Of(ImageResizeOptions r) =>
        new(r.Mode, r.Width, r.Height, r.Percent, r.AllowUpscale, r.Anchor, ConverterColor.Of(r.PaddingColor));
    internal ImageResizeOptions ToOptions() => new()
    {
        Mode = Mode, Width = Width, Height = Height, Percent = Percent, AllowUpscale = AllowUpscale, Anchor = Anchor,
        PaddingColor = PaddingColor.ToColor()
    };
}

internal sealed record ConverterTrim(byte Threshold, int Padding);

/// <summary>
/// One step of the orderable editing part. <see cref="Type"/> is stored as text; an unknown type is refused, never guessed.
/// Exactly the parameters of the type are present.
/// </summary>
internal sealed record ConverterOperation(Guid Id, string Type, bool Enabled, ConverterResize? Resize, ConverterTrim? Trim)
{
    internal const string TrimType = "whiteBorderTrim";
    internal const string ResizeType = "resize";

    internal static ConverterOperation Of(ImageEditOperation operation) => operation switch
    {
        WhiteBorderTrimOperation trim => new(trim.Id, TrimType, trim.Enabled, null, new(trim.Threshold, trim.Padding)),
        ResizeOperation resize => new(resize.Id, ResizeType, resize.Enabled, ConverterResize.Of(resize.Resize), null),
        _ => throw new InvalidDataException("Nastavení Prismu: neznámá operace.")
    };

    internal ImageEditOperation ToOperation() => Type switch
    {
        TrimType when Trim is not null && Resize is null => new WhiteBorderTrimOperation(Id, Enabled, Trim.Threshold, Trim.Padding),
        ResizeType when Resize is not null && Trim is null => new ResizeOperation(Id, Resize.ToOptions(), Enabled),
        _ => throw new InvalidDataException("Nastavení Prismu: neznámý typ operace nebo neúplné parametry kroku.")
    };
}

internal sealed record ConverterConversion(
    [property: JsonConverter(typeof(JsonStringEnumConverter<ImageFileFormat>))] ImageFileFormat Format,
    int Quality,
    [property: JsonConverter(typeof(JsonStringEnumConverter<TiffCompression>))] TiffCompression TiffCompression,
    int PngCompression, bool WebPLossless, bool JpegProgressive, int AvifSpeed, int GifColors,
    ConverterColor JpegBackground,
    [property: JsonConverter(typeof(JsonStringEnumConverter<ImageMetadataMode>))] ImageMetadataMode Metadata,
    bool PreserveGps);

internal sealed record ConverterOutput(
    [property: JsonConverter(typeof(JsonStringEnumConverter<BatchOutputMode>))] BatchOutputMode Mode,
    string? Directory, string Subfolder, bool RememberTree,
    [property: JsonConverter(typeof(JsonStringEnumConverter<BatchCollisionPolicy>))] BatchCollisionPolicy Collision);

/// <summary>
/// A conversion and output setup: the content of a saved profile and of the working draft. Value equality compares the
/// operations in order.
/// </summary>
internal sealed record ConverterProfile(ConverterConversion Conversion, ImmutableArray<ConverterOperation> Operations, ConverterOutput Output)
{
    /// <summary>
    /// Settings of the engine. The default sequence (the trim and resize of Prism before IC-B, in that order, with the
    /// default step IDs) is passed as the fixed options exactly as before; any other sequence as an editing pipeline.
    /// Both give the same pixels for the default sequence (tested bit for bit).
    /// </summary>
    internal static ConverterProfile From(ImageBatchSettings settings)
    {
        var c = settings.Conversion;
        var operations = settings.Pipeline is { } pipeline
            ? pipeline.Operations.Select(ConverterOperation.Of).ToImmutableArray()
            : ConverterRules.DefaultSequence(c.WhiteBorderTrim, c.Resize).Operations.Select(ConverterOperation.Of).ToImmutableArray();
        return new(
            new(c.Format, c.Quality, c.TiffCompression, c.PngCompression, c.WebPLossless, c.JpegProgressive, c.AvifSpeed,
                c.GifColors, ConverterColor.Of(c.JpegBackground), c.Metadata, c.PreserveGps),
            operations,
            new(settings.OutputMode, settings.OutputDirectory, settings.SubfolderName, settings.RememberTree, settings.CollisionPolicy));
    }

    internal ImageEditPipeline Pipeline() => new(Operations.Select(operation => operation.ToOperation()));

    internal ImageBatchSettings ToSettings(ConverterBatch batch)
    {
        var c = Conversion;
        var pipeline = Pipeline();
        bool fixedOrder = ConverterRules.IsDefaultOrder(pipeline);
        var trim = fixedOrder ? (WhiteBorderTrimOperation)pipeline.Operations[0] : null;
        return new()
        {
            Conversion = new()
            {
                Format = c.Format, Quality = c.Quality, TiffCompression = c.TiffCompression, PngCompression = c.PngCompression,
                WebPLossless = c.WebPLossless, JpegProgressive = c.JpegProgressive, AvifSpeed = c.AvifSpeed, GifColors = c.GifColors,
                JpegBackground = c.JpegBackground.ToColor(),
                Resize = fixedOrder ? ((ResizeOperation)pipeline.Operations[1]).Resize : new(),
                WhiteBorderTrim = trim is null ? new() : new() { Enabled = trim.Enabled, Threshold = trim.Threshold, Padding = trim.Padding },
                Metadata = c.Metadata, PreserveGps = c.PreserveGps
            },
            Pipeline = fixedOrder ? null : pipeline,
            OutputMode = Output.Mode, OutputDirectory = Output.Directory, SubfolderName = Output.Subfolder,
            RememberTree = Output.RememberTree, CollisionPolicy = Output.Collision,
            Workers = batch.Workers, QueueCapacity = batch.QueueCapacity, MaxSources = batch.MaxSources,
            ValidateBeforeProcessing = batch.ValidateBeforeProcessing
        };
    }

    public bool Equals(ConverterProfile? other) => other is not null && Conversion == other.Conversion && Output == other.Output &&
        Operations.IsDefault == other.Operations.IsDefault && (Operations.IsDefault || Operations.SequenceEqual(other.Operations));

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Conversion); hash.Add(Output);
        if (!Operations.IsDefault) foreach (var operation in Operations) hash.Add(operation);
        return hash.ToHashCode();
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
    /// <summary>2 since IC-B B3 (orderable operations); 1 is still read and upgraded.</summary>
    internal const int PayloadVersion = 2;
    internal const int MinimumPayloadVersion = 1;
    internal const string InitialProfileName = "Výchozí";

    /// <summary>Stable IDs of the two steps of the default sequence, so that it round-trips through the fixed options.</summary>
    internal static readonly Guid DefaultTrimId = new("3d6c9e10-4b2f-4a8e-8f31-6a0d2c7b5e01");
    internal static readonly Guid DefaultResizeId = new("3d6c9e10-4b2f-4a8e-8f31-6a0d2c7b5e02");

    internal static ProfileFamily<ConverterProfile> Family { get; } =
        new(ComponentId, ProfileKind, PayloadVersion, ValidateProfile, MinimumPayloadVersion, UpgradeProfile);

    /// <summary>The order of Prism before IC-B: white border trim, then resize, with the default step IDs.</summary>
    internal static ImageEditPipeline DefaultSequence(WhiteBorderTrimOptions trim, ImageResizeOptions resize) => new([
        new WhiteBorderTrimOperation(DefaultTrimId, trim.Enabled, trim.Threshold, trim.Padding),
        new ResizeOperation(DefaultResizeId, resize)]);

    /// <summary>True for the default sequence: it is passed to the engine as fixed options, exactly as before IC-B.</summary>
    internal static bool IsDefaultOrder(ImageEditPipeline pipeline) => pipeline.Operations is
        [WhiteBorderTrimOperation { Id: var trim }, ResizeOperation { Id: var resize, Enabled: true }] &&
        trim == DefaultTrimId && resize == DefaultResizeId;

    /// <summary>
    /// Payload version 1 → 2: the trim and resize of the conversion become the default sequence. Strict: a version 1
    /// payload with missing or unknown parts of these settings is refused, as version 1 itself refused it.
    /// </summary>
    internal static JsonElement UpgradeProfile(int version, JsonElement payload)
    {
        if (version != 1) throw new InvalidDataException("Nepodporovaná verze nastavení Prismu.");
        if (JsonNode.Parse(payload.GetRawText()) is not JsonObject profile || profile["conversion"] is not JsonObject conversion ||
            profile.ContainsKey("operations") || conversion["resize"] is not JsonObject resize || conversion["trim"] is not JsonObject trim ||
            trim.Count != 3 || !trim.ContainsKey("enabled") || !trim.ContainsKey("threshold") || !trim.ContainsKey("padding"))
            throw new InvalidDataException("Nastavení Prismu verze 1 nemá úplné rozměry a ořez.");
        conversion.Remove("resize");
        conversion.Remove("trim");
        profile["operations"] = new JsonArray(
            new JsonObject
            {
                ["id"] = DefaultTrimId.ToString(), ["type"] = ConverterOperation.TrimType, ["enabled"] = trim["enabled"]!.DeepClone(),
                ["resize"] = null, ["trim"] = new JsonObject { ["threshold"] = trim["threshold"]!.DeepClone(), ["padding"] = trim["padding"]!.DeepClone() }
            },
            new JsonObject
            {
                ["id"] = DefaultResizeId.ToString(), ["type"] = ConverterOperation.ResizeType, ["enabled"] = true,
                ["resize"] = resize.DeepClone(), ["trim"] = null
            });
        return JsonSerializer.SerializeToElement(profile);
    }

    /// <summary>Values of a module that has never been saved: the settings panel defaults.</summary>
    internal static ConverterProfile Factory { get; } = Effective(new ImageBatchSettings
    {
        OutputMode = BatchOutputMode.ConvertedBesideSource, CollisionPolicy = BatchCollisionPolicy.Overwrite
    });

    // Every engine setting is either stored in a profile, kept as a batch parameter, or derived.
    internal static readonly IReadOnlyDictionary<Type, string[]> Classified = new Dictionary<Type, string[]>
    {
        [typeof(ImageBatchSettings)] = ["Conversion", "Pipeline", "OutputMode", "OutputDirectory", "SubfolderName", "RememberTree",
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
            throw new InvalidDataException("Profil Prismu má neplatný název podsložky.");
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
        Require(profile is { Conversion.JpegBackground: not null, Output: not null, Operations.IsDefault: false } &&
            profile.Operations.All(operation => operation is not null), "chybí část nastavení.");
        var c = profile!.Conversion;
        var o = profile.Output;
        Require(Enum.IsDefined(c.Format) && Enum.IsDefined(c.TiffCompression) && Enum.IsDefined(c.Metadata) &&
            Enum.IsDefined(o.Mode) && Enum.IsDefined(o.Collision), "neznámá volba.");
        // Ranges of the editing controls: values outside them cannot be shown or edited.
        Require(c.Quality is >= 1 and <= 100 && c.PngCompression is >= 0 and <= 9, "kvalita nebo komprese mimo rozsah.");
        Require(profile.Operations.Length <= ImageEditPipeline.MaxOperations, $"úprav může být nejvýše {ImageEditPipeline.MaxOperations}.");
        Require(profile.Operations.Select(operation => operation.Id).Distinct().Count() == profile.Operations.Length &&
            profile.Operations.All(operation => operation.Id != Guid.Empty), "kroky úprav nemají jedinečná ID.");
        foreach (var operation in profile.Operations)
        {
            switch (operation)
            {
                case { Type: ConverterOperation.ResizeType, Resize: { PaddingColor: not null } r, Trim: null }:
                    Require(Enum.IsDefined(r.Mode) && Enum.IsDefined(r.Anchor), "neznámá volba.");
                    Require(r.Width is null or (>= 1 and <= 16384) && r.Height is null or (>= 1 and <= 16384) &&
                        r.Percent is null or (>= 1 and <= 10000), "rozměry mimo rozsah.");
                    break;
                case { Type: ConverterOperation.TrimType, Trim: { } t, Resize: null }:
                    Require(t.Threshold >= 1 && t.Padding is >= 0 and <= 16384, "ořez mimo rozsah.");
                    break;
                default:
                    Require(false, "neznámý typ úpravy nebo neúplné parametry kroku.");
                    break;
            }
        }
        var settings = profile.ToSettings(ConverterBatch.Default);
        Require((settings.Pipeline is null ? Processor.ValidateOptions(settings.Conversion)
            : Processor.ValidateOptions(settings.Conversion, settings.Pipeline)) is null, "parametry konverze nejsou platné.");
    }

    /// <summary>A resize as the settings panel keeps it: only the fields of its mode, a supported padding color.</summary>
    internal static ImageResizeOptions NormalizeResize(ImageResizeOptions resize)
    {
        var mode = resize.Mode;
        bool width = mode is ImageResizeMode.Fit or ImageResizeMode.Pad or ImageResizeMode.FillCrop or ImageResizeMode.Width;
        bool height = mode is ImageResizeMode.Fit or ImageResizeMode.Pad or ImageResizeMode.FillCrop or ImageResizeMode.Height;
        var padding = resize.PaddingColor == RgbaColor.Transparent ? RgbaColor.Transparent
            : resize.PaddingColor == RgbaColor.White ? RgbaColor.White : new RgbaColor(0, 0, 0);
        return resize with
        {
            PaddingColor = padding,
            Width = width ? resize.Width ?? 1000 : null,
            Height = height ? resize.Height ?? 1000 : null,
            Percent = mode == ImageResizeMode.Percentage ? (double)(decimal)(resize.Percent ?? 100) : null,
            AllowUpscale = mode != ImageResizeMode.None && resize.AllowUpscale
        };
    }

    private static void Require([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition) throw new InvalidDataException("Nastavení Prismu: " + message);
    }

    internal static void ValidateBatch(ConverterBatch? batch)
    {
        if (batch is not { Workers: > 0 and <= 1024, QueueCapacity: > 0 and <= 1_000_000, MaxSources: > 0 and <= 10_000_000 })
            throw new InvalidDataException("Nastavení Prismu: neplatné parametry dávky.");
    }

    internal static void ValidateLayout(PreviewLayout? layout)
    {
        static bool Size(double? value) => value is null || (double.IsFinite(value.Value) && value > 0 && value <= 1_000_000);
        if (layout is null || !Size(layout.Width) || !Size(layout.Height))
            throw new InvalidDataException("Nastavení Prismu: neplatné rozložení náhledu.");
    }

    /// <summary>
    /// The values the settings panel keeps after restoring <paramref name="saved"/>, as stored by the workspace.
    /// Mirrors ConverterSettingsPanel.Restore and UpdateSettings; a test keeps both in step.
    /// </summary>
    internal static ConverterProfile Effective(ImageBatchSettings saved)
    {
        var conversion = saved.Conversion;
        bool tree = saved.OutputMode == BatchOutputMode.PreserveDirectoryTree || saved.RememberTree;
        var location = saved.OutputMode switch
        {
            BatchOutputMode.ConvertedBesideSource or BatchOutputMode.BesideSource => saved.OutputMode,
            _ => tree ? BatchOutputMode.PreserveDirectoryTree : BatchOutputMode.CommonDirectory
        };
        return From(new ImageBatchSettings
        {
            Conversion = conversion with
            {
                TiffCompression = conversion.Format == ImageFileFormat.Tiff ? conversion.TiffCompression : TiffCompression.Lzw,
                WebPLossless = conversion.Format == ImageFileFormat.WebP && conversion.WebPLossless,
                JpegProgressive = conversion.Format == ImageFileFormat.Jpeg && conversion.JpegProgressive,
                Resize = NormalizeResize(conversion.Resize),
                WhiteBorderTrim = conversion.WhiteBorderTrim with { },
                PreserveGps = conversion.Metadata == ImageMetadataMode.Preserve && conversion.PreserveGps
            },
            Pipeline = saved.Pipeline is null ? null : new(saved.Pipeline.Operations.Select(operation =>
                operation is ResizeOperation resize ? resize with { Resize = NormalizeResize(resize.Resize) } : operation)),
            OutputMode = location,
            OutputDirectory = string.IsNullOrWhiteSpace(saved.OutputDirectory) ? null : saved.OutputDirectory,
            SubfolderName = ImageBatchSettings.ValidSubfolder(saved.SubfolderName) ? saved.SubfolderName : "Converted",
            RememberTree = tree,
            CollisionPolicy = saved.CollisionPolicy
        });
    }

    private static ConverterProfile From(ImageBatchSettings settings) => ConverterProfile.From(settings);
}
