using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;
using RadimHub.Harvester;
using RadimHub.ImageDownloading;

internal static partial class Program
{
    private sealed record MakerRow(string Group, string Name, string Address, string Platform, string State, string Detail, IReadOnlyList<string> Images);

    /// <summary>Trial of many makers and shop platforms: reads each gallery, tries its first picture and packs the pages for writing the rules.</summary>
    private static async Task<int> MakerTrial(string output, string? list)
    {
        output = Path.GetFullPath(output);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
        {
            Console.WriteLine("Složka už něco obsahuje, zadej prázdnou: " + output);
            return 2;
        }
        string pack = Path.Combine(output, "vysledek"), stored = Path.Combine(pack, "stranky");
        Directory.CreateDirectory(stored);
        using var embedded = new StreamReader(typeof(Program).Assembly.GetManifestResourceStream("vyrobci.txt")!);
        var samples = MakerSamples(list == null ? await embedded.ReadToEndAsync() : await File.ReadAllTextAsync(list));
        using var documents = new DocumentDownloader(GalleryReader.Network);
        var rows = new ConcurrentDictionary<int, MakerRow>();
        // Different webs at once, but one web is never asked twice at the same time.
        var hosts = samples.Select((sample, index) => (sample, index)).GroupBy(item => new Uri(item.sample.Address).Host);
        await Parallel.ForEachAsync(hosts, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (host, _) =>
        {
            foreach (var (sample, index) in host)
            {
                MakerRow row;
                try { row = await TryMaker(documents, sample, Path.Combine(stored, $"{index + 1:D3}-{host.Key.Replace("www.", "")}.html")); }
                catch (Exception error) when (error is not OutOfMemoryException) { row = new(sample.Group, sample.Name, sample.Address, "", "chyba programu", error.GetType().Name + ": " + error.Message, []); }
                rows[index] = row;
                Console.WriteLine($"{index + 1,3}/{samples.Count} {row.Name,-16} {row.State,-18} {row.Images.Count,3}  {row.Detail}");
                await Task.Delay(700);
            }
        });
        var report = new StringBuilder("# Zkouška výrobců a platforem\n");
        var galleries = new StringBuilder();
        foreach (var group in rows.OrderBy(row => row.Key).GroupBy(row => row.Value.Group))
        {
            report.Append($"\n## {group.Key}\n\n| Č. | Název | Stav | Obrázků | Jak | Platforma | Adresa |\n| --- | --- | --- | --- | --- | --- | --- |\n");
            foreach (var (index, row) in group)
            {
                report.Append($"| {index + 1} | {row.Name} | {row.State} | {row.Images.Count} | {row.Detail.Replace('|', '/').ReplaceLineEndings(" ")} | {row.Platform} | {row.Address} |\n");
                galleries.Append($"{index + 1} {row.Name} {row.Address}\n").AppendJoin("", row.Images.Select(image => "  " + image + "\n"));
            }
        }
        int found = rows.Values.Count(row => row.State == "našlo se");
        report.Append($"\nGalerie se našla u {found} z {rows.Count}.\n");
        await File.WriteAllTextAsync(Path.Combine(pack, "zprava.md"), report.ToString());
        await File.WriteAllTextAsync(Path.Combine(pack, "galerie.txt"), galleries.ToString());
        string zip = Path.Combine(output, "vysledek.zip");
        ZipFile.CreateFromDirectory(pack, zip, CompressionLevel.SmallestSize, false);
        Console.WriteLine($"\nGalerie se našla u {found} z {rows.Count}. Výsledek: {zip} ({new FileInfo(zip).Length / 1048576.0:F1} MB)");
        return 0;
    }

    private static async Task<MakerRow> TryMaker(DocumentDownloader documents, (string Group, string Name, string Address, bool List) sample, string file)
    {
        string? html = null;
        var reader = new GalleryReader(documents) { Loaded = (_, text) => { if (!text.StartsWith('{')) html = text; } };
        var page = new Uri(sample.Address);
        if (sample.List)
        {
            var listing = await reader.DetectAsync(page);
            if (html == null) return Row("web odmítl", "výpis, " + listing.Error, []);
            string source = html;
            // The first links can still lead to categories, so a few of them are tried.
            foreach (var link in ProductLinks(page, source).Take(4))
            {
                await Task.Delay(500);
                html = null;
                var tried = await reader.DetectAsync(link);
                if (html == null || !LooksLikeProduct(html)) continue;
                page = link;
                return await Finish(tried);
            }
            await File.WriteAllTextAsync(file, source);
            html = source;
            return Row("produkt nenalezen", "na výpisu se nenašel odkaz na produkt", []);
        }
        var result = Sites.Find(page) == null ? await reader.DetectAsync(page) : await reader.ReadAsync(page);
        return await Finish(result);

        async Task<MakerRow> Finish(GalleryResult gallery)
        {
            if (html != null) await File.WriteAllTextAsync(file, html);
            if (!gallery.Succeeded) return Row(html == null ? "web odmítl" : "nenašlo se", gallery.Error ?? "", []);
            var picture = await documents.DownloadAsync(new(gallery.Images[0]) { Accept = "image/avif,image/webp,image/*,*/*;q=0.8", Headers = Sites.Find(page)?.ImageHeaders ?? gallery.ImageHeaders });
            bool good = picture.Succeeded && picture.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true;
            return Row(good ? "našlo se" : "obrázek nejde", (gallery.Site == null ? "" : "pravidlo, ") + gallery.Method + (good ? "" : ", " + (picture.Diagnostic ?? picture.MediaType)), gallery.Images);
        }

        MakerRow Row(string state, string detail, IReadOnlyList<string> images) => new(sample.Group, sample.Name, page.AbsoluteUri, html == null ? "" : PlatformOf(html), state, detail, images);
    }

    internal static List<(string Group, string Name, string Address, bool List)> MakerSamples(string text)
    {
        var samples = new List<(string, string, string, bool)>();
        string group = "";
        foreach (string line in text.Split('\n').Select(line => line.Trim()))
            if (line.StartsWith("## ", StringComparison.Ordinal)) group = line[3..];
            else if (line.Length > 0 && line[0] != '#')
            {
                string[] parts = line.Split('|', 2, StringSplitOptions.TrimEntries);
                bool listing = parts[1].StartsWith("vypis ", StringComparison.Ordinal);
                samples.Add((group, parts[0], listing ? parts[1][6..].Trim() : parts[1], listing));
            }
        return samples;
    }

    /// <summary>Links with a picture that stay on the web, outside the menus. On a list these are its products.</summary>
    internal static IEnumerable<Uri> ProductLinks(Uri page, string html)
    {
        var links = new List<Uri>();
        foreach (var link in new HtmlParser().ParseDocument(html).QuerySelectorAll("a[href]"))
        {
            if (link.QuerySelector("img") == null || link.Closest("header, footer, nav") != null) continue;
            if (!Uri.TryCreate(page, link.GetAttribute("href"), out var uri) || uri.Scheme is not ("http" or "https") || uri.Host.Replace("www.", "") != page.Host.Replace("www.", "")) continue;
            if (uri.AbsolutePath.Trim('/').Length == 0 && uri.Query.Length == 0 || page.AbsolutePath.StartsWith(uri.AbsolutePath, StringComparison.OrdinalIgnoreCase) && uri.Query.Length == 0) continue;
            if (Regex.IsMatch(uri.AbsolutePath, @"\.(?:jpe?g|png|webp|gif|svg|pdf)$", RegexOptions.IgnoreCase)) continue;
            uri = new UriBuilder(uri) { Fragment = "" }.Uri;
            if (!links.Contains(uri)) links.Add(uri);
        }
        // Addresses that name a product go first.
        return links.OrderByDescending(uri => Regex.IsMatch(uri.PathAndQuery, "/(?:p|product|products|produkt|produkty)/|product_id=|-d\\d+\\.htm|/\\d+-", RegexOptions.IgnoreCase));
    }

    internal static bool LooksLikeProduct(string html) => Regex.IsMatch(html, @"""@type""\s*:\s*\[?\s*""Product""|itemtype\s*=\s*[""']https?://schema\.org/Product[""']|" +
        @"property\s*=\s*[""']og:type[""'][^>]*content\s*=\s*[""'](?:og:)?product|id\s*=\s*[""']button-cart|single-product|product-detail|detail-produkt", RegexOptions.IgnoreCase);

    /// <summary>Only a guess for the report, from traces every platform leaves in its pages.</summary>
    internal static string PlatformOf(string html) => new[]
    {
        ("Shoptet", "cdn\\.myshoptet\\.com"), ("Shopify", "cdn\\.shopify\\.com|/cdn/shop/"), ("Upgates", "upgates"), ("Eshop-rychle", "eshop-rychle"), ("Webareal", "webareal|bohemiasoft"),
        ("Webnode", "webnode"), ("WooCommerce", "woocommerce"), ("PrestaShop", "prestashop"), ("Magento", "x-magento-init|Magento_"), ("OpenCart", "opencart|route=product/|catalog/view/theme"),
        ("Salesforce", "demandware"), ("Shopware", "shopware"), ("Wix", "wixstatic\\.com")
    }.FirstOrDefault(item => Regex.IsMatch(html, item.Item2, RegexOptions.IgnoreCase)).Item1 ?? "";
}
