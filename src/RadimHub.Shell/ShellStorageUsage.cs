using System.Globalization;

namespace RadimHub.Shell;

internal readonly record struct StorageGroup(int Count, long Bytes)
{
    internal StorageGroup Add(long bytes) => new(Count + 1, Bytes + bytes);
}

internal sealed record StorageUsage(string RecoveryRoot, StorageGroup ReturnPoints, StorageGroup MigrationCopies,
    StorageGroup Backups, StorageGroup OtherRecovery)
{
    /// <summary>SET-05: the module data and settings of the data root (without Backups and Recovery); null when not measured.</summary>
    internal StorageGroup? Data { get; init; }
}

/// <summary>
/// The size overview of the Storage page (SPB-09). It reads only names and lengths: no gate, no lock, no hash and no file
/// is opened, so it never waits for or disturbs a restore. Redirected entries are neither followed nor counted. Folders
/// are classified by name only; the cleanup rules of <c>RecoveryArtifacts</c> still decide what may ever be removed.
/// </summary>
internal static class ShellStorageUsage
{
    private static readonly EnumerationOptions Top = new() { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
    private static readonly EnumerationOptions Tree = new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true, RecurseSubdirectories = true
    };

    internal const string Cleanup = "Velikosti jsou orientační: zahrnují jen soubory, které lze přečíst, nezahrnují přesměrované " +
        "cesty a během zálohy nebo obnovy se mohou měnit. Body návratu ani migrační kopie RadimNexus sám nemaže. Místo uvolníte " +
        "ručně: ukončete všechny spuštěné instance RadimNexusu, i v jiných relacích Windows, a ve složce Recovery smažte jen celé " +
        "starší složky completed-… nebo starší soubory ve složce catalog-migration. Složky " +
        "pending, active a staging-… ani ostatní obsah složky Recovery nikdy nemažte. Zálohy V2 RadimNexus " +
        "sám nemaže.";

    /// <summary>Measures off the UI thread; a folder that changes meanwhile throws <see cref="IOException"/>.</summary>
    internal static StorageUsage Measure(string recoveryRoot, string backupDirectory, string? dataRoot = null)
    {
        StorageGroup points = default, migration = default, other = default, backups = default;
        if (Usable(recoveryRoot))
        {
            foreach (var entry in new DirectoryInfo(recoveryRoot).EnumerateFileSystemInfos("*", Top))
            {
                if (entry is DirectoryInfo completed && completed.Name.StartsWith("completed-", StringComparison.Ordinal))
                    points = points.Add(Size(completed));
                else if (entry is DirectoryInfo { Name: "catalog-migration" } copies)
                    migration = new(copies.EnumerateFiles("*.db", Top).Count(), Size(copies));
                else if (entry.Name != "restore.lock")
                    other = other.Add(entry is DirectoryInfo directory ? Size(directory) : ((FileInfo)entry).Length);
            }
        }
        // SPB-V2-CLEANUP: the archives of Backup V2 (manual, imported and automatic); hidden work records are not backups.
        if (Usable(backupDirectory))
        {
            foreach (var file in new DirectoryInfo(backupDirectory).EnumerateFiles("*.rhbackup", Tree))
                if (!file.Name.StartsWith('.')) backups = backups.Add(file.Length);
        }
        StorageGroup? data = null;
        if (dataRoot is not null && Usable(dataRoot))
        {
            StorageGroup sum = default;
            string[] skip = [Path.GetFullPath(recoveryRoot), Path.GetFullPath(Path.Combine(dataRoot, "Backups"))];
            foreach (var entry in new DirectoryInfo(dataRoot).EnumerateFileSystemInfos("*", Top))
            {
                if (skip.Any(s => string.Equals(Path.TrimEndingDirectorySeparator(s), entry.FullName, StringComparison.OrdinalIgnoreCase))) continue;
                if (entry is DirectoryInfo directory)
                    foreach (var file in directory.EnumerateFiles("*", Tree)) sum = sum.Add(file.Length);
                else sum = sum.Add(((FileInfo)entry).Length);
            }
            data = sum;
        }
        return new(recoveryRoot, points, migration, backups, other) { Data = data };
    }

    internal static string Describe(StorageUsage usage)
    {
        string text = $"Dokončené body návratu (Recovery\\completed-…): {Line(usage.ReturnPoints)}\r\n" +
            $"Migrační kopie katalogu XML (Recovery\\catalog-migration): {Line(usage.MigrationCopies)}\r\n" +
            $"Zálohy V2 (Backups\\V2): {Line(usage.Backups)}";
        if (usage.Data is { } data) text += $"\r\nData modulů a nastavení: {Format(data.Bytes)} ({data.Count} souborů)";
        if (usage.OtherRecovery.Count > 0)
            text += $"\r\nEvidence obnovy a ostatní obsah složky Recovery, který nemažte: {Format(usage.OtherRecovery.Bytes)}";
        return text + "\r\nSložka Recovery: " + usage.RecoveryRoot;
    }

    internal static string Format(long bytes)
    {
        var culture = CultureInfo.GetCultureInfo("cs-CZ");
        string[] units = ["B", "kB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{bytes} B" : value.ToString(value < 10 ? "0.0" : "0", culture) + " " + units[unit];
    }

    private static string Line(StorageGroup group) => $"{group.Count} · {Format(group.Bytes)}";

    private static bool Usable(string path) =>
        Directory.Exists(path) && !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

    private static long Size(DirectoryInfo directory) => directory.EnumerateFiles("*", Tree).Sum(file => file.Length);
}
