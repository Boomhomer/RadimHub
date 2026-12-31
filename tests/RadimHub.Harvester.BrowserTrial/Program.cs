using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using RadimHub.Harvester;
using RadimHub.ImageDownloading;

/// <summary>Opens the webs that refused an ordinary request in the browser built into Windows. It never signs in, hides that it is a browser component or solves a check for people.</summary>
internal static class Program
{
    private static readonly (string Name, string Address)[] Samples =
    [
        ("Elica", "https://www.elica.com/CZ-cs/varne-desky/varne-desky-s-odsavacem-par/nikolatesla-one"),
        ("Dyson", "https://www.dyson.cz/v15-detect-absolute-2026"),
        ("Shark a Ninja", "https://www.sharkninja.cz/ninja-crispi-4-v-1-horkovzdusna-friteza-se-sklenenymi-nadobami/FN101EUYL.html"),
        ("KitchenAid", "https://www.kitchenaid.cz/kitchenaid-robot-artisan-5ksm185"),
        ("Thomson", "https://tv.mythomson.com/")
    ];

    private sealed record Attempt(string State, string Detail, IReadOnlyList<string> Images, string Html);

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length != 1) { Console.WriteLine("Zadej prázdnou složku pro výsledek."); return 2; }
        string output = Path.GetFullPath(args[0]);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) { Console.WriteLine("Složka už něco obsahuje, zadej prázdnou: " + output); return 2; }
        ApplicationConfiguration.Initialize();
        int code = 1;
        using var start = new System.Windows.Forms.Timer { Interval = 1 };
        start.Tick += async (_, _) =>
        {
            start.Stop();
            try { code = await RunAsync(output); }
            catch (Exception error) { Console.WriteLine(error); }
            Application.ExitThread();
        };
        start.Start();
        Application.Run();
        return code;
    }

    private static async Task<int> RunAsync(string output)
    {
        string version;
        try { version = CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch (WebView2RuntimeNotFoundException) { Console.WriteLine("Ve Windows chybí WebView2, zkouška nejde spustit."); return 3; }
        string pack = Path.Combine(output, "vysledek");
        Directory.CreateDirectory(pack);
        var report = new StringBuilder($"# Zkouška prohlížeče z Windows\n\nWebView2 {version}, {Environment.OSVersion.VersionString}\n\n| Web | Okno | Stav | Obrázků | Podrobnosti | Adresa |\n| --- | --- | --- | --- | --- | --- |\n");
        var galleries = new StringBuilder();
        int found = 0;
        using var documents = new DocumentDownloader(GalleryReader.Network);
        for (int index = 0; index < Samples.Length; index++)
        {
            var (name, address) = Samples[index];
            // A visible window only when the hidden one was not enough, to learn whether the difference matters.
            foreach (bool visible in new[] { false, true })
            {
                string stem = Path.Combine(pack, $"{index + 1}-{(visible ? "viditelne" : "pozadi")}"), window = visible ? "viditelné" : "na pozadí";
                Attempt attempt;
                try { attempt = await OpenAsync(new Uri(address), visible, stem, documents); }
                catch (Exception error) when (error is not OutOfMemoryException) { attempt = new("chyba programu", error.GetType().Name + ": " + error.Message, [], ""); }
                if (attempt.Html.Length > 0) await File.WriteAllTextAsync(stem + ".html", attempt.Html);
                report.Append($"| {name} | {window} | {attempt.State} | {attempt.Images.Count} | {attempt.Detail.Replace('|', '/').ReplaceLineEndings(" ")} | {address} |\n");
                galleries.Append($"{name}, {window}\n").AppendJoin("", attempt.Images.Select(image => "  " + image + "\n"));
                Console.WriteLine($"{name,-14} {window,-10} {attempt.State,-18} {attempt.Images.Count,3}  {attempt.Detail}");
                if (attempt.Images.Count > 0) { found++; break; }
                await Task.Delay(3000);
            }
        }
        string summary = $"Galerie se našla u {found} z {Samples.Length}.";
        report.Append('\n').Append(summary).Append('\n');
        await File.WriteAllTextAsync(Path.Combine(pack, "zprava.md"), report.ToString());
        await File.WriteAllTextAsync(Path.Combine(pack, "galerie.txt"), galleries.ToString());
        string zip = Path.Combine(output, "prohlizec.zip");
        ZipFile.CreateFromDirectory(pack, zip, CompressionLevel.SmallestSize, false);
        Console.WriteLine($"\n{summary} Výsledek: {zip}");
        return 0;
    }

    private static async Task<Attempt> OpenAsync(Uri page, bool visible, string stem, DocumentDownloader documents)
    {
        // An empty profile of its own, deleted afterwards. The profiles of Edge and Chrome are never touched.
        string profile = Path.Combine(Path.GetTempPath(), "radimhub-harvester-" + Guid.NewGuid().ToString("N"));
        var clock = Stopwatch.StartNew();
        var exited = new TaskCompletionSource();
        Attempt attempt;
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(null, profile, new CoreWebView2EnvironmentOptions { Language = "cs" });
            environment.BrowserProcessExited += (_, _) => exited.TrySetResult();
            using var form = new QuietForm(visible);
            using var view = new WebView2 { Dock = DockStyle.Fill };
            form.Controls.Add(view);
            form.Show();
            await view.EnsureCoreWebView2Async(environment).WaitAsync(TimeSpan.FromSeconds(30));
            attempt = await ReadAsync(view.CoreWebView2, page, stem, documents, clock);
        }
        catch { TryDelete(profile); throw; }
        bool closed = await Task.WhenAny(exited.Task, Task.Delay(10000)) == exited.Task;
        for (int i = 0; i < 10 && !TryDelete(profile); i++) await Task.Delay(500);
        return attempt with { Detail = attempt.Detail + (closed ? "" : ", prohlížeč se do 10 s nezavřel") + (Directory.Exists(profile) ? ", profil nešel smazat" : "") };
    }

    private static async Task<Attempt> ReadAsync(CoreWebView2 browser, Uri page, string stem, DocumentDownloader documents, Stopwatch clock)
    {
        browser.Settings.AreDefaultScriptDialogsEnabled = false;
        browser.Settings.AreDevToolsEnabled = false;
        browser.Settings.AreHostObjectsAllowed = false;
        browser.Settings.IsWebMessageEnabled = false;
        browser.Settings.IsPasswordAutosaveEnabled = false;
        browser.Settings.IsGeneralAutofillEnabled = false;
        browser.NewWindowRequested += (_, e) => e.Handled = true;
        browser.DownloadStarting += (_, e) => e.Cancel = true;
        browser.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        browser.IsMuted = true;
        var answers = new List<string>();
        browser.NavigationCompleted += (_, e) => answers.Add(e.HttpStatusCode > 0 ? "HTTP " + e.HttpStatusCode : e.WebErrorStatus.ToString());

        browser.Navigate(page.AbsoluteUri);
        string html = "";
        DetectedGallery gallery = DetectedGallery.None;
        int before = -1;
        // Scripts of the page may first check the browser and draw the gallery later, so the page is read until the gallery stops changing.
        for (var limit = Stopwatch.StartNew(); limit.Elapsed < TimeSpan.FromSeconds(35);)
        {
            await Task.Delay(1000);
            if (answers.Count == 0) continue;
            try { html = JsonSerializer.Deserialize<string>(await browser.ExecuteScriptAsync("document.documentElement.outerHTML").WaitAsync(TimeSpan.FromSeconds(10))) ?? ""; }
            catch (TimeoutException) { continue; }
            if (!Uri.TryCreate(browser.Source, UriKind.Absolute, out var address) || address.Scheme is not ("http" or "https")) continue;
            gallery = GalleryDetection.FromPage(address, html);
            if (gallery.Images.Count > 0 && gallery.Images.Count == before) break;
            before = gallery.Images.Count;
        }
        var loaded = clock.Elapsed;
        try
        {
            await using var picture = File.Create(stem + ".png");
            await browser.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, picture).WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch (Exception error) when (error is not OutOfMemoryException) { Console.WriteLine("  snímek stránky se neuložil: " + error.Message); }
        string detail = $"{(answers.Count == 0 ? "bez odpovědi" : string.Join(", ", answers))}, {loaded.TotalSeconds:F0} s, stránka {html.Length / 1024} kB, konec na {browser.Source}";
        if (gallery.Images.Count == 0) return new(answers.Count == 0 ? "neodpovídá" : "nenašlo se", detail, [], html);

        var ordinary = await documents.DownloadAsync(new(gallery.Images[0]) { Accept = "image/avif,image/webp,image/*,*/*;q=0.8" });
        detail += $", {gallery.Method}, obrázek stahováním: " + (ordinary.Succeeded ? $"{ordinary.MediaType} {ordinary.Content.Length / 1024} kB" : ordinary.Diagnostic) + ", prohlížečem: " + await PictureAsync(browser, gallery.Images[0]);
        return new("našlo se", detail, gallery.Images, html);
    }

    /// <summary>Whether the browser itself gets the picture, for webs that refuse the ordinary download.</summary>
    private static async Task<string> PictureAsync(CoreWebView2 browser, string address)
    {
        var received = new TaskCompletionSource<string>();
        browser.WebResourceResponseReceived += async (_, e) =>
        {
            if (e.Request.Uri != new Uri(address).AbsoluteUri || e.Response.StatusCode is >= 300 and < 400) return;
            try
            {
                string type = e.Response.Headers.Contains("Content-Type") ? e.Response.Headers.GetHeader("Content-Type") : "";
                using var content = await e.Response.GetContentAsync();
                using var copy = new MemoryStream();
                if (content != null) await content.CopyToAsync(copy);
                received.TrySetResult($"HTTP {e.Response.StatusCode} {type} {copy.Length / 1024} kB");
            }
            catch (Exception error) when (error is not OutOfMemoryException) { received.TrySetResult(error.GetType().Name); }
        };
        browser.Navigate(address);
        return await Task.WhenAny(received.Task, Task.Delay(15000)) == received.Task ? await received.Task : "bez odpovědi";
    }

    private static bool TryDelete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Never takes the focus. The hidden one is an ordinary window outside the screens.</summary>
    private sealed class QuietForm : Form
    {
        public QuietForm(bool visible)
        {
            Text = "Zkouška prohlížeče pro Harvester";
            ShowInTaskbar = visible;
            StartPosition = FormStartPosition.Manual;
            Location = visible ? new(80, 80) : new(-20000, -20000);
            ClientSize = new(1366, 900);
        }

        protected override bool ShowWithoutActivation => true;
    }
}
