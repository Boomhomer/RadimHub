using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace RadimHub.Harvester;

/// <summary>Pictures shown in the product gallery of a page. Every picture is taken once, in its largest offered version.</summary>
internal static class ShownGallery
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    // Attributes such as data-fullscreen, data-zoom-image or data-large-src hold the full picture.
    private const string Large = "^(?:href|data-.*(?:full|zoom|large|original|big|hires|image-url|pswp-src).*)$";
    private static readonly string[] Usual = ["data-pswp-src", "data-desktop-src", "data-src", "data-img", "src"];

    private sealed class Group(int marked)
    {
        internal int Marked { get; } = marked;
        internal List<string> Order { get; } = [];
        internal Dictionary<string, (Uri Address, int Size)> Pictures { get; } = [];
    }

    /// <summary>The gallery must contain the main picture of the product, or be marked as a product gallery.</summary>
    internal static List<string> Read(Uri page, IHtmlDocument document, IReadOnlyList<Uri> main)
    {
        var groups = new Dictionary<IElement, Group>();
        foreach (var node in document.QuerySelectorAll("img, picture > source, a[href], [data-image-url], div[data-src]"))
        {
            IElement? gallery = null;
            bool named = false, elsewhere = false;
            for (var parent = (IElement?)node; parent != null && !elsewhere && parent.LocalName != "body"; parent = parent.ParentElement)
            {
                string mark = parent.ClassName + " " + parent.Id;
                elsewhere = GalleryDetection.Elsewhere(parent, mark);
                bool product = Regex.IsMatch(mark, "(?:product|pdp?|details?)[-_]*(?:info[-_]*)?(?:header[-_]*)?(?:img|image|gallery|photo|media|pics)", Loose);
                if (parent == node || !product && !Regex.IsMatch(mark, "gallery|galerie|carousel|slider|swiper", Loose)) continue;
                gallery = parent;
                named |= product;
            }
            if (elsewhere || gallery == null) continue;
            // A preview inside a link to the full picture is the same picture, even when its name differs.
            if (node.LocalName != "a" && node.Closest("a[href]") is { } link && Offers(page, link).Any()) continue;
            // Every element shows one picture, so only its largest version counts.
            var (address, size) = Offers(page, node).DefaultIfEmpty().MaxBy(offer => offer.Size);
            if (address == null) continue;
            if (!groups.TryGetValue(gallery, out var group)) groups[gallery] = group = new(named ? 1 : 0);
            string identity = Identity(address);
            if (!group.Pictures.TryGetValue(identity, out var current)) group.Order.Add(identity);
            else if (size <= current.Size) continue;
            group.Pictures[identity] = (address, size);
        }
        var known = main.Select(Identity).ToHashSet();
        // The folder of the main picture is a hint only when it is deep enough to belong to one product. Magento names folders by the first letters of the file.
        var folders = main.Select(address => address.AbsolutePath[..(address.AbsolutePath.LastIndexOf('/') + 1)]).Where(folder => folder.Count(c => c == '/') > 4 && !Regex.IsMatch(folder, "/catalog/product/(?:cache/[^/]+/)?[^/]/[^/]/$", Loose)).ToArray();
        var chosen = groups.Values.Select(group => (Group: group, Trust: group.Order.Any(known.Contains) ? 3 :
                group.Pictures.Values.Any(picture => folders.Any(folder => picture.Address.AbsolutePath.StartsWith(folder, StringComparison.Ordinal))) ? 2 : group.Marked))
            .Where(item => item.Trust > 0).OrderByDescending(item => item.Group.Order.Count > 1).ThenByDescending(item => item.Trust)
            .ThenByDescending(item => item.Group.Order.Count).FirstOrDefault().Group;
        // Icons and drawn previews are left out when their size is known.
        return chosen == null ? [] : chosen.Order.Select(identity => chosen.Pictures[identity]).Where(picture => picture.Size >= 200)
            .Select(picture => Addresses.Clean(picture.Address)).Distinct().ToList();
    }

    private static IEnumerable<(Uri Address, int Size)> Offers(Uri page, IElement node)
    {
        foreach (var attribute in node.Attributes.Where(attribute => Regex.IsMatch(attribute.Name, Large, Loose)))
            if (Picture(attribute.Value, link: true) is { } address) yield return (address, Size(address) ?? 6000);
        if (node.LocalName == "a") yield break;
        foreach (string name in Usual) if (Picture(node.GetAttribute(name), node.LocalName is not ("img" or "source")) is { } address) yield return (address, Size(address) ?? 3000);
        foreach (string name in new[] { "srcset", "data-srcset" })
            foreach (Match part in Regex.Matches(node.GetAttribute(name) ?? "", @"(\S+?)(?:\s+(\d+)w|\s+[\d.]+x)?\s*(?:,\s+|,$|$)"))
                if (Picture(part.Groups[1].Value, false) is { } address)
                    yield return (address, Size(address) ?? (int.TryParse(part.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int width) ? width : 2000));

        Uri? Picture(string? raw, bool link)
        {
            if (raw == null || raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || Addresses.Resolve(page, raw) is not { } address) return null;
            // This picture server only makes the file smaller, without the request it returns the original.
            if (Regex.IsMatch(address.Query, "[?&]impolicy=resize&imwid=", Loose)) address = new(Addresses.Clean(address, query: false));
            // Shopify keeps the original under the name without the size.
            if (Regex.IsMatch(address.AbsoluteUri, @"cdn\.shopify\.com/|/cdn/shop/", Loose))
                address = new(Regex.Replace(Regex.Replace(address.AbsoluteUri, @"_\d*x\d*(?:_crop_[a-z]+)?(?:@\dx)?(?=\.[a-z]+(?:\?|$))", "", Loose), @"(?<=[?&])(?:width|height|crop)=[^&]*&?", "", Loose).TrimEnd('?', '&'));
            string path = Regex.Replace(address.AbsolutePath, @"/jcr(?::|%3A)content/.*$|(?<=\.(?:jpe?g|png|webp))\.aspx$", "", Loose);
            if (Regex.IsMatch(path, @"\.(?:svg|gif|js|css|html?|php|pdf|mp4|webm|ico)$", Loose)) return null;
            if (Regex.IsMatch(path, @"/themes?/|/clientlib|(?:^|[/_-])(?:px|pixel|blank|spacer|placeholder|sprite|logo|icon|play|thumb)(?:[_.-]|$)", Loose)) return null;
            return Regex.IsMatch(path, @"\.(?:jpe?g|png|webp|avif|tiff?|bmp)$", Loose) || !link && path.Length > 1 ? address : null;
        }
    }

    /// <summary>Longer side written in the address, for example 640x640, w=800 or _640x. Null when there is none.</summary>
    internal static int? Size(Uri address)
    {
        string text = Uri.UnescapeDataString(address.PathAndQuery);
        int? best = null;
        foreach (Match match in Regex.Matches(text, @"(?<![\w.])(?:thum(?:b)?-)?(\d{2,4})x(\d{2,4})(?!\w)|[-_](\d{2,4})x(\d{0,4})(?=[._@-])|[?&/_](?:w|h|width|height|sw|sh|wid|hei|imwid|imhei)[=_-](\d{2,4})|/(\d{2,4})_(\d{2,4})(?=/)|\$[^$]*?_?(\d{3,4})_(\d{3,4})[^$]*\$", Loose))
        {
            int longer = match.Groups.Values.Skip(1).Max(part => int.TryParse(part.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int side) ? side : 0);
            // Two sizes in one address mean a version made smaller again.
            if (longer > 0) best = Math.Min(best ?? longer, longer);
        }
        return best ?? (Regex.IsMatch(text, @"/thumb(?:nail)?s?/", Loose) ? 100 : null);
    }

    /// <summary>Folder and name without the size, so that versions of one picture are the same.</summary>
    internal static string Identity(Uri address)
    {
        string path = Regex.Replace(address.AbsolutePath, "/jcr(?::|%3A)content/.*$", "", Loose);
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => !Regex.IsMatch(part, @"^(?:\d{2,4}[x_]\d{0,4}|(?:[wh]|f)[-_][\w-]+|cache|original|thumbnail|web|full|big|small|medium|large)$", Loose)).ToArray();
        // Without a file name the query says which picture it is.
        if (path.EndsWith('/') && address.Query.Length > 1) return (address.AbsolutePath + address.Query).ToLowerInvariant();
        string name = parts.Length == 0 ? "" : Regex.Replace(Regex.Replace(parts[^1], @"\.[a-z]{3,4}$", "", Loose), @"[-_](?:\d{2,4}x\d{0,4}|sz\d)$", "", Loose);
        return ((parts.Length > 1 ? parts[^2] + "/" : "") + name).ToLowerInvariant();
    }
}
