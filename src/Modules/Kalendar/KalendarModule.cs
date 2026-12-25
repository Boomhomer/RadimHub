using RadimHub.Contracts;
using RadimHub.Modules.Kalendar.UI;

namespace RadimHub.Modules.Kalendar;

public sealed class KalendarModule : IModule, IModuleWorkspaceClose
{
    internal const string Id = "Kalendar";
    private readonly TimeProvider _time;
    private readonly Func<string, string, bool>? _offerCopy;
    private readonly Func<IDisposable>? _enterWriter;
    private bool _restoreFrozen;
    private KalendarWorkspace? _screen;
    private HubTheme _theme;
    private Task? _shutdown;
    private bool _disposed;

    public KalendarModule() : this(TimeProvider.System, null) { }

    /// <summary>Modul se společnou bránou obnovy pro všechny zápisy kalendáře.</summary>
    public KalendarModule(Func<IDisposable> enterWriter) : this(TimeProvider.System, null, enterWriter) { }

    /// <summary>Pro testy: vlastní čas a odpověď na nabídku zkopírování neuloženého textu.</summary>
    internal KalendarModule(TimeProvider time, Func<string, string, bool>? offerCopy, Func<IDisposable>? enterWriter = null)
    {
        _time = time;
        _offerCopy = offerCopy;
        _enterWriter = enterWriter;
    }

    public ModuleInfo Info { get; } = new(Id, "Calendar",
        "Poznámky a plánování.", "▦",
        ComponentVersion.Of(typeof(KalendarModule)), ModuleApi.Version);

    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul není inicializován.");

    internal KalendarWorkspace? Workspace => _screen;

    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        _screen = new KalendarWorkspace(context.DataDirectory, _time, _offerCopy, _enterWriter);
        _screen.ApplyTheme(_theme);
        if (_restoreFrozen) _screen.TryFreezeForRestore();
    }

    /// <summary>
    /// SPB-V2-CLEANUP-00: jen čtení na UI vlákně – otevřený editor obsahuje rozepsanou neuloženou poznámku, kterou ruční
    /// záloha nezahrne. Nic neukládá ani nemění.
    /// </summary>
    public bool HasUnsavedNote => _screen is { IsDisposed: false } screen && screen.HasUnsavedNote;

    /// <summary>Commits an unsaved note/event without interactive prompt (unified app close, PLAT-F01).</summary>
    public string? SaveForAppClose() => _screen is { IsDisposed: false } screen ? screen.SaveForAppClose() : null;

    /// <summary>Discards an unsaved note/event after explicit user confirmation (PLAT-F01).</summary>
    public void DiscardForAppClose() { if (_screen is { IsDisposed: false } screen) screen.DiscardForAppClose(); }

    /// <summary>
    /// Volá se na UI vlákně před obnovou dat. Vrátí null, pokud editor obsahuje neuložený
    /// text; ten zůstane beze změny. Uvolnění zámku (Dispose) po neprovedené obnově zápis
    /// znovu povolí. Po dokončené obnově se zámek neuvolňuje a modul se zavírá bez ukládání.
    /// </summary>
    public IDisposable? TryFreezeForRestore()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_restoreFrozen) throw new InvalidOperationException("Calendar je už zmrazený kvůli obnově.");
        if (_screen is not null && !_screen.TryFreezeForRestore()) return null;
        _restoreFrozen = true;
        return new RestoreFreeze(this);
    }

    private sealed class RestoreFreeze(KalendarModule owner) : IDisposable
    {
        private int _released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0) return;
            KalendarWorkspace? screen = owner._screen;
            if (screen is null || screen.IsDisposed) { owner._restoreFrozen = false; return; }
            void Release() { owner._restoreFrozen = false; if (!screen.IsDisposed) screen.UnfreezeAfterRestore(); }
            if (screen.InvokeRequired) screen.BeginInvoke(Release);
            else Release();
        }
    }

    /// <summary>Tab close (RN-02.1): a typed note is committed like on Enter; a failed save keeps the tab open.</summary>
    public Task<string?> PrepareCloseAsync() => Task.FromResult(_screen?.PrepareClose());

    /// <summary>Tab close (RN-02.1): stops the workspace timers and releases the screen; the next open creates a new one.</summary>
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
}
