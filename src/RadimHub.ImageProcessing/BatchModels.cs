using System.Collections.Immutable;
using RadimHub.FileNaming;

namespace RadimHub.ImageProcessing;

public enum BatchOutputMode { CommonDirectory, ConvertedBesideSource, PreserveDirectoryTree, BesideSource }
/// <summary>
/// What happens when a planned output name is taken. <see cref="Overwrite"/> is an explicitly authorized, non-interactive
/// replacement of an existing file (never a source, never another result of the same batch). <see cref="Ask"/> lets an
/// <see cref="IBatchConflictResolver"/> decide; without a resolver the batch is refused, so a missing callback can never
/// lead to a replacement. Values keep their numbers; Ask was appended in IC-B.
/// </summary>
public enum BatchCollisionPolicy { Skip, Number, Overwrite, Ask }

/// <summary>Why a planned output needs a decision.</summary>
public enum BatchConflictKind
{
    /// <summary>A file already exists under the output name.</summary>
    ExistingTarget,
    /// <summary>An earlier input of the same batch has the same output name.</summary>
    BatchDuplicate,
    /// <summary>The output name is a source of the batch or a protected original (by path or physical identity).</summary>
    SourceTarget,
    /// <summary>The output name is a directory or a reparse point; it is never replaced.</summary>
    SpecialTarget,
    /// <summary>Another running operation has reserved the output name.</summary>
    ReservedByOtherOperation,
}

public enum BatchConflictChoice
{
    Overwrite,
    /// <summary>Do not publish this input. For a batch duplicate it keeps the earlier input as the single shared output.</summary>
    Skip,
    Number,
}

/// <summary>One decision request. <see cref="OtherIndex"/> names the earlier input of a batch duplicate.</summary>
public sealed record BatchConflict(int Index, string SourcePath, string TargetPath, BatchConflictKind Kind,
    ImmutableArray<BatchConflictChoice> Allowed, int? OtherIndex = null)
{
    /// <summary>True when the conflict appeared only during publication, after the batch was planned.</summary>
    public bool Late { get; init; }
}

/// <summary>
/// Interactive decisions, separated from the engine. The engine calls it outside every publication lock: once with all
/// conflicts found while planning (before any conversion) and again for a single conflict that appears later. The answer
/// must hold one allowed choice per conflict, in order. Cancellation cancels the batch.
/// </summary>
public interface IBatchConflictResolver
{
    Task<IReadOnlyList<BatchConflictChoice>> ResolveAsync(IReadOnlyList<BatchConflict> conflicts, CancellationToken cancellationToken);
}
public enum BatchItemState { Completed, Skipped, Failed, Canceled }

public sealed record ImageBatchInput(string Path, bool Recursive = false)
{
    /// <summary>Materialized file only; never re-enumerate this path as a folder.
    /// Anchors its relative output path without adding other files from the root.</summary>
    public string? ImportRoot { get; init; }
    /// <summary>
    /// IC-E3: the position of this file in the prepared list (from 0) for the sequence number of a name template. A retry
    /// passes the position of the first run, so the number stays. Null: the position in this batch. Files only.
    /// </summary>
    public int? Ordinal { get; init; }
}

/// <summary>
/// IC-E3 (RH-045): output names from a <see cref="FileNameTemplate"/>; the extension always follows the output format and
/// the collision policy still decides about taken names (its numbering is separate from {Counter}). {Width} and {Height}
/// are allowed only when the size of the result is known before the conversion: without white border trim and automatic
/// crop and with a target size that never downscales. Otherwise the template is refused before the batch (no late names).
/// </summary>
public sealed record ImageOutputNaming
{
    public string Template { get; init; } = FileNameTemplate.Default;
    public int CounterStart { get; init; } = 1;
    public int CounterDigits { get; init; } = 3;
    /// <summary>The date of {Date}, fixed for a batch and its retry; null is the local date when the batch is planned.</summary>
    public DateOnly? Date { get; init; }

    /// <summary>The reason these names cannot be used with <paramref name="settings"/>, or null.</summary>
    public string? Problem(ImageBatchSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!FileNameTemplate.TryParse(Template, out var template, out var problem)) return problem;
        if (CounterStart is < 0 or > 1_000_000) return "Počáteční pořadové číslo musí být 0–1 000 000.";
        if (CounterDigits is < 1 or > FileNameTemplate.MaxDigits) return $"Počet číslic pořadového čísla musí být 1–{FileNameTemplate.MaxDigits}.";
        if (template!.UsesDimensions)
        {
            bool content = settings.Pipeline is { } pipeline
                ? pipeline.Operations.Any(o => o.Enabled && o is WhiteBorderTrimOperation or AutoCropOperation)
                : settings.Conversion.WhiteBorderTrim.Enabled;
            if (content) return "{Width} a {Height} nelze použít: ořez okrajů podle obsahu určí rozměry až při konverzi.";
            if (settings.TargetSize is { AllowDownscale: true })
                return "{Width} a {Height} nelze použít: cílová velikost se zmenšováním určí rozměry až při konverzi.";
        }
        return null;
    }
}

/// <summary>Immutable settings. No streams, native objects or caller-owned collections.</summary>
public sealed record ImageBatchSettings
{
    public ImageConversionOptions Conversion { get; init; } = new();
    /// <summary>
    /// Optional orderable editing steps (IC-B B3). When set, they replace the fixed trim → resize of
    /// <see cref="Conversion"/>, whose resize must then be None and trim disabled. Null keeps the previous behavior.
    /// </summary>
    public ImageEditPipeline? Pipeline { get; init; }
    /// <summary>Optional compression to a maximum file size in the fixed final phase (IC-D, RH-024); null keeps the quality.</summary>
    public ImageTargetSize? TargetSize { get; init; }
    /// <summary>Optional output names from a template (IC-E3, RH-045); null keeps the name of the source.</summary>
    public ImageOutputNaming? Naming { get; init; }
    public BatchOutputMode OutputMode { get; init; } = BatchOutputMode.CommonDirectory;
    public string? OutputDirectory { get; init; }
    public string SubfolderName { get; init; } = "Converted";
    public bool RememberTree { get; init; }
    public bool UsesOutputDirectory => OutputMode is BatchOutputMode.CommonDirectory or BatchOutputMode.PreserveDirectoryTree;

    public static bool ValidSubfolder(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name != name.Trim() ||
            name.EndsWith('.') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
        string stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") &&
            !(stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && "0123456789¹²³".Contains(stem[3]));
    }
    public BatchCollisionPolicy CollisionPolicy { get; init; } = BatchCollisionPolicy.Skip;
    public int Workers { get; init; } = 2;
    public int QueueCapacity { get; init; } = 8;
    public int MaxSources { get; init; } = 20_000;
    public bool ValidateBeforeProcessing { get; init; }
}

public sealed record ImageBatchRequest
{
    public ImmutableArray<ImageBatchInput> Inputs { get; }
    public ImmutableArray<string> ProtectedSources { get; }
    public ImageBatchSettings Settings { get; }
    public ImageBatchRootMap? RootMap { get; init; }
    internal ImageBatchRequest WithPolicy(BatchCollisionPolicy policy) => new(this, Settings with { CollisionPolicy = policy });
    private ImageBatchRequest(ImageBatchRequest other, ImageBatchSettings settings)
    { Inputs = other.Inputs; ProtectedSources = other.ProtectedSources; Settings = settings; RootMap = other.RootMap; }
    public ImageBatchRequest(IEnumerable<ImageBatchInput> inputs, ImageBatchSettings settings) : this(inputs, settings, null) { }
    public ImageBatchRequest(IEnumerable<ImageBatchInput> inputs, ImageBatchSettings settings, IEnumerable<string>? protectedSources)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        Inputs = inputs.Take(100_001).Select(input => input with { Path = Path.GetFullPath(input.Path),
            ImportRoot = input.ImportRoot is null ? null : Path.GetFullPath(input.ImportRoot) }).ToImmutableArray();
        ProtectedSources = (protectedSources ?? []).Take(100_001).Select(Path.GetFullPath).ToImmutableArray();
        // Explicit deep snapshot also documents the boundary for future settings additions.
        Settings = settings with { OutputDirectory = settings.OutputDirectory is null ? null : Path.GetFullPath(settings.OutputDirectory), Conversion = settings.Conversion with
        { Resize = settings.Conversion.Resize with { }, WhiteBorderTrim = settings.Conversion.WhiteBorderTrim with { } } };
    }
}

public sealed record ImageBatchItemResult(int Index, string SourcePath, string RequestedOutputPath,
    BatchItemState State, ConvertedImage? Image, ImageProcessingError? Error)
{
    public int SkippedPages { get; init; }
    public ImmutableArray<string> PageOutputs { get; init; } = [];
}
public sealed record ImageBatchProgress(int Total, int Finished, int Active, int Queued)
{
    public int Completed { get; init; }
    public int Skipped { get; init; }
    public int Failed { get; init; }
    public int Canceled { get; init; }
    public bool Checking { get; init; }
}
public sealed record ImageBatchResult(ImmutableArray<ImageBatchItemResult> Items, int Duplicates,
    bool Canceled, int PeakActive, int PeakQueued, ImageProcessingError? Error = null)
{
    public ImageBatchRootMap? RootMap { get; init; }
}
