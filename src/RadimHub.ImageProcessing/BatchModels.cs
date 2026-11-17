using System.Collections.Immutable;

namespace RadimHub.ImageProcessing;

public enum BatchOutputMode { CommonDirectory, ConvertedBesideSource, PreserveDirectoryTree }
public enum BatchCollisionPolicy { Skip, Number, Overwrite }
public enum BatchItemState { Completed, Skipped, Failed, Canceled }

public sealed record ImageBatchInput(string Path, bool Recursive = false);

/// <summary>Immutable settings. No streams, native objects or caller-owned collections.</summary>
public sealed record ImageBatchSettings
{
    public ImageConversionOptions Conversion { get; init; } = new();
    public BatchOutputMode OutputMode { get; init; } = BatchOutputMode.CommonDirectory;
    public string? OutputDirectory { get; init; }
    public BatchCollisionPolicy CollisionPolicy { get; init; } = BatchCollisionPolicy.Skip;
    public int Workers { get; init; } = 2;
    public int QueueCapacity { get; init; } = 8;
    public int MaxSources { get; init; } = 20_000;
}

public sealed record ImageBatchRequest
{
    public ImmutableArray<ImageBatchInput> Inputs { get; }
    public ImageBatchSettings Settings { get; }
    public ImageBatchRequest(IEnumerable<ImageBatchInput> inputs, ImageBatchSettings settings)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(settings);
        Inputs = inputs.Take(100_001).Select(input => input with { Path = Path.GetFullPath(input.Path) }).ToImmutableArray();
        // Explicit deep snapshot also documents the boundary for future settings additions.
        Settings = settings with { OutputDirectory = settings.OutputDirectory is null ? null : Path.GetFullPath(settings.OutputDirectory), Conversion = settings.Conversion with
        { Resize = settings.Conversion.Resize with { }, WhiteBorderTrim = settings.Conversion.WhiteBorderTrim with { } } };
    }
}

public sealed record ImageBatchItemResult(int Index, string SourcePath, string RequestedOutputPath,
    BatchItemState State, ConvertedImage? Image, ImageProcessingError? Error);
public sealed record ImageBatchProgress(int Total, int Finished, int Active, int Queued);
public sealed record ImageBatchResult(ImmutableArray<ImageBatchItemResult> Items, int Duplicates,
    bool Canceled, int PeakActive, int PeakQueued, ImageProcessingError? Error = null);
