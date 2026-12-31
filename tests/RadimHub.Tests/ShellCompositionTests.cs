using Microsoft.Data.Sqlite;
using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Memoir.Data;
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
        run("SPB-07E.3 a clean start recovers before editors, registers the backed-up components, gates the writers and migrates XML",
            CleanComposition);
        run("SPB-07E.3 unresolved recovery evidence keeps the editors closed and refuses every write", BlockedComposition);
        run("SPB-07E.3 an unusable recovery root stops the start before any store", UnusableRecoveryRoot);
        run("SPB-09 a copied recovery root is told apart from an unfinished restore and the documented rename starts cleanly",
            CopiedRecoveryRoot);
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
        Assert(HubComponents.Required.SequenceEqual([BackupComponentIds.Shell, BackupComponentIds.Rozcestnik, BackupComponentIds.ImageConverter,
                BackupComponentIds.XmlFeedExplorer, BackupComponentIds.Kalendar, BackupComponentIds.Memoir, "Mastermind", "Archivist"]) &&
            composition.Registry.Backups.DefaultSelection.SequenceEqual([.. HubComponents.Required[..^2], MemoirMediaTransfer.ComponentId, "Mastermind", "ArchiveTool", "Archivist", "PdfConverter", "Cookbook", "Harvester"]), // the Memoir images, Singularity, Scribe, Cookbook and Harvester are backed up but not required
            "The backup registry does not hold exactly the backed-up components: " + string.Join(",", HubComponents.Required));
        Assert(Directory.Exists(recovery) && composition.MigrationDirectory.StartsWith(recovery + "\\", StringComparison.OrdinalIgnoreCase),
            "The migration copies are not under the private recovery root.");
        Assert(Throws(() => composition.CreateShell()) is InvalidOperationException, "An isolated Rozcestník fell back to the original file.");

        var shell = composition.CreateShell(new RozcestnikModule(RozcestnikFile(env), composition.Lifecycle.EnterWriter));
        shell.StartPosition = FormStartPosition.Manual;
        shell.Location = new(20, 20);
        var host = Member<ModuleHost>(shell, "_host");
        var settings = Member<ShellSettingsStore>(shell, "_settingsStore");
        shell.Show();
        Application.DoEvents();
        try
        {
            Assert(host.Available.Select(module => module.Id).SequenceEqual(
                [BackupComponentIds.Rozcestnik, BackupComponentIds.ImageConverter, BackupComponentIds.XmlFeedExplorer, BackupComponentIds.Kalendar, BackupComponentIds.Memoir, "Mastermind", "ArchiveTool", "Archivist", "PdfConverter", "Cookbook", "Harvester"]),
                "The host does not hold the active modules: " + string.Join(",", host.Available.Select(module => module.Id)));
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
            Assert(Throws(() => composition.CreateShell(new RozcestnikModule(RozcestnikFile(env), composition.Lifecycle.EnterWriter)))
                is InvalidOperationException, "A Shell was created over unresolved evidence.");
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

    private static void CopiedRecoveryRoot()
    {
        using var env = new Env();
        var paths = new HubPaths(env.Hub);
        string recovery = RecoveryStartup.LocalRoot(paths);
        // A copied data folder: the recovery root inherits the permissions of its new parent and holds a return point.
        string returnPoint = Path.Combine(recovery, "completed-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(returnPoint);
        File.WriteAllText(Path.Combine(returnPoint, "journal.json"), "{}");
        var error = Throws(() => ShellComposition.Start(paths, RozcestnikFile(env)));
        Assert(error is RecoveryRootPermissionsException, "The copied root was not refused for its permissions: " + error);
        string message = ShellComposition.UnusableRecoveryRootMessage(paths, error!);
        Assert(message.Contains("nemá soukromá oprávnění", StringComparison.Ordinal) &&
            message.Contains("neobsahuje žádnou nedokončenou obnovu", StringComparison.Ordinal) &&
            message.Contains("přejmenujte", StringComparison.Ordinal) && message.EndsWith(recovery, StringComparison.Ordinal) &&
            !message.Contains("přerušenou obnovu", StringComparison.Ordinal), "The message does not explain the copied folder: " + message);
        Assert(!new DirectoryInfo(recovery).GetAccessControl().AreAccessRulesProtected && Directory.Exists(returnPoint),
            "The refusal changed the permissions or the content of the recovery root.");

        // With recovery evidence the message forbids any change instead.
        string pending = Path.Combine(recovery, "pending");
        Directory.CreateDirectory(pending);
        message = ShellComposition.UnusableRecoveryRootMessage(paths, error!);
        Assert(message.Contains("obsahuje evidenci nedokončené obnovy", StringComparison.Ordinal) &&
            message.Contains("neměňte", StringComparison.Ordinal) && !message.Contains("přejmenujte (", StringComparison.Ordinal),
            "The message does not protect the recovery evidence: " + message);
        Directory.Delete(pending);
        string staging = Path.Combine(recovery, "staging-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        Assert(ShellComposition.UnusableRecoveryRootMessage(paths, error!).Contains("obsahuje evidenci", StringComparison.Ordinal),
            "A staging folder was not treated as recovery evidence.");
        Directory.Delete(staging);
        Assert(!ShellComposition.UnusableRecoveryRootMessage(paths, new IOException("Obnova vyžaduje místní pevný svazek NTFS."))
            .Contains("soukromá oprávnění", StringComparison.Ordinal), "Another refusal was reported as permissions.");

        // The documented procedure: rename the folder; the next start creates a private root and keeps the renamed copy.
        string renamed = recovery + "-kopie";
        Directory.Move(recovery, renamed);
        var composition = ShellComposition.Start(paths, RozcestnikFile(env));
        try
        {
            Assert(composition.Startup.Outcome == RestoreOutcome.Clean && composition.CanOpenEditors &&
                new DirectoryInfo(recovery).GetAccessControl().AreAccessRulesProtected &&
                File.Exists(Path.Combine(renamed, Path.GetFileName(returnPoint), "journal.json")),
                "The start after the rename is not clean or changed the renamed copy.");
        }
        finally { composition.Tasks.Dispose(); }
    }
}
