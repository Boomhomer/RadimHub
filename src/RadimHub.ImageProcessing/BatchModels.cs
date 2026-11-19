using System.Collections.Immutable;

namespace RadimHub.ImageProcessing;

public enum BatchOutputMode { CommonDirectory, ConvertedBesideSource, PreserveDirectoryTree, BesideSource }
public enum BatchCollisionPolicy { Skip, Number, Overwrite }
public enum BatchItemState { Completed, Skipped, Failed, Canceled }

public sealed record ImageBatchInput(string Path, bool Recursive = false)
{
    /// <summary>Materialized file only; never re-enumerate this path as a folder.
    /// Anchors its relative output path without adding other files from the root.</summary>
    public string? ImportRoot { get; init; }
}

/// <summary>Immutable settings. No streams, native objects or caller-owned collections.</summary>
public sealed record ImageBatchSettings
{
    public ImageConversionOptions Conversion { get; init; } = new();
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
