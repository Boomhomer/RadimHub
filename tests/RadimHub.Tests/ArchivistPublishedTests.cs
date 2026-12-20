using System.Diagnostics;
using System.Globalization;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Modules.Archivist.UI;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;

/// <summary>
/// The published candidate of AR-07A: the real EXE behind its own guard, started by its launchers. The first profile makes a
/// catalogue and its backup on the real page of manual backups; the second profile restores it on the real page of restores, the
/// EXE restarts itself and shows the same catalogue. Both profiles have to be empty before.
/// </summary>
internal static partial class ArchivistTests
{
    private const string RootVariable = "RADIMHUB_AR07A_ROOT", TestVariable = "RADIMHUB_AR07A_TEST", DataVariable = "RADIMHUB_AR07A_DATA", TurnVariable = "RADIMHUB_AR07A_TURN";
    private const string CandidateCatalog = "Sbírka", LocalCatalog = "Místní";

    internal static void RegisterPublished(Action<string, Action> run, string launcher, string evidence) => run("AR-07A: published candidate", () =>
    {
        launcher = Path.GetFullPath(launcher);
        evidence = Path.GetFullPath(evidence);
        string home = Path.GetDirectoryName(launcher)!, data = Path.Combine(home, "data"), restored = data + "-obnova", exe = Path.Combine(home, "candidate", "RadimHub.Shell.exe");
        string second = Path.Combine(home, Path.GetFileNameWithoutExtension(launcher) + "-obnova.cmd");
        Check(File.Exists(launcher) && File.Exists(second) && File.Exists(exe), "a launcher or the EXE is missing");
        void Untouched(string when) { foreach (string root in new[] { data, restored }) Check(!Directory.Exists(root) || !Directory.EnumerateFileSystemEntries(root).Any(), $"{when}: {root} is not empty"); }
        Untouched("before");
        Directory.CreateDirectory(evidence);
        foreach (string? root in new[] { null, "", "data", Path.Combine(home, "elsewhere"), data + "2", Path.Combine(data, ".."), restored + "-obnova" })
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = home };
            start.Environment.Remove(RootVariable);
            if (root != null) start.Environment[RootVariable] = root;
            using var process = Process.Start(start)!;
            Check(process.WaitForExit(30_000) && process.ExitCode == 64, $"started with the root {root ?? "missing"}");
        }
        Untouched("a refused start");
        // Synthetic records with pictures. They stay for the review, as do the profiles and the backup made from them.
        var synthetic = new Env(Path.Combine(home, "synteticka-data"));
        File.Move(PrintExport(synthetic, 130, images: true), Path.Combine(synthetic.Root, "katalog.json"), overwrite: true);
        string media = Path.Combine(synthetic.Root, "obrazky");
        Scan(Path.Combine(media, "P000001_front.jpg"), 1748, 1240, Color.Bisque); Scan(Path.Combine(media, "P000001_back.jpg"), 1748, 1240, Color.Beige);
        Scan(Path.Combine(media, "P000002_front.jpg"), 1240, 1748, Color.Linen);
        string originals = Snapshot(media);
        File.Delete(Path.Combine(synthetic.Root, CandidateBackup));
        string? saved = null;
        string[] steps = ["import a záloha", "obnova a restart EXE", "nový start obnoveného profilu", "nový start původního profilu"];
        for (int turn = 1; turn <= steps.Length; turn++)
        {
            string result = Path.Combine(evidence, "result.txt");
            File.Delete(result);
            var start = new ProcessStartInfo("cmd.exe", ["/d", "/c", turn is 2 or 3 ? second : launcher]) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() };
            start.Environment.Remove(RootVariable); // the launcher sets it itself
            start.Environment["DOTNET_STARTUP_HOOKS"] = typeof(ArchivistTests).Assembly.Location;
            start.Environment[TestVariable] = evidence;
            start.Environment[DataVariable] = synthetic.Root;
            start.Environment[TurnVariable] = turn.ToString(CultureInfo.InvariantCulture);
            using (var process = Process.Start(start)!) Check(process.WaitForExit(30_000), "the launcher does not end");
            var watch = Stopwatch.StartNew();
            string handover = Path.Combine(evidence, "before-restart.txt"), seen = Path.Combine(evidence, "seen.txt");
            File.Delete(handover); File.Delete(seen);
            Process? restarted = null;
            while (!File.Exists(result))
            {
                Check(watch.Elapsed < TimeSpan.FromMinutes(3), "the candidate did not answer");
                if (restarted == null && File.Exists(handover)) restarted = Opened(int.Parse(File.ReadAllLines(handover)[0], CultureInfo.InvariantCulture));
                if (restarted != null) File.WriteAllText(seen, "");
                Thread.Sleep(20);
            }
            string[] lines = File.ReadAllLines(result);
            Console.WriteLine($"  start {turn} ({steps[turn - 1]}): {string.Join(" | ", lines)}");
            int id = int.Parse(lines[0], CultureInfo.InvariantCulture);
            using (var shell = Opened(id))
            {
                File.WriteAllText(seen, ""); // only now may it end
                Check(shell.WaitForExit(30_000), "the candidate did not end");
                Console.WriteLine($"  start {turn}: exit code {shell.ExitCode}{(restarted == null ? "" : ", the restarted process " + (restarted.WaitForExit(30_000) ? restarted.ExitCode : "runs"))}");
                Check(lines[1] == "PASS", string.Join('\n', lines));
                Check(shell.ExitCode == 0 && (turn == 2) == (restarted != null) && restarted is null or { HasExited: true, ExitCode: 0 }, "the exit code");
            }
            restarted?.Dispose();
            File.Delete(seen);
            Check(saved == null || saved == lines[2], "the fingerprint is another one");
            saved = lines[2];
        }
        foreach (string root in new[] { data, restored })
        {
            using (new FileStream(Path.Combine(root, ".candidate.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } // released
            Check(CatalogSnapshot.OfStore(Path.Combine(root, "Modules", "Archivist")).Fingerprint == saved, "the fingerprint read from outside " + root);
        }
        Check(originals == Snapshot(media), "SHA-256 of the originals");
    });

    private const string CandidateBackup = "zaloha-archivist.rhbackup";

    /// <summary>A running process with its handle, so that its exit code can be read after it ends.</summary>
    private static Process Opened(int id) { var process = Process.GetProcessById(id); _ = process.SafeHandle; return process; }

    /// <summary>Waits until the test outside has the handle of this process.</summary>
    private static async Task Seen(string evidence)
    {
        for (int i = 0; i < 1500 && !File.Exists(Path.Combine(evidence, "seen.txt")); i++) await Task.Delay(20);
    }

    /// <summary>Runs inside the published EXE, after its own guard and start.</summary>
    internal static void AttachPublished(string evidence)
    {
        int turn = int.Parse(Environment.GetEnvironmentVariable(TurnVariable)!, CultureInfo.InvariantCulture);
        bool successor = Environment.GetCommandLineArgs().Contains(ShellRestart.Argument, StringComparer.Ordinal);
        string data = Environment.GetEnvironmentVariable(DataVariable)!, backup = Path.Combine(data, CandidateBackup), before = Path.Combine(evidence, "before-restart.txt");
        for (var folder = new DirectoryInfo(Path.GetDirectoryName(typeof(ArchivistTests).Assembly.Location)!); folder != null; folder = folder.Parent)
            if (Directory.Exists(Path.Combine(folder.FullName, "migration", "archivist", "fixtures"))) { _fixtures = Path.Combine(folder.FullName, "migration", "archivist", "fixtures"); break; }
        Application.Idle += Idle;
        async void Idle(object? sender, EventArgs e)
        {
            if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { Visible: true } shell) return;
            Application.Idle -= Idle;
            var result = new List<string> { Environment.ProcessId.ToString(CultureInfo.InvariantCulture) };
            try
            {
                var paths = (HubPaths)AppContext.GetData(RadimHub.Shell.Program.IsolatedDataRoot)!;
                Check(string.Equals(paths.Root, Environment.GetEnvironmentVariable(RootVariable), StringComparison.OrdinalIgnoreCase) && paths.Root.EndsWith("-obnova", StringComparison.Ordinal) == turn is 2 or 3, "another root " + paths.Root);
                Check(shell.Text.Contains("Archivist AR-07a · izolovaný profil", StringComparison.Ordinal), "title " + shell.Text);
                Check(successor ? turn == 2 : true, "an unexpected restart");
                All(shell).OfType<ModuleCard>().Single(c => c.Module.Id == "Archivist").PerformClick();
                var view = All(shell).OfType<ArchivistWorkspace>().Single();
                async Task Ready() { while (view.Busy) await Task.Delay(10); }
                await Ready();
                string media = Path.Combine(data, "obrazky"), note = "";
                if (turn == 1)
                {
                    Check(view.Catalog == null, "the first start is not empty");
                    // Only the system window for choosing a file is skipped; the dialog of the import is the real modal one.
                    view.PickFile = _ => Path.Combine(data, "katalog.json");
                    var drive = DriveImport();
                    Find<FluentButton>(view, "ArchivistWelcomeImport").PerformClick();
                    await drive;
                    await Ready();
                    view.Store.SetMediaFolder(CandidateCatalog, media);
                    await view.SetPrinted(["P000002"], true, after: false);
                    await Ready();
                    view.Navigate(ArchivistWorkspace.Place.Settings);
                    await Task.Delay(1500);
                    ShellUiTests.Capture(shell, Path.Combine(evidence, "ar07a-kandidat-nastaveni.png"));
                    Check(!SidewaysBar(view.SettingsPage), $"a horizontal scroll bar in the settings: {view.SettingsPage.ClientSize} {view.SettingsPage.DisplayRectangle} {view.SettingsPage.HorizontalScroll.Visible}");
                    var (page, tabs) = await BackupPage<ManualPage>(shell, 0);
                    foreach (var box in All(page).OfType<CheckBox>().Where(b => b.Tag is string)) box.Checked = (string)box.Tag! == "Archivist";
                    await page.Export();
                    string told = All(page).OfType<Label>().Single(l => l.Name == "publication").Text;
                    Check(told.StartsWith("Záloha vytvořena a její integrita ověřena", StringComparison.Ordinal), told);
                    await Task.Delay(400);
                    ShellUiTests.Capture(shell, Path.Combine(evidence, "ar07a-kandidat-zaloha.png"));
                    File.Copy(Directory.GetFiles(Path.Combine(paths.Root, "Backups", "V2", "archives"), "*.rhbackup").Single(), backup);
                }
                else if (turn == 2 && !successor)
                {
                    Check(view.Catalog == null && view.Store.Names().Count == 0, "the second profile is not empty");
                    string scans = await InterruptedRename(view, data), digests = Digests(scans), managed = Path.Combine(paths.ModuleDirectory("Archivist"), "managed"), untouched = Snapshot(managed) + Snapshot(scans);
                    var (page, tabs) = await BackupPage<RestorePage>(shell, 2);
                    await page.Scanning;
                    await page.Open(backup);
                    foreach (var box in All(page).OfType<CheckBox>().Where(b => b.Tag is string && b.Enabled)) box.Checked = (string)box.Tag! == "Archivist";
                    All(page).OfType<RadioButton>().Single(r => r.Name == "modeReplace").Checked = true;
                    await page.Preview(false);
                    // The rename of images was interrupted and its journal is damaged, so the restore is refused, says why and changes nothing.
                    string refused = All(page).OfType<Label>().Single(l => l.Name == "restoreStatus").Text;
                    Check(refused.Contains("„Místní“ probíhá nebo zůstalo nedokončené přejmenování obrázků", StringComparison.Ordinal) && !All(page).OfType<CheckBox>().Single(c => c.Name == "confirm").Visible, "the restore was not refused: " + refused);
                    Check(Snapshot(managed) + Snapshot(scans) == untouched, "the refused restore changed something");
                    await Task.Delay(400);
                    ShellUiTests.Capture(shell, Path.Combine(evidence, "ar07a-kandidat-odmitnuta-obnova.png"));
                    // The settings of Archivist cannot finish it and say why. Cancel leaves everything; the consent sets the journal aside as it is.
                    shell.OpenModule("Archivist");
                    await Ready();
                    view.Navigate(ArchivistWorkspace.Place.Settings);
                    while (view.SettingsPage.Reading) await Task.Delay(10);
                    Check(view.SettingsPage.Resolve.Visible, "the settings do not offer the way out");
                    ShellUiTests.Capture(shell, Path.Combine(evidence, "ar07a-kandidat-nedokoncene-prejmenovani.png"));
                    string journal = Directory.GetFiles(managed, "*." + ImageRenameEngine.JournalFileName).Single(), files = Snapshot(scans), catalogs = Snapshot(view.Store.Root);
                    byte[] damaged = File.ReadAllBytes(journal);
                    async Task Press(string button, string? shot)
                    {
                        var resolving = view.ResolveRenamesAsync();
                        ConfirmDialog? asked = null;
                        for (int i = 0; i < 1500 && (asked = Application.OpenForms.OfType<ConfirmDialog>().FirstOrDefault(d => d.Visible)) == null && !resolving.IsCompleted; i++) await Task.Delay(20);
                        Check(asked != null && asked.Facts.Any(f => f.Contains("Chybí seznam položek", StringComparison.Ordinal)), "the question: " + view.NoticeText);
                        await Task.Delay(300);
                        if (shot != null) ShellUiTests.Capture(asked!, Path.Combine(evidence, shot));
                        Find<FluentButton>(asked!, button).PerformClick();
                        await resolving;
                        while (view.Busy || view.SettingsPage.Reading) await Task.Delay(10);
                        Check(Snapshot(scans) == files && Snapshot(view.Store.Root) == catalogs, button + ": the originals or the catalogue changed");
                    }
                    await Press("ArchivistConfirmCancel", "ar07a-kandidat-poskozeny-zaznam.png");
                    Check(view.SettingsPage.Resolve.Visible && File.ReadAllBytes(journal).AsSpan().SequenceEqual(damaged), "the journal after Cancel");
                    await Press("ArchivistConfirmOk", null);
                    Check(!view.SettingsPage.Resolve.Visible && !File.Exists(journal) && File.ReadAllBytes(Directory.GetFiles(PendingRenames.AsideFolder(view.Store)).Single()).AsSpan().SequenceEqual(damaged), "the journal was not set aside: " + view.NoticeText);
                    ShellUiTests.Capture(shell, Path.Combine(evidence, "ar07a-kandidat-odlozeny-zaznam.png"));
                    File.WriteAllText(Path.Combine(data, "odlozeny.sha256"), StrictJson.Sha256(damaged) + "\n" + digests);
                    (page, tabs) = await BackupPage<RestorePage>(shell, 2);
                    await page.Preview(false);
                    string plan = All(page).OfType<Label>().Single(l => l.Name == "plan").Text;
                    Check(plan.Contains("Archivist  •  přidat 1, změnit 0, odstranit 1, zachovat 0", StringComparison.Ordinal), plan + All(page).OfType<Label>().Single(l => l.Name == "restoreStatus").Text);
                    var confirm = All(page).OfType<CheckBox>().Single(c => c.Name == "confirm");
                    page.ScrollControlIntoView(confirm);
                    await Task.Delay(400);
                    ShellUiTests.Capture(shell, Path.Combine(evidence, "ar07a-kandidat-nahled-obnovy.png"));
                    Check(view.Store.Names().Single() == LocalCatalog, "the preview changed the catalogues");
                    File.WriteAllLines(before, [Environment.ProcessId.ToString(CultureInfo.InvariantCulture), Local(paths)]);
                    await Seen(evidence);
                    confirm.Checked = true;
                    await page.ApplyPlan();
                    string end = page.IsDisposed ? "restartuje" : All(page).OfType<Label>().Single(l => l.Name == "restoreStatus").Text;
                    Check(end.Contains("restartuje", StringComparison.Ordinal), "no restart: " + end);
                    return; // this process ends now; the answer comes from the one that follows it
                }
                else if (turn == 2)
                {
                    string[] earlier = File.ReadAllLines(before);
                    File.Delete(before);
                    Check(earlier[0] != result[0], "the same process");
                    string[] kept = File.ReadAllLines(Path.Combine(data, "odlozeny.sha256"));
                    Check(StrictJson.Sha256(File.ReadAllBytes(Directory.GetFiles(PendingRenames.AsideFolder(view.Store)).Single())) == kept[0] && Digests(Path.Combine(data, "obrazky-mistni")) == kept[1], "the journal set aside or the originals after the restore");
                    Check(earlier[1] == Local(paths) && earlier[1].Contains("obrazky-mistni", StringComparison.Ordinal), $"the local settings changed: {earlier[1]} → {Local(paths)}");
                    note = "restart " + earlier[0] + " → " + result[0];
                }
                if (turn is 2 or 3)
                {
                    Check(view.Store.Names().SequenceEqual([CandidateCatalog]) && view.Store.MediaFolder(CandidateCatalog) == null, "catalogues " + string.Join(", ", view.Store.Names()));
                    // The last opened catalogue of this profile was replaced; the only restored one opens by itself.
                    Check(view.NoticeText is null or "", "a notice " + view.NoticeText);
                    if (turn == 2) ShellUiTests.Capture(shell, Path.Combine(evidence, "ar07a-kandidat-po-obnove.png"));
                }
                else Check(view.Store.MediaFolder(CandidateCatalog) == media, "the media folder of the source profile");
                view.Navigate(ArchivistWorkspace.Place.Catalog);
                int printed = view.Catalog == null ? -1 : view.Catalog.Catalog.Records.Count(r => StrictJson.Text(r?["label"]?["status"]) == NativeCatalog.PrintedStatus);
                Check(view.Catalog is { Name: CandidateCatalog, Origin: CatalogOrigin.Edited } open && open.Catalog.Records.Count == 130 && printed == 14, $"catalogue {view.Catalog?.Name}, {view.Catalog?.Catalog.Records.Count} records, {printed} printed");
                await Task.Delay(400);
                if (turn == 3) ShellUiTests.Capture(shell, Path.Combine(evidence, "ar07a-kandidat-restart.png"));
                string fingerprint = CatalogSnapshot.OfStore(paths.ModuleDirectory("Archivist")).Fingerprint;
                var archived = await Task.Run(() => ArchivedCatalogs.ReadAsync(backup));
                Check(archived!.Snapshot.Fingerprint == fingerprint, "the backup has another fingerprint than the profile");
                result.Insert(1, "PASS"); result.Add(fingerprint); result.Add(shell.Text); result.Add(note);
            }
            catch (Exception error) { result.Insert(1, "FAIL"); result.Add(error.ToString()); }
            string temporary = Path.Combine(evidence, "result.tmp");
            File.WriteAllLines(temporary, result);
            File.Move(temporary, Path.Combine(evidence, "result.txt"), overwrite: true);
            await Seen(evidence);
            shell.Close();
        }
    }

    /// <summary>The own settings of the computer without the name of the catalogue opened last, which opening writes.</summary>
    private static string Local(HubPaths paths)
    {
        var note = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(paths.ModuleDirectory("Archivist"), "workspace.json")))!.AsObject();
        note.Remove("catalog");
        return note.ToJsonString();
    }

    private static string Digests(string folder) => string.Join('|', Directory.GetFiles(folder).Select(p => StrictJson.Sha256(File.ReadAllBytes(p))).Order(StringComparer.Ordinal));

    /// <summary>Gives the profile a catalogue of its own whose rename of images (R3) ended in the middle, as after a power failure, and damaged its journal.</summary>
    private static async Task<string> InterruptedRename(ArchivistWorkspace view, string data)
    {
        string scans = Path.Combine(data, "obrazky-mistni"), source = Path.Combine(data, "mistni.json");
        if (Directory.Exists(scans)) Directory.Delete(scans, recursive: true);
        Directory.CreateDirectory(scans);
        File.WriteAllText(Path.Combine(scans, "stará.jpg"), "synthetic 1");
        File.WriteAllText(Path.Combine(scans, "P000002_front.JPG"), "synthetic 2");
        File.WriteAllText(source, """{"version":"1.7.0","postcards":[{"id":"P000001","title":"A","imageFrontRelativePath":"stará.jpg","imageFrontFileName":"stará.jpg"},{"id":"P000002","title":"B","imageFrontRelativePath":"P000002_front.JPG","imageFrontFileName":"P000002_front.JPG"}]}""");
        await Task.Run(() =>
        {
            var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
            var open = view.Store.Import(source, plan, plan.Id, LocalCatalog);
            view.Store.SetMediaFolder(LocalCatalog, scans);
            try { ImageRenameEngine.ExecuteCore(view.Store, open, scans, ImageRenamePlan.Build(open.Catalog, scans), null, default, null, new((step, _) => { if (step == "beforeCaseSecondMove") throw new CrashException(); })); }
            catch (CrashException) { }
            Check(ImageRenameEngine.HasPendingJournal(open), "the rename was not interrupted");
            // And the journal has lost its list (AR07A-RV-04).
            string journal = open.Place.Beside(ImageRenameEngine.JournalFileName);
            var doc = StrictJson.Parse(File.ReadAllBytes(journal)).AsObject();
            doc.Remove("entries");
            File.WriteAllBytes(journal, StrictJson.Write(doc));
        });
        return scans;
    }

    private static async Task<(T Page, FluentTabControl Tabs)> BackupPage<T>(MainForm shell, int tab) where T : Control
    {
        shell.OpenModule(HubHeader.SettingsId);
        All(shell).OfType<HubButton>().Single(b => b.Name == "SettingsSection4").PerformClick();
        var tabs = All(shell).OfType<FluentTabControl>().Single(t => t.Name == "SettingsBackupTabs");
        tabs.SelectedIndex = tab;
        await Task.Delay(400);
        return (All(tabs.TabPages[tab]).OfType<T>().Single(), tabs);
    }
}
