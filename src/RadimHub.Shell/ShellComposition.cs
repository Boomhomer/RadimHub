using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;

namespace RadimHub.Shell;

/// <summary>
/// The production composition of the Shell (SPB-07E.3): the registry of all five components, the recovery lifecycle with
/// restore enabled, the startup recovery before any editor exists and one writer gate for every participating writer.
/// Construction runs the startup recovery; <see cref="Startup"/> says whether editors may open.
/// </summary>
internal sealed class ShellComposition
{
    private readonly string? _rozcestnikFile;

    private ShellComposition(HubPaths paths, string? rozcestnikFile, TaskService tasks, RestoreGate gate)
    {
        Paths = paths;
        _rozcestnikFile = rozcestnikFile;
        Tasks = tasks;
        Registry = new ComponentRegistry(HubComponents.Providers(paths, rozcestnikFile));
        Lifecycle = new RecoveryLifecycle(gate, Registry, HubComponents.Required, tasks, enableRestore: true);
        // Recovery runs before any editor, profile library or settings store of this session is created.
        Startup = RecoveryStartup.Start(Lifecycle, () => new object()).Result;
        ImageConverter = new ImageConverterServices(paths.ModuleDirectory(BackupComponentIds.ImageConverter), Lifecycle.EnterWriter);
    }

    public HubPaths Paths { get; }
    public TaskService Tasks { get; }
    public ComponentRegistry Registry { get; }
    public RecoveryLifecycle Lifecycle { get; }
    public RestoreResult Startup { get; }
    public ImageConverterServices ImageConverter { get; }

    /// <summary>The migration copies of the XML catalog live under the private recovery root and inherit its ACL.</summary>
    public string MigrationDirectory => Path.Combine(RecoveryStartup.LocalRoot(Paths), "catalog-migration");

    /// <summary>
    /// Creates the RadimHub data root, the private recovery root and runs the startup recovery. An unusable recovery root
    /// (not a fixed local NTFS volume, redirected or with foreign ACL) throws <see cref="IOException"/> or
    /// <see cref="UnauthorizedAccessException"/>; the caller opens no editor then.
    /// </summary>
    /// <param name="rozcestnikFile">Null uses the original Rozcestník location; tests pass an isolated file.</param>
    public static ShellComposition Start(HubPaths paths, string? rozcestnikFile = null)
    {
        Directory.CreateDirectory(paths.Root);
        var gate = new RestoreGate(RecoveryStartup.LocalRoot(paths));
        var tasks = new TaskService();
        try { return new ShellComposition(paths, rozcestnikFile, tasks, gate); }
        catch { tasks.Dispose(); throw; }
    }

    /// <summary>Editors open only after a startup recovery that left no blocked or deferred state.</summary>
    public bool CanOpenEditors => !Startup.RequiresRecovery;

    /// <summary>Every module writes its stores through the shared gate; XML Feed Explorer migrates v14 under it.</summary>
    /// <param name="rozcestnik">Tests pass a Rozcestník over an isolated file; production uses the original location.</param>
    public ModuleHost CreateHost(IModule? rozcestnik = null)
    {
        if (!CanOpenEditors) throw new InvalidOperationException("Zotavení nedovoluje otevřít editory.");
        if (rozcestnik is null && _rozcestnikFile is not null)
            throw new InvalidOperationException("Izolovaný Rozcestník vyžaduje modul nad stejným souborem.");
        return new ModuleHost(
        [
            rozcestnik ?? new RozcestnikModule(Lifecycle.EnterWriter),
            new ImageConverterModule(ImageConverter),
            new XmlFeedExplorerModule(Lifecycle.EnterWriter, MigrationDirectory),
            new KalendarModule(Lifecycle.EnterWriter)
        ], Paths, Tasks);
    }

    public ShellSettingsStore CreateSettingsStore() => new(Paths.ShellDirectory, Lifecycle.EnterWriter);

    /// <summary>The text shown when the startup recovery keeps the editors closed or finished an interrupted restore.</summary>
    public string? StartupMessage => Startup.Outcome switch
    {
        RestoreOutcome.Blocked => "Blocked · při startu se nepodařilo bezpečně dokončit přerušenou obnovu dat. RadimHub neotevřel žádné editory " +
            "a další zápisy jsou zablokované. Evidence obnovy zůstala zachována v místní složce Recovery.",
        RestoreOutcome.Deferred => "Zotavení přerušené obnovy je dočasně nedostupné, protože některé úložiště používá jiný program. " +
            "RadimHub neotevřel žádné editory. Zavřete ostatní programy a spusťte RadimHub znovu.",
        RestoreOutcome.RolledBack => "Při startu bylo dokončeno zotavení přerušené obnovy: původní data byla obnovena.",
        RestoreOutcome.Committed => "Při startu bylo dokončeno zotavení přerušené obnovy: obnovená data jsou platná.",
        _ => null
    };
}
