using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Rozcestnik;

namespace RadimHub.Shell;

/// <summary>
/// Composes the production data providers of Shell, Rozcestník and Kalendář from the adapters in their own
/// assemblies. Construction reads nothing and creates no module UI. Production activation belongs to SPB-07E.
/// </summary>
internal static class HubComponents
{
    public static readonly string[] Required = [BackupComponentIds.Shell, BackupComponentIds.Rozcestnik, BackupComponentIds.Kalendar];

    /// <param name="rozcestnikFile">Null uses the original location and mutex of Rozcestník; tests pass an isolated file.</param>
    public static IComponentDataProvider[] Providers(HubPaths paths, string? rozcestnikFile = null) =>
    [
        new ShellComponentProvider(paths),
        new RozcestnikComponentProvider(rozcestnikFile),
        new KalendarComponentProvider(paths.ModuleDirectory(BackupComponentIds.Kalendar))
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
        registration.AddRestore(RozcestnikTransfer.Restore(dataFile));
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
