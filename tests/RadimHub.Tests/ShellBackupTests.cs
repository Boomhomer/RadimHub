using System.Reflection;
using System.Text;
using Microsoft.Data.Sqlite;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.UI;
using RadimHub.XmlFeeds;
using static XmlRestoreFixture;
using FeedCatalog = RadimHub.XmlFeeds.FeedCatalog;

/// <summary>
/// SPB-09: the Storage page of the production Shell over an isolated root. SPB-V2-CLEANUP removed the V1 backup pages and
/// their scheduler; the V2 pages are covered by the V2 lab and the published V2 scenario. Runs on the UI thread.
/// </summary>
internal static partial class XmlRestorePlanTests
{
    internal static void RegisterBackups(Action<string, Action> run)
    {
        run("SPB-09 the Storage page sizes return points, migration copies and V2 backups read-only, also during a restore",
            StorageUsage);
    }

    private static void ShowBackups(MainForm shell, int tab)
    {
        if (!Tree(shell).Any(control => control.Name == "SettingsWorkspace" && control.Visible))
            typeof(MainForm).GetMethod("ShowSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(shell, null);
        Press(shell, "SettingsSection4");
        Named<TabControl>(shell, "SettingsBackupTabs").SelectedIndex = tab;
        Application.DoEvents();
    }

    private static string Text(Control shell, string name) => Named<Label>(shell, name).Text;

    private static void StorageUsage()
    {
        using var env = new Env();
        using var c = new Composed(env);
        string recovery = RecoveryStartup.LocalRoot(c.Paths);
        string completed = Path.Combine(recovery, "completed-" + Guid.NewGuid().ToString("N"));
        Write(Path.Combine(completed, "copy-0.bin"), 3072);
        Write(Path.Combine(c.Composition.MigrationDirectory, "catalog-v14.db"), 5120);
        Write(Path.Combine(recovery, "staging-" + Guid.NewGuid().ToString("N"), "copy-0.bin"), 1024);
        // V2 archives anywhere below Backups\V2 count; its working files (names starting with a dot) and other files do not.
        Write(Path.Combine(c.Composition.BackupDirectory, "archives", $"rucni-{Guid.NewGuid():N}.rhbackup"), 1024);
        Write(Path.Combine(c.Composition.BackupDirectory, "managed", $"auto-{Guid.NewGuid():N}.rhbackup"), 1024);
        Write(Path.Combine(c.Composition.BackupDirectory, "archives", ".candidate.rhbackup"), 4096);
        Write(Path.Combine(c.Composition.BackupDirectory, "managed", "index.json"), 100);
        // A V1 automatic backup is neither measured nor touched.
        Write(Path.Combine(c.Composition.AutomaticBackupDirectory, $"radimhub-auto-{Guid.NewGuid():N}.json"), 2048);
        // A junction inside a return point to a large folder elsewhere is neither followed nor counted.
        string outside = Path.Combine(env.Root, "outside");
        Write(Path.Combine(outside, "large.bin"), 4 << 20);
        string junction = Path.Combine(completed, "redirected");
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{outside}\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!)
        {
            mklink.WaitForExit();
            Assert(mklink.ExitCode == 0 && new DirectoryInfo(junction).Attributes.HasFlag(FileAttributes.ReparsePoint), "Could not create the junction.");
        }
        try { MeasureStorage(c, recovery, outside); }
        finally { Directory.Delete(junction); }
    }

    private static void Write(string path, int bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
    }

    private static void MeasureStorage(Composed c, string recovery, string outside)
    {
        // Folder times in a listing are updated lazily by NTFS, so the snapshot compares files and folder names.
        string Snapshot() => string.Join("\n", new DirectoryInfo(recovery).EnumerateFileSystemInfos("*", new EnumerationOptions
            { RecurseSubdirectories = true, AttributesToSkip = 0 }).OrderBy(entry => entry.FullName, StringComparer.Ordinal)
            .Select(entry => entry is FileInfo file ? $"{file.FullName}|{file.LastWriteTimeUtc.Ticks}|{file.Length}" : entry.FullName));
        string before = Snapshot();

        // A restore holds restore.lock exclusively; the overview neither waits for it nor needs it.
        using (File.Open(Path.Combine(recovery, "restore.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            if (!Tree(c.Shell).Any(control => control.Name == "SettingsWorkspace" && control.Visible))
                typeof(MainForm).GetMethod("ShowSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(c.Shell, null);
            Press(c.Shell, "SettingsSection5");
            Pump(() => Text(c.Shell, "SettingsStorageUsage").StartsWith("Dokončené", StringComparison.Ordinal),
                () => "The overview did not finish during a held gate: " + Text(c.Shell, "SettingsStorageUsage"));
        }
        string text = Text(c.Shell, "SettingsStorageUsage");
        Assert(text.Contains("Dokončené body návratu (Recovery\\completed-…): 1 · 3,0 kB", StringComparison.Ordinal) &&
            text.Contains("Migrační kopie katalogu XML (Recovery\\catalog-migration): 1 · 5,0 kB", StringComparison.Ordinal) &&
            text.Contains("Zálohy V2 (Backups\\V2): 2 · 2,0 kB", StringComparison.Ordinal) && !text.Contains("Automatic", StringComparison.Ordinal) &&
            text.Contains("ostatní obsah složky Recovery, který nemažte: 1,0 kB", StringComparison.Ordinal) &&
            text.EndsWith(recovery, StringComparison.Ordinal), "Wrong overview: " + text);
        Assert(Text(c.Shell, "SettingsStorageCleanup").Contains("pending, active a staging-", StringComparison.Ordinal),
            "The page does not say what must never be removed.");
        Assert(Snapshot() == before && File.Exists(Path.Combine(outside, "large.bin")), "The overview changed the recovery folder: " +
            string.Join(" ; ", Snapshot().Split('\n').Except(before.Split('\n'))));
        SnapVariants(c.Shell, "SettingsStorageUsage", "spb09-storage-usage");

        // A repeated measurement follows a change; the size format stays readable.
        Write(Path.Combine(recovery, "completed-" + Guid.NewGuid().ToString("N"), "copy-0.bin"), 1536);
        Press(c.Shell, "SettingsStorageMeasure");
        Pump(() => Text(c.Shell, "SettingsStorageUsage").Contains("2 · 4,5 kB", StringComparison.Ordinal),
            () => "The repeated measurement did not count the new return point: " + Text(c.Shell, "SettingsStorageUsage"));
        Assert(ShellStorageUsage.Format(0) == "0 B" && ShellStorageUsage.Format(1023) == "1023 B" &&
            ShellStorageUsage.Format(2_576_980_378) == "2,4 GB" && ShellStorageUsage.Format(150L << 20) == "150 MB",
            "Wrong size format.");
    }

    private static void Pump(Func<bool> condition, Func<string> diagnostic)
    {
        try { Pump(condition, "pending"); }
        catch (TimeoutException) { throw new TimeoutException(diagnostic()); }
    }

    // SPB-09: the visual check of a new message in both themes and at the minimum window size.
    private static void SnapVariants(MainForm shell, string label, string name)
    {
        var size = shell.Size;
        Snap(shell, label, name);
        try
        {
            shell.SetTheme(HubTheme.Light);
            Application.DoEvents();
            Snap(shell, label, name + "-light");
            shell.Size = shell.MinimumSize;
            shell.PerformLayout();
            Application.DoEvents();
            Snap(shell, label, name + "-light-min");
        }
        finally
        {
            shell.SetTheme(HubTheme.Dark);
            shell.Size = size;
            Application.DoEvents();
        }
    }

    // A page of the production Shell for the visual check of its approval and schedule messages.
    private static void Snap(MainForm shell, string label, string name)
    {
        if (_restoreShots is null) return;
        Directory.CreateDirectory(_restoreShots);
        var target = Named<Label>(shell, label);
        for (Control? parent = target.Parent; parent is not null; parent = parent.Parent)
            if (parent is ScrollableControl { AutoScroll: true } scroll) { scroll.ScrollControlIntoView(target); break; }
        ShellUiTests.Capture(shell, Path.Combine(_restoreShots, name + ".png"));
    }
}
