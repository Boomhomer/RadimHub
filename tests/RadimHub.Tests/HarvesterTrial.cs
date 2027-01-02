using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Text;
using RadimHub.Harvester;
using RadimHub.ImageDownloading;
using RadimHub.Modules.Harvester.Data;

/// <summary>Trial with the real webs and the browser of Windows: the whole download of every product, one sheet of previews and the page for correcting the rules.
/// It is only a command of the tests, the application does not contain it.</summary>
internal static class HarvesterTrial
{
    private sealed record Sample(int Number, string Name, Uri Page, bool OnlyBrowser);

    internal static int Run(string output, string? list)
    {
        Console.OutputEncoding = Encoding.UTF8;
        output = Path.GetFullPath(output);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
        {
            Console.WriteLine("Složka už něco obsahuje, zadej prázdnou: " + output);
            return 2;
        }
        return Task.Run(() => RunAsync(output, list ?? Path.Combine(AppContext.BaseDirectory, "harvester-zkouska.txt"))).GetAwaiter().GetResult();
    }

    private static async Task<int> RunAsync(string output, string list)
    {
        var samples = new List<Sample>();
        foreach (string line in (await File.ReadAllLinesAsync(list)).Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#'))
        {
            string[] parts = line.Split('|', 2, StringSplitOptions.TrimEntries);
            bool browserOnly = parts[1].StartsWith("prohlizec ", StringComparison.Ordinal);
            samples.Add(new(samples.Count + 1, parts[0], new(browserOnly ? parts[1][10..].Trim() : parts[1]), browserOnly));
        }
        string pack = Path.Combine(output, "vysledek"), pages = Path.Combine(pack, "stranky"), previews = Path.Combine(pack, "nahledy");
        Directory.CreateDirectory(pages);
        Directory.CreateDirectory(previews);
        var rows = new ConcurrentDictionary<int, string>();
        int good = 0;
        using var documents = new DocumentDownloader(GalleryReader.Network);
        await using (var browser = new WindowsBrowser())
        {
            // Different webs at once, but one web is never asked twice at the same time.
            await Parallel.ForEachAsync(samples.GroupBy(sample => sample.Page.Host), new ParallelOptions { MaxDegreeOfParallelism = 3 }, async (host, token) =>
            {
                foreach (var sample in host)
                {
                    string id = $"{sample.Number:D2}-" + string.Concat(sample.Name.Where(char.IsLetterOrDigit)), text, state;
                    var clock = Stopwatch.StartNew();
                    string sizes = "";
                    int part = 0;
                    void Keep(string body) => File.WriteAllText(Path.Combine(pages, $"{id}{(part++ == 0 ? "" : "-" + part)}.{(body.TrimStart().StartsWith('{') ? "json" : "html")}"), body);
                    try
                    {
                        if (sample.OnlyBrowser)
                        {
                            var opened = await browser.OpenAsync(sample.Page, (at, html) => GalleryDetection.FromPage(at, html).Images.Count, token);
                            if (opened.Html != null) Keep(opened.Html);
                            var found = opened.Html == null ? DetectedGallery.None : GalleryDetection.FromPage(opened.Address!, opened.Html);
                            state = found.Images.Count > 0 ? "Done" : "Failed";
                            text = found.Images.Count + " adres, jen prohlížeč, nestaženo" + (opened.Error == null ? "" : " · " + opened.Error);
                        }
                        else
                        {
                            string folder = Path.Combine(output, "obrazky", id);
                            var harvest = new Harvest(documents, browser);
                            harvest.Galleries.Loaded = (_, body) => Keep(body);
                            var result = (await harvest.RunAsync(ProductList.Add([], [new(1, id, "", [sample.Page.AbsoluteUri])]), folder, null, token)).Products[0];
                            (state, text) = (result.State.ToString(), result.Text);
                            if (Directory.Exists(folder)) sizes = Sheet(Directory.GetFiles(folder, "*", SearchOption.AllDirectories), Path.Combine(previews, id + ".jpg"));
                        }
                    }
                    catch (Exception error) when (error is not OutOfMemoryException) { (state, text) = ("chyba programu", error.GetType().Name + ": " + error.Message); }
                    if (state == "Done") Interlocked.Increment(ref good);
                    rows[sample.Number] = $"| {sample.Number} | {sample.Name} | {state} | {text.Replace('|', '/').ReplaceLineEndings(" ")} | {sizes} | {clock.Elapsed.TotalSeconds:F0} s | {sample.Page} |";
                    Console.WriteLine($"{sample.Number,3}/{samples.Count} {sample.Name,-16} {state,-10} {text}");
                    await Task.Delay(1000, token);
                }
            });
        }
        var report = new StringBuilder("# Zkouška Harvesteru s prohlížečem\n\n| Č. | Značka | Stav | Výsledek | Velikosti | Čas | Adresa |\n| --- | --- | --- | --- | --- | --- | --- |\n");
        foreach (var row in rows.OrderBy(row => row.Key)) report.Append(row.Value).Append('\n');
        report.Append($"\nHotovo {good} z {samples.Count}.\n");
        await File.WriteAllTextAsync(Path.Combine(pack, "zprava.md"), report.ToString());
        string zip = Path.Combine(output, "vysledek.zip");
        ZipFile.CreateFromDirectory(pack, zip, CompressionLevel.SmallestSize, false);
        Console.WriteLine($"\nHotovo {good} z {samples.Count}. Výsledek: {zip} ({new FileInfo(zip).Length / 1048576.0:F1} MB)");
        return 0;
    }

    /// <summary>All pictures of one product in their order, and their sizes in points.</summary>
    private static string Sheet(string[] files, string target)
    {
        const int cell = 240, across = 6;
        files = [.. files.OrderBy(file => Path.GetFileNameWithoutExtension(file).Length).ThenBy(file => file, StringComparer.OrdinalIgnoreCase)];
        if (files.Length == 0) return "";
        using var sheet = new Bitmap(cell * Math.Min(across, files.Length), cell * ((files.Length + across - 1) / across));
        using var graphics = Graphics.FromImage(sheet);
        graphics.Clear(Color.Gainsboro);
        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        var sizes = new List<string>();
        for (int index = 0; index < files.Length; index++)
        {
            using var picture = Image.FromFile(files[index]);
            sizes.Add($"{picture.Width}×{picture.Height}");
            float scale = Math.Min((cell - 8f) / picture.Width, (cell - 8f) / picture.Height);
            graphics.DrawImage(picture, index % across * cell + 4, index / across * cell + 4, picture.Width * scale, picture.Height * scale);
        }
        sheet.Save(target, ImageFormat.Jpeg);
        return string.Join(" ", sizes.GroupBy(size => size).Select(group => group.Key + (group.Count() > 1 ? $" ({group.Count()}×)" : "")));
    }
}
