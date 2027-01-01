using System.Diagnostics;
using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Modules.PdfConverter.Data;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Profiles;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;

/// <summary>Scribe (ID PdfConverter), block PDF-C. Everything runs in an isolated profile with synthetic PDFs.</summary>
internal static partial class ScribeTests
{
    public static void Register(Action<string, Action> run, string? screenshots)
    {
        run("Scribe: profiles and settings survive a restart, invalid and unreadable data is refused", ProfilesAndSettings);
        run("Scribe: profiles and settings respect the shared writer gate", WriterGate);
        run("Scribe: backup and restore (replace, merge, older backup) in an isolated profile", () => { using var ui = new RadimNexusTests.UiContext(); BackupRoundTrip(); });
        RegisterModes(run, screenshots);
        Register030And040(run, screenshots);
        RegisterWindow((name, test) => run(name, () => { using var ui = new RadimNexusTests.UiContext(); test(); }), screenshots);
    }

    private static void ProfilesAndSettings()
    {
        using var temp = new TestDirectory();
        var services = new ScribeServices(temp.Root);
        Check(services.Profiles.Inspect() is { Profiles.Count: 0, PreferredId: null } && services.ReadSettings().OutputDirectory is null, "fresh data");
        Check(ScribeProfile.BuiltIn is { Dpi: 200, Quality: 90 } && ScribeProfile.BuiltInName == "Energetické štítky", "built-in profile");
        Check(!File.Exists(services.Profiles.FilePath) && !File.Exists(ScribeServices.SettingsPath(temp.Root)), "reading wrote a file");

        var own = services.Profiles.Create("Náhledy", new(96, 70));
        services.Profiles.SetLastActive(own.Id);
        services.SaveOutputDirectory(@"D:\Štítky\výstup");
        var next = new ScribeServices(temp.Root);
        Check(next.Profiles.Inspect().LastActiveId == own.Id && next.Profiles.BeginDraft(own.Id).Value == new ScribeProfile(96, 70), "profile after restart");
        Check(next.ReadSettings().OutputDirectory == @"D:\Štítky\výstup", "output folder after restart");
        next.SaveOutputDirectory(null);
        Check(services.ReadSettings().OutputDirectory is null, "next to the first PDF");

        foreach (var bad in new ScribeProfile[] { new(35, 90), new(1201, 90), new(200, 0), new(200, 101) })
            Check(Fails(() => next.Profiles.Create("Chybný", bad)) is InvalidDataException, "accepted " + bad);
        Check(Fails(() => next.SaveOutputDirectory("relativní")) is InvalidDataException, "relative folder");

        string file = ScribeServices.SettingsPath(temp.Root);
        File.WriteAllText(file, "{ poškozeno");
        Check(Fails(() => next.ReadSettings()) is InvalidDataException && Fails(() => next.SaveOutputDirectory(@"D:\x")) is InvalidDataException &&
            File.ReadAllText(file) == "{ poškozeno", "unreadable settings were overwritten");
    }

    private static void WriterGate()
    {
        using var temp = new TestDirectory();
        var services = new ScribeServices(temp.Root, () => throw new IOException("obnova běží"));
        Check(Fails(() => services.Profiles.Create("Náhledy", new(96, 70))) is IOException && Fails(() => services.SaveOutputDirectory(@"D:\x")) is IOException &&
            !File.Exists(services.Profiles.FilePath) && !File.Exists(ScribeServices.SettingsPath(temp.Root)), "a write passed the busy gate");
    }

    private static void BackupRoundTrip()
    {
        using var temp = new TestDirectory();
        using var other = new TestDirectory();
        string output = Path.Combine(temp.Root, "výstup"), full, shellOnly;
        Directory.CreateDirectory(output);
        using (var source = new Session(temp.Root))
        {
            var scribe = source.Composition.Scribe;
            scribe.Profiles.SetLastActive(scribe.Profiles.Create("Náhledy", new(96, 70)).Id);
            scribe.Profiles.Create("Tisk", new(300, 95));
            scribe.SaveOutputDirectory(output);
            full = source.Backup([ScribeServices.ComponentId]);
            shellOnly = source.Backup([BackupComponentIds.Shell]);

            // Merge keeps what is here and adds only what is missing.
            scribe.Profiles.Remove(scribe.Profiles.Inspect().Profiles.Single(p => p.Name == "Tisk").Id);
            var changed = scribe.Profiles.BeginDraft(scribe.Profiles.Inspect().LastActiveId!.Value);
            changed.Value = new(100, 71); changed.Save();
            string elsewhere = Path.Combine(temp.Root, "jinam");
            scribe.SaveOutputDirectory(elsewhere);
            source.Restore(full, RestoreMode.Merge);
            var merged = new ScribeServices(source.Data);
            Check(merged.Profiles.Inspect().Profiles.Select(p => p.Name).SequenceEqual(["Náhledy", "Tisk"]) &&
                merged.Profiles.BeginDraft(merged.Profiles.Inspect().LastActiveId!.Value).Value == new ScribeProfile(100, 71) &&
                merged.ReadSettings().OutputDirectory == elsewhere, "merge");
        }

        // Another computer: an own profile is replaced. The remembered folder still exists there first, then it does not.
        for (int round = 0; round < 2; round++)
        {
            string root = Path.Combine(other.Root, "pc" + round);
            using (var target = new Session(root))
            {
                target.Composition.Scribe.Profiles.Create("Místní", new(150, 80));
                if (round == 1) Directory.Delete(output);
                target.Restore(target.Import(full), RestoreMode.Replace);
            }
            using var successor = new Session(root);
            var restored = successor.Composition.Scribe;
            var profiles = restored.Profiles.Inspect();
            Check(profiles.Profiles.Select(p => p.Name).SequenceEqual(["Náhledy", "Tisk"]) &&
                restored.Profiles.BeginDraft(profiles.LastActiveId!.Value).Value == new ScribeProfile(96, 70), "restored profiles");
            Check(restored.ReadSettings().OutputDirectory == (round == 0 ? output : null), "restored folder in round " + round);

            // A backup made before Scribe existed has no Scribe component and leaves its data alone.
            byte[] before = File.ReadAllBytes(restored.Profiles.FilePath);
            successor.Restore(successor.Import(shellOnly), RestoreMode.Replace, BackupComponentIds.Shell);
            Check(File.ReadAllBytes(restored.Profiles.FilePath).SequenceEqual(before), "an older backup changed Scribe");
        }
    }

    /// <summary>The production composition over an isolated profile.</summary>
    private sealed class Session : IDisposable
    {
        private readonly HubPaths _paths;
        public ShellComposition Composition { get; }
        public MainForm Form { get; }
        public string Data => _paths.ModuleDirectory(ScribeServices.ComponentId);

        public Session(string root, Size? size = null)
        {
            string links = Path.Combine(root, "rozcestnik", "links.json");
            if (!File.Exists(links)) RozcestnikIntegrationTests.CreateFile(links);
            _paths = new HubPaths(Path.Combine(root, "hub"));
            ShellBackupScheduler.FirstCheck = TimeSpan.FromHours(1);
            Composition = ShellComposition.Start(_paths, links);
            Form = Composition.CreateShell(new RozcestnikModule(Composition.Lifecycle.EnterWriter, links));
            Form.StartPosition = FormStartPosition.Manual;
            Form.Location = new(20, 20);
            Form.Size = size ?? new(1280, 860);
            Form.Show();
            Application.DoEvents();
        }

        private V2Live V2 => Composition.V2!;

        public string Backup(string[] ids)
        {
            var review = V2.InspectSelection(ids);
            Check(Pumped(() => V2.Publish(review, false, null)).State == V2PublicationState.Verified, "backup " + ids[0]);
            return review.File;
        }

        public string Import(string archive) =>
            Path.Combine(V2.Archives, Pumped(() => V2.ImportAsync(archive, CancellationToken.None)).Receipt!.FileName!);

        public void Restore(string archive, RestoreMode mode, string id = ScribeServices.ComponentId)
        {
            var pages = V2.Pages(new SettingsWork(Composition.Tasks)); // open while a restore runs, as in Settings
            Pumped(() => V2.Verify(archive, CancellationToken.None));
            var plan = Pumped(() => V2.Preview(archive, [id], mode, false, []));
            var result = Finish(V2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None));
            Check(result.Transaction.Outcome == RestoreOutcome.Committed, "restore " + result.Transaction.Outcome);
            Pumped(async () => { await plan.DisposeAsync(); return 0; });
            foreach (var (_, page) in pages) page.Dispose();
            Check(Finish(V2.RestartAsync()), "restart after restore");
        }

        public void Dispose()
        {
            if (!Form.IsDisposed) Form.Close();
            Pump(() => Form.IsDisposed, "shell did not close");
            Composition.Tasks.Dispose();
        }
    }

    private sealed class TestDirectory : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "scribe-" + Guid.NewGuid().ToString("N")[..8]);
        public TestDirectory() => Directory.CreateDirectory(Root);
        public void Dispose() => Directory.Delete(Root, true);
    }

    private static T Pumped<T>(Func<Task<T>> run) => Finish(Task.Run(run));

    private static T Finish<T>(Task<T> task)
    {
        Pump(() => task.IsCompleted, "operation timed out");
        return task.GetAwaiter().GetResult();
    }

    private static void Pump(Func<bool> done, string message)
    {
        var limit = Stopwatch.StartNew();
        while (!done()) { Check(limit.Elapsed < TimeSpan.FromMinutes(1), message); Application.DoEvents(); Thread.Sleep(5); }
    }

    private static Exception? Fails(Action run)
    {
        try { run(); return null; }
        catch (Exception error) { return error; }
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
