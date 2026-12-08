using System.Collections.Immutable;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

/// <summary>How collisions of a conversion are decided (IC-B Q1, F-03).</summary>
public enum PrismConversionInteraction
{
    /// <summary>No dialogs. Collisions are numbered by default, optionally skipped; an existing file is replaced only with
    /// <see cref="PrismConversionRequest.AuthorizeOverwrite"/>. A profile alone never authorizes a replacement.</summary>
    Unattended,
    /// <summary>A user decides through an <see cref="IBatchConflictResolver"/>; the engine never asks while holding a lock.</summary>
    Interactive
}

/// <summary>
/// One conversion: inputs, the engine settings (for example from a profile) and the collision mode. The same request type
/// serves the manual conversion of Prism, future automation (RH-041 watched folders, RH-071 tray) and integrations of other
/// modules; it carries no UI state.
/// </summary>
public sealed record PrismConversionRequest(ImmutableArray<ImageBatchInput> Inputs, ImageBatchSettings Settings)
{
    public PrismConversionInteraction Interaction { get; init; } = PrismConversionInteraction.Unattended;
    /// <summary>Explicit authorization of an unattended replacement of existing files. Ignored for Interactive.</summary>
    public bool AuthorizeOverwrite { get; init; }
    /// <summary>Further originals that must never become a target (for example the rest of a list during a retry).</summary>
    public ImmutableArray<string> ProtectedSources { get; init; } = [];
    /// <summary>Root labels of an earlier batch, so a retry keeps the same output tree.</summary>
    public ImageBatchRootMap? RootMap { get; init; }
    /// <summary>Short label of the operation in the task list.</summary>
    public string? Label { get; init; }
}

/// <summary>A started conversion: identity, the exact engine request, progress, cancellation and the final result.</summary>
public sealed class PrismConversionSession
{
    private readonly PrismConversionService _owner;
    internal PrismConversionSession(PrismConversionService owner, PrismConversionRequest request, ImageBatchRequest batch, ImageBatchWork work)
    { _owner = owner; Request = request; BatchRequest = batch; Id = work.Id; Completion = work.Completion; }
    public Guid Id { get; }
    public PrismConversionRequest Request { get; }
    /// <summary>The immutable engine request after the collision mode was applied.</summary>
    public ImageBatchRequest BatchRequest { get; }
    public Task<ImageBatchResult> Completion { get; }
    public ImageBatchProgress? Progress => _owner.Batches.GetProgress(Id);
    public bool Cancel() => _owner.Batches.Cancel(Id);
}

/// <summary>
/// UI-independent orchestration of Prism (IC-B B2): turns a profile into engine settings, applies the collision mode,
/// starts the batch as one TaskService operation through <see cref="ImageBatchTaskService"/>, and builds retries of
/// failed items. It owns no window; the conflict dialog of Prism is only one possible <see cref="IBatchConflictResolver"/>.
/// </summary>
public sealed class PrismConversionService
{
    private readonly ImageConverterServices? _services;

    public PrismConversionService(ImageBatchTaskService batches, ImageConverterServices? services = null)
    {
        Batches = batches ?? throw new ArgumentNullException(nameof(batches));
        _services = services;
    }

    internal ImageBatchTaskService Batches { get; }

    /// <summary>
    /// Engine settings of a saved profile with the default batch limits. Throws when the profile is unavailable. Graphic
    /// assets are not resolved yet; <see cref="StartAsync"/> or <see cref="ResolveAssetsAsync"/> does it.
    /// </summary>
    public ImageBatchSettings SettingsFromProfile(Guid profileId)
    {
        var store = _services?.Profiles ?? throw new InvalidOperationException(_services?.ProfilesError ?? "Knihovna profilů Prismu není k dispozici.");
        var draft = store.BeginDraft(profileId);
        return draft.Value.ToSettings(ConverterBatch.Default);
    }

    /// <summary>
    /// The collision policy the engine gets. A stored profile v1 means "ask before replacing" by Overwrite; it becomes Ask
    /// interactively and numbering unattended unless the request itself authorizes replacing.
    /// </summary>
    public static BatchCollisionPolicy EffectivePolicy(PrismConversionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var policy = request.Settings.CollisionPolicy;
        return request.Interaction switch
        {
            PrismConversionInteraction.Interactive => policy == BatchCollisionPolicy.Overwrite ? BatchCollisionPolicy.Ask : policy,
            _ => policy switch
            {
                BatchCollisionPolicy.Skip => BatchCollisionPolicy.Skip,
                BatchCollisionPolicy.Overwrite when request.AuthorizeOverwrite => BatchCollisionPolicy.Overwrite,
                _ => BatchCollisionPolicy.Number
            }
        };
    }

    /// <summary>The exact engine request of a conversion.</summary>
    public static ImageBatchRequest CreateBatchRequest(PrismConversionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var settings = request.Settings with { CollisionPolicy = EffectivePolicy(request) };
        // Inputs are always protected by the engine; further originals are added once.
        var protectedSources = request.ProtectedSources.Distinct(StringComparer.OrdinalIgnoreCase);
        return new ImageBatchRequest(request.Inputs, settings, protectedSources) { RootMap = request.RootMap };
    }

    /// <summary>
    /// Settings whose graphic steps carry their decoded assets (IC-D): every enabled step's asset is read from the library,
    /// checked against its SHA-256 and decoded once. The result is a snapshot: later changes of the library or the profile
    /// do not affect it. Settings without graphics are returned unchanged. Before anything is decoded, the dimensions in the
    /// library are checked against <see cref="ImageEditPipeline.MaxAssetPixels"/> (IC-D7, review P2-02); an asset used by
    /// several steps is decoded and counted once. Nothing is cached beyond the returned snapshot.
    /// </summary>
    /// <exception cref="InvalidOperationException">An asset is missing, damaged, undecodable or the library is unavailable.</exception>
    public async Task<ImageBatchSettings> ResolveAssetsAsync(ImageBatchSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Pipeline is not { } pipeline) return settings;
        var missing = pipeline.RequiredAssets().Where(id => !pipeline.Assets.ContainsKey(id)).ToArray();
        if (missing.Length == 0) return settings;
        var library = _services?.Assets ?? throw new InvalidOperationException("Knihovna grafických podkladů Prismu není k dispozici.");
        var required = pipeline.RequiredAssets().ToHashSet();
        long expected;
        try
        {
            var records = library.List().Where(a => missing.Contains(a.Id)).ToArray();
            expected = ImageEditPipeline.DecodedPixels(pipeline.Assets.Where(p => required.Contains(p.Key)).Select(p => p.Value)) +
                records.Sum(a => (long)a.Width * a.Height);
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        { throw new InvalidOperationException("Grafický podklad kroku Vložit grafiku není k dispozici: " + error.Message, error); }
        if (expected > ImageEditPipeline.MaxAssetPixels) throw new InvalidOperationException(ImageEditPipeline.AssetPixelsMessage(expected));
        var resolved = new Dictionary<Guid, ImageAsset>(pipeline.Assets);
        foreach (var id in missing)
        {
            try { resolved[id] = await library.LoadAsync(id, cancellationToken).ConfigureAwait(false); }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
            { throw new InvalidOperationException("Grafický podklad kroku Vložit grafiku není k dispozici: " + error.Message, error); }
        }
        return settings with { Pipeline = pipeline.WithAssets(resolved) };
    }

    /// <summary>
    /// IC-E4 (RH-042): the plan of the conversion without converting, writing or reserving anything: the engine request of
    /// <see cref="CreateBatchRequest"/> (the same collision policy) with the graphic assets resolved as for the conversion.
    /// A missing or damaged asset and refused settings are returned as <see cref="ImageBatchPreview.Error"/>. The preview
    /// authorizes nothing; the conversion plans again.
    /// </summary>
    public async Task<ImageBatchPreview> PreviewAsync(PrismConversionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ImageBatchSettings settings;
        try { settings = await ResolveAssetsAsync(request.Settings, cancellationToken).ConfigureAwait(false); }
        catch (InvalidOperationException error)
        {
            return new([], 0, new(ImageErrorCode.InvalidOptions, "Grafický podklad: " + error.Message)) { Policy = EffectivePolicy(request) };
        }
        return await Batches.Engine.PreviewAsync(CreateBatchRequest(request with { Settings = settings }), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Resolves the graphic assets of the request (see <see cref="ResolveAssetsAsync"/>) and starts it.</summary>
    public async Task<PrismConversionSession> StartAsync(PrismConversionRequest request, IBatchConflictResolver? resolver = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var settings = await ResolveAssetsAsync(request.Settings, cancellationToken).ConfigureAwait(false);
        return Start(request with { Settings = settings }, resolver);
    }

    /// <summary>
    /// Starts a conversion. Interactive conversions need <paramref name="resolver"/>; unattended ones never use it. Graphic
    /// steps must already carry their assets (<see cref="StartAsync"/>); the assets used are registered until the end.
    /// </summary>
    public PrismConversionSession Start(PrismConversionRequest request, IBatchConflictResolver? resolver = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Interaction == PrismConversionInteraction.Interactive && resolver is null)
            throw new ArgumentException("Interaktivní konverze vyžaduje řešitele kolizí.", nameof(resolver));
        var assets = request.Settings.Pipeline?.RequiredAssets() ?? [];
        if (assets.Any(id => !request.Settings.Pipeline!.Assets.ContainsKey(id)))
            throw new InvalidOperationException("Grafické podklady konverze nejsou načtené; spusťte ji přes StartAsync.");
        var batch = CreateBatchRequest(request);
        var registration = assets.Count == 0 ? null : _services?.AssetUsage.RegisterConversion(assets);
        try
        {
            var work = Batches.Start(batch, request.Interaction == PrismConversionInteraction.Interactive ? resolver : null);
            if (registration is not null) work.Completion.ContinueWith(_ => registration.Dispose(), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return new(this, request, batch, work);
        }
        catch { registration?.Dispose(); throw; }
    }

    /// <summary>Items that may be retried: failed, but never an uncertain publication that needs a manual check.</summary>
    public static bool CanRetry(ImageBatchItemResult item) =>
        item.State == BatchItemState.Failed && item.Error?.Code != ImageErrorCode.PublicationUncertain;

    /// <summary>
    /// A new request for selected failed items of a finished session, with the same settings and mode. All inputs of the
    /// original session stay protected and the original root map keeps the output tree.
    /// </summary>
    public static PrismConversionRequest RetryRequest(PrismConversionSession session, ImageBatchResult result, IEnumerable<string>? paths = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(result);
        var selected = paths?.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var retry = result.Items.Where(CanRetry).Where(i => selected is null || selected.Contains(i.SourcePath))
            .Select(i => session.Request.Inputs.FirstOrDefault(input => string.Equals(input.Path, i.SourcePath, StringComparison.OrdinalIgnoreCase))
                ?? new ImageBatchInput(i.SourcePath))
            .ToImmutableArray();
        if (retry.IsEmpty) throw new InvalidOperationException("Výběr neobsahuje chybu, kterou lze opakovat.");
        return session.Request with
        {
            Inputs = retry,
            ProtectedSources = session.BatchRequest.Inputs.Select(i => i.Path).Concat(session.BatchRequest.ProtectedSources)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToImmutableArray(),
            RootMap = result.RootMap ?? session.Request.RootMap
        };
    }
}
