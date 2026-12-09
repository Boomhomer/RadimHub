using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.ImageDownloading;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using RadimHub.Shell;
using static ImageWorkspaceTests;

/// <summary>
/// IC-E6 (RH-074): the persistent work list worklist.json. The store (format, revision, foreign writers, unreadable and newer
/// documents), the list and its results after a closed tab and after a restart, interrupted batches, the check of sources and
/// outputs, the life cycle of the managed download store, the backup boundary and the rate of saving. Only isolated temporary
/// data folders are used.
/// </summary>
internal static class IceWorklistUiTests
{
    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("IC-E6 store: format, round trip, foreign writer, unreadable and newer document, no empty file", Store);
        run("IC-E6 list and results survive a closed tab and a restart; checks of sources and outputs", Persistence);
        run("IC-E6 interrupted batch and uncertain publication: shown, nothing repeats by itself", Interrupted);
        run("IC-E6 managed downloads: origin kept, removal only when nothing refers, links and externals untouched", Downloads);
        run("IC-E6 backup leaves the work list and downloads out; saving is rate limited and in the background", BackupAndRate);
        if (screenshots is not null) run("IC-E6 captures: restored list in Light and Dark, details", () => Captures(screenshots));
    }

    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();

    private static string NewRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-E6-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Fotografie"));
        return root;
    }

    private static void Delete(string root)
    {
        Check(Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(root).StartsWith("RadimHub-E6-"));
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    private static string Fixture(string root, string name, Color color, int width = 320, int height = 200)
    {
        string path = Path.Combine(root, "Fotografie", name);
        using var image = new Bitmap(width, height);
        using (var g = Graphics.FromImage(image)) { g.Clear(color); using var brush = new SolidBrush(Color.White); g.FillEllipse(brush, 40, 30, width / 2, height / 2); }
        image.Save(path, ImageFormat.Png);
        return path;
    }

    /// <summary>RadimNexus with only Prism over one data root; disposing it closes the application.</summary>
    private sealed class App : IDisposable
    {
        internal TaskService Tasks { get; } = new();
        internal ImageConverterModule Module { get; } = new();
        private readonly ModuleHost _host;
        internal MainForm Shell { get; }
        internal ConverterWorkspace View => (ConverterWorkspace)Module.Screen;
        internal ListView List => Find<ListView>(View, "Images");
        internal string Data { get; }
        internal App(string root)
        {
            var paths = new HubPaths(root);
            Data = paths.ModuleDirectory("ImageConverter");
            _host = new([Module], paths, Tasks);
            Shell = new(_host, Tasks, new(Path.Combine(root, "settings"))) { ClientSize = new(1280, 820), StartPosition = FormStartPosition.Manual, Location = new(20, 20) };
            Shell.Show(); Shell.OpenModule("ImageConverter"); Application.DoEvents();
        }
        internal string WorklistFile => Path.Combine(Data, PrismWorklistStore.FileName);
        internal void Import(params string[] paths) { View.Import(paths.Select(p => new ImageBatchInput(p))); Pump(() => !View.Importing, 120); }
        internal void Output(string directory)
        {
            Find<ComboBox>(View, "OutputLocation").SelectedIndex = 0;
            Find<TextBox>(View, "OutputDirectory").Text = directory; Application.DoEvents();
        }
        internal void Batch()
        {
            View.StartBatch();
            Pump(() => View.BatchRunning || View.LastBatchResult is not null, 30);
            Pump(() => !View.BatchRunning && Tasks.IsQuiescent, 120);
        }
        internal string State(string path)
        {
            int index = View.VisibleItems.Select(i => i.Path).ToList().IndexOf(path);
            Check(index >= 0, "row of " + path);
            return List.Items[index].SubItems[5].Text;
        }
        internal string Status => Find<Label>(View, "WorkspaceStatus").Text;
        internal void Flush() { Check(View.Worklist.FlushAsync().Wait(30_000), "worklist flush"); }
        internal void CloseTab()
        {
            var closing = Shell.CloseModulesAsync(["ImageConverter"]);
            Pump(() => closing.IsCompleted, 60);
            Check(closing.Result, "tab did not close");
        }
        internal void ReopenTab() { Shell.OpenModule("ImageConverter"); Application.DoEvents(); }
        public void Dispose()
        {
            if (!Shell.IsDisposed) { Shell.Close(); Pump(() => Shell.IsDisposed, 60); }
            Shell.Dispose(); _host.Dispose(); Module.Dispose(); Tasks.Dispose();
        }
    }

    private static void Store()
    {
        string root = NewRoot();
        try
        {
            string data = Path.Combine(root, "data");
            Directory.CreateDirectory(data);
            string file = Path.Combine(data, PrismWorklistStore.FileName);
            var store = new PrismWorklistStore(data, null);
            Check(store.Load() is (null, null) && store.BlockReason is null, "missing document");
            // An empty list is not written when no document exists.
            Check(store.Save(WorklistDocument.Empty, out _) && !File.Exists(file), "empty list written");
            var image = new WorklistImage(ImageFileFormat.Png, 320, 200, 8, false, 1, "sRGB", false, 1);
            var document = WorklistDocument.Empty with
            {
                Items = [new(@"C:\Fotky\a.png", @"C:\Fotky", 1234) { WriteUtc = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc), Image = image, Origin = "https://cdn.example/a.png?…",
                    Result = new(BatchItemState.Completed, @"D:\Vystup\a.webp", null, null, null, new DateTime(2026, 12, 9, 11, 0, 0, DateTimeKind.Utc)) { Width = 320, Height = 200, OutputBytes = 99 } },
                    new(@"C:\Fotky\b.png", @"C:\Fotky", 10) { ErrorCode = "InvalidImage", Error = "Poškozený soubor." }],
                Selected = [@"C:\Fotky\b.png"], SortColumn = 4, Descending = true
            };
            Check(store.Save(document, out string? error) && File.Exists(file), "save: " + error);
            string json = File.ReadAllText(file);
            Check(json.Contains("\"format\":\"radimhub-imageconverter-worklist\"") && json.Contains("\"version\":1") && json.Length < 2000, "format: " + json);
            var again = new PrismWorklistStore(data, null).Load();
            Check(again.Document is { } loaded && loaded.Items.Count == 2 && loaded.Items[0].Result!.OutputPath == @"D:\Vystup\a.webp" &&
                loaded.Items[0].Image == image && loaded.Items[0].WriteUtc == document.Items[0].WriteUtc && loaded.Selected.Single() == @"C:\Fotky\b.png" &&
                loaded.SortColumn == 4 && loaded.Descending && loaded.Items[1].ErrorCode == "InvalidImage", "round trip");

            // Another writer: the first store notices the change and stops writing instead of replacing it.
            var first = new PrismWorklistStore(data, null); first.Load();
            var second = new PrismWorklistStore(data, null); second.Load();
            Check(second.Save(document with { SortColumn = 1 }, out _), "second writer");
            byte[] foreign = File.ReadAllBytes(file);
            Check(!first.Save(document with { SortColumn = 2 }, out error) && first.BlockReason is not null && error!.Contains("jiný program"), "foreign change: " + error);
            Check(File.ReadAllBytes(file).AsSpan().SequenceEqual(foreign), "foreign document replaced");
            Check(!first.Save(document, out _), "blocked for the session");

            // A newer format is neither read nor written.
            string newer = "{\"format\":\"radimhub-imageconverter-worklist\",\"version\":2,\"items\":[],\"future\":1}";
            File.WriteAllText(file, newer);
            var later = new PrismWorklistStore(data, null);
            Check(later.Load() is (null, { } message) && message.Contains("novější"), "newer");
            Check(!later.Save(document, out _) && File.ReadAllText(file) == newer, "newer overwritten");

            // An unreadable document (also an unknown member of this version) is kept as an exact copy; an empty list starts.
            foreach (string bad in new[] { "{nesmysl", "{\"format\":\"radimhub-imageconverter-worklist\",\"version\":1,\"items\":[],\"neznamy\":true}",
                "{\"format\":\"radimhub-imageconverter-worklist\",\"version\":1,\"items\":[{\"path\":\"relativni.png\",\"root\":\"\",\"bytes\":1}]}" })
            {
                foreach (string copy in Directory.GetFiles(data, "worklist.unreadable-*")) File.Delete(copy);
                File.WriteAllText(file, bad);
                var damaged = new PrismWorklistStore(data, null);
                Check(damaged.Load() is (null, { } note) && note.Contains("kopie"), "unreadable: " + bad);
                string kept = Directory.GetFiles(data, "worklist.unreadable-*").Single();
                Check(File.ReadAllText(kept) == bad, "copy differs");
                Check(damaged.Save(document, out error) && new PrismWorklistStore(data, null).Load().Document?.Items.Count == 2, "write after unreadable: " + error);
            }
        }
        finally { Delete(root); }
    }

    private static void Persistence()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "a.png", Color.Firebrick), b = Fixture(root, "b.png", Color.SteelBlue, 640, 400), c = Fixture(root, "c.png", Color.Olive);
            string output = Path.Combine(root, "out");
            using (var app = new App(root))
            {
                app.View.WorklistIntervalForTest = 100;
                app.Import(a, b, c);
                app.Output(output);
                app.Batch();
                Check(Directory.GetFiles(output).Length == 3, "batch output");
                app.View.SortBy(4); app.View.SortBy(4);
                int index = app.View.VisibleItems.Select(i => i.Path).ToList().IndexOf(b);
                app.List.SelectedIndices.Clear(); app.List.SelectedIndices.Add(index); Pump(() => app.View.SelectedPaths.Contains(b));
                string expected = app.State(a);
                Check(expected.StartsWith("Dokončeno"), "state " + expected);
                var order = app.View.VisibleItems.Select(i => i.Path).ToArray();

                // Closing the tab keeps the list and the results.
                app.CloseTab();
                Check(File.Exists(app.WorklistFile), "worklist not saved at close");
                app.ReopenTab();
                Check(app.View.Items.Count == 3 && app.View.VisibleItems.Select(i => i.Path).SequenceEqual(order), "order after reopen");
                Check(app.View.SelectedPaths.SetEquals([b]) && app.List.Columns[4].Text.EndsWith("↓"), "selection or sort: " + string.Join(";", app.View.SelectedPaths) + " / " + app.List.Columns[4].Text + " / " + File.ReadAllText(app.WorklistFile)[^200..]);
                Check(app.View.History.Count == 3 && app.View.History.Values.All(r => r.State == BatchItemState.Completed && r.OutputPath is not null && File.Exists(r.OutputPath)), "history");
                Check(app.View.Items.Single(i => i.Path == b).Image is { Width: 640, Height: 400 }, "facts");
                Pump(() => !app.View.CheckingFiles, 30);
                Check(app.State(a).StartsWith("Dříve · Dokončeno") && !app.State(a).Contains("chybí"), "history state " + app.State(a));
                Check(app.List.Items[0].SubItems[6].Text.StartsWith(output), "output column");
                Check(app.View.Outcomes.Count == 0 && app.View.LastBatchResult is null && app.Tasks.IsQuiescent, "restore must not convert");
            }
            // Between sessions: an output disappears, a source changes, another source disappears.
            string aOut = Directory.GetFiles(output, "a.*").Single();
            File.Delete(aOut);
            File.SetLastWriteTimeUtc(b, DateTime.UtcNow.AddMinutes(5));
            File.Delete(c);
            using (var app = new App(root))
            {
                Pump(() => !app.View.CheckingFiles, 30);
                Check(app.View.Items.Count == 3, "missing source dropped");
                Check(app.View.Checks[a].OutputMissing && app.State(a).Contains("výstup chybí"), "output missing: " + app.State(a));
                Check(app.View.Checks[b].Source == SourceAvailability.Changed && app.State(b).Contains("zdroj se změnil"), "changed: " + app.State(b));
                Check(app.View.Checks[c].Source == SourceAvailability.Missing && app.State(c) == "Zdroj nebyl nalezen", "missing: " + app.State(c));
                Check(app.Status.Contains("nenalezeno"), "status " + app.Status);
                // The missing source stays out of the batch; the others are converted again by the user's decision.
                Find<ComboBox>(app.View, "CollisionPolicy").SelectedIndex = 1; Application.DoEvents();
                app.Batch();
                Check(app.View.LastBatchResult is { } result && result.Items.Length == 2 && result.Error is null, "batch without the missing source: " + app.Status);
                Check(app.View.Outcomes.ContainsKey(a) && app.View.Outcomes.ContainsKey(b) && !app.View.History.ContainsKey(a) && app.View.History.ContainsKey(c), "results replace history");
                Check(app.State(c) == "Zdroj nebyl nalezen" && app.View.Items.Count == 3, "missing kept");
                // Checking again after the file is back.
                File.Copy(a, c);
                app.View.CheckFiles();
                Pump(() => !app.View.Importing && !app.View.CheckingFiles, 60);
                Pump(() => !app.View.Importing && !app.View.CheckingFiles, 60);
                Check(!app.View.Checks.ContainsKey(c) || app.View.Checks[c].Source == SourceAvailability.Available, "file back: " + app.State(c));
                // Another content under the same name: inspected anew, and the earlier result no longer describes it.
                Check(app.View.Items.Single(i => i.Path == c).Bytes == new FileInfo(c).Length && app.State(c).Contains("není aktuální"), "rescanned: " + app.State(c));
            }
        }
        finally { Delete(root); }
    }

    private static void Interrupted()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "a.png", Color.Firebrick), b = Fixture(root, "b.png", Color.SteelBlue);
            string output = Path.Combine(root, "out");
            string file;
            using (var app = new App(root))
            {
                app.Import(a, b);
                app.Output(output);
                // A batch start is saved at once: its sources are interrupted until the batch finishes.
                app.View.StartBatch();
                Check(app.View.BatchRunning, "batch");
                var snapshot = app.View.WorklistSnapshotNow();
                Check(snapshot.Document.Items.All(i => i.Result is { Interrupted: true }), "running marked");
                app.Flush();
                file = app.WorklistFile;
                Check(File.ReadAllText(file).Contains("\"interrupted\":true"), "running not saved at start");
                Pump(() => !app.View.BatchRunning && app.Tasks.IsQuiescent, 120);
                app.Flush();
                Check(!File.ReadAllText(file).Contains("\"interrupted\":true"), "results not saved after the batch");
                // The pure step used at an exit during a batch: results of the finished batch replace the marks.
                var patched = ConverterWorkspace.Finished(snapshot.Document, app.View.LastBatchResult!, [.. app.View.Items]);
                Check(patched.Items.All(i => i.Result is { Interrupted: false, State: BatchItemState.Completed }), "patched");
            }
            // A crash during a batch: the saved list says interrupted; an uncertain publication of b.
            var store = new PrismWorklistStore(Path.GetDirectoryName(file)!, null);
            var saved = store.Load().Document!;
            var crashed = saved with
            {
                Items = saved.Items.Select(i => i.Path == a ? i with { Result = WorklistResult.Running(i.Bytes, i.WriteUtc, DateTime.UtcNow) }
                    : i with { Result = new(BatchItemState.Failed, null, null, nameof(ImageErrorCode.PublicationUncertain), "Publikace nebyla potvrzena.", DateTime.UtcNow) }).ToArray()
            };
            Check(store.Save(crashed, out string? error), error ?? "");
            foreach (string produced in Directory.GetFiles(output)) File.Delete(produced);
            using (var app = new App(root))
            {
                Check(app.Status.Contains("nedokončené dávky"), "status " + app.Status);
                Pump(() => !app.View.CheckingFiles, 30);
                Check(app.State(a) == "Přerušeno · výsledek neznámý", "interrupted: " + app.State(a));
                Check(app.State(b).Contains("Chyba") && app.State(b).StartsWith("Dříve"), "uncertain: " + app.State(b));
                Pump(() => app.Tasks.IsQuiescent, 10); Application.DoEvents(); Thread.Sleep(300); Application.DoEvents();
                Check(app.View.LastBatchResult is null && Directory.GetFiles(output).Length == 0, "something ran by itself");
                // An uncertain publication blocks a new batch as in the session where it happened.
                app.View.StartBatch();
                Check(!app.View.BatchRunning && app.View.LastBatchResult is null && app.Status.Contains("neurčitou"), "uncertain not blocking: " + app.Status);
                // After removing it, the user decides to convert the interrupted source again.
                int index = app.View.VisibleItems.Select(i => i.Path).ToList().IndexOf(b);
                app.List.SelectedIndices.Clear(); app.List.SelectedIndices.Add(index); Pump(() => app.View.SelectedPaths.Contains(b));
                app.View.RemoveSelected();
                app.Batch();
                Check(app.View.LastBatchResult?.Items.Single().State == BatchItemState.Completed && !app.View.History.ContainsKey(a), "new batch");
                Check(File.Exists(b), "removing an item deleted the original");
            }
        }
        finally { Delete(root); }
    }

    private sealed class Server(Func<Uri, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request.RequestUri!);
    }

    private static void Downloads()
    {
        using var s = new Session();
        Load(s, new ImageBatchInput(s.A));
        byte[] png = File.ReadAllBytes(s.B);
        s.View.DownloadEngineForTest = settings => new ImageDownloadEngine(settings, new Server(_ =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(png) { Headers = { ContentType = new("image/png") } } })));
        var result = IceUrlUiTests.Run(s, "https://cdn.example/foto/boty.png?token=TAJNE");
        string downloaded = result.Downloaded.Single();
        string store = s.View.DownloadStore;
        // Files of the store nothing refers to: an old one, a fresh one, and a link to a folder of the user.
        string old = Path.Combine(store, "20200101-000000-aaaaaaaa", "stary.png");
        Directory.CreateDirectory(Path.GetDirectoryName(old)!); File.WriteAllBytes(old, png);
        Age(old); Age(Path.GetDirectoryName(old)!);
        string fresh = Path.Combine(store, "20200101-000000-bbbbbbbb", "cerstvy.png");
        Directory.CreateDirectory(Path.GetDirectoryName(fresh)!); File.WriteAllBytes(fresh, png);
        string outside = Path.Combine(s.Root, "Uzivatel"); Directory.CreateDirectory(outside);
        string precious = Path.Combine(outside, "cenny.png"); File.WriteAllBytes(precious, png); Age(precious);
        string link = Path.Combine(store, "odkaz");
        try
        {
        using (var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{outside}\"") { CreateNoWindow = true, UseShellExecute = false }))
            mklink!.WaitForExit();
        Check(Directory.Exists(link), "junction");

        // The origin is kept with the list; the reopened workspace cleans the store of what the saved list does not hold.
        s.View.WorklistIntervalForTest = 100;
        Pump(() => s.View.Items.Count == 2, 30);
        var closing = s.Shell.CloseModulesAsync(["ImageConverter"]); Pump(() => closing.IsCompleted, 60); Check(closing.Result, "close");
        string worklist = Path.Combine(Path.GetDirectoryName(store)!, PrismWorklistStore.FileName);
        Check(!File.ReadAllText(worklist).Contains("TAJNE") && new PrismWorklistStore(Path.GetDirectoryName(worklist)!, null).Load().Document!.Items.Any(i => i.Origin == "https://cdn.example/foto/boty.png?…"), "origin or secret: " + File.ReadAllText(worklist));
        s.Shell.OpenModule("ImageConverter"); Application.DoEvents();
        s.View.Worklist.CleanupGrace = TimeSpan.FromMinutes(10);
        s.View.WorklistIntervalForTest = 100;
        Check(s.View.Origin(downloaded) == "https://cdn.example/foto/boty.png?…" && s.View.Items.Count == 2, "origin after reopen");
        Pump(() => s.View.Worklist.LastCleanup is not null, 30);
        Check(!File.Exists(old) && !Directory.Exists(Path.GetDirectoryName(old)), "old unreferenced file kept");
        Check(File.Exists(fresh) && File.Exists(downloaded) && File.Exists(precious) && Directory.Exists(link), "referenced, fresh or linked file removed");

        // Removing the downloaded item: its file goes once the list without it is saved; the external original stays.
        s.View.Worklist.CleanupGrace = TimeSpan.Zero;
        int index = s.View.VisibleItems.Select(i => i.Path).ToList().IndexOf(downloaded);
        s.List.SelectedIndices.Clear(); s.List.SelectedIndices.Add(index); Pump(() => s.View.SelectedPaths.Contains(downloaded));
        var before = s.View.Worklist.LastCleanup;
        s.View.RemoveSelected();
        Check(Find<Label>(s.View, "WorkspaceStatus").Text.Contains("spravované"), "status");
        Pump(() => !ReferenceEquals(s.View.Worklist.LastCleanup, before), 30);
        Check(!File.Exists(downloaded) && File.Exists(s.A) && File.Exists(precious) && Directory.Exists(link), "cleanup after removal");
        Check(!File.ReadAllText(worklist).Contains(Path.GetFileName(downloaded)), "saved list still refers to it");
        // An external original is never removed with its item, and never by a cleanup.
        s.View.ClearImages();
        Pump(() => File.ReadAllText(worklist).Contains("\"items\":[]"), 30);
        Check(File.Exists(s.A) && File.Exists(s.B), "external originals");
        // After an unreadable list nothing of the store is removed in that session: its kept copy may refer to it.
        var closed = s.Shell.CloseModulesAsync(["ImageConverter"]); Pump(() => closed.IsCompleted, 60); Check(closed.Result, "close");
        File.WriteAllText(worklist, "{nesmysl");
        string orphan = Path.Combine(store, "20200101-000000-cccccccc", "sirotek.png");
        Directory.CreateDirectory(Path.GetDirectoryName(orphan)!); File.WriteAllBytes(orphan, png); Age(orphan);
        s.Shell.OpenModule("ImageConverter"); Application.DoEvents();
        s.View.Worklist.CleanupGrace = TimeSpan.Zero; s.View.WorklistIntervalForTest = 100;
        Check(Directory.GetFiles(Path.GetDirectoryName(worklist)!, "worklist.unreadable-*").Length == 1, "copy of the unreadable list");
        Load(s, new ImageBatchInput(s.A));
        s.View.RemoveSelected(); s.View.ClearImages();
        var pause = Stopwatch.StartNew(); while (pause.ElapsedMilliseconds < 800) { Application.DoEvents(); Thread.Sleep(10); }
        Check(s.View.Worklist.FlushAsync().Wait(30_000) && s.View.Worklist.LastCleanup is null && File.Exists(orphan), "cleanup after an unreadable list");
        s.SameSources();
        }
        finally { if (Directory.Exists(link)) Directory.Delete(link); }
    }

    private static void Age(string path)
    {
        var time = DateTime.UtcNow.AddDays(-2);
        if (Directory.Exists(path)) { Directory.SetCreationTimeUtc(path, time); Directory.SetLastWriteTimeUtc(path, time); }
        else { File.SetCreationTimeUtc(path, time); File.SetLastWriteTimeUtc(path, time); }
    }

    private static void BackupAndRate()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "zalohovany-zdroj.png", Color.Firebrick);
            using var app = new App(root);
            app.Import(a);
            app.View.WorklistIntervalForTest = 400;
            Pump(() => File.Exists(app.WorklistFile), 10);
            Directory.CreateDirectory(Path.Combine(app.Data, "downloads", "x"));
            File.WriteAllBytes(Path.Combine(app.Data, "downloads", "x", "stazeny-obrazek.png"), File.ReadAllBytes(a));
            // Many changes in a short time: at most a few writes, and none of them on the user interface thread.
            app.Flush();
            int writes = app.View.Worklist.Writes;
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 40; i++) { app.View.SortBy(i % 5); Application.DoEvents(); }
            long elapsed = watch.ElapsedMilliseconds;
            var settle = Stopwatch.StartNew();
            while (settle.ElapsedMilliseconds < 1500) { Application.DoEvents(); Thread.Sleep(10); }
            app.Flush();
            int added = app.View.Worklist.Writes - writes;
            Check(added is >= 1 and <= 5, $"writes {added} in {elapsed} ms");

            // The standard backup carries settings, profiles and assets, never the work list or downloaded sources.
            string archive = Path.Combine(root, "zaloha.rhbak");
            new BackupEngine(new BackupRegistry([ImageConverterTransfer.Backup(app.Data)])).ExportManualAsync(archive).GetAwaiter().GetResult();
            string text = Read(archive);
            Check(!text.Contains("zalohovany-zdroj") && !text.Contains("stazeny-obrazek") && !text.Contains("radimhub-imageconverter-worklist"), "backup contains the work list");
        }
        finally { Delete(root); }
    }

    private static string Read(string archive)
    {
        byte[] bytes = File.ReadAllBytes(archive);
        if (bytes.Length > 1 && bytes[0] == 'P' && bytes[1] == 'K')
        {
            using var zip = ZipFile.OpenRead(archive);
            var text = new StringBuilder();
            foreach (var entry in zip.Entries) { using var reader = new StreamReader(entry.Open()); text.Append(reader.ReadToEnd()); }
            return text.ToString();
        }
        return Encoding.UTF8.GetString(bytes);
    }

    private static void Captures(string directory)
    {
        Directory.CreateDirectory(directory);
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "atelier-01.png", Color.Firebrick), b = Fixture(root, "modra-kompozice.png", Color.SteelBlue),
                c = Fixture(root, "chybejici.png", Color.Olive), d = Fixture(root, "prerusena.png", Color.DarkSlateGray);
            string output = Path.Combine(root, "out");
            string file;
            using (var app = new App(root))
            {
                app.Import(a, b, c, d); app.Output(output); app.Batch();
                file = app.WorklistFile;
            }
            var store = new PrismWorklistStore(Path.GetDirectoryName(file)!, null);
            var saved = store.Load().Document!;
            Check(store.Save(saved with { Items = saved.Items.Select(i => i.Path == d ? i with { Result = WorklistResult.Running(i.Bytes, i.WriteUtc, DateTime.UtcNow) } : i).ToArray() }, out _));
            File.Delete(Directory.GetFiles(output, "modra-kompozice.*").Single());
            File.Delete(c);
            using (var app = new App(root))
            {
                Pump(() => !app.View.CheckingFiles, 30);
                foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
                {
                    app.Shell.SetTheme(theme); Application.DoEvents();
                    Save(app.Shell, directory, "worklist-restored-" + theme.ToString().ToLowerInvariant());
                }
                int index = app.View.VisibleItems.Select(i => i.Path).ToList().IndexOf(d);
                app.List.SelectedIndices.Clear(); app.List.SelectedIndices.Add(index); Pump(() => app.View.SelectedPaths.Contains(d));
                app.View.ShowFullDetails(); Application.DoEvents();
                var details = Application.OpenForms.Cast<Form>().Single(f => f.Text == "Úplný detail obrázku a dávky");
                Save(details, directory, "worklist-details-interrupted");
                details.Hide();
                // The context menu is a window of its own (not in a capture of the shell): its command is checked instead.
                var menu = (ContextMenuStrip)app.List.ContextMenuStrip!;
                Check(menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Name == "CheckFiles") is { Enabled: true, Text: "Zkontrolovat soubory" }, "menu command");
                Save(app.Shell, directory, "worklist-selected-interrupted");
            }
        }
        finally { Delete(root); }
    }

    private static void Save(Form form, string directory, string name)
    {
        form.Refresh(); Application.DoEvents();
        using var image = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        using (var graphics = Graphics.FromImage(image))
        {
            nint dc = graphics.GetHdc();
            try { Check(PrintWindow(form.Handle, dc, 3), "Live screenshot failed"); } finally { graphics.ReleaseHdc(dc); }
        }
        image.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
}
