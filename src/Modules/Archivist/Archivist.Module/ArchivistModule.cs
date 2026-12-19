using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Modules.Archivist.UI;

namespace RadimHub.Modules.Archivist;

/// <summary>
/// Archivist: opens a native catalogue, shows, searches and edits its records and imports an export of PostcardCollector
/// 1.7.0 (AR-04, AR-05a). All rules and all writing belong to <see cref="CatalogStore"/>; the module owns only the screen. Development
/// state: the catalogues are not part of the RadimNexus backup yet (AR-07).
/// </summary>
public sealed class ArchivistModule : IModule, IModuleWorkspaceClose
{
    internal const string Id = "Archivist";
    private readonly Func<IDisposable>? _enterWriter;
    private ArchivistWorkspace? _screen;
    private HubTheme _theme;
    private bool _disposed;

    public ArchivistModule() { }

    /// <summary>Module whose writes pass the shared restore gate.</summary>
    public ArchivistModule(Func<IDisposable> enterWriter) => _enterWriter = enterWriter;

    public ModuleInfo Info { get; } = new(Id, "Archivist", "Katalogizace historických pohlednic a dokumentů.", "✉",
        ComponentVersion.Of(typeof(ArchivistModule)), ModuleApi.Version);

    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul není inicializován.");
    internal ArchivistWorkspace? Workspace => _screen;

    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        _screen = new ArchivistWorkspace(new CatalogStore(context.DataDirectory, _enterWriter), context.Tasks);
        _screen.ApplyTheme(_theme == HubTheme.Dark);
    }

    public void ApplyTheme(HubTheme theme)
    {
        if (_disposed) return;
        _theme = theme;
        _screen?.ApplyTheme(theme == HubTheme.Dark);
    }

    /// <summary>An unfinished draft is asked about, both before the tab and before the whole application closes.</summary>
    public Task<string?> PrepareCloseAsync() => _screen?.PrepareCloseAsync() ?? Task.FromResult<string?>(null);

    /// <summary>A draft was decided in <see cref="PrepareCloseAsync"/> and everything saved is on the disk, so the screen can go.</summary>
    public Task CloseAsync()
    {
        _screen?.Dispose();
        _screen = null;
        return Task.CompletedTask;
    }

    public Task ShutdownAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _screen?.Dispose();
    }
}
