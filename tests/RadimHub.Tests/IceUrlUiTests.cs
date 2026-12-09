using System.Drawing.Imaging;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using RadimHub.Contracts;
using RadimHub.ImageDownloading;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using static ImageWorkspaceTests;

/// <summary>
/// IC-E5 (RH-070, RH-073): images from web addresses through the download engine of RadimHub into the managed store of the
/// Prism data folder, and the factory presets. The network is a test transport of the engine (no real server); only isolated
/// temporary data folders are used.
/// </summary>
internal static class IceUrlUiTests
{
    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("IC-E5 URL import: parsing, shown address without secrets, safe names", Names);
        run("IC-E5 URL import: downloads into the managed store, per-address results, import, origin, no secrets", Download);
        run("IC-E5 URL import: cancellation keeps the list, results never go into the managed store", CancelAndProtect);
        run("IC-E5 presets: factory parameters, question for unsaved settings, profile changes only by saving", Presets);
        if (screenshots is not null) run("IC-E5 captures: URL dialog in Light and Dark and the smallest dialog", () => Captures(screenshots));
    }

    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();

    private sealed class Server(Func<Uri, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request.RequestUri!, token);
    }

    private static HttpResponseMessage Reply(byte[] data, string type) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) { Headers = { ContentType = new(type) } } };

    private static void Names()
    {
        var urls = PrismUrlImport.Parse("https://a.example/x.png\r\n\r\n  https://a.example/x.png  \nhttps://b.example/y.jpg", out string? problem);
        Check(problem is null && urls.SequenceEqual(["https://a.example/x.png", "https://b.example/y.jpg"]), "parse");
        PrismUrlImport.Parse("  \r\n ", out problem); Check(problem is not null, "empty");
        PrismUrlImport.Parse(string.Join("\n", Enumerable.Range(0, 201).Select(i => "https://a.example/" + i)), out problem); Check(problem is not null, "budget");
        string shown = PrismUrlImport.Redact("https://user:heslo@cdn.example:8443/foto/boty.jpg?token=TAJNE&x=1#frag");
        Check(shown == "https://cdn.example:8443/foto/boty.jpg?…" && !shown.Contains("TAJNE") && !shown.Contains("heslo") && !shown.Contains("user"), shown);
        Check(!PrismUrlImport.Redact("nesmysl?token=TAJNE").Contains("TAJNE"), "invalid text");
        Check(PrismUrlImport.Stem("https://cdn.example/foto/Boty%20ZIMA.jpg?w=100", 1) == "Boty ZIMA", "decoded stem");
        Check(PrismUrlImport.Stem("https://cdn.example/", 3) == "obrazek-3", "no name");
        Check(PrismUrlImport.Stem("https://cdn.example/a%3Cb%3E%7C.webp", 2) == "a_b", "invalid chars: " + PrismUrlImport.Stem("https://cdn.example/a%3Cb%3E%7C.webp", 2));
        Check(PrismUrlImport.Stem("https://cdn.example/..", 4) == "obrazek-4", "dots");
        Check(PrismUrlImport.Stem("https://cdn.example/" + new string('x', 300) + ".png", 5).Length == 80, "long");
    }

    /// <summary>Opens the URL dialog, downloads the text and returns the finished result.</summary>
    internal static UrlImportResult Run(Session s, string text, Action<PrismUrlDialog>? whileRunning = null)
    {
        UrlImportResult? result = null;
        s.View.UrlDialogShownForTest = dialog =>
        {
            Find<TextBox>(dialog, "UrlInput").Text = text;
            var task = dialog.DownloadAsync();
            if (whileRunning is not null) { Pump(() => dialog.Running, 30); whileRunning(dialog); }
            Pump(() => task.IsCompleted, 120);
            result = dialog.Result;
            Pump(() => !s.View.Importing, 120);
            dialog.Close();
        };
        s.View.OpenUrls();
        return result!;
    }

    private static void Download()
    {
        using var s = new Session();
        Load(s, new ImageBatchInput(s.A));
        byte[] png = File.ReadAllBytes(s.B), other = File.ReadAllBytes(s.A);
        var seen = new List<string>();
        s.View.DownloadEngineForTest = settings => new ImageDownloadEngine(settings, new Server((uri, _) =>
            {
                lock (seen) seen.Add(uri.AbsoluteUri);
                return Task.FromResult(uri.AbsolutePath switch
                {
                    "/foto/boty.png" or "/jine/boty.png" => Reply(png, "image/png"),
                    "/kopie.png" => Reply(png, "image/png"),
                    "/druhy" => Reply(other, "application/octet-stream"),
                    "/stranka.html" => Reply(Encoding.UTF8.GetBytes("<html><img src='https://cdn.example/x.png'></html>"), "text/html"),
                    _ => new HttpResponseMessage(HttpStatusCode.NotFound)
                });
            }));
        string text = string.Join("\r\n", "https://cdn.example/foto/boty.png?token=TAJNE", "https://cdn.example/druhy",
            "https://cdn.example/stranka.html", "https://cdn.example/chybi.png", "http://cdn.example/nesifrovane.png",
            "https://cdn.example/kopie.png", "https://cdn2.example/jine/boty.png?sig=TAJNE2");
        var result = Run(s, text);
        Check(result.Error is null && result.Entries.Count == 7, "entries: " + result.Error);
        var by = result.Entries.ToDictionary(e => e.Line);
        Check(by[1].Outcome == UrlImportOutcome.Downloaded && Path.GetFileName(by[1].Path) == "boty.png", "first: " + by[1].Message + " " + by[1].Path);
        Check(by[2].Outcome == UrlImportOutcome.Downloaded && Path.GetFileName(by[2].Path) == "druhy.png", "real format extension: " + by[2].Path);
        Check(by[3].Outcome == UrlImportOutcome.Failed && by[3].Message.Contains("obrázek") && !seen.Any(u => u.Contains("/x.png")), "page: " + by[3].Message);
        Check(by[4].Outcome == UrlImportOutcome.Failed, "404: " + by[4].Message);
        Check(by[5].Outcome == UrlImportOutcome.Failed && by[5].Message.Contains("https") && !seen.Any(u => u.StartsWith("http:")), "http: " + by[5].Message);
        Check(by[6].Outcome == UrlImportOutcome.Duplicate && by[7].Outcome == UrlImportOutcome.Duplicate, "same content: " + by[6].Message + " / " + by[7].Message);
        string store = s.View.DownloadStore;
        Check(result.Folder is { } folder && Path.GetDirectoryName(folder) == store && Directory.GetFiles(folder).Length == 2, "store: " + result.Folder);
        Check(result.Entries.All(e => !e.DisplayUrl.Contains("TAJNE") && !(e.Diagnostic ?? "").Contains("TAJNE")) && by[1].DisplayUrl == "https://cdn.example/foto/boty.png?…", "secrets");
        // The list holds the external file and the two downloaded ones; the origin is the shown address.
        Check(s.View.Items.Count == 3 && s.View.Origin(by[1].Path!) == by[1].DisplayUrl && s.View.Origin(s.A) is null, "list: " + s.View.Items.Count);
        Check(s.View.Items.Where(i => i.Path.StartsWith(store, StringComparison.OrdinalIgnoreCase)).All(i => i.Error is null && i.Image is not null), "imported");
        // Nothing Prism writes contains the secret parts.
        foreach (string file in Directory.GetFiles(s.Root, "*.json", SearchOption.AllDirectories))
            Check(!File.ReadAllText(file).Contains("TAJNE"), "secret in " + file);
        s.SameSources();
    }

    private static void CancelAndProtect()
    {
        using var s = new Session();
        Load(s, new ImageBatchInput(s.A));
        byte[] png = File.ReadAllBytes(s.B);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Func<ImageDownloadSettings, ImageDownloadEngine> engine(Func<Uri, CancellationToken, Task<HttpResponseMessage>> send) => settings =>
            new ImageDownloadEngine(settings, new Server(send));
        s.View.DownloadEngineForTest = engine(async (uri, token) => { gate.TrySetResult(); await Task.Delay(Timeout.Infinite, token); return Reply(png, "image/png"); });
        var canceled = Run(s, "https://cdn.example/pomaly.png", dialog =>
        {
            Pump(() => gate.Task.IsCompleted, 30);
            Check(!s.Tasks.IsQuiescent, "download is not tracked work");
            Find<Button>(dialog, "UrlCancel").PerformClick();
        });
        Check(canceled.Count(UrlImportOutcome.Downloaded) == 0 && s.View.Items.Count == 1, "canceled: " + string.Join(";", canceled.Entries.Select(e => e.Message)) + canceled.Error);
        Pump(() => s.Tasks.IsQuiescent, 30);

        // A downloaded source: results are written neither beside it nor into the store.
        s.View.DownloadEngineForTest = engine((_, _) => Task.FromResult(Reply(png, "image/png")));
        var downloaded = Run(s, "https://cdn.example/stazeny.png");
        Check(downloaded.Count(UrlImportOutcome.Downloaded) == 1 && s.View.Items.Count == 2, "downloaded");
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 2; Application.DoEvents();
        s.View.StartBatch();
        Check(!s.View.BatchRunning && s.View.LastBatchResult is null && Find<Label>(s.View, "WorkspaceStatus").Text.Contains("stažené"), "beside: " + Find<Label>(s.View, "WorkspaceStatus").Text);
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
        Find<TextBox>(s.View, "OutputDirectory").Text = Path.Combine(s.View.DownloadStore, "vysledky"); Application.DoEvents();
        s.View.StartBatch();
        Check(!s.View.BatchRunning && s.View.LastBatchResult is null && Find<Label>(s.View, "WorkspaceStatus").Text.Contains("spravované"), "store: " + Find<Label>(s.View, "WorkspaceStatus").Text);
        // Another folder works.
        string output = Path.Combine(s.Root, "out");
        Find<TextBox>(s.View, "OutputDirectory").Text = output; Application.DoEvents();
        s.View.StartBatch();
        Pump(() => s.View.BatchRunning || s.View.LastBatchResult is not null, 30);
        Pump(() => !s.View.BatchRunning && s.Tasks.IsQuiescent, 120);
        Check(Directory.GetFiles(output).Length == 2, "batch output");
    }

    private static void Presets()
    {
        using var s = new Session();
        var quality = Find<TrackBar>(s.View, "Quality");
        quality.Value = 85; Application.DoEvents();
        s.View.ProfileNameForTest = (_, create) => create("Můj profil") is null;
        Check(s.View.SaveProfileAs(), "initial save");
        var library = s.View.Store.Profiles!;
        library.Reload(); int profiles = library.Inspect().Profiles.Count;
        Check(s.View.ActiveProfileName is not null && !s.View.ProfileDirty, "initial profile: " + s.View.ProfileStateText);
        // Unsaved changes of the profile: the question can keep them.
        quality.Value = 77; Application.DoEvents();
        var before = s.View.Settings;
        string? asked = null;
        s.View.PresetConfirmForTest = question => { asked = question; return false; };
        Check(!s.View.ApplyPreset("ProductPhoto") && asked is not null && s.View.Settings == before, "declined");
        s.View.PresetConfirmForTest = question => { asked = question; return true; };
        Check(s.View.ApplyPreset("ProductPhoto"), "apply");
        var c = s.View.Settings.Conversion;
        Check(c.Format == ImageFileFormat.Jpeg && c.Quality == 90 && s.View.Settings.TargetSize is null, "format: " + c.Format + " " + c.Quality);
        var steps = s.View.Settings.Pipeline?.Operations ?? [];
        bool trim = steps.OfType<WhiteBorderTrimOperation>().Any(t => t.Enabled && t.Threshold == 250 && t.Padding == 2) ||
            c.WhiteBorderTrim is { Enabled: true, Threshold: 250, Padding: 2 };
        bool fit = steps.OfType<ResizeOperation>().Any(r => r.Enabled && r.Resize.Mode == ImageResizeMode.Fit && r.Resize.Width == 1000 && r.Resize.Height == 1000) ||
            c.Resize is { Mode: ImageResizeMode.Fit, Width: 1000, Height: 1000 };
        Check(trim && fit, "steps");
        Check(s.View.Settings.OutputMode == before.OutputMode && s.View.Settings.CollisionPolicy == before.CollisionPolicy, "output kept");
        Check(s.View.AppliedPreset == "Produktová fotografie" && s.View.ProfileDirty && s.View.ProfileStateText.Contains("Neuložené"), "state: " + s.View.ProfileStateText);
        library.Reload(); Check(library.Inspect().Profiles.Count == profiles, "a preset created a profile");
        // Discarding returns the stored profile; a preset on a clean profile asks nothing and only marks unsaved changes.
        Check(s.View.DiscardProfileChanges() && quality.Value == 85 && !s.View.ProfileDirty, "discard");
        asked = null;
        Check(s.View.ApplyPreset("EnergyLabel") && asked is null && s.View.ProfileDirty && s.View.Settings.Conversion.Quality == 80, "clean profile: no question");
        Check(s.View.ProfileStateText.Contains("Neuložené") && s.View.AppliedPreset == "Energetický štítek", s.View.ProfileStateText);
        // An edited copy is saved as a profile only by an explicit save.
        s.View.ProfileNameForTest = (_, create) => create("Z předvolby") is null;
        Check(s.View.SaveProfileAs() && s.View.ActiveProfileName == "Z předvolby" && !s.View.ProfileDirty, "save as");
        library.Reload(); Check(library.Inspect().Profiles.Count == profiles + 1, "save as count");
        // An edited preset is no longer the preset.
        quality.Value = 70; Application.DoEvents();
        Check(s.View.AppliedPreset is null, "edited preset still shown as preset");
        Check(ConverterWorkspace.Presets.Single(p => p.Id == "EnergyLabel").Description.Contains("kvalita 80"), "description");
    }

    private static void Captures(string directory)
    {
        Directory.CreateDirectory(directory);
        using var s = new Session();
        byte[] png = File.ReadAllBytes(s.B);
        s.View.DownloadEngineForTest = settings => new ImageDownloadEngine(settings, new Server((uri, _) => Task.FromResult(uri.AbsolutePath.EndsWith(".png") ? Reply(png, "image/png") : new HttpResponseMessage(HttpStatusCode.NotFound))));
        string text = "https://cdn.example/katalog/boty-zimni.png?token=TAJNE\r\nhttps://cdn.example/katalog/chybi.jpg\r\nhttp://cdn.example/stary.png\r\nhttps://cdn.example/katalog/kopie.png";
        foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
        {
            s.Shell.SetTheme(theme); Application.DoEvents();
            s.View.UrlDialogShownForTest = dialog =>
            {
                Find<TextBox>(dialog, "UrlInput").Text = text;
                var task = dialog.DownloadAsync();
                Pump(() => task.IsCompleted, 60); Pump(() => !s.View.Importing, 60);
                Save(dialog, directory, "url-import-" + theme.ToString().ToLowerInvariant());
                if (theme == HubTheme.Dark)
                {
                    dialog.ClientSize = dialog.MinimumSize - (dialog.Size - dialog.ClientSize); Application.DoEvents();
                    Save(dialog, directory, "url-import-smallest");
                }
                dialog.Close();
            };
            s.View.OpenUrls();
        }
        s.View.PresetConfirmForTest = _ => true;
        s.View.ApplyPreset("ProductPhoto"); Application.DoEvents();
        Save(s.Shell, directory, "preset-applied");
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
