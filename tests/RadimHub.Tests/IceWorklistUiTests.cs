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
/// outputs, the life cycle of the managed download store, the backup boundary and the rate of saving. IC-E6.1: the revision
/// check before a cleanup, the ledger of Prism's own files, recovery after an unreadable list, cleanup against imports, visible
/// failures of saving and the start record of a batch. Only isolated temporary data folders are used.
/// </summary>
internal static class IceWorklistUiTests
{
    private static string? _shots;

    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        _shots = screenshots;
        run("IC-E6 store: format, round trip, foreign writer, unreadable and newer document, no empty file", Store);
        run("IC-E6 list and results survive a closed tab and a restart; checks of sources and outputs", Persistence);
        run("IC-E6 interrupted batch and uncertain publication: shown, nothing repeats by itself", Interrupted);
        run("IC-E6.1 managed downloads: only recorded files of Prism go; foreign, replaced, linked files stay; import stops a cleanup", Downloads);
        run("IC-E6.1 unreadable list: its files stay after reopen and restart; a foreign list stops every cleanup", Recovery);
        run("IC-E6.1 failed saves are shown in the session, at tab close and at exit; a batch needs its start record", LastWrite);
        run("IC-E6.2 ownership proof: SHA-256 through the protected handle; records without proof never remove anything", Proof);
        run("IC-E6.2 a batch the work list cannot record starts only with the user's explicit consent", Consent);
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
            Check(store.Save(WorklistDocument.Empty) is { Published: true, Changed: false } && !File.Exists(file), "empty list written");
            var image = new WorklistImage(ImageFileFormat.Png, 320, 200, 8, false, 1, "sRGB", false, 1);
            var document = WorklistDocument.Empty with
            {
                Items = [new(@"C:\Fotky\a.png", @"C:\Fotky", 1234) { WriteUtc = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc), Image = image, Origin = "https://cdn.example/a.png?…",
                    Result = new(BatchItemState.Completed, @"D:\Vystup\a.webp", null, null, null, new DateTime(2026, 12, 9, 11, 0, 0, DateTimeKind.Utc)) { Width = 320, Height = 200, OutputBytes = 99 } },
                    new(@"C:\Fotky\b.png", @"C:\Fotky", 10) { ErrorCode = "InvalidImage", Error = "Poškozený soubor." }],
                Selected = [@"C:\Fotky\b.png"], SortColumn = 4, Descending = true
            };
            var saved = store.Save(document);
            Check(saved is { Published: true, Changed: true } && File.Exists(file), "save: " + saved.Error);
            string? error;
            string json = File.ReadAllText(file);
            Check(json.Contains("\"format\":\"radimhub-imageconverter-worklist\"") && json.Contains("\"version\":3") && json.Length < 2000, "format: " + json);
            var again = new PrismWorklistStore(data, null).Load();
            Check(again.Document is { } loaded && loaded.Items.Count == 2 && loaded.Items[0].Result!.OutputPath == @"D:\Vystup\a.webp" &&
                loaded.Items[0].Image == image && loaded.Items[0].WriteUtc == document.Items[0].WriteUtc && loaded.Selected.Single() == @"C:\Fotky\b.png" &&
                loaded.SortColumn == 4 && loaded.Descending && loaded.Items[1].ErrorCode == "InvalidImage", "round trip");

            // Another writer: the first store notices the change and stops writing instead of replacing it.
            var first = new PrismWorklistStore(data, null); first.Load();
            var second = new PrismWorklistStore(data, null); second.Load();
            Check(second.Save(document with { SortColumn = 1 }).Published, "second writer");
            byte[] foreign = File.ReadAllBytes(file);
            error = first.Save(document with { SortColumn = 2 }).Error;
            Check(first.BlockReason is not null && error!.Contains("jiný program"), "foreign change: " + error);
            Check(File.ReadAllBytes(file).AsSpan().SequenceEqual(foreign), "foreign document replaced");
            Check(!first.Save(document).Published, "blocked for the session");

            // E6-R01: an unchanged snapshot is no proof that the file is still ours. Another writer changes the list after this
            // store published it; saving the same snapshot again is refused and no cleanup runs, now or later.
            var mine = new PrismWorklistStore(data, null); mine.Load();
            var published = document with { SortColumn = 5 };
            Check(mine.Save(published) is { Published: true, Changed: true }, "publish");
            Check(mine.Save(published) is { Published: true, Changed: false }, "unchanged and still current");
            bool cleaned = false;
            Check(mine.CleanIfCurrent(document, () => { cleaned = true; return new(0, 0, [], []); }, out string? refusal) is null && !cleaned && refusal is not null, "cleanup of another list");
            Check(mine.CleanIfCurrent(published, () => { cleaned = true; return new(0, 0, [], []); }, out refusal) is not null && cleaned, "cleanup of the published list: " + refusal);
            cleaned = false;
            Check(new PrismWorklistStore(data, null) is var other && other.Load().Document is not null && other.Save(published with { SortColumn = 6 }).Published, "foreign writer");
            foreign = File.ReadAllBytes(file);
            Check(mine.Save(published) is { Published: false } result && result.Error!.Contains("jiný program") && mine.BlockReason is not null, "unchanged snapshot over a foreign revision");
            Check(mine.CleanIfCurrent(published, () => { cleaned = true; return new(0, 0, [], []); }, out refusal) is null && !cleaned, "cleanup after a foreign revision");
            Check(File.ReadAllBytes(file).AsSpan().SequenceEqual(foreign), "foreign revision replaced");
            // The same with the revision changed between the save and the cleanup.
            var late = new PrismWorklistStore(data, null); late.Load();
            var current = late.Load().Document! with { SortColumn = 1 };
            Check(late.Save(current).Published, "late publish");
            File.WriteAllBytes(file, PrismWorklistStore.Encode(current with { SortColumn = 2 }));
            Check(late.CleanIfCurrent(current, () => { cleaned = true; return new(0, 0, [], []); }, out refusal) is null && !cleaned && late.BlockReason is not null, "cleanup over a changed revision");

            // Format 1 (IC-E6) is still read; it has no ledger, and a ledger in it is refused.
            string v1 = "{\"format\":\"radimhub-imageconverter-worklist\",\"version\":1,\"items\":[{\"path\":\"C:\\\\Fotky\\\\a.png\",\"root\":\"C:\\\\Fotky\",\"bytes\":5}]}";
            File.WriteAllText(file, v1);
            Check(new PrismWorklistStore(data, null).Load() is ({ Version: 1, Managed.Count: 0, Items.Count: 1 }, null), "format 1");
            Check(Throws(() => PrismWorklistStore.Decode(Encoding.UTF8.GetBytes(v1.Replace("\"items\"", "\"managed\":[{\"path\":\"C:\\\\x.png\",\"volume\":\"1\",\"fileId\":\"2\",\"bytes\":1}],\"items\"")))), "ledger in format 1");

            // A newer format is neither read nor written.
            // Format 2 (IC-E6.1): a ledger without digests is read; a digest is a member of format 3 only.
            string v2 = "{\"format\":\"radimhub-imageconverter-worklist\",\"version\":2,\"items\":[],\"managed\":[{\"path\":\"C:\\\\x.png\",\"volume\":\"1\",\"fileId\":\"2\",\"bytes\":1}]}";
            Check(PrismWorklistStore.Decode(Encoding.UTF8.GetBytes(v2)) is { Version: 2, Managed: [{ Sha256: null, Proven: false }] }, "format 2 ledger");
            Check(Throws(() => PrismWorklistStore.Decode(Encoding.UTF8.GetBytes(v2.Replace("\"bytes\":1}", "\"bytes\":1,\"sha256\":\"" + new string('a', 64) + "\"}")))), "digest in format 2");
            Check(Throws(() => PrismWorklistStore.Decode(Encoding.UTF8.GetBytes(v2.Replace("\"version\":2", "\"version\":3").Replace("\"bytes\":1}", "\"bytes\":1,\"sha256\":\"xyz\"}")))), "invalid digest");

            string newer = "{\"format\":\"radimhub-imageconverter-worklist\",\"version\":4,\"items\":[],\"future\":1}";
            File.WriteAllText(file, newer);
            var later = new PrismWorklistStore(data, null);
            Check(later.Load() is (null, { } message) && message.Contains("novější"), "newer");
            Check(!later.Save(document).Published && File.ReadAllText(file) == newer, "newer overwritten");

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
                Check(damaged.Save(document) is { Published: true } written && new PrismWorklistStore(data, null).Load().Document?.Items.Count == 2, "write after unreadable");
            }
        }
        finally { Delete(root); }
    }

    private static bool Throws(Action action)
    {
        try { action(); return false; }
        catch (InvalidDataException) { return true; }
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
                // E6-R07: every technical fact of the detail is a line of its own.
                app.View.ShowFullDetails(); Application.DoEvents();
                var detail = Application.OpenForms.Cast<Form>().Single(f => f.Text == "Úplný detail obrázku a dávky");
                string text = detail.Controls.Find("FullImageDetails", true).Single().Text;
                Check(!System.Text.RegularExpressions.Regex.IsMatch(text, "(?<!\r)\n") && System.Text.RegularExpressions.Regex.IsMatch(text, @"KiB\r\n\d+ bitů"), "detail lines: " + text);
                detail.Hide();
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
                // E6-R06: the batch starts only after the list marking its sources as interrupted was published.
                file = app.WorklistFile;
                string? atStart = null;
                app.View.BeforeBatchSessionForTest = () => atStart = File.ReadAllText(file);
                app.View.StartBatch();
                Check(app.View.BatchRunning && app.View.CurrentProgress is null && app.View.LastBatchRequest is null, "starting batch");
                Check(app.View.WorklistSnapshotNow().Document.Items.All(i => i.Result is { Interrupted: true }), "starting not marked");
                Pump(() => atStart is not null, 30);
                var started = PrismWorklistStore.Decode(Encoding.UTF8.GetBytes(atStart!));
                Check(started.Items.All(i => i.Result is { Interrupted: true }), "start not recorded before the session: " + atStart);
                Pump(() => !app.View.BatchRunning && app.Tasks.IsQuiescent, 120);
                app.Flush();
                Check(!File.ReadAllText(file).Contains("\"interrupted\":true"), "results not saved after the batch");
                // The pure step used at an exit during a batch: results of the finished batch replace the marks.
                var patched = ConverterWorkspace.Finished(started, app.View.LastBatchResult!, [.. app.View.Items]);
                Check(patched.Items.All(i => i.Result is { Interrupted: false, State: BatchItemState.Completed }), "patched");
                // A batch canceled while its start is being recorded never starts and leaves no interrupted mark.
                bool began = false;
                var last = app.View.LastBatchResult;
                app.View.BeforeBatchSessionForTest = () => began = true;
                Find<ComboBox>(app.View, "CollisionPolicy").SelectedIndex = 1; Application.DoEvents();
                app.View.StartBatch();
                Check(app.View.BatchRunning, "second start");
                app.View.CancelBatch();
                Pump(() => !app.View.BatchRunning, 30);
                app.Flush();
                Check(!began && ReferenceEquals(last, app.View.LastBatchResult) && app.Status.Contains("zrušeno před začátkem"), "canceled start: " + app.Status);
                Check(!File.ReadAllText(file).Contains("\"interrupted\":true"), "canceled start left a mark");
            }
            // A crash during a batch: the saved list says interrupted; an uncertain publication of b.
            var store = new PrismWorklistStore(Path.GetDirectoryName(file)!, null);
            var saved = store.Load().Document!;
            var crashed = saved with
            {
                Items = saved.Items.Select(i => i.Path == a ? i with { Result = WorklistResult.Running(i.Bytes, i.WriteUtc, DateTime.UtcNow) }
                    : i with { Result = new(BatchItemState.Failed, null, null, nameof(ImageErrorCode.PublicationUncertain), "Publikace nebyla potvrzena.", DateTime.UtcNow) }).ToArray()
            };
            Check(store.Save(crashed).Published, "crashed list");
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

    private static byte[] Png(Color color)
    {
        using var image = new Bitmap(64, 48);
        using (var g = Graphics.FromImage(image)) { g.Clear(color); using var brush = new SolidBrush(Color.White); g.FillRectangle(brush, 8, 8, 20, 12); }
        using var stream = new MemoryStream();
        image.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    /// <summary>Downloads the names through the URL dialog of the workspace from a local test server (every name another image).</summary>
    private static UrlImportResult Download(App app, params string[] names)
    {
        app.View.DownloadEngineForTest = settings => new ImageDownloadEngine(settings, new Server(uri =>
        {
            int hash = uri.AbsolutePath.Aggregate(17, (h, c) => unchecked(h * 31 + c));
            var color = Color.FromArgb(255, hash & 0xFF, (hash >> 8) & 0xFF, (hash >> 16) & 0xFF);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Png(color)) { Headers = { ContentType = new("image/png") } } });
        }));
        UrlImportResult? result = null;
        app.View.UrlDialogShownForTest = dialog =>
        {
            Find<TextBox>(dialog, "UrlInput").Text = string.Join("\r\n", names.Select(n => "https://cdn.example/foto/" + n + "?token=TAJNE"));
            var task = dialog.DownloadAsync();
            Pump(() => task.IsCompleted, 120);
            result = dialog.Result;
            Pump(() => !app.View.Importing, 120);
            dialog.Close();
        };
        app.View.OpenUrls();
        Check(result is not null, "download");
        return result!;
    }

    private static void Select(App app, params string[] paths)
    {
        var order = app.View.VisibleItems.Select(i => i.Path).ToList();
        app.List.SelectedIndices.Clear();
        foreach (string path in paths) app.List.SelectedIndices.Add(order.IndexOf(path));
        Pump(() => app.View.SelectedPaths.SetEquals(paths));
    }

    private static void Shell(string command)
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + command) { CreateNoWindow = true, UseShellExecute = false });
        process!.WaitForExit();
    }

    /// <summary>Waits for the cleanup after the next save (a new outcome or a refusal).</summary>
    private static PrismDownloadCleanup? Cleaned(App app, PrismDownloadCleanup? before)
    {
        Pump(() => !ReferenceEquals(app.View.Worklist.LastCleanup, before), 30);
        app.Flush();
        return app.View.Worklist.LastCleanup;
    }

    /// <summary>
    /// IC-E6 / IC-E6.1 (E6-R02, E6-R04): the life cycle of the managed store. Only files recorded as Prism's own with their
    /// identity are removed; an unrecorded file, a file replaced under a recorded name, a file with another hard link and a
    /// junction stay. An import that starts while a cleanup is prepared stops it.
    /// </summary>
    private static void Downloads()
    {
        string root = NewRoot();
        string? link = null;
        try
        {
            string a = Fixture(root, "a.png", Color.Firebrick);
            string outside = Path.Combine(root, "Uzivatel"); Directory.CreateDirectory(outside);
            string precious = Path.Combine(outside, "cenny.png"); File.WriteAllBytes(precious, Png(Color.Gold)); Age(precious);
            using var app = new App(root);
            app.View.WorklistIntervalForTest = 100;
            app.Import(a);
            var result = Download(app, "boty.png", "kabat.png", "cepice.png", "saty.png");
            string[] files = result.Downloaded.ToArray();
            Check(files.Length == 4 && app.View.Items.Count == 5, "downloaded " + files.Length);
            Check(files.All(f => app.View.OwnedFiles.TryGetValue(f, out var owned) && owned.Bytes == new FileInfo(f).Length && owned.FileId.Length == 16), "ledger");
            string store = app.View.DownloadStore;
            Pump(() => File.Exists(app.WorklistFile) && File.ReadAllText(app.WorklistFile).Contains("saty"), 30);
            app.Flush();
            string json = File.ReadAllText(app.WorklistFile);
            Check(json.Contains("\"managed\":[{") && json.Contains("\"fileId\"") && json.Contains("\"sha256\"") && !json.Contains("TAJNE") && json.Contains("\"version\":3"), "ledger saved: " + json[..Math.Min(json.Length, 400)]);
            Check(app.View.Origin(files[0]) == "https://cdn.example/foto/boty.png?…", "origin");

            // Foreign content of the store: an old unrecorded file, a junction to a folder of the user, a recorded name with
            // another file now, and a recorded file with a second name outside the store.
            string unrecorded = Path.Combine(store, "20200101-000000-aaaaaaaa", "stary.png");
            Directory.CreateDirectory(Path.GetDirectoryName(unrecorded)!); File.WriteAllBytes(unrecorded, Png(Color.Olive));
            Age(unrecorded); Age(Path.GetDirectoryName(unrecorded)!);
            link = Path.Combine(store, "odkaz");
            Shell($"mklink /J \"{link}\" \"{outside}\"");
            Check(Directory.Exists(link), "junction");
            File.Delete(files[1]); File.WriteAllBytes(files[1], Png(Color.Teal));
            string second = Path.Combine(outside, "druhy-nazev.png");
            Shell($"mklink /H \"{second}\" \"{files[2]}\"");
            Check(File.Exists(second), "hard link");

            // Removing three downloaded items: only the untouched one of Prism goes.
            Select(app, files[0], files[1], files[2]);
            var before = app.View.Worklist.LastCleanup;
            app.View.RemoveSelected();
            Check(app.Status.Contains("spravované"), "status " + app.Status);
            var cleanup = Cleaned(app, before);
            Check(cleanup is { Removed: 1, Aborted: false } && cleanup.Problems.Count == 2, "cleanup " + string.Join(" | ", cleanup?.Problems ?? []));
            Check(!File.Exists(files[0]) && File.Exists(files[1]) && File.Exists(files[2]) && File.Exists(second), "recorded identity");
            Check(File.Exists(unrecorded) && Directory.Exists(link) && File.Exists(precious) && File.Exists(files[3]) && File.Exists(a), "foreign files removed");
            // What was removed, found replaced or shared is no longer recorded; the replaced and shared files stay for good.
            Check(app.View.WorklistSnapshotNow().Document.Managed.Select(m => m.Path).SequenceEqual([files[3]]), "ledger after cleanup");

            // E6-R04: an import starting while the cleanup is prepared stops it; the file it takes stays.
            app.View.Worklist.BeforeCleanupForTest = () =>
            {
                app.View.Worklist.BeforeCleanupForTest = null;
                app.View.Invoke(() => app.View.Import([new ImageBatchInput(files[3])]));
            };
            Select(app, files[3]);
            app.View.RemoveSelected();
            Pump(() => app.View.Worklist.BeforeCleanupForTest is null, 30);
            Pump(() => !app.View.Importing && app.View.Items.Any(i => i.Path == files[3]), 60);
            app.Flush();
            Check(File.Exists(files[3]) && app.View.OwnedFiles.ContainsKey(files[3]), "cleanup ran during an import: " + app.View.Worklist.LastCleanup);
            var settle = Stopwatch.StartNew(); while (settle.ElapsedMilliseconds < 600) { Application.DoEvents(); Thread.Sleep(10); }
            app.Flush();
            Check(File.Exists(files[3]), "taken file removed later");
        }
        finally
        {
            if (link is not null && Directory.Exists(link)) Directory.Delete(link);
            Delete(root);
        }
    }

    /// <summary>
    /// IC-E6.1 (E6-R03, E6-R01): files of a list that could not be read are never removed, after a reopen and a restart, also
    /// once a new valid list exists; a list changed by another writer stops every cleanup of this session.
    /// </summary>
    private static void Recovery()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "a.png", Color.Firebrick);
            string kept, unreadable;
            using (var app = new App(root))
            {
                app.View.WorklistIntervalForTest = 100;
                app.Import(a);
                kept = Download(app, "puvodni.png").Downloaded.Single();
                Pump(() => File.Exists(app.WorklistFile) && File.ReadAllText(app.WorklistFile).Contains("puvodni"), 30);
                app.Flush();
                Check(File.ReadAllText(app.WorklistFile).Contains("puvodni"), "saved with the download");
            }
            // Between sessions the list is damaged: its exact copy still refers to the downloaded file.
            File.WriteAllText(Path.Combine(new HubPaths(root).ModuleDirectory("ImageConverter"), PrismWorklistStore.FileName), "{nesmysl");
            for (int session = 0; session < 2; session++)
            {
                using var app = new App(root);
                app.View.WorklistIntervalForTest = 100;
                unreadable = Directory.GetFiles(app.Data, "worklist.unreadable-*").Single();
                Check(File.ReadAllText(unreadable) == "{nesmysl" && File.Exists(kept), "copy or file");
                Check(!app.View.OwnedFiles.ContainsKey(kept), "file of the unreadable list recorded");
                // New downloads of this session are Prism's own and go when removed; the earlier file stays.
                string fresh = Download(app, $"nova-{session}.png").Downloaded.Single();
                Select(app, fresh);
                var before = app.View.Worklist.LastCleanup;
                app.View.RemoveSelected();
                var cleanup = Cleaned(app, before);
                Check(cleanup is { Removed: 1 } && !File.Exists(fresh) && File.Exists(kept), $"session {session}: cleanup {cleanup}");
                if (session == 0) { app.CloseTab(); app.ReopenTab(); app.View.WorklistIntervalForTest = 100; }
                Check(File.Exists(kept), "removed after reopen");
            }

            // E6-R01 in the workspace: another writer changes the list; a cleanup asked for afterwards removes nothing.
            using (var app = new App(root))
            {
                app.View.WorklistIntervalForTest = 100;
                string mine = Download(app, "moje.png").Downloaded.Single();
                Pump(() => File.ReadAllText(app.WorklistFile).Contains("moje"), 30);
                app.Flush();
                byte[] foreign = PrismWorklistStore.Encode(WorklistDocument.Empty with { SortColumn = 3 });
                File.WriteAllBytes(app.WorklistFile, foreign);
                Select(app, mine);
                app.View.RemoveSelected();
                Pump(() => app.Status.Contains("jiný program"), 30);
                app.Flush();
                Check(File.Exists(mine) && File.ReadAllBytes(app.WorklistFile).AsSpan().SequenceEqual(foreign) && app.View.Worklist.Store.BlockReason is not null,
                    "foreign list replaced or file removed: " + app.Status);
                // Closing a session whose list is blocked tells the user its changes were not saved.
                CloseApp(app, "blocked list");
            }
            Check(File.Exists(kept) && File.Exists(a), "files at the end");
        }
        finally { Delete(root); }
    }

    /// <summary>IC-E6.1 (E6-R05): a failed save is shown during the session and when the tab or the application closes.</summary>
    private static void LastWrite()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "a.png", Color.Firebrick), b = Fixture(root, "b.png", Color.SteelBlue);
            string output = Path.Combine(root, "out");
            using var app = new App(root);
            app.View.WorklistIntervalForTest = 100;
            app.Import(a, b);
            app.Output(output);
            app.Flush();
            Pump(() => File.Exists(app.WorklistFile), 10);
            byte[] saved = File.ReadAllBytes(app.WorklistFile);
            string? notice = null;
            Thread? shown = null;
            app.View.WorklistFailureNoticeForTest = (text, thread) => { notice = text; shown = thread; };
            using (new FileStream(app.WorklistFile + ".write.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                // During the session: the failure is in the status without waiting for another save.
                app.View.SortBy(2);
                Pump(() => app.Status.Contains("nepodařilo uložit"), 10);
                // E6-R06: a batch whose start cannot be recorded does not start.
                app.View.StartBatch();
                Pump(() => !app.View.BatchRunning, 30);
                Check(app.View.LastBatchResult is null && app.Status.Contains("nepodařilo zaznamenat") && (!Directory.Exists(output) || Directory.GetFiles(output).Length == 0),
                    "batch started without its record: " + app.Status);
                // Closing the tab: it closes, and the user learns the last write failed.
                app.View.SortBy(3);
                app.CloseTab();
                Check(notice is not null && notice.Contains("nepodařilo uložit"), "notice at tab close: " + notice);
                Dismiss(shown, "tab close");
            }
            Check(File.ReadAllBytes(app.WorklistFile).AsSpan().SequenceEqual(saved), "list changed by a failed write");
            app.ReopenTab();
            Check(app.View.Items.Count == 2, "last saved list restored");
            notice = null; shown = null;
            app.View.WorklistFailureNoticeForTest = (text, thread) => { notice = text; shown = thread; };
            using (new FileStream(app.WorklistFile + ".write.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                app.View.SortBy(1);
                // The application exits although its last write fails; the user is told.
                app.Shell.Close();
                Pump(() => app.Shell.IsDisposed, 60);
                Check(app.Shell.IsDisposed && notice is not null && notice.Contains("nepodařilo uložit"), "notice at exit: " + notice);
                // E6-R05 (IC-E6.2): after the main window is gone the notice is on screen, and the process cannot end before
                // the user dismisses it (a foreground thread).
                Dismiss(shown, "exit");
            }
        }
        finally { Delete(root); }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowW(string? className, string? title);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect rect);

    /// <summary>Ends the application of a session whose list cannot be saved: the notice appears and is dismissed.</summary>
    private static void CloseApp(App app, string when)
    {
        Thread? shown = null;
        app.View.WorklistFailureNoticeForTest = (_, thread) => shown = thread;
        app.Shell.Close();
        Pump(() => app.Shell.IsDisposed, 60);
        Dismiss(shown, when);
    }

    /// <summary>The notice window is really shown, by a live foreground thread of this process; the test then presses OK.</summary>
    private static void Dismiss(Thread? thread, string when)
    {
        Check(thread is { IsBackground: false }, "notice thread at " + when);
        nint window = 0;
        var watch = Stopwatch.StartNew();
        while ((window = FindWindowW("#32770", PrismNotice.UnsavedCaption)) == 0 && watch.ElapsedMilliseconds < 10_000) { Application.DoEvents(); Thread.Sleep(20); }
        Check(window != 0 && IsWindowVisible(window) && thread!.IsAlive, "notice not shown at " + when);
        GetWindowThreadProcessId(window, out uint process);
        Check(process == (uint)Environment.ProcessId, "notice of another process");
        if (_shots is not null && GetWindowRect(window, out var rect))
        {
            Directory.CreateDirectory(_shots);
            Thread.Sleep(300);
            using var image = new Bitmap(rect.Right - rect.Left, rect.Bottom - rect.Top);
            using (var graphics = Graphics.FromImage(image))
            {
                nint dc = graphics.GetHdc();
                try { PrintWindow(window, dc, 2); } finally { graphics.ReleaseHdc(dc); }
            }
            image.Save(Path.Combine(_shots, "worklist-notice-" + when.Replace(' ', '-') + ".png"), ImageFormat.Png);
        }
        PostMessageW(window, 0x0010, 0, 0); // WM_CLOSE: dismisses an OK-only message box like Esc
        Check(thread!.Join(10_000), "notice not dismissed at " + when);
    }

    /// <summary>
    /// IC-E6.2 (E6-R02): the digest is taken through the handle at download and checked through the protected handle that
    /// removes the file. Same length and file ID with other content, records of format 2 without a digest, invalid and zero
    /// file IDs, and a file open for writing elsewhere are all left alone.
    /// </summary>
    private static void Proof()
    {
        string root = NewRoot();
        try
        {
            string data = Path.Combine(root, "data");
            string store = PrismUrlImport.Root(data);
            string folder = Path.Combine(store, "20261209-100000-abcdef12");
            Directory.CreateDirectory(folder);
            string File1(string name, Color color) { string path = Path.Combine(folder, name); File.WriteAllBytes(path, Png(color)); return path; }
            string changed = File1("zmeneny.png", Color.Teal), legacy = File1("stary-zaznam.png", Color.Olive), zero = File1("nulove-id.png", Color.Navy),
                invalid = File1("neplatne-id.png", Color.Maroon), open = File1("otevreny.png", Color.Gray), mine = File1("vlastni.png", Color.Firebrick);
            ManagedFile Id(string path) => ManagedFiles.Identify(store, path) ?? throw new InvalidOperationException("identify " + path);
            var ids = new[] { changed, legacy, zero, invalid, open, mine }.ToDictionary(p => p, Id);
            Check(ids.Values.All(m => m.Proven && m.Sha256 == Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(m.Path)))), "digest at identification");

            // The same file (same ID and length), its content rewritten in place.
            using (var rewrite = new FileStream(changed, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { rewrite.Position = rewrite.Length / 2; rewrite.WriteByte(0x5A); }
            Check(ManagedFiles.Identify(store, changed) is { } again && again.FileId == ids[changed].FileId && again.Bytes == ids[changed].Bytes && again.Sha256 != ids[changed].Sha256, "rewritten in place");
            var document = WorklistDocument.Empty with
            {
                Managed = [ids[changed], ids[legacy] with { Sha256 = null }, ids[zero] with { FileId = "0000000000000000" },
                    ids[invalid] with { FileId = "nesmysl" }, ids[open], ids[mine]],
                ManagedFolders = [folder]
            };
            var gate = new PrismCleanupGate();
            PrismDownloadCleanup result;
            using (new FileStream(open, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                result = PrismDownloadStore.Clean(data, document, [], gate, gate.Version);
            Check(result is { Removed: 1, Aborted: false } && !File.Exists(mine), "removal of the proven file: " + string.Join(" | ", result.Problems));
            Check(File.Exists(changed) && File.Exists(legacy) && File.Exists(zero) && File.Exists(invalid) && File.Exists(open) && Directory.Exists(folder), "unproven or changed file removed");
            Check(result.Problems.Any(p => p.Contains("zmeneny") && p.Contains("obsah")) && result.Problems.Count(p => p.Contains("důkaz")) == 3, "reasons: " + string.Join(" | ", result.Problems));
            // Records without proof and changed files are forgotten for good; the file open elsewhere stays recorded for a later try.
            Check(result.Forgotten.ToHashSet().SetEquals([changed, legacy, zero, invalid, mine]), "forgotten: " + string.Join(";", result.Forgotten));
            Check(PrismDownloadStore.Clean(data, document with { Managed = [ids[open]] }, [], gate, gate.Version).Removed == 1 && !File.Exists(open), "file removed once free");
        }
        finally { Delete(root); }
    }

    /// <summary>IC-E6.2 (E6-R06): with the work list blocked for the session a batch starts only after explicit consent.</summary>
    private static void Consent()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "a.png", Color.Firebrick), b = Fixture(root, "b.png", Color.SteelBlue);
            string output = Path.Combine(root, "out");
            using var app = new App(root);
            app.View.WorklistIntervalForTest = 100;
            app.Import(a, b);
            app.Output(output);
            Pump(() => File.Exists(app.WorklistFile), 10);
            app.Flush();
            // Another writer changes the list; this session learns it only from the save of the batch start.
            byte[] foreign = PrismWorklistStore.Encode(WorklistDocument.Empty with { SortColumn = 3 });
            File.WriteAllBytes(app.WorklistFile, foreign);
            var questions = new List<string>();
            bool answer = false;
            app.View.ConfirmUnrecordedBatchForTest = text => { questions.Add(text); return answer; };
            app.View.StartBatch();
            Pump(() => !app.View.BatchRunning, 30);
            Check(questions.Count == 1 && questions[0].Contains("bez trvalého záznamu") && app.View.LastBatchResult is null && !Directory.Exists(output) &&
                app.Status.Contains("nepotvrdili"), "start without consent: " + app.Status);
            // Blocked already before the start: asked first, nothing starts without consent.
            app.View.StartBatch();
            Check(questions.Count == 2 && !app.View.BatchRunning && app.View.LastBatchResult is null, "second refusal");
            // With consent the work continues, unrecorded; the list of the other writer stays as it is.
            answer = true;
            app.View.StartBatch();
            Check(questions.Count == 3, "consent asked");
            Pump(() => app.View.LastBatchResult is not null && !app.View.BatchRunning && app.Tasks.IsQuiescent, 120);
            Check(app.View.LastBatchResult!.Items.All(i => i.State == BatchItemState.Completed) && Directory.GetFiles(output).Length == 2, "batch with consent");
            app.Flush();
            Check(File.ReadAllBytes(app.WorklistFile).AsSpan().SequenceEqual(foreign), "foreign list replaced");
            CloseApp(app, "unrecorded batch");
            Check(File.ReadAllBytes(app.WorklistFile).AsSpan().SequenceEqual(foreign), "foreign list replaced at exit");
        }
        finally { Delete(root); }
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
            Check(store.Save(saved with { Items = saved.Items.Select(i => i.Path == d ? i with { Result = WorklistResult.Running(i.Bytes, i.WriteUtc, DateTime.UtcNow) } : i).ToArray() }).Published);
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
                // The menu is a window of its own (not in a capture of the shell): its command is checked instead. IC-E7: the list has
                // its item menu; the list commands stay in the More menu.
                var menu = (ContextMenuStrip)typeof(ConverterWorkspace).GetField("_moreMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(app.View)!;
                Check(menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Name == "CheckFiles") is { Enabled: true, Text: "Zkontrolovat soubory" }, "menu command");
                Check(app.List.ContextMenuStrip?.Name == "ImageItemActions", "item menu");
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
