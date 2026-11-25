using System.Collections.Immutable;
using System.Threading.Channels;

namespace RadimHub.ImageProcessing;

/// <summary>UI-neutral runner. Hosts must track and await the entire returned task,
/// including planning and cleanup. Cancellation returns an explicit canceled report.</summary>
public sealed class ImageBatchEngine
{
    private readonly ImageProcessor _processor;
    internal BatchTestHooks? TestHooks { get; init; }
    public ImageBatchEngine(ImageProcessor? processor = null) => _processor = processor ?? new();

    public Task<ImageBatchResult> RunAsync(ImageBatchRequest request,
        IProgress<ImageBatchProgress>? progress = null, CancellationToken cancellationToken = default)
        => RunAsync(request, progress, cancellationToken, null);

    /// <summary>When supplied, the callback must approve each existing target before Overwrite can replace it.</summary>
    public async Task<ImageBatchResult> RunAsync(ImageBatchRequest request, IProgress<ImageBatchProgress>? progress,
        CancellationToken cancellationToken, Func<string, CancellationToken, Task<bool>>? confirmOverwrite)
    {
        ArgumentNullException.ThrowIfNull(request);
        BatchPlan plan;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Enumeration, identity and locking are work too; the host's TaskService
            // operation must already be running when it invokes this method.
            plan = await Task.Run(() => BatchPlan.Create(request, cancellationToken, TestHooks?.RemoteLabScope), CancellationToken.None).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return new([], 0, true, 0, 0); }
        catch (Exception e) when (ImageProcessor.Handleable(e))
        { return new([], 0, false, 0, 0, ImageProcessor.Map(e)); }
        using (plan)
        {
            var settings = request.Settings;
            var inspections = new Dictionary<int, ImageProcessingError>();
            if (settings.ValidateBeforeProcessing)
            {
                try
                {
                    // No target directories or files are created by this check.
                    await Task.Run(() => plan.CheckOutputDirectories(cancellationToken), CancellationToken.None).ConfigureAwait(false);
                    foreach (var source in plan.Sources)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        progress?.Report(new(plan.Sources.Count, 0, 0, 0) { Checking = true });
                        var inspection = await _processor.InspectAsync(source.Stream, cancellationToken).ConfigureAwait(false);
                        source.InspectedPageCount = inspection.Image?.FrameCount;
                        if (inspection.Error is { } inspectionError) inspections.Add(source.Index, inspectionError);
                        source.Stream.Position = 0;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                { return new(plan.Sources.Select(s => new ImageBatchItemResult(s.Index, s.Path, s.OutputPath, BatchItemState.Canceled, null, null)).ToImmutableArray(), plan.Duplicates, true, 0, 0) { RootMap = plan.RootMap }; }
                catch (Exception e)
                { return new([], plan.Duplicates, false, 0, 0, ImageProcessor.Handleable(e) ? ImageProcessor.Map(e) : new(ImageErrorCode.Io, "Kontrola dávky selhala; prostředky byly uzavřeny.", e.Message)) { RootMap = plan.RootMap }; }
            }
            var channel = Channel.CreateBounded<PlannedSource>(new BoundedChannelOptions(settings.QueueCapacity)
            { FullMode = BoundedChannelFullMode.Wait, SingleWriter = true, SingleReader = settings.Workers == 1 });
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var results = new ImageBatchItemResult?[plan.Sources.Count];
            int active = 0, peakActive = 0, peakQueued = 0;
            int completed = 0, skipped = 0, failed = 0, canceled = 0;
            object reporting = new();
            void Report()
            {
                lock (reporting)
                {
                    peakActive = Math.Max(peakActive, Volatile.Read(ref active));
                    peakQueued = Math.Max(peakQueued, channel.Reader.Count);
                    // Reporting must remain synchronous and part of the awaited work.
                    progress?.Report(new(plan.Sources.Count, completed + skipped + failed + canceled, Volatile.Read(ref active), channel.Reader.Count)
                    { Completed = completed, Skipped = skipped, Failed = failed, Canceled = canceled });
                }
            }
            async Task Produce()
            {
                try
                {
                    foreach (var item in plan.Sources)
                    { await channel.Writer.WriteAsync(item, stop.Token).ConfigureAwait(false); Report(); }
                }
                catch { await stop.CancelAsync().ConfigureAwait(false); throw; }
                finally { channel.Writer.TryComplete(); }
            }
            async Task Work()
            {
                try
                {
                    await foreach (var item in channel.Reader.ReadAllAsync(stop.Token).ConfigureAwait(false))
                    {
                        stop.Token.ThrowIfCancellationRequested();
                        Interlocked.Increment(ref active);
                        ImageBatchItemResult? result = null;
                        try
                        {
                            Report();
                            result = inspections.TryGetValue(item.Index, out var invalid)
                                ? new ImageBatchItemResult(item.Index, item.Path, item.OutputPath, BatchItemState.Failed, null, invalid)
                                : await Convert(item, plan, settings, stop.Token, confirmOverwrite).ConfigureAwait(false);
                        }
                        finally
                        {
                            lock (reporting)
                            {
                                Interlocked.Decrement(ref active);
                                if (result is not null)
                                {
                                    results[item.Index] = result;
                                    switch (result.State)
                                    {
                                        case BatchItemState.Completed: completed++; break;
                                        case BatchItemState.Skipped: skipped++; break;
                                        case BatchItemState.Failed: failed++; break;
                                        case BatchItemState.Canceled: canceled++; break;
                                    }
                                }
                                Report();
                            }
                        }
                    }
                }
                catch { await stop.CancelAsync().ConfigureAwait(false); throw; }
            }
            // Task.WhenAll never returns while another worker is still in native code.
            Task all = Task.WhenAll(Enumerable.Range(0, settings.Workers).Select(_ => Work()).Append(Produce()));
            ImageProcessingError? error = null;
            try { await all.ConfigureAwait(false); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception e) { error = new(ImageErrorCode.Io, "Dávka selhala; pracovníci byli ukončeni.", e.Message); }
            for (int i = 0; i < results.Length; i++)
                results[i] ??= new(i, plan.Sources[i].Path, plan.Sources[i].OutputPath, BatchItemState.Canceled, null, null);
            try
            {
                progress?.Report(new(plan.Sources.Count, results.Length, 0, 0)
                { Completed = completed, Skipped = skipped, Failed = failed, Canceled = results.Count(r => r!.State == BatchItemState.Canceled) });
            }
            catch (Exception e) { error ??= new(ImageErrorCode.Io, "Reportování průběhu selhalo; pracovníci a fronta již skončili.", e.Message); }
            return new(results.Select(r => r!).ToImmutableArray(), plan.Duplicates, cancellationToken.IsCancellationRequested,
                peakActive, peakQueued, error) { RootMap = plan.RootMap };
        }
    }

    private async Task<ImageBatchItemResult> Convert(PlannedSource item, BatchPlan plan, ImageBatchSettings settings,
        CancellationToken token, Func<string, CancellationToken, Task<bool>>? confirmOverwrite)
    {
        int pages = item.InspectedPageCount ?? 1;
        if (item.InspectedPageCount is null && settings.Conversion.Format != ImageFileFormat.Tiff)
        {
            try
            {
                int signature = item.Stream.ReadByte();
                item.Stream.Position = 0;
                if (signature is 0x49 or 0x4d)
                {
                    var inspection = await _processor.InspectAsync(item.Stream, token).ConfigureAwait(false);
                    item.Stream.Position = 0;
                    if (inspection.Error is { } invalid) return new(item.Index, item.Path, item.OutputPath, BatchItemState.Failed, null, invalid);
                    pages = inspection.Image!.FrameCount;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            { return new(item.Index, item.Path, item.OutputPath, BatchItemState.Canceled, null, null); }
            catch (Exception e) when (ImageProcessor.Handleable(e))
            { return new(item.Index, item.Path, item.OutputPath, BatchItemState.Failed, null, ImageProcessor.Map(e)); }
        }
        if (pages > 1 && settings.Conversion.Format != ImageFileFormat.Tiff)
        {
            var outputs = ImmutableArray.CreateBuilder<string>();
            ImageBatchItemResult? completed = null, skipped = null;
            int skippedCount = 0;
            for (int page = 0; page < pages; page++)
            {
                string name = Path.GetFileNameWithoutExtension(item.OutputPath) + $"-p{page + 1:D3}" + Path.GetExtension(item.OutputPath);
                var target = item with { OutputPath = Path.Combine(Path.GetDirectoryName(item.OutputPath)!, name) };
                item.Stream.Position = 0;
                var result = await ConvertOne(target, plan, settings, page, token, confirmOverwrite).ConfigureAwait(false);
                if (result.State == BatchItemState.Skipped) { skipped ??= result; skippedCount++; continue; }
                if (result.State != BatchItemState.Completed) return result with { PageOutputs = outputs.ToImmutable(), SkippedPages = skippedCount };
                completed ??= result;
                outputs.Add(result.Image!.OutputPath!);
            }
            return (completed ?? skipped!) with { PageOutputs = outputs.ToImmutable(), SkippedPages = skippedCount };
        }
        return await ConvertOne(item, plan, settings, null, token, confirmOverwrite).ConfigureAwait(false);
    }

    private async Task<ImageBatchItemResult> ConvertOne(PlannedSource item, BatchPlan plan, ImageBatchSettings settings, int? page,
        CancellationToken token, Func<string, CancellationToken, Task<bool>>? confirmOverwrite)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var directory = plan.Directories.Pin(Path.GetDirectoryName(item.OutputPath)!, create: true, use: StorageUse.PublishNew);
            using var temporary = new BatchTemporary(directory.Canonical, transactional: false);
            string actualDirectory = Path.GetDirectoryName(WindowsFileSafety.FinalPath(temporary.Stream.SafeFileHandle))!;
            var actualPin = plan.Directories.Pin(actualDirectory, use: StorageUse.PublishNew);
            Validation.Require(directory.Facts.Identity(directory.Handle) == actualPin.Facts.Identity(actualPin.Handle), ImageErrorCode.Io,
                "Cílový adresář byl při vytváření dočasného souboru zaměněn.");
            ImageConversionResult converted;
            if (TestHooks?.Convert is { } convert)
                converted = await convert(item.Stream, temporary.Stream, settings.Conversion, token).ConfigureAwait(false);
            else converted = await _processor.ConvertPageAsync(item.Stream, temporary.Stream, settings.Conversion, page, token).ConfigureAwait(false);
            if (!converted.Succeeded) return new(item.Index, item.Path, item.OutputPath, BatchItemState.Failed, null, converted.Error);
            TestHooks?.BeforeFlush?.Invoke(temporary.Stream);
            await temporary.Stream.FlushAsync(token).ConfigureAwait(false);
            temporary.Stream.Flush(flushToDisk: true);
            TestHooks?.BeforePublish?.Invoke(item.OutputPath);
            string output = await BatchPublication.PublishAsync(temporary, plan, item.OutputPath, settings.CollisionPolicy, token,
                TestHooks, confirmOverwrite).ConfigureAwait(false);
            return new(item.Index, item.Path, item.OutputPath, BatchItemState.Completed, converted.Image! with { OutputPath = output }, null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { return new(item.Index, item.Path, item.OutputPath, BatchItemState.Canceled, null, null); }
        catch (Exception e) when (ImageProcessor.Handleable(e))
        {
            var error = ImageProcessor.Map(e);
            return new(item.Index, item.Path, item.OutputPath, error.Code == ImageErrorCode.Collision ? BatchItemState.Skipped : BatchItemState.Failed, null, error);
        }
    }
}

// Deliberate I/O faults and native boundary gates are available only to the test assembly.
internal sealed class BatchTestHooks
{
    internal Func<Stream, Stream, ImageConversionOptions, CancellationToken, Task<ImageConversionResult>>? Convert { get; init; }
    internal Action<FileStream>? BeforeFlush { get; init; }
    internal Action<string>? BeforePublish { get; init; }
    internal Action<string>? BeforeRename { get; init; }
    internal Action? BeforeCommit { get; init; }
    internal Action? BeforeTransaction { get; init; }
    internal bool SimulateLostRenameReply { get; init; }
    internal int? SimulateRenameError { get; init; }
    internal RemoteLabScope? RemoteLabScope { get; init; }
}
