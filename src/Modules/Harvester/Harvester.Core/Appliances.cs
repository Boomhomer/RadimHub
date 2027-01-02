using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace RadimHub.Harvester;

// Makers of small appliances, and Elica whose page also shows technical drawings.

internal static class Elica
{
    internal static bool IsProduct(Uri page) => page.On("elica.com") && page.Path("/[A-Za-z]{2}-[a-z]{2}/(?:[^/]+/){1,3}[^/]+/?");

    /// <summary>The model in the chosen version, then the photos in a kitchen. The drawings are in a carousel of their own.</summary>
    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        var document = Html.Parse(html);
        return Makers.Collect(page, document.QuerySelectorAll(".product-hero-carousel__nav img").Concat(document.QuerySelectorAll(".product-hero-carousel img")).Select(node => node.GetAttribute("src"))
            .Concat(document.QuerySelectorAll("a.wide-carousel__slide[href]").Where(node => node.Closest(".slick-cloned") == null).Select(node => node.GetAttribute("href"))),
            uri => uri.On("elica.com") && uri.Path("/storage/.+" + Addresses.Images, RegexOptions.IgnoreCase) ? Addresses.Clean(uri) : null);
    }
}

internal static class Philips
{
    internal static bool IsProduct(Uri page) => page.On("home-appliances.philips") && page.Path("/[a-z]{2}/[a-z]{2}/p/[A-Za-z0-9_-]+/?");

    /// <summary>The page is only a program that asks for these public data.</summary>
    internal static string DataAddress(Uri page)
    {
        string[] parts = page.Parts();
        return $"https://www.home-appliances.philips/occ/v2/versuni-b2c-{parts[0]}/products/{parts[^1]}?fields=code%2Cimages%28FULL%29&country={parts[0]}&lang={parts[1]}_{parts[0].ToUpperInvariant()}";
    }

    internal static IReadOnlyList<string> ReadData(Uri page, JsonElement data) => data.Get("code")?.Text() != page.LastPart() ? [] :
        Makers.Collect(page, data.Get("images").Items().Where(item => item.Get("format")?.Text() == "zoom" && item.Get("imageType")?.Text() is "PRIMARY" or "GALLERY" &&
                item.Get("mime")?.Text()?.StartsWith("video/", StringComparison.Ordinal) != true)
            .Select(item => item.Get("url")?.Text()), uri => Addresses.Clean(uri));
}

internal static class Xiaomi
{
    internal static bool IsProduct(Uri page) => page.On("mi.com") && page.Path("/cz/product/[^/]+(?:/buy)?/?");

    /// <summary>The page is an advertisement, the pictures of the product are only in the data of the shop.</summary>
    internal static string DataAddress(Uri page) => "https://ams-go.buy.mi.com/cz/v2/item/productdetail?tag=" + page.Parts()[2] + "&from=pc";

    internal static IReadOnlyList<string> ReadData(Uri page, JsonElement data)
    {
        if (data.Get("data")?.Get("item_detail") is not { } detail) return [];
        var resources = detail.Get("resource_list").Items()
            .Concat(detail.Get("spu_list").Items().SelectMany(group => group.Get("item_list").Items()).SelectMany(item => item.Get("resource_list").Items()));
        return Makers.Collect(page, resources.Where(item => item.Get("type")?.Text() == "image").Select(item => item.Get("src")?.Text()), uri => Addresses.Clean(uri));
    }
}

internal static class Karcher
{
    internal static bool IsProduct(Uri page) => page.On("karcher.com", "kaercher.com") && page.Path(@"/(?:[a-z]{2}/){1,2}(?:[^/]+/)+[^/]+-\d{8}\.html");

    /// <summary>The web shows one picture of the product and the photos of its features. Pictograms and accessories are left out.</summary>
    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        var document = Html.Parse(html);
        return Makers.Collect(page, document.QuerySelectorAll("#featurebenefits img").Select(Makers.Source)
            .Prepend(document.QuerySelector("meta[property='og:image']")?.GetAttribute("content")), uri => uri.IdnHost == "s1.kaercher-media.com" &&
            uri.Path(@"/mam/[^/]+/mainproduct/.+|/images/pim/(?!picto)[^/]+", RegexOptions.IgnoreCase) ? Addresses.Clean(uri) : null);
    }
}

internal static class RussellHobbs
{
    internal static bool IsProduct(Uri page) => Regex.IsMatch(page.IdnHost, @"^(?:[a-z]{2}|www)\.russellhobbs\.com$", RegexOptions.IgnoreCase) && page.Path("/product/[^/]+/?");

    /// <summary>The pictures are backgrounds of the slides. The slide of a video has only its title picture.</summary>
    internal static IReadOnlyList<string> Read(Uri page, string html) => Makers.Collect(page, Html.Parse(html).QuerySelectorAll("#productGallery .gallery-top .swiper-slide")
        .Select(node => Regex.Match(node.GetAttribute("style") ?? "", @"background-image\s*:\s*url\(\s*[""']?(.+?)[""']?\s*\)\s*(?:;|$)", RegexOptions.IgnoreCase).Groups[1].Value),
        uri => uri.IdnHost == "cdn-img.russellhobbs.com" && !uri.AbsolutePath.Contains("/Videos/", StringComparison.OrdinalIgnoreCase) ? Addresses.Clean(uri) : null);
}

internal static class IRobot
{
    internal static bool IsProduct(Uri page) => page.On("irobot.cz", "irobot.sk") && page.Path("/produkt/[^/]+(?:/specifikace)?/?");

    /// <summary>Accessories have one picture. A robot has an advertising page: its picture and the photos of its features, without the overview, the pictograms and the phone with the application.</summary>
    internal static IReadOnlyList<string> Read(Uri page, string html) => Makers.Collect(page, Html.Parse(html)
        .QuerySelectorAll(".product-spec-layout__c1 img, img.promo__key-media, .media-text img").Where(Makers.Own).Select(Makers.Source), uri => uri.On("irobot.cz", "irobot.sk") &&
            uri.Path("/app/uploads/.+" + Addresses.Images, RegexOptions.IgnoreCase) && !Regex.IsMatch(uri.AbsolutePath, "summary|alexa|onboarding|stage-system", RegexOptions.IgnoreCase)
                ? Addresses.Clean(uri, Regex.Replace(uri.AbsolutePath, @"-(?:\d+x\d+-c-default|790x650)(?=\.\w+$)", "")) : null);
}

/// <summary>Shops of De'Longhi, Braun, Kenwood and Nutribullet are one system.</summary>
internal static class DeLonghiGroup
{
    internal static Func<Uri, bool> IsProduct(string host) => page => page.On(host) && page.Path("/[a-z]{2}-[a-z]{2}/(?:p/[^/]+/[^/]+|[^/]+/p/[^/]+)/?");

    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        string model = Uri.UnescapeDataString(page.LastPart());
        if (model.EndsWith(".html", StringComparison.OrdinalIgnoreCase)) model = model[..^5];
        var document = Html.Parse(html);
        var shown = Makers.Collect(page, document.QuerySelectorAll(".swiper-slide [id^='swatch-content-'] img")
            .Where(node => node.Closest("[id^='swatch-content-']")!.Id == "swatch-content-" + model).Select(Makers.Source), Picture);
        if (shown.Count > 0) return shown;
        // The data of the page have the same pictures, only without the photos that fill the whole slide.
        return Makers.Collect(page, Html.Scripts(document, "script#mobify-data").SelectMany(Groups).Where(group => group.Get("viewType")?.Text() == "large" &&
                group.Get("variationAttributes").Items().Any(item => item.Get("id")?.Text() == "subModelIdentifier" && item.Get("values").Items().Any(value => value.Get("value")?.Text() == model)))
            .SelectMany(group => group.Get("images").Items()).Select(image => image.Get("link")?.Text()), Picture);
    }

    private static string? Picture(Uri uri) => uri.IdnHost is "dam.delonghi.com" or "dam.delonghigroup.com" ? Addresses.Clean(uri) : null;

    private static IEnumerable<JsonElement> Groups(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => value.EnumerateArray().SelectMany(Groups),
        JsonValueKind.Object => value.EnumerateObject().SelectMany(part => part.Name == "imageGroups" ? part.Value.ValueKind == JsonValueKind.Array ? part.Value.EnumerateArray() : [] : Groups(part.Value)),
        _ => []
    };
}

internal static class GroupeSeb
{
    internal static bool IsTefal(Uri page) => page.On("tefal.cz", "tefal.sk") && page.Path(@"/p/[^/]+/\d+/?|/[^/.]+-\w*\d\w*[^/.]*/?");
    internal static Func<Uri, bool> IsProduct(params string[] hosts) => page => page.On(hosts) && page.Path(@"/(?:[^/]+/)+p/\d+/?");

    /// <summary>The query only resizes the picture, without it the server gives the original. Other pictures of the page belong to similar products.</summary>
    internal static IReadOnlyList<string> ReadTefal(Uri page, string html) => Makers.Collect(page, GalleryDetection.Hyva(page, Html.Parse(html)), uri => Addresses.Clean(uri, query: false));

    /// <summary>The gallery can start with a badge of a new product.</summary>
    internal static IReadOnlyList<string> Read(Uri page, string html) => Makers.Collect(page, Html.Parse(html).QuerySelectorAll("#CarouselDetailProductBig img:not(.p-badge)").Select(Makers.Source),
        uri => uri.IdnHost == page.IdnHost && uri.AbsolutePath.StartsWith("/medias/", StringComparison.Ordinal) || uri.IdnHost == "dam.groupeseb.com" ? Addresses.Clean(uri) : null);
}

internal static class Sencor
{
    internal static bool IsProduct(Uri page) => page.On("sencor.cz", "sencor.sk") && page.Path(@"/[^/]+/[^/]*\d[^/]*/?");

    /// <summary>The detection finds every picture twice, the second time as a preview.</summary>
    internal static IReadOnlyList<string> Read(Uri page, string html) => Makers.Collect(page, GalleryDetection.FromPage(page, html).Images,
        uri => uri.AbsolutePath.Contains("-eighty.", StringComparison.Ordinal) ? null : Addresses.Clean(uri));
}

internal static class Dyson
{
    internal static bool IsProduct(Uri page) => page.On("dyson.cz", "dyson.sk") && page.Path(@"/(?:[^/]+/)*[^/]*\d[^/]*/?");

    /// <summary>The picture server makes any size, the page asks for the width of the window.</summary>
    internal static IReadOnlyList<string> Read(Uri page, string html) => Makers.Collect(page, GalleryDetection.FromPage(page, html).Images, uri =>
        uri.IdnHost.EndsWith(".assetsadobe2.com", StringComparison.Ordinal) && uri.AbsolutePath.StartsWith("/is/image/", StringComparison.Ordinal)
            ? Addresses.Clean(uri, query: false) + "?wid=2000&hei=2000&fit=constrain,0" : Addresses.Clean(uri));
}

internal static class SharkNinja
{
    private const string Automatic = "/f_auto/q_auto/";

    internal static bool IsProduct(Uri page) => page.On("sharkninja.cz", "sharkninja.sk") && page.Path(@"/(?:[^/]+/)*[A-Za-z0-9]+\.html");

    internal static IReadOnlyList<string> Read(Uri page, string html) => Makers.Collect(page, Html.Parse(html).QuerySelectorAll("img[data-gallery-src]").Select(node => node.GetAttribute("data-gallery-src")),
        uri => uri.IdnHost == "assets.sharkninja.com" ? Addresses.Clean(uri) : null);

    internal static string? Smaller(string address) => address.Contains(Automatic, StringComparison.Ordinal) ? address.Replace(Automatic, Automatic + "c_limit,w_2000/", StringComparison.Ordinal) : null;
}

internal static class Makers
{
    internal static List<string> Collect(Uri page, IEnumerable<string?> values, Func<Uri, string?> accept)
    {
        var images = new List<string>();
        foreach (string? value in values) if (Addresses.Resolve(page, value) is { } uri && accept(uri) is { } address) images.AddNew(address);
        return images;
    }

    /// <summary>A picture that waits for scrolling has its address aside.</summary>
    internal static string? Source(IElement node) => node.GetAttribute("data-src") is { Length: > 0 } waiting ? waiting : node.GetAttribute("src");

    internal static bool Own(IElement node)
    {
        for (var parent = (IElement?)node; parent != null && parent.LocalName != "body"; parent = parent.ParentElement)
            if (GalleryDetection.Elsewhere(parent, parent.ClassName + " " + parent.Id)) return false;
        return true;
    }
}
