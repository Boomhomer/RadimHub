using RadimHub.Contracts;
using RadimHub.Modules.Memoir.UI;

namespace RadimHub.Modules.Memoir;

/// <summary>
/// Memoir (RH-079): notebooks, pages, text blocks and sticky notes in one local JSON file. The tab close saves pending
/// changes and keeps the tab open when that fails; shutdown saves them and offers the changed text when it cannot.
/// </summary>
public sealed class MemoirModule : IModule, IModuleWorkspaceClose
{
    internal const string Id = MemoirWorkspace.ModuleId;
    private readonly Func<IDisposable>? _enterWriter;
    private readonly Func<string, string, bool>? _offerCopy;
    private MemoirWorkspace? _screen;
    private HubTheme _theme;
    private bool _shutdown, _disposed;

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

    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        _screen = new MemoirWorkspace(context.DataDirectory, _enterWriter, _offerCopy);
        _screen.ApplyTheme(_theme == HubTheme.Dark);
    }

    public void ApplyTheme(HubTheme theme)
    {
        if (_disposed || _shutdown) return;
        _theme = theme;
        _screen?.ApplyTheme(theme == HubTheme.Dark);
    }

    public Task<string?> PrepareCloseAsync() => Task.FromResult(_screen?.PrepareClose());

    public Task CloseAsync()
    {
        if (_screen is { } screen)
        {
            screen.Stop();
            _screen = null;
            screen.Dispose();
        }
        return Task.CompletedTask;
    }

    public Task ShutdownAsync(CancellationToken cancellationToken)
    {
        if (!_shutdown) { _shutdown = true; _screen?.Stop(); }
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _screen?.Dispose();
    }
}
