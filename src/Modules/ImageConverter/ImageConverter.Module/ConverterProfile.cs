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

/// <summary>
/// A resize step. The fields after <see cref="PaddingColor"/> came with IC-C; they are written only for a non-default value,
/// so a profile without IC-C features stays byte for byte as before, and an older build refuses one that uses them
/// (unknown member) instead of ignoring them. <see cref="Anchor"/> of a Pad step never had an effect and keeps its stored
/// value; the placement of Pad is <see cref="PadAnchor"/> (absent = centre, F-10).
/// </summary>
internal sealed record ConverterResize(
    [property: JsonConverter(typeof(JsonStringEnumConverter<ImageResizeMode>))] ImageResizeMode Mode,
    int? Width, int? Height, double? Percent, bool AllowUpscale,
    [property: JsonConverter(typeof(JsonStringEnumConverter<CropAnchor>))] CropAnchor Anchor,
    ConverterColor PaddingColor,
    [property: JsonConverter(typeof(JsonStringEnumConverter<ResampleFilter>)), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ResampleFilter? Filter = null,
    [property: JsonConverter(typeof(JsonStringEnumConverter<CropAnchor>)), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    CropAnchor? PadAnchor = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ConverterRatio? Ratio = null,
    [property: JsonConverter(typeof(JsonStringEnumConverter<AspectFit>)), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    AspectFit? Fit = null)
{
    internal static ConverterResize Of(ResizeOperation step)
    {
        var r = step.Resize;
        return new(r.Mode, r.Width, r.Height, r.Percent, r.AllowUpscale, r.Anchor, ConverterColor.Of(r.PaddingColor),
            step.Filter == ResampleFilter.Lanczos ? null : step.Filter,
            step.PadAnchor == CropAnchor.Center ? null : step.PadAnchor,
            step.Ratio is { } ratio ? new(ratio.Width, ratio.Height) : null,
            step.Fit == AspectFit.Crop ? null : step.Fit);
    }

    internal ResizeOperation ToOperation(Guid id, bool enabled) => new(id, new()
    {
        Mode = Mode, Width = Width, Height = Height, Percent = Percent, AllowUpscale = AllowUpscale, Anchor = Anchor,
        PaddingColor = PaddingColor.ToColor()
    }, enabled)
    {
        Filter = Filter ?? ResampleFilter.Lanczos,
        PadAnchor = PadAnchor ?? CropAnchor.Center,
        Ratio = Ratio is null ? null : new AspectRatio(Ratio.Width, Ratio.Height),
        Fit = Fit ?? AspectFit.Crop
    };

    /// <summary>Values that only IC-C understands; such a field must not sit in a step that cannot use it.</summary>
    internal bool Consistent => (PadAnchor is null || Mode == ImageResizeMode.Pad && PadAnchor != CropAnchor.Center) &&
        Filter != ResampleFilter.Lanczos && Fit != AspectFit.Crop && (Ratio is null) == (Mode != ImageResizeMode.AspectRatio) &&
        (Fit is null || Mode == ImageResizeMode.AspectRatio);
}

internal sealed record ConverterRatio(double Width, double Height);

internal sealed record ConverterTrim(byte Threshold, int Padding);

internal sealed record ConverterEdges(double Left, double Top, double Right, double Bottom)
{
    internal static ConverterEdges Of(ImageEdges e) => new(e.Left, e.Top, e.Right, e.Bottom);
    internal ImageEdges ToEdges() => new(Left, Top, Right, Bottom);
}

/// <summary>Parameters of a manual crop (IC-C). Only the values of its mode are non-zero (the engine checks it).</summary>
internal sealed record ConverterCrop(
    [property: JsonConverter(typeof(JsonStringEnumConverter<CropMode>))] CropMode Mode,
    [property: JsonConverter(typeof(JsonStringEnumConverter<GeometryUnit>))] GeometryUnit Unit,
    ConverterEdges Margins, double X, double Y, double Width, double Height, ConverterRatio? Ratio,
    [property: JsonConverter(typeof(JsonStringEnumConverter<CropAnchor>))] CropAnchor Anchor)
{
    internal static ConverterCrop Of(CropOperation c) => new(c.Mode, c.Unit, ConverterEdges.Of(c.Margins), c.X, c.Y, c.Width, c.Height,
        c.Ratio is { } r ? new(r.Width, r.Height) : null, c.Anchor);
    internal CropOperation ToOperation(Guid id, bool enabled) => new(id, enabled)
    {
        Mode = Mode, Unit = Unit, Margins = Margins.ToEdges(), X = X, Y = Y, Width = Width, Height = Height,
        Ratio = Ratio is null ? null : new AspectRatio(Ratio.Width, Ratio.Height), Anchor = Anchor
    };
}

/// <summary>Parameters of an automatic crop (IC-C).</summary>
internal sealed record ConverterAutoCrop(
    [property: JsonConverter(typeof(JsonStringEnumConverter<AutoCropMode>))] AutoCropMode Mode,
    ConverterColor Color, byte Tolerance, int Padding)
{
    internal static ConverterAutoCrop Of(AutoCropOperation a) => new(a.Mode, ConverterColor.Of(a.Color), a.Tolerance, a.Padding);
    internal AutoCropOperation ToOperation(Guid id, bool enabled) => new(id, enabled)
    { Mode = Mode, Color = Color.ToColor(), Tolerance = Tolerance, Padding = Padding };
}

/// <summary>Parameters of a canvas change (IC-C).</summary>
internal sealed record ConverterCanvas(
    [property: JsonConverter(typeof(JsonStringEnumConverter<CanvasMode>))] CanvasMode Mode,
    double Width, double Height, ConverterRatio? Ratio,
    [property: JsonConverter(typeof(JsonStringEnumConverter<CropAnchor>))] CropAnchor Anchor,
    ConverterColor Fill,
    [property: JsonConverter(typeof(JsonStringEnumConverter<CanvasShrink>))] CanvasShrink Shrink)
{
    internal static ConverterCanvas Of(CanvasOperation c) => new(c.Mode, c.Width, c.Height, c.Ratio is { } r ? new(r.Width, r.Height) : null,
        c.Anchor, ConverterColor.Of(c.Fill), c.Shrink);
    internal CanvasOperation ToOperation(Guid id, bool enabled) => new(id, enabled)
    {
        Mode = Mode, Width = Width, Height = Height, Ratio = Ratio is null ? null : new AspectRatio(Ratio.Width, Ratio.Height), Anchor = Anchor,
        Fill = Fill.ToColor(), Shrink = Shrink
    };
}

/// <summary>Parameters of a border (IC-C).</summary>
internal sealed record ConverterBorder(
    [property: JsonConverter(typeof(JsonStringEnumConverter<GeometryUnit>))] GeometryUnit Unit,
    ConverterEdges Edges, ConverterColor Fill)
{
    internal static ConverterBorder Of(BorderOperation b) => new(b.Unit, ConverterEdges.Of(b.Edges), ConverterColor.Of(b.Fill));
    internal BorderOperation ToOperation(Guid id, bool enabled) => new(id, enabled) { Unit = Unit, Edges = Edges.ToEdges(), Fill = Fill.ToColor() };
}

/// <summary>
/// Parameters of an inserted graphic (IC-D, RH-026). The asset is referenced only by its library ID, never by a path.
/// Every field is always written; the step type is new, so no older profile changes, and an older build refuses it.
/// </summary>
internal sealed record ConverterOverlay(
    Guid AssetId,
    [property: JsonConverter(typeof(JsonStringEnumConverter<OverlaySizeMode>))] OverlaySizeMode SizeMode,
    int? Width, int? Height, double Percent,
    [property: JsonConverter(typeof(JsonStringEnumConverter<OverlayReference>))] OverlayReference Reference,
    [property: JsonConverter(typeof(JsonStringEnumConverter<OverlayDimension>))] OverlayDimension Measured,
    [property: JsonConverter(typeof(JsonStringEnumConverter<CropAnchor>))] CropAnchor Anchor,
    [property: JsonConverter(typeof(JsonStringEnumConverter<GeometryUnit>))] GeometryUnit OffsetUnit,
    double OffsetX, double OffsetY,
    [property: JsonConverter(typeof(JsonStringEnumConverter<OverlayOffsetReference>))] OverlayOffsetReference OffsetReference,
    int Opacity,
    [property: JsonConverter(typeof(JsonStringEnumConverter<ResampleFilter>))] ResampleFilter Filter,
    [property: JsonConverter(typeof(JsonStringEnumConverter<OverlayOverflow>))] OverlayOverflow Overflow)
{
    internal static ConverterOverlay Of(OverlayOperation o) => new(o.AssetId, o.SizeMode, o.Width, o.Height, o.Percent, o.Reference,
        o.Measured, o.Anchor, o.OffsetUnit, o.OffsetX, o.OffsetY, o.OffsetReference, o.Opacity, o.Filter, o.Overflow);
    internal OverlayOperation ToOperation(Guid id, bool enabled) => new(id, AssetId, enabled)
    {
        SizeMode = SizeMode, Width = Width, Height = Height, Percent = Percent, Reference = Reference, Measured = Measured,
        Anchor = Anchor, OffsetUnit = OffsetUnit, OffsetX = OffsetX, OffsetY = OffsetY, OffsetReference = OffsetReference,
        Opacity = Opacity, Filter = Filter, Overflow = Overflow
    };
}

/// <summary>
/// One step of the orderable editing part. <see cref="Type"/> is stored as text; an unknown type is refused, never guessed.
/// Exactly the parameters of the type are present. The parameters of the IC-C types are written only for their step, so
/// steps of IC-B keep their bytes and an older build refuses an IC-C step (unknown member) instead of ignoring it.
/// </summary>
internal sealed record ConverterOperation(Guid Id, string Type, bool Enabled, ConverterResize? Resize, ConverterTrim? Trim,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ConverterCrop? Crop = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ConverterAutoCrop? AutoCrop = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ConverterCanvas? Canvas = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ConverterBorder? Border = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ConverterOverlay? Overlay = null)
{
    internal const string TrimType = "whiteBorderTrim";
    internal const string ResizeType = "resize";
    internal const string CropType = "crop";
    internal const string AutoCropType = "autoCrop";
    internal const string CanvasType = "canvas";
    internal const string BorderType = "border";
    internal const string OverlayType = "overlay";

    internal static ConverterOperation Of(ImageEditOperation operation) => operation switch
    {
        WhiteBorderTrimOperation trim => new(trim.Id, TrimType, trim.Enabled, null, new(trim.Threshold, trim.Padding)),
        ResizeOperation resize => new(resize.Id, ResizeType, resize.Enabled, ConverterResize.Of(resize), null),
        CropOperation crop => new(crop.Id, CropType, crop.Enabled, null, null, Crop: ConverterCrop.Of(crop)),
        AutoCropOperation auto => new(auto.Id, AutoCropType, auto.Enabled, null, null, AutoCrop: ConverterAutoCrop.Of(auto)),
        CanvasOperation canvas => new(canvas.Id, CanvasType, canvas.Enabled, null, null, Canvas: ConverterCanvas.Of(canvas)),
        BorderOperation border => new(border.Id, BorderType, border.Enabled, null, null, Border: ConverterBorder.Of(border)),
        OverlayOperation overlay => new(overlay.Id, OverlayType, overlay.Enabled, null, null, Overlay: ConverterOverlay.Of(overlay)),
        _ => throw new InvalidDataException("Nastavení Prismu: neznámá operace.")
    };

    /// <summary>True when exactly the complete parameters of <see cref="Type"/> are present.</summary>
    internal bool Complete => new object?[] { Resize, Trim, Crop, AutoCrop, Canvas, Border, Overlay }.Count(p => p is not null) == 1 && Type switch
    {
        TrimType => Trim is not null,
        ResizeType => Resize is { PaddingColor: not null },
        CropType => Crop is { Margins: not null },
        AutoCropType => AutoCrop is { Color: not null },
        CanvasType => Canvas is { Fill: not null },
        BorderType => Border is { Edges: not null, Fill: not null },
        OverlayType => Overlay is not null,
        _ => false
    };

    internal ImageEditOperation ToOperation()
    {
        if (!Complete) throw new InvalidDataException("Nastavení Prismu: neznámý typ operace nebo neúplné parametry kroku.");
        return Type switch
        {
            TrimType => new WhiteBorderTrimOperation(Id, Enabled, Trim!.Threshold, Trim.Padding),
            ResizeType => Resize!.ToOperation(Id, Enabled),
            CropType => Crop!.ToOperation(Id, Enabled),
            AutoCropType => AutoCrop!.ToOperation(Id, Enabled),
            CanvasType => Canvas!.ToOperation(Id, Enabled),
            OverlayType => Overlay!.ToOperation(Id, Enabled),
            _ => Border!.ToOperation(Id, Enabled),
        };
    }
}

internal sealed record ConverterConversion(
    [property: JsonConverter(typeof(JsonStringEnumConverter<ImageFileFormat>))] ImageFileFormat Format,
    int Quality,
    [property: JsonConverter(typeof(JsonStringEnumConverter<TiffCompression>))] TiffCompression TiffCompression,
    int PngCompression, bool WebPLossless, bool JpegProgressive, int AvifSpeed, int GifColors,
    ConverterColor JpegBackground,
    [property: JsonConverter(typeof(JsonStringEnumConverter<ImageMetadataMode>))] ImageMetadataMode Metadata,
    bool PreserveGps,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ConverterTargetSize? TargetSize = null);

/// <summary>
/// Compression to a maximum file size (IC-D, RH-024). Absent unless set, so a profile without it stays byte for byte as
/// before and an older build refuses one that uses it (unknown member) instead of ignoring it. Every field is written.
/// </summary>
internal sealed record ConverterTargetSize(long MaxBytes, int MinQuality, int? MaxQuality, bool AllowDownscale, int MinScalePercent,
    [property: JsonConverter(typeof(JsonStringEnumConverter<TargetSizePolicy>))] TargetSizePolicy Policy)
{
    internal static ConverterTargetSize Of(ImageTargetSize target) =>
        new(target.MaxBytes, target.MinQuality, target.MaxQuality, target.AllowDownscale, target.MinScalePercent, target.Policy);

    internal ImageTargetSize ToTarget() => new()
    {
        MaxBytes = MaxBytes, MinQuality = MinQuality, MaxQuality = MaxQuality, AllowDownscale = AllowDownscale,
        MinScalePercent = MinScalePercent, Policy = Policy
    };
}

internal sealed record ConverterOutput(
    [property: JsonConverter(typeof(JsonStringEnumConverter<BatchOutputMode>))] BatchOutputMode Mode,
    string? Directory, string Subfolder, bool RememberTree,
    [property: JsonConverter(typeof(JsonStringEnumConverter<BatchCollisionPolicy>))] BatchCollisionPolicy Collision,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ConverterNaming? Naming = null);

/// <summary>
/// Output names from a template (IC-E3, RH-045). Absent for the default name of the source, so a profile without a
/// template stays byte for byte as before and an older build refuses one that uses it (unknown member) instead of ignoring
/// it. The date of {Date} is not stored: each batch takes its own (its retry keeps it).
/// </summary>
internal sealed record ConverterNaming(string Template, int CounterStart, int CounterDigits)
{
    internal static ConverterNaming? Of(ImageOutputNaming? naming) =>
        naming is null || RadimHub.FileNaming.FileNameTemplate.TryParse(naming.Template, out var template, out _) && template!.IsDefault
            ? null : new(naming.Template, naming.CounterStart, naming.CounterDigits);

    internal ImageOutputNaming ToNaming() => new() { Template = Template, CounterStart = CounterStart, CounterDigits = CounterDigits };
}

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
                c.GifColors, ConverterColor.Of(c.JpegBackground), c.Metadata, c.PreserveGps,
                settings.TargetSize is { } target ? ConverterTargetSize.Of(target) : null),
            operations,
            new(settings.OutputMode, settings.OutputDirectory, settings.SubfolderName, settings.RememberTree, settings.CollisionPolicy,
                ConverterNaming.Of(settings.Naming)));
    }

    internal ImageEditPipeline Pipeline() => new(Operations.Select(operation => operation.ToOperation()));

    /// <summary>Library IDs of the graphics of every step, enabled or not, without repetition.</summary>
    internal IEnumerable<Guid> AssetIds() => Operations.IsDefault ? []
        : Operations.Where(operation => operation?.Overlay is not null).Select(operation => operation.Overlay!.AssetId).Distinct();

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
            TargetSize = c.TargetSize?.ToTarget(),
            Naming = Output.Naming?.ToNaming(),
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

    /// <summary>
    /// True for the default sequence: it is passed to the engine as fixed options, exactly as before IC-B. A resize using an
    /// IC-C feature (filter, Pad anchor, new modes or anchors) stays a pipeline, because fixed options do not have it.
    /// </summary>
    internal static bool IsDefaultOrder(ImageEditPipeline pipeline) => pipeline.Operations is
        [WhiteBorderTrimOperation { Id: var trim }, ResizeOperation { Id: var resize, Enabled: true } step] &&
        trim == DefaultTrimId && resize == DefaultResizeId && step.Filter == ResampleFilter.Lanczos && step.Ratio is null &&
        step.PadAnchor == CropAnchor.Center && step.Resize.Mode <= ImageResizeMode.FillCrop &&
        step.Resize.Anchor is CropAnchor.Center or CropAnchor.TopLeft or CropAnchor.BottomRight;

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
            "CollisionPolicy", "Workers", "QueueCapacity", "MaxSources", "ValidateBeforeProcessing", "UsesOutputDirectory", "TargetSize", "Naming"],
        [typeof(ImageConversionOptions)] = ["Format", "Quality", "TiffCompression", "PngCompression", "WebPLossless",
            "JpegProgressive", "AvifSpeed", "GifColors", "JpegBackground", "Resize", "WhiteBorderTrim", "Metadata", "PreserveGps"],
        [typeof(ImageResizeOptions)] = ["Mode", "Width", "Height", "Percent", "AllowUpscale", "Anchor", "PaddingColor"],
        [typeof(WhiteBorderTrimOptions)] = ["Enabled", "Threshold", "Padding"],
        [typeof(ImageTargetSize)] = ["MaxBytes", "MinQuality", "MaxQuality", "AllowDownscale", "MinScalePercent", "Policy"],
        // Date is derived: each batch fixes its own.
        [typeof(ImageOutputNaming)] = ["Template", "CounterStart", "CounterDigits", "Date"],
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
            Require(operation.Complete, "neznámý typ úpravy nebo neúplné parametry kroku.");
            if (operation.Resize is { } r)
            {
                Require(Enum.IsDefined(r.Mode) && Enum.IsDefined(r.Anchor) && (r.PadAnchor is null || Enum.IsDefined(r.PadAnchor.Value)) &&
                    (r.Filter is null || Enum.IsDefined(r.Filter.Value)) && (r.Fit is null || Enum.IsDefined(r.Fit.Value)), "neznámá volba.");
                Require(r.Consistent, "parametry kroku změny rozměrů neodpovídají režimu.");
                Require(r.Width is null or (>= 1 and <= ImageProcessingLimits.DefaultMaxDimension) && r.Height is null or (>= 1 and <= ImageProcessingLimits.DefaultMaxDimension) &&
                    r.Percent is null or (>= 1 and <= 10000), "rozměry mimo rozsah.");
            }
            if (operation.Trim is { } t) Require(t.Threshold >= 1 && t.Padding is >= 0 and <= ImageProcessingLimits.DefaultMaxDimension, "ořez mimo rozsah.");
            // Ranges and combinations of the IC-C steps are the engine's, validated below also for disabled steps.
        }
        var settings = profile.ToSettings(ConverterBatch.Default);
        Require((settings.Pipeline is null ? Processor.ValidateOptions(settings.Conversion)
            : Processor.ValidateOptions(settings.Conversion, settings.Pipeline)) is null, "parametry konverze nejsou platné.");
        Require(settings.TargetSize is null || Processor.ValidateTargetSize(settings.Conversion, settings.TargetSize) is null,
            "cílová velikost souboru není pro zvolený formát platná.");
        if (o.Naming is { } naming)
        {
            Require(naming.Template is { Length: > 0 and <= RadimHub.FileNaming.FileNameTemplate.MaxLength }, "šablona názvu chybí nebo je příliš dlouhá.");
            string? problem = naming.ToNaming().Problem(settings);
            Require(problem is null, "šablona názvu není platná – " + problem);
        }
    }

    /// <summary>Modes with a width or height field (a box, or one side); a ratio without size has neither.</summary>
    internal static bool UsesWidth(ImageResizeMode mode) => mode is ImageResizeMode.Fit or ImageResizeMode.Pad or ImageResizeMode.FillCrop or
        ImageResizeMode.Width or ImageResizeMode.Cover or ImageResizeMode.Stretch;
    internal static bool UsesHeight(ImageResizeMode mode) => mode is ImageResizeMode.Fit or ImageResizeMode.Pad or ImageResizeMode.FillCrop or
        ImageResizeMode.Height or ImageResizeMode.Cover or ImageResizeMode.Stretch;

    /// <summary>
    /// A resize as the settings panel keeps it: only the fields of its mode (a ratio step keeps at most one target side).
    /// Since IC-C the panel shows any fill colour, so the colour is kept as stored.
    /// </summary>
    internal static ImageResizeOptions NormalizeResize(ImageResizeOptions resize)
    {
        var mode = resize.Mode;
        bool aspect = mode == ImageResizeMode.AspectRatio;
        bool width = UsesWidth(mode), height = UsesHeight(mode);
        return resize with
        {
            Width = aspect ? resize.Width : width ? resize.Width ?? 1000 : null,
            Height = aspect ? resize.Width is null ? resize.Height : null : height ? resize.Height ?? 1000 : null,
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
        var normalized = conversion with
        {
            TiffCompression = conversion.Format == ImageFileFormat.Tiff ? conversion.TiffCompression : TiffCompression.Lzw,
            WebPLossless = conversion.Format == ImageFileFormat.WebP && conversion.WebPLossless,
            JpegProgressive = conversion.Format == ImageFileFormat.Jpeg && conversion.JpegProgressive,
            Resize = NormalizeResize(conversion.Resize),
            WhiteBorderTrim = conversion.WhiteBorderTrim with { },
            PreserveGps = conversion.Metadata == ImageMetadataMode.Preserve && conversion.PreserveGps
        };
        bool tree = saved.OutputMode == BatchOutputMode.PreserveDirectoryTree || saved.RememberTree;
        var location = saved.OutputMode switch
        {
            BatchOutputMode.ConvertedBesideSource or BatchOutputMode.BesideSource => saved.OutputMode,
            _ => tree ? BatchOutputMode.PreserveDirectoryTree : BatchOutputMode.CommonDirectory
        };
        return From(new ImageBatchSettings
        {
            Conversion = normalized,
            // The panel keeps a target size only for a format that can use it.
            TargetSize = saved.TargetSize is not null && ImageTargetSize.Supports(normalized) ? saved.TargetSize : null,
            Pipeline = saved.Pipeline is null ? null : new(saved.Pipeline.Operations.Select(operation =>
                operation is ResizeOperation resize ? resize with { Resize = NormalizeResize(resize.Resize) } : operation)),
            OutputMode = location,
            OutputDirectory = string.IsNullOrWhiteSpace(saved.OutputDirectory) ? null : saved.OutputDirectory,
            SubfolderName = ImageBatchSettings.ValidSubfolder(saved.SubfolderName) ? saved.SubfolderName : "Converted",
            RememberTree = tree,
            CollisionPolicy = saved.CollisionPolicy,
            Naming = saved.Naming
        });
    }

    private static ConverterProfile From(ImageBatchSettings settings) => ConverterProfile.From(settings);
}
