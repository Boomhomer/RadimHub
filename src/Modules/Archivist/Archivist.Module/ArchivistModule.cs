using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Modules.Archivist.UI;

namespace RadimHub.Modules.Archivist;

/// <summary>
/// Archivist: opens a native catalogue, shows, searches and edits its records and imports an export of PostcardCollector
/// 1.7.0 (AR-04, AR-05). All rules and all writing belong to <see cref="CatalogStore"/>; the module owns only the screen. AR-07A: the
/// catalogues are a component of Backup V2 (see <see cref="ArchivistTransfer"/>), the originals are not. AR-07B: those may have a
/// repository of their own, which the user fills by hand, see <see cref="MediaBackup"/>.
/// </summary>
public sealed class ArchivistModule : IModule, IModuleWorkspaceClose
{
    /// <summary>The module is shown as Heritage since 1.0.0. The ID, the data folder and the formats keep the original name, so profiles and backups stay valid.</summary>
    public const string Id = "Archivist";
    private readonly Func<IDisposable>? _enterWriter;
    private ArchivistWorkspace? _screen;
    private HubTheme _theme;
    private bool _disposed, _frozen;

    public ArchivistModule() { }

    /// <summary>Module whose writes pass the shared restore gate.</summary>
    public ArchivistModule(Func<IDisposable> enterWriter) => _enterWriter = enterWriter;

    /// <summary>
    /// AR-07B: makes a fresh archive of Backup V2 with the catalogues in a folder chosen by the user and returns its path. Set
    /// by the host that owns the backups; without it the user picks an archive made in the settings of RadimNexus.
    /// </summary>
    public Func<string, CancellationToken, Task<string>>? ArchiveCatalogs { get; set; }

    /// <summary>
    /// HER-13-02: automatic bridge to Shell Backup V2 stores (managed automatic backups and manual V2 archives),
    /// eliminating manual archive picking in Heritage and pinning paired managed archives against retention.
    /// </summary>
    public ICatalogBackupBridge? CatalogBackups { get; set; }

    public ModuleInfo Info { get; } = new(Id, "Heritage", "Katalogizace historických pohlednic a dokumentů.", "✉",
        ComponentVersion.Of(typeof(ArchivistModule)), ModuleApi.Version);

    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul není inicializován.");
    internal ArchivistWorkspace? Workspace => _screen;

    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        _screen = new ArchivistWorkspace(new CatalogStore(context.DataDirectory, _enterWriter), context.Tasks)
        {
            ArchiveCatalogs = ArchiveCatalogs,
            CatalogBackups = CatalogBackups
        };
        _screen.ApplyTheme(_theme == HubTheme.Dark);
        if (_frozen) _screen.TryFreeze();
    }

    /// <summary>
    /// Called on the UI thread before data of the application are restored. Null refuses the restore: an unsaved draft, a
    /// running operation or an open dialog needs the user first. Disposing the result after a restore that did not happen
    /// lets the module work again; after a restore that did, the module closes without saving anything.
    /// </summary>
    public IDisposable? TryFreezeForRestore()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_frozen || _screen is { } screen && !screen.TryFreeze()) return null;
        _frozen = true;
        return new RestoreFreeze(this);
    }

    private sealed class RestoreFreeze(ArchivistModule owner) : IDisposable
    {
        private int _released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0) return;
            if (owner._screen is { IsDisposed: false, InvokeRequired: true } screen) screen.BeginInvoke(Release); else Release();
        }
        private void Release() { owner._frozen = false; owner._screen?.Thaw(); }
    }

    public void ApplyTheme(HubTheme theme)
    {
        if (_disposed) return;
        _theme = theme;
        _screen?.ApplyTheme(theme == HubTheme.Dark);
    }

    /// <summary>Non-destructive check of active dialogs or catalog/media work blocking close (PLAT-F01).</summary>
    public string? BlockingCloseReason => _screen?.CloseRefusal;

    /// <summary>Non-destructive check of unsaved record draft or print settings (PLAT-F01).</summary>
    public bool HasUnsavedChanges => _screen is { HasUnsavedChanges: true };

    /// <summary>Saves unsaved Heritage drafts without prompting again during unified two-phase app close (PLAT-F01).</summary>
    public Task<bool> SaveForAppCloseAsync() => _screen?.SaveForAppCloseAsync() ?? Task.FromResult(true);

    /// <summary>Discards unsaved Heritage drafts only after explicit unified user confirmation (PLAT-F01).</summary>
    public void DiscardForAppClose() => _screen?.DiscardForAppClose();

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
