using System.Diagnostics;
using System.Text;
using RadimHub.FileNaming;
using RadimHub.Harvester;
using RadimHub.ImageDownloading;
using RadimHub.ImageProcessing;

internal static partial class Program
{
    /// <summary>Trial with the real webs: reads galleries by the rule and by the detection, downloads and converts the pictures, writes a report.</summary>
    private static async Task<int> Trial(string output, string? list)
    {
        output = Path.GetFullPath(output);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
        {
            Console.WriteLine("Složka už něco obsahuje, zadej prázdnou: " + output);
            return 2;
        }
        Directory.CreateDirectory(output);
        using var embedded = new StreamReader(typeof(Program).Assembly.GetManifestResourceStream("zkouska.txt")!);
        string[] lines = (list == null ? await embedded.ReadToEndAsync() : await File.ReadAllTextAsync(list)).Split('\n')
            .Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#').ToArray();
        var clock = Stopwatch.StartNew();
        using var documents = new DocumentDownloader(GalleryReader.Network);
        var report = new StringBuilder("# Zkouška značek Harvesteru\n\n## EPREL\n\n| Číslo | Štítek | Infolist |\n| --- | --- | --- |\n");
        foreach (string number in lines.Where(line => Eprel.Number(line) is { Length: > 0 }))
        {
            var label = await Images([Eprel.LabelAddress(number)], number, ImageConversionPresets.EnergyLabel);
            var sheet = await documents.DownloadAsync(new(Eprel.SheetAddress(number)) { Accept = "application/pdf,*/*;q=0.8" });
            bool pdf = sheet.Succeeded && Eprel.IsPdf(sheet.Content);
            if (pdf) await File.WriteAllBytesAsync(Path.Combine(output, number + ".pdf"), sheet.Content);
            Row($"| {number} | {label} | {(pdf ? $"PDF {sheet.Content.Length / 1024} kB" : sheet.Diagnostic ?? "není PDF, " + sheet.MediaType)} |");
        }
        report.Append("\n## Galerie\n\nShoda = kolik obrázků z pravidla našla i automatická detekce.\n\n| Web | Produkt | Pravidlo | Detekce | Shoda | Stažení | Chyba |\n| --- | --- | --- | --- | --- | --- | --- |\n");
        int good = 0, ruled = 0, index = 0;
        foreach (string line in lines.Where(line => line.StartsWith("http", StringComparison.OrdinalIgnoreCase)))
        {
            var page = new Uri(line);
            string id = (++index).ToString("D2", System.Globalization.CultureInfo.InvariantCulture) + "-" + page.Host.Replace("www.", "");
            var pages = new List<string>();
            var reader = new GalleryReader(documents) { Loaded = (_, html) => pages.Add(html) };
            var site = Sites.Find(page);
            var rule = site == null ? null : await reader.ReadAsync(page);
            var detected = await reader.DetectAsync(page);
            var chosen = rule?.Succeeded == true ? rule : detected;
            string saved = chosen.Succeeded ? await Images(chosen.Images, id, ImageConversionPresets.ProductPhoto) : "nic";
            if (site != null) { ruled++; if (rule!.Succeeded) good++; }
            // Pages that were not read completely are kept for the correction of the rule.
            if (pages.Count > 0 && (rule is { Succeeded: false } || detected.Images.Count < chosen.Images.Count || !detected.Succeeded))
            {
                Directory.CreateDirectory(Path.Combine(output, "stranky"));
                await File.WriteAllTextAsync(Path.Combine(output, "stranky", id + ".html"), pages[^1]);
            }
            int shared = rule == null ? 0 : rule.Images.Select(Name).Intersect(detected.Images.Select(Name)).Count();
            Row($"| {site?.Name ?? page.Host} | {page.AbsolutePath.TrimEnd('/').Split('/')[^1]} | {(rule == null ? "není" : rule.Succeeded ? $"{rule.Images.Count} ({rule.Method})" : "0")} | " +
                $"{detected.Images.Count}{(detected.Succeeded ? $" ({detected.Method})" : "")} | {(rule?.Succeeded == true ? $"{shared} z {rule.Images.Count}" : "")} | {saved} | {(rule ?? detected).Error?.Replace('|', '/')} |");
            await Task.Delay(500);
        }
        report.Append($"\nPravidla našla galerii u {good} z {ruled} produktů. Čas {clock.Elapsed.TotalSeconds:F0} s.\n");
        await File.WriteAllTextAsync(Path.Combine(output, "zprava.md"), report.ToString());
        Console.WriteLine($"\nPravidla našla galerii u {good} z {ruled} produktů. Zpráva: {Path.Combine(output, "zprava.md")}");
        return 0;

        void Row(string text) { report.Append(text).Append('\n'); Console.WriteLine(text); }

        async Task<string> Images(IReadOnlyList<string> addresses, string id, ImageConversionOptions conversion)
        {
            await using var engine = new ImageDownloadEngine(new(Network: GalleryReader.Network, Limits: new(MaxImageBytes: 64L << 20),
                Naming: new("{SKU}"), Processing: new(PreserveOriginal: false, Conversion: conversion)));
            var batch = await engine.DownloadAsync(addresses.Select((address, order) => new ImageDownloadRequest(order.ToString(System.Globalization.CultureInfo.InvariantCulture), address,
                new(Sku: id), Role: order == 0 ? ImageRole.Main : ImageRole.Gallery, GalleryOrdinal: order == 0 ? null : order)), Path.Combine(output, "obrazky"));
            var failed = batch.Results.Where(result => result.State != DownloadState.Completed).ToArray();
            var sizes = batch.Results.Where(result => result.Image != null).Select(result => $"{result.Image!.Width}×{result.Image.Height}").FirstOrDefault();
            return $"{addresses.Count - failed.Length} z {addresses.Count}{(sizes == null ? "" : ", první " + sizes)}" +
                (failed.Length == 0 ? "" : ", " + string.Join("; ", failed.Select(result => result.State + " " + result.Diagnostic?.Replace('|', '/').ReplaceLineEndings(" ")).Distinct().Take(3)));
        }
    }

    private static string Name(string address) => Uri.UnescapeDataString(new Uri(address).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries)
        .LastOrDefault(part => part.Contains('.', StringComparison.Ordinal)) ?? new Uri(address).AbsolutePath.Trim('/').Split('/')[^1]);
}
