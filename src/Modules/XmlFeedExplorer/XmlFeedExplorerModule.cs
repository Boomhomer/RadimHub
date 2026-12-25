using RadimHub.Contracts;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

public sealed class XmlFeedExplorerModule : IModule, IModuleActivationSource, IModuleWorkspaceClose
{
    internal const string Id = "XmlFeedExplorer";
    private readonly Func<CatalogUpgrade>? _upgrade;
    private ModuleContext? _context;
    private ExplorerWorkspace? _screen;
    private XmlRestoreFreeze? _freeze;
    private SynchronizationContext? _ui;
    private HubTheme _theme;
    private Task? _shutdown;
    private bool _disposed;

    public ModuleInfo Info { get; } = new(Id, "Synapse",
        "XML feedy a produktová data.", "⌕",
        ComponentVersion.Of(typeof(XmlFeedExplorerModule)), ModuleApi.Version);
    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul není inicializován.");

    /// <summary>The module of the released Shell: the catalog stays at schema v14 and nothing migrates.</summary>
    public XmlFeedExplorerModule() { }

    /// <summary>
    /// The module that migrates a v14 catalog to v15 when it opens (SPB-07D.5.3): under the host's writer gate
    /// <paramref name="enterWriter"/>, after a verified protective copy in <paramref name="migrationDirectory"/>
    /// (Recovery/catalog-migration of the host). The open shows the steps of the migration and can be cancelled before
    /// its commit, which leaves v14 unchanged.
    /// </summary>
    public XmlFeedExplorerModule(Func<IDisposable> enterWriter, string migrationDirectory)
    {
        ArgumentNullException.ThrowIfNull(enterWriter);
        _ = new CatalogUpgrade(enterWriter, migrationDirectory);
        // A refused gate (another writer, a restore) is reported as such; the catalog stays unchanged.
        IDisposable Enter()
        {
            try { return enterWriter(); }
            catch (IOException error) { throw new IOException("CatalogWriterGate", error); }
        }
        _upgrade = () => new CatalogUpgrade(Enter, migrationDirectory);
    }

    /// <summary>Tests: the migration with its hooks.</summary>
    internal XmlFeedExplorerModule(Func<CatalogUpgrade> upgrade) => _upgrade = upgrade ?? throw new ArgumentNullException(nameof(upgrade));

    /// <summary>Asks the Shell to show the module again when a reopened instance replaced the screen it was showing.</summary>
    public event EventHandler? ActivationRequested;

    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        _context = context;
        _screen = new ExplorerWorkspace(context, _upgrade);
        _screen.ApplyTheme(_theme);
        // Opened while a restore holds the module: the instance never opens the catalog and stays closed.
        if (_freeze is not null) _ = _screen.CloseForRestoreAsync();
    }

    /// <summary>
    /// Freezes the module before a data restore (SPB-07D.5). Call on the UI thread. Returns null and changes nothing while a
    /// modal window is open, because a dialog of the module may hold unsaved user work, and while a change of the workspace
    /// settings is not saved yet (SPB-07E), because the restore has already closed the writers and closing would drop it.
    /// Otherwise the current instance closes at once and drains: a pending save completes, admission closes, every section, read, catalog open and the scheduler
    /// with its watchers, pins and handles stop, and the instance retires its settings store and catalog.
    /// <see cref="XmlRestoreFreeze.Drained"/> completes when that is done. Releasing the freeze after a restore that was not
    /// applied or was rolled back opens a new instance; a freeze that is kept (after a committed, blocked or deferred
    /// restore) keeps the module closed and its shutdown saves nothing.
    /// </summary>
    public XmlRestoreFreeze? TryFreezeForRestore()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_freeze is not null) throw new InvalidOperationException("Modul Synapse je už zmrazený kvůli obnově.");
        if (_shutdown is not null) throw new InvalidOperationException("Modul Synapse se ukončuje.");
        if (Application.OpenForms.Cast<Form>().Any(form => form.Modal && form.Visible)) return null;
        // A workspace change that is not saved yet completes in the drain while writing is allowed. When the restore has
        // already closed the writers, closing would drop it (SPB-07E): the restore is refused instead.
        if (_screen?.HasUnsavedSettings == true && !CanWrite()) return null;
        _ui = SynchronizationContext.Current;
        Task drained = _screen?.CloseForRestoreAsync() ?? Task.CompletedTask;
        return _freeze = new XmlRestoreFreeze(this, drained);
    }

    /// <summary>
    /// Called on the UI thread before a restore is planned and again before it is applied (SPB-07E): saves a pending change
    /// of the workspace settings while writing is still allowed. Returns the reason when it stays unsaved.
    /// </summary>
    public Task<string?> SaveDraftForRestoreAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _freeze is null && _shutdown is null && _screen is { } screen ? screen.FlushForRestoreAsync() : Task.FromResult<string?>(null);
    }

    // Probes the writer gate of the module; a module without the gate saves ungated.
    private bool CanWrite()
    {
        if (_upgrade is null) return true;
        try { using (_upgrade().EnterWriter()) return true; }
        catch (IOException) { return false; }
    }

    private void Release(XmlRestoreFreeze freeze)
    {
        void Reopen() => _ = ReopenAsync(freeze);
        if (_ui is { } ui && SynchronizationContext.Current != ui) ui.Post(_ => Reopen(), null);
        else Reopen();
    }

    // Runs on the UI thread. The old instance must have released the stores before a new one opens them, so even a drain
    // that failed or exceeded the restore's limit is awaited first.
    private async Task ReopenAsync(XmlRestoreFreeze freeze)
    {
        if (_freeze != freeze) return;
        try { await freeze.Drained; }
        catch (Exception error) { System.Diagnostics.Debug.WriteLine(error); }
        if (_freeze != freeze) return;
        _freeze = null;
        if (_disposed || _shutdown is not null || _context is null || _screen is not { } old) return;
        bool shown = old.Visible && old.Parent is not null;
        var screen = new ExplorerWorkspace(_context, _upgrade);
        screen.ApplyTheme(_theme);
        _screen = screen;
        old.Dispose();
        if (shown) ActivationRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Tab close (RN-02.1), with the rules of a restore freeze: an open modal window of the module may hold unsaved work and
    /// keeps the tab open; a pending change of the workspace settings is saved first, and when it stays unsaved the tab stays
    /// open. Running reads, searches and updates are TaskService work, which the host checks before this call.
    /// </summary>
    /// <summary>Non-destructive check of open modal dialogs before application close (PLAT-F01).</summary>
    public string? BlockingCloseReason =>
        _screen is not null && _shutdown is null && _freeze is null &&
        Application.OpenForms.Cast<Form>().Any(form => form.Modal && form.Visible)
            ? "Modul Synapse má otevřené okno, které může obsahovat neuloženou práci. Nejdříve ho zavřete."
            : null;

    public async Task<string?> PrepareCloseAsync()
    {
        if (_screen is not { } screen || _shutdown is not null || _freeze is not null) return null;
        if (Application.OpenForms.Cast<Form>().Any(form => form.Modal && form.Visible))
            return "Modul Synapse má otevřené okno, které může obsahovat neuloženou práci. Nejdříve ho zavřete.";
        return await screen.FlushForRestoreAsync();
    }

    /// <summary>
    /// Tab close (RN-02.1): the instance drains exactly as at shutdown (scheduler, watchers, reads and sections stop, the
    /// stores of this instance retire) and its screen is released. The next open creates a new instance, as after a restore.
    /// Automatic feed updates therefore run while the module is open.
    /// </summary>
    public async Task CloseAsync()
    {
        if (_screen is not { } screen) return;
        await screen.StopAsync();
        _screen = null;
        screen.Dispose();
    }

    public void ApplyTheme(HubTheme theme)
    {
        if (_disposed || _shutdown is not null) return;
        _theme = theme;
        _screen?.ApplyTheme(theme);
    }

    public Task ShutdownAsync(CancellationToken cancellationToken)
    {
        // A closed instance has already stopped and retired its stores: its shutdown saves nothing.
        _shutdown ??= _screen?.StopAsync() ?? Task.CompletedTask;
        return _shutdown.WaitAsync(cancellationToken);
    }

    public void Dispose()
    {
        if (_disposed) return;
        if (_screen is not null && _shutdown?.IsCompletedSuccessfully != true)
            throw new InvalidOperationException("Nejdříve dokončete ShutdownAsync modulu.");
        _disposed = true;
        _screen?.Dispose();
    }

    /// <summary>
    /// The restore freeze of XML Feed Explorer. <see cref="Drained"/> completes when the closed instance has released its
    /// stores. Disposing releases the freeze: a new instance opens unless the module is shutting down. A freeze that is never
    /// released keeps the module closed until the application ends.
    /// </summary>
    public sealed class XmlRestoreFreeze : IDisposable
    {
        private readonly XmlFeedExplorerModule _owner;
        private int _released;

        internal XmlRestoreFreeze(XmlFeedExplorerModule owner, Task drained)
        {
            _owner = owner;
            Drained = drained;
        }

        public Task Drained { get; }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0) _owner.Release(this);
        }
    }
}
