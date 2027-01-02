using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace RadimHub.Harvester;

/// <summary>Gallery found without a rule for the web. Method says how, so that the result can be marked for checking.</summary>
public sealed record DetectedGallery(string Method, IReadOnlyList<string> Images)
{
    public static DetectedGallery None { get; } = new("nenalezeno", []);

    /// <summary>Shop platform that was recognized, or null when the gallery was found only by the general search.</summary>
    public string? Platform => GalleryDetection.Platforms.Contains(Method) ? Method : null;
    /// <summary>The platform gave the whole gallery in the right order in three different shops, so the result needs no check.</summary>
    public bool Verified => GalleryDetection.Verified.Contains(Method);
}

/// <summary>Finds a product gallery on an unknown web: shop platform, product data for search engines, then a photo gallery with links.</summary>
public static class GalleryDetection
{
    internal static readonly string[] Platforms = ["Shoptet", "WooCommerce", "Upgates", "Eshop-rychle", "Webareal", "Magento", "PrestaShop", "OpenCart", "Webnode", "Shopify"];
    internal static readonly string[] Verified = ["Shoptet", "WooCommerce", "Upgates", "PrestaShop"];

    private const string Picture = @"\.(?:jpe?g|png|webp|avif|tiff?|bmp)(?:\.aspx)?$";

    /// <summary>Public product data of Shopify, or null when the page is not a Shopify product.</summary>
    internal static string? DataAddress(Uri page, string html)
    {
        if (!html.Contains("cdn.shopify.com", StringComparison.OrdinalIgnoreCase) && !html.Contains("/cdn/shop/", StringComparison.OrdinalIgnoreCase)) return null;
        var product = Regex.Match(page.AbsolutePath, "^((?:/[a-z]{2}(?:-[a-z]{2})?)?)(?:/collections/[^/]+)?(/products/[^/.]+)/?$", RegexOptions.IgnoreCase);
        return product.Success ? "https://" + page.Authority + product.Groups[1].Value + product.Groups[2].Value + ".js" : null;
    }

    internal static DetectedGallery FromData(Uri page, JsonElement data)
    {
        var images = new List<string>();
        foreach (var item in data.Get("images").Items())
            if (Addresses.Resolve(page, item.Text()) is { } uri) images.AddNew(Addresses.Clean(uri));
        return images.Count > 0 ? new("Shopify", images) : DetectedGallery.None;
    }

    public static DetectedGallery FromPage(Uri page, string html)
    {
        var document = Html.Parse(html);
        foreach (var (name, read) in new (string, Func<Uri, IHtmlDocument, List<string>>)[]
            { ("Shoptet", Shoptet), ("WooCommerce", WooCommerce), ("Upgates", Upgates), (html.Contains("webareal", StringComparison.OrdinalIgnoreCase) ? "Webareal" : "Eshop-rychle", Webareal),
              ("Magento", Magento), ("Magento", Hyva), ("PrestaShop", PrestaShop), ("OpenCart", OpenCart), ("Webnode", Webnode) })
            if (read(page, document) is { Count: > 0 } images) return new(name, images);

        IReadOnlyList<string> described = Html.ProductImages(page, document, uri => Addresses.Clean(uri));
        described = described.DistinctBy(address => ShownGallery.Identity(new(address))).ToList();
        var linked = Linked(page, document);
        var main = described.Append(document.QuerySelector("meta[property='og:image']")?.GetAttribute("content"));
        var shown = ShownGallery.Read(page, document, main.Select(address => Addresses.Resolve(page, address)).OfType<Uri>().ToArray());
        // Previews beside the links to the full pictures are often stored under other names.
        var best = shown.Count > linked.Count && !(linked.Count > 1 && shown.Count <= 2 * linked.Count + 1 && linked.All(shown.Contains)) ? shown : linked;
        bool reduced = described.Any(address => ShownGallery.Size(new(address)) != null);
        if (best.Count > described.Count || reduced && best.Count > 1 && best.Count == described.Count) return new("galerie na stránce", best);
        if (described.Count > 0) return new("údaje o produktu", described);
        return Addresses.Resolve(page, document.QuerySelector("meta[property='og:type'][content='product' i]") == null ? null :
            document.QuerySelector("meta[property='og:image']")?.GetAttribute("content")) is { } only
            ? new("jen hlavní obrázek", [Addresses.Clean(only)]) : DetectedGallery.None;
    }

    private static List<string> Shoptet(Uri page, IHtmlDocument document)
    {
        var gallery = Read("a.cbox-gal");
        return gallery.Count > 0 ? gallery : Read("a.p-main-image").Take(1).ToList();

        List<string> Read(string selector)
        {
            var images = new List<string>();
            foreach (var node in document.QuerySelectorAll(selector))
                if (Addresses.Resolve(page, node.GetAttribute("data-href") ?? node.GetAttribute("href")) is { IdnHost: "cdn.myshoptet.com" } uri &&
                    Regex.IsMatch(uri.AbsolutePath, "/user/shop/(?:big|orig)/", RegexOptions.IgnoreCase))
                    images.AddNew(Addresses.Clean(uri, uri.AbsolutePath.Replace("/user/shop/big/", "/user/shop/orig/"), query: false));
            return images;
        }
    }

    private static List<string> WooCommerce(Uri page, IHtmlDocument document) => Collect(page,
        document.QuerySelectorAll(".woocommerce-product-gallery__image").Select(node =>
            node.QuerySelector("[data-large_image]")?.GetAttribute("data-large_image") ?? node.QuerySelector("a[href]")?.GetAttribute("href")));

    private static List<string> Magento(Uri page, IHtmlDocument document) => Collect(page,
        Html.Scripts(document, "script[type='text/x-magento-init']").Where(root => root.ValueKind == JsonValueKind.Object)
            .SelectMany(root => root.EnumerateObject()).Where(part => part.Name.Contains("gallery-placeholder", StringComparison.Ordinal))
            .SelectMany(part => (part.Value.Get("mage/gallery/gallery")?.Get("data")).Items())
            .Where(item => item.Get("type")?.Text() is null or "image")
            .Select(item => item.Get("full")?.Text() is { Length: > 0 } full ? full : item.Get("img")?.Text()));

    /// <summary>The Hyvä theme of Magento keeps the gallery in a script and draws it later, so the page itself shows only pictures of other products.</summary>
    internal static List<string> Hyva(Uri page, IHtmlDocument document)
    {
        foreach (var script in document.QuerySelectorAll("script"))
        {
            string text = script.TextContent;
            if (!text.Contains("initGallery", StringComparison.Ordinal) || Regex.Match(text, "\"initialImages\"\\s*:\\s*(?=\\[)") is not { Success: true } start) continue;
            try
            {
                // Only the list is read, the rest of the script is not data.
                var reader = new Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(text[(start.Index + start.Length)..]), isFinalBlock: false, default);
                if (!JsonDocument.TryParseValue(ref reader, out var data)) continue;
                using (data)
                    return Collect(page, ((JsonElement?)data.RootElement).Items().Where(item => item.Get("type")?.Text() is null or "image")
                        .OrderBy(item => item.Get("isMain")?.ValueKind == JsonValueKind.True ? 0 : 1)
                        .Select(item => item.Get("full")?.Text() is { Length: > 0 } full ? full : item.Get("img")?.Text()));
            }
            catch (JsonException) { }
        }
        return [];
    }

    private static List<string> PrestaShop(Uri page, IHtmlDocument document)
    {
        var pictures = new List<string>();
        // The window with large pictures repeats the gallery, often in a bigger version. The number says which picture it is.
        foreach (string address in PrestaShopAll(page, document))
        {
            string number = Number(address);
            int known = number.Length == 0 ? -1 : pictures.FindIndex(other => Number(other) == number);
            if (known < 0) pictures.AddNew(address);
            else if (address.Contains("-thickbox_", StringComparison.Ordinal)) pictures[known] = address;
        }
        return pictures;

        static string Number(string address) => Regex.Match(address, @"/(\d+)-[a-z0-9_]+/[^/]+$", RegexOptions.IgnoreCase).Groups[1].Value;
    }

    private static List<string> PrestaShopAll(Uri page, IHtmlDocument document) => Collect(page,
        document.QuerySelectorAll(".product-images [data-image-large-src], .images-container [data-image-large-src]").Where(Own).Select(node => node.GetAttribute("data-image-large-src"))
            // Version 1.6 has the large pictures in links of the previews.
            .Concat(document.QuerySelectorAll("#views_block #thumbs_list a[href]").Select(node => node.GetAttribute("href"))));

    private static List<string> Upgates(Uri page, IHtmlDocument document) => Collect(page,
        document.QuerySelectorAll("[data-lb-url][data-lb-group^='product-']").Where(Own).Select(node => node.GetAttribute("data-lb-url"))
            .Where(address => address?.Contains("cdn-upgates.com/", StringComparison.OrdinalIgnoreCase) == true));

    /// <summary>Eshop-rychle and Webareal are one system. The file name says the product: _vyr_ID is the main picture, _vyrp11_ID the next ones, _vyrn_ID a preview.</summary>
    private static List<string> Webareal(Uri page, IHtmlDocument document)
    {
        const string file = @"/fotky\d+/fotos/_vyr";
        string? main = Html.ProductImages(page, document, uri => uri.AbsoluteUri).Append(Meta(document))
            .Concat(document.QuerySelectorAll("img[src]").Where(Own).Select(node => node.GetAttribute("src")))
            .FirstOrDefault(address => address != null && Regex.IsMatch(address, file + @"_\d"));
        if (main == null) return [];
        string id = Regex.Match(page.AbsolutePath, @"-d(\d+)\.html?$").Groups[1].Value;
        if (id.Length == 0 || !Regex.IsMatch(main, file + "_" + id)) id = Regex.Match(main, file + @"_(\d+)").Groups[1].Value;
        return Collect(page, document.QuerySelectorAll("a[href], img[src], [data-image-url]").Where(Own)
            .Select(node => node.GetAttribute("data-image-url") ?? node.GetAttribute("href") ?? node.GetAttribute("src"))
            .Where(address => address != null && Regex.IsMatch(address, file + @"p\d+_" + id)).Prepend(main));
    }

    private static List<string> OpenCart(Uri page, IHtmlDocument document) =>
        document.QuerySelector("[href*='catalog/view/'], [src*='catalog/view/'], [href*='route=product/']") == null ? [] : Collect(page,
            document.QuerySelectorAll(".thumbnails a[href], .image.magnific-popup a[href], .image-additional a[href]").Where(Own).Select(node => node.GetAttribute("href"))
                .Where(address => address?.Contains("/image/", StringComparison.OrdinalIgnoreCase) == true));

    /// <summary>The present system has the gallery in prd-gal, the older one in the photos of the product detail.</summary>
    private static List<string> Webnode(Uri page, IHtmlDocument document) =>
        document.QuerySelector("[src*='cdnwnd.com/'], [href*='cdnwnd.com/']") == null ? [] : Collect(page,
            document.QuerySelectorAll(".prd-gal a[href], .detail .photos a.thumbnail[href]").Where(Own).Select(node => node.GetAttribute("href")));

    private static string? Meta(IHtmlDocument document) => document.QuerySelector("meta[property='og:image']")?.GetAttribute("content");

    private static bool Own(IElement node)
    {
        for (var parent = (IElement?)node; parent != null && parent.LocalName != "body"; parent = parent.ParentElement)
            if (Elsewhere(parent, parent.ClassName + " " + parent.Id)) return false;
        return true;
    }

    /// <summary>Links to pictures inside one gallery. The gallery with the most pictures wins, the first one on a tie.</summary>
    private static List<string> Linked(Uri page, IHtmlDocument document)
    {
        var groups = new List<(object Key, List<string> Images)>();
        foreach (var link in document.QuerySelectorAll("a[href]"))
        {
            if (Addresses.Resolve(page, link.GetAttribute("href")) is not { } uri || !Regex.IsMatch(uri.AbsolutePath, Picture, RegexOptions.IgnoreCase)) continue;
            IElement? gallery = null;
            bool other = false;
            for (var node = (IElement?)link; node != null && !other; node = node.ParentElement)
            {
                string mark = node.ClassName + " " + node.Id;
                other = Elsewhere(node, mark);
                if (node != link && Regex.IsMatch(mark, "gallery|galerie|product-?(?:image|photo|media)|carousel|slider|swiper", RegexOptions.IgnoreCase)) gallery = node;
            }
            object? key = link.GetAttribute("data-fancybox") ?? link.GetAttribute("data-lightbox") ?? link.GetAttribute("data-gallery") ?? (object?)gallery;
            if (other || key == null) continue;
            int at = groups.FindIndex(group => group.Key.Equals(key));
            if (at < 0) { groups.Add((key, [])); at = groups.Count - 1; }
            groups[at].Images.AddNew(Addresses.Clean(uri));
        }
        return groups.Select(group => group.Images).MaxBy(images => images.Count) ?? [];
    }

    /// <summary>Parts of a page whose pictures do not belong to the product.</summary>
    internal static bool Elsewhere(IElement node, string mark) => node.LocalName is "header" or "footer" or "nav" ||
        Regex.IsMatch(mark, "related|recommend|similar|upsell|cross-?sell|review|accessor|product-compare|podobn|souvisej", RegexOptions.IgnoreCase);

    private static List<string> Collect(Uri page, IEnumerable<string?> values)
    {
        var images = new List<string>();
        foreach (string? value in values)
            if (Addresses.Resolve(page, value) is { } uri && Regex.IsMatch(uri.AbsolutePath, Picture, RegexOptions.IgnoreCase)) images.AddNew(Addresses.Clean(uri));
        return images;
    }
}
