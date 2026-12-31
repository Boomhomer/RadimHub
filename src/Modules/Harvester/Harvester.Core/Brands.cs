using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RadimHub.Harvester;

// Rules follow the behaviour of FileDownload. Every rule reads only the gallery of the requested product.

internal static class Bsh
{
    internal static bool IsProduct(Uri page) => page.On("bosch-home.com", "siemens-home.bsh-group.com") &&
        page.Parts() is { Length: >= 2 } parts && parts.Contains("mkt-product");

    internal static IReadOnlyList<string> Read(Uri page, string html) => Html.ProductImages(page, html, uri =>
        Regex.IsMatch(uri.IdnHost, @"^media\d*\.bsh-group\.com$", RegexOptions.IgnoreCase) &&
        Regex.IsMatch(uri.AbsolutePath, Addresses.Images, RegexOptions.IgnoreCase) ? Addresses.Clean(uri) : null);
}

internal static class Samsung
{
    internal static bool IsProduct(Uri page) => page.On("samsung.com") && page.Parts() is { Length: >= 3 } parts && !parts[^1].StartsWith("all-", StringComparison.OrdinalIgnoreCase) &&
        parts[0].ToLowerInvariant() is "cz" or "uk" or "it" or "de" or "at" or "sk";

    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        var images = new List<string>();
        foreach (Match match in Regex.Matches(html, @"(?:https?:)?//images\.samsung\.com/is/(?:image|content)/samsung/p6pim/" +
            @"[^""'?$<>\s]+/gallery/[^""'?$<>\s]+", RegexOptions.IgnoreCase))
        {
            if (Addresses.Resolve(page, WebUtility.HtmlDecode(match.Value)) is not { } uri) continue;
            string path = uri.AbsolutePath;
            if (path.Contains("-thumb-", StringComparison.OrdinalIgnoreCase) || path.Contains("/is/content/", StringComparison.OrdinalIgnoreCase) &&
                !Regex.IsMatch(path, @"\.(?:webp|jpe?g|png|gif|tiff?)$", RegexOptions.IgnoreCase)) continue;
            // Without a preset the server returns the original picture.
            images.AddNew(Addresses.Clean(uri, query: false));
        }
        return images;
    }
}

internal static class Lg
{
    internal static bool IsProduct(Uri page) => page.On("lg.com") && page.Path(@"/cz/(?:[a-z0-9-]+/){1,3}[a-z0-9-]*\d[a-z0-9-]*/?");

    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        var images = new List<string>();
        foreach (var node in Html.Parse(html).QuerySelectorAll(".c-gallery__item"))
        {
            string? large = node.GetAttribute("data-large-d");
            if (Addresses.Resolve(page, string.IsNullOrEmpty(large) ? node.GetAttribute("data-large-m") : large) is not { } uri || !uri.On("lg.com")) continue;
            string path = Regex.Split(uri.AbsolutePath, "/jcr(?::|%3A)content/", RegexOptions.IgnoreCase)[0];
            if (path.StartsWith("/content/dam/", StringComparison.Ordinal) && Regex.IsMatch(path, @"\.(?:jpe?g|png|webp|tiff?)$", RegexOptions.IgnoreCase))
                images.AddNew("https://www.lg.com" + path);
        }
        return images;
    }
}

internal static class Whirlpool
{
    internal static bool IsProduct(Uri page) => page.On("whirlpool.cz") && page.Parts() is { Length: >= 3 } parts &&
        parts[0].Equals("w", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(parts[^1], @"^\d{10,14}$");

    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        var start = Regex.Match(html, @"<div\b[^>]*class\s*=\s*[""'][^""']*\bm-slider--gallery-content\b[^""']*[""'][^>]*>", RegexOptions.IgnoreCase);
        if (!start.Success) return [];
        string gallery = html[(start.Index + start.Length)..];
        var end = Regex.Match(gallery, @"<div\b[^>]*class\s*=\s*[""'][^""']*\bm-gallery__selector\b[^""']*[""'][^>]*>", RegexOptions.IgnoreCase);
        return Images(page, Html.Parse(end.Success ? gallery[..end.Index] : gallery).QuerySelectorAll("img"));
    }

    internal static IReadOnlyList<string> Images(Uri page, IEnumerable<AngleSharp.Dom.IElement> nodes)
    {
        var images = new List<string>();
        foreach (var node in nodes)
            if (Original(Addresses.Resolve(page, node.GetAttribute("data-src") is { Length: > 0 } lazy ? lazy : node.GetAttribute("src"))) is { } image)
                images.AddNew(image);
        return images;
    }

    /// <summary>Turns a public THRON preview into the address of the original picture.</summary>
    private static string? Original(Uri? uri)
    {
        if (uri == null || !uri.IdnHost.Equals("digitalassets-cdn.thron.com", StringComparison.OrdinalIgnoreCase)) return null;
        var match = Regex.Match(uri.AbsolutePath,
            @"^(/delivery/public/thumbnail/digitalassets/pi-[A-Za-z0-9-]+/[A-Za-z0-9_-]+/std/)[^/]+(/[^/]+)$", RegexOptions.IgnoreCase);
        return match.Success ? "https://digitalassets-cdn.thron.com" + match.Groups[1].Value + "original" + match.Groups[2].Value : null;
    }
}

internal static class Indesit
{
    internal static bool IsProduct(Uri page) => page.On("indesit.cz") && page.Path(@"/i/[^/]+/f\d+/?");

    internal static IReadOnlyList<string> Read(Uri page, string html) =>
        Whirlpool.Images(page, Html.Parse(html).QuerySelectorAll("div.m-details-gallery__main-slider img"));
}

internal static class Gorenje
{
    private static readonly Dictionary<string, (string Root, string Site, string Language, string Currency)> Markets = new()
    {
        ["cz.gorenje.com"] = ("spotrebice", "gorenje-cz", "cs", "CZK"), ["sk.gorenje.com"] = ("spotrebice", "gorenje-sk", "sk", "EUR"),
        ["international.gorenje.com"] = ("products", "gorenje-int", "en_EN", "EUR"), ["al.gorenje.com"] = ("produktet", "gorenje-al", "sq", "ALL"),
        ["rs.gorenje.com"] = ("proizvodi", "gorenje-rs", "sr", "RSD")
    };

    internal static bool IsProduct(Uri page) => Markets.TryGetValue(page.IdnHost.ToLowerInvariant(), out var market) &&
        page.Path("/" + market.Root + @"/(?:[^/]+/)+p/\d+/?");

    internal static string? DataAddress(Uri page) => Markets.TryGetValue(page.IdnHost.ToLowerInvariant(), out var market) ?
        ProductData.Address(market.Site, page.LastPart(), market.Language, market.Currency) : null;

    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        var images = new List<string>();
        foreach (var node in Html.Parse(html).QuerySelectorAll("div.product-gallery-popup a.product-gallery-popup__thumb[data-category='pgp-change-image']"))
            if (Image(Addresses.Resolve(page, node.GetAttribute("data-action"))) is { } image) images.AddNew(image);
        return images;
    }

    internal static IReadOnlyList<string> ReadData(Uri page, JsonElement data)
    {
        var chosen = new SortedDictionary<int, string>();
        foreach (var (index, uri) in ProductData.Gallery(page, data))
            if (Image(uri) is { } image && Regex.IsMatch(uri.AbsolutePath, @"(?:-1200Wx1200H|_1200x1200)(?:\.|$)", RegexOptions.IgnoreCase))
                chosen.TryAdd(index, image);
        return chosen.Values.Distinct().ToArray();
    }

    // The query belongs to the picture on the media server, so it stays.
    private static string? Image(Uri? uri) => uri != null &&
        (uri.IdnHost.Equals("gor.hgecdn.net", StringComparison.OrdinalIgnoreCase) &&
            uri.Path(@"/medias/(?:[^/]+\.(?:jpe?g|png|webp)|[^/.]+-1200Wx1200H)", RegexOptions.IgnoreCase) ||
         uri.IdnHost.Equals("c.hgecdn.net", StringComparison.OrdinalIgnoreCase) &&
            uri.Path(@"/export/[^/]+_1200x1200\.(?:jpe?g|png|webp)", RegexOptions.IgnoreCase)) ? Addresses.Clean(uri) : null;
}

/// <summary>Public product data shared by the Gorenje and Hisense shops.</summary>
internal static class ProductData
{
    internal static string Address(string site, string code, string language, string currency) =>
        $"https://api-storefront.hisense.com/ggcommercewebservices/v2/{site}/products/{code}?fields=FULL&lang={language}&curr={currency}";

    internal static IEnumerable<(int Index, Uri Address)> Gallery(Uri page, JsonElement data)
    {
        if (data.Get("code")?.Text() != page.LastPart()) yield break;
        foreach (var item in data.Get("images").Items())
            if (item.Get("imageType")?.Text() == "GALLERY" && item.Get("galleryIndex") is { ValueKind: JsonValueKind.Number } number &&
                number.TryGetInt32(out int index) && index >= 0 && Addresses.Resolve(page, item.Get("url")?.Text()) is { } uri)
                yield return (index, uri);
    }
}

internal static class Hisense
{
    // The Italian shop is left out, FileDownload needs a browser for it.
    private static readonly Dictionary<string, (string Site, string Language, string Currency)> Markets = new()
    {
        ["cz.hisense.com"] = ("hisense-cz", "cs", "CZK"), ["sk.hisense.com"] = ("hisense-sk", "sk", "EUR"), ["de.hisense.com"] = ("hisense-de", "de", "EUR")
    };

    internal static bool IsProduct(Uri page) => Markets.ContainsKey(page.IdnHost.ToLowerInvariant()) &&
        page.Path(@"/(?:produkty|produkte|c)/.+/p/\d+/?", RegexOptions.IgnoreCase);

    internal static string? DataAddress(Uri page) => Markets.TryGetValue(page.IdnHost.ToLowerInvariant(), out var market) ?
        ProductData.Address(market.Site, page.LastPart(), market.Language, market.Currency) : null;

    internal static IReadOnlyList<string> ReadData(Uri page, JsonElement data)
    {
        var chosen = new SortedDictionary<int, (string Address, string Identity, long Size)>();
        foreach (var (index, uri) in ProductData.Gallery(page, data))
            if (Image(uri) is { } image && (!chosen.TryGetValue(index, out var current) || image.Size > current.Size)) chosen[index] = image;
        return chosen.Values.DistinctBy(image => image.Identity).Select(image => image.Address).ToArray();
    }

    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        var gallery = Regex.Match(html, @"<cx-product-images\b[^>]*>(.*?)</cx-product-images\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var order = new List<string>();
        var chosen = new Dictionary<string, (string Address, string Identity, long Size)>();
        foreach (Match match in Regex.Matches(gallery.Groups[1].Value, @"https?://[^\s""'<>,]+", RegexOptions.IgnoreCase))
        {
            if (Image(Addresses.Resolve(page, WebUtility.HtmlDecode(match.Value).Replace("\\/", "/"))) is not { } image) continue;
            if (!chosen.TryGetValue(image.Identity, out var current)) order.Add(image.Identity);
            else if (image.Size <= current.Size) continue;
            chosen[image.Identity] = image;
        }
        return order.Select(identity => chosen[identity].Address).ToArray();
    }

    /// <summary>The same picture is offered in several sizes. Identity is its name without the size.</summary>
    private static (string Address, string Identity, long Size)? Image(Uri? uri)
    {
        if (uri == null) return null;
        string path = uri.AbsolutePath, host = uri.IdnHost.ToLowerInvariant();
        bool export = host == "c.hgecdn.net" && path.StartsWith("/export/", StringComparison.OrdinalIgnoreCase);
        if (!export && !(host == "hisense-static.hgecdn.net" && path.StartsWith("/img/w_full/medias/", StringComparison.OrdinalIgnoreCase)) &&
            !(host == "hisense.hgecdn.net" && path.StartsWith("/medias/", StringComparison.OrdinalIgnoreCase))) return null;
        var size = new Regex(export ? @"_(\d{1,6})x(\d{1,6})(?=\.[^.]+$)" : @"-(\d{1,6})Wx(\d{1,6})H-", RegexOptions.IgnoreCase);
        string name = path[(path.LastIndexOf('/') + 1)..];
        var match = size.Match(name);
        long area = match.Success ? long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * long.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
        return (Addresses.Clean(uri), size.Replace(name, "-{size}-", 1).ToLowerInvariant(), area);
    }
}

internal static class Haier
{
    // The second form is the older address of the same products.
    internal static bool IsProduct(Uri page) => page.On("haier-europe.com", "hoover-home.com") &&
        page.Path(@"/[a-z]{2}_[A-Z]{2}/(?:products/\d+-[^/]+|[^/]+/\d{6,}/[^/]+)/?");

    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        var images = new List<string>();
        string code = Regex.Match(page.AbsolutePath, @"/(\d+)[-/]").Groups[1].Value;
        foreach (var node in Html.Parse(html).QuerySelectorAll("img"))
        {
            if (!node.ClassList.Contains("product-media__image") && !(node.GetAttribute("alt")?.StartsWith(code + " - #", StringComparison.Ordinal) == true &&
                Ancestors(node).Any(parent => parent.ClassList.Any(name => name.StartsWith("rd-pd-gallery", StringComparison.Ordinal))))) continue;
            if (Addresses.Resolve(page, node.GetAttribute("data-src") is { Length: > 0 } lazy ? lazy : node.GetAttribute("src")) is not { } uri ||
                !uri.On("haier-europe.com", "hoover-home.com", "candy-home.com") && uri.IdnHost != "cdn.shopify.com" ||
                !Regex.IsMatch(uri.AbsolutePath, "/cdn/shop/(?:files|products)/|/s/files/") ||
                !Regex.IsMatch(uri.AbsolutePath, @"\.(?:jpe?g|png|webp)$", RegexOptions.IgnoreCase)) continue;
            // Without the size the media server returns the full picture.
            string query = string.Join('&', uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Where(part => part.Split('=')[0].ToLowerInvariant() is not ("width" or "height" or "crop")));
            images.AddNew(Addresses.Clean(uri, query: false) + (query.Length > 0 ? "?" + query : ""));
        }
        return images;
    }

    private static IEnumerable<AngleSharp.Dom.IElement> Ancestors(AngleSharp.Dom.IElement node)
    { for (var parent = node; parent != null; parent = parent.ParentElement) yield return parent; }
}

internal static class Liebherr
{
    internal static string? Smaller(string address) => address.EndsWith("/original/", StringComparison.Ordinal) ? address[..^"original/".Length] + "web/" : null;

    internal static bool IsProduct(Uri page) => page.On("liebherr.com") && page.Path(@"/[a-z]{2}-[a-z]{2}/p/[^/]+-\d+/?");

    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        var images = new List<string>();
        foreach (var root in Html.Scripts(Html.Parse(html), "script#__NEXT_DATA__"))
            foreach (var component in root.Get("props")?.Get("pageProps")?.Get("pageModel")?.Get("components")?.Get("additionalContent").Items() ?? [])
                foreach (var group in (component.Get("product")?.Get("assetGroups")).Items().Where(group => group.Get("groupTypeId")?.Text() == "product_gallery"))
                    foreach (var asset in group.Get("assets").Items())
                    {
                        if (asset.Get("mimeTypeDisplayName")?.Text()?.ToUpperInvariant() is not ("JPG" or "JPEG" or "PNG" or "WEBP" or "TIFF" or "TIF" or "BMP" or "GIF") ||
                            Addresses.Resolve(page, asset.Get("url")?.Text()) is not { IdnHost: "assets-cdn.liebherr.com" } uri) continue;
                        var version = Regex.Match(uri.AbsolutePath, "^/versions/([0-9a-fA-F-]{36})/(?:web|original)/$");
                        if (version.Success) images.AddNew($"https://assets-cdn.liebherr.com/versions/{version.Groups[1].Value}/original/");
                    }
        return images;
    }
}

internal static class Amica
{
    internal static bool IsProduct(Uri page) => page.On("amica-group.cz") && page.Path(@"/(?=[^/]*\d)[a-z0-9]+(?:-[a-z0-9]+)+/?");

    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        var images = new List<string>();
        foreach (var root in Html.Scripts(Html.Parse(html), "script[type='text/x-magento-init']").Where(root => root.ValueKind == JsonValueKind.Object))
            foreach (var part in root.EnumerateObject().Where(part => part.Name.Contains("gallery-placeholder", StringComparison.Ordinal)))
                foreach (var item in (part.Value.Get("mage/gallery/gallery")?.Get("data")).Items())
                {
                    if (item.Get("type") is { } type && type.Text() != "image") continue;
                    string? raw = item.Get("full")?.Text() is { Length: > 0 } full ? full : item.Get("img")?.Text();
                    if (Addresses.Resolve(page, raw) is { } uri && uri.On("amica-group.cz") &&
                        uri.Path(@"/media/catalog/product/.*\.(?:jpe?g|png|webp)", RegexOptions.IgnoreCase)) images.AddNew(Addresses.Clean(uri));
                }
        return images;
    }
}

internal static class Mora
{
    internal static bool IsProduct(Uri page) => page.On("mora.cz") && page.Path(@"/(?=[^/]*\d)[^/]+-[^/]+/?");

    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        var images = new List<string>();
        foreach (var node in Html.Parse(html).QuerySelectorAll(".product-gallery a.glightbox, a.glightbox.product-gallery"))
            if (Addresses.Resolve(page, node.GetAttribute("href")) is { } uri && uri.On("mora.cz") &&
                uri.AbsolutePath.StartsWith("/data/foto/", StringComparison.OrdinalIgnoreCase) &&
                Regex.IsMatch(uri.AbsolutePath, Addresses.Images, RegexOptions.IgnoreCase)) images.AddNew(Addresses.Clean(uri));
        return images;
    }
}

internal static class Lord
{
    internal static bool IsProduct(Uri page) => page.On("lord.eu") && page.AbsolutePath.Contains("/eshop/p/", StringComparison.Ordinal);

    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        int start = Index("class=\"product-detail-gallery", "class='product-detail-gallery", 0);
        if (start < 0) return [];
        int end = Index("class=\"product-detail__info\"", "class='product-detail__info'", start);
        var images = new List<string>();
        foreach (Match match in Regex.Matches(end > start ? html[start..end] : html[start..],
            @"(?:href|src|data-src|data-original|data-fancybox-href)\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase))
        {
            const string folder = "/uploads/products/gallery/";
            if (Addresses.Resolve(page, WebUtility.HtmlDecode(match.Groups[1].Value)) is not { } uri ||
                !Regex.IsMatch(uri.AbsolutePath, Addresses.Images, RegexOptions.IgnoreCase)) continue;
            int at = uri.AbsolutePath.IndexOf(folder, StringComparison.Ordinal);
            if (at < 0) continue;
            // A preview from the cache has the original in the gallery folder.
            bool cached = uri.AbsolutePath.Contains("/media/cache/", StringComparison.Ordinal);
            images.AddNew(cached ? Addresses.Clean(uri, uri.AbsolutePath[at..], query: false) : Addresses.Clean(uri));
        }
        return images;

        int Index(string first, string second, int from)
        {
            int found = html.IndexOf(first, from, StringComparison.Ordinal);
            return found < 0 ? html.IndexOf(second, from, StringComparison.Ordinal) : found;
        }
    }
}

internal static class Teka
{
    internal static string? Smaller(string address) => address.Contains("_SZ2.", StringComparison.Ordinal) ? address.Replace("_SZ2.", "_SZ1.", StringComparison.Ordinal) : null;

    internal static bool IsProduct(Uri page) => page.On("teka.com") && page.Path(@"/cs-cz/produkt/[^/]+_\d+/?");

    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        var images = new List<string>();
        foreach (var node in Html.Parse(html).QuerySelectorAll("ul#product-img-max img[data-fullscreen]"))
            if (Addresses.Resolve(page, node.GetAttribute("data-fullscreen")) is { } uri &&
                uri.IdnHost is "teka.b-cdn.net" or "teka-assets.b-cdn.net" or "d7rh5s3nxmpy4.cloudfront.net" &&
                Regex.IsMatch(uri.AbsolutePath, @"\.(?:png|jpe?g|webp)$", RegexOptions.IgnoreCase)) images.AddNew(Addresses.Clean(uri));
        return images;
    }
}

internal static class Eta
{
    internal static bool IsProduct(Uri page) => page.On("eta.cz") && page.Path(@"/(?:shop/)?[^/]+/p\d+/?");

    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        var images = new List<string>();
        foreach (var node in Html.Parse(html).QuerySelectorAll("dialog#popup-photo-gallery img"))
            if (Addresses.Resolve(page, node.GetAttribute("src")) is { } uri && uri.On("eta.cz") &&
                uri.Path(@"/image/(?:product|productgallery)/\d+x\d+/\d+\.(?:jpe?g|png|webp)", RegexOptions.IgnoreCase)) images.AddNew(Addresses.Clean(uri));
        return images;
    }
}

internal static class Beko
{
    internal static readonly IReadOnlyDictionary<string, string> Headers = new Dictionary<string, string>
    {
        ["Accept"] = "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8",
        ["Sec-Fetch-Dest"] = "document", ["Sec-Fetch-Mode"] = "navigate", ["Sec-Fetch-Site"] = "none", ["Sec-Fetch-User"] = "?1",
        ["Upgrade-Insecure-Requests"] = "1"
    };
    // Without these the picture server answers HTTP 403.
    internal static readonly IReadOnlyDictionary<string, string> ImageHeaders = new Dictionary<string, string>
    {
        ["Accept"] = "image/avif,image/webp,image/apng,image/svg+xml,image/*,*/*;q=0.8", ["Referer"] = "https://www.beko.com/",
        ["Sec-Fetch-Dest"] = "image", ["Sec-Fetch-Mode"] = "no-cors", ["Sec-Fetch-Site"] = "same-origin"
    };

    internal static bool IsProduct(Uri page) => page.On("beko.com") && page.Parts() is { Length: >= 3 } parts &&
        parts[..^1].Any(part => part.ToLowerInvariant() is "products" or "produkty" or "produse" or "producten" or "produkten");

    internal static Uri Address(Uri page) => page.AbsolutePath.StartsWith("/be-nl/produkten/", StringComparison.Ordinal) ?
        new UriBuilder(page) { Path = "/be-nl/producten/" + page.AbsolutePath["/be-nl/produkten/".Length..] }.Uri : page;

    internal static IReadOnlyList<string> Read(Uri page, string html)
    {
        var images = new List<string>();
        string text = WebUtility.HtmlDecode(html).Replace(@"\u002F", "/", StringComparison.OrdinalIgnoreCase).Replace(@"\/", "/");
        foreach (Match match in Regex.Matches(text, @"(?:(?:(?:https?:)?//(?:www\.)?beko\.com|(?<![A-Za-z0-9._~\-\]]))" +
            @"/content/dam/[^\s""'<>]*ProductCatalog/product-images/[^\s""'<>]+)", RegexOptions.IgnoreCase))
        {
            if (Addresses.Resolve(page, match.Value.TrimEnd('\\', ',', ';', ')', ']', '}')) is not { } uri || !uri.On("beko.com")) continue;
            var asset = Regex.Match(uri.AbsolutePath, @"^(.+?\.(?:jpe?g|png|webp|tiff?|bmp|gif))(?:/jcr(?::|%3A)content/renditions/[^/]+)?$", RegexOptions.IgnoreCase);
            if (asset.Success) images.AddNew(Addresses.Clean(uri, asset.Groups[1].Value + "/jcr%3Acontent/renditions/original", query: false));
        }
        return images;
    }
}

/// <summary>Electrolux and AEG have one web system.</summary>
internal static class Electrolux
{
    // Without Accept the picture server never answers.
    internal static readonly IReadOnlyDictionary<string, string> ImageHeaders = new Dictionary<string, string>(GalleryReader.OwnName) { ["Accept"] = "image/avif,image/webp,image/*,*/*;q=0.8" };

    internal static bool IsProduct(Uri page) => page.Parts() is { Length: >= 4 } parts && Regex.IsMatch(parts[^1], @"^(?=.*[a-z])(?=.*\d)[a-z0-9-]{5,30}$", RegexOptions.IgnoreCase);

    internal static IReadOnlyList<string> Read(Uri page, string html) => Html.ProductImages(page, html, uri =>
        uri.On("electrolux.cz", "electrolux.sk", "aeg.cz", "aeg.sk") && uri.Path("/services/eml/transform/WS_(?:PN|ZO2000)/[^/]+/[^/]+", RegexOptions.IgnoreCase) ? Addresses.Clean(uri, query: false) : null);
}
