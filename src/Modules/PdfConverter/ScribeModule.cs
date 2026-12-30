using RadimHub.Contracts;
using RadimHub.Modules.PdfConverter.Data;
using RadimHub.Modules.PdfConverter.UI;

namespace RadimHub.Modules.PdfConverter;

/// <summary>Scribe (technical ID PdfConverter): converts between PDF files and images.</summary>
public sealed class ScribeModule(ScribeServices services) : IModule, IModuleWorkspaceClose
{
    public const string Id = ScribeServices.ComponentId;
    private const string Busy = "Scribe právě převádí PDF. Nechte převod dokončit, nebo ho zrušte.";

    private ScribeWorkspace? _screen;
    private HubTheme _theme = HubTheme.Dark;
    private bool _disposed, _frozen;

    public ModuleInfo Info { get; } = new(Id, "Scribe", "PDF na obrázky, obrázky do PDF a vytažení obrázků z PDF.", "🖋", ComponentVersion.Of(typeof(ScribeModule)), ModuleApi.Version);

    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul Scribe není inicializován.");

    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        _screen = new ScribeWorkspace(services, context.Tasks) { Enabled = !_frozen };
        _screen.ApplyTheme(_theme == HubTheme.Dark);
    }

    public void ApplyTheme(HubTheme theme)
    {
        if (_disposed) return;
        _theme = theme;
        _screen?.ApplyTheme(theme == HubTheme.Dark);
    }

    public Task<string?> PrepareCloseAsync() => Task.FromResult(_screen is { IsRunning: true } ? Busy : null);

    public Task CloseAsync()
    {
        ReleaseScreen();
        return Task.CompletedTask;
    }

    /// <summary>Null while a batch runs; otherwise the module accepts no input until the handle is disposed.</summary>
    public IDisposable? TryFreezeForRestore()
    {
        if (_screen is { IsRunning: true }) return null;
        SetFrozen(true);
        return new FreezeHandle(this);
    }

    /// <summary>A running batch is canceled and waited for: the pages in progress are finished, so no temporary file stays.</summary>
    public async Task ShutdownAsync(CancellationToken cancellationToken)
    {
        if (_screen is { } screen) await screen.StopAsync().WaitAsync(cancellationToken);
        ReleaseScreen();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseScreen();
    }

    private void ReleaseScreen()
    {
        var screen = _screen;
        _screen = null;
        screen?.Dispose();
    }

    private void SetFrozen(bool frozen)
    {
        _frozen = frozen;
        if (_screen is { IsDisposed: false } screen) screen.Enabled = !frozen;
    }

    private sealed class FreezeHandle(ScribeModule owner) : IDisposable
    {
        private bool _released;
        public void Dispose()
        {
            if (_released) return;
            _released = true;
            owner.SetFrozen(false);
        }
    }
}
