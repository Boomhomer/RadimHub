using System.Text.Json;
using System.Text.RegularExpressions;

namespace RadimHub.Harvester;

/// <summary>One supported web: which product pages it covers and how the gallery is read, in gallery order.</summary>
public sealed record SiteRule(string Name, Func<Uri, bool> IsProduct, Func<Uri, string, IReadOnlyList<string>> ReadPage)
{
    /// <summary>Corrects a known wrong address before the request.</summary>
    internal Func<Uri, Uri>? Address { get; init; }
    /// <summary>Product data in JSON, used before or after the page. Null when the market has none.</summary>
    internal Func<Uri, string?>? DataAddress { get; init; }
    internal Func<Uri, JsonElement, IReadOnlyList<string>>? ReadData { get; init; }
    internal bool DataFirst { get; init; }
    /// <summary>The page itself never has the gallery, so it is not asked for.</summary>
    internal bool DataOnly { get; init; }
    internal IReadOnlyDictionary<string, string>? PageHeaders { get; init; }
    /// <summary>Headers the picture server of this web requires.</summary>
    internal IReadOnlyDictionary<string, string>? ImageHeaders { get; init; }
    /// <summary>Address of the smaller version, used when the original is over the limit or has more than 8 bits per sample.</summary>
    internal Func<string, string?>? Smaller { get; init; }
    /// <summary>The gallery contains one shot more times as different files.</summary>
    internal bool Repeats { get; init; }
}

public static class Sites
{
    public static IReadOnlyList<SiteRule> All { get; } =
    [
        new("Bosch / Siemens", Bsh.IsProduct, Bsh.Read),
        new("Samsung", Samsung.IsProduct, Samsung.Read),
        new("LG", Lg.IsProduct, Lg.Read),
        new("Whirlpool", Whirlpool.IsProduct, Whirlpool.Read),
        new("Indesit", Indesit.IsProduct, Indesit.Read),
        new("Gorenje", Gorenje.IsProduct, Gorenje.Read) { DataAddress = Gorenje.DataAddress, ReadData = Gorenje.ReadData },
        new("Hisense", Hisense.IsProduct, Hisense.Read) { DataAddress = Hisense.DataAddress, ReadData = Hisense.ReadData, DataFirst = true },
        new("Haier / Hoover", Haier.IsProduct, Haier.Read),
        new("Candy", page => page.On("candy-home.com") && page.Path(@"/[a-z]{2}_[A-Z]{2}/products/\d+-[^/]+/?"), Haier.Read),
        new("Liebherr", Liebherr.IsProduct, Liebherr.Read) { Smaller = Liebherr.Smaller },
        new("Amica", Amica.IsProduct, Amica.Read),
        new("Mora", Mora.IsProduct, Mora.Read),
        new("Lord", Lord.IsProduct, Lord.Read),
        new("Teka", Teka.IsProduct, Teka.Read) { Smaller = Teka.Smaller },
        new("ETA", Eta.IsProduct, Eta.Read),
        new("Beko", Beko.IsProduct, Beko.Read) { Address = Beko.Address, PageHeaders = Beko.Headers, ImageHeaders = Beko.ImageHeaders },
        new("Electrolux", page => page.On("electrolux.cz", "electrolux.sk") && Electrolux.IsProduct(page), Electrolux.Read) { PageHeaders = GalleryReader.OwnName, ImageHeaders = Electrolux.ImageHeaders },
        new("AEG", page => page.On("aeg.cz", "aeg.sk") && Electrolux.IsProduct(page), Electrolux.Read) { PageHeaders = GalleryReader.OwnName, ImageHeaders = Electrolux.ImageHeaders },
        // The automatic detection reads these galleries whole and in order, so they need no rule of their own.
        Detected("Concept", page => page.On("my-concept.cz") && page.Path(@"/[^/]+_d\d+\.html")),
        Detected("Guzzanti", page => page.On("guzzanti.cz") && page.Path(@"/(?:[^/]+/)+\d+-[^/]+/?")),
        Detected("Kluge", page => page.On("klugepolska.pl") && page.Path("/produkty/[^/]+/?")),
        Detected("Miele", page => page.On("miele.cz", "miele.sk") && page.Path(@"/product/\d+/[^/]+/?")) with { PageHeaders = GalleryReader.OwnName, ImageHeaders = GalleryReader.OwnName },
        Detected("Philco", page => page.On("philco.cz") && page.Path(@"/[^/]+/(?=[^/]*\d)[^/]+/?")),
        Detected("Smeg", page => page.On("smeg.com") && page.Path("/(?:cz|sk)/produkt/[^/]+/?")),
        new("Elica", Elica.IsProduct, Elica.Read),
        // Small appliances.
        Data("Philips", Philips.IsProduct, Philips.DataAddress, Philips.ReadData),
        new("Tefal", GroupeSeb.IsTefal, GroupeSeb.ReadTefal) { PageHeaders = GalleryReader.OwnName, ImageHeaders = GalleryReader.OwnName },
        new("Rowenta", GroupeSeb.IsProduct("rowenta.cz", "rowenta.sk"), GroupeSeb.Read),
        new("Krups", GroupeSeb.IsProduct("krups.cz", "krups.sk"), GroupeSeb.Read),
        new("De'Longhi", DeLonghiGroup.IsProduct("delonghi.com"), DeLonghiGroup.Read),
        new("Braun", DeLonghiGroup.IsProduct("braunhousehold.com"), DeLonghiGroup.Read),
        new("Kenwood", DeLonghiGroup.IsProduct("kenwoodworld.com"), DeLonghiGroup.Read),
        new("Nutribullet", DeLonghiGroup.IsProduct("nutribullet.com"), DeLonghiGroup.Read),
        new("Sencor", Sencor.IsProduct, Sencor.Read),
        new("Russell Hobbs", RussellHobbs.IsProduct, RussellHobbs.Read),
        Detected("Sage", page => page.On("sageappliances.com") && page.Path("/[a-z]{2}-[a-z]{2}/product/[^/]+/?")),
        Detected("Tesla", page => page.On("eshop.tesla-electronics.eu") && page.Path(@"/tesla-[^/]*\d[^/]*/?")),
        Detected("SodaStream", page => page.On("sodastream.cz") && page.Path("/vyrobniky-perlive-vody/[^/]+/?")),
        new("Kärcher", Karcher.IsProduct, Karcher.Read),
        new("Dyson", Dyson.IsProduct, Dyson.Read),
        new("Shark a Ninja", SharkNinja.IsProduct, SharkNinja.Read) { Smaller = SharkNinja.Smaller, Repeats = true },
        new("iRobot", IRobot.IsProduct, IRobot.Read),
        Data("Xiaomi", Xiaomi.IsProduct, Xiaomi.DataAddress, Xiaomi.ReadData),
    ];

    /// <summary>A web whose page has no gallery, only its data do.</summary>
    private static SiteRule Data(string name, Func<Uri, bool> isProduct, Func<Uri, string?> address, Func<Uri, JsonElement, IReadOnlyList<string>> read) =>
        new(name, isProduct, (_, _) => []) { DataAddress = address, ReadData = read, DataOnly = true };

    private static SiteRule Detected(string name, Func<Uri, bool> isProduct) => new(name, isProduct, (page, html) => GalleryDetection.FromPage(page, html).Images);

    public static SiteRule? Find(Uri page) => page.IsAbsoluteUri && page.Scheme is "http" or "https" ?
        All.FirstOrDefault(rule => rule.IsProduct(page)) : null;
}

/// <summary>Shared helpers of the site rules.</summary>
internal static class Addresses
{
    internal const string Images = @"\.(?:jpe?g|png|webp|tiff?|bmp|gif)$";

    internal static bool On(this Uri uri, params ReadOnlySpan<string> hosts)
    {
        string host = uri.IdnHost.ToLowerInvariant();
        foreach (string item in hosts) if (host == item || host == "www." + item) return true;
        return false;
    }

    internal static bool Path(this Uri uri, string pattern, RegexOptions options = RegexOptions.None) =>
        Regex.IsMatch(uri.AbsolutePath, "^(?:" + pattern + ")$", options | RegexOptions.CultureInvariant);

    internal static string[] Parts(this Uri uri) => uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
    internal static string LastPart(this Uri uri) => uri.Parts() is { Length: > 0 } parts ? parts[^1] : "";

    /// <summary>Absolute web address, or null. Addresses that are not http or https are not images.</summary>
    internal static Uri? Resolve(Uri page, string? raw) => !string.IsNullOrWhiteSpace(raw) &&
        Uri.TryCreate(page, raw.Trim(), out var uri) && uri.Scheme is "http" or "https" ? uri : null;

    /// <summary>Address without the fragment, always over https.</summary>
    internal static string Clean(Uri uri, string? path = null, bool query = true) =>
        "https://" + uri.Authority + (path ?? uri.AbsolutePath) + (query ? uri.Query : "");

    internal static void AddNew(this List<string> list, string value) { if (!list.Contains(value)) list.Add(value); }
}
