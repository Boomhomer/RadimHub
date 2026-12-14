using RadimHub.Contracts;
using global::Rozcestnik;

namespace RadimHub.Modules.Rozcestnik;

public sealed class RozcestnikModule : IModule, IModuleActivationSource, IModuleWorkspaceClose
{
    private Form1? _screen;
    private Mutex? _instance;
    private EventWaitHandle? _activation;
    private RegisteredWaitHandle? _registration;
    private volatile bool _disposed;
    private Task? _shutdown;
    private HubTheme _theme = HubTheme.Dark;
    private readonly string _path;
    private readonly string _mutexName;

    // Retain the actual editor mutex. Re-deriving a location from the production path would select the test mutex.
    internal RadimHub.Restore.IRestoreTarget LocatedTarget() => new RozcestnikLocatedRestoreTarget(new RozcestnikLocation(_path, _mutexName));
    private readonly FolderMetadataProvider? _metadataProvider;
    private readonly Func<IDisposable>? _enterWriter;
    private LinkStore? _store;
    private bool _restoreFrozen;
    internal RozcestnikModule(string dataFile, FolderMetadataProvider metadataProvider) : this(dataFile)
        => _metadataProvider = metadataProvider;
    /// <summary>Production constructor with the shared restore gate taken before every data write.</summary>
    public RozcestnikModule(Func<IDisposable> enterWriter) : this((string?)null, enterWriter) { }
    /// <summary>Provides the shared writer gate with a host-supplied data file.</summary>
    public RozcestnikModule(Func<IDisposable> enterWriter, string dataFile) : this(dataFile, enterWriter) { }
    public bool HostOwnsTray { get; set; }
    public event EventHandler? ActivationRequested;
    public ModuleInfo Info { get; } = new("Rozcestnik", "Pathfinder",
        "Pracovní odkazy a cesty.", "↗",
        ComponentVersion.Of(typeof(RozcestnikModule)), ModuleApi.Version);
    public RozcestnikModule(string? dataFile = null) : this(dataFile, (Func<IDisposable>?)null) { }
    internal RozcestnikModule(string? dataFile, Func<IDisposable>? enterWriter)
    {
        var location = RozcestnikLocation.Of(dataFile);
        _path = location.FilePath;
        _mutexName = location.MutexName;
        _enterWriter = enterWriter;
    }
    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul není inicializován.");
    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        var candidate = new Mutex(true, _mutexName, out bool created);
        if (!created)
        {
            candidate.Dispose();
            throw new IOException("Pathfinder již používá jiná instance. Ukončete samostatný Pathfinder nebo druhý RadimNexus a zkuste modul otevřít znovu.");
        }
        _instance = candidate;
        RozcestnikLease.Open(_mutexName);
        try
        {
            var store = new LinkStore(_path, enterWriter: _enterWriter);
            StoreLoadResult loaded = store.LoadOrCreate();
            if (!loaded.CanEdit) throw new InvalidDataException(loaded.WarningMessage);
            _store = store;
            store.Frozen = _restoreFrozen;
            _screen = new Form1(store, loaded, _metadataProvider, systemIntegration: _mutexName == AppInstance.MutexName, hostOwnsTray: HostOwnsTray) { Dock = DockStyle.Fill };
            _screen.ApplyTheme(_theme);
            _screen.ActivationRequested += (_, _) => ActivationRequested?.Invoke(this, EventArgs.Empty);
            _activation = new EventWaitHandle(false, EventResetMode.AutoReset,
                _mutexName == AppInstance.MutexName ? AppInstance.ActivationEventName : _mutexName + ".Activate");
            _registration = ThreadPool.RegisterWaitForSingleObject(_activation,
                (_, _) => QueueActivation(), null, Timeout.Infinite, false);
        }
        catch
        {
            _screen?.Dispose(); _screen = null;
            _registration?.Unregister(null); _registration = null;
            _activation?.Dispose(); _activation = null;
            _store = null;
            RozcestnikLease.Close(_mutexName);
            _instance.ReleaseMutex(); _instance.Dispose(); _instance = null;
            throw;
        }
    }
    internal void QueueActivation()
    {
        Form1? screen = _screen;
        if (_disposed || screen is null || screen.IsDisposed || screen.Disposing || !screen.IsHandleCreated) return;
        try
        {
            screen.BeginInvoke((Action)(() =>
            {
                if (!_disposed && !screen.IsDisposed && !screen.Disposing && screen.IsHandleCreated)
                    screen.RequestActivation();
            }));
        }
        catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException) { }
    }
    public void ApplyTheme(HubTheme theme)
    {
        if (_disposed || _shutdown is not null) return;
        _theme = theme;
        _screen?.ApplyTheme(theme);
    }
    /// <summary>Tab close (RN-02.1): edits run in modal dialogs, so no unsaved work can exist.</summary>
    public Task<string?> PrepareCloseAsync() => Task.FromResult<string?>(null);

    /// <summary>
    /// Tab close (RN-02.1): ends the working context but keeps the screen. It hosts the session services of Pathfinder (global
    /// hotkey, activation by the standalone launcher and the single-instance lock), which must not end with a
    /// tab. Reopening shows the start view of the same instance.
    /// </summary>
    public Task CloseAsync()
    {
        _screen?.ResetWorkingContext();
        return Task.CompletedTask;
    }

    public Task ShutdownAsync(CancellationToken cancellationToken) =>
        _shutdown ??= _screen?.StopMetadataAsync() ?? Task.CompletedTask;
    public void Dispose()
    {
        if (_disposed) return;
        if (_screen is not null && _shutdown?.IsCompletedSuccessfully != true)
            throw new InvalidOperationException("Nejdříve dokončete ShutdownAsync modulu.");
        _disposed = true;
        _registration?.Unregister(null);
        _activation?.Dispose();
        _screen?.Dispose();
        if (_instance is not null)
        {
            RozcestnikLease.Close(_mutexName);
            _instance.ReleaseMutex(); _instance.Dispose(); _instance = null;
        }
    }

    /// <summary>
    /// Freezes data writes for a restore. Rozcestník edits run in modal dialogs that block the Shell, so no
    /// unresolved draft can exist and the freeze always succeeds. Call on the UI thread; Dispose lifts the freeze.
    /// </summary>
    public IDisposable? TryFreezeForRestore()
    {
        if (_disposed) return null;
        _restoreFrozen = true;
        if (_store is not null) _store.Frozen = true;
        RozcestnikLease.Freeze(_mutexName, true);
        return new RestoreFreeze(this);
    }

    private void Unfreeze()
    {
        _restoreFrozen = false;
        if (_store is not null) _store.Frozen = false;
        RozcestnikLease.Freeze(_mutexName, false);
    }

    private sealed class RestoreFreeze(RozcestnikModule module) : IDisposable
    {
        private int _done;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0) module.Unfreeze();
        }
    }
}
