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
        => RunCoreAsync(request, progress, cancellationToken, null);

    /// <summary>
    /// Compatibility entry: with Overwrite, the callback approves each existing target before it is replaced (the request
    /// runs as <see cref="BatchCollisionPolicy.Ask"/>). Other conflicts are numbered, sources are never replaced.
    /// </summary>
    public Task<ImageBatchResult> RunAsync(ImageBatchRequest request, IProgress<ImageBatchProgress>? progress,
        CancellationToken cancellationToken, Func<string, CancellationToken, Task<bool>>? confirmOverwrite)
        => RunCoreAsync(request, progress, cancellationToken,
            confirmOverwrite is not null && request?.Settings.CollisionPolicy == BatchCollisionPolicy.Overwrite ? new ConfirmResolver(confirmOverwrite) : null);

    /// <summary>
    /// Runs a batch with interactive collision decisions. All conflicts found while planning are passed to the resolver in
    /// one call before any conversion; a conflict that appears later is asked separately. The resolver is never called while
    /// a publication lock is held. <see cref="BatchCollisionPolicy.Ask"/> requires a resolver.
    /// </summary>
    public Task<ImageBatchResult> RunAsync(ImageBatchRequest request, IBatchConflictResolver? resolver,
        IProgress<ImageBatchProgress>? progress = null, CancellationToken cancellationToken = default)
        => RunCoreAsync(request, progress, cancellationToken, resolver);

    /// <summary>
    /// IC-E4 (RH-042): the plan of a batch for the current disk without converting anything. The same planning as
    /// <see cref="RunAsync(ImageBatchRequest, IProgress{ImageBatchProgress}?, CancellationToken)"/> (sources, validation,
    /// inspection, names, collisions and their resolution by the policy) runs without creating a file or folder and without
    /// reserving a name. For <see cref="BatchCollisionPolicy.Ask"/> the conflicts are reported as questions. The preview
    /// authorizes nothing; the batch plans again. Cancellation throws <see cref="OperationCanceledException"/>.
    /// </summary>
    public async Task<ImageBatchPreview> PreviewAsync(ImageBatchRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var settings = request.Settings;
        var policy = settings.CollisionPolicy;
        cancellationToken.ThrowIfCancellationRequested();
        BatchPlan plan;
        try { plan = await Task.Run(() => BatchPlan.Create(request, cancellationToken, TestHooks?.RemoteLabScope, _processor.Limits), CancellationToken.None).ConfigureAwait(false); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception e) when (ImageProcessor.Handleable(e)) { return new([], 0, ImageProcessor.Map(e)) { Policy = policy }; }
        using (plan)
        {
            try
            {
                await Task.Run(() => plan.CheckOutputDirectories(cancellationToken), CancellationToken.None).ConfigureAwait(false);
                var inspected = new Dictionary<int, ImageInformation>();
                var invalid = new Dictionary<int, ImageProcessingError>();
                foreach (var source in plan.Sources)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var inspection = await _processor.InspectAsync(source.Stream, cancellationToken).ConfigureAwait(false);
                    source.InspectedPageCount = inspection.Image?.FrameCount;
                    if (inspection.Image is { } information) inspected.Add(source.Index, information);
                    if (inspection.Error is { } error) invalid.Add(source.Index, error);
                    source.Stream.Position = 0;
                }
                plan.NameByDimensions(inspected, _processor, settings);
                var asked = new Dictionary<int, BatchConflictKind>();
                if (policy == BatchCollisionPolicy.Ask)
                    foreach (var candidate in await Task.Run(() => OutputPlanner.FindConflicts(plan, cancellationToken), CancellationToken.None).ConfigureAwait(false))
                        if (!invalid.ContainsKey(candidate.Source.Index)) asked.TryAdd(candidate.Source.Index, candidate.Kind);
                var observed = new Dictionary<int, BatchConflictKind>();
                await Task.Run(() => OutputPlanner.Assign(plan, policy, new Dictionary<int, (BatchConflictChoice, StorageIdentity?)>(), cancellationToken,
                    reserve: false, observed), CancellationToken.None).ConfigureAwait(false);
                var items = plan.Sources.Select(source => PreviewItem(source, settings, inspected.GetValueOrDefault(source.Index),
                    invalid.GetValueOrDefault(source.Index), asked, observed)).ToImmutableArray();
                return new(items, plan.Duplicates) { Policy = policy };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception e) when (ImageProcessor.Handleable(e))
            { return new([], plan.Duplicates, ImageProcessor.Map(e)) { Policy = policy }; }
        }
    }

    private ImageBatchPreviewItem PreviewItem(PlannedSource source, ImageBatchSettings settings, ImageInformation? information,
        ImageProcessingError? invalid, IReadOnlyDictionary<int, BatchConflictKind> asked, IReadOnlyDictionary<int, BatchConflictKind> observed)
    {
        var item = new ImageBatchPreviewItem(source.Index, source.Path, source.Requested, BatchPreviewOutcome.Convert)
        {
            Format = settings.Conversion.Format, Source = information, Pages = source.InspectedPageCount is > 1 ? source.InspectedPageCount : null,
            Conflict = asked.TryGetValue(source.Index, out var question) ? question : observed.TryGetValue(source.Index, out var kind) ? kind : null
        };
        if (invalid is not null) return item with { Outcome = BatchPreviewOutcome.Fail, Problem = invalid };
        if (source.Decision.Settled is { } settled)
            return item with { Outcome = settled.State == BatchItemState.Failed ? BatchPreviewOutcome.Fail : BatchPreviewOutcome.Skip, Problem = settled.Error };
        if (information is not null)
        {
            bool content = settings.Pipeline is { } pipeline
                ? pipeline.Operations.Any(o => o.Enabled && o is WhiteBorderTrimOperation or AutoCropOperation)
                : settings.Conversion.WhiteBorderTrim.Enabled;
            if (content) item = item with { SizeNote = "Rozměry určí až ořez podle obsahu při konverzi." };
            else if ((settings.Pipeline is null ? _processor.PredictSize(information, settings.Conversion)
                : _processor.PredictSize(information, settings.Conversion, settings.Pipeline)) is { } size)
                item = item with
                {
                    PredictedWidth = size.Width, PredictedHeight = size.Height,
                    SizeNote = settings.TargetSize is { AllowDownscale: true } ? "Rozměry se mohou zmenšit kvůli cílové velikosti souboru." : null
                };
            else return item with { Outcome = BatchPreviewOutcome.Fail, Problem = new(ImageErrorCode.InvalidOptions, "Obrázek nelze převést se zadanými rozměry.") };
        }
        if (asked.ContainsKey(source.Index)) return item with { Outcome = BatchPreviewOutcome.Ask, PlannedOutputPath = source.Requested };
        var outcome = source.Decision.Policy == BatchCollisionPolicy.Overwrite && item.Conflict == BatchConflictKind.ExistingTarget ? BatchPreviewOutcome.Overwrite
            : !string.Equals(source.OutputPath, source.Requested, StringComparison.OrdinalIgnoreCase) ? BatchPreviewOutcome.Number : BatchPreviewOutcome.Convert;
        return item with { Outcome = outcome, PlannedOutputPath = source.OutputPath };
    }

    private async Task<ImageBatchResult> RunCoreAsync(ImageBatchRequest request, IProgress<ImageBatchProgress>? progress,
        CancellationToken cancellationToken, IBatchConflictResolver? resolver)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (resolver is ConfirmResolver) request = request.WithPolicy(BatchCollisionPolicy.Ask);
        if (request.Settings.CollisionPolicy == BatchCollisionPolicy.Ask && resolver is null)
            return new([], 0, false, 0, 0, new(ImageErrorCode.InvalidOptions,
                "Dotaz na shodu názvů vyžaduje interaktivní rozhodnutí; bez něj se nic nepřepíše a dávka se nespustí."));
        BatchPlan plan;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Enumeration, identity and locking are work too; the host's TaskService
            // operation must already be running when it invokes this method.
            plan = await Task.Run(() => BatchPlan.Create(request, cancellationToken, TestHooks?.RemoteLabScope, _processor.Limits), CancellationToken.None).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return new([], 0, true, 0, 0); }
        catch (Exception e) when (ImageProcessor.Handleable(e))
        { return new([], 0, false, 0, 0, ImageProcessor.Map(e)); }
        using (plan)
        {
            var settings = request.Settings;
            var inspections = new Dictionary<int, ImageProcessingError>();
            var inspected = new Dictionary<int, ImageInformation>();
            // IC-E3: a name template with {Width}/{Height} needs the inspected sources before the names are planned.
            bool dimensionNames = plan.Template is { UsesDimensions: true };
            if (settings.ValidateBeforeProcessing || dimensionNames)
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
                        if (inspection.Image is { } information) inspected.Add(source.Index, information);
                        if (inspection.Error is { } inspectionError) inspections.Add(source.Index, inspectionError);
                        source.Stream.Position = 0;
                    }
                    plan.NameByDimensions(inspected, _processor, settings);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                { return new(plan.Sources.Select(s => new ImageBatchItemResult(s.Index, s.Path, s.Requested, BatchItemState.Canceled, null, null)).ToImmutableArray(), plan.Duplicates, true, 0, 0) { RootMap = plan.RootMap }; }
                catch (Exception e)
                { return new([], plan.Duplicates, false, 0, 0, ImageProcessor.Handleable(e) ? ImageProcessor.Map(e) : new(ImageErrorCode.Io, "Kontrola dávky selhala; prostředky byly uzavřeny.", e.Message)) { RootMap = plan.RootMap }; }
            }
            try
            {
                progress?.Report(new(plan.Sources.Count, 0, 0, 0) { Checking = true });
                await PlanOutputsAsync(plan, settings.CollisionPolicy, inspections, resolver, cancellationToken, TestHooks?.BeforeReserve).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            { return new(plan.Sources.Select(s => new ImageBatchItemResult(s.Index, s.Path, s.Requested, BatchItemState.Canceled, null, null)).ToImmutableArray(), plan.Duplicates, true, 0, 0) { RootMap = plan.RootMap }; }
            catch (Exception e) when (ImageProcessor.Handleable(e) || e is InvalidOperationException)
            { return new([], plan.Duplicates, false, 0, 0, ImageProcessor.Handleable(e) ? ImageProcessor.Map(e) : new(ImageErrorCode.InvalidOptions, "Rozhodnutí o shodách názvů je neplatné.", e.Message)) { RootMap = plan.RootMap }; }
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
                                ? new ImageBatchItemResult(item.Index, item.Path, item.Requested, BatchItemState.Failed, null, invalid)
                                : item.Decision.Settled ?? await Convert(item, plan, settings, stop.Token, resolver).ConfigureAwait(false);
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
                results[i] ??= new(i, plan.Sources[i].Path, plan.Sources[i].Requested, BatchItemState.Canceled, null, null);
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
        CancellationToken token, IBatchConflictResolver? resolver)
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
                    if (inspection.Error is { } invalid) return new(item.Index, item.Path, item.Requested, BatchItemState.Failed, null, invalid);
                    pages = inspection.Image!.FrameCount;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            { return new(item.Index, item.Path, item.Requested, BatchItemState.Canceled, null, null); }
            catch (Exception e) when (ImageProcessor.Handleable(e))
            { return new(item.Index, item.Path, item.Requested, BatchItemState.Failed, null, ImageProcessor.Map(e)); }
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
                var result = await ConvertOne(target, plan, settings, page, token, resolver).ConfigureAwait(false);
                if (result.State == BatchItemState.Skipped) { skipped ??= result; skippedCount++; continue; }
                if (result.State != BatchItemState.Completed) return result with { PageOutputs = outputs.ToImmutable(), SkippedPages = skippedCount };
                completed ??= result;
                outputs.Add(result.Image!.OutputPath!);
            }
            return (completed ?? skipped!) with { PageOutputs = outputs.ToImmutable(), SkippedPages = skippedCount };
        }
        return await ConvertOne(item, plan, settings, null, token, resolver).ConfigureAwait(false);
    }

    private async Task<ImageBatchItemResult> ConvertOne(PlannedSource item, BatchPlan plan, ImageBatchSettings settings, int? page,
        CancellationToken token, IBatchConflictResolver? resolver)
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
            else converted = await _processor.ConvertPageAsync(item.Stream, temporary.Stream, settings.Conversion, settings.Pipeline, page, token, settings.TargetSize).ConfigureAwait(false);
            if (!converted.Succeeded) return new(item.Index, item.Path, item.Requested, BatchItemState.Failed, null, converted.Error);
            TestHooks?.BeforeFlush?.Invoke(temporary.Stream);
            await temporary.Stream.FlushAsync(token).ConfigureAwait(false);
            temporary.Stream.Flush(flushToDisk: true);
            TestHooks?.BeforePublish?.Invoke(item.OutputPath);
            var decision = item.Decision;
            string own = item.OutputPath;
            string output = await BatchPublication.PublishCoreAsync(temporary, plan, item.OutputPath, decision.Policy,
                page is null ? decision.ApprovedIdentity : null,
                // Names planned for other inputs and names reserved by other operations are never taken, not even by an
                // authorized overwrite (IC-B5 P2-01).
                path => !string.Equals(path, own, StringComparison.OrdinalIgnoreCase) && plan.Planned.Contains(path) ||
                    OutputReservations.ReservedByOther(path, plan.Owner),
                resolver is null || settings.CollisionPolicy != BatchCollisionPolicy.Ask ? null : async (conflict, ct) => (await ResolveOne(resolver, conflict with { Index = item.Index, SourcePath = item.Path }, ct).ConfigureAwait(false)),
                item.Index, item.Path, token, TestHooks).ConfigureAwait(false);
            return new(item.Index, item.Path, item.Requested, BatchItemState.Completed, converted.Image! with { OutputPath = output }, null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { return new(item.Index, item.Path, item.Requested, BatchItemState.Canceled, null, null); }
        catch (Exception e) when (ImageProcessor.Handleable(e))
        {
            var error = ImageProcessor.Map(e);
            return new(item.Index, item.Path, item.Requested, error.Code == ImageErrorCode.Collision ? BatchItemState.Skipped : BatchItemState.Failed, null, error);
        }
    }

    /// <summary>Finds conflicts of the requested names, asks the resolver once for Ask, then assigns and reserves the names.</summary>
    private static async Task PlanOutputsAsync(BatchPlan plan, BatchCollisionPolicy policy, IReadOnlyDictionary<int, ImageProcessingError> invalid,
        IBatchConflictResolver? resolver, CancellationToken token, Action<string>? beforeReserve = null)
    {
        var choices = new Dictionary<int, (BatchConflictChoice, StorageIdentity?)>();
        if (policy == BatchCollisionPolicy.Ask)
        {
            var candidates = await Task.Run(() => OutputPlanner.FindConflicts(plan, token), CancellationToken.None).ConfigureAwait(false);
            candidates.RemoveAll(c => invalid.ContainsKey(c.Source.Index));
            if (candidates.Count > 0)
            {
                var conflicts = candidates.Select(c => new BatchConflict(c.Source.Index, c.Source.Path, c.Source.OutputPath, c.Kind,
                    OutputPlanner.Allowed(c.Kind), c.OtherIndex)).ToArray();
                // Outside every lock and before any conversion: one decision request for the whole batch.
                var answers = await resolver!.ResolveAsync(conflicts, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (answers is null || answers.Count != conflicts.Length)
                    throw new InvalidOperationException("Řešitel konfliktů nevrátil rozhodnutí pro každou shodu.");
                for (int i = 0; i < conflicts.Length; i++)
                {
                    if (!conflicts[i].Allowed.Contains(answers[i])) throw new InvalidOperationException("Řešitel konfliktů vrátil nepovolenou volbu.");
                    choices[conflicts[i].Index] = (answers[i], candidates[i].Existing);
                }
            }
        }
        await Task.Run(() => OutputPlanner.Assign(plan, policy, choices, token, beforeReserve: beforeReserve), CancellationToken.None).ConfigureAwait(false);
    }

    private static async Task<BatchConflictChoice> ResolveOne(IBatchConflictResolver resolver, BatchConflict conflict, CancellationToken token)
    {
        var answers = await resolver.ResolveAsync([conflict], token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        Validation.Require(answers is { Count: 1 }, ImageErrorCode.InvalidOptions, "Řešitel konfliktů nevrátil rozhodnutí.");
        return answers[0];
    }

    /// <summary>Adapter of the compatibility callback: it approves or skips existing targets; other conflicts are numbered or skipped.</summary>
    private sealed class ConfirmResolver(Func<string, CancellationToken, Task<bool>> confirm) : IBatchConflictResolver
    {
        public async Task<IReadOnlyList<BatchConflictChoice>> ResolveAsync(IReadOnlyList<BatchConflict> conflicts, CancellationToken token)
        {
            var answers = new List<BatchConflictChoice>(conflicts.Count);
            foreach (var conflict in conflicts)
                answers.Add(conflict.Kind switch
                {
                    BatchConflictKind.ExistingTarget => await confirm(conflict.TargetPath, token).ConfigureAwait(false)
                        ? BatchConflictChoice.Overwrite : BatchConflictChoice.Skip,
                    BatchConflictKind.BatchDuplicate or BatchConflictKind.ReservedByOtherOperation => BatchConflictChoice.Number,
                    _ => BatchConflictChoice.Skip
                });
            return answers;
        }
    }
}

// Deliberate I/O faults and native boundary gates are available only to the test assembly.
internal sealed class BatchTestHooks
{
    internal Func<Stream, Stream, ImageConversionOptions, CancellationToken, Task<ImageConversionResult>>? Convert { get; init; }
    internal Action<FileStream>? BeforeFlush { get; init; }
    internal Action<string>? BeforePublish { get; init; }
    /// <summary>Between the conflict check of a planned name and its reservation (another operation may reserve it there).</summary>
    internal Action<string>? BeforeReserve { get; init; }
    internal Action<string>? BeforeRename { get; init; }
    internal Action? BeforeCommit { get; init; }
    internal Action? BeforeTransaction { get; init; }
    internal bool SimulateLostRenameReply { get; init; }
    internal int? SimulateRenameError { get; init; }
    internal RemoteLabScope? RemoteLabScope { get; init; }
}
