using System.Net;
using RadimHub.Harvester;
using RadimHub.ImageDownloading;

internal static partial class Program
{
    private static readonly (string, Func<Task>)[] Appliances =
    [
        ("Malé spotřebiče: adresy", ApplianceRoutes), ("Elica: fotky bez výkresů", ElicaPage), ("Philips: data produktu, stránka se nečte", PhilipsData), ("Xiaomi: data obchodu", XiaomiData),
        ("Kärcher: bez piktogramů a příslušenství", KarcherPage), ("Russell Hobbs: pozadí snímků bez videa", RussellHobbsPage), ("iRobot: originály bez nabídky a podobných", IRobotPage),
        ("De'Longhi, Braun, Kenwood, Nutribullet: jen zvolený model", DeLonghiPage), ("Tefal, Rowenta, Krups", GroupeSebPages), ("Sencor: bez náhledů", SencorPage),
        ("Dyson, Shark a Ninja: velké obrázky", DysonNinjaPages), ("Jediný obrázek: prohlížeč najde zbytek", SinglePicture)
    ];

    private static Task ApplianceRoutes()
    {
        foreach (var (address, name) in new[]
        {
            ("https://www.home-appliances.philips/cz/cs/p/HD9285_90", "Philips"), ("https://www.home-appliances.philips/cz/cs/c/fritezy", null), ("https://www.mi.com/cz/product/xiaomi-robot-vacuum-h50/", "Xiaomi"),
            ("https://www.mi.com/cz/product/xiaomi-robot-vacuum-h50/specs/", null), ("https://www.tefal.cz/p/friteza-ey505815/1510002075", "Tefal"), ("https://www.tefal.cz/friteza-ey2454e0-zelena", "Tefal"), ("https://www.tefal.cz/fritezy", null),
            ("https://www.krups.cz/K%C3%A1va/Kavovar-EA910A10/p/8010001201", "Krups"), ("https://www.krups.cz/p/8010001201/show-product-medias-popin/A", null), ("https://www.kenwoodworld.com/cs-cz/chef/p/KWL90.124SI", "Kenwood"),
            ("https://www.braunhousehold.com/cs-cz/p/mixer/MQ20236MWH.html?pid=1", "Braun"), ("https://www.nutribullet.com/cs-cz/manuals/blender/p/NBF500DG", null), ("https://www.nutribullet.com/cs-cz/blender/p/NBF500MB", "Nutribullet"),
            ("https://www.sencor.cz/konvice/swk-1752co", "Sencor"), ("https://www.sencor.cz/konvice", null), ("https://cz.russellhobbs.com/product/topinkovac", "Russell Hobbs"), ("https://www.sageappliances.com/en-gb/product/bes875", "Sage"),
            ("https://eshop.tesla-electronics.eu/tesla-aircook-q45-pro", "Tesla"), ("https://www.sodastream.cz/vyrobniky-perlive-vody/art-black/", "SodaStream"), ("https://www.sodastream.cz/blog/sodastream-duo/", null),
            ("https://www.karcher.com/cz/dum-a-zahrada/okenni-vysavace/wv-2-16337210.html", "Kärcher"), ("https://www.karcher.com/cz/dum-a-zahrada/okenni-vysavace.html", null), ("https://www.dyson.cz/v15-detect-absolute-2026", "Dyson"),
            ("https://www.sharkninja.cz/ninja-crispi/FN101EUYL.html", "Shark a Ninja"), ("https://www.irobot.cz/produkt/roomba-205/", "iRobot"), ("https://www.irobot.cz/obchod/", null),
            ("https://www.elica.com/CZ-cs/varne-desky/varne-desky-s-odsavacem-par/nikolatesla-one", "Elica"), ("https://www.elica.com/CZ-cs/varne-desky", null)
        })
            Need(Sites.Find(new(address))?.Name == name, address + " -> " + Sites.Find(new(address))?.Name);
        return Task.CompletedTask;
    }

    private static Task ElicaPage()
    {
        Same(Page("https://www.elica.com/CZ-cs/varne-desky/s-odsavacem/one", """
            <div class="product-hero-carousel"><img src="/storage/Variant/b.png"></div><div class="product-hero-carousel__nav"><img src="/storage/Variant/a.png"><img src="/storage/Variant/b.png"></div>
            <div class="lightbox"><div class="slick-slide slick-cloned"><a class="wide-carousel__slide" href="/storage/ProductFamily/2.jpg"></a></div>
            <div class="slick-slide"><a class="wide-carousel__slide" href="/storage/ProductFamily/1.jpg"></a></div><div class="slick-slide"><a class="wide-carousel__slide" href="/storage/ProductFamily/2.jpg"></a></div></div>
            <div class="single-slide-carousel"><a class="has-hover-zoom" href="/storage/ProductFamily/vykres.png"><img src="/storage/ProductFamily/vykres.png"></a></div>
            <div class="product-card"><img src="/storage/Variant/jiny.png"></div>
            """), "https://www.elica.com/storage/Variant/a.png", "https://www.elica.com/storage/Variant/b.png", "https://www.elica.com/storage/ProductFamily/1.jpg", "https://www.elica.com/storage/ProductFamily/2.jpg");
        return Task.CompletedTask;
    }

    private static async Task PhilipsData()
    {
        const string address = "https://www.home-appliances.philips/cz/cs/p/HD1_90", images = """
            "images":[{"format":"thumbnail","imageType":"PRIMARY","url":"/medias/t.jpg"},{"format":"zoom","imageType":"PRIMARY","url":"/medias/a.jpg?context=x"},
            {"format":"zoom","imageType":"GALLERY","mime":"video/mp4","url":"/medias/v.mp4"},{"format":"zoom","imageType":"GALLERY","mime":"image/webp","url":"/medias/b.jpg"},{"format":"zoom","imageType":"ICON","url":"/medias/i.jpg"}]}
            """;
        using var web = new Web(_ => Json("{\"code\":\"HD1_90\"," + images));
        var result = await Reader(web).ReadAsync(new(address));
        Same(result.Images, "https://www.home-appliances.philips/medias/a.jpg?context=x", "https://www.home-appliances.philips/medias/b.jpg");
        Same(web.Requests, "https://www.home-appliances.philips/occ/v2/versuni-b2c-cz/products/HD1_90?fields=code%2Cimages%28FULL%29&country=cz&lang=cs_CZ");
        using var other = new Web(_ => Json("{\"code\":\"HD2_90\"," + images));
        result = await Reader(other).ReadAsync(new(address));
        Need(!result.Succeeded && result.Error!.Contains("neobsahují galerii tohoto produktu", StringComparison.Ordinal), result.Error ?? "");
    }

    private static async Task XiaomiData()
    {
        using var web = new Web(_ => Json("""
            {"errno":0,"data":{"item_detail":{"resource_list":[{"type":"video","src":"https://i.example.com/v.mp4"},{"type":"image","src":"https://i.example.com/a.png"}],
            "spu_list":[{"item_list":[{"resource_list":[{"type":"image","src":"https://i.example.com/a.png"},{"type":"image","src":"//i.example.com/b.png"}]}]}]}}}
            """));
        Same((await Reader(web).ReadAsync(new("https://www.mi.com/cz/product/vysavac-h50/buy/"))).Images, "https://i.example.com/a.png", "https://i.example.com/b.png");
        Same(web.Requests, "https://ams-go.buy.mi.com/cz/v2/item/productdetail?tag=vysavac-h50&from=pc");
        using var empty = new Web(_ => Json("""{"errno":1,"data":null}"""));
        Need(!(await Reader(empty).ReadAsync(new("https://www.mi.com/cz/product/vysavac-h50/"))).Succeeded, "Empty data");
    }

    private static Task KarcherPage()
    {
        const string root = "https://s1.kaercher-media.com/";
        Same(Page("https://www.karcher.com/cz/dum/okna/wv-2-16337210.html", $"<meta property='og:image' content='{root}mam/16337210/mainproduct/a/d0.jpg'><div id='featurebenefits'><img data-src='{root}images/pim/1.jpg' src='data:,'>" +
            $"<img data-src='{root}images/pim/2.jpg'><img data-src='{root}images/pim/picto_eu.jpg'></div><img data-src='{root}images/pim/prislusenstvi.jpg'><img data-src='{root}media/image/selection/1/d0/x.jpg'>"),
            root + "mam/16337210/mainproduct/a/d0.jpg", root + "images/pim/1.jpg", root + "images/pim/2.jpg");
        return Task.CompletedTask;
    }

    private static Task RussellHobbsPage()
    {
        const string root = "https://cdn-img.russellhobbs.com/manager/russellhobbs_com/";
        Same(Page("https://cz.russellhobbs.com/product/topinkovac", $"<div id='productGallery'><div class='swiper-container gallery-top'><div class='swiper-slide' style='background-image:url({root}q4/large_a.jpg); background-color: #fff;'></div>" +
            $"<div class='swiper-slide' style='background-image:url({root}Videos/EU/large_slate.jpg)'><img src='{root}Videos/EU/large_slate.jpg'></div><div class='swiper-slide' style=\"background-image: url('{root}q4/large_Lift&amp;Look.jpg')\"></div></div>" +
            $"<div class='gallery-thumbs'><div class='swiper-slide' style='background-image:url({root}q4/small_a.jpg)'></div></div></div>"), root + "q4/large_a.jpg", root + "q4/large_Lift&Look.jpg");
        return Task.CompletedTask;
    }

    private static Task IRobotPage()
    {
        const string root = "https://www.irobot.cz/app/uploads/2026/";
        Same(Page("https://www.irobot.cz/produkt/roomba/", $"<nav><div class='photo-gallery'><img data-src='{root}menu-150x150-c-default.webp'></div></nav><div class='product-spec-layout__c1'><img data-src='{root}a-4000x4000-1-700x700-c-default.png'></div>" +
            $"<div class='product-card'><img data-src='{root}jiny-190x190-c-default.webp'></div>"), root + "a-4000x4000-1.png");
        Same(Page("https://www.irobot.cz/produkt/roomba/", $"<img class='cover promo__c2-bg' data-src='{root}banner.webp'><img class='promo__key-media' data-src='{root}r-700x700-c-default.png'><div class='media-text'><img data-src='{root}lidar-1580x1300-1-790x650.webp'></div>" +
            $"<div class='media-text'><img data-src='{root}r205-gallery-1540x1146-3.webp'></div><div class='media-text'><img data-src='{root}combo-summary-790x650.webp'></div><div class='media-text'><img data-src='{root}r205-4stage-system-snimek-790x650.webp'></div>"), root + "r.png", root + "lidar-1580x1300-1.webp", root + "r205-gallery-1540x1146-3.webp");
        return Task.CompletedTask;
    }

    private static Task DeLonghiPage()
    {
        const string root = "https://dam.delonghi.com/902x902/assets/", data = "<script id='mobify-data' type='application/json'>{\"a\":[{\"imageGroups\":[" +
            "{\"viewType\":\"small\",\"variationAttributes\":[{\"id\":\"subModelIdentifier\",\"values\":[{\"value\":\"M1.B\"}]}],\"images\":[{\"link\":\"" + root + "9\"}]}," +
            "{\"viewType\":\"large\",\"variationAttributes\":[{\"id\":\"subModelIdentifier\",\"values\":[{\"value\":\"M2\"}]}],\"images\":[{\"link\":\"" + root + "8\"}]}," +
            "{\"viewType\":\"large\",\"variationAttributes\":[{\"id\":\"subModelIdentifier\",\"values\":[{\"value\":\"M1.B\"}]}],\"images\":[{\"link\":\"" + root + "1\"},{\"link\":\"" + root + "2\"}]}]}]}</script>";
        string shown = $"<ul><img src='https://dam.delonghi.com/300x300/assets/1'></ul><div class='swiper-slide'><div id='swatch-content-M1.B'><img src='{root}1'></div></div><div class='swiper-slide'><div id='swatch-content-M1.B'><img src='https://dam.delonghigroup.com/902x902/assets/3'></div></div>" +
            $"<div class='swiper-slide'><div id='swatch-content-M2'><img src='{root}8'></div></div>";
        Same(Page("https://www.delonghi.com/cs-cz/p/kavovar/M1.B.html?pid=5", data + shown), root + "1", "https://dam.delonghigroup.com/902x902/assets/3");
        Same(Page("https://www.kenwoodworld.com/cs-cz/robot/p/M1.B", data), root + "1", root + "2");
        return Task.CompletedTask;
    }

    private static Task GroupeSebPages()
    {
        Same(Page("https://www.krups.cz/Kava/Kavovar/p/801", """
            <div id="CarouselDetailProductBig"><img class="p-badge dimension" data-src="/medias/novinka.png?context=n"><img data-src="/medias/?context=a1"><img src="https://dam.groupeseb.com/m/2.png"></div><div id="CarouselDetailProduct"><img src="/medias/?context=maly"></div><img src="/medias/?context=jiny">
            """), "https://www.krups.cz/medias/?context=a1", "https://dam.groupeseb.com/m/2.png");
        Same(Page("https://www.tefal.cz/p/friteza/151", """
            <meta property="og:image" content="/media/catalog/product/l/a/a.jpg?width=600"><div class="product-gallery"><script>function initGallery() { return { "isSlider": false,
            "initialImages": [{"full":"https:\/\/www.tefal.cz\/media\/catalog\/product\/b\/b\/b.png?height=&width=","type":"image","isMain":false},{"full":"","img":"","type":"video"},
            {"full":"https:\/\/www.tefal.cz\/media\/catalog\/product\/l\/a\/a.jpg?height=&width=","type":"image","isMain":true}], itemCount: 0 } }</script></div>
            <div class="slider"><img src="/media/catalog/product/l/a/jina1.jpg?width=600"><img src="/media/catalog/product/c/c/jina2.jpg?width=600"></div>
            """), "https://www.tefal.cz/media/catalog/product/l/a/a.jpg", "https://www.tefal.cz/media/catalog/product/b/b/b.png");
        // Without the gallery nothing is taken, rather than pictures of similar products. The general search follows the same rule for the folders of Magento.
        const string others = "<meta property='og:image' content='/media/catalog/product/l/a/a.jpg'><div class='slider'><img src='/media/catalog/product/l/a/jina1.jpg'><img src='/media/catalog/product/c/c/jina2.jpg'></div>";
        Need(Page("https://www.tefal.cz/p/friteza/151", others).Count == 0 && GalleryDetection.FromPage(new("https://obchod.example.com/p"), others).Images.Count == 0, "Similar products");
        return Task.CompletedTask;
    }

    private static Task SencorPage()
    {
        const string root = "https://mc-static.fast.eu/pics/41/1/";
        Same(Page("https://www.sencor.cz/konvice/swk-1", $"<div class='product-gallery'><a href='{root}1-thousand.webp?5'></a><a href='{root}1-2-thousand.webp?6'></a><a href='{root}1-eighty.webp?5'></a><a href='{root}1-2-eighty.webp?6'></a></div>"),
            root + "1-thousand.webp?5", root + "1-2-thousand.webp?6");
        return Task.CompletedTask;
    }

    private static Task DysonNinjaPages()
    {
        const string dyson = "https://dyson-h.assetsadobe2.com/is/image/content/dam/", ninja = "https://assets.sharkninja.com/image/upload/f_auto/q_auto/v1/a%20b/";
        Same(Page("https://www.dyson.cz/v15-detect", $"<div class='product-gallery'><img src='{dyson}a.png?$responsive$&wid=631&fmt=webp'><img src='{dyson}b.jpg?$responsive$&wid=631&fmt=webp'></div>"),
            dyson + "a.png?wid=2000&hei=2000&fit=constrain,0", dyson + "b.jpg?wid=2000&hei=2000&fit=constrain,0");
        const string product = "https://www.sharkninja.cz/fritéza/FN101EU.html";
        Same(Page(product, $"<img data-gallery-src='{ninja}1.png' src='{ninja}1-maly.png'><img data-gallery-src='{ninja}2.jpg'><img data-gallery-src='{ninja}1.png'><img src='{ninja}jiny.jpg'>"), ninja + "1.png", ninja + "2.jpg");
        Need(Sites.Find(new(product))!.Smaller!(ninja + "1.png") == "https://assets.sharkninja.com/image/upload/f_auto/q_auto/c_limit,w_2000/v1/a%20b/1.png", "Smaller version");
        return Task.CompletedTask;
    }

    private static async Task SinglePicture()
    {
        const string one = "<meta property='og:type' content='product'><meta property='og:image' content='/foto/a.jpg'>";
        foreach (var (browser, count, opened) in new[] { (new FakeBrowser(Drawn), 2, true), (new FakeBrowser(one), 1, false), (new FakeBrowser(null, "Timeout"), 1, false) })
        {
            using var web = new Web(_ => Text(one));
            using var documents = new DocumentDownloader(GalleryReader.Network, web);
            var result = await new GalleryReader(documents, browser).DetectAsync(new("https://obchod.example.com/p/a"));
            Need(result.Images.Count == count && result.Browser == opened && result.Detected && result.Error == null && browser.Opened.Count == 1, $"{result.Images.Count} {result.Browser} {result.Error}");
        }
        // A verified platform with one picture is complete.
        using var shop = new Web(_ => Text("<a class='cbox-gal' href='https://cdn.myshoptet.com/usr/x/user/shop/big/a.jpg'></a>"));
        using var loaded = new DocumentDownloader(GalleryReader.Network, shop);
        var idle = new FakeBrowser(Drawn);
        Need((await new GalleryReader(loaded, idle).DetectAsync(new("https://obchod.example.com/p/a"))).Images.Count == 1 && idle.Opened.Count == 0, "The browser was not needed");
    }
}
