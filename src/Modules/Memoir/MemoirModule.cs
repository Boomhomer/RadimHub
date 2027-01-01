using RadimHub.Contracts;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;

namespace RadimHub.Modules.Memoir;

/// <summary>
/// Memoir (RH-079): notebooks, pages, text blocks and sticky notes in one local JSON file. The tab close saves pending
/// changes and keeps the tab open when that fails; shutdown saves them and offers the changed text when it cannot.
/// MEM-02: the module owns one <see cref="MemoirSession"/> for the whole run, shared by its workspace and the Home board,
/// so closing the tab never disables the pinned notes and both editors always show the same current notes.
/// </summary>
public sealed class MemoirModule : IModule, IModuleWorkspaceClose
{
    internal const string Id = MemoirWorkspace.ModuleId;
    private readonly Func<IDisposable>? _enterWriter;
    private readonly Func<string, string, bool>? _offerCopy;
    private MemoirSession? _session;
    private MemoirWorkspace? _screen;
    private MemoirHomeBoard? _board;
    private HubTheme _theme;
    private bool _shutdown, _disposed, _frozenEmpty;

    public MemoirModule() : this(null, null) { }

    /// <summary>Module whose writes pass the shared restore gate.</summary>
    public MemoirModule(Func<IDisposable> enterWriter) : this(enterWriter, null) { }

    /// <summary>Tests: an answer to the clipboard offer after a failed shutdown save.</summary>
    internal MemoirModule(Func<IDisposable>? enterWriter, Func<string, string, bool>? offerCopy)
    {
        _enterWriter = enterWriter;
        _offerCopy = offerCopy;
    }

    public ModuleInfo Info { get; } = new(Id, "Memoir", "Poznámkové bloky, stránky a barevné lístky.", "✎",
        ComponentVersion.Of(typeof(MemoirModule)), ModuleApi.Version);

    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul není inicializován.");

    internal MemoirWorkspace? Workspace => _screen;
    internal MemoirSession? Session => _session;
    internal MemoirHomeBoard? Board => _board;

    private MemoirSession Ensure(string dataDirectory)
    {
        if (_session is not null) return _session;
        _session = new MemoirSession(dataDirectory, _enterWriter);
        // A restore froze the module before anything was loaded: the new session starts frozen as well.
        if (_frozenEmpty) _session.TryFreeze();
        return _session;
    }

    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        _screen = new MemoirWorkspace(Ensure(context.DataDirectory), _offerCopy ?? OfferCopy);
        _screen.ApplyTheme(_theme == HubTheme.Dark);
    }

    /// <summary>
    /// The pinned notes for Home (MEM-02B): one board over the module's shared notes. <paramref name="openModule"/> opens the
    /// Memoir tab; the board then shows the chosen note there. Reading the notes does not create the data folder.
    /// </summary>
    public MemoirHomeBoard CreateHomeBoard(string dataDirectory, Action openModule)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_board is not null) return _board;
        _board = new MemoirHomeBoard(Ensure(dataDirectory), note =>
        {
            openModule();
            _screen?.RevealNote(note);
        }, openModule);
        _board.ApplyTheme(_theme == HubTheme.Dark, _board.BackColor);
        return _board;
    }

    public void ApplyTheme(HubTheme theme)
    {
        if (_disposed || _shutdown) return;
        _theme = theme;
        _screen?.ApplyTheme(theme == HubTheme.Dark);
    }

    /// <summary>Opens a specific page in the active Memoir workspace (used by Shell Command Palette).</summary>
    public void OpenPageById(Guid pageId)
    {
        if (_screen is null || _session is null) return;
        if (_session.Document.FindPage(pageId) is { Page: { } page })
            _screen.OpenPage(page);
    }

    public Task<string?> PrepareCloseAsync() => Task.FromResult(_screen is null ? null : _session?.PrepareClose());

    /// <summary>Tab close: the workspace goes, the shared notes (and the Home board) stay.</summary>
    public Task CloseAsync()
    {
        if (_screen is { } screen)
        {
            _session?.Flush();
            _screen = null;
            screen.Dispose();
        }
        return Task.CompletedTask;
    }

    /// <summary>Application exit, also from Home when the Memoir tab was never opened. Runs once.</summary>
    public void StopNotes()
    {
        if (_shutdown) return;
        _shutdown = true;
        _session?.Stop(_offerCopy ?? OfferCopy);
    }

    public Task ShutdownAsync(CancellationToken cancellationToken)
    {
        StopNotes();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Before a backup (MEM-02C): saves what was typed in Memoir or on Home. Guidance when the changes cannot be saved, so a
    /// backup is never reported for notes that only exist in memory.
    /// </summary>
    public string? SaveForBackup() => _session?.SaveForBackup();

    /// <summary>
    /// Before a restore, on the UI thread: saves pending changes and freezes every Memoir editor (read-only, no writes). Null
    /// refuses the restore while changes stay unsaved. Releasing the freeze after a restore that did not run allows writing
    /// again; after a committed restore the application restarts without saving.
    /// </summary>
    public IDisposable? TryFreezeForRestore()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_session is not null) return _session.TryFreeze();
        if (_frozenEmpty) throw new InvalidOperationException("Memoir je už zmrazený kvůli obnově.");
        _frozenEmpty = true;
        return new EmptyFreeze(this);
    }

    private sealed class EmptyFreeze(MemoirModule owner) : IDisposable
    {
        private bool _released;
        public void Dispose()
        {
            if (_released) return;
            _released = true;
            owner._frozenEmpty = false;
            // A session created during the freeze was frozen with it; release it the same way.
            if (owner._session is { Frozen: true } session) session.ReleaseFreeze();
        }
    }

    private static bool OfferCopy(string text, string error) =>
        MessageBox.Show("Poznámky Memoiru se nepodařilo uložit.\n\n" + error + "\n\nZkopírovat text změněných stránek do schránky?",
            "Memoir", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _screen?.Dispose();
        _session?.Dispose();
    }
}
