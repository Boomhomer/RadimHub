using System.Collections.ObjectModel;
using System.Diagnostics;
using RadimHub.FileNaming;
using RadimHub.ImageProcessing;

namespace RadimHub.ImageDownloading;

/// <summary>Owns a pooled HTTP client. Supports one active batch per instance.</summary>
public sealed class ImageDownloadEngine : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly DownloadNetwork _network;
    private readonly ImageDownloadSettings _settings;
    private Task? _active;
    private Task? _closing;
    internal long SharedStageLimit { get; init; } = 256L << 20;

    public ImageDownloadEngine(ImageDownloadSettings? settings = null) : this(settings ?? new(), null) { }

    internal ImageDownloadEngine(ImageDownloadSettings settings, HttpMessageHandler? testHandler)
    {
        settings.Validate();
        _settings = settings;
        _network = new(settings.Network ?? new(), testHandler);
    }

    public Task<ImageDownloadBatch> DownloadAsync(IEnumerable<ImageDownloadRequest> requests, string outputRoot,
        IProgress<ImageDownloadProgress>? progress = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputRoot);
        var limits = _settings.Limits ?? new();
        long metadata = 0;
        var snapshot = requests.Take(limits.MaxRequests + 1).Select(request => Snapshot(request, ref metadata)).ToArray();
        if (snapshot.Length > limits.MaxRequests) throw new ArgumentException("RequestCountBudget", nameof(requests));
        if (snapshot.Any(request => request.Id.Length > 256 || string.IsNullOrWhiteSpace(request.Id)) ||
            snapshot.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != snapshot.Length)
            throw new ArgumentException("RequestIdsMustBeUnique", nameof(requests));
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closing != null, this);
            if (_active is { IsCompleted: false }) throw new InvalidOperationException("BatchAlreadyActive");
            var linked = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token, cancellation);
            var active = Task.Run(async () =>
            {
                using (linked)
                using (var batch = new DownloadRun(snapshot, _settings, _network, progress, SharedStageLimit))
                    return await batch.RunAsync(outputRoot, linked.Token).ConfigureAwait(false);
            });
            _active = active;
            return active;
        }
    }

    public Task<ImageDownloadPreview> PreviewAsync(string url, CancellationToken cancellation = default)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closing != null, this);
            if (_active is { IsCompleted: false }) throw new InvalidOperationException("BatchAlreadyActive");
            var linked = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token, cancellation);
            var active = Task.Run(async () =>
            {
                using (linked) return await ImagePreview.RetrieveAsync(_network, _settings, url, linked.Token).ConfigureAwait(false);
            });
            _active = active;
            return active;
        }
    }

    public static string? CheckOutputDirectory(string path) => DownloadPublication.CheckDirectory(path);

    public static string OutputExtension(DownloadProcessingOptions options) => options.PreserveOriginal ? "" :
        DownloadRun.Extension(options.IconSize != null ? OriginalImageFormat.Ico : Enum.Parse<OriginalImageFormat>(options.Conversion!.Format.ToString()));

    private static ImageDownloadRequest Snapshot(ImageDownloadRequest request, ref long metadata)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Identifiers);
        ArgumentNullException.ThrowIfNull(request.Id);
        var provenance = request.Provenance;
        var identifiers = request.Identifiers;
        var custom = Freeze(identifiers.Custom, ref metadata);
        var details = Freeze(provenance?.Details, ref metadata);
        foreach (string? value in new[] { request.Id, request.Url, request.Supplier, identifiers.ProductId, identifiers.Ean,
            identifiers.Pn, identifiers.Sku, identifiers.InternalId, provenance?.Source, provenance?.Record, request.OutputGroup }) metadata += value?.Length ?? 0;
        if (metadata > 16L << 20) throw new ArgumentException("BatchMetadataBudget");
        return request with
        {
            Identifiers = identifiers with { Custom = custom },
            Provenance = provenance == null ? null : provenance with { Details = details }
        };

        static IReadOnlyDictionary<string, string>? Freeze(IReadOnlyDictionary<string, string>? values, ref long size)
        {
            if (values == null) return null;
            if (values.Count > 64 || values.Any(pair => pair.Key.Length > 128 || pair.Value.Length > 2048))
                throw new ArgumentException("RequestMetadataBudget");
            size += values.Sum(pair => (long)pair.Key.Length + pair.Value.Length);
            return new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(values, StringComparer.Ordinal));
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (_gate) return new(_closing ??= CloseAsync(_active));
    }

    private async Task CloseAsync(Task? active)
    {
        try
        {
            await _shutdown.CancelAsync().ConfigureAwait(false);
            if (active != null) await active.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
        finally { _network.Dispose(); _shutdown.Dispose(); }
    }
}

internal sealed class DownloadRun(ImageDownloadRequest[] requests, ImageDownloadSettings settings, DownloadNetwork network,
    IProgress<ImageDownloadProgress>? progress, long sharedStageLimit) : IDisposable
{
    private readonly DownloadNetworkOptions _networkOptions = settings.Network ?? new();
    private readonly ImageProcessingLimits _limits = new()
    {
        MaxInputBytes = (settings.Limits ?? new()).MaxImageBytes,
        MaxDimension = (settings.Limits ?? new()).MaxDimension,
        MaxPixels = (settings.Limits ?? new()).MaxPixels
    };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly ImageDownloadResult?[] _results = new ImageDownloadResult?[requests.Length];
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> _hosts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Item> _contents = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Item> _outputs = new(StringComparer.Ordinal);
    private readonly Dictionary<(Product Product, string Hash), ImageDownloadResult> _galleries = [];
    private long _transferred;
    private long _acquisitionTicks, _validationTicks, _conversionTicks, _publicationTicks;
    private int _finished, _published, _skipped, _failed, _canceled, _activity, _http;
    private int _started, _originals, _converted;

    private sealed record Product(string? Supplier, string? Id, string? Ean, string? Pn, string? Sku, string? InternalId, string? Custom);
    private sealed record Item(int Index, ImageDownloadRequest Request, Product Product, int Ordinal, PlannedImageName? Name, Uri? Uri);
    private sealed record Job(Uri Uri, List<Item> Items);

    private sealed class Downloaded : IDisposable
    {
        internal BatchTemporary? Temp;
        internal Transfer? Transfer;
        internal OriginalImageInformation? Image;
        internal DownloadOutput? Output;
        internal DownloadImageProcessing.StagedPage[]? Pages;
        internal string? PageSetHash;
        internal int Attempts;
        internal TimeSpan Elapsed;
        internal DownloadState Error;
        internal string? Diagnostic;
        public void Dispose() => Temp?.Dispose();
    }

    internal async Task<ImageDownloadBatch> RunAsync(string root, CancellationToken token)
    {
        var jobs = Plan(token);
        if (jobs.Count > 0)
        {
            DownloadPublication? publication = null;
            try { if (!token.IsCancellationRequested) publication = new(root); }
            catch (Exception error) when (FileFailure(error))
            {
                foreach (var item in jobs.SelectMany(j => j.Items)) Finish(item, DownloadState.FileError, DescribeFile(error));
            }
            using (publication)
            {
                if (publication != null) await ProcessAsync(jobs, publication, token).ConfigureAwait(false);
            }
        }
        foreach (var item in jobs.SelectMany(j => j.Items).Where(item => _results[item.Index] == null))
            Finish(item, DownloadState.Canceled, "BatchCanceled");
        return new(Array.AsReadOnly(_results.Select(item => item!).ToArray()), Summary(), _clock.Elapsed)
        { Timings = new(TimeSpan.FromTicks(_acquisitionTicks), TimeSpan.FromTicks(_validationTicks),
            TimeSpan.FromTicks(_conversionTicks), TimeSpan.FromTicks(_publicationTicks)) };
    }

    private async Task ProcessAsync(List<Job> jobs, DownloadPublication publication, CancellationToken token)
    {
        var order = jobs.SelectMany(job => job.Items.Select(item => (Job: job, Item: item)));
        if (settings.GalleryDuplicates == GalleryDuplicatePolicy.SkipIdentical)
        {
            var products = order.OrderBy(entry => entry.Item.Index).ToLookup(entry => entry.Item.Product);
            order = products.SelectMany(product => product.OrderBy(entry => entry.Item.Request.Role switch
                { ImageRole.Main => 0, ImageRole.Gallery => 1, _ => 2 })
                .ThenBy(entry => entry.Item.Ordinal).ThenBy(entry => entry.Item.Index));
        }
        var ordered = order.ToArray();
        var processor = new ImageProcessor(_limits);
        var remaining = jobs.ToDictionary(job => job, job => job.Items.Count);
        var available = new Dictionary<Job, Downloaded>();
        int next = 0;
        long retained = 0;
        try
        {
            foreach (var wave in ordered.Select(entry => entry.Job).Distinct().Chunk(_networkOptions.Workers))
            {
                if (token.IsCancellationRequested) break;
                var files = new Downloaded?[wave.Length];
                try
                {
                    await Task.WhenAll(wave.Select((job, index) => FetchAndStore(job, index))).ConfigureAwait(false);
                    for (int i = 0; i < wave.Length; i++)
                    {
                        var job = wave[i];
                        var download = files[i]!;
                        files[i] = null;
                        if (download.Error != DownloadState.Waiting) Release(job, download);
                        available.Add(job, download);
                        retained += download.Temp?.Stream.Length ?? 0;
                        while (next < ordered.Length && available.TryGetValue(ordered[next].Job, out var ready))
                        {
                            var entry = ordered[next++];
                            await PublishAsync(entry.Job, entry.Item, ready, publication, token).ConfigureAwait(false);
                            if (--remaining[entry.Job] != 0) continue;
                            retained -= ready.Temp?.Stream.Length ?? 0;
                            available.Remove(entry.Job);
                            Release(entry.Job, ready);
                        }
                        if (retained > sharedStageLimit && download.Temp != null)
                        {
                            retained -= download.Temp.Stream.Length;
                            Release(job, download);
                            download.Image = null;
                            download.Error = DownloadState.LimitExceeded;
                            download.Diagnostic = "SharedStageBudget";
                        }
                    }

                    async Task FetchAndStore(Job job, int index) => files[index] =
                        await FetchAsync(job, publication, processor, token).ConfigureAwait(false);
                }
                finally
                {
                    for (int i = 0; i < files.Length; i++)
                        if (files[i] is { } file) Release(wave[i], file);
                }
            }
        }
        finally
        {
            foreach (var (job, download) in available) Release(job, download);
        }
    }

    private void Release(Job job, Downloaded download)
    {
        try { download.Dispose(); }
        catch (IOException error)
        {
            string notice = "StagingCleanup: " + DescribeFile(error);
            foreach (var item in job.Items)
                if (_results[item.Index] is { } result)
                    _results[item.Index] = result with { Diagnostic = result.Diagnostic == null ? notice : result.Diagnostic + " · " + notice };
            download.Diagnostic = download.Diagnostic == null ? notice : download.Diagnostic + " · " + notice;
        }
        finally { download.Temp = null; }
    }

    private List<Job> Plan(CancellationToken token)
    {
        Product ProductOf(ImageDownloadRequest item)
        {
            if (!string.IsNullOrWhiteSpace(item.OutputGroup)) return new(null, "explicit:" + item.OutputGroup, null, null, null, null, null);
            var id = item.Identifiers;
            if (!string.IsNullOrWhiteSpace(id.ProductId)) return new(item.Supplier, id.ProductId, null, null, null, null, null);
            bool explicitIdentifiers = new[] { id.Ean, id.Pn, id.Sku, id.InternalId }.Any(value => !string.IsNullOrWhiteSpace(value));
            string? custom = explicitIdentifiers ? null : id.Custom is { Count: > 0 } ?
                System.Text.Json.JsonSerializer.Serialize(id.Custom.OrderBy(pair => pair.Key, StringComparer.Ordinal)) : item.Id;
            return new(item.Supplier, null, id.Ean, id.Pn, id.Sku, id.InternalId, custom);
        }
        var products = requests.Select(ProductOf).ToArray();
        var groups = requests.Select((request, index) => (request, index)).ToLookup(pair => products[pair.index]);
        var hasMain = groups.ToDictionary(group => group.Key, group => group.Any(pair => pair.request.Role == ImageRole.Main));
        var used = groups.ToDictionary(group => group.Key, group => group.Where(pair => pair.request.Role != ImageRole.Main &&
            pair.request.GalleryOrdinal is >= 1 and <= 100_000).Select(pair => pair.request.GalleryOrdinal!.Value).ToHashSet());
        var next = new Dictionary<Product, int>();
        var planner = new ImageNamePlanner(settings.Naming ?? new());
        var keyed = new Dictionary<string, Job>(StringComparer.Ordinal);
        var jobs = new List<Job>();
        for (int index = 0; index < requests.Length; index++)
        {
            var request = requests[index];
            var product = products[index];
            int ordinal = request.GalleryOrdinal ?? 1;
            if (request.GalleryOrdinal == null && request.Role != ImageRole.Main)
            {
                ordinal = next.GetValueOrDefault(product, 1);
                while (used[product].Contains(ordinal)) ordinal++;
                next[product] = ordinal + 1;
            }
            var item = new Item(index, request, product, ordinal, null, null);
            Report(item, DownloadState.Waiting);
            if (token.IsCancellationRequested) { Finish(item, DownloadState.Canceled, "BatchCanceled"); continue; }
            try
            {
                item = item with { Uri = DownloadNetwork.Target(request.Url, _networkOptions.AllowPublicHttp) };
                item = item with { Name = planner.Plan(request.Identifiers, request.Supplier, request.Role, ordinal, request.GroupIncludesMain ?? hasMain[product]) };
            }
            catch (DownloadFailure error) { Finish(item, DownloadState.RejectedUrl, error.Message); continue; }
            catch (ArgumentException error) { Finish(item, DownloadState.InvalidName, error.Message); continue; }
            if (!keyed.TryGetValue(request.Url, out var job))
            {
                job = new(item.Uri, []);
                keyed.Add(request.Url, job);
                jobs.Add(job);
            }
            job.Items.Add(item);
        }
        return jobs;
    }

    private async Task<Downloaded> FetchAsync(Job job, DownloadPublication publication, ImageProcessor processor, CancellationToken token)
    {
        var outcome = new Downloaded();
        var watch = Stopwatch.StartNew();
        var stage = Stopwatch.StartNew();
        long bytes = 0;
        long lastUpdate = 0;
        bool conversion = false;
        try
        {
            token.ThrowIfCancellationRequested();
            Interlocked.Add(ref _started, job.Items.Count);
            outcome.Temp = publication.Stage();
            outcome.Transfer = await network.FetchAsync(job.Uri, outcome.Temp.Stream, _limits.MaxInputBytes,
                host => _hosts.GetOrAdd(host, _ => new(_networkOptions.PerHost, _networkOptions.PerHost)),
                attempt =>
                {
                    outcome.Attempts = attempt;
                    bytes = lastUpdate = 0;
                    foreach (var item in job.Items) Report(item, DownloadState.Downloading);
                }, (received, expected) =>
                {
                    Interlocked.Add(ref _transferred, received);
                    bytes += received;
                    if (watch.ElapsedMilliseconds - lastUpdate >= 100)
                    {
                        lastUpdate = watch.ElapsedMilliseconds;
                        Report(job.Items[0], DownloadState.Downloading, bytes, expected);
                    }
                }, delta =>
                {
                    Interlocked.Add(ref _activity, delta);
                    if (delta > 0) Interlocked.Increment(ref _http);
                }, token, message => DownloadNetwork.Apply(message, job.Items[0].Request.Headers)).ConfigureAwait(false);
            Interlocked.Add(ref _acquisitionTicks, stage.Elapsed.Ticks);
            stage.Restart();
            foreach (var item in job.Items) Report(item, DownloadState.Validating, outcome.Transfer.Value.Bytes);
            await outcome.Temp.Stream.FlushAsync(token).ConfigureAwait(false);
            outcome.Image = await DownloadImageProcessing.InspectAsync(outcome.Temp.Stream, processor, _limits, token).ConfigureAwait(false);
            Interlocked.Add(ref _validationTicks, stage.Elapsed.Ticks);
            Interlocked.Add(ref _originals, job.Items.Count);
            if (settings.Processing is { PreserveOriginal: false } processing)
            {
                conversion = true;
                stage.Restart();
                foreach (var item in job.Items) Report(item, DownloadState.Processing, outcome.Transfer.Value.Bytes);
                var encoded = publication.Stage();
                try
                {
                    if (processing.SplitTiffPages && outcome.Image is { Format: OriginalImageFormat.Tiff, Frames: > 1 })
                    {
                        outcome.Pages = await DownloadImageProcessing.ConvertPagesAsync(outcome.Temp.Stream, encoded.Stream,
                            outcome.Image, processing, _limits, token).ConfigureAwait(false);
                        outcome.Output = outcome.Pages[0].Output;
                        outcome.PageSetHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                            System.Text.Encoding.ASCII.GetBytes(string.Concat(outcome.Pages.Select(page => page.Output.Sha256)))));
                    }
                    else outcome.Output = await DownloadImageProcessing.ConvertAsync(outcome.Temp.Stream, encoded.Stream,
                        outcome.Image, processing, _limits, token).ConfigureAwait(false);
                    Release(job, outcome);
                    outcome.Temp = encoded;
                    Interlocked.Add(ref _converted, job.Items.Count);
                }
                catch { encoded.Dispose(); throw; }
                finally { Interlocked.Add(ref _conversionTicks, stage.Elapsed.Ticks); }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { outcome.Error = DownloadState.Canceled; outcome.Diagnostic = "BatchCanceled"; }
        catch (Exception error) when (conversion && (error is DownloadFailure || ImageProcessor.Handleable(error)))
        { outcome.Error = DownloadState.ConversionError; outcome.Diagnostic = error is DownloadFailure or ArgumentException ? error.Message : ImageProcessor.Map(error).Message; }
        catch (DownloadFailure error)
        {
            outcome.Error = error.Kind switch
            {
                Failure.Url => DownloadState.RejectedUrl, Failure.ByteLimit => DownloadState.LimitExceeded,
                Failure.Format => DownloadState.UnsupportedFormat, Failure.Invalid => DownloadState.InvalidContent,
                _ => DownloadState.NetworkError
            };
            outcome.Diagnostic = error.Message;
        }
        catch (Exception error) when (FileFailure(error))
        { outcome.Error = DownloadState.FileError; outcome.Diagnostic = DescribeFile(error); }
        catch { outcome.Dispose(); throw; }
        finally { outcome.Elapsed = watch.Elapsed; }
        return outcome;
    }

    private async Task PublishAsync(Job job, Item item, Downloaded data, DownloadPublication publication, CancellationToken token)
    {
        var first = job.Items[0];
            var duplicates = new DownloadDuplicates(item == first ? null : first.Request.Id);
            if (data.Error != DownloadState.Waiting || data.Image == null || data.Transfer is not { } transfer)
            {
                Finish(item, data.Error, data.Diagnostic, data: data, duplicates: duplicates);
                return;
            }
            if (token.IsCancellationRequested)
            {
                Finish(item, DownloadState.Canceled, "BatchCanceled", data: data, duplicates: duplicates);
                return;
            }
            if (!_contents.TryAdd(transfer.Sha256, item)) duplicates = duplicates with { ContentRequest = _contents[transfer.Sha256].Request.Id };
            Transfer published = data.Output is { } output ? new(output.Bytes, output.Sha256) : transfer;
            string fingerprint = data.PageSetHash ?? published.Sha256;
            if (data.Output != null && !_outputs.TryAdd(fingerprint, item))
                duplicates = duplicates with { OutputRequest = _outputs[fingerprint].Request.Id };
            var gallery = (item.Product, fingerprint);
            bool galleryDedup = settings.GalleryDuplicates == GalleryDuplicatePolicy.SkipIdentical && item.Request.Role != ImageRole.Unspecified;
            if (galleryDedup && item.Request.Role == ImageRole.Gallery && _galleries.TryGetValue(gallery, out var original))
            {
                Finish(item, duplicates.UrlRequest != null ? DownloadState.DuplicateUrl : DownloadState.DuplicateContent, "IdenticalGalleryContent",
                    original.OutputPath, data, duplicates with { GalleryRequest = original.RequestId }, pages: original.Pages);
                return;
            }
            var watch = Stopwatch.StartNew();
            try
            {
                Report(item, DownloadState.Publishing, transfer.Bytes);
                var result = data.Pages != null ? await PublishPagesAsync(item, data, duplicates, publication, watch, token).ConfigureAwait(false) :
                    await PublishSingleAsync().ConfigureAwait(false);
                if (galleryDedup && result.State is DownloadState.Completed or DownloadState.ExistingIdentical)
                    _galleries.TryAdd(gallery, result);

                async Task<ImageDownloadResult> PublishSingleAsync()
                {
                    var saved = await publication.PublishAsync(data.Temp!.Stream,
                        item.Name!.RelativePath(Extension(data.Output?.Image.Format ?? data.Image.Format)), published,
                        settings.Collision, token).ConfigureAwait(false);
                    return Finish(item, saved.State, saved.Diagnostic, saved.Path, data,
                        duplicates with { ExistingIdentical = saved.State == DownloadState.ExistingIdentical }, watch.Elapsed);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            { Finish(item, DownloadState.Canceled, "BatchCanceled", data: data, duplicates: duplicates, publication: watch.Elapsed); }
            catch (Exception error) when (FileFailure(error))
            { Finish(item, DownloadState.FileError, DescribeFile(error), data: data, duplicates: duplicates, publication: watch.Elapsed); }
            finally { Interlocked.Add(ref _publicationTicks, watch.Elapsed.Ticks); }
    }

    private async Task<ImageDownloadResult> PublishPagesAsync(Item item, Downloaded data, DownloadDuplicates duplicates,
        DownloadPublication publication, Stopwatch clock, CancellationToken token)
    {
        var result = new List<DownloadPageResult>(data.Pages!.Length);
        foreach (var page in data.Pages)
        {
            var name = item.Name! with { Stem = item.Name!.Stem + "_p" + page.Page.ToString("D3", System.Globalization.CultureInfo.InvariantCulture) };
            string relative = name.RelativePath(Extension(page.Output.Image.Format));
            try
            {
                using var content = new WindowStream(data.Temp!.Stream, page.Offset, page.Output.Bytes, token);
                var saved = await publication.PublishAsync(content, relative, new(page.Output.Bytes, page.Output.Sha256),
                    settings.Collision, token).ConfigureAwait(false);
                result.Add(new(page.Page, page.Output, saved.State, saved.Path, saved.Diagnostic));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            { result.Add(new(page.Page, page.Output, DownloadState.Canceled, null, "BatchCanceled")); }
            catch (Exception error) when (FileFailure(error))
            { result.Add(new(page.Page, page.Output, DownloadState.FileError, null, DescribeFile(error))); }
        }
        var success = result.Where(page => page.State is DownloadState.Completed or DownloadState.ExistingIdentical).ToArray();
        var primary = success.FirstOrDefault() ?? result[0];
        DownloadState state = success.Length == result.Count ? success.Any(page => page.State == DownloadState.Completed) ?
            DownloadState.Completed : DownloadState.ExistingIdentical : success.Length == 0 ? primary.State : DownloadState.PartiallyPublished;
        data.Output = primary.Output;
        return Finish(item, state, success.Length == result.Count ? null : $"TIFF: publikováno nebo potvrzeno {success.Length}/{result.Count} stran.",
            primary.OutputPath, data, duplicates with { ExistingIdentical = state == DownloadState.ExistingIdentical }, clock.Elapsed, result.AsReadOnly());
    }

    private void Report(Item item, DownloadState state, long received = 0, long? expected = null) =>
        progress?.Report(new(item.Request.Id, state, received, expected, Summary()));

    private ImageDownloadResult Finish(Item item, DownloadState state, string? diagnostic, string? path = null,
        Downloaded? data = null, DownloadDuplicates? duplicates = null, TimeSpan publication = default, IReadOnlyList<DownloadPageResult>? pages = null)
    {
        var result = new ImageDownloadResult(item.Request.Id, item.Request.Identifiers, item.Request.Supplier, item.Request.Role,
            item.Ordinal, DownloadNetwork.Display(item.Uri), state, item.Name, data?.Image, data?.Transfer?.Bytes, data?.Transfer?.Sha256, path,
            data?.Attempts ?? 0, (data?.Elapsed ?? TimeSpan.Zero) + publication, duplicates ?? new(), item.Request.Provenance, diagnostic)
        {
            Output = data?.Output ?? (settings.Processing?.PreserveOriginal != false && data?.Image is { } image && data.Transfer is { } original ? new(image, original.Bytes, original.Sha256) : null),
            Pages = pages
        };
        _results[item.Index] = result;
        _finished++;
        switch (state)
        {
            case DownloadState.Completed: _published++; break;
            case DownloadState.Canceled: _canceled++; break;
            case DownloadState.ExistingIdentical or DownloadState.SkippedExisting or DownloadState.DuplicateUrl or DownloadState.DuplicateContent:
                _skipped++; break;
            default: _failed++; break;
        }
        Report(item, state, data?.Transfer?.Bytes ?? 0);
        return result;
    }

    private DownloadBatchProgress Summary() => new(requests.Length, _finished, _published, _skipped, _failed, _canceled,
        Interlocked.Read(ref _transferred), Volatile.Read(ref _activity), Volatile.Read(ref _http))
    { Started = Volatile.Read(ref _started), Originals = Volatile.Read(ref _originals), Converted = Volatile.Read(ref _converted) };

    private static bool FileFailure(Exception error) => error is IOException or UnauthorizedAccessException or
        ProcessingFailure or ArgumentException or NotSupportedException;

    private static string DescribeFile(Exception error) => error is ProcessingFailure image ?
        image.Error.Code + ": " + image.Error.Message : error.GetType().Name + " (" + error.HResult.ToString("X8") + ")";

    internal static string Extension(OriginalImageFormat format) => format switch
    {
        OriginalImageFormat.Jpeg => ".jpg", OriginalImageFormat.Tiff => ".tif", OriginalImageFormat.Heif => ".heic",
        _ => "." + format.ToString().ToLowerInvariant()
    };

    public void Dispose() { foreach (var gate in _hosts.Values) gate.Dispose(); }
}
