using System.Collections.Immutable;

namespace RadimHub.ImageProcessing;

/// <summary>What a batch would do with one input according to its preview (IC-E4, RH-042).</summary>
public enum BatchPreviewOutcome
{
    /// <summary>Converted to the requested name.</summary>
    Convert,
    /// <summary>Converted to a new numbered name because the requested one is taken.</summary>
    Number,
    /// <summary>The existing file would be replaced (only an explicit unattended authorization does so).</summary>
    Overwrite,
    /// <summary>The user decides the conflict before the conversion.</summary>
    Ask,
    /// <summary>Not converted: the collision policy skips it.</summary>
    Skip,
    /// <summary>Not converted: the input or its settings fail already now.</summary>
    Fail
}

/// <summary>
/// One input of a batch preview. Values that only the conversion determines (the size after a trim by content or a
/// downscale for a file size, the size of the file) are null with <see cref="SizeNote"/> saying why.
/// </summary>
public sealed record ImageBatchPreviewItem(int Index, string SourcePath, string RequestedOutputPath, BatchPreviewOutcome Outcome)
{
    /// <summary>The output path the batch would plan now; null when nothing would be written.</summary>
    public string? PlannedOutputPath { get; init; }
    public BatchConflictKind? Conflict { get; init; }
    public ImageFileFormat Format { get; init; }
    public ImageInformation? Source { get; init; }
    public int? PredictedWidth { get; init; }
    public int? PredictedHeight { get; init; }
    public string? SizeNote { get; init; }
    public int? Pages { get; init; }
    /// <summary>Why the input is skipped or fails, or a warning about it.</summary>
    public ImageProcessingError? Problem { get; init; }
}

/// <summary>
/// A batch preview: the plan of the batch engine for the current disk without any conversion, file, folder or reservation.
/// It authorizes nothing: the batch plans again and decides by the disk at that time.
/// </summary>
public sealed record ImageBatchPreview(ImmutableArray<ImageBatchPreviewItem> Items, int Duplicates, ImageProcessingError? Error = null)
{
    public BatchCollisionPolicy Policy { get; init; }
    public int Count(BatchPreviewOutcome outcome) => Items.Count(i => i.Outcome == outcome);
}
