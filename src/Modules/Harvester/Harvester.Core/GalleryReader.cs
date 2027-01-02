using System.Text.Json;
using RadimHub.ImageDownloading;

namespace RadimHub.Harvester;

public sealed record GalleryResult(string? Site, string Method, IReadOnlyList<string> Images, string? Error)
{
    public bool Succeeded => Images.Count > 0;
    /// <summary>Found by the automatic detection, so the pictures should be checked.</summary>
    public bool Detected { get; init; }
    /// <summary>Brand or shop platform the gallery comes from, shown with the result.</summary>
    public string? Source { get => field ?? Site; init; }
    /// <summary>The page was opened in the browser.</summary>
    public bool Browser { get; init; }
    /// <summary>Headers that opened the page, needed for its pictures too.</summary>
    internal IReadOnlyDictionary<string, string>? ImageHeaders { get; init; }
}

/// <summary>Loads a product page and returns the addresses of its pictures in gallery order.</summary>
public sealed class GalleryReader(DocumentDownloader downloader, IPageBrowser? browser = null)
{
    /// <summary>The same browser identification that FileDownload sends. Several brands refuse unknown programs.</summary>
    public static DownloadNetworkOptions Network { get; } = new(AllowPublicHttp: true)
    {
        UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36",
        AcceptLanguage = "cs-CZ,cs;q=0.9,en;q=0.8"
    };

    /// <summary>The program under its own name. Some webs refuse a browser that does not behave like one, but answer an honest program.</summary>
    public static IReadOnlyDictionary<string, string> OwnName { get; } = new Dictionary<string, string> { ["User-Agent"] = "RadimHub-Harvester/0.3" };

    /// <summary>Called with every loaded page, for the trial that keeps the pages it could not read.</summary>
    internal Action<Uri, string>? Loaded { get; set; }

    public async Task<GalleryResult> ReadAsync(Uri page, CancellationToken cancellation = default)
    {
        if (Sites.Find(page) is not { } site) return new(null, "", [], "Web zatím není podporovaný");
        var errors = new List<string>();
        bool refused = false;
        foreach (bool data in site.DataOnly ? [true] : site.DataFirst ? new[] { true, false } : [false, true])
        {
            if (data && (site.DataAddress == null || site.ReadData == null)) continue;
            var (images, error) = data ? await DataAsync(site.DataAddress!(page), root => site.ReadData!(page, root), cancellation).ConfigureAwait(false)
                : await PageAsync(site, page, cancellation).ConfigureAwait(false);
            if (images.Count > 0) return new(site.Name, data ? "data produktu" : "stránka", images, null);
            errors.Add((data ? "Data produktu: " : "Stránka: ") + error);
            refused |= !data && Refused(error);
        }
        // A changed page of a known brand means a rule to correct, so only a refusal leads to the browser.
        if (refused && browser != null)
        {
            var target = Secure(site.Address?.Invoke(page) ?? page);
            var (address, html, error) = await browser.OpenAsync(target, (at, text) => Read(at, text).Count, cancellation).ConfigureAwait(false);
            if (html != null && address != null)
            {
                Loaded?.Invoke(address, html);
                if (Read(address, html) is { Count: > 0 } images) return new(site.Name, InBrowser, images, null) { Browser = true };
                error = Leaves(site, address, html) ? Gone : NotFound;
            }
            errors.Add("Prohlížeč: " + error);

            IReadOnlyList<string> Read(Uri at, string text) => site.ReadPage(site.IsProduct(at) ? at : page, text);
        }
        return new(site.Name, "", [], string.Join("; ", errors));
    }

    /// <summary>Automatic detection for a web without a rule.</summary>
    public async Task<GalleryResult> DetectAsync(Uri page, CancellationToken cancellation = default)
    {
        IReadOnlyDictionary<string, string>? headers = null;
        var (address, html, error) = await LoadAsync(page, null, cancellation).ConfigureAwait(false);
        if (error is "HTTP 403" or "HTTP 406")
        {
            var again = await LoadAsync(page, OwnName, cancellation).ConfigureAwait(false);
            if (again.Html != null || again.Error == Picture) ((address, html, error), headers) = (again, OwnName);
        }
        if (error == Picture) return new(null, "obrázek", [page.AbsoluteUri.Split('#')[0]], null) { ImageHeaders = headers };
        if (html == null) return Refused(error) && browser != null ? await BrowseAsync(page, "Stránka: " + error, cancellation).ConfigureAwait(false) : new(null, "", [], "Stránka: " + error);
        var found = DetectedGallery.None;
        if (GalleryDetection.DataAddress(address, html) is { } data)
            await DataAsync(data, root => (found = GalleryDetection.FromData(address, root)).Images, cancellation).ConfigureAwait(false);
        if (found.Images.Count == 0) found = GalleryDetection.FromPage(address, html);
        if (found.Images.Count == 0 && browser != null) return await BrowseAsync(page, null, cancellation).ConfigureAwait(false);
        // One picture often means that a script draws the rest.
        if (found is { Images.Count: 1, Verified: false } && browser != null &&
            await BrowseAsync(page, null, cancellation, 1).ConfigureAwait(false) is { Images.Count: > 1 } fuller) return fuller;
        return new(null, found.Method, found.Images, found.Images.Count > 0 ? null : NotFoundHere) { Detected = !found.Verified, Source = found.Platform, ImageHeaders = headers };
    }

    /// <summary>The page as the browser draws it. The refusal is the reason of the ordinary request, null when that page only had no gallery.
    /// Known says how many pictures the page had without the browser, so that it waits for more.</summary>
    private async Task<GalleryResult> BrowseAsync(Uri page, string? refusal, CancellationToken cancellation, int known = 0)
    {
        var (address, html, error) = await browser!.OpenAsync(Secure(page), (at, text) => GalleryDetection.FromPage(at, text).Images.Count is var count && count > known ? count : 0, cancellation).ConfigureAwait(false);
        if (html == null || address == null) return new(null, "", [], refusal == null ? NotFoundHere : refusal + "; Prohlížeč: " + error);
        Loaded?.Invoke(address, html);
        var found = GalleryDetection.FromPage(address, html);
        return found.Images.Count == 0 ? new(null, "", [], NotFoundHere) { Browser = true } :
            new(null, InBrowser, found.Images, null) { Browser = true, Detected = !found.Verified, Source = found.Platform };
    }

    /// <summary>Answers of webs that want a real browser. Too many requests (HTTP 429) and faults of the web are not among them.</summary>
    private static bool Refused(string? error) => error is "HTTP 202" or "HTTP 403" or "HTTP 406";

    private const string Picture = "obrázek", InBrowser = "stránka v prohlížeči";
    internal const string NoData = "neobsahují galerii tohoto produktu", NotFound = "galerie se nenašla", NotFoundHere = "Galerie se na stránce nenašla", Gone = "produkt už na webu není, adresa vede na jinou stránku";

    private async Task<(IReadOnlyList<string>, string?)> PageAsync(SiteRule site, Uri page, CancellationToken cancellation)
    {
        var (address, html, error) = await LoadAsync(site.Address?.Invoke(page) ?? page, site.PageHeaders, cancellation).ConfigureAwait(false);
        if (html == null) return ([], error);
        // A redirect can lead to another address form of the same product, the original one then identifies it.
        var images = site.ReadPage(site.IsProduct(address) ? address : page, html);
        if (images.Count > 0) return (images, null);
        return (images, Leaves(site, address, html) ? Gone : NotFound);
    }

    /// <summary>Shops lead the address of a discontinued product to a list of others.</summary>
    private static bool Leaves(SiteRule site, Uri address, string html) =>
        !site.IsProduct(address) || Canonical(address, html) is { } canonical && canonical.IdnHost == address.IdnHost && !site.IsProduct(canonical);

    /// <summary>The request never carries the fragment, and brand shops are read over https even for an old http link.</summary>
    private static Uri Secure(Uri page) => new UriBuilder(page) { Fragment = "", Scheme = "https", Port = page.IsDefaultPort ? -1 : page.Port }.Uri;

    private static Uri? Canonical(Uri page, string html) => Html.Parse(html).QuerySelector("link[rel=canonical]")?.GetAttribute("href") is { } link ? Addresses.Resolve(page, link) : null;

    private async Task<(Uri Address, string? Html, string? Error)> LoadAsync(Uri page, IReadOnlyDictionary<string, string>? headers, CancellationToken cancellation)
    {
        string address = Secure(page).AbsoluteUri;
        var result = await downloader.DownloadAsync(new(address) { Accept = "text/html,application/xhtml+xml,*/*;q=0.8", Headers = headers }, cancellation).ConfigureAwait(false);
        if (!result.Succeeded) return (page, null, result.Diagnostic);
        if (result.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true) return (page, null, Picture);
        string html = result.Text();
        Loaded?.Invoke(result.Address!, html);
        return (result.Address!, html, null);
    }

    private async Task<(IReadOnlyList<string>, string?)> DataAsync(string? address, Func<JsonElement, IReadOnlyList<string>> read, CancellationToken cancellation)
    {
        if (address == null) return ([], "web je nenabízí");
        var result = await downloader.DownloadAsync(new(address) { Accept = "application/json" }, cancellation).ConfigureAwait(false);
        if (!result.Succeeded) return ([], result.Diagnostic);
        Loaded?.Invoke(result.Address!, result.Text());
        try
        {
            using var data = JsonDocument.Parse(result.Content);
            var images = read(data.RootElement);
            return (images, images.Count > 0 ? null : NoData);
        }
        catch (JsonException) { return ([], "nejsou čitelná"); }
    }
}
