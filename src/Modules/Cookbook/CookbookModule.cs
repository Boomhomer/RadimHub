using RadimHub.Contracts;
using RadimHub.Modules.Cookbook.UI;

namespace RadimHub.Modules.Cookbook;

/// <summary>
/// Cookbook: recipes in one local SQLite file. Everything is saved right after its action; only an open form can hold
/// unsaved changes, so closing the tab, the application or starting a restore asks about it.
/// </summary>
public sealed class CookbookModule(Func<IDisposable>? enterWriter = null) : IModule, IModuleWorkspaceClose
{
    public const string Id = "Cookbook";
    private CookbookWorkspace? _screen;
    private HubTheme _theme = HubTheme.Dark;
    private bool _disposed, _frozen;

    public ModuleInfo Info { get; } = new(Id, Id, "Recepty, suroviny a režim vaření.", "🍲", ComponentVersion.Of(typeof(CookbookModule)), ModuleApi.Version);

    /// <summary>Tests that count their own foods turn the starter foods off.</summary>
    internal bool StarterFoods { get; init; } = true;

    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul není inicializován.");
    internal CookbookWorkspace? Workspace => _screen;

    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        _screen = new CookbookWorkspace(context.DataDirectory, enterWriter, StarterFoods) { Enabled = !_frozen };
        _screen.ApplyTheme(_theme == HubTheme.Dark);
    }

    public void ApplyTheme(HubTheme theme)
    {
        if (_disposed) return;
        _theme = theme;
        _screen?.ApplyTheme(theme == HubTheme.Dark);
    }

    public bool HasUnsavedChanges => _screen is { HasUnsavedChanges: true };

    /// <summary>Saves the open form; the reason when it cannot be saved.</summary>
    public string? SaveForAppClose() => _screen?.SaveEditor();

    public void DiscardForAppClose() => _screen?.DiscardEditor();

    public Task<string?> PrepareCloseAsync() =>
        Task.FromResult(_screen?.LeaveEditor() == false ? "Cookbook má neuložené změny." : null);

    public Task CloseAsync()
    {
        ReleaseScreen();
        return Task.CompletedTask;
    }

    public Task ShutdownAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Null while a form has unsaved changes; otherwise the module accepts no input until the handle is disposed.</summary>
    public IDisposable? TryFreezeForRestore()
    {
        if (_frozen || HasUnsavedChanges) return null;
        SetFrozen(true);
        return new FreezeHandle(this);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseScreen();
    }

    private void ReleaseScreen()
    {
        CookbookWorkspace? screen = _screen;
        _screen = null;
        screen?.Dispose();
    }

    private void SetFrozen(bool frozen)
    {
        _frozen = frozen;
        if (_screen is { IsDisposed: false } screen) screen.Enabled = !frozen;
    }

    private sealed class FreezeHandle(CookbookModule owner) : IDisposable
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
