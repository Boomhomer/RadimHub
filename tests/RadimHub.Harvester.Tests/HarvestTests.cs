using System.Net;
using ImageMagick;
using ImageMagick.Drawing;
using RadimHub.Harvester;
using RadimHub.ImageDownloading;
using RadimHub.ImageProcessing;

internal static partial class Program
{
    private static Task DetectShown()
    {
        var page = new Uri("https://shop.example.com/p");
        Same(GalleryDetection.FromPage(page, """
            <script type="application/ld+json">{"@type":"Product","image":"/img/450x450/a.jpg"}</script>
            <div class="product-gallery"><img src="/img/80x80/a.jpg"><img src="/img/80x80/b.jpg"><img src="/themes/x/px.png">
            <img src="/img/80x80/a.jpg" data-fullscreen="/img/1500x1500/a.jpg"><img src="/img/80x80/b.jpg" data-fullscreen="/img/1500x1500/b.jpg">
            <img srcset="/img/c-300x300.jpg 300w, /img/c-900x900.jpg 900w"><img src="/img/80x80/small.jpg"></div>
            <div class="related-products"><div class="product-gallery"><img src="/img/x1.jpg"><img src="/img/x2.jpg"><img src="/img/x3.jpg"><img src="/img/x4.jpg"></div></div>
            """).Images, "https://shop.example.com/img/1500x1500/a.jpg", "https://shop.example.com/img/1500x1500/b.jpg", "https://shop.example.com/img/c-900x900.jpg");
        Need(GalleryDetection.FromPage(page, "<div class='slider'><img src='/banner/1.jpg'><img src='/banner/2.jpg'></div>").Images.Count == 0, "Banner is not a gallery");
        return Task.CompletedTask;
    }

    private static async Task PrivateHeaders()
    {
        using var web = new Web(_ => Text("x"));
        using var documents = new DocumentDownloader(GalleryReader.Network, web);
        foreach (string name in new[] { "Cookie", "authorization", "Proxy-Authorization", "Host" })
        {
            var result = await documents.DownloadAsync(new("https://example.org/x") { Headers = new Dictionary<string, string> { [name] = "a" } });
            Need(result.State == DownloadState.RejectedUrl && result.Diagnostic == "HeaderPolicy", name + " " + result.State);
        }
        Need(web.Requests.Count == 0, "Nothing may be sent");
    }

    private static string Rows(IReadOnlyList<SourceRow> rows) => string.Join('\n', rows.Select(row => $"{row.Row}|{row.Code}|{row.Eprel}|{string.Join(' ', row.Links)}"));

    private static Task PasteHtml()
    {
        string rows = Rows(PastedTable.Read("""
            <html><body><!--StartFragment--><table><tr><td>SORT_KOD</td><td>EPREL</td><td>URL1</td><td>URL2</td></tr>
            <tr><td>00123</td><td>1558673</td><td><a href="https://www.lg.com/cz/a/b1/?x=1&amp;y=2">odkaz</a></td><td>https://example.org/a.jpg;https:/example.org/b.jpg%20https://example.org/c.jpg</td></tr>
            <tr><td></td><td></td><td></td></tr><tr><td>A&nbsp;5</td><td></td><td>https://example.org/a.jpg</td><td>https://example.org/a.jpg</td></tr></table></body></html>
            """, "nic"));
        Need(rows == "2|00123|1558673|https://www.lg.com/cz/a/b1/?x=1&y=2 https://example.org/a.jpg https://example.org/b.jpg https://example.org/c.jpg\n4|A 5||https://example.org/a.jpg", rows);
        return Task.CompletedTask;
    }

    private static Task PasteText()
    {
        string rows = Rows(PastedTable.Read(null, "0012\t155\thttps://example.org/a.jpg\t\"https://example.org/b.jpg\nhttps://example.org/c.jpg\"\r\n\r\nB 24\"\t\thttps://example.org/d.jpg\r\n"));
        Need(rows == "1|0012|155|https://example.org/a.jpg https://example.org/b.jpg https://example.org/c.jpg\n3|B 24\"||https://example.org/d.jpg", rows);
        rows = Rows(PastedTable.Read("<p>bez tabulky</p>", "X1\thttps://example.org/a.jpg\thttps://example.org/b.jpg\n"));
        Need(rows == "1|X1||https://example.org/a.jpg https://example.org/b.jpg", rows);
        rows = Rows(PastedTable.Read(null, "EPREL\tURL1\tSORT_KOD\n5\thttps://example.org/a.jpg\tX2\n"));
        Need(rows == "2|X2|5|https://example.org/a.jpg", rows);
        Need(PastedTable.Read(null, null).Count == 0 && PastedTable.Read("", " \n\t\n").Count == 0, "Empty");
        return Task.CompletedTask;
    }

    private static HarvestProduct Product(string code, string eprel, params string[] links) => ProductList.Add([], [new(1, code, eprel, links)])[0];

    private static Task Merge()
    {
        const string a = "https://example.org/a.jpg", b = "https://example.org/b.jpg";
        var list = ProductList.Add([], [new(1, "X", "5", [b]), new(2, "Y", "", [a]), new(3, "x", "5.0", [a, b])]);
        Need(list.Count == 2 && list[0].Links.SequenceEqual([b, a]) && list[0].Eprel == "5" && list[0].Rows.SequenceEqual([1, 3]), "Merged");
        list = ProductList.Add(list, [new(1, "X", "6", [])]);
        Need(list[0].NeedsChoice && list[0].Eprel == null && ProductList.Check(list[0], true).State == CheckState.NeedsChoice, "Conflict");
        var chosen = list[0] with { Choice = "6" };
        Need(!chosen.NeedsChoice && chosen.Eprel == "6" && (chosen with { Choice = "" }).Eprel == null && !(chosen with { Choice = "" }).NeedsChoice, "Choice");
        Need(ProductList.Add([chosen], [new(1, "X", "6", [])])[0].Eprel == "6" && ProductList.Add([chosen], [new(1, "X", "7", [])])[0].NeedsChoice, "Choice is kept until a new number comes");
        return Task.CompletedTask;
    }

    private static Task Checks()
    {
        const string site = "https://www.lg.com/cz/chladnicky/gbb61/", picture = "https://example.org/a.jpg", unknown = "https://example.org/produkt";
        foreach (var (product, detection, state) in new[]
        {
            (Product("A", "", site, picture), false, CheckState.Ready), (Product("A", "5"), false, CheckState.Ready), (Product("A", "x", site), false, CheckState.Warning),
            (Product("A", "", site, unknown), false, CheckState.Unsupported), (Product("A", "", site, unknown), true, CheckState.Warning), (Product("A", ""), true, CheckState.Skipped),
            (Product("A", "", "ftp://example.org/a.jpg"), true, CheckState.Skipped), (Product("A", "", site, "C:\\a.jpg"), true, CheckState.Warning), (Product("A", "", "https://u:p@example.org/a.jpg"), true, CheckState.Skipped)
        })
            Need(ProductList.Check(product, detection).State == state, string.Join(' ', product.Links) + " " + ProductList.Check(product, detection));
        Need(!ProductList.Check(Product("A", "5", unknown), false).Downloads, "Unsupported product is skipped whole");
        return Task.CompletedTask;
    }

    private static Task CopyBack()
    {
        var products = ProductList.Add([], [new(1, "007", "5", ["https://example.org/a.jpg"]), new(2, "8 \"x\"", "", ["https://example.org/b.jpg", "https://example.org/c.jpg"])]);
        string rows = Rows(PastedTable.Read(null, ProductList.Copy(products)));
        const string expected = "1|007|5|https://example.org/a.jpg\n2|8 \"x\"||https://example.org/b.jpg https://example.org/c.jpg";
        Need(rows == expected, rows);
        string html = ProductList.CopyHtml(ProductList.Add(products, [new(3, "Č<1>", "", ["https://example.org/?a=1&b=2"])]));
        rows = Rows(PastedTable.Read(html, null));
        Need(rows == expected + "\n3|Č<1>||https://example.org/?a=1&b=2", rows);
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(html);
        string Part(string from, string to) => System.Text.Encoding.UTF8.GetString(bytes[At(from)..At(to)]);
        int At(string name) => int.Parse(html[(html.IndexOf(name + ":", StringComparison.Ordinal) + name.Length + 1)..][..10], System.Globalization.CultureInfo.InvariantCulture);
        Need(Part("StartFragment", "EndFragment") is var table && table.StartsWith("<table>", StringComparison.Ordinal) && table.EndsWith("</table>", StringComparison.Ordinal) &&
            Part("StartHTML", "EndHTML") is var page && page.StartsWith("<html>", StringComparison.Ordinal) && page.EndsWith("</html>", StringComparison.Ordinal) && At("EndHTML") == bytes.Length, html);
        return Task.CompletedTask;
    }

    /// <summary>Stands for the image engine, which publishes files only on Windows.</summary>
    private sealed class Saver(Func<ImageDownloadRequest, (DownloadState State, string? Text)>? answer = null)
    {
        internal List<(string Folder, ImageDownloadRequest Request)> Requests { get; } = [];
        internal Func<ImageDownloadRequest, Task>? Before { get; init; }
        internal bool Paths { get; init; }

        internal async Task<IReadOnlyList<ImageDownloadResult>> SaveAsync(IReadOnlyList<ImageDownloadRequest> requests, string folder, ImageConversionOptions conversion, CancellationToken token)
        {
            var results = new List<ImageDownloadResult>();
            foreach (var request in requests)
            {
                if (Before != null) await Before(request);
                var (state, text) = token.IsCancellationRequested ? (DownloadState.Canceled, "BatchCanceled") : answer?.Invoke(request) ?? (DownloadState.Completed, null);
                lock (Requests) Requests.Add((folder, request));
                results.Add(new(request.Id, request.Identifiers, null, request.Role, request.GalleryOrdinal ?? 0, request.Url, state, null, null, null, null, Paths ? Path.Combine(folder, $"{request.Identifiers.Sku}_{request.Id}.jpg") : null, 1, default, new(), null, text));
            }
            return results;
        }

        internal string Names => string.Join(' ', Requests.Select(item => $"{item.Request.Identifiers.Sku}:{item.Request.GalleryOrdinal ?? 0}={item.Request.Url.Split('/')[^1]}").Order(StringComparer.Ordinal));
    }

    private static Task<HarvestResult> Run(Saver saver, Web web, IReadOnlyList<HarvestProduct> products, string? folder = null, CancellationToken token = default) =>
        new Harvest(new DocumentDownloader(GalleryReader.Network with { Retries = 0 }, web), saver.SaveAsync).RunAsync(products, folder ?? Path.GetTempPath(), null, token);

    private static async Task RunNames()
    {
        const string root = "https://example.org/";
        var products = ProductList.Add([], [new(1, "A 1", "", [root + "a.jpg", root + "b.jpg"]), new(2, "B", "", [root + "c.jpg"]), new(3, "C", "", [root + "d.jpg", root + "a.jpg"]), new(4, "D", "", [root + "e.jpg"])]);
        string? first = null;
        foreach (string slow in new[] { "a", "c", "e" })
        {
            var saver = new Saver { Before = request => request.Url.EndsWith(slow + ".jpg", StringComparison.Ordinal) ? Task.Delay(40) : Task.CompletedTask };
            var result = await Run(saver, new(_ => Text("")), products);
            Need(result.Products.Select(product => product.Code).SequenceEqual(["A 1", "B", "C", "D"]) && result.Products.All(product => product.State == ProductState.Done), "Order");
            Need((first ??= saver.Names) == saver.Names && saver.Names == "A_1:0=a.jpg A_1:1=b.jpg B:0=c.jpg C:0=d.jpg C:1=a.jpg D:0=e.jpg", saver.Names);
        }
        Need(Harvest.Folder("r", new(2026, 1, 2, 3, 4, 5)) == Path.Combine("r", "2026_01", "2026_01_02", "03-04-05"), "Folder");
    }

    private static async Task RunFirstFails()
    {
        var saver = new Saver();
        var result = (await Run(saver, new(_ => new(HttpStatusCode.NotFound)), [Product("A", "", "https://www.lg.com/cz/chladnicky/gbb61/", "https://example.org/b.jpg")])).Products[0];
        Need(saver.Names == "A:1=b.jpg" && result is { State: ProductState.Partial, MainMissing: true, Repeat: true } && result.Text == "1 obrázek · Chybí hlavní obrázek · stránka nenalezena (HTTP 404)", saver.Names + " " + result.Text);
        result = (await Run(new(_ => (DownloadState.NetworkError, "HTTP 403")), new(_ => Text("")), [Product("A", "", "https://example.org/b.jpg")])).Products[0];
        Need(result.State == ProductState.Failed && result.Text.Contains("web stahování odmítl", StringComparison.Ordinal), result.Text);
        result = (await Run(new(), new(_ => Text("")), [Product(new string('x', 600), "", "https://example.org/b.jpg")])).Products[0];
        Need(result.State == ProductState.Failed && result.Text.Contains("Název souboru", StringComparison.Ordinal), result.Text);
    }

    private static async Task RunSmaller()
    {
        var saver = new Saver(request => request.Url.Contains("_SZ2.", StringComparison.Ordinal) ? (DownloadState.FileError, "UnsupportedBitDepth: x") : (DownloadState.Completed, null));
        var web = new Web(_ => Text("<ul id='product-img-max'><li><img data-fullscreen='https://teka.b-cdn.net/a_SZ2.png'></li></ul>"));
        var result = (await Run(saver, web, [Product("T", "", "https://www.teka.com/cs-cz/produkt/neo_112040012/")])).Products[0];
        Need(result.State == ProductState.Done && saver.Names == "T:0=a_SZ1.png T:0=a_SZ2.png", saver.Names + " " + result.Text);
        Need(Liebherr.Smaller("https://assets-cdn.liebherr.com/versions/1/original/") == "https://assets-cdn.liebherr.com/versions/1/web/" && Liebherr.Smaller("https://assets-cdn.liebherr.com/versions/1/web/") == null, "Liebherr");
        saver = new();
        await Run(saver, new(_ => Text("<img src='/content/dam/czechia-cz-aemProductCatalog/product-images/1-A/1.png'>")), [Product("B", "", "https://www.beko.com/cz-cs/produkty/pracky/model", "https://example.org/b.jpg")]);
        var headers = saver.Requests.Select(item => item.Request.Headers).ToArray();
        Need(headers.Length == 2 && headers[0]?["Referer"] == "https://www.beko.com/" && headers[1] == null, "Only the Beko pictures get its headers");
    }

    private static async Task RunDocuments()
    {
        string folder = Directory.CreateTempSubdirectory("harvester-").FullName;
        try
        {
            byte[] pdf = "%PDF-1.7 x"u8.ToArray();
            var saver = new Saver();
            var web = new Web(uri => uri.AbsolutePath.Contains("/5/", StringComparison.Ordinal) ? new(HttpStatusCode.OK) { Content = new ByteArrayContent(pdf) } : Text("<html>"));
            var rows = ProductList.Add([], [new(1, "A/1", "5", []), new(2, "B", "6", []), new(3, "C", "7", ["https://example.org/c.jpg"]), new(4, "C", "8", [])]);
            var results = (await Run(saver, web, rows, folder)).Products;
            Need(results[0] is { State: ProductState.Done, Text: "štítek, infolist" } && File.ReadAllBytes(Path.Combine(folder, "infolisty", "A_1.pdf")).SequenceEqual(pdf), results[0].Text);
            Need(results[1] is { State: ProductState.Partial, Text: "štítek · infolist: EPREL nevrátil PDF" }, results[1].Text);
            Need(results[2] is { State: ProductState.Partial, Text: "1 obrázek · EPREL se nestáhl, řádky mají různá čísla" }, results[2].Text);
            Need(saver.Requests.Count(item => item.Folder == Path.Combine(folder, "el_stitky")) == 2 && Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Length == 1, "Files");
        }
        finally { Directory.Delete(folder, true); }
    }

    private static async Task RunDetected()
    {
        var saver = new Saver();
        var web = new Web(uri => uri.AbsolutePath == "/obrazek" ? new(HttpStatusCode.OK) { Content = new ByteArrayContent([1]) { Headers = { ContentType = new("image/jpeg") } } }
            : Text("<div class='product-gallery'><a href='/1.jpg'></a><a href='/2.jpg'></a></div>"));
        var results = (await Run(saver, web, [Product("A", "", "https://shop.example.com/p"), Product("B", "", "https://shop.example.com/obrazek")])).Products;
        var shops = (await Run(new Saver(), new Web(uri => Text(uri.Host == "ps.example.com" ? "<script type='text/x-magento-init'>{\"[data-gallery-role=gallery-placeholder]\":{\"mage/gallery/gallery\":{\"data\":[{\"full\":\"/l.jpg\"}]}}}</script>" :
            uri.Host == "www.philco.cz" ? "<div class='product-gallery'><a href='/1.jpg'></a><a href='/2.jpg'></a></div>" : "<a class='cbox-gal' href='https://cdn.myshoptet.com/usr/x/user/shop/big/a.jpg'></a>")),
            [Product("A", "", "https://shop.example.com/p"), Product("B", "", "https://ps.example.com/p"), Product("C", "", "https://www.philco.cz/pracka/pld-1")])).Products;
        Need(shops[0].Text == "1 obrázek · Shoptet" && shops[1].Text == "1 obrázek · Magento · nalezeno automaticky, zkontroluj" && shops[2].Text == "2 obrázky · Philco", string.Join('\n', shops.Select(shop => shop.Text)));
        Need(results[0] is { State: ProductState.Done, Text: "2 obrázky · nalezeno automaticky, zkontroluj" } && results[1].Text == "1 obrázek" && saver.Names == "A:0=1.jpg A:1=2.jpg B:0=obrazek", results[0].Text + " " + saver.Names);
    }

    private static Task RunCopies()
    {
        if (!OperatingSystem.IsWindows()) { Console.WriteLine("  přeskočeno, obrazový engine běží jen na Windows"); return Task.CompletedTask; }
        RadimHub.ImageProcessing.ImageRuntime.EnsureInitialized();
        string folder = Directory.CreateTempSubdirectory("harvester-").FullName;
        try
        {
            // Shot B differs from A only by the light in a drawer, C is another product photo.
            string[] files = [Shot(0, "A", 580), Shot(1, "B", 1000), Shot(2, "A", 1000), Shot(3, "C", 1000), Shot(4, "B", 580), Shot(5, "D", 1000), Shot(6, "D", 1000)];
            byte[] a = File.ReadAllBytes(files[2]), b = File.ReadAllBytes(files[1]), c = File.ReadAllBytes(files[3]), d = File.ReadAllBytes(files[5]);
            Need(SamePictures.Remove(files) == 3, "Count " + Directory.GetFiles(folder).Length);
            Need(Directory.GetFiles(folder).Order().SequenceEqual(files[..4]), "Names");
            Need(new[] { a, b, c, d }.Zip(files).All(pair => File.ReadAllBytes(pair.Second).SequenceEqual(pair.First)), "Order and the larger versions");
            Need(SamePictures.Remove(files[..4]) == 0, "Variants of one size stay");
            // A web that repeats its shots: the same one saved again goes away, a different one of the same size stays.
            File.Delete(files[1]);
            using (var image = new MagickImage(files[0]) { Quality = 60 }) image.Write(files[1], MagickFormat.Jpeg);
            Need(SamePictures.Remove(files[..4], anySize: true) == 1 && Directory.GetFiles(folder).Length == 3, "Repeated shot");
            File.WriteAllText(files[0], "damaged");
            Need(SamePictures.Remove(files[..3]) == 0, "Unreadable file stays");
        }
        finally { Directory.Delete(folder, true); }
        return Task.CompletedTask;

        string Shot(int number, string kind, uint side)
        {
            using var image = new MagickImage(MagickColors.White, 1000, 1000);
            var draw = new Drawables().FillColor(kind == "D" ? MagickColors.SteelBlue : MagickColors.DimGray).Rectangle(5, 5, kind == "C" ? 700 : 995, 995)
                .FillColor(MagickColors.Silver).Rectangle(100, 80, 600, 420).Ellipse(500, 700, 180, 180, 0, 360)
                .FillColor(kind == "B" ? MagickColors.LightSkyBlue : MagickColors.LightYellow).Rectangle(300, 640, 640, 760);
            draw.Draw(image);
            image.Resize(side, side);
            image.Quality = side == 1000 ? 90u : 75u;
            string path = Path.Combine(folder, $"P_{number}.jpg");
            image.Write(path, MagickFormat.Jpeg);
            return path;
        }
    }

    private static async Task RunDiscontinued()
    {
        foreach (var (link, text) in new[] { ("https://www.samsung.com/cz/refrigerators/all-refrigerators/", "už na webu není"), ("https://www.samsung.com/cz/a/b/c/", "galerie se nenašla") })
        {
            var result = (await Run(new(), new(_ => Text($"<link rel='canonical' href='{link}'>")), [Product("A", "", "https://www.samsung.com/cz/a/b/c/")])).Products[0];
            Need(result.State == ProductState.Failed && result.Text.Contains(text, StringComparison.Ordinal), result.Text);
        }
    }

    private static async Task RunSiteCheck()
    {
        Need(Harvest.Checked.Count == Sites.All.Count + 5 && Harvest.Checked.All(name => Harvest.SamplesOf(name, null).Any()), "Every web has a sample");
        const string own = "https://www.eta.cz/vlastni/p1/";
        var saver = new Saver(request => request.Url.Contains("bsh-group", StringComparison.Ordinal) ? (DownloadState.NetworkError, "HTTP 403") : (DownloadState.Completed, null));
        var web = new Web(uri => uri.Host switch
        {
            "www.bosch-home.com" or "www.siemens-home.bsh-group.com" => Text("""<script type="application/ld+json">{"@type":"Product","image":["https://media3.bsh-group.com/a.jpg","https://media3.bsh-group.com/b.jpg"]}</script>"""),
            "www.eta.cz" => uri.AbsolutePath == "/vlastni/p1/" ? new(HttpStatusCode.NotFound) : Text("<dialog id='popup-photo-gallery'><img src='/image/product/800x800/1.jpg'></dialog>"),
            "www.lg.com" => new(HttpStatusCode.Forbidden), "www.teka.com" => Text("<p>nový web</p>"), "eprel.ec.europa.eu" => new(HttpStatusCode.OK) { Content = new ByteArrayContent("%PDF-1.7"u8.ToArray()) },
            "www.bissell.cz" => Text("<div class='product-gallery'><a href='/1.jpg'></a><a href='/2.jpg'></a></div>"),
            "shop.remoska.eu" => Text("<a class='cbox-gal' href='https://cdn.myshoptet.com/usr/x/user/shop/big/a.jpg'></a>"),
            "cleanit.cz" or "amazfit.cz" => Text("<a class='cbox-gal' href='https://cdn.myshoptet.com/usr/x/user/shop/big/a.jpg'></a>"),
            "www.domo-elektro.cz" or "www.krbylevne.cz" => Text("<p>nový vzhled</p>"),
            _ => new(HttpStatusCode.NotFound)
        });
        var harvest = new Harvest(new DocumentDownloader(GalleryReader.Network with { Retries = 0 }, web), saver.SaveAsync);
        var results = (await harvest.CheckSitesAsync(new Dictionary<string, string> { ["ETA"] = own })).ToDictionary(result => result.Name);
        string all = string.Join('\n', results.Values);
        Need(results.Count == Harvest.Checked.Count && results["EPREL"].State == SiteState.Works && results["ETA"] is { State: SiteState.Works } eta && eta.Sample != own, all);
        Need(results["Bosch / Siemens"] is { State: SiteState.Unreachable } bosch && bosch.Text.Contains("obrázek nejde stáhnout", StringComparison.Ordinal), all);
        Need(results["LG"] is { State: SiteState.Unreachable } lg && lg.Text.Contains("HTTP 403", StringComparison.Ordinal) && results["Teka"].State == SiteState.Changed && results["Mora"].State == SiteState.NoSample, all);
        Need(results["Shoptet"] is { State: SiteState.Works } shoptet && shoptet.Sample.Contains("remoska", StringComparison.Ordinal) && results["WooCommerce"] is { State: SiteState.NoSample } moved &&
            moved.Text.Contains("na platformě Shoptet", StringComparison.Ordinal) && results["Upgates"].State == SiteState.Changed, all);
        Need(saver.Requests.All(item => !Directory.Exists(item.Folder)), "The temporary folder stayed");
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        try { await harvest.CheckSitesAsync(new Dictionary<string, string>(), null, stop.Token); Need(false, "Not canceled"); }
        catch (OperationCanceledException) { }
    }

    private static Task RunLearn()
    {
        const string eta = "https://www.eta.cz/a/p1/", lg = "https://www.lg.com/cz/chladnicky/gbb61/";
        var product = ProductList.Add([], [new(1, "A", "5", [eta, lg, "https://example.org/x"])])[0];
        var result = new ProductResult("A", ProductState.Partial, "", [new(eta, 3, 3, false, null), new(lg, 1, 2, false, "x"), new("https://example.org/x", 2, 2, true, null), new("https://obchod.example/p", 2, 2, false, null) { Source = "Upgates" }, new("https://jiny.example/p", 2, 2, true, null) { Source = "Magento" }], false) { Label = "", Sheet = "" };
        var samples = Harvest.Learn(new Dictionary<string, string> { ["LG"] = "staré", ["ETA"] = "staré" }, [(product, result), (product, result with { Links = [], Sheet = "chyba" })]);
        Need(samples.Count == 4 && samples["Upgates"] == "https://obchod.example/p" && samples["ETA"] == eta && samples["LG"] == "staré" && samples["EPREL"] == "5", string.Join(' ', samples));
        return Task.CompletedTask;
    }

    private static async Task RunCanceled()
    {
        using var stop = new CancellationTokenSource();
        var saver = new Saver { Before = request => request.Url.EndsWith("a.jpg", StringComparison.Ordinal) ? stop.CancelAsync() : Task.Delay(Timeout.Infinite, stop.Token).ContinueWith(_ => { }, TaskScheduler.Default) };
        var products = Enumerable.Range(0, 8).Select(index => Product("P" + index, "", $"https://example.org/{(char)('a' + index)}.jpg")).ToArray();
        var results = (await Run(saver, new(_ => Text("")), products, null, stop.Token)).Products;
        Need(results.Count == 8 && results.All(product => product is { State: ProductState.Canceled, Repeat: true, MainMissing: _ }) && saver.Requests.Count is >= 1 and <= 3, string.Join(' ', results.Select(product => product.State)) + saver.Requests.Count);
    }
}
