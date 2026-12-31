using System.Net;
using System.Text;
using RadimHub.Harvester;
using RadimHub.ImageDownloading;

internal static partial class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args is ["--zkouska", ..]) return await Trial(args.Length > 1 ? args[1] : Path.Combine("artifacts", "harvester-zkouska"), args.Length > 2 ? args[2] : null);
        if (args is ["--vyrobci", ..]) return await MakerTrial(args.Length > 1 ? args[1] : Path.Combine("artifacts", "harvester-vyrobci"), args.Length > 2 ? args[2] : null);
        if (args is ["--odmitnute", ..]) return await RefusedTrial(args.Length > 1 ? args[1] : Path.Combine("artifacts", "harvester-odmitnute"), args.Length > 2 ? args[2] : null);
        int failures = 0;
        foreach (var (name, test) in new (string, Func<Task>)[]
        {
            ("Adresy: produkty se poznají, seznamy a cizí weby ne", Routes), ("Bosch, Siemens: údaje o produktu", BshPage), ("Samsung: jen galerie bez náhledů", SamsungPage),
            ("LG: velké obrázky", LgPage), ("Whirlpool a Indesit: originály bez doporučených", ThronPages), ("Gorenje: stránka, potom data", GorenjeBoth),
            ("Hisense: data, největší velikost, jen správný produkt", HisenseBoth), ("Haier, Hoover: bez rozměru", HaierPage), ("Liebherr: originály", LiebherrPage),
            ("Amica, Mora, Lord, Teka, ETA", SmallBrands), ("Beko: originály a hlavičky", BekoPage), ("Detekce: platformy", DetectPlatforms),
            ("Detekce: galerie bez souvisejících produktů", DetectLinked), ("EPREL: čísla a adresy", EprelNumbers), ("Čtení stránky: chyba, http, neznámý web", Reading),
            ("Detekce: zobrazené obrázky v největší velikosti", DetectShown), ("Hlavičky: přihlašovací se odmítnou", PrivateHeaders), ("Vložení: skryté odkazy, nuly, slepené adresy", PasteHtml),
            ("Vložení: prostý text, uvozovky, bez záhlaví", PasteText), ("Seznam: spojení řádků a různá čísla EPREL", Merge), ("Kontrola: stavy a nepodporované weby", Checks),
            ("Seznam: kopie se dá znovu vložit", CopyBack), ("Stažení: názvy podle tabulky při různé rychlosti", RunNames), ("Stažení: neúspěšný první odkaz a důvody", RunFirstFails),
            ("Stažení: menší verze a hlavičky obrázků", RunSmaller), ("Stažení: dokumenty EPREL", RunDocuments), ("Stažení: detekce je označená", RunDetected), ("Stažení: stejný záběr ve dvou velikostech zůstane jednou", RunCopies), ("Stažení: vyřazený produkt", RunDiscontinued), ("Kontrola webů: každý web, náhradní ukázky a příčiny", RunSiteCheck), ("Kontrola webů: ukázky z vlastních stažení", RunLearn),
            ("Stažení: zrušení", RunCanceled), ("Zkouška výrobců: seznam a produkty z výpisu", MakerLists)
        })
        {
            try { await test(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error); }
        }
        return failures == 0 ? 0 : 1;
    }

    private static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Same(IReadOnlyList<string> actual, params string[] expected) =>
        Need(actual.SequenceEqual(expected), "Expected\n  " + string.Join("\n  ", expected) + "\nactual\n  " + string.Join("\n  ", actual));
    private static IReadOnlyList<string> Page(string address, string html)
    {
        var uri = new Uri(address);
        return (Sites.Find(uri) ?? throw new InvalidOperationException("No rule for " + address)).ReadPage(uri, html);
    }

    private static Task Routes()
    {
        foreach (var (address, name) in new[]
        {
            ("https://www.bosch-home.com/cz/cs/mkt-product/trouby/CSG7384B2", "Bosch / Siemens"), ("https://www.siemens-home.bsh-group.com/cz/cs/mkt-product/SN87TX02CE", "Bosch / Siemens"),
            ("https://www.samsung.com/cz/tvs/oled/model/", "Samsung"), ("https://www.lg.com/cz/chladnicky/gbb61mcgcn1/", "LG"), ("https://cz.gorenje.com/spotrebice/a/b/p/0001", "Gorenje"),
            ("https://cz.hisense.com/produkty/a/b/p/0001", "Hisense"), ("https://www.hoover-home.com/cs_CZ/pracky/31020034/h5/", "Haier / Hoover"), ("https://www.mora.cz/vtz-523-mx/", "Mora"),
            ("https://www.lord.eu/eshop/p/lord-c8/", "Lord"), ("https://www.beko.com/cz-cs/produkty/pracky/model", "Beko"),
            ("https://www.bosch-home.com/cz/cs/mkt-category/trouby", null), ("https://www.lg.com/cz/tv-a-soundbars/nanocell/", null), ("https://www.samsung.com/cz/refrigerators/all-refrigerators/", null), ("https://it.hisense.com/prodotti/tv/a/p/1", null),
            ("https://www.mora.cz/vestavne-trouby-samostatne/", null), ("https://lg.com.example.org/cz/chladnicky/gbb61/", null), ("https://example.org/produkt", null), ("ftp://www.lg.com/cz/a/b1", null)
        })
            Need(Sites.Find(new(address))?.Name == name, address + " -> " + Sites.Find(new(address))?.Name);
        return Task.CompletedTask;
    }

    private static Task BshPage()
    {
        Same(Page("https://www.bosch-home.com/cz/cs/mkt-product/x", """
            <script type="application/ld+json">{broken</script>
            <script type="application/ld+json">{"@graph":[{"@type":"Product","image":["https://media3.bsh-group.com/a.jpg","https://media3.bsh-group.com/b.png#x",
              "https://media3.bsh-group.com/a.jpg","https://example.org/c.jpg"]}]}</script>
            """), "https://media3.bsh-group.com/a.jpg", "https://media3.bsh-group.com/b.png");
        return Task.CompletedTask;
    }

    private static Task SamsungPage()
    {
        const string root = "//images.samsung.com/is/image/samsung/p6pim/cz/rb1/gallery/";
        Same(Page("https://www.samsung.com/cz/a/b/c/", $"<img src='{root}front?$650_519_PNG$'><img src='{root}cz-thumb-1?$a$'><img src='{root}side?$1300$'>" +
            $"<img src='{root}front?$1300$'><img src='//images.samsung.com/is/image/samsung/assets/banner'>"), "https:" + root + "front", "https:" + root + "side");
        return Task.CompletedTask;
    }

    private static Task LgPage()
    {
        Same(Page("https://www.lg.com/cz/chladnicky/gbb61/", """
            <div class="c-gallery__item x" data-large-d="/content/dam/a/01.jpg/jcr:content/renditions/thum-1600.jpeg"></div>
            <div class="c-gallery__item" data-large-m="https://www.lg.com/content/dam/a/02.jpg?w=1"></div>
            <div class="other" data-large-d="/content/dam/a/03.jpg"></div>
            """), "https://www.lg.com/content/dam/a/01.jpg", "https://www.lg.com/content/dam/a/02.jpg");
        return Task.CompletedTask;
    }

    private static Task ThronPages()
    {
        const string root = "https://digitalassets-cdn.thron.com/delivery/public/thumbnail/digitalassets/pi-1a/kq/std/";
        Same(Page("https://www.whirlpool.cz/w/susicka/859991721780", $"<img src='{root}0x0/before.jpg'><div class='m-slider m-slider--gallery-content'><div><img data-src='{root}800x800/a.jpg' src='x.gif'>" +
            $"</div><img src='{root}800x800/b.jpg?q=1'></div><div class='m-gallery__selector'><img src='{root}80x80/c.jpg'></div>"), root + "original/a.jpg", root + "original/b.jpg");
        Same(Page("https://www.indesit.cz/i/pracka/f173842", $"<div class='m-details-gallery__main-slider'><div><img data-src='{root}800x800/a.jpg'></div></div><img src='{root}80x80/other.jpg'>"), root + "original/a.jpg");
        return Task.CompletedTask;
    }

    private const string GorenjeProduct = "https://cz.gorenje.com/spotrebice/a/b/p/000123";
    private static async Task GorenjeBoth()
    {
        Same(Page(GorenjeProduct, """
            <div class="product-gallery-popup"><div><a class="product-gallery-popup__thumb" data-category="pgp-change-image" data-action="https://gor.hgecdn.net/medias/a.png?context=xyz"></a>
            <a class="product-gallery-popup__thumb" data-category="video" data-action="https://gor.hgecdn.net/medias/v.png"></a></div></div>
            <a class="product-gallery-popup__thumb" data-category="pgp-change-image" data-action="https://gor.hgecdn.net/medias/other.png"></a>
            """), "https://gor.hgecdn.net/medias/a.png?context=xyz");
        using var web = new Web(uri => uri.Host == "cz.gorenje.com" ? new(HttpStatusCode.Forbidden) : Json("""
            {"code":"000123","images":[{"imageType":"GALLERY","galleryIndex":1,"url":"https://c.hgecdn.net/export/b_1200x1200.jpg"},{"imageType":"GALLERY","galleryIndex":0,"url":"https://c.hgecdn.net/export/a_1200x1200.jpg"},
            {"imageType":"GALLERY","galleryIndex":0,"url":"https://c.hgecdn.net/export/a_96x96.jpg"},{"imageType":"PRIMARY","galleryIndex":0,"url":"https://c.hgecdn.net/export/p_1200x1200.jpg"}]}
            """));
        var result = await Reader(web).ReadAsync(new(GorenjeProduct));
        Same(result.Images, "https://c.hgecdn.net/export/a_1200x1200.jpg", "https://c.hgecdn.net/export/b_1200x1200.jpg");
        Need(result.Method == "data produktu" && web.Requests[1].Contains("gorenje-cz/products/000123?", StringComparison.Ordinal), string.Join(" ", web.Requests));
    }

    private static async Task HisenseBoth()
    {
        const string product = "https://cz.hisense.com/produkty/a/b/p/000123", media = "https://c.hgecdn.net/export/";
        string answer = "";
        using var web = new Web(uri => uri.Host == "cz.hisense.com" ? Text($"<cx-product-images><img src='{media}a_96x96.jpg' srcset='{media}a_1200x1200.jpg 2x'></cx-product-images><img src='{media}other_1200x1200.jpg'>") : Json(answer));
        answer = "{\"code\":\"000123\",\"images\":[" + string.Join(',', new[] { (1, "b_1200x1200"), (0, "a_300x300"), (0, "a_1200x1200"), (0, "a_96x96") }
            .Select(item => $"{{\"imageType\":\"GALLERY\",\"galleryIndex\":{item.Item1},\"url\":\"{media}{item.Item2}.jpg\"}}")) + "]}";
        Same((await Reader(web).ReadAsync(new(product))).Images, media + "a_1200x1200.jpg", media + "b_1200x1200.jpg");
        answer = answer.Replace("000123", "000999");
        var other = await Reader(web).ReadAsync(new(product));
        Same(other.Images, media + "a_1200x1200.jpg");
        Need(other.Method == "stránka", other.Method);
    }

    private static Task HaierPage()
    {
        Same(Page("https://www.haier-europe.com/cs_CZ/products/34901663-hbw7519c", """
            <img src="/cdn/shop/files/logo.png"><img class="product-media__image" src="//www.haier-europe.com/cdn/shop/files/a.jpg?v=1&amp;width=600">
            <div class="rd-pd-gallery__main"><img alt="34901663 - #2" src="/cdn/shop/files/b.jpg?v=2&amp;height=70&amp;crop=center"><img alt="999 - #1" src="/cdn/shop/files/other.jpg"></div>
            """), "https://www.haier-europe.com/cdn/shop/files/a.jpg?v=1", "https://www.haier-europe.com/cdn/shop/files/b.jpg?v=2");
        return Task.CompletedTask;
    }

    private static Task LiebherrPage()
    {
        const string id = "0a1b2c3d-0000-4000-8000-123456789abc", other = "0a1b2c3d-0000-4000-8000-123456789abd";
        Same(Page("https://www.liebherr.com/cs-cz/p/rbsdc-525i-3066483", $$$"""
            <script id="__NEXT_DATA__" type="application/json">{"props":{"pageProps":{"pageModel":{"components":{"additionalContent":[{"product":{"assetGroups":[
            {"groupTypeId":"product_gallery","assets":[{"mimeTypeDisplayName":"JPG","url":"https://assets-cdn.liebherr.com/versions/{{{id}}}/web/"},{"mimeTypeDisplayName":"MP4","url":"https://assets-cdn.liebherr.com/versions/{{{other}}}/web/"}]},
            {"groupTypeId":"manuals","assets":[{"mimeTypeDisplayName":"JPG","url":"https://assets-cdn.liebherr.com/versions/{{{other}}}/web/"}]}]}}] } } } } }</script>
            """), $"https://assets-cdn.liebherr.com/versions/{id}/original/");
        return Task.CompletedTask;
    }

    private static Task SmallBrands()
    {
        Same(Page("https://amica-group.cz/kombinovany-sporak-shm-51071-w", """
            <script type="text/x-magento-init">{"[data-gallery-role=gallery-placeholder]":{"mage/gallery/gallery":{"data":[{"type":"image","img":"https://amica-group.cz/media/catalog/product/s.jpg","full":"https://amica-group.cz/media/catalog/product/a.jpg"},
            {"type":"video","full":"https://amica-group.cz/media/catalog/product/v.jpg"}]}}}</script>
            """), "https://amica-group.cz/media/catalog/product/a.jpg");
        Same(Page("https://www.mora.cz/vtz-523-mx/", "<div class='product-gallery'><a class='glightbox' href='/data/foto/a.jpg'></a></div><a class='glightbox' href='/data/foto/b.jpg'></a>"), "https://www.mora.cz/data/foto/a.jpg");
        Same(Page("https://www.lord.eu/eshop/p/lord-c8/", "<div class=\"product-detail-gallery\"><a href='/media/cache/big/uploads/products/gallery/a.jpg'></a><img src='/uploads/products/gallery/a.jpg'>" +
            "</div><div class=\"product-detail__info\"><img src='/uploads/products/gallery/other.jpg'></div>"), "https://www.lord.eu/uploads/products/gallery/a.jpg");
        Same(Page("https://www.teka.com/cs-cz/produkt/neo_112040012/", "<ul id='product-img-max'><li><img data-fullscreen='https://teka.b-cdn.net/a.png' src='s.png'></li></ul><img data-fullscreen='https://teka.b-cdn.net/b.png'>"), "https://teka.b-cdn.net/a.png");
        Same(Page("https://www.eta.cz/gril/p961331/", "<img src='/image/product/80x80/1.jpg'><dialog id='popup-photo-gallery'><img src='/image/product/1200x1200/1.jpg'><img src='/image/icon/1.svg'></dialog>"), "https://www.eta.cz/image/product/1200x1200/1.jpg");
        return Task.CompletedTask;
    }

    private static async Task BekoPage()
    {
        const string root = "https://www.beko.com/content/dam/czechia-cz-aemProductCatalog/product-images/1-A/";
        using var web = new Web(_ => Text($"<img src='{root}1.png/jcr:content/renditions/cq5dam.web.png'><script>{{\"u\":\"{root.Replace("/", "\\/")}2.png\"}}</script><img src='/content/dam/other/3.png'>"));
        var result = await Reader(web).ReadAsync(new("https://www.beko.com/be-nl/produkten/koel/model"));
        Same(result.Images, root + "1.png/jcr%3Acontent/renditions/original", root + "2.png/jcr%3Acontent/renditions/original");
        Need(web.Requests[0] == "https://www.beko.com/be-nl/producten/koel/model" && web.Headers[0].Contains("Sec-Fetch-Mode: navigate", StringComparison.Ordinal) &&
            web.Headers[0].Contains("Chrome/", StringComparison.Ordinal) && web.Headers[0].Contains("Accept-Language: cs-CZ", StringComparison.Ordinal), web.Headers[0]);
    }

    private static Task MakerLists()
    {
        using var list = new StreamReader(typeof(Program).Assembly.GetManifestResourceStream("vyrobci.txt")!);
        var samples = MakerSamples(list.ReadToEnd());
        Need(samples.Select(sample => sample.Group).Distinct().Count() == 4 && samples.All(sample => sample.Name.Length > 0 && new Uri(sample.Address).Scheme == "https"), "The list is not readable.");
        Need(samples.Select(sample => sample.Address).Distinct().Count() == samples.Count, "An address is in the list twice.");
        Need(samples.Where(sample => sample.Group == "Platformy").GroupBy(sample => sample.Name).All(shops => shops.Count() == 3), "Every platform needs three shops.");
        var links = ProductLinks(new("https://shop.example.com/vysavace/"), "<nav><a href='/menu'><img></a></nav><a href='/'><img></a><a href='/vysavace/'><img></a><a href='https://jinde.example.org/x'><img></a>" +
            "<a href='/akce'><img></a><a href='/obrazek.jpg'><img></a><a href='/text'>text</a><a href='/produkt/lampa#foto'><img></a><a href='/produkt/lampa'><img></a>").Select(link => link.AbsoluteUri).ToArray();
        Same(links, "https://shop.example.com/produkt/lampa", "https://shop.example.com/akce");
        Need(LooksLikeProduct("<script type='application/ld+json'>{\"@type\": \"Product\"}</script>") && !LooksLikeProduct("<h1>Vysavače</h1>"), "A product page is not recognized.");
        return Task.CompletedTask;
    }

    private static async Task DetectPlatforms()
    {
        var page = new Uri("https://shop.example.com/produkt");
        void Found(string html, string method, params string[] images)
        {
            var found = GalleryDetection.FromPage(page, html);
            Same(found.Images, images);
            Need(found.Method == method, found.Method);
        }
        Found("<a class='p-main-image' href='https://cdn.myshoptet.com/usr/x/user/shop/big/a.jpg'></a><a class='cbox-gal' href='https://cdn.myshoptet.com/usr/x/user/shop/big/a.jpg?1'></a>" +
            "<a class='cbox-gal' href='https://cdn.myshoptet.com/usr/x/user/shop/big/b.jpg'></a>", "Shoptet",
            "https://cdn.myshoptet.com/usr/x/user/shop/orig/a.jpg", "https://cdn.myshoptet.com/usr/x/user/shop/orig/b.jpg");
        Found("<div class='woocommerce-product-gallery__image'><a href='/a.jpg'><img src='s.jpg' data-large_image='/a.jpg'></a></div>", "WooCommerce", "https://shop.example.com/a.jpg");
        Found("<div class='product-images'><img data-image-large-src='/l.jpg'></div>", "PrestaShop", "https://shop.example.com/l.jpg");
        Found("<script type='application/ld+json'>{\"@type\":\"Product\",\"image\":\"/one\"}</script>", "údaje o produktu", "https://shop.example.com/one");
        Found("<meta property='og:type' content='product'><meta property='og:image' content='/main.jpg'>", "jen hlavní obrázek", "https://shop.example.com/main.jpg");
        Found("<meta property='og:image' content='/logo.jpg'>", "nenalezeno");
        using var web = new Web(uri => uri.AbsolutePath.EndsWith(".js", StringComparison.Ordinal) ? Json("{\"images\":[\"//cdn.shopify.com/s/files/a.jpg?v=1\",\"//cdn.shopify.com/s/files/b.jpg?v=1\"]}") : Text("<img src='//cdn.shopify.com/s/x.png'>"));
        var shopify = await Reader(web).DetectAsync(new("https://shop.example.com/collections/vse/products/lampa?variant=1"));
        Same(shopify.Images, "https://cdn.shopify.com/s/files/a.jpg?v=1", "https://cdn.shopify.com/s/files/b.jpg?v=1");
        Need(web.Requests[1] == "https://shop.example.com/products/lampa.js", web.Requests[1]);
    }

    private static Task DetectLinked()
    {
        Same(GalleryDetection.FromPage(new("https://shop.example.com/p"), """
            <script type="application/ld+json">{"@type":"Product","image":"/main.jpg"}</script><header class="gallery"><a href="/h1.jpg"></a><a href="/h2.jpg"></a><a href="/h3.jpg"></a><a href="/h4.jpg"></a></header>
            <div class="product-gallery"><div class="slider"><a href="/main.jpg"></a></div><a href="/2.jpg"></a><a href="/3.jpg"></a><a href="/navod.pdf"></a></div>
            <div class="related-products"><div class="slider"><a href="/x1.jpg"></a><a href="/x2.jpg"></a><a href="/x3.jpg"></a><a href="/x4.jpg"></a></div></div>
            """).Images, "https://shop.example.com/main.jpg", "https://shop.example.com/2.jpg", "https://shop.example.com/3.jpg");
        return Task.CompletedTask;
    }

    private static Task EprelNumbers()
    {
        foreach (var (raw, number) in new[] { ("1558673", "1558673"), (" 1558673.0 ", "1558673"), ("1558673,00", "1558673"), ("", ""), (null, ""), ("EPREL 12A", null), ("0", null), ("12.5", null), ("-5", null) })
            Need(Eprel.Number(raw) == number, raw + " -> " + Eprel.Number(raw));
        Need(Eprel.LabelAddress("5") == "https://eprel.ec.europa.eu/api/product/5/labels?format=PNG" && Eprel.SheetAddress("5").EndsWith("/5/fiches?language=CS", StringComparison.Ordinal) &&
            Eprel.IsPdf("%PDF-1.7"u8) && !Eprel.IsPdf("<html>"u8), "Addresses");
        return Task.CompletedTask;
    }

    private static async Task Reading()
    {
        using var web = new Web(uri => uri.Host == "www.lg.com" ? new(HttpStatusCode.NotFound) : Text("nic"));
        var missing = await Reader(web).ReadAsync(new("http://www.lg.com/cz/chladnicky/gbb61/?a=1#galerie"));
        Need(!missing.Succeeded && missing.Error!.Contains("HTTP 404", StringComparison.Ordinal) && web.Requests[0] == "https://www.lg.com/cz/chladnicky/gbb61/?a=1", missing.Error + " " + web.Requests[0]);
        Need((await Reader(web).ReadAsync(new("https://www.mora.cz/vtz-523-mx/"))).Error == "Stránka: galerie se nenašla", "Empty page");
        Need((await Reader(web).ReadAsync(new("https://example.org/p"))).Error == "Web zatím není podporovaný" && web.Requests.Count == 2, "Unknown web must not be requested");
        using var local = new DocumentDownloader(GalleryReader.Network, web);
        Need((await local.DownloadAsync(new("https://127.0.0.1/x"))).State == DownloadState.RejectedUrl, "Local address");
        using var big = new DocumentDownloader(GalleryReader.Network, new Web(_ => Text(new string('x', 2000))));
        Need((await big.DownloadAsync(new("https://example.org/x", 1000))).State == DownloadState.LimitExceeded, "Limit");
        using var czech = new DocumentDownloader(GalleryReader.Network, new Web(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent([0x9E]) { Headers = { ContentType = new("text/html") { CharSet = "windows-1250" } } } }));
        Need((await czech.DownloadAsync(new("https://example.org/x"))).Text() == "ž", "Charset");
    }

    private static GalleryReader Reader(Web web) => new(new DocumentDownloader(GalleryReader.Network with { Retries = 0 }, web));
    private static HttpResponseMessage Text(string html) => new(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, "text/html") };
    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class Web(Func<Uri, HttpResponseMessage> answer) : HttpMessageHandler
    {
        internal List<string> Requests { get; } = [];
        internal List<string> Headers { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);
            Headers.Add(request.Headers.ToString());
            return Task.FromResult(answer(request.RequestUri));
        }
    }
}
