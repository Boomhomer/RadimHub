using System.Collections.Immutable;

namespace RadimHub.ImageProcessing;

public sealed record ImageSourceItem(string Path, string Root, long Bytes,
    ImageInformation? Image, ImageProcessingError? Error)
{
    /// <summary>Physical file, length and last write of the inspected stream; lets a rescan reuse an unchanged inspection.</summary>
    internal ImageSourceStamp? Stamp { get; init; }
    /// <summary>The last write (UTC) of the inspected file, or null for an item that was not inspected by a scan.</summary>
    public DateTime? LastWriteUtc => Stamp?.LastWriteUtc;
}
internal readonly record struct ImageSourceStamp(WindowsFileSafety.Identity File, long Length, DateTime LastWriteUtc);
public sealed record ImageSourceCatalogResult(ImmutableArray<ImageSourceItem> Items, int Duplicates,
    ImageProcessingError? Error = null);
public sealed record ImagePreviewResult(byte[]? Png, ImageProcessingError? Error);

/// <summary>Read-only preparation for a host's tracked operation. Uses the same
/// source identity, directory pins and storage qualification as batch execution.
/// Catalog metadata is a snapshot, never authorization for a later conversion.</summary>
public sealed class ImageSourceCatalog
{
    /// <param name="known">Items of an earlier scan. An item whose open stream still has the same physical identity, length
    /// and last write time keeps its inspection (IC-B F-05); everything else is inspected again. Sources are always opened,
    /// identified, deduplicated and qualified anew, and a batch rechecks every input before conversion.</param>
    public async Task<ImageSourceCatalogResult> ScanAsync(IEnumerable<ImageBatchInput> inputs,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default, ImageBatchSettings? destinations = null,
        IEnumerable<ImageSourceItem>? known = null)
    {
        // Capture caller enumeration before moving to a worker; no filesystem work here.
        var snapshot = inputs.Take(20_001).ToImmutableArray();
        var earlier = new Dictionary<string, ImageSourceItem>(StringComparer.Ordinal);
        foreach (var item in known ?? []) if (item.Stamp is not null && item.Error is null && item.Image is not null) earlier.TryAdd(item.Path, item);
        return await Task.Run<ImageSourceCatalogResult>(async () =>
        {
            try
            {
                Validation.Require(snapshot.Length <= 20_000, ImageErrorCode.ResourceLimit, "Připravený seznam může obsahovat nejvýše 20 000 vstupů.");
                var settings = new ImageBatchSettings
                {
                    OutputMode = destinations?.OutputMode ?? BatchOutputMode.ConvertedBesideSource,
                    OutputDirectory = destinations?.OutputDirectory,
                    SubfolderName = destinations?.SubfolderName ?? "Converted"
                };
                if (settings.UsesOutputDirectory && !Path.IsPathFullyQualified(settings.OutputDirectory ?? ""))
                    settings = settings with { OutputMode = BatchOutputMode.BesideSource };
                var request = new ImageBatchRequest(snapshot, settings);
                using var plan = BatchPlan.Create(request, cancellationToken);
                var items = ImmutableArray.CreateBuilder<ImageSourceItem>(plan.Sources.Count);
                var processor = new ImageProcessor();
                foreach (var source in plan.Sources)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var handle = source.Stream.SafeFileHandle;
                    var stamp = new ImageSourceStamp(WindowsFileSafety.Id(handle), source.Stream.Length, File.GetLastWriteTimeUtc(handle));
                    if (earlier.TryGetValue(source.Path, out var same) && same.Stamp == stamp)
                        items.Add(new(source.Path, source.Root, stamp.Length, same.Image, null) { Stamp = stamp });
                    else
                    {
                        var inspected = await processor.InspectAsync(source.Stream, cancellationToken).ConfigureAwait(false);
                        items.Add(new(source.Path, source.Root, stamp.Length, inspected.Image, inspected.Error) { Stamp = stamp });
                    }
                    progress?.Report(items.Count / (double)Math.Max(1, plan.Sources.Count));
                }
                return new(items.ToImmutable(), plan.Duplicates);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception e) when (ImageProcessor.Handleable(e)) { return new([], 0, ImageProcessor.Map(e)); }
        }, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>One bounded, oriented, color-normalized PNG. No publication and no
    /// alternate decoder/preflight. Cancellation waits for actual native completion.</summary>
    public async Task<ImagePreviewResult> ReadPreviewAsync(string path, CancellationToken cancellationToken = default)
    {
        return await Task.Run<ImagePreviewResult>(async () =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                string input = SafeFiles.FullPath(path);
                Validation.Require(!Directory.Exists(input), ImageErrorCode.InvalidStream, "Náhled vyžaduje soubor, nikoli složku.");
                using var plan = BatchPlan.Create(new([new(input)], new() { OutputMode = BatchOutputMode.ConvertedBesideSource }), cancellationToken);
                using var png = new MemoryStream();
                var processor = new ImageProcessor(new() { MaxOutputBytes = 8 * 1024 * 1024 });
                var result = await processor.ConvertPageAsync(plan.Sources.Single().Stream, png, new()
                {
                    Format = ImageFileFormat.Png,
                    Resize = new() { Mode = ImageResizeMode.Fit, Width = 640, Height = 420 },
                }, 0, cancellationToken).ConfigureAwait(false);
                return result.Succeeded ? new(png.ToArray(), null) : new(null, result.Error);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception e) when (ImageProcessor.Handleable(e)) { return new(null, ImageProcessor.Map(e)); }
        }, CancellationToken.None).ConfigureAwait(false);
    }
}
