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

    public async Task<ImageBatchResult> RunAsync(ImageBatchRequest request,
        IProgress<ImageBatchProgress>? progress = null, CancellationToken cancellationToken = default)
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
            var channel = Channel.CreateBounded<PlannedSource>(new BoundedChannelOptions(settings.QueueCapacity)
            { FullMode = BoundedChannelFullMode.Wait, SingleWriter = true, SingleReader = settings.Workers == 1 });
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var results = new ImageBatchItemResult?[plan.Sources.Count];
            int active = 0, finished = 0, peakActive = 0, peakQueued = 0;
            object reporting = new();
            void Report()
            {
                lock (reporting)
                {
                    peakActive = Math.Max(peakActive, Volatile.Read(ref active));
                    peakQueued = Math.Max(peakQueued, channel.Reader.Count);
                    // Reporting must remain synchronous and part of the awaited work.
                    progress?.Report(new(plan.Sources.Count, Volatile.Read(ref finished), Volatile.Read(ref active), channel.Reader.Count));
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
                        try
                        {
                            Report();
                            results[item.Index] = await Convert(item, plan, settings, stop.Token).ConfigureAwait(false);
                        }
                        finally { Interlocked.Decrement(ref active); Interlocked.Increment(ref finished); Report(); }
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
            return new(results.Select(r => r!).ToImmutableArray(), plan.Duplicates, cancellationToken.IsCancellationRequested,
                peakActive, peakQueued, error);
        }
    }

    private async Task<ImageBatchItemResult> Convert(PlannedSource item, BatchPlan plan, ImageBatchSettings settings, CancellationToken token)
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
            else converted = await _processor.ConvertAsync(item.Stream, temporary.Stream, settings.Conversion, token).ConfigureAwait(false);
            if (!converted.Succeeded) return new(item.Index, item.Path, item.OutputPath, BatchItemState.Failed, null, converted.Error);
            TestHooks?.BeforeFlush?.Invoke(temporary.Stream);
            await temporary.Stream.FlushAsync(token).ConfigureAwait(false);
            temporary.Stream.Flush(flushToDisk: true);
            TestHooks?.BeforePublish?.Invoke(item.OutputPath);
            string output = await BatchPublication.PublishAsync(temporary, plan, item.OutputPath, settings.CollisionPolicy, token, TestHooks).ConfigureAwait(false);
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
