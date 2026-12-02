using RadimHub.Contracts;

namespace RadimHub.Modules.XmlFeedExplorer;

public sealed class XmlFeedExplorerModule : IModule
{
    internal const string Id = "XmlFeedExplorer";
    private ExplorerWorkspace? _screen;
    private HubTheme _theme;
    private Task? _shutdown;
    private bool _disposed;

    public ModuleInfo Info { get; } = new(Id, "XML Feed Explorer",
        "Prohlížení, vyhledávání, porovnávání a automatická aktualizace XML feedů.", "⌕",
        ComponentVersion.Of(typeof(XmlFeedExplorerModule)), ModuleApi.Version);
    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul není inicializován.");

    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        _screen = new ExplorerWorkspace(context);
        _screen.ApplyTheme(_theme);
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
