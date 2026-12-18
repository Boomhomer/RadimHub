using System.Collections.Immutable;
using ImageMagick;

namespace RadimHub.ImageProcessing;

/// <summary>Types of editing operations. New values are only ever appended; a stored unknown type is never guessed.</summary>
public enum ImageEditOperationType { WhiteBorderTrim, Resize, Crop, AutoCrop, Canvas, Border, Overlay }

/// <summary>
/// One editing step of the orderable middle part of the pipeline (IC-B B3). The preparation (validation, decoding,
/// orientation, sRGB) before it and the final part (metadata, encoding, output validation, publication) after it are fixed.
/// The hierarchy is closed: only operations this engine implements exist.
/// </summary>
public abstract record ImageEditOperation
{
    private protected ImageEditOperation(Guid id, bool enabled) { Id = id; Enabled = enabled; }
    /// <summary>Stable instance identity, also for repeated operations of the same type.</summary>
    public Guid Id { get; init; }
    public bool Enabled { get; init; }
    public abstract ImageEditOperationType Type { get; }
}

/// <summary>Removes uniform white borders (the existing trim of Prism).</summary>
public sealed record WhiteBorderTrimOperation : ImageEditOperation
{
    public WhiteBorderTrimOperation(Guid id, bool enabled = true, byte threshold = 250, int padding = 2) : base(id, enabled)
    { Threshold = threshold; Padding = padding; }
    public byte Threshold { get; init; }
    public int Padding { get; init; }
    public override ImageEditOperationType Type => ImageEditOperationType.WhiteBorderTrim;
    internal WhiteBorderTrimOptions Options => new() { Enabled = true, Threshold = Threshold, Padding = Padding };
}

/// <summary>
/// Changes dimensions. Besides the modes of fixed options a step supports Cover, Stretch and AspectRatio, all nine anchors
/// (Pad honours the anchor here, F-10) and its own resampling filter (RH-051).
/// </summary>
public sealed record ResizeOperation : ImageEditOperation
{
    public ResizeOperation(Guid id, ImageResizeOptions resize, bool enabled = true) : base(id, enabled) => Resize = resize;
    public ImageResizeOptions Resize { get; init; }
    /// <summary>Resampling filter of this step; Lanczos keeps the historical results.</summary>
    public ResampleFilter Filter { get; init; }
    /// <summary>Target ratio; required for <see cref="ImageResizeMode.AspectRatio"/> and absent otherwise.</summary>
    public AspectRatio? Ratio { get; init; }
    /// <summary>Strategy of <see cref="ImageResizeMode.AspectRatio"/>; other modes keep the default.</summary>
    public AspectFit Fit { get; init; } = AspectFit.Crop;
    /// <summary>
    /// Placement of Pad (F-10). <see cref="ImageResizeOptions.Anchor"/> of Pad never had an effect and keeps its stored value,
    /// so existing steps keep their results; other modes leave this at the centre.
    /// </summary>
    public CropAnchor PadAnchor { get; init; }
    public override ImageEditOperationType Type => ImageEditOperationType.Resize;

    /// <summary>The concrete resize of this step for an input size (an aspect ratio resolves to its box).</summary>
    internal ImageResizeOptions For(int width, int height, ImageProcessingLimits limits) => Resize.Mode == ImageResizeMode.AspectRatio
        ? ImageGeometry.ResolveAspect(width, height, Resize, Ratio!.Value, Fit, limits) : Resize;

    internal void Validate(ImageProcessingLimits limits)
    {
        Validation.Require(Resize is not null, ImageErrorCode.InvalidOptions, "chybí nastavení rozměrů.");
        Validation.Resize(Resize!, limits, pipeline: true);
        Validation.Require(Enum.IsDefined(Filter) && Enum.IsDefined(Fit) && Enum.IsDefined(PadAnchor), ImageErrorCode.InvalidOptions,
            "neznámý filtr, strategie poměru stran nebo kotva.");
        Validation.Require(PadAnchor == CropAnchor.Center || Resize!.Mode == ImageResizeMode.Pad, ImageErrorCode.InvalidOptions,
            "umístění doplnění patří jen k režimu Doplnit.");
        if (Resize!.Mode == ImageResizeMode.AspectRatio)
        {
            Validation.Require(Ratio is { IsValid: true }, ImageErrorCode.InvalidOptions, "poměr stran musí být kladný a nejvýše 100 : 1.");
            Validation.Require(Fit != AspectFit.Contain || Resize.Width is not null || Resize.Height is not null, ImageErrorCode.InvalidOptions,
                "zachování obsahu bez cílového rozměru nic nemění; zadejte šířku nebo výšku.");
        }
        else Validation.Require(Ratio is null && Fit == AspectFit.Crop, ImageErrorCode.InvalidOptions, "poměr stran patří jen k režimu Poměr stran.");
    }
}

/// <summary>
/// The ordered editing operations of a conversion. Disabled steps are kept (order and parameters stay) but not applied.
/// Value equality compares the steps in order.
/// </summary>
public sealed class ImageEditPipeline : IEquatable<ImageEditPipeline>
{
    /// <summary>Upper bound of steps, enabled or not; protects against unbounded stored or imported configurations.</summary>
    public const int MaxOperations = 16;

    /// <summary>
    /// Upper bound of the decoded pixels of the distinct graphic assets of one pipeline (IC-D7, review P2-02): the pixel
    /// limit of one image of the engine (<see cref="ImageProcessingLimits.MaxPixels"/>), about 122 MiB of RGBA data. It
    /// holds one asset of the largest size (4096 × 4096 px) and others up to about 15 Mpx. An asset shared by several steps
    /// counts once. The limit is checked before decoding by the callers that know the dimensions and again here.
    /// </summary>
    public const long MaxAssetPixels = 32_000_000;

    /// <summary>Decoded pixels of the distinct asset instances; the same instance used by several steps counts once.</summary>
    public static long DecodedPixels(IEnumerable<ImageAsset> assets)
    {
        ArgumentNullException.ThrowIfNull(assets);
        return assets.Distinct(ReferenceEqualityComparer.Instance).Cast<ImageAsset>().Sum(asset => asset.DecodedPixels);
    }

    /// <summary>The message of a set of assets over <see cref="MaxAssetPixels"/>.</summary>
    public static string AssetPixelsMessage(long pixels) =>
        $"Grafické podklady kroků Vložit grafiku mají po dekódování dohromady {pixels / 1_000_000.0:0.#} Mpx; jedna konverze jich může " +
        $"použít nejvýše {MaxAssetPixels / 1_000_000} Mpx (například jeden podklad 4096 × 4096 px a další do 15 Mpx). Použijte menší podklady nebo jich méně.";

    public ImageEditPipeline(IEnumerable<ImageEditOperation> operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        Operations = operations.Take(MaxOperations + 1).ToImmutableArray();
        Assets = ImmutableDictionary<Guid, ImageAsset>.Empty;
    }

    private ImageEditPipeline(ImmutableArray<ImageEditOperation> operations, ImmutableDictionary<Guid, ImageAsset> assets)
    {
        Operations = operations; Assets = assets;
    }

    public ImmutableArray<ImageEditOperation> Operations { get; }

    /// <summary>
    /// Resolved graphic assets of the overlay steps by <see cref="OverlayOperation.AssetId"/> (IC-D). They are a snapshot
    /// supplied by the caller for a conversion; equality of pipelines compares the steps only.
    /// </summary>
    public ImmutableDictionary<Guid, ImageAsset> Assets { get; }

    /// <summary>
    /// The same steps with the assets the overlay steps refer to. Every enabled overlay step needs its asset before a
    /// conversion starts; assets no step refers to are not kept.
    /// </summary>
    public ImageEditPipeline WithAssets(IReadOnlyDictionary<Guid, ImageAsset> assets)
    {
        ArgumentNullException.ThrowIfNull(assets);
        var used = Operations.OfType<OverlayOperation>().Select(o => o.AssetId).ToHashSet();
        var builder = ImmutableDictionary.CreateBuilder<Guid, ImageAsset>();
        foreach (var (id, asset) in assets)
            if (used.Contains(id))
            {
                ArgumentNullException.ThrowIfNull(asset, nameof(assets));
                builder.Add(id, asset);
            }
        long pixels = DecodedPixels(builder.Values);
        if (pixels > MaxAssetPixels) throw new ArgumentException(AssetPixelsMessage(pixels), nameof(assets));
        return new(Operations, builder.ToImmutable());
    }

    /// <summary>Asset IDs of the enabled overlay steps, in step order without repetition.</summary>
    public IReadOnlyList<Guid> RequiredAssets() =>
        Operations.OfType<OverlayOperation>().Where(o => o.Enabled).Select(o => o.AssetId).Distinct().ToArray();

    /// <summary>
    /// The fixed order of Prism before IC-B: white border trim, then resize. Converting through it gives the same pixels
    /// as the options of <paramref name="options"/> alone.
    /// </summary>
    public static ImageEditPipeline FromOptions(ImageConversionOptions options, Guid trimId, Guid resizeId)
    {
        ArgumentNullException.ThrowIfNull(options);
        var trim = options.WhiteBorderTrim ?? new();
        return new([
            new WhiteBorderTrimOperation(trimId, trim.Enabled, trim.Threshold, trim.Padding),
            new ResizeOperation(resizeId, options.Resize ?? new())
        ]);
    }

    /// <summary>The default sequence of a new profile: trim (off) and resize (original size), in today's order.</summary>
    public static ImageEditPipeline CreateDefault() => FromOptions(new ImageConversionOptions(), Guid.NewGuid(), Guid.NewGuid());

    /// <summary>Problems of the sequence in user terms; empty when it can run.</summary>
    public IReadOnlyList<string> Problems(ImageProcessingLimits? limits = null)
    {
        limits ??= new();
        var problems = new List<string>();
        if (Operations.Length > MaxOperations) problems.Add($"Pipeline může mít nejvýše {MaxOperations} kroků.");
        var ids = new HashSet<Guid>();
        for (int i = 0; i < Operations.Length && i < MaxOperations; i++)
        {
            var operation = Operations[i];
            string step = $"Krok {i + 1}: ";
            if (operation is null) { problems.Add(step + "chybí operace."); continue; }
            if (operation.Id == Guid.Empty || !ids.Add(operation.Id)) problems.Add(step + "chybí jedinečné ID instance.");
            try
            {
                switch (operation)
                {
                    case WhiteBorderTrimOperation trim:
                        Validation.Require(trim.Padding >= 0 && trim.Padding <= limits.MaxDimension && trim.Threshold > 0, ImageErrorCode.InvalidOptions,
                            "neplatný práh nebo odsazení bílého ořezu.");
                        break;
                    case ResizeOperation resize:
                        resize.Validate(limits);
                        break;
                    case CropOperation crop: crop.Validate(limits); break;
                    case AutoCropOperation autoCrop: autoCrop.Validate(limits); break;
                    case CanvasOperation canvas: canvas.Validate(limits); break;
                    case BorderOperation border: border.Validate(limits); break;
                    case OverlayOperation overlay: overlay.Validate(limits); break;
                    default:
                        problems.Add(step + "neznámý typ operace.");
                        break;
                }
            }
            catch (ProcessingFailure failure) { problems.Add(step + failure.Error.Message); }
        }
        return problems;
    }

    internal void Validate(ImageProcessingLimits limits)
    {
        var problems = Problems(limits);
        Validation.Require(problems.Count == 0, ImageErrorCode.InvalidOptions, problems.Count == 0 ? "" : problems[0]);
    }

    /// <summary>Before a conversion: every enabled overlay step has its asset.</summary>
    internal void ValidateAssets()
    {
        var missing = RequiredAssets().FirstOrDefault(id => !Assets.ContainsKey(id));
        Validation.Require(missing == Guid.Empty, ImageErrorCode.InvalidOptions,
            $"Grafický podklad {missing} kroku Vložit grafiku není k dispozici; konverze se nespustí.");
        long pixels = DecodedPixels(Assets.Values);
        Validation.Require(pixels <= MaxAssetPixels, ImageErrorCode.ResourceLimit, AssetPixelsMessage(pixels));
    }

    /// <summary>Runs the enabled steps in order; dimensions are checked after every step, as for the final image.</summary>
    internal void Apply(MagickImage image, ImageProcessingLimits limits, CancellationToken token, List<string>? warnings = null)
    {
        foreach (var operation in Operations)
        {
            token.ThrowIfCancellationRequested();
            if (!operation.Enabled) continue;
            int width = (int)image.Width, height = (int)image.Height;
            switch (operation)
            {
                case WhiteBorderTrimOperation trim: ImageTransforms.Trim(image, trim.Options, token); break;
                case ResizeOperation resize:
                    ImageTransforms.Resize(image, resize.For(width, height, limits), limits, token, resize.Filter,
                        resize.Resize.Mode == ImageResizeMode.AspectRatio ? resize.Resize.Anchor : resize.PadAnchor);
                    break;
                case CropOperation crop: ImageTransforms.Cut(image, crop.Area(width, height), token); break;
                case AutoCropOperation autoCrop:
                    const string nothing = "Automatický ořez nenašel obsah odlišný od okraje; obrázek zůstal beze změny.";
                    if (!ImageTransforms.AutoCrop(image, autoCrop, token) && warnings is not null && !warnings.Contains(nothing)) warnings.Add(nothing);
                    break;
                case CanvasOperation canvas:
                    var (w, h) = canvas.Size(width, height, limits);
                    ImageGeometry.Place(image, w, h, canvas.Anchor, canvas.Fill, limits);
                    break;
                case BorderOperation border:
                    var layout = border.Layout(width, height, limits);
                    ImageGeometry.Extend(image, layout.Width, layout.Height, layout.X, layout.Y, border.Fill, limits);
                    break;
                case OverlayOperation overlay:
                    Validation.Require(Assets.TryGetValue(overlay.AssetId, out var asset), ImageErrorCode.InvalidOptions,
                        "Grafický podklad kroku Vložit grafiku není k dispozici.");
                    const string hidden = "Vkládaná grafika leží s oříznutím přesahu celá mimo obrázek; nic z ní není vidět.";
                    if (!ImageTransforms.Overlay(image, overlay, asset!, limits, token) && warnings is not null && !warnings.Contains(hidden)) warnings.Add(hidden);
                    break;
                default: throw new ProcessingFailure(ImageErrorCode.InvalidOptions, "Neznámý typ operace.");
            }
            Validation.Dimensions(image.Width, image.Height, limits);
        }
    }

    /// <summary>Predicted output size, or null when a step depends on the pixels (trim, automatic crop).</summary>
    internal (int Width, int Height)? PredictSize(int width, int height, ImageProcessingLimits limits)
    {
        foreach (var operation in Operations.Where(o => o.Enabled))
        {
            (width, height) = operation switch
            {
                ResizeOperation resize => ImageTransforms.ResizedSize(width, height, resize.For(width, height, limits), limits),
                CropOperation crop => crop.Area(width, height) is var area ? (area.Width, area.Height) : default,
                CanvasOperation canvas => canvas.Size(width, height, limits),
                BorderOperation border => border.Layout(width, height, limits) is var layout ? (layout.Width, layout.Height) : default,
                // The canvas never changes; whether the graphic fits is decided with the asset during the conversion.
                OverlayOperation => (width, height),
                _ => (0, 0),
            };
            if (width == 0) return null;
        }
        return (width, height);
    }

    /// <summary>One-line, culture-invariant description of the steps for reports; disabled steps are marked.</summary>
    public string Describe() => string.Join("; ", Operations.Select((operation, index) =>
        $"{index + 1}. {(operation.Enabled ? "" : "[vypnuto] ")}{Describe(operation)}"));

    private static string Describe(ImageEditOperation operation) => operation switch
    {
        WhiteBorderTrimOperation trim => FormattableString.Invariant($"Bílý ořez (práh {trim.Threshold}, padding {trim.Padding})"),
        ResizeOperation resize => Describe(resize.Resize) + Extra(resize),
        CropOperation crop => "Ořez " + crop.Mode switch
        {
            CropMode.Margins => FormattableString.Invariant($"okraje {crop.Margins.Left}/{crop.Margins.Top}/{crop.Margins.Right}/{crop.Margins.Bottom} {Unit(crop.Unit)}"),
            CropMode.Rectangle => FormattableString.Invariant($"obdélník {crop.X},{crop.Y} {crop.Width}×{crop.Height} {Unit(crop.Unit)}"),
            _ => FormattableString.Invariant($"poměr {crop.Ratio?.Width}:{crop.Ratio?.Height}, ukotvení {crop.Anchor}")
        },
        AutoCropOperation auto => FormattableString.Invariant($"Automatický ořez {auto.Mode}{(auto.Mode == AutoCropMode.ReferenceColor ? " " + Hex(auto.Color) : "")}, tolerance {auto.Tolerance}, odsazení {auto.Padding}"),
        CanvasOperation canvas => "Plátno " + canvas.Mode switch
        {
            CanvasMode.AspectRatio => FormattableString.Invariant($"poměr {canvas.Ratio?.Width}:{canvas.Ratio?.Height}"),
            CanvasMode.Percent => FormattableString.Invariant($"{canvas.Width}×{canvas.Height} %"),
            CanvasMode.Relative => FormattableString.Invariant($"{canvas.Width:+0;-0;0}×{canvas.Height:+0;-0;0} px"),
            _ => FormattableString.Invariant($"{canvas.Width}×{canvas.Height} px")
        } + $", ukotvení {canvas.Anchor}, výplň {Hex(canvas.Fill)}{(canvas.Shrink == CanvasShrink.Crop ? ", ořezat" : "")}",
        BorderOperation border => FormattableString.Invariant($"Okraje {border.Edges.Left}/{border.Edges.Top}/{border.Edges.Right}/{border.Edges.Bottom} {Unit(border.Unit)}, výplň {Hex(border.Fill)}"),
        OverlayOperation overlay => Describe(overlay),
        _ => "Neznámá operace"
    };

    private static string Describe(OverlayOperation o)
    {
        string size = o.SizeMode switch
        {
            OverlaySizeMode.Original => "původní velikost",
            OverlaySizeMode.Pixels => FormattableString.Invariant($"{(o.Width is null ? "" : $"šířka {o.Width} px")}{(o.Width is not null && o.Height is not null ? ", " : "")}{(o.Height is null ? "" : $"výška {o.Height} px")}"),
            OverlaySizeMode.PercentOfImage => FormattableString.Invariant($"{(o.Measured == OverlayDimension.Width ? "šířka" : "výška")} {o.Percent} % {o.Reference}"),
            _ => FormattableString.Invariant($"{o.Percent} % podkladu"),
        };
        string offset = o.OffsetUnit == GeometryUnit.Pixels
            ? FormattableString.Invariant($"{o.OffsetX}/{o.OffsetY} px")
            : FormattableString.Invariant($"{o.OffsetX}/{o.OffsetY} % {(o.OffsetReference == OverlayOffsetReference.ShorterSide ? "kratší strany" : "strany")}");
        return FormattableString.Invariant($"Grafika {o.AssetId:D}, {size}, ukotvení {o.Anchor}, odsazení {offset}, krytí {o.Opacity} %") +
            (o.Filter != ResampleFilter.Lanczos ? $", filtr {o.Filter}" : "") + (o.Overflow == OverlayOverflow.Clip ? ", oříznout přesah" : "");
    }

    private static string Describe(ImageResizeOptions r) => r.Mode switch
    {
        ImageResizeMode.None => "Resize None",
        ImageResizeMode.Percentage => FormattableString.Invariant($"Resize Percentage {r.Percent} %{Upscale(r)}"),
        ImageResizeMode.Width => FormattableString.Invariant($"Resize Width {r.Width}{Upscale(r)}"),
        ImageResizeMode.Height => FormattableString.Invariant($"Resize Height {r.Height}{Upscale(r)}"),
        ImageResizeMode.Pad => FormattableString.Invariant($"Resize Pad {r.Width}×{r.Height}{Upscale(r)}, barva {Hex(r.PaddingColor)}"),
        ImageResizeMode.FillCrop => FormattableString.Invariant($"Resize FillCrop {r.Width}×{r.Height}{Upscale(r)}, ukotvení {r.Anchor}"),
        ImageResizeMode.AspectRatio => FormattableString.Invariant($"Resize AspectRatio{(r.Width is null ? "" : $" šířka {r.Width}")}{(r.Height is null ? "" : $" výška {r.Height}")}{Upscale(r)}"),
        _ => FormattableString.Invariant($"Resize {r.Mode} {r.Width}×{r.Height}{Upscale(r)}")
    };

    // Additions only for values introduced in IC-C, so descriptions of existing steps stay unchanged.
    private static string Extra(ResizeOperation step)
    {
        var r = step.Resize;
        string text = "";
        if (r.Mode == ImageResizeMode.AspectRatio && step.Ratio is { } ratio)
            text += FormattableString.Invariant($", poměr {ratio.Width}:{ratio.Height} {step.Fit}");
        if (r.Mode == ImageResizeMode.AspectRatio && step.Fit == AspectFit.Pad) text += $", barva {Hex(r.PaddingColor)}";
        if (r.Mode == ImageResizeMode.Pad && step.PadAnchor != CropAnchor.Center) text += $", ukotvení {step.PadAnchor}";
        if (r.Mode == ImageResizeMode.AspectRatio && step.Fit is AspectFit.Crop or AspectFit.Pad) text += $", ukotvení {r.Anchor}";
        if (step.Filter != ResampleFilter.Lanczos) text += $", filtr {step.Filter}";
        return text;
    }

    private static string Unit(GeometryUnit unit) => unit == GeometryUnit.Percent ? "%" : "px";

    private static string Hex(RgbaColor c) => FormattableString.Invariant($"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}");

    private static string Upscale(ImageResizeOptions resize) => resize.AllowUpscale ? ", zvětšování" : "";

    public bool Equals(ImageEditPipeline? other) => other is not null && Operations.SequenceEqual(other.Operations);
    public override bool Equals(object? obj) => Equals(obj as ImageEditPipeline);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var operation in Operations) hash.Add(operation);
        return hash.ToHashCode();
    }
}
