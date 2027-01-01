using RadimHub.Contracts;
using RadimHub.Modules.Arcade.Data;
using RadimHub.Modules.Arcade.UI;

namespace RadimHub.Modules.Arcade;

/// <summary>Arcade (Minihry): hub for local mini-games starting with Sudoku.</summary>
public sealed class ArcadeModule(Func<IDisposable>? enterWriter = null, TimeProvider? time = null) : IModule, IModuleWorkspaceClose
{
    public const string Id = ArcadeStore.ComponentId;

    private ArcadeWorkspace? _screen;
    private HubTheme _theme = HubTheme.Dark;
    private bool _disposed;
    private bool _frozen;

    public ModuleInfo Info { get; } = new(
        Id, "Arcade", "Minihry pro oddych – Sudoku s denní výzvou a statistikami.", "🎮",
        ComponentVersion.Of(typeof(ArcadeModule)), ModuleApi.Version);

    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul Arcade není inicializován.");
    internal ArcadeWorkspace? Workspace => _screen;

    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        var store = new ArcadeStore(context.DataDirectory, enterWriter);
        _screen = new ArcadeWorkspace(store, time);
        _screen.SetFrozen(_frozen);
        _screen.ApplyTheme(_theme == HubTheme.Dark);
    }

    public void ApplyTheme(HubTheme theme)
    {
        if (_disposed) return;
        _theme = theme;
        _screen?.ApplyTheme(theme == HubTheme.Dark);
    }

    public Task<string?> PrepareCloseAsync()
    {
        _screen?.SaveProgress();
        return Task.FromResult<string?>(null);
    }

    public Task CloseAsync()
    {
        ReleaseScreen();
        return Task.CompletedTask;
    }

    public IDisposable? TryFreezeForRestore()
    {
        _screen?.SaveProgress();
        SetFrozen(true);
        return new FreezeHandle(this);
    }

    public Task ShutdownAsync(CancellationToken cancellationToken)
    {
        _screen?.SaveProgress();
        ReleaseScreen();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseScreen();
    }

    private void SetFrozen(bool frozen)
    {
        _frozen = frozen;
        if (_screen is { IsDisposed: false } screen) screen.SetFrozen(frozen);
    }

    private void ReleaseScreen()
    {
        var screen = _screen;
        _screen = null;
        screen?.Dispose();
    }

    private sealed class FreezeHandle(ArcadeModule owner) : IDisposable
    {
        private ArcadeModule? _owner = owner;
        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.SetFrozen(false);
    }
}
