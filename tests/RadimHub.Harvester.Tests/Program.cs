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
            ("Electrolux, AEG: vlastní jméno a galerie", ElectroluxPage), ("Odmítnutý web: druhý pokus vlastním jménem", OwnNameRetry), ("Detekce: Upgates", DetectUpgates), ("Detekce: Eshop-rychle a Webareal", DetectWebareal), ("Detekce: OpenCart a starší PrestaShop", DetectOpenCart),
            ("Detekce: PrestaShop bez opakování", DetectPrestaShop), ("Detekce: Webnode, nový i starší", DetectWebnode), ("Detekce: Shopify ze stránky", DetectShopifyPage), ("Miele: vlastní jméno", MielePage), ("Prohlížeč: jen po odmítnutí nebo bez galerie", BrowserFallback), ("Prohlížeč: pravidlo značky", BrowserBrand), ("Prohlížeč: důvody a výsledek", BrowserReasons), ("Smeg: přesměrování s mezerou, nejasné adresy se odmítnou", SpaceRedirect),
            ("Detekce: ověřené platformy", DetectVerified), ("Detekce: náhledy vedle odkazů na plné obrázky", DetectPreviews), ("Detekce: velikosti ve složkách a dotazu", DetectSizes),
            ("Detekce: galerie bez souvisejících produktů", DetectLinked), ("EPREL: čísla a adresy", EprelNumbers), ("Čtení stránky: chyba, http, neznámý web", Reading),
            ("Detekce: zobrazené obrázky v největší velikosti", DetectShown), ("Hlavičky: přihlašovací se odmítnou", PrivateHeaders), ("Vložení: skryté odkazy, nuly, slepené adresy", PasteHtml),
            ("Vložení: prostý text, uvozovky, bez záhlaví", PasteText), ("Seznam: spojení řádků a různá čísla EPREL", Merge), ("Kontrola: stavy a nepodporované weby", Checks),
            ("Seznam: kopie se dá znovu vložit", CopyBack), ("Stažení: názvy podle tabulky při různé rychlosti", RunNames), ("Stažení: neúspěšný první odkaz a důvody", RunFirstFails),
            ("Stažení: menší verze a hlavičky obrázků", RunSmaller), ("Stažení: dokumenty EPREL", RunDocuments), ("Stažení: detekce je označená", RunDetected), ("Stažení: stejný záběr ve dvou velikostech zůstane jednou", RunCopies), ("Stažení: vyřazený produkt", RunDiscontinued), ("Kontrola webů: každý web, náhradní ukázky a příčiny", RunSiteCheck), ("Kontrola webů: ukázky z vlastních stažení", RunLearn),
            ("Stažení: zrušení", RunCanceled), ("Zkouška výrobců: seznam a produkty z výpisu", MakerLists)
        }.Concat(Appliances).Concat(Picks))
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
            ("https://www.philco.cz/vrchem-plnena-pracka/pld-127-d-qtl", "Philco"), ("https://www.my-concept.cz/vestavna-trouba-etv6060_d139077.html", "Concept"),
            ("https://klugepolska.pl/produkty/kluge-kcw3602b/", "Kluge"), ("https://www.guzzanti.cz/vinoteky/volne-stojici-vinoteky/1006-vinoteka-guzzanti-gz-12b", "Guzzanti"),
            ("https://www.philco.cz/vrchem-plnena-pracka", null), ("https://klugepolska.pl/produkty/", null), ("https://www.my-concept.cz/vestavne-trouby", null), ("https://www.guzzanti.cz/vinoteky", null),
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
        Need(samples.Where(sample => sample.Group == "Platformy").GroupBy(sample => sample.Name).All(shops => shops.Count() >= 3), "Every platform needs three samples.");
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

    private static async Task ElectroluxPage()
    {
        const string page = "https://www.aeg.cz/laundry/laundry/washer-dryers/free-standing-washer-dryer/lwr96944bc/", root = "https://www.aeg.cz/services/eml/transform/";
        using var web = new Web(_ => Text("<script type='application/ld+json'>{\"@type\":\"Product\",\"image\":[\"/services/eml/transform/WS_PN/1/a-tif?width=56\",{\"contentUrl\":\"/services/eml/transform/WS_ZO2000/2/b-tif\"},\"/services/eml/transform/WS_TN/3/ikona\",\"https://example.org/services/eml/transform/WS_PN/4/c\"]}</script>"));
        var result = await Reader(web).ReadAsync(new(page));
        Same(result.Images, root + "WS_PN/1/a-tif", root + "WS_ZO2000/2/b-tif");
        Need(result.Site == "AEG" && web.Headers[0].Contains("RadimHub-Harvester/", StringComparison.Ordinal) && !web.Headers[0].Contains("Chrome", StringComparison.Ordinal), web.Headers[0]);
        Need(Sites.Find(new("https://www.electrolux.cz/kitchen/cooking/ovens/")) == null, "A list is not a product.");
        foreach (string address in new[] { page, "https://www.electrolux.cz/laundry/laundry/washing-machines/front-loader-washing-machine/ew7f4692qc/" })
        {
            IReadOnlyDictionary<string, string>? headers = null;
            using var documents = new DocumentDownloader(GalleryReader.Network, new Web(_ => Text("<script type='application/ld+json'>{\"@type\":\"Product\",\"image\":[\"https://www.aeg.cz/services/eml/transform/WS_PN/1/a-tif\"]}</script>")));
            var harvest = new Harvest(documents, (requests, _, _, _) => { headers = requests[0].Headers; return Task.FromResult<IReadOnlyList<ImageDownloadResult>>([]); });
            await harvest.RunAsync(ProductList.Add([], PastedTable.Read(null, "SORT_KOD\tURL1\nA\t" + address)), "x");
            Need(headers?["User-Agent"] == GalleryReader.OwnName["User-Agent"] && headers.ContainsKey("Accept"), "The picture server never answers a request without Accept: " + address);
        }
    }

    private static async Task OwnNameRetry()
    {
        int asked = 0;
        using var web = new Web(_ => ++asked == 1 ? new(HttpStatusCode.Forbidden) : Text("<a class='cbox-gal' href='https://cdn.myshoptet.com/usr/x/user/shop/big/a.jpg'></a>"));
        var saver = new Saver();
        var product = (await Run(saver, web, [Product("A", "", Shop.AbsoluteUri)])).Products[0];
        Need(product.State == ProductState.Done && web.Requests.Count == 2 && web.Headers[1].Contains("RadimHub-Harvester/", StringComparison.Ordinal) && saver.Requests[0].Request.Headers?["User-Agent"].StartsWith("RadimHub-Harvester/", StringComparison.Ordinal) == true, product.Text);
        using var closed = new Web(_ => new(HttpStatusCode.Forbidden));
        product = (await Run(new(), closed, [Product("A", "", Shop.AbsoluteUri)])).Products[0];
        Need(closed.Requests.Count == 2 && product.State == ProductState.Failed && product.Text.Contains("web stahování odmítl (HTTP 403)", StringComparison.Ordinal), product.Text);
        using var busy = new Web(_ => new(HttpStatusCode.TooManyRequests));
        await Run(new(), busy, [Product("A", "", Shop.AbsoluteUri)]);
        Need(busy.Requests.Count == 1, "A busy web is not asked again under another name.");
    }

    private static readonly Uri Shop = new("https://shop.example.com/p/pracka");

    private static void Detects(string html, string method, params string[] images)
    {
        var found = GalleryDetection.FromPage(Shop, html);
        Same(found.Images, images);
        Need(found.Method == method, found.Method);
    }

    private static Task DetectUpgates()
    {
        const string root = "https://x.s1.cdn-upgates.com/_cache/";
        Detects($"<div class='product-gallery'><a class='Lightbox' data-lb-url='{root}a/1-full.jpg' data-lb-group='product-top-photos-7' href='#'><img src='{root}b/2-small.jpg'></a>" +
            $"<a data-lb-url='{root}c/3-full.jpg' data-lb-group='product-top-photos-7'></a><a data-lb-url='{root}a/1-full.jpg' data-lb-group='product-photos-7'></a></div>" +
            $"<a data-lb-url='{root}d/4.jpg' data-lb-group='article-1'></a><div class='related'><a data-lb-url='{root}e/5.jpg' data-lb-group='product-photos-8'></a></div>",
            "Upgates", root + "a/1-full.jpg", root + "c/3-full.jpg");
        return Task.CompletedTask;
    }

    private static Task DetectWebareal()
    {
        const string root = "https://shop.example.com/fotky5/fotos/";
        string gallery = "<a href='/fotky5/fotos/_vyr_412_a.jpg'><img src='/fotky5/fotos/_vyr_412_a.jpg'></a><a href='/fotky5/fotos/_vyrp11_412b.jpg'></a><img src='/fotky5/fotos/_vyrp12_412c.jpg'>" +
            "<img src='/fotky5/fotos/_vyrn_500d.jpg'><a href='/fotky5/fotos/_vyr_501e.jpg'></a><a href='/fotky5/fotos/_vyrp11_501f.jpg'></a>";
        Detects("<script type='application/ld+json'>{\"@type\":\"Product\",\"image\":\"/fotky5/fotos/_vyr_412_a.jpg\"}</script>" + gallery, "Eshop-rychle", root + "_vyr_412_a.jpg", root + "_vyrp11_412b.jpg", root + "_vyrp12_412c.jpg");
        // The product number can run into a name that starts with digits, then the address of the page says where it ends.
        Same(GalleryDetection.FromPage(new("https://shop.example.com/Kamna-d412.htm"), "<!-- webareal --><img src='/fotky5/fotos/_vyr_41236.jpg'><a href='/fotky5/fotos/_vyrp11_41299.jpg'></a>").Images,
            root + "_vyr_41236.jpg", root + "_vyrp11_41299.jpg");
        Need(GalleryDetection.FromPage(Shop, "<!-- webareal --><img src='/fotky5/fotos/_vyr_1a.jpg'>").Method == "Webareal", "Webareal");
        return Task.CompletedTask;
    }

    private static Task DetectOpenCart()
    {
        const string theme = "<link href='catalog/view/theme/default/style.css'>", root = "https://shop.example.com/image/cache/";
        Detects(theme + "<ul class='thumbnails'><li><a class='thumbnail' href='/image/cache/a-800x800.jpg'><img src='/image/cache/a-228x228.jpg'></a></li><li class='image-additional'><a class='thumbnail' href='/image/cache/b-800x800.jpg'></a></li></ul>" +
            "<div class='product-compare'><ul class='thumbnails'><li><a href='/image/cache/x-800x800.jpg'></a></li></ul></div>", "OpenCart", root + "a-800x800.jpg", root + "b-800x800.jpg");
        Detects(theme + "<div class='image magnific-popup'><a href='/image/cache/a-800x800.jpg'></a><div><a href='/image/cache/b-800x800.jpg'></a></div></div>", "OpenCart", root + "a-800x800.jpg", root + "b-800x800.jpg");
        Detects("<div id='views_block'><ul id='thumbs_list'><li><a href='/12-thickbox_default/a.jpg'></a></li><li><a href='/13-thickbox_default/a.jpg'></a></li></ul></div>" +
            "<div class='similar'><div class='product-images'><img data-image-large-src='/99.jpg'></div></div>", "PrestaShop", "https://shop.example.com/12-thickbox_default/a.jpg", "https://shop.example.com/13-thickbox_default/a.jpg");
        return Task.CompletedTask;
    }

    private static Task DetectPrestaShop()
    {
        Detects("<div class='images-container'><img data-image-large-src='/12-large_default/a.jpg'><img data-image-large-src='/13-large_default/a.jpg'></div>" +
            "<div class='modal product-images'><img data-image-large-src='/12-thickbox_default/a.jpg'><img data-image-large-src='/13-large_default/a.jpg'></div>",
            "PrestaShop", "https://shop.example.com/12-thickbox_default/a.jpg", "https://shop.example.com/13-large_default/a.jpg");
        return Task.CompletedTask;
    }

    private static Task DetectWebnode()
    {
        Detects("<div class='prd-gal'><a class='litebox' href='https://x.cbaul-cdnwnd.com/1/a.jpg?ph=x'><img src='https://x.cbaul-cdnwnd.com/1/450/a.webp'></a><a class='litebox' href='https://x.cbaul-cdnwnd.com/1/b.jpg?ph=x'></a></div>",
            "Webnode", "https://x.cbaul-cdnwnd.com/1/a.jpg?ph=x", "https://x.cbaul-cdnwnd.com/1/b.jpg?ph=x");
        Detects("<div class='content detail'><div class='photos'><a class='thumbnail' href='/images/2-4/Bílá svíčka.png?s3=1'><img src='https://x.cbaul-cdnwnd.com/1/system_preview_2-4/a.png'></a></div></div><div class='content list'><img src='https://x.cbaul-cdnwnd.com/1/jiny.png'></div>",
            "Webnode", "https://shop.example.com/images/2-4/B%C3%ADl%C3%A1%20sv%C3%AD%C4%8Dka.png?s3=1");
        return Task.CompletedTask;
    }

    private static Task DetectShopifyPage()
    {
        Detects("<div class='product-gallery'><img src='/cdn/shop/files/a_1500x1500.png?v=1'><img src='/cdn/shop/files/b_600x.jpg?v=2'><img src='//cdn.shopify.com/s/files/c.jpg?v=3&width=500'></div>", "galerie na stránce",
            "https://shop.example.com/cdn/shop/files/a.png?v=1", "https://shop.example.com/cdn/shop/files/b.jpg?v=2", "https://cdn.shopify.com/s/files/c.jpg?v=3");
        return Task.CompletedTask;
    }

    private static async Task MielePage()
    {
        using var web = new Web(_ => Text("<div class='hls-product-gallery'><div aria-label='product image carousel'><img src='https://media.miele.com/dam/1/a.png'><img src='https://media.miele.com/dam/2/b.png'></div></div><div class='related'><div class='slider'><img src='https://media.miele.com/dam/3/c.png'></div></div>"));
        var result = await Reader(web).ReadAsync(new("https://www.miele.cz/product/12740340/pracka-w1"));
        Same(result.Images, "https://media.miele.com/dam/1/a.png", "https://media.miele.com/dam/2/b.png");
        Need(result.Site == "Miele" && web.Headers[0].Contains("RadimHub-Harvester/", StringComparison.Ordinal), web.Headers[0]);
    }

    private const string Drawn = "<main><div class='product-gallery'><a href='/foto/a-1200.jpg'><img src='/foto/a.jpg'></a><a href='/foto/b-1200.jpg'><img src='/foto/b.jpg'></a></div></main>";

    private sealed class FakeBrowser(string? html, string? error = null) : IPageBrowser
    {
        public List<string> Opened { get; } = [];
        public Task<BrowserPage> OpenAsync(Uri page, Func<Uri, string, int> count, CancellationToken cancellation)
        {
            Opened.Add(page.AbsoluteUri);
            return Task.FromResult(new BrowserPage(html == null ? null : page, html, error));
        }
    }

    private static async Task BrowserFallback()
    {
        const string page = "https://obchod.example.com/p/varna-deska";
        async Task<(GalleryResult Result, int Opened)> Try(HttpStatusCode status, string body)
        {
            using var web = new Web(_ => { var answer = Text(body); answer.StatusCode = status; return answer; });
            using var documents = new DocumentDownloader(GalleryReader.Network with { Retries = 0 }, web);
            var browser = new FakeBrowser(Drawn);
            var result = await new GalleryReader(documents, browser).DetectAsync(new(page + "#popis"));
            Need(browser.Opened.All(address => address == page), string.Join(' ', browser.Opened));
            return (result, browser.Opened.Count);
        }
        foreach (var status in new[] { HttpStatusCode.Accepted, HttpStatusCode.Forbidden, HttpStatusCode.NotAcceptable })
        {
            var (result, opened) = await Try(status, "ověření");
            Need(opened == 1 && result is { Browser: true, Detected: true, Images.Count: 2 }, $"{status}: {opened}, {result.Images.Count}, {result.Error}");
        }
        var scripted = await Try(HttpStatusCode.OK, "<html><body><div id='app'></div></body></html>");
        Need(scripted is { Opened: 1, Result: { Browser: true, Images.Count: 2 } }, "Gallery drawn by a script");
        var ordinary = await Try(HttpStatusCode.OK, Drawn);
        Need(ordinary is { Opened: 0, Result: { Browser: false, Images.Count: 2 } }, "An ordinary page needs no browser");
        foreach (var status in new[] { HttpStatusCode.TooManyRequests, HttpStatusCode.NotFound, HttpStatusCode.ServiceUnavailable })
            Need(await Try(status, "") is { Opened: 0, Result.Images.Count: 0 }, status + " must not lead to the browser");
    }

    private static async Task BrowserBrand()
    {
        const string page = "https://www.philco.cz/vrchem-plnena-pracka/pld-127-d-qtl";
        foreach (bool refuse in new[] { true, false })
        {
            using var web = new Web(_ => { var answer = Text("<html><body>nic</body></html>"); if (refuse) answer.StatusCode = HttpStatusCode.Forbidden; return answer; });
            using var documents = new DocumentDownloader(GalleryReader.Network with { Retries = 0 }, web);
            var browser = new FakeBrowser(Drawn);
            var result = await new GalleryReader(documents, browser).ReadAsync(new(page));
            // Without a refusal the changed page has to be reported, not hidden by the browser.
            Need(refuse ? result is { Site: "Philco", Browser: true, Detected: false, Images.Count: 2 } : !result.Succeeded && browser.Opened.Count == 0, $"{refuse}: {result.Images.Count} {result.Error}");
        }
    }

    private static async Task BrowserReasons()
    {
        async Task<ProductResult> Run(IPageBrowser? browser)
        {
            using var web = new Web(_ => { var answer = Text("ověření"); answer.StatusCode = HttpStatusCode.Accepted; return answer; });
            using var documents = new DocumentDownloader(GalleryReader.Network with { Retries = 0 }, web);
            var harvest = new Harvest(documents, (requests, _, _, _) => Task.FromResult<IReadOnlyList<ImageDownloadResult>>([.. requests.Select(request => new ImageDownloadResult(request.Id, request.Identifiers, null, request.Role, 0, request.Url, DownloadState.Completed, null, null, 1, null, null, 1, TimeSpan.Zero, default!, null, null))]), browser);
            return (await harvest.RunAsync(ProductList.Add([], PastedTable.Read(null, "SORT_KOD\tURL1\nA\thttps://obchod.example.com/p/deska")), "x")).Products[0];
        }
        var good = await Run(new FakeBrowser(Drawn));
        Need(good.State == ProductState.Done && good.Text.Contains("2 obrázky · přes prohlížeč", StringComparison.Ordinal) && good.Text.Contains("zkontroluj", StringComparison.Ordinal), good.Text);
        foreach (var (browser, reason) in new (IPageBrowser?, string)[] { (null, "web chce ověřit prohlížeč"), (new FakeBrowser(null, Harvest.BrowserMissing), "chybí WebView2"),
            (new FakeBrowser(null, Harvest.BrowserFailed + ": x"), "nepodařilo spustit"), (new FakeBrowser(null, "HTTP 403"), "odmítl i prohlížeč"), (new FakeBrowser("<html></html>"), "Galerie se na stránce nenašla") })
        {
            var failed = await Run(browser);
            Need(failed.State == ProductState.Failed && failed.Text.Contains(reason, StringComparison.Ordinal), failed.Text);
        }
    }

    private static async Task SpaceRedirect()
    {
        async Task<(string? Address, string? Error)> Follow(string target)
        {
            using var web = new Web(uri =>
            {
                if (uri.AbsolutePath != "/start.jpg") return Text("ok");
                var found = new HttpResponseMessage(HttpStatusCode.Found);
                // The same reading of the header as with a real server.
                found.Headers.TryAddWithoutValidation("Location", target);
                return found;
            });
            using var documents = new DocumentDownloader(GalleryReader.Network with { Retries = 0 }, web);
            var result = await documents.DownloadAsync(new("https://assets.example.com/start.jpg?p=1"));
            return result.Succeeded ? (web.Requests[^1], null) : (null, result.Diagnostic);
        }
        Need(await Follow("https://bucket.example.com/JPG 72 dpi/a.jpg?t=1?t=2") == ("https://bucket.example.com/JPG%2072%20dpi/a.jpg?t=1?t=2", null), "Absolute address with a space");
        Need(await Follow("/JPG 72 dpi/a.jpg") == ("https://assets.example.com/JPG%2072%20dpi/a.jpg", null), "Relative address with a space");
        Need(await Follow("/already%20good/a.jpg") == ("https://assets.example.com/already%20good/a.jpg", null), "Escaped address");
        foreach (string bad in new[] { "/a\tb.jpg", "/a\u00a0b.jpg", "/a\\b.jpg", "//exa mple.com/a.jpg", "https://good.example .com/a.jpg", "https://169.254.169.254/a b.jpg", "http://bucket.example.com/a b.jpg", "file:///c:/a b.jpg" })
        {
            var (address, error) = await Follow(bad);
            Need(address == null && error != null, bad + " was followed to " + address);
        }
    }

    private static async Task DetectVerified()
    {
        async Task<GalleryResult> Read(string html) { using var web = new Web(_ => Text(html)); return await Reader(web).DetectAsync(Shop); }
        var verified = await Read("<a class='cbox-gal' href='https://cdn.myshoptet.com/usr/x/user/shop/big/a.jpg'></a>");
        var known = await Read("<!-- webareal --><img src='/fotky5/fotos/_vyr_1a.jpg'>");
        var general = await Read("<div class='product-gallery'><a href='/1.jpg'></a><a href='/2.jpg'></a></div>");
        Need(verified is { Detected: false, Source: "Shoptet" } && known is { Detected: true, Source: "Webareal" } && general is { Detected: true, Source: null, Succeeded: true }, $"{verified} {known} {general}");
    }

    private static Task DetectPreviews()
    {
        Detects("<div class='product-gallery'><a data-fancybox='product' href='/getmedia/1/a.jpg.aspx?width=2100'><img src='/static/1@w600.jpg'></a><a data-fancybox='product' href='/content/a-2.jpg'></a>" +
            "<div class='side'><img src='/static/1@w600.jpg'><img src='/static/2@w600.jpg'></div></div>", "galerie na stránce", "https://shop.example.com/getmedia/1/a.jpg.aspx?width=2100", "https://shop.example.com/content/a-2.jpg");
        Detects("<div class='product-gallery'><a href='javascript:void(0)' data-pswp-src='/m/50-a.jpg?sw=3000'><img src='/m/50-a.jpg?sw=800'></a><a href='javascript:void(0)' data-pswp-src='/m/50-b.jpg?sw=3000'></a></div>",
            "galerie na stránce", "https://shop.example.com/m/50-a.jpg?sw=3000", "https://shop.example.com/m/50-b.jpg?sw=3000");
        return Task.CompletedTask;
    }

    private static Task DetectSizes()
    {
        Detects("<div class='product-gallery'><img src='/data/480_480/a.webp?ts=1'><img src='/data/120_120/a.webp?ts=1' data-zoom-image='/data/1024_1024/a.webp'><img src='/data/1024_1024/b.webp'></div>",
            "galerie na stránce", "https://shop.example.com/data/1024_1024/a.webp", "https://shop.example.com/data/1024_1024/b.webp");
        Detects("<div class='product-gallery'><img src='/files/a.jpg?impolicy=resize&imwid=79&imhei=60'><img src='/files/b.jpg?impolicy=resize&imwid=79&imhei=60'></div>", "galerie na stránce", "https://shop.example.com/files/a.jpg", "https://shop.example.com/files/b.jpg");
        Detects("<div class='product-gallery'><img src='/medias/?context=aaa'><img src='/medias/?context=bbb'><img src='/ui/video-play.png'></div>", "galerie na stránce", "https://shop.example.com/medias/?context=aaa", "https://shop.example.com/medias/?context=bbb");
        Detects("<div class='product-gallery'><div data-src='/full/9/1.png'><img src='/thumb/9/1.png'></div><div data-src='/full/8/2.png'><img src='/thumb/8/2.png'></div></div>", "galerie na stránce", "https://shop.example.com/full/9/1.png", "https://shop.example.com/full/8/2.png");
        return Task.CompletedTask;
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
