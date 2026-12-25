using RadimHub.Contracts;

namespace RadimHub.Modules.ImageConverter;

public sealed class ImageConverterModule : IModule, IModuleWorkspaceClose
{
    private ConverterWorkspace? _screen;
    private HubTheme _theme;
    private bool _disposed;
    private ImageBatchTaskService? _batches;
    private PrismConversionService? _conversions;
    private Task? _shutdown;
    private bool _restoreFrozen;
    private readonly Func<IDisposable>? _enterWriter;
    private readonly ImageConverterServices? _services;

    public ImageConverterModule() { }

    /// <summary>Module whose settings and profile writes take the shared restore gate.</summary>
    public ImageConverterModule(Func<IDisposable> enterWriter) => _enterWriter = enterWriter;

    /// <summary>Module over the application's shared gate and profile library, also used by central profile management.</summary>
    public ImageConverterModule(ImageConverterServices services) => _services = services ?? throw new ArgumentNullException(nameof(services));

    public ImageBatchTaskService Batches => _batches ?? throw new InvalidOperationException("Modul není inicializován.");
    /// <summary>UI-independent conversions over the module's batch service (IC-B B2); usable while the tab is closed.</summary>
    public PrismConversionService Conversions => _conversions ?? throw new InvalidOperationException("Modul není inicializován.");
    public ModuleInfo Info { get; } = new("ImageConverter", "Prism", "Konverze a úpravy obrázků.", "▧",
        ComponentVersion.Of(typeof(ImageConverterModule)), ModuleApi.Version);
    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul není inicializován.");
    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        // The batch service belongs to the module and survives a closed tab; only the workspace is created again.
        _batches ??= new(context.Tasks, context.Lifetime);
        var services = _services ?? new ImageConverterServices(context.DataDirectory, _enterWriter);
        _conversions ??= new(_batches, services);
        _screen = new(context, _batches, services);
        _screen.ApplyTheme(_theme);
        if (_restoreFrozen) _screen.TryFreezeForRestore(save: false);
    }

    /// <summary>
    /// Called on the UI thread before a data restore. Returns null when a batch, a CSV export or the advanced settings are
    /// active, or when the working draft cannot be saved first; nothing changes then. Disposing the freeze after a restore
    /// that was not carried out allows writing again. After a completed restore it is not released and the module closes
    /// without saving.
    /// </summary>
    public IDisposable? TryFreezeForRestore()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_restoreFrozen) throw new InvalidOperationException("Prism je už zmrazený kvůli obnově.");
        if (_screen is not null && !_screen.TryFreezeForRestore()) return null;
        _restoreFrozen = true;
        return new RestoreFreeze(this);
    }

    /// <summary>
    /// Called on the UI thread before a data restore is planned (SPB-07E.4): saves the working draft while writing is still
    /// allowed. Returns null when there is nothing to save or it was saved, otherwise the reason; nothing changes then.
    /// </summary>
    public string? SaveDraftForRestore()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _screen?.SaveDraftForRestore();
    }

    private sealed class RestoreFreeze(ImageConverterModule owner) : IDisposable
    {
        private int _released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0) return;
            ConverterWorkspace? screen = owner._screen;
            if (screen is null || screen.IsDisposed) { owner._restoreFrozen = false; return; }
            void Release() { owner._restoreFrozen = false; if (!screen.IsDisposed) screen.UnfreezeAfterRestore(); }
            if (screen.InvokeRequired) screen.BeginInvoke(Release);
            else Release();
        }
    }
    /// <summary>Non-destructive check of open advanced settings, running batch or CSV export (PLAT-F01).</summary>
    public string? BlockingCloseReason => _screen?.BlockingCloseReason
        ?? (_batches is { IsQuiescent: false } ? "Prism zpracovává dávku obrázků." : null);

    /// <summary>Tab close (RN-02.1): the workspace saves its draft or refuses; see <see cref="ConverterWorkspace.PrepareClose"/>.</summary>
    public Task<string?> PrepareCloseAsync() => Task.FromResult(_screen?.PrepareClose());

    /// <summary>Tab close (RN-02.1): drains the workspace jobs and releases the screen; batches and profiles stay.</summary>
    public async Task CloseAsync()
    {
        if (_screen is not { } screen) return;
        await screen.ShutdownAsync();
        _screen = null;
        screen.Dispose();
    }

    public void ApplyTheme(HubTheme theme) { _theme = theme; _screen?.ApplyTheme(theme); }
    public Task ShutdownAsync(CancellationToken cancellationToken)
    {
        // The token limits only this wait. Actual cleanup continues and is reused.
        _shutdown ??= Task.WhenAll(_screen?.ShutdownAsync() ?? Task.CompletedTask,
            _batches?.ShutdownAsync() ?? Task.CompletedTask);
        return _shutdown.WaitAsync(cancellationToken);
    }
    public void Dispose()
    {
        if (_disposed) return;
        _screen?.EnsureCanDispose(); _batches?.Dispose();
        _disposed = true; _screen?.Dispose();
    }
}
