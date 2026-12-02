using RadimHub.Contracts;
using RadimHub.Modules.Kalendar.UI;

namespace RadimHub.Modules.Kalendar;

public sealed class KalendarModule : IModule
{
    internal const string Id = "Kalendar";
    private readonly TimeProvider _time;
    private readonly Func<string, string, bool>? _offerCopy;
    private KalendarWorkspace? _screen;
    private HubTheme _theme;
    private Task? _shutdown;
    private bool _disposed;

    public KalendarModule() : this(TimeProvider.System, null) { }

    /// <summary>Pro testy: vlastní čas a odpověď na nabídku zkopírování neuloženého textu.</summary>
    internal KalendarModule(TimeProvider time, Func<string, string, bool>? offerCopy)
    {
        _time = time;
        _offerCopy = offerCopy;
    }

    public ModuleInfo Info { get; } = new(Id, "Kalendář",
        "Týdenní kalendář s rychlým zápisem poznámek: volno, home office, lékař a další.", "▦",
        ComponentVersion.Of(typeof(KalendarModule)), ModuleApi.Version);

    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul není inicializován.");

    internal KalendarWorkspace? Workspace => _screen;

    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        _screen = new KalendarWorkspace(context.DataDirectory, _time, _offerCopy);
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
