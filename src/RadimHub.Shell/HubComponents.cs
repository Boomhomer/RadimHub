using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Shell.UI;

namespace RadimHub.Shell;

/// <summary>
/// Composes the production data providers of Shell, Rozcestník, Image Converter and Kalendář from the adapters in their own
/// assemblies. Construction reads nothing and creates no module UI. Production activation belongs to SPB-07E.
/// </summary>
internal static class HubComponents
{
    public static readonly string[] Required =
        [BackupComponentIds.Shell, BackupComponentIds.Rozcestnik, BackupComponentIds.ImageConverter, BackupComponentIds.Kalendar];

    /// <param name="rozcestnikFile">Null uses the original location and mutex of Rozcestník; tests pass an isolated file.</param>
    public static IComponentDataProvider[] Providers(HubPaths paths, string? rozcestnikFile = null) =>
    [
        new ShellComponentProvider(paths),
        new RozcestnikComponentProvider(rozcestnikFile),
        new ImageConverterComponentProvider(paths.ModuleDirectory(BackupComponentIds.ImageConverter)),
        new KalendarComponentProvider(paths.ModuleDirectory(BackupComponentIds.Kalendar))
    ];

    /// <summary>
    /// Every local store of RadimHub that restored configuration may not read as data (SPB-07D.3.6): the RadimHub root with the
    /// Shell, every module and the recovery points, and the Rozcestník store, which keeps its original location outside the root.
    /// The XML restore plan refuses typed source paths inside these roots and folder sources whose mask could reach them.
    /// </summary>
    public static string[] ProtectedRoots(HubPaths paths, string? rozcestnikFile = null) =>
        [paths.Root, RozcestnikTransfer.StorageDirectory(rozcestnikFile)];

    /// <summary>Central profile management families of the production modules.</summary>
    public static SettingsFamily[] Families(ImageConverterServices imageConverter) =>
        [new(BackupComponentIds.ImageConverter, "Profily konverze", imageConverter.Library)];
}

internal sealed class RozcestnikComponentProvider(string? dataFile) : IComponentDataProvider
{
    public string ComponentId => BackupComponentIds.Rozcestnik;

    public void Register(ComponentData registration)
    {
        registration.AddSettings(new ComponentSettings<RozcestnikPortable>(() => RozcestnikTransfer.Read(dataFile),
            RozcestnikTransfer.Validate));
        registration.AddBackup(RozcestnikTransfer.Backup(dataFile));
        registration.AddRestore(RozcestnikTransfer.Restore(dataFile));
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

internal sealed class KalendarComponentProvider(string directory) : IComponentDataProvider
{
    public string ComponentId => BackupComponentIds.Kalendar;

    public void Register(ComponentData registration)
    {
        registration.AddBackup(CalendarTransfer.Backup(directory));
        registration.AddRestore(CalendarTransfer.Restore(directory));
    }
}
