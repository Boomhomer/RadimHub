using Microsoft.Data.Sqlite;
using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Restore;
using RadimHub.Shell;
using FeedCatalog = RadimHub.XmlFeeds.FeedCatalog;

/// <summary>
/// SPB-07E.3: the production composition of the Shell over an isolated root. The startup recovery before editors, the
/// registry of five components, one gate for the production writers, the activated XML migration and the closed states.
/// Runs on the UI thread.
/// </summary>
internal static partial class XmlRestorePlanTests
{
    internal static void RegisterComposition(Action<string, Action> run)
    {
        run("SPB-07E.3 a clean start recovers before editors, registers five components, gates the writers and migrates XML",
            CleanComposition);
        run("SPB-07E.3 unresolved recovery evidence keeps the editors closed and refuses every write", BlockedComposition);
        run("SPB-07E.3 an unusable recovery root stops the start before any store", UnusableRecoveryRoot);
    }

    private static string RozcestnikFile(Env env) => Path.Combine(env.Root, "rozcestnik", "links.json");

    private static void CleanComposition()
    {
        using var env = new Env();
        string content = LegacyCatalog(env);
        var paths = new HubPaths(env.Hub);
        var composition = ShellComposition.Start(paths, RozcestnikFile(env));
        string recovery = RecoveryStartup.LocalRoot(paths);
        Assert(composition.Startup.Outcome == RestoreOutcome.Clean && composition.CanOpenEditors && composition.StartupMessage is null &&
            composition.Lifecycle.CanRestore, "The clean start is not complete: " + composition.Startup.Outcome);
        Assert(HubComponents.Required.Length == 5 && composition.Registry.Backups.DefaultSelection.SequenceEqual(HubComponents.Required),
            "The registry does not hold the five components.");
        Assert(Directory.Exists(recovery) && composition.MigrationDirectory.StartsWith(recovery + "\\", StringComparison.OrdinalIgnoreCase),
            "The migration copies are not under the private recovery root.");
        Assert(Throws(() => composition.CreateHost()) is InvalidOperationException, "An isolated Rozcestník fell back to the original file.");

        var host = composition.CreateHost(new RozcestnikModule(RozcestnikFile(env), composition.Lifecycle.EnterWriter));
        var settings = composition.CreateSettingsStore();
        settings.Load();
        var shell = new MainForm(host, composition.Tasks, settings, null, HubComponents.Families(composition.ImageConverter))
            { StartPosition = FormStartPosition.Manual, Location = new(20, 20) };
        shell.Show();
        Application.DoEvents();
        try
        {
            Assert(host.Available.Select(module => module.Id).SequenceEqual(
                [BackupComponentIds.Rozcestnik, BackupComponentIds.ImageConverter, BackupComponentIds.XmlFeedExplorer, BackupComponentIds.Kalendar]),
                "The host does not hold the four modules.");
            // The production module migrates v14 under the shared gate with a verified copy in the recovery root.
            shell.OpenModule(ModuleId);
            Pump(() => composition.Tasks.IsQuiescent && Directory.Exists(composition.MigrationDirectory) &&
                Directory.GetFiles(composition.MigrationDirectory, "*.db").Length == 1, "The production module did not migrate.");

            // Writers of the Shell and of the shared profile library go through the production gate.
            using (new RestoreGate(recovery) { ExclusiveWait = TimeSpan.FromSeconds(20) }.EnterExclusive())
            {
                Assert(!settings.Save(new ShellSettings(), out string? error) && error?.Contains("obnov", StringComparison.Ordinal) == true,
                    "The Shell settings were saved during an exclusive phase: " + error);
                Assert(Throws(() => composition.ImageConverter.Library.Create("Tisk")) is IOException,
                    "The profile library wrote during an exclusive phase.");
            }
            Assert(settings.Save(new ShellSettings(), out string? saved), "The Shell settings were not saved after the phase: " + saved);
        }
        finally
        {
            shell.Close();
            Pump(() => shell.IsDisposed, "The Shell did not close.");
        }
        SqliteConnection.ClearAllPools();
        Assert(Snapshot(env.Target).CatalogSchema == 15 && FeedCatalog.ContentHash(Snapshot(env.Target)) == content,
            "The production module did not migrate the catalog to v15 with the same content.");
    }

    private static void BlockedComposition()
    {
        using var env = new Env();
        var paths = new HubPaths(env.Hub);
        ShellComposition.Start(paths, RozcestnikFile(env)).Tasks.Dispose();
        // Evidence that cannot be verified: the startup recovery must not open editors or let anything write.
        string pending = Path.Combine(RecoveryStartup.LocalRoot(paths), "pending");
        Directory.CreateDirectory(pending);
        var composition = ShellComposition.Start(paths, RozcestnikFile(env));
        try
        {
            Assert(composition.Startup.RequiresRecovery && !composition.CanOpenEditors && !composition.Lifecycle.CanRestore,
                "Unresolved evidence let the editors open: " + composition.Startup.Outcome);
            Assert(composition.StartupMessage?.Contains("neotevřel žádné editory", StringComparison.Ordinal) == true,
                "The closed state is not explained: " + composition.StartupMessage);
            Assert(Throws(() => composition.CreateHost(new RozcestnikModule(RozcestnikFile(env), composition.Lifecycle.EnterWriter)))
                is InvalidOperationException, "A host was created over unresolved evidence.");
            Assert(Throws(() => composition.Lifecycle.EnterWriter().Dispose()) is IOException, "The lifecycle let a writer in.");
            var settings = composition.CreateSettingsStore();
            settings.Load();
            Assert(!settings.Save(new ShellSettings(), out _) && !File.Exists(Path.Combine(paths.ShellDirectory, ShellSettingsStore.FileName)),
                "The Shell settings were written over unresolved evidence.");
            Assert(Throws(() => composition.ImageConverter.Library.Create("Tisk")) is IOException &&
                !Directory.Exists(paths.ModuleDirectory(BackupComponentIds.ImageConverter)), "The profile library wrote over unresolved evidence.");
            Assert(Directory.Exists(pending), "The recovery evidence was not preserved.");
        }
        finally { composition.Tasks.Dispose(); }
    }

    private static void UnusableRecoveryRoot()
    {
        using var env = new Env();
        var paths = new HubPaths(env.Hub);
        // A recovery root with inherited, non-private permissions is refused before any store is touched.
        Directory.CreateDirectory(RecoveryStartup.LocalRoot(paths));
        Assert(Throws(() => ShellComposition.Start(paths, RozcestnikFile(env))) is IOException or UnauthorizedAccessException,
            "An unusable recovery root was accepted.");
        Assert(!Directory.Exists(paths.ShellDirectory) && !Directory.Exists(Path.Combine(paths.Root, "Modules")) &&
            !File.Exists(RozcestnikFile(env)), "A store was created before the recovery root was verified.");
    }
}
