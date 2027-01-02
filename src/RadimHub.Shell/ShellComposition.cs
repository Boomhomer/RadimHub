using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Mastermind;
using RadimHub.Modules.Arcade;
using RadimHub.Modules.ArchiveTool;
using RadimHub.Modules.ArchiveTool.Data;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Cookbook;
using RadimHub.Modules.Harvester;
using RadimHub.Modules.Harvester.Data;
using RadimHub.Modules.Memoir;
using RadimHub.Modules.PdfConverter;
using RadimHub.Modules.PdfConverter.Data;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.Shell.UI;

namespace RadimHub.Shell;

/// <summary>
/// The production composition of the Shell (SPB-07E.3): the registry of all components, the recovery lifecycle with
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
        // The approval is read lazily at every XML capture; it writes through the lifecycle created below.
        XmlApproval = new XmlBackupApprovalStore(paths, () => Lifecycle!.EnterWriter());
        Registry = new ComponentRegistry(HubComponents.Providers(paths, rozcestnikFile, XmlApproval.Approved));
        Lifecycle = new RecoveryLifecycle(gate, Registry, HubComponents.Required, tasks, enableRestore: true);
        // SPB-V2-ACTIVATE-RELEASE: the four participants of the Prism set join the planner before the startup recovery, so
        // a V2 Prism transaction and the recovery of its journal use one registration (as in CLOSE FIN-6).
        Lifecycle.Planner.AddPrismSet(ImageConverterTransfer.RestoreSet(paths.ModuleDirectory(BackupComponentIds.ImageConverter)));
        // Recovery runs before any editor, profile library or settings store of this session is created.
        Startup = RecoveryStartup.Start(Lifecycle, () => new object()).Result;
        ImageConverter = new ImageConverterServices(paths.ModuleDirectory(BackupComponentIds.ImageConverter), Lifecycle.EnterWriter);
        ArchiveTool = new ArchiveToolServices(paths.ModuleDirectory(ArchiveToolModule.Id), Lifecycle.EnterWriter);
        Scribe = new ScribeServices(paths.ModuleDirectory(ScribeServices.ComponentId), Lifecycle.EnterWriter);
    }

    public HubPaths Paths { get; }
    public TaskService Tasks { get; }
    public ComponentRegistry Registry { get; }
    public RecoveryLifecycle Lifecycle { get; }
    public RestoreResult Startup { get; }
    public ImageConverterServices ImageConverter { get; }
    public ArchiveToolServices ArchiveTool { get; }
    public ScribeServices Scribe { get; }
    /// <summary>Tests replace the downloads of Harvester; null uses the network.</summary>
    internal HarvestRunner? HarvestRunner { get; set; }
    internal SiteChecker? SiteChecker { get; set; }
    public XmlBackupApprovalStore XmlApproval { get; }
    public BackupScheduleStore ScheduleStore => _schedule ??= new(Paths, Lifecycle.EnterWriter);
    private BackupScheduleStore? _schedule;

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

    /// <summary>How long a restore waits for the frozen modules and their tasks to drain before it is refused.</summary>
    public static TimeSpan DrainTimeout { get; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The former V1 automatic backups (SPB-V2-CLEANUP: no longer created, read or removed; user files stay as they are).
    /// </summary>
    public string AutomaticBackupDirectory => Path.Combine(Paths.Root, "Backups", "Automatic");

    /// <summary>The root of Backup V2 in the RadimHub data root (archives, staging and the managed evidence).</summary>
    public string BackupDirectory => Path.Combine(Paths.Root, "Backups", "V2");

    /// <summary>The background timer of the automatic V2 backups of the Shell created last by <see cref="CreateShell"/>.</summary>
    public ShellBackupScheduler? Scheduler { get; private set; }

    /// <summary>Set when the Shell closed for the controlled restart after a committed restore.</summary>
    public bool RestartRequested { get; private set; }

    /// <summary>
    /// The production Shell: every module writes its stores through the shared gate and XML Feed Explorer migrates v14
    /// under it; the Settings pages back up and restore through the recovery lifecycle with the Shell's editors.
    /// </summary>
    /// <param name="rozcestnik">Tests pass a Rozcestník over an isolated file; production uses the original location.</param>
    public MainForm CreateShell(RozcestnikModule? rozcestnik = null)
    {
        if (!CanOpenEditors) throw new InvalidOperationException("Zotavení nedovoluje otevřít editory.");
        if (rozcestnik is null && _rozcestnikFile is not null)
            throw new InvalidOperationException("Izolovaný Pathfinder vyžaduje modul nad stejným souborem.");
        rozcestnik ??= new RozcestnikModule(Lifecycle.EnterWriter);
        rozcestnik.HostOwnsTray = true;
        var image = new ImageConverterModule(ImageConverter);
        var xml = new XmlFeedExplorerModule(Lifecycle.EnterWriter, MigrationDirectory);
        var kalendar = new KalendarModule(Lifecycle.EnterWriter);
        // RH-079: Memoir writes through the shared gate; MEM-02 adds its Home board, backup and restore freeze.
        var memoir = new MemoirModule(Lifecycle.EnterWriter);
        var mastermind = new MastermindModule(Lifecycle.EnterWriter);
        var archiveTool = new ArchiveToolModule(ArchiveTool, RecoveryStartup.LocalRoot(Paths));
        // AR-04: Heritage (ID Archivist). AR-07A: its catalogues are a component of Backup V2, the originals are not.
        var archivist = new ArchivistModule(Lifecycle.EnterWriter);
        var scribe = new ScribeModule(Scribe);
        var cookbook = new CookbookModule(Lifecycle.EnterWriter);
        var harvester = new HarvesterModule(new HarvesterServices(Paths.ModuleDirectory(HarvesterServices.ComponentId), Lifecycle.EnterWriter, HarvestRunner, SiteChecker));
        var arcade = new ArcadeModule(Lifecycle.EnterWriter);
        var host = new ModuleHost([rozcestnik, image, xml, kalendar, memoir, mastermind, archiveTool, archivist, scribe, cookbook, harvester, arcade], Paths, Tasks);
        var settings = CreateSettingsStore();
        MainForm? form = null;
        var editors = new ShellRestoreEditors(
        [
            new(BackupComponentIds.Rozcestnik, false, "Pathfinder nelze zmrazit.", () => Hold(rozcestnik.TryFreezeForRestore())),
            new(BackupComponentIds.ImageConverter, true,
                "Prism zpracovává dávku nebo export, má otevřená rozšířená nastavení, nebo jeho pracovní nastavení " +
                "nelze uložit. Dokončete nebo zrušte práci v modulu, připravte nový náhled a obnovu spusťte znovu.",
                () => Hold(image.TryFreezeForRestore())),
            new(BackupComponentIds.XmlFeedExplorer, false,
                "Modul Synapse má otevřené okno, které může obsahovat neuloženou práci, nebo ještě ukládá nastavení pracovní " +
                "plochy. Zavřete okno, chvíli počkejte a obnovu spusťte znovu.",
                () => xml.TryFreezeForRestore() is { } frozen ? (frozen, frozen.Drained) : null),
            new(BackupComponentIds.Kalendar, true,
                "Calendar má rozepsanou poznámku. Dokončete ji nebo ji zrušte a obnovu spusťte znovu.",
                () => Hold(kalendar.TryFreezeForRestore())),
            // MEM-02C: always frozen (a committed restore restarts and would discard unsaved notes typed in Memoir or on Home).
            new(BackupComponentIds.Memoir, true,
                "Memoir má neuložené změny poznámek, které se nepodařilo uložit. Vyřešte chybu zápisu (stav uložení v Memoiru " +
                "nebo na Domů) a obnovu spusťte znovu.",
                () => Hold(memoir.TryFreezeForRestore())),
            new(MastermindModule.Id, true,
                "Mastermind má neuložené změny mapy. Před obnovou mapu uložte nebo zavřete.",
                () => Hold(mastermind.TryFreezeForRestore())),
            new(ArchiveToolModule.Id, true,
                "Singularity právě provádí archivní operaci. Dokončete ji nebo zrušte a obnovu spusťte znovu.",
                () => Hold(archiveTool.TryFreezeForRestore())),
            // AR-07A: a restore replaces all catalogues, and the restart after any restore would discard a draft being written.
            new(ArchivistModule.Id, true,
                "Heritage má rozepsaný záznam, otevřené okno nebo právě pracuje s katalogem. Záznam uložte nebo zahoďte, práci " +
                "nechte dokončit a obnovu spusťte znovu.",
                () => Hold(archivist.TryFreezeForRestore())),
            new(ScribeModule.Id, true,
                "Scribe právě převádí PDF. Nechte převod dokončit nebo ho zrušte a obnovu spusťte znovu.",
                () => Hold(scribe.TryFreezeForRestore())),
            new(CookbookModule.Id, true,
                "Cookbook má rozepsaný recept. Uložte ho nebo zahoďte a obnovu spusťte znovu.",
                () => Hold(cookbook.TryFreezeForRestore())),
            new(HarvesterModule.Id, true,
                "Harvester právě stahuje. Nechte stahování dokončit nebo ho zrušte a obnovu spusťte znovu.",
                () => Hold(harvester.TryFreezeForRestore())),
            new(ArcadeModule.Id, true,
                "Arcade ukládá rozehranou hru. Zkuste obnovu spustit znovu.",
                () => Hold(arcade.TryFreezeForRestore()))
        ], () =>
        {
            // A committed restore: the old instance saves nothing more, the next start reads the restored data.
            settings.Retire();
            return form?.CloseWithoutSavingAsync() ?? Task.FromResult(false);
        }, () => FaultedRestoreGuidance(host));
        RestoreEditors = editors;
        var approval = SettingsXmlApproval.Production(Paths.ModuleDirectory(BackupComponentIds.XmlFeedExplorer), XmlApproval);
        var scheduler = Scheduler = new ShellBackupScheduler();
        // A faulted module refuses already here, before any draft is saved (RN-02.1); the freeze refuses again.
        Func<IReadOnlyCollection<string>, Task<string?>> prepare =
            _ => FaultedRestoreGuidance(host) is { } faulted ? Task.FromResult<string?>(faulted) : SaveDraftsAsync(image, xml, memoir);
        // SPB-V2-ACTIVATE-RELEASE: the production Backup V2 over this composition (the only production entry into V2). It
        // shares the gate, planner, engine, editors and restart; SPB-V2-CLEANUP: it is the only global backup and scheduler.
        var v2 = new BackupV2.V2Live(Paths, Lifecycle, Backup, Tasks, editors, approval, prepare, RestartAsync, settings.Retire)
        {
            SaveMemoir = memoir.SaveForBackup,
            CalendarDraft = () => kalendar.HasUnsavedNote
        };
        // HER-142-01: Heritage never triggers Shell Backup V2 (ArchiveCatalogs stays null); CatalogBackups is used
        // read-only for backup age diagnostics and legacy v1 R4 archive lookup.
        archivist.CatalogBackups = v2;
        scheduler.Managed = () => v2.CheckScheduledAsync(() => Lifecycle.CanRestore);
        var adapters = new SettingsAdapters([], Synthetic: false)
        {
            StorageUsage = () => ShellStorageUsage.Measure(RecoveryStartup.LocalRoot(Paths), BackupDirectory, Paths.Root),
            ReadRecoveryDiagnostics = () => ShellRecoveryDiagnostics.Read(Lifecycle),
            ExportRecoveryDiagnostics = (folder, snapshot) => ShellRecoveryDiagnostics.ExportSafeDiagnostic(Lifecycle, snapshot, folder),
            DataRoot = Paths.Root,
            ReadPathfinder = () => RozcestnikTransfer.Read(_rozcestnikFile),
            V2Pages = v2.Pages,
            V2Work = v2.Attach
        };
        V2 = v2;
        // The home overview (RN-03.1) reads only: the Calendar file without opening the module and the evidence of the
        // automatic V2 backups. Nothing here creates, writes or backs up.
        var homeSources = new HomeSources(
            () => CalendarTransfer.Read(Paths.ModuleDirectory(BackupComponentIds.Kalendar)),
            () =>
            {
                var managed = v2.ReadAutomaticStatus();
                return new BackupReading(managed.Status, managed.Verified);
            });
        scheduler.Changed += homeSources.NotifyBackups;
        form = new MainForm(host, Tasks, settings, adapters, HubComponents.Families(ImageConverter, ArchiveTool, Scribe), homeSources,
            new HomeNotes(memoir, Paths.ModuleDirectory(BackupComponentIds.Memoir)));
        form.ShutdownPlan = CreateShutdownPlan(form, image, xml, kalendar, memoir, mastermind, archiveTool, archivist, cookbook);
        editors.Attach(form);
        // The UI thread also pumps the timer when the first window stays hidden.
#if !CAL_EVT_CANDIDATE
        scheduler.Start();
#endif
        form.FormClosed += (_, _) => scheduler.Dispose();
        return form;
    }

    // Before planning and again before applying: the drafts the modules can save are saved while writing is allowed.
    private static async Task<string?> SaveDraftsAsync(ImageConverterModule image, XmlFeedExplorerModule xml, MemoirModule memoir)
    {
        if (memoir.SaveForBackup() is { } notes) return notes;
        if (image.SaveDraftForRestore() is { } problem)
            return "Pracovní nastavení Prismu nelze uložit: " + problem + " Opravte ho v modulu a akci opakujte.";
        return await xml.SaveDraftForRestoreAsync() is { } unsaved ? unsaved + " Chvíli počkejte a akci opakujte." : null;
    }

    /// <summary>
    /// Builds the unified non-destructive two-phase shutdown plan across all 8 modules and Memoir Home notes (PLAT-F01).
    /// </summary>
    internal static ShellShutdownPlan CreateShutdownPlan(
        MainForm form,
        ImageConverterModule image,
        XmlFeedExplorerModule xml,
        KalendarModule kalendar,
        MemoirModule memoir,
        MastermindModule mastermind,
        ArchiveToolModule archiveTool,
        ArchivistModule archivist,
        CookbookModule? cookbook = null) => new()
    {
        CheckBlockers = () =>
        {
            var blockers = new List<string>();
            if (image.BlockingCloseReason is { } prismReason) blockers.Add(prismReason);
            if (xml.BlockingCloseReason is { } xmlReason) blockers.Add(xmlReason);
            if (archiveTool.IsRunning) blockers.Add("Singularity právě provádí archivní operaci.");
            if (archivist.BlockingCloseReason is { } archReason) blockers.Add(archReason);
            return blockers;
        },
        FlushAutoSavedAsync = async () =>
        {
            if (memoir.SaveForBackup() is { } memoirErr) return "Poznámky Memoiru se nepodařilo uložit: " + memoirErr;
            if (image.SaveDraftForRestore() is { } prismErr) return "Pracovní nastavení Prismu se nepodařilo uložit: " + prismErr;
            if (await xml.SaveDraftForRestoreAsync() is { } xmlErr) return "Pracovní nastavení Synapse se nepodařilo uložit: " + xmlErr;
            return null;
        },
        InspectDirtyEditors = () =>
        {
            var dirty = new List<string>();
            if (kalendar.HasUnsavedNote) dirty.Add("Calendar");
            if (mastermind.HasUnsavedChanges) dirty.Add("Mastermind");
            if (archivist.HasUnsavedChanges) dirty.Add("Heritage");
            if (cookbook is { HasUnsavedChanges: true }) dirty.Add("Cookbook");
            return dirty;
        },
        SaveDirtyEditorsAsync = async () =>
        {
            if (kalendar.HasUnsavedNote && kalendar.SaveForAppClose() is { } calErr)
                return "Calendar: " + calErr;
            if (mastermind.HasUnsavedChanges && !mastermind.SaveForAppClose())
                return "Mastermind: změny mapy se nepodařilo uložit.";
            if (archivist.HasUnsavedChanges && !await archivist.SaveForAppCloseAsync())
                return "Heritage: rozepsaný záznam nebo nastavení tisku se nepodařilo uložit.";
            if (cookbook is { HasUnsavedChanges: true } && cookbook.SaveForAppClose() is { } recipeErr) return "Cookbook: " + recipeErr;
            return null;
        },
        DiscardDirtyEditors = () =>
        {
            kalendar.DiscardForAppClose();
            mastermind.DiscardForAppClose();
            archivist.DiscardForAppClose();
            cookbook?.DiscardForAppClose();
        },
        ChooseWorkAction = prompt => ShellShutdownPlan.DefaultWorkDialog(form, prompt),
        ChooseDraftAction = prompt => ShellShutdownPlan.DefaultDraftDialog(form, prompt),
        NotifyRefusal = reason => MessageBox.Show(form, reason, "Ukončení RadimNexusu", MessageBoxButtons.OK, MessageBoxIcon.Warning)
    };

    private BackupEngine Backup => _backup ??= new BackupEngine(Registry.Backups, timeProvider: null, Lifecycle.EnterWriter);
    private BackupEngine? _backup;

    private static (IDisposable, Task)? Hold(IDisposable? freeze) => freeze is null ? null : (freeze, Task.CompletedTask);

    /// <summary>The production Backup V2 of the last composed Shell; tests drive it over an isolated data root.</summary>
    internal BackupV2.V2Live? V2 { get; private set; }

    /// <summary>The editors of the last composed Shell; tests check their guard directly.</summary>
    internal ShellRestoreEditors? RestoreEditors { get; private set; }

    /// <summary>
    /// RN-02.1: a module whose working context failed to release during a tab close may be partly stopped. Freezing it for a
    /// restore and restarting into restored data cannot be trusted, so no restore runs until RadimNexus restarts.
    /// </summary>
    internal static string? FaultedRestoreGuidance(ModuleHost host) => host.FaultedModules switch
    {
        [] => null,
        [string name] => $"Modul {name} se při zavření záložky nepodařilo bezpečně ukončit. Restartujte RadimNexus a obnovu " +
            "spusťte znovu.",
        var names => $"Moduly {string.Join(", ", names)} se při zavření záložky nepodařilo bezpečně ukončit. Restartujte " +
            "RadimNexus a obnovu spusťte znovu."
    };

    private async Task<bool> RestartAsync()
    {
        RestartRequested = true;
        bool closing = await Lifecycle.CloseForRestartAsync();
        RestartRequested = closing;
        return closing;
    }

    public ShellSettingsStore CreateSettingsStore() => new(Paths.ShellDirectory, Lifecycle.EnterWriter);

    /// <summary>
    /// The text shown when <see cref="Start"/> refused the recovery root (SPB-09). Permissions that are not private, as after
    /// copying the data folder, are told apart from an unfinished restore by the names of its subfolders; nothing is changed.
    /// </summary>
    public static string UnusableRecoveryRootMessage(HubPaths paths, Exception error)
    {
        string root = RecoveryStartup.LocalRoot(paths);
        if (error is not RecoveryRootPermissionsException)
            return "Blocked · místní složku obnovy nelze bezpečně použít: " + error.Message + " Složka obnovy musí ležet na místním " +
                "pevném disku NTFS bez přesměrování. RadimNexus neotevřel žádné editory a data nezměnil.\n\nSložka: " + root;
        const string Cause = "RadimNexus se nespustil, protože složka obnovy Recovery nemá soukromá oprávnění (jen aktuální uživatel " +
            "a SYSTEM). Obvykle se to stane po zkopírování datové složky RadimNexusu nebo po její obnově z jiné zálohy. RadimNexus " +
            "neotevřel žádné editory, data nezměnil a oprávnění sám nepřepisuje.\n\n";
        bool? evidence;
        try
        {
            evidence = Directory.EnumerateDirectories(root).Select(Path.GetFileName).Any(name =>
                name is "pending" or "active" || name!.StartsWith("staging-", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException) { evidence = null; }
        return Cause + (evidence switch
        {
            false => "Složka neobsahuje žádnou nedokončenou obnovu. Zavřete RadimNexus, složku Recovery přejmenujte (například na " +
                "Recovery-kopie) a spusťte RadimNexus znovu; vytvoří novou složku se správnými oprávněními. Přejmenovanou složku " +
                "zatím nemažte, může obsahovat body návratu s místními daty.",
            true => "Složka obsahuje evidenci nedokončené obnovy (pending, active nebo staging-…). Složku neměňte, nepřejmenovávejte " +
                "ani nemažte. Pokud jde o kopii z jiného počítače, spusťte RadimNexus na původním počítači, nechte obnovu dokončit a " +
                "data přeneste zálohou RadimNexusu.",
            null => "Obsah složky nelze přečíst. Složku neměňte ani nemažte a data přeneste zálohou RadimNexusu z původní instalace."
        }) + "\n\nSložka: " + root;
    }

    /// <summary>The text shown when the startup recovery keeps the editors closed or finished an interrupted restore.</summary>
    public string? StartupMessage => Startup.Outcome switch
    {
        RestoreOutcome.Blocked => "Blocked · při startu se nepodařilo bezpečně dokončit přerušenou obnovu dat. RadimNexus neotevřel žádné editory " +
            "a další zápisy jsou zablokované. Evidence obnovy zůstala zachována v místní složce Recovery.",
        RestoreOutcome.Deferred => "Zotavení přerušené obnovy je dočasně nedostupné, protože některé úložiště používá jiný program. " +
            "RadimNexus neotevřel žádné editory. Zavřete ostatní programy a spusťte RadimNexus znovu.",
        RestoreOutcome.RolledBack => "Při startu bylo dokončeno zotavení přerušené obnovy: původní data byla obnovena.",
        RestoreOutcome.Committed => "Při startu bylo dokončeno zotavení přerušené obnovy: obnovená data jsou platná.",
        _ => null
    };
}
