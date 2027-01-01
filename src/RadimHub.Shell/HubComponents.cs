using RadimHub.Archivist;
using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Mastermind;
using RadimHub.Modules.Arcade;
using RadimHub.Modules.Arcade.Data;
using RadimHub.Modules.ArchiveTool;
using RadimHub.Modules.ArchiveTool.Data;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.Cookbook;
using RadimHub.Modules.Harvester.Data;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.PdfConverter.Data;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Shell.UI;

namespace RadimHub.Shell;

/// <summary>
/// Composes the production data providers from the
/// adapters in their own assemblies. Construction reads nothing and creates no module UI. Production activation belongs to
/// SPB-07E.
/// </summary>
internal static class HubComponents
{
    public static readonly string[] Required =
        [BackupComponentIds.Shell, BackupComponentIds.Rozcestnik, BackupComponentIds.ImageConverter, BackupComponentIds.XmlFeedExplorer,
         BackupComponentIds.Kalendar, BackupComponentIds.Memoir, MastermindModule.Id, ArchivistModule.Id];

    /// <param name="rozcestnikFile">Null uses the original location and mutex of Rozcestník; tests pass an isolated file.</param>
    /// <param name="xmlApproval">The local approval of the XML free text, read at every capture; null approves nothing.</param>
    public static IComponentDataProvider[] Providers(HubPaths paths, string? rozcestnikFile = null, Func<string?>? xmlApproval = null) =>
    [
        new ShellComponentProvider(paths),
        new RozcestnikComponentProvider(rozcestnikFile),
        new ImageConverterComponentProvider(paths.ModuleDirectory(BackupComponentIds.ImageConverter)),
        new XmlFeedExplorerComponentProvider(paths.ModuleDirectory(BackupComponentIds.XmlFeedExplorer), ProtectedRoots(paths, rozcestnikFile),
            xmlApproval ?? (() => null)),
        new KalendarComponentProvider(paths.ModuleDirectory(BackupComponentIds.Kalendar)),
        new MemoirComponentProvider(paths.ModuleDirectory(BackupComponentIds.Memoir)),
        new MemoirMediaComponentProvider(paths.ModuleDirectory(BackupComponentIds.Memoir)), // after the notes: a content without a note is harmless
        new MastermindComponentProvider(paths.ModuleDirectory(MastermindModule.Id)),
        new ArchiveToolComponentProvider(paths.ModuleDirectory(ArchiveToolModule.Id)),
        new ArchivistComponentProvider(paths.ModuleDirectory(ArchivistModule.Id)),
        new ScribeComponentProvider(paths.ModuleDirectory(ScribeServices.ComponentId)),
        new CookbookComponentProvider(paths.ModuleDirectory(CookbookModule.Id)),
        new HarvesterComponentProvider(paths.ModuleDirectory(HarvesterServices.ComponentId)),
        new ArcadeComponentProvider(paths.ModuleDirectory(ArcadeModule.Id))
    ];

    /// <summary>
    /// Every local store of RadimHub that restored configuration may not read as data (SPB-07D.3.6): the RadimHub root with the
    /// Shell, every module and the recovery points, and the Rozcestník store, which keeps its original location outside the root.
    /// The XML restore plan refuses typed source paths inside these roots and folder sources whose mask could reach them.
    /// </summary>
    public static string[] ProtectedRoots(HubPaths paths, string? rozcestnikFile = null) =>
        [paths.Root, RozcestnikTransfer.StorageDirectory(rozcestnikFile)];

    /// <summary>Central profile management families of the production modules.</summary>
    public static SettingsFamily[] Families(ImageConverterServices imageConverter, ArchiveToolServices? archiveTool = null, ScribeServices? scribe = null) =>
    [
        new(BackupComponentIds.ImageConverter, "Profily konverze", imageConverter.Library),
        .. archiveTool is null ? Array.Empty<SettingsFamily>() :
        [
            new SettingsFamily(ArchiveToolModule.Id, "Singularity – komprese", archiveTool.CompressLibrary),
            new SettingsFamily(ArchiveToolModule.Id, "Singularity – extrakce", archiveTool.ExtractLibrary)
        ],
        .. scribe is null ? Array.Empty<SettingsFamily>() : [new SettingsFamily(ScribeServices.ComponentId, "Scribe – PDF a obrázky", scribe.Library)]
    ];
}

internal sealed class RozcestnikComponentProvider(string? dataFile) : IComponentDataProvider
{
    public string ComponentId => BackupComponentIds.Rozcestnik;

    public void Register(ComponentData registration)
    {
        registration.AddSettings(new ComponentSettings<RozcestnikPortable>(() => RozcestnikTransfer.Read(dataFile),
            RozcestnikTransfer.Validate));
        registration.AddBackup(RozcestnikTransfer.Backup(dataFile));
        // SPB-V2-ACTIVATE-RELEASE: an existing store is restored through its located target (the real path and mutex pair,
        // INT-6 identity binding) for V1 and V2 alike. Without the document the V1 target stays, so a V1 restore still creates
        // it; V2 then offers Pathfinder as a preview only until the next start. Recovery of either target is the same.
        registration.AddRestore(RozcestnikTransfer.LocatedRestoreIfPresent(dataFile) ?? RozcestnikTransfer.Restore(dataFile));
    }
}

internal sealed class ImageConverterComponentProvider(string directory) : IComponentDataProvider
{
    public string ComponentId => BackupComponentIds.ImageConverter;

    public void Register(ComponentData registration)
    {
        registration.AddBackup(ImageConverterTransfer.Backup(directory));
        foreach (var target in ImageConverterTransfer.Restore(directory)) registration.AddRestore(target);
    }
}

/// <summary>
/// XML Feed Explorer (SPB-07D.5.4): the portable backup, the component planner and its catalog and workspace targets, with
/// every local store of RadimHub protected from restored source paths. While the catalog holds free text, its export
/// fails with <c>XmlBackupReviewRequired</c> unless the local approval names the exact snapshot (SPB-07E.5).
/// </summary>
internal sealed class XmlFeedExplorerComponentProvider(string directory, string[] protectedRoots, Func<string?> approved)
    : IComponentDataProvider
{
    public string ComponentId => BackupComponentIds.XmlFeedExplorer;

    public void Register(ComponentData registration)
    {
        registration.AddBackup(XmlFeedExplorerBackup.Create(directory, approved));
        var (planner, targets) = XmlFeedExplorerRestore.Component(directory, protectedRoots);
        registration.AddRestorePlanner(planner);
        foreach (var target in targets) registration.AddRestore(target);
    }
}

internal sealed class KalendarComponentProvider(string directory) : IComponentDataProvider
{
    public string ComponentId => BackupComponentIds.Kalendar;

    public void Register(ComponentData registration)
    {
        registration.AddBackup(CalendarTransfer.Backup(directory));
        // RH-077: notes (calendar.json) and layout preferences (workspace.json) share the Calendar payload.
        foreach (var target in CalendarTransfer.RestoreTargets(directory)) registration.AddRestore(target);
    }
}

/// <summary>MEM-02C: Memoir (memoir.json with notebooks, pages, notes and pins) as one component with one restore target.</summary>
internal sealed class MemoirComponentProvider(string directory) : IComponentDataProvider
{
    public string ComponentId => BackupComponentIds.Memoir;

    public void Register(ComponentData registration)
    {
        registration.AddBackup(MemoirTransfer.Backup(directory));
        registration.AddRestore(MemoirTransfer.Restore(directory));
    }
}

/// <summary>MEM-RC: the images of the Memoir notes. Not required, so older backups stay complete.</summary>
internal sealed class MemoirMediaComponentProvider(string directory) : IComponentDataProvider
{
    public string ComponentId => MemoirMediaTransfer.ComponentId;

    public void Register(ComponentData registration)
    {
        registration.AddBackup(MemoirMediaTransfer.Backup(directory));
        registration.AddRestore(MemoirMediaTransfer.Restore(directory));
    }
}

internal sealed class MastermindComponentProvider(string directory) : IComponentDataProvider
{
    public string ComponentId => MastermindModule.Id;

    public void Register(ComponentData registration)
    {
        registration.AddBackup(MastermindTransfer.Backup(directory));
        registration.AddRestore(MastermindTransfer.Restore(directory));
    }
}

internal sealed class ArchiveToolComponentProvider(string directory) : IComponentDataProvider
{
    public string ComponentId => ArchiveToolModule.Id;

    public void Register(ComponentData registration)
    {
        registration.AddBackup(ArchiveToolTransfer.Backup(directory));
        foreach (var target in ArchiveToolTransfer.Restore(directory)) registration.AddRestore(target);
    }
}

/// <summary>Scribe (ID PdfConverter): own profiles and the remembered output folder. Not required, so older backups stay complete.</summary>
internal sealed class ScribeComponentProvider(string directory) : IComponentDataProvider
{
    public string ComponentId => ScribeServices.ComponentId;

    public void Register(ComponentData registration)
    {
        registration.AddBackup(ScribeTransfer.Backup(directory));
        foreach (var target in ScribeTransfer.Restore(directory)) registration.AddRestore(target);
    }
}

/// <summary>Harvester: the list of products and the output folder. Not required, so older backups stay complete.</summary>
internal sealed class HarvesterComponentProvider(string directory) : IComponentDataProvider
{
    public string ComponentId => HarvesterServices.ComponentId;

    public void Register(ComponentData registration)
    {
        registration.AddBackup(HarvesterTransfer.Backup(directory));
        registration.AddRestore(HarvesterTransfer.Restore(directory));
    }
}

/// <summary>Arcade: Sudoku stats, preferences and active paused game. Not required, so older backups stay complete.</summary>
internal sealed class ArcadeComponentProvider(string directory) : IComponentDataProvider
{
    public string ComponentId => ArcadeModule.Id;

    public void Register(ComponentData registration)
    {
        registration.AddBackup(ArcadeTransfer.Backup(directory));
        registration.AddRestore(ArcadeTransfer.Restore(directory));
    }
}

/// <summary>Cookbook: the whole database with its photos. Not required, so older backups stay complete.</summary>
internal sealed class CookbookComponentProvider(string directory) : IComponentDataProvider
{
    public string ComponentId => CookbookModule.Id;

    public void Register(ComponentData registration)
    {
        registration.AddBackup(CookbookTransfer.Backup(directory));
        registration.AddRestore(CookbookTransfer.Restore(directory));
    }
}

/// <summary>AR-07A: the catalogues of Archivist as one component with one restore target. The originals stay outside (R4, mode C).</summary>
internal sealed class ArchivistComponentProvider(string directory) : IComponentDataProvider
{
    public string ComponentId => ArchivistModule.Id;

    public void Register(ComponentData registration)
    {
        registration.AddBackup(ArchivistTransfer.Backup(directory));
        registration.AddRestore(ArchivistTransfer.Restore(directory));
    }
}
