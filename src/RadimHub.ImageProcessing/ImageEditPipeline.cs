using System.Collections.Immutable;
using ImageMagick;

namespace RadimHub.ImageProcessing;

/// <summary>Types of editing operations. New values are only ever appended; a stored unknown type is never guessed.</summary>
public enum ImageEditOperationType { WhiteBorderTrim, Resize }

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

/// <summary>Changes dimensions with the existing resize modes.</summary>
public sealed record ResizeOperation : ImageEditOperation
{
    public ResizeOperation(Guid id, ImageResizeOptions resize, bool enabled = true) : base(id, enabled) => Resize = resize;
    public ImageResizeOptions Resize { get; init; }
    public override ImageEditOperationType Type => ImageEditOperationType.Resize;
}

/// <summary>
/// The ordered editing operations of a conversion. Disabled steps are kept (order and parameters stay) but not applied.
/// Value equality compares the steps in order.
/// </summary>
public sealed class ImageEditPipeline : IEquatable<ImageEditPipeline>
{
    /// <summary>Upper bound of steps, enabled or not; protects against unbounded stored or imported configurations.</summary>
    public const int MaxOperations = 16;

    public ImageEditPipeline(IEnumerable<ImageEditOperation> operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        Operations = operations.Take(MaxOperations + 1).ToImmutableArray();
    }

    public ImmutableArray<ImageEditOperation> Operations { get; }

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
                        Validation.Require(trim.Padding is >= 0 and <= 16_384 && trim.Threshold > 0, ImageErrorCode.InvalidOptions,
                            "neplatný práh nebo odsazení bílého ořezu.");
                        break;
                    case ResizeOperation resize:
                        Validation.Require(resize.Resize is not null, ImageErrorCode.InvalidOptions, "chybí nastavení rozměrů.");
                        Validation.Options(new ImageConversionOptions { Resize = resize.Resize! }, limits);
                        break;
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

    /// <summary>Runs the enabled steps in order; dimensions are checked after every step, as for the final image.</summary>
    internal void Apply(MagickImage image, ImageProcessingLimits limits, CancellationToken token)
    {
        foreach (var operation in Operations)
        {
            token.ThrowIfCancellationRequested();
            if (!operation.Enabled) continue;
            switch (operation)
            {
                case WhiteBorderTrimOperation trim: ImageTransforms.Trim(image, trim.Options, token); break;
                case ResizeOperation resize: ImageTransforms.Resize(image, resize.Resize, limits, token); break;
                default: throw new ProcessingFailure(ImageErrorCode.InvalidOptions, "Neznámý typ operace.");
            }
            Validation.Dimensions(image.Width, image.Height, limits);
        }
    }

    /// <summary>Predicted output size, or null when a step depends on the pixels (trim).</summary>
    internal (int Width, int Height)? PredictSize(int width, int height, ImageProcessingLimits limits)
    {
        foreach (var operation in Operations.Where(o => o.Enabled))
        {
            if (operation is not ResizeOperation resize) return null;
            var size = ImageTransforms.ScaledSize(width, height, resize.Resize, limits);
            (width, height) = resize.Resize.Mode is ImageResizeMode.FillCrop or ImageResizeMode.Pad
                ? (resize.Resize.Width!.Value, resize.Resize.Height!.Value) : size;
        }
        return (width, height);
    }

    /// <summary>One-line, culture-invariant description of the steps for reports; disabled steps are marked.</summary>
    public string Describe() => string.Join("; ", Operations.Select((operation, index) =>
        $"{index + 1}. {(operation.Enabled ? "" : "[vypnuto] ")}{Describe(operation)}"));

    private static string Describe(ImageEditOperation operation) => operation switch
    {
        WhiteBorderTrimOperation trim => FormattableString.Invariant($"Bílý ořez (práh {trim.Threshold}, padding {trim.Padding})"),
        ResizeOperation { Resize: var r } => r.Mode switch
        {
            ImageResizeMode.None => "Resize None",
            ImageResizeMode.Percentage => FormattableString.Invariant($"Resize Percentage {r.Percent} %{Upscale(r)}"),
            ImageResizeMode.Width => FormattableString.Invariant($"Resize Width {r.Width}{Upscale(r)}"),
            ImageResizeMode.Height => FormattableString.Invariant($"Resize Height {r.Height}{Upscale(r)}"),
            ImageResizeMode.Pad => FormattableString.Invariant(
                $"Resize Pad {r.Width}×{r.Height}{Upscale(r)}, barva #{r.PaddingColor.R:X2}{r.PaddingColor.G:X2}{r.PaddingColor.B:X2}{r.PaddingColor.A:X2}"),
            ImageResizeMode.FillCrop => FormattableString.Invariant($"Resize FillCrop {r.Width}×{r.Height}{Upscale(r)}, ukotvení {r.Anchor}"),
            _ => FormattableString.Invariant($"Resize {r.Mode} {r.Width}×{r.Height}{Upscale(r)}")
        },
        _ => "Neznámá operace"
    };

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
