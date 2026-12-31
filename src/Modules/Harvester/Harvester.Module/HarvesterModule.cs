using RadimHub.Contracts;
using RadimHub.Modules.Harvester.Data;
using RadimHub.Modules.Harvester.UI;

namespace RadimHub.Modules.Harvester;

/// <summary>Harvester: collects product pictures and EPREL documents from the web by a pasted table.</summary>
public sealed class HarvesterModule(HarvesterServices services) : IModule, IModuleWorkspaceClose
{
    public const string Id = HarvesterServices.ComponentId;
    private const string Busy = "Harvester právě stahuje. Nechte stahování dokončit, nebo ho zrušte.";

    private HarvesterWorkspace? _screen;
    private HubTheme _theme = HubTheme.Dark;
    private bool _disposed, _frozen;

    public ModuleInfo Info { get; } = new(Id, "Harvester", "Obrázky a dokumenty k produktům z webu.", "🧺", ComponentVersion.Of(typeof(HarvesterModule)), ModuleApi.Version);

    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul Harvester není inicializován.");

    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        _screen = new HarvesterWorkspace(services, context.Tasks) { Enabled = !_frozen };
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

    /// <summary>Null while a download runs; otherwise the module accepts no input until the handle is disposed.</summary>
    public IDisposable? TryFreezeForRestore()
    {
        if (_screen is { IsRunning: true }) return null;
        SetFrozen(true);
        return new FreezeHandle(this);
    }

    /// <summary>A running download is canceled and waited for, so no temporary file stays.</summary>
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

    private sealed class FreezeHandle(HarvesterModule owner) : IDisposable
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
