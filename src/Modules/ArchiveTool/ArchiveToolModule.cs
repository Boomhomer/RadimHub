using RadimHub.ArchiveProcessing;
using RadimHub.Contracts;
using RadimHub.Modules.ArchiveTool.Data;
using RadimHub.Modules.ArchiveTool.UI;

namespace RadimHub.Modules.ArchiveTool;

/// <summary>
/// Singularity 1.0 (RH-048, technical ID ArchiveTool): ZIP/ZIP64 compression, safe extraction,
/// virtualized archive browsing, integrity verification, profiles and AT-B-RV-01 recovery.
/// </summary>
public sealed class ArchiveToolModule : IModule, IModuleWorkspaceClose
{
    public const string Id = ArchiveToolServices.ComponentId;

    private readonly ArchiveToolServices _services;
    private readonly string _recoveryDirectory;
    private ArchiveToolWorkspace? _screen;
    private HubTheme _theme = HubTheme.Dark;
    private bool _disposed, _frozen;

    public ArchiveToolModule(ArchiveToolServices services, string localRecoveryRoot)
    {
        _services = services;
        _recoveryDirectory = Path.Combine(localRecoveryRoot, Id, "recovery");
    }

    public ModuleInfo Info { get; } = new(
        Id,
        "Singularity",
        "Komprese a správa archivů",
        "🗜",
        ComponentVersion.Of(typeof(ArchiveToolModule)),
        ModuleApi.Version);

    public UserControl Screen => _screen ?? throw new InvalidOperationException("Modul Singularity není inicializován.");
    internal ArchiveToolWorkspace? Workspace => _screen;
    internal ArchiveToolServices Services => _services;
    internal string RecoveryDirectory => _recoveryDirectory;

    public void Initialize(ModuleContext context)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_screen is not null) return;
        var recovery = new RecoveryStore(_recoveryDirectory);
        _screen = new ArchiveToolWorkspace(_services, recovery, context.Tasks);
        _screen.ApplyTheme(_theme == HubTheme.Dark);
        if (_frozen) _screen.Enabled = false;
    }

    public void ApplyTheme(HubTheme theme)
    {
        if (_disposed) return;
        _theme = theme;
        _screen?.ApplyTheme(theme == HubTheme.Dark);
    }

    public bool IsRunning => _screen is { IsRunning: true };

    public Task<string?> PrepareCloseAsync()
    {
        if (_screen is { IsRunning: true })
            return Task.FromResult<string?>("Singularity právě provádí archivní operaci. Počkejte na její dokončení nebo ji zrušte.");
        return Task.FromResult<string?>(null);
    }

    public Task CloseAsync()
    {
        if (_screen is { } screen)
        {
            _screen = null;
            screen.Dispose();
        }
        return Task.CompletedTask;
    }

    public IDisposable? TryFreezeForRestore()
    {
        if (_screen is { IsRunning: true }) return null;
        _frozen = true;
        if (_screen is { IsDisposed: false }) _screen.Enabled = false;
        return new FreezeHandle(this);
    }

    private sealed class FreezeHandle(ArchiveToolModule owner) : IDisposable
    {
        private bool _released;
        public void Dispose()
        {
            if (_released) return;
            _released = true;
            owner._frozen = false;
            if (owner._screen is { IsDisposed: false }) owner._screen.Enabled = true;
        }
    }

    public Task ShutdownAsync(CancellationToken cancellationToken)
    {
        if (_screen is { } screen)
        {
            screen.CancelActiveJob();
            _screen = null;
            screen.Dispose();
        }
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _screen?.Dispose();
        _screen = null;
    }
}
