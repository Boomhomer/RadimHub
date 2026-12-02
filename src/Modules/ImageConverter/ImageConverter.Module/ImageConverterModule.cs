using RadimHub.Contracts;

namespace RadimHub.Modules.ImageConverter;

public sealed class ImageConverterModule : IModule
{
    private ConverterWorkspace? _screen;
    private HubTheme _theme;
    private bool _disposed;
    private ImageBatchTaskService? _batches;
    private Task? _shutdown;
    private readonly Func<IDisposable>? _enterWriter;

    public ImageConverterModule() { }

    /// <summary>Module whose settings and profile writes take the shared restore gate.</summary>
    public ImageConverterModule(Func<IDisposable> enterWriter) => _enterWriter = enterWriter;

    public ImageBatchTaskService Batches => _batches ?? throw new InvalidOperationException("Modul není inicializován.");
    public ModuleInfo Info { get; } = new("ImageConverter", "Image Converter", "Příprava obrázků a nastavení dávkových úprav.", "▧",
        ComponentVersion.Of(typeof(ImageConverterModule)), ModuleApi.Version);
    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul není inicializován.");
    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        _batches = new(context.Tasks, context.Lifetime);
        _screen = new(context, _batches, _enterWriter);
        _screen.ApplyTheme(_theme);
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
