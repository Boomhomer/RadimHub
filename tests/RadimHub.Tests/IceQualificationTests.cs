using System.Collections.Immutable;
using System.Drawing.Imaging;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.ImageDownloading;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using RadimHub.Shell;
using static ImageWorkspaceTests;

/// <summary>
/// IC-E8: integrated scenarios across the stages E1–E7 with synthetic data only. Each scenario chains the features as a user
/// does (import, view, settings, plan, batch, result, restart) instead of repeating the per-stage checks, which stay in their
/// own suites. The shell is replaced by the test hook and URLs are served by a local test transport.
/// </summary>
internal static class IceQualificationTests
{
    internal static void Register(Action<string, Action> run, string? screenshots = null)
    {
        run("IC-E8 filter bar and scope at logical scale 100–200 %, Light and Dark, standard and smallest window", () => Scaled(screenshots));
        run("IC-E8 local and URL import, search, selection, settings, plan, selected batch, open result, restart with history and hidden selection", Workflow);
        run("IC-E8 graphic crop, overlay, target size and name template produce the planned real output", GraphicsFlow);
        run("IC-E8 preset, saved profile, changed working settings across a closed tab and a restart", Profiles);
        run("IC-E8 renamed sources, format filter, sort change, numbering of the shown scope and conversion", RenameAndNumber);
        run("IC-E8 collisions, failed and missing sources, retry, canceled batch, uncertain publication under a narrow scope", Failures);
    }

    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();

    private static string NewRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-E8-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Fotografie"));
        return root;
    }

    private static void Delete(string root)
    {
        Check(Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(root).StartsWith("RadimHub-E8-"));
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    private static string Fixture(string root, string name, Color color, ImageFormat? format = null)
    {
        string path = Path.Combine(root, "Fotografie", name);
        using var image = new Bitmap(240, 160);
        using (var g = Graphics.FromImage(image)) { g.Clear(color); using var brush = new SolidBrush(Color.White); g.FillEllipse(brush, 30, 20, 120, 80); }
        image.Save(path, format ?? ImageFormat.Png);
        return path;
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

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
        internal void Import(params string[] paths) { View.Import(paths.Select(p => new ImageBatchInput(p))); Pump(() => !View.Importing, 300); }
        internal void Output(string directory, BatchCollisionPolicy policy = BatchCollisionPolicy.Skip, ImageFileFormat format = ImageFileFormat.Jpeg)
        {
            Find<ComboBox>(View, "OutputLocation").SelectedIndex = 0;
            Find<TextBox>(View, "OutputDirectory").Text = directory;
            Find<ComboBox>(View, "CollisionPolicy").SelectedIndex = (int)policy;
            Find<ComboBox>(View, "OutputFormat").SelectedIndex = (int)format;
            Application.DoEvents();
        }
        internal void Batch(bool retry = false)
        {
            var before = View.LastBatchResult;
            View.StartBatch(retry);
            Pump(() => View.BatchRunning || !ReferenceEquals(before, View.LastBatchResult), 30);
            Pump(() => !View.BatchRunning && Tasks.IsQuiescent, 180);
        }
        internal void Select(params string[] paths)
        {
            var shown = View.VisibleItems.Select(i => i.Path).ToList();
            List.SelectedIndices.Clear();
            foreach (string path in paths) { int index = shown.IndexOf(path); Check(index >= 0, "not shown: " + path); List.SelectedIndices.Add(index); }
            if (paths.Length > 0) List.Items[shown.IndexOf(paths[0])].Focused = true;
            Pump(() => paths.All(View.SelectedPaths.Contains));
        }
        internal string State(string path)
        {
            int index = View.VisibleItems.Select(i => i.Path).ToList().IndexOf(path);
            Check(index >= 0, "row of " + path);
            return List.Items[index].SubItems[5].Text;
        }
        internal string[] Shown => View.VisibleItems.Select(i => Path.GetFileName(i.Path)).ToArray();
        internal string Status => Find<Label>(View, "WorkspaceStatus").Text;
        internal void Flush() { Check(View.Worklist.FlushAsync().Wait(30_000), "worklist flush"); }
        internal WorklistDocument Saved(Func<WorklistDocument, bool> done)
        {
            WorklistDocument? document = null;
            Pump(() =>
            {
                try { document = File.Exists(WorklistFile) ? new PrismWorklistStore(Data, null).Load().Document : null; }
                catch (IOException) { document = null; }
                return document is not null && done(document);
            }, 30);
            return document!;
        }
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

    private sealed class Server(Func<Uri, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request.RequestUri!);
    }

    private static byte[] Png(Color color)
    {
        using var image = new Bitmap(96, 64);
        using (var g = Graphics.FromImage(image)) { g.Clear(color); using var brush = new SolidBrush(Color.White); g.FillRectangle(brush, 8, 8, 30, 20); }
        using var stream = new MemoryStream();
        image.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    /// <summary>Downloads the names through the URL dialog from the local test transport; the addresses carry a secret query.</summary>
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
            Find<TextBox>(dialog, "UrlInput").Text = string.Join("\r\n", names.Select(n => "https://cdn.example/katalog/" + n + "?token=TAJNE"));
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

    /// <summary>
    /// Import from disk and URLs → search (also over the URL origin) → selection → settings → plan of the selected scope →
    /// batch from the plan → open the actual result; a hidden selection, the URL origins and the results survive a restart.
    /// </summary>
    private static void Workflow()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "atelier-01.png", Color.Firebrick), b = Fixture(root, "modra-kompozice.png", Color.SteelBlue),
                c = Fixture(root, "zahrada.png", Color.DarkGreen);
            var originals = new[] { a, b, c }.ToDictionary(p => p, Hash);
            string output = Path.Combine(root, "Výstup – katalog");
            string winter, summer, winterOutput;
            using (var app = new App(root))
            {
                app.Import(a, b, c);
                Download(app, "boty-zimni.png", "boty-letni.png");
                Check(app.View.Items.Count == 5, "items: " + app.View.Items.Count);
                var downloaded = app.View.Items.Select(i => i.Path).Where(p => app.View.Origin(p) is not null).ToArray();
                Check(downloaded.Length == 2 && downloaded.All(p => p.StartsWith(app.Data, StringComparison.OrdinalIgnoreCase)), "downloaded into the managed store");
                winter = downloaded.Single(p => app.View.Origin(p)!.Contains("zimni"));
                summer = downloaded.Single(p => p != winter);
                Check(downloaded.All(p => !app.View.Origin(p)!.Contains("TAJNE")), "secret query shown");

                // Search over the URL origin ("katalog" is only in the address), select the shown rows.
                app.View.SetSearch("katalog");
                Check(app.Shown.Length == 2 && app.View.VisibleItems.All(i => downloaded.Contains(i.Path)), "search over origin: " + string.Join(",", app.Shown));
                app.Select(winter, summer);

                // Settings and the plan of the selected scope: the plan shows exactly the selected sources and starts the batch.
                app.Output(output, BatchCollisionPolicy.Number, ImageFileFormat.Jpeg);
                Find<TrackBar>(app.View, "Quality").Value = 80; Application.DoEvents();
                app.View.SetScope(BatchScope.Selected);
                Check(app.View.ScopeText == "2 ke konverzi", "scope: " + app.View.ScopeText);
                ImageBatchPreview? plan = null;
                app.View.PlanDialogShownForTest = dialog => { plan = dialog.Preview; dialog.DialogResult = DialogResult.OK; };
                var before = app.View.LastBatchResult;
                app.View.CheckPlan();
                Pump(() => plan is not null && !app.View.CheckingPlan, 120);
                Pump(() => !ReferenceEquals(before, app.View.LastBatchResult) && !app.View.BatchRunning && app.Tasks.IsQuiescent, 180);
                Check(plan!.Items.Select(i => i.SourcePath).ToHashSet().SetEquals(downloaded), "plan sources");
                Check(app.View.LastBatchRequest!.Inputs.Select(i => i.Path).ToHashSet().SetEquals(downloaded) &&
                    app.View.LastBatchRequest.Settings.Conversion is { Format: ImageFileFormat.Jpeg, Quality: 80 }, "batch request");
                var planned = plan.Items.ToDictionary(i => i.SourcePath, i => i.PlannedOutputPath);
                Check(app.View.Outcomes.Count == 2 && app.View.Outcomes.Values.All(r => r.Result.State == BatchItemState.Completed &&
                    r.Result.Image!.OutputPath == planned[r.Result.SourcePath] && File.Exists(r.Result.Image.OutputPath)), "results follow the plan");
                Check(Directory.GetFiles(output).Length == 2, "only the scope converted");
                winterOutput = app.View.Outcomes[winter].Result.Image!.OutputPath!;
                using (var image = Image.FromFile(winterOutput)) Check(image.RawFormat.Guid == ImageFormat.Jpeg.Guid && image.Width == 96, "output image");

                // Open the actual result (through the shell hook) from the context action of the selected row.
                var calls = new List<(string Action, string Path)>();
                app.View.ShellActionForTest = (action, path) => { lock (calls) calls.Add((action, path)); };
                app.Select(winter);
                app.View.OpenResult();
                if (app.View.ShellActionCompletion is { } done) Pump(() => done.IsCompleted, 30);
                Pump(() => app.View.ShellActionCompletion is null, 30);
                Check(calls.SequenceEqual([("open", winterOutput)]), "open result: " + string.Join(";", calls));

                // A selection hidden by the search: local a and the downloaded winter, then search for winter only.
                app.View.ClearFilters();
                app.Select(a, winter);
                app.View.SetSearch("zimni");
                Check(app.Shown.Length == 1 && app.View.SelectedPaths.SetEquals([a, winter]), "hidden selection");
                app.Saved(doc => doc.Items.Count == 5 && doc.Selected.ToHashSet().SetEquals([a, winter]) &&
                    doc.Items.Count(i => i.Result is { State: BatchItemState.Completed }) == 2);
            }
            using (var app = new App(root))
            {
                Pump(() => !app.View.CheckingFiles, 30);
                Check(app.View.Items.Count == 5 && !app.View.FilterActive, "restored list without the filter");
                Check(app.View.SelectedPaths.SetEquals([a, winter]), "hidden selection restored: " + string.Join(";", app.View.SelectedPaths));
                Check(app.View.Origin(winter)?.StartsWith("https://cdn.example/katalog/boty-zimni.png") == true && app.View.Origin(summer) is not null &&
                    app.View.Origin(a) is null, "origins restored");
                Check(app.View.History.Count == 2 && app.View.History[winter].OutputPath == winterOutput && app.State(winter).StartsWith("Dříve · Dokončeno"),
                    "history: " + app.State(winter));
                Check(app.View.Outcomes.Count == 0 && app.View.LastBatchResult is null && app.Tasks.IsQuiescent, "restore converted something");
                // The restored history still opens the actual result; the search finds the URL origin again.
                var calls = new List<(string Action, string Path)>();
                app.View.ShellActionForTest = (action, path) => { lock (calls) calls.Add((action, path)); };
                app.View.SetSearch("letni");
                Check(app.Shown.Length == 1, "search after restart");
                app.View.ClearFilters();
                app.Select(winter);
                app.View.OpenResult();
                if (app.View.ShellActionCompletion is { } done) Pump(() => done.IsCompleted, 30);
                Pump(() => app.View.ShellActionCompletion is null, 30);
                Check(calls.SequenceEqual([("open", winterOutput)]), "open restored result: " + string.Join(";", calls));
                // Removing the downloaded items deletes only Prism's own downloads; the local originals are never touched.
                app.Select(winter, summer);
                app.View.RemoveSelected();
                app.Flush();
                Pump(() => !File.Exists(winter) && !File.Exists(summer), 30);
                Check(File.Exists(winterOutput), "a published result was deleted");
            }
            Check(originals.All(p => File.Exists(p.Key) && Hash(p.Key) == p.Value), "local originals changed");
        }
        finally { Delete(root); }
    }

    /// <summary>
    /// A graphic crop drawn in the preview, an overlay from the asset library, a target file size and a name template with
    /// the dimensions: the plan predicts the names and the batch writes them with the cropped size, the overlay and the size.
    /// </summary>
    private static void GraphicsFlow()
    {
        using var s = new Session();
        Load(s, new ImageBatchInput(s.Images));
        s.View.SortBy(0); s.View.SortBy(0); Application.DoEvents(); // name ascending (the second click returns the default order)
        Select(s, 0);
        var sourceHashes = s.View.Items.ToDictionary(i => i.Path, i => Hash(i.Path));
        var panel = Find<ConverterSettingsPanel>(s.View, "ConverterSettings");

        // E2: the crop drawn in the preview editor.
        var crop = IceCropUiTests.StartCrop(s);
        Find<ComboBox>(panel, "CropMode").SelectedIndex = (int)CropMode.Rectangle; Application.DoEvents();
        IceCropUiTests.Drag(s.View.PreviewView, new(40, 30), new(200, 150));
        Check(panel.Steps.OfType<CropOperation>().Single(c => c.Id == crop.Id) is { Mode: CropMode.Rectangle, X: 40, Y: 30, Width: 160, Height: 120 },
            "drawn crop: " + panel.Steps.OfType<CropOperation>().Single(c => c.Id == crop.Id));
        Find<Button>(s.View, "CropEditorDone").PerformClick(); Application.DoEvents();
        Check(s.View.AdvancedOpen && s.View.CropEditStepForTest is null, "editor not finished");

        // IC-D graphics: an overlay at the top left corner after the crop.
        var library = Find<PrismAssetPanel>(s.View, "AssetLibrary");
        string logoPath = Path.Combine(s.Root, "logo.png");
        using (var logoImage = new Bitmap(40, 20))
        {
            using (var g = System.Drawing.Graphics.FromImage(logoImage)) g.Clear(Color.FromArgb(255, 0, 255, 0));
            logoImage.Save(logoPath, ImageFormat.Png);
        }
        IcdPanelTests.Import(library, logoPath);
        var tabs = panel.Controls.OfType<RadimHub.Controls.FluentTabControl>().Single();
        tabs.SelectedIndex = tabs.TabPages.Cast<TabPage>().ToList().FindIndex(page => page.Text == "Úpravy obrazu"); Application.DoEvents();
        Find<Button>(panel, "AddOverlayStep").PerformClick(); Application.DoEvents();
        Find<ComboBox>(panel, "OverlaySizeMode").SelectedIndex = (int)OverlaySizeMode.Original;
        Find<AnchorPicker>(panel, "OverlayAnchor").Value = CropAnchor.TopLeft;
        Find<NumericUpDown>(panel, "OverlayOffsetX").Value = 0; Find<NumericUpDown>(panel, "OverlayOffsetY").Value = 0;

        // IC-D target size and E3 template with the dimensions (allowed: the target size does not downscale).
        Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = (int)ImageFileFormat.Jpeg;
        Find<CheckBox>(panel, "TargetSizeEnabled").Checked = true;
        Find<NumericUpDown>(panel, "TargetSizeValue").Value = 6;
        Find<TextBox>(panel, "NameTemplate").Text = "produkt-{Counter}-{Width}x{Height}"; Application.DoEvents();
        Check(Find<Label>(panel, "NameProblem").Text.Length == 0, "template refused: " + Find<Label>(panel, "NameProblem").Text);
        Find<Button>(s.View, "ApplySettings").PerformClick(); Application.DoEvents();
        var settings = s.View.Settings;
        Check(!s.View.AdvancedOpen && settings.Pipeline!.Operations.OfType<CropOperation>().Any() && settings.Pipeline.Operations.OfType<OverlayOperation>().Any() &&
            settings.TargetSize?.MaxBytes == 6_000 && settings.Naming?.Template == "produkt-{Counter}-{Width}x{Height}", "applied settings");

        string output = Path.Combine(s.Root, "out");
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
        Find<TextBox>(s.View, "OutputDirectory").Text = output; Application.DoEvents();
        var order = s.View.SortedItems.Select(i => i.Path).ToArray();

        // E4: the plan predicts the names and the cropped dimensions; the batch starts from it.
        ImageBatchPreview? plan = null;
        s.View.PlanDialogShownForTest = dialog => { plan = dialog.Preview; dialog.DialogResult = DialogResult.OK; };
        s.View.CheckPlan();
        Pump(() => plan is not null && !s.View.CheckingPlan, 120);
        Pump(() => s.View.LastBatchResult is not null && !s.View.BatchRunning && !s.View.ResolvingAssets && s.Tasks.IsQuiescent, 180);
        for (int i = 0; i < order.Length; i++)
        {
            string expected = Path.Combine(output, $"produkt-{i + 1:D3}-160x120.jpg");
            var planned = plan!.Items.Single(p => p.SourcePath == order[i]);
            Check(planned.PlannedOutputPath == expected, $"planned {i}: {planned.PlannedOutputPath}");
            var row = s.View.Outcomes[order[i]].Result;
            Check(row.State == BatchItemState.Completed && row.Image!.OutputPath == expected && row.Image.TargetSize is { Met: true } report && report.Bytes <= 6_000,
                $"result {i}: {row.State} {row.Error?.Message} {row.Image?.OutputPath} {row.Image?.TargetSize}");
            Check(new FileInfo(expected).Length <= 6_000, "file size");
            using var image = new Bitmap(expected);
            Check(image.Width == 160 && image.Height == 120, $"dimensions {image.Width}×{image.Height}");
            var logo = image.GetPixel(10, 8); var outside = image.GetPixel(100, 100);
            Check(logo.G > 180 && logo.R < 110 && logo.B < 110 && !(outside.G > 180 && outside.R < 110), $"overlay {logo} / {outside}");
        }
        Check(sourceHashes.All(p => Hash(p.Key) == p.Value), "sources changed");
    }

    /// <summary>A factory preset saved as a profile, a changed working setting, a closed tab and a restarted application.</summary>
    private static void Profiles()
    {
        string root = NewRoot();
        try
        {
            using (var app = new App(root))
            {
                app.View.PresetConfirmForTest = _ => true;
                Check(app.View.ApplyPreset("ProductPhoto") && app.View.AppliedPreset == "Produktová fotografie" && app.View.ProfileDirty, "preset");
                app.View.ProfileNameForTest = (_, create) => create("Katalog E8") is null;
                Check(app.View.SaveProfileAs() && app.View.ActiveProfileName == "Katalog E8" && !app.View.ProfileDirty, "saved profile");
                var quality = Find<TrackBar>(app.View, "Quality");
                Check(quality.Value == 90, "preset quality " + quality.Value);
                quality.Value = 72; Application.DoEvents();
                Check(app.View.ProfileDirty && app.View.Settings.Conversion.Quality == 72 && app.View.AppliedPreset is null, "working change");
                app.CloseTab();
                app.ReopenTab();
                Check(Find<TrackBar>(app.View, "Quality").Value == 72 && app.View.ActiveProfileName == "Katalog E8" && app.View.ProfileDirty,
                    "after reopening: " + app.View.ProfileStateText);
            }
            using (var app = new App(root))
            {
                var c = app.View.Settings.Conversion;
                var steps = app.View.Settings.Pipeline?.Operations ?? [];
                Check(c.Quality == 72 && c.Format == ImageFileFormat.Jpeg, "working settings after restart: " + c.Format + " " + c.Quality);
                Check(steps.OfType<ResizeOperation>().Any(r => r.Enabled && r.Resize is { Mode: ImageResizeMode.Fit, Width: 1000, Height: 1000 }) ||
                    c.Resize is { Mode: ImageResizeMode.Fit, Width: 1000 }, "preset steps after restart");
                Check(app.View.ActiveProfileName == "Katalog E8" && app.View.ProfileDirty, "profile state after restart: " + app.View.ProfileStateText);
                Check(app.View.DiscardProfileChanges() && Find<TrackBar>(app.View, "Quality").Value == 90 && !app.View.ProfileDirty, "discard to the saved profile");
            }
            using (var app = new App(root))
                Check(app.View.Settings.Conversion.Quality == 90 && app.View.ActiveProfileName == "Katalog E8" && !app.View.ProfileDirty, "clean profile after restart");
        }
        finally { Delete(root); }
    }

    /// <summary>
    /// The sources renamed by a template, a format filter, a changed sort order and output names numbered by the whole
    /// sorted list while only the shown items are converted.
    /// </summary>
    private static void RenameAndNumber()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "foto a.png", Color.Firebrick), b = Fixture(root, "foto b.png", Color.SteelBlue),
                d = Fixture(root, "foto d.png", Color.Olive), c = Fixture(root, "jine c.jpg", Color.DarkGreen, ImageFormat.Jpeg);
            var contents = new[] { a, b, d, c }.ToDictionary(p => Path.GetFileNameWithoutExtension(p), Hash);
            string output = Path.Combine(root, "out");
            using var app = new App(root);
            app.Import(a, b, c, d);
            app.Select(a);
            app.View.RenameDialogShownForTest = dialog =>
            {
                Find<ComboBox>(dialog, "RenameScope").SelectedIndex = 1; Application.DoEvents();
                Find<TextBox>(dialog, "RenameTemplate").Text = "produkt-{Counter}";
                dialog.Replan();
                Check(dialog.Plan!.Ready == 4, "rename plan");
                dialog.Confirm = (_, _) => true;
                var task = dialog.ExecuteAsync();
                Pump(() => task.IsCompleted, 60);
                Check(dialog.Results is { Count: 4 } r && r.All(e => e.State == RenameState.Renamed), "renamed");
                dialog.Close();
            };
            app.View.OpenRename();
            string P(int n, string ext) => Path.Combine(root, "Fotografie", $"produkt-{n:D3}{ext}");
            // The names follow the shown order (name ascending): foto a, foto b, foto d, jine c.
            Check(app.View.Items.Select(i => i.Path).ToHashSet().SetEquals([P(1, ".png"), P(2, ".png"), P(3, ".png"), P(4, ".jpg")]),
                "renamed list: " + string.Join(";", app.View.Items.Select(i => Path.GetFileName(i.Path))));
            Check(Hash(P(1, ".png")) == contents["foto a"] && Hash(P(4, ".jpg")) == contents["jine c"], "content moved with the names");
            Check(app.View.SelectedPaths.SetEquals([P(1, ".png")]), "selection follows the rename");
            app.Saved(doc => doc.Items.All(i => Path.GetFileName(i.Path).StartsWith("produkt-")));

            // Format filter hides the JPEG, the sort order changes to name descending, the shown scope converts the rest.
            app.View.SetFormatFilter("PNG");
            app.View.SortBy(0);
            Check(app.Shown.SequenceEqual(["produkt-003.png", "produkt-002.png", "produkt-001.png"]), "shown: " + string.Join(",", app.Shown));
            app.Output(output, BatchCollisionPolicy.Number, ImageFileFormat.Png);
            Find<TextBox>(Find<ConverterSettingsPanel>(app.View, "ConverterSettings"), "NameTemplate").Text = "vystup-{Counter}"; Application.DoEvents();
            app.View.SetScope(BatchScope.Shown);
            Check(app.View.ScopeText == "3 ke konverzi", "scope " + app.View.ScopeText);
            app.Batch();
            // The batch numbers its own sources 1..N in the order of the whole sorted list (descending now), not the import or rename order.
            Check(app.View.LastBatchRequest!.Inputs.Length == 3, "inputs");
            foreach (var (source, number) in new[] { (P(3, ".png"), 1), (P(2, ".png"), 2), (P(1, ".png"), 3) })
            {
                var row = app.View.Outcomes[source].Result;
                Check(row.State == BatchItemState.Completed && Path.GetFileName(row.Image!.OutputPath) == $"vystup-{number:D3}.png", $"{source}: {row.Image?.OutputPath}");
            }
            Check(!app.View.Outcomes.ContainsKey(P(4, ".jpg")) && Directory.GetFiles(output).Length == 3, "hidden item converted");
        }
        finally { Delete(root); }
    }

    /// <summary>
    /// An existing output name, a broken and a missing source, a retry of the failed item under a filter, a canceled batch
    /// continued by a new one, and an uncertain publication that blocks a batch of a narrower scope.
    /// </summary>
    private static void Failures()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "a.png", Color.Firebrick), b = Fixture(root, "b.png", Color.SteelBlue),
                c = Fixture(root, "c.png", Color.Olive), d = Fixture(root, "d.png", Color.DarkGreen);
            string output = Path.Combine(root, "out");
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "a.jpg"), "existing");
            using (var app = new App(root))
            {
                app.Import(a, b, c, d);
                File.Delete(d);
                app.View.CheckFiles(); Pump(() => !app.View.CheckingFiles, 30);
                Check(app.State(d) == "Zdroj nebyl nalezen", "missing: " + app.State(d));
                // Broken after the check: only the batch finds it (a check would inspect it anew and refuse it as an image).
                File.WriteAllText(c, "broken after the check");
                app.Output(output, BatchCollisionPolicy.Number);
                app.Batch();
                var result = app.View.LastBatchResult!;
                Check(result.Items.Length == 3 && !app.View.LastBatchRequest!.Inputs.Any(i => i.Path == d), "missing source in the batch: " +
                    string.Join(";", result.Items.Select(i => Path.GetFileName(i.SourcePath) + "=" + i.State)) + " | " + app.Status + " | " +
                    string.Join(";", app.View.Items.Select(i => Path.GetFileName(i.Path) + "=" + app.State(i.Path))));
                Check(File.ReadAllText(Path.Combine(output, "a.jpg")) == "existing" && app.View.Outcomes[a].Result.Image!.OutputPath == Path.Combine(output, "a (1).jpg"),
                    "collision: " + app.View.Outcomes[a].Result.Image?.OutputPath);
                Check(app.View.Outcomes[c].Result.State == BatchItemState.Failed && ConverterWorkspace.CanRetry(app.View.Outcomes[c].Result), "broken source");

                // Retry under the error filter: the missing source is shown too but never converted.
                File.Copy(b, c, true);
                app.View.SetStateFilter(ItemFilter.Error);
                Check(app.Shown.ToHashSet().SetEquals(["c.png", "d.png"]), "errors: " + string.Join(",", app.Shown));
                app.Select(c, d);
                app.Batch(retry: true);
                Check(app.View.LastBatchRequest!.Inputs.Select(i => i.Path).SequenceEqual([c]) && app.View.Outcomes[c].Result.State == BatchItemState.Completed,
                    "retry: " + app.Status);
                Check(Directory.GetFiles(output).Length == 4, "outputs " + Directory.GetFiles(output).Length);
                app.View.ClearFilters();

                // An uncertain publication of b blocks every new batch, also of a scope that does not contain it.
                var uncertain = app.View.Items.Where(i => i.Path == b).ToImmutableArray();
                var injected = new ImageBatchResult([new ImageBatchItemResult(0, b, Path.Combine(output, "b-nepotvrzeno.jpg"), BatchItemState.Failed, null,
                    new(ImageErrorCode.PublicationUncertain, "Neurčitý výsledek – syntetický test", "Synthetic result"))], 0, false, 0, 0);
                typeof(ConverterWorkspace).GetMethod("ApplyResults", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(app.View, [injected, uncertain, app.View.Settings]);
                app.View.SetSearch("a.png"); Pump(() => app.Shown.Length == 1);
                app.View.SetScope(BatchScope.Shown);
                var last = app.View.LastBatchRequest;
                app.View.StartBatch();
                Check(!app.View.BatchRunning && ReferenceEquals(last, app.View.LastBatchRequest) && app.Status.Contains("neurčitou"), "uncertain: " + app.Status);
                app.View.ClearFilters();
                app.Select(b);
                app.View.RemoveSelected();
                Check(File.Exists(b), "removing deleted the original");
            }

            // A canceled batch: the finished outputs stay, the rest is converted by the next batch without duplicates.
            string many = Path.Combine(root, "many");
            Directory.CreateDirectory(many);
            for (int i = 0; i < 150; i++) File.Copy(a, Path.Combine(many, $"img-{i:D3}.png"));
            string manyOut = Path.Combine(root, "many-out");
            using (var app = new App(Path.Combine(root, "second-profile")))
            {
                app.Import(many);
                app.Output(manyOut, BatchCollisionPolicy.Skip, ImageFileFormat.Png);
                app.View.StartBatch();
                Pump(() => app.View.CurrentProgress is { Completed: > 2 }, 60);
                app.View.CancelBatch();
                Pump(() => !app.View.BatchRunning && app.Tasks.IsQuiescent, 120);
                var canceled = app.View.LastBatchResult!;
                int done = canceled.Items.Count(i => i.State == BatchItemState.Completed);
                Check(canceled.Items.Any(i => i.State == BatchItemState.Canceled) && done > 0 && Directory.GetFiles(manyOut).Length == done,
                    $"cancel: {done} done, {Directory.GetFiles(manyOut).Length} files");
                app.Flush();
                Check(!File.ReadAllText(app.WorklistFile).Contains("\"interrupted\":true"), "a canceled batch left an interrupted mark");
                app.Batch();
                var next = app.View.LastBatchResult!;
                Check(next.Items.Count(i => i.State == BatchItemState.Skipped) == done && next.Items.Count(i => i.State == BatchItemState.Completed) == 150 - done &&
                    Directory.GetFiles(manyOut).Length == 150, $"continued: {string.Join(",", next.Items.GroupBy(i => i.State).Select(g => g.Key + "=" + g.Count()))}");
            }
        }
        finally { Delete(root); }
    }

    /// <summary>
    /// The IC-E7 filter bar at a logical scale of 100–200 % (bounds and fonts, as the D3 geometry test does; no physical
    /// monitor transition): every control inside the bar, no overlap, the chosen texts not clipped, the bar inside the list.
    /// </summary>
    private static void Scaled(string? screenshots)
    {
        if (screenshots is not null) Directory.CreateDirectory(screenshots);
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
        foreach (var size in new[] { new Size(1100, 760), new Size(840, 600) })
        {
            using var fonts = new ImageRedesignTests.ScaledFonts();
            using var s = new Session();
            s.Shell.SetTheme(theme);
            s.View.Scale(new SizeF(scale, scale));
            fonts.Apply(s.View, scale);
            var scaled = new Size((int)(size.Width * scale), (int)(size.Height * scale));
            if (size.Width == 840) s.Shell.Size = scaled; else s.Shell.ClientSize = scaled;
            Load(s, new ImageBatchInput(s.Images));
            s.View.SetSearch("atelier"); s.View.SetStateFilter(ItemFilter.Pending); s.View.SetScope(BatchScope.Shown);
            Application.DoEvents();
            string at = $"{scale:0.##}× {theme} {size.Width}";
            var bar = Find<TableLayoutPanel>(s.View, "ImageFilterBar");
            var visible = bar.Controls.Cast<Control>().Where(c => c.Visible).ToArray();
            Check(visible.Length >= 4, "filter bar controls at " + at);
            foreach (var control in visible)
            {
                Check(bar.ClientRectangle.Contains(control.Bounds), $"filter bar clipped at {at}: {control.Name} {control.Bounds} / {bar.ClientRectangle}");
                foreach (var other in visible.Where(c => c != control)) Check(!control.Bounds.IntersectsWith(other.Bounds), $"filter bar overlap at {at}: {control.Name}/{other.Name}");
                if (control is ComboBox combo)
                    Check(combo.Width >= TextRenderer.MeasureText(combo.Text, combo.Font).Width + SystemInformation.VerticalScrollBarWidth, $"filter text clipped at {at}: {combo.Name} '{combo.Text}'");
                if (control is Button button)
                    Check(button.Width >= TextRenderer.MeasureText(button.Text, button.Font).Width + 6, $"button text clipped at {at}: {button.Name}");
            }
            var search = Find<TextBox>(s.View, "ImageSearch");
            Check(search.Width >= 80 * scale && search.Height >= TextRenderer.MeasureText("Ág", search.Font).Height, $"search box at {at}: {search.Size}");
            var inView = s.View.RectangleToClient(bar.RectangleToScreen(bar.ClientRectangle));
            Check(s.View.ClientRectangle.Contains(inView) && inView.Right <= s.View.RectangleToClient(s.List.RectangleToScreen(s.List.ClientRectangle)).Right + 2,
                $"filter bar outside the list at {at}: {inView}");
            Check(s.View.VisibleItems.Count == 1 && s.View.ScopeText == "1 ke konverzi", "view at " + at + ": " + s.View.ScopeText);
            if (screenshots is not null && scale >= 1.5f)
            {
                s.Shell.Refresh(); Application.DoEvents();
                using var image = new Bitmap(s.Shell.ClientSize.Width, s.Shell.ClientSize.Height);
                using (var graphics = System.Drawing.Graphics.FromImage(image))
                {
                    nint dc = graphics.GetHdc();
                    try { Check(PrintWindow(s.Shell.Handle, dc, 3), "Live screenshot failed"); } finally { graphics.ReleaseHdc(dc); }
                }
                image.Save(Path.Combine(screenshots, $"e8-scale-{(int)(scale * 100)}-{theme.ToString().ToLowerInvariant()}-{size.Width}.png"), ImageFormat.Png);
            }
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
}
