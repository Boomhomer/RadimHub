using RadimHub.FileNaming;
using RadimHub.ImageProcessing;

namespace RadimHub.ImageDownloading;

public enum DownloadState
{
    Waiting, Downloading, Validating, Publishing, Completed, SkippedExisting, ExistingIdentical,
    DuplicateUrl, DuplicateContent, NameConflict, InvalidName, RejectedUrl, UnsupportedFormat,
    InvalidContent, LimitExceeded, NetworkError, FileError, PublicationUncertain, Canceled, Processing, ConversionError, PartiallyPublished
}

public enum DownloadCollision { Skip, Unique, Overwrite, Conflict }
public enum GalleryDuplicatePolicy { Keep, SkipIdentical }

public sealed record DownloadProvenance(string Source, string? Record = null,
    IReadOnlyDictionary<string, string>? Details = null);

public sealed record ImageDownloadRequest(string Id, string Url, ImageIdentifiers Identifiers, string? Supplier = null,
    ImageRole Role = ImageRole.Unspecified, int? GalleryOrdinal = null, DownloadProvenance? Provenance = null)
{
    public string? OutputGroup { get; init; }
    public bool? GroupIncludesMain { get; init; }
    /// <summary>Extra headers of a public picture request. Cookies and authorization are refused.</summary>
    public IReadOnlyDictionary<string, string>? Headers { get; init; }
}

public sealed record DownloadLimits(long MaxImageBytes = 32L << 20, int MaxRequests = 10_000,
    int MaxDimension = 16_384, long MaxPixels = 32_000_000);

public sealed record DownloadProcessingOptions(bool PreserveOriginal = true, ImageConversionOptions? Conversion = null,
    SvgRasterOptions? Svg = null, int? IconSize = null, int? TiffPage = null, bool SplitTiffPages = false);

public sealed record ImageDownloadSettings(int SchemaVersion = 1, DownloadNetworkOptions? Network = null,
    DownloadLimits? Limits = null, ImageNamingOptions? Naming = null, DownloadCollision Collision = DownloadCollision.Conflict,
    GalleryDuplicatePolicy GalleryDuplicates = GalleryDuplicatePolicy.Keep, DownloadProcessingOptions? Processing = null)
{
    public void Validate()
    {
        (Network ?? new()).Validate();
        _ = new ImageNamePlanner(Naming ?? new());
        var limits = Limits ?? new();
        if (SchemaVersion != 1 || !Enum.IsDefined(Collision) || !Enum.IsDefined(GalleryDuplicates) ||
            limits.MaxImageBytes is < 128 or > 64L << 20 ||
            limits.MaxRequests is < 1 or > 20_000 || limits.MaxDimension is < 1 or > 16_384 ||
            limits.MaxPixels is < 1 or > 32_000_000)
            throw new ArgumentOutOfRangeException(nameof(ImageDownloadSettings));
        if (Processing is { PreserveOriginal: false } processing) DownloadImageProcessing.ValidateOptions(processing);
    }
}

public sealed record DownloadDuplicates(string? UrlRequest = null, string? ContentRequest = null, string? GalleryRequest = null,
    bool ExistingIdentical = false, string? OutputRequest = null);

public sealed record DownloadOutput(OriginalImageInformation Image, long Bytes, string Sha256);
public sealed record DownloadPageResult(int Page, DownloadOutput Output, DownloadState State, string? OutputPath, string? Diagnostic);

public sealed record ImageDownloadResult(string RequestId, ImageIdentifiers Identifiers, string? Supplier, ImageRole Role,
    int Ordinal, string DisplayUrl, DownloadState State, PlannedImageName? Name, OriginalImageInformation? Image,
    long? Bytes, string? Sha256, string? OutputPath, int Attempts, TimeSpan Elapsed, DownloadDuplicates Duplicates,
    DownloadProvenance? Provenance, string? Diagnostic)
{
    public bool PublishedOwnFile => State == DownloadState.Completed;
    public DownloadOutput? Output { get; init; }
    public IReadOnlyList<DownloadPageResult>? Pages { get; init; }
}

public sealed record DownloadBatchProgress(int Total, int Finished, int Published, int Skipped, int Failed, int Canceled,
    long TransferredBytes, int ActiveTransfers, int HttpRequests)
{
    public int Started { get; init; }
    public int Originals { get; init; }
    public int Converted { get; init; }
}

public sealed record ImageDownloadProgress(string RequestId, DownloadState State, long Received,
    long? Expected, DownloadBatchProgress Batch);

public sealed record ImageDownloadTimings(TimeSpan Acquisition, TimeSpan Validation, TimeSpan Conversion, TimeSpan Publication);

public sealed record ImageDownloadBatch(IReadOnlyList<ImageDownloadResult> Results, DownloadBatchProgress Summary, TimeSpan Elapsed)
{
    public ImageDownloadTimings? Timings { get; init; }
}

public sealed record ImageDownloadPreview(OriginalImageInformation? Image, long? Bytes, string? Sha256, byte[]? Png, string? Diagnostic);

/// <summary>Optional post-publication processing contract for a future consumer. The download engine preserves originals.</summary>
public interface IDownloadedImageProcessor
{
    Task ProcessAsync(ImageDownloadResult original, CancellationToken cancellation);
}
