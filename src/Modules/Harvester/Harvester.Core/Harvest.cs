using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using RadimHub.FileNaming;
using RadimHub.ImageDownloading;
using RadimHub.ImageProcessing;

namespace RadimHub.Harvester;

public enum ProductState { Waiting, Downloading, Done, Partial, Failed, Canceled }

/// <summary>What happened to one link: how many pictures were saved and why the rest is missing.</summary>
public sealed record LinkResult(string Link, int Saved, int Found, bool Detected, string? Error)
{
    /// <summary>Brand or shop platform the pictures come from.</summary>
    public string? Source { get; init; }
    /// <summary>The page was opened in the browser.</summary>
    public bool Browser { get; init; }
}

public sealed record ProductResult(string Code, ProductState State, string Text, IReadOnlyList<LinkResult> Links, bool MainMissing)
{
    public string? Label { get; init; }
    public string? Sheet { get; init; }
    /// <summary>The pictures went through the choice before saving, so a repeat leads to the choice again.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Picked { get; init; }
    /// <summary>Saved pictures in gallery order and the documents, only for the choice right after the download.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Files { get; init; } = [];
    [JsonIgnore]
    public string? LabelFile { get; init; }
    [JsonIgnore]
    public string? SheetFile { get; init; }
    public bool Repeat => State is ProductState.Partial or ProductState.Failed or ProductState.Canceled;
}

public sealed record HarvestProgress(int Index, ProductState State, string Text, ProductResult? Result = null);
public sealed record HarvestResult(string Folder, IReadOnlyList<ProductResult> Products);

/// <summary>Downloads products of the list into a new folder. Names follow the order of the table, not the speed of the download.</summary>
public sealed partial class Harvest
{
    internal delegate Task<IReadOnlyList<ImageDownloadResult>> SavePictures(IReadOnlyList<ImageDownloadRequest> requests, string folder, ImageConversionOptions conversion, CancellationToken token);

    private const int AtOnce = 3;
    internal const string LabelFolder = "el_stitky", SheetFolder = "infolisty";
    private static readonly ImageNamingOptions Naming = new("{SKU}");
    private readonly DocumentDownloader _documents;
    private readonly GalleryReader _galleries;
    /// <summary>For the trial that keeps the loaded pages.</summary>
    internal GalleryReader Galleries => _galleries;
    private readonly SavePictures _save;

    /// <summary>The browser is used only for webs that refuse the ordinary request or draw the gallery by a script.</summary>
    public Harvest(DocumentDownloader documents, IPageBrowser? browser = null) : this(documents, SaveAsync, browser) { }
    internal Harvest(DocumentDownloader documents, SavePictures save, IPageBrowser? browser = null) => (_documents, _galleries, _save) = (documents, new(documents, browser), save);

    /// <summary>The same folders as FileDownload: month, day and time.</summary>
    public static string Folder(string root, DateTime now) => Path.Combine(root, now.ToString("yyyy_MM", CultureInfo.InvariantCulture),
        now.ToString("yyyy_MM_dd", CultureInfo.InvariantCulture), now.ToString("HH-mm-ss", CultureInfo.InvariantCulture));

    /// <summary>File name of a product without the number and the extension.</summary>
    public static string Stem(string code) => Stem(code, 0);
    /// <summary>The same with the number of the picture; zero is the main one.</summary>
    internal static string Stem(string code, int number) => new ImageNamePlanner(Naming).Plan(new(Sku: Regex.Replace(code.Trim(), @"[\\/:*?""<>| ]", "_")), null,
        number == 0 ? ImageRole.Main : ImageRole.Gallery, Math.Max(1, number), true).Stem;

    public async Task<HarvestResult> RunAsync(IReadOnlyList<HarvestProduct> products, string folder, IProgress<HarvestProgress>? progress = null, CancellationToken cancellation = default)
    {
        var results = new ProductResult[products.Count];
        var queue = new ConcurrentQueue<int>(Enumerable.Range(0, products.Count));
        await Task.WhenAll(Enumerable.Range(0, Math.Min(AtOnce, products.Count)).Select(_ => Task.Run(async () =>
        {
            while (queue.TryDequeue(out int index))
            {
                results[index] = await ProductAsync(products[index], index, folder, progress, cancellation).ConfigureAwait(false);
                progress?.Report(new(index, results[index].State, results[index].Text, results[index]));
            }
        }, CancellationToken.None))).ConfigureAwait(false);
        return new(folder, results);
    }

    private async Task<ProductResult> ProductAsync(HarvestProduct product, int index, string folder, IProgress<HarvestProgress>? progress, CancellationToken token)
    {
        var links = new List<LinkResult>();
        var files = new List<string>();
        string? label = null, sheet = null, labelFile = null, sheetFile = null;
        bool main = false, canceled = token.IsCancellationRequested;
        var valid = product.Links.Where(link => ProductList.Kind(link) != LinkKind.Invalid).ToArray();
        try
        {
            token.ThrowIfCancellationRequested();
            int next = 0;
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (string link in product.Links)
            {
                progress?.Report(new(index, ProductState.Downloading, $"{links.Count} z {product.Links.Count} odkazů"));
                if (ProductList.Kind(link) == LinkKind.Invalid) { links.Add(new(link, 0, 0, false, "Neplatný odkaz")); Reserve(); continue; }
                var page = new Uri(link);
                var gallery = ProductList.Kind(link) switch
                {
                    LinkKind.Site => await _galleries.ReadAsync(page, token).ConfigureAwait(false),
                    LinkKind.Picture => new(null, "obrázek", [page.AbsoluteUri.Split('#')[0]], null),
                    _ => await _galleries.DetectAsync(page, token).ConfigureAwait(false)
                };
                token.ThrowIfCancellationRequested();
                if (!gallery.Succeeded) { links.Add(new(link, 0, 0, gallery.Detected, Reason(gallery.Error))); Reserve(); continue; }
                var site = Sites.Find(page);
                var pictures = gallery.Images.Where(used.Add).Select(address => (Address: address, Number: next++)).ToArray();
                if (pictures.Length == 0) { links.Add(new(link, 0, 0, gallery.Detected, null)); continue; }
                var saved = await _save(pictures.Select(picture => Request(product.Code, picture.Address, picture.Number, site, gallery.ImageHeaders)).ToArray(), folder,
                    ImageConversionPresets.ProductPhoto, token).ConfigureAwait(false);
                var smaller = pictures.Zip(saved).Where(pair => TooBig(pair.Second))
                    .Select(pair => (pair.First.Number, Address: site?.Smaller?.Invoke(pair.First.Address))).Where(pair => pair.Address != null).ToArray();
                if (smaller.Length > 0)
                {
                    var again = await _save(smaller.Select(pair => Request(product.Code, pair.Address!, pair.Number, site)).ToArray(), folder,
                        ImageConversionPresets.ProductPhoto, token).ConfigureAwait(false);
                    var replaced = again.ToDictionary(result => result.RequestId);
                    saved = saved.Select(result => replaced.TryGetValue(result.RequestId, out var better) && Saved(better) ? better : result).ToArray();
                }
                main |= saved.Any(result => result.RequestId == "0" && Saved(result));
                int copies = 0;
                if ((gallery.Detected || site?.Repeats == true) && !token.IsCancellationRequested && saved.All(result => result.State != DownloadState.ExistingIdentical))
                {
                    copies = SamePictures.Remove(saved.Where(Saved).Select(result => result.OutputPath).OfType<string>().ToArray(), site?.Repeats == true, token);
                    next -= copies;
                }
                files.AddRange(saved.Where(Saved).Select(result => result.OutputPath).OfType<string>().SkipLast(copies)); // the copies give their names up from the end
                links.Add(new(link, saved.Count(Saved) - copies, pictures.Length - copies, gallery.Detected, saved.FirstOrDefault(result => !Saved(result)) is { } bad ? Reason(bad.Diagnostic) : null) { Source = gallery.Source, Browser = gallery.Browser });
                token.ThrowIfCancellationRequested();
            }
            if (product.Eprel is { } number)
            {
                progress?.Report(new(index, ProductState.Downloading, "dokumenty EPREL"));
                var picture = (await _save([Request(product.Code, Eprel.LabelAddress(number), 0, null)], Path.Combine(folder, LabelFolder), ImageConversionPresets.EnergyLabel, token).ConfigureAwait(false))[0];
                label = Saved(picture) ? "" : Reason(picture.Diagnostic);
                labelFile = Saved(picture) ? picture.OutputPath : null;
                string path = Path.Combine(folder, SheetFolder, Stem(product.Code) + ".pdf");
                sheet = await SheetAsync(number, path, token).ConfigureAwait(false);
                sheetFile = sheet.Length == 0 ? path : null;
                token.ThrowIfCancellationRequested();
            }

            // A failed first link keeps the place of the main picture free.
            void Reserve() { if (next == 0) next = 1; }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { canceled = true; }
        catch (ArgumentException error) { links.Add(new("", 0, 0, false, "Název souboru nejde vytvořit: " + error.Message)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { links.Add(new("", 0, 0, false, "Soubor nejde uložit: " + error.Message)); }
        return Evaluate(product, links, label, sheet, valid.Length > 0 && !main, canceled, links.Sum(link => link.Saved)) with { Files = files, LabelFile = labelFile, SheetFile = sheetFile };
    }

    /// <summary>Without the check the note about the automatic detection is left out, because the user has seen the pictures.</summary>
    internal static ProductResult Evaluate(HarvestProduct product, IReadOnlyList<LinkResult> links, string? label, string? sheet, bool mainMissing, bool canceled, int saved, bool check = true)
    {
        var good = new List<string>();
        var bad = new List<string>();
        if (saved > 0) good.Add(saved + (saved == 1 ? " obrázek" : saved < 5 ? " obrázky" : " obrázků"));
        if (label != null) { if (label.Length == 0) good.Add("štítek"); else bad.Add("štítek: " + label); }
        if (sheet != null) { if (sheet.Length == 0) good.Add("infolist"); else bad.Add("infolist: " + sheet); }
        if (product.NeedsChoice) bad.Add("EPREL se nestáhl, řádky mají různá čísla");
        if (links.FirstOrDefault(link => link.Error != null)?.Error is { } first) bad.Insert(0, first);
        if (mainMissing && !canceled) bad.Insert(0, "Chybí hlavní obrázek");
        var state = canceled ? ProductState.Canceled : bad.Count == 0 ? ProductState.Done : good.Count == 0 ? ProductState.Failed : ProductState.Partial;
        if (canceled) bad = ["Zrušeno"];
        var sources = links.Where(link => saved > 0 && link.Saved > 0).Select(link => link.Source).OfType<string>().Distinct().ToArray();
        string text = string.Join(", ", good) + (sources.Length > 0 ? " · " + string.Join(", ", sources) : "") + (links.Any(link => link.Browser && link.Saved > 0) ? " · přes prohlížeč" : "") + (good.Count > 0 && bad.Count > 0 ? " · " : "") + string.Join(" · ", bad) + (check && saved > 0 && links.Any(link => link.Detected && link.Saved > 0) ? " · nalezeno automaticky, zkontroluj" : "");
        return new(product.Code, state, text, links, mainMissing) { Label = label, Sheet = sheet };
    }

    private static ImageDownloadRequest Request(string code, string address, int number, SiteRule? site, IReadOnlyDictionary<string, string>? headers = null) =>
        new(number.ToString(CultureInfo.InvariantCulture), address, new(Sku: Stem(code)), Role: number == 0 ? ImageRole.Main : ImageRole.Gallery, GalleryOrdinal: number == 0 ? null : number)
        { Headers = site?.ImageHeaders ?? headers };

    /// <summary>Over the size limit, or in a color depth the conversion cannot read.</summary>
    private static bool TooBig(ImageDownloadResult result) => result.State is DownloadState.LimitExceeded or DownloadState.ConversionError ||
        result.Diagnostic?.Contains("UnsupportedBitDepth", StringComparison.Ordinal) == true;

    private static bool Saved(ImageDownloadResult result) => result.State is DownloadState.Completed or DownloadState.ExistingIdentical;

    private static async Task<IReadOnlyList<ImageDownloadResult>> SaveAsync(IReadOnlyList<ImageDownloadRequest> requests, string folder, ImageConversionOptions conversion, CancellationToken token)
    {
        await using var engine = new ImageDownloadEngine(new(Network: GalleryReader.Network, Limits: new(MaxImageBytes: 64L << 20), Naming: Naming,
            Processing: new(PreserveOriginal: false, Conversion: conversion)));
        return (await engine.DownloadAsync(requests, folder, cancellation: token).ConfigureAwait(false)).Results;
    }

    /// <summary>Empty text when the sheet was saved, otherwise the reason.</summary>
    private async Task<string> SheetAsync(string number, string path, CancellationToken token)
    {
        var sheet = await _documents.DownloadAsync(new(Eprel.SheetAddress(number)) { Accept = "application/pdf,*/*;q=0.8" }, token).ConfigureAwait(false);
        if (!sheet.Succeeded) return Reason(sheet.Diagnostic)!;
        if (!Eprel.IsPdf(sheet.Content)) return "EPREL nevrátil PDF";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string part = path + ".part";
        try
        {
            await File.WriteAllBytesAsync(part, sheet.Content, token).ConfigureAwait(false);
            File.Move(part, path);
        }
        finally { File.Delete(part); }
        return "";
    }

    public const string BrowserMissing = "BrowserUnavailable", BrowserFailed = "BrowserFailed";

    /// <summary>Technical reason in words the user understands. The original text stays when there is no better one.</summary>
    internal static string? Reason(string? diagnostic)
    {
        if (diagnostic == null) return null;
        foreach (var (mark, text) in new[]
        {
            ("HTTP 404", "stránka nenalezena (HTTP 404)"), ("HTTP 410", "stránka už neexistuje (HTTP 410)"),
            (BrowserMissing, "web chce prohlížeč, ale ve Windows chybí WebView2"), (BrowserFailed, "web chce prohlížeč a ten se nepodařilo spustit"),
            ("Prohlížeč: HTTP", "web odmítl i prohlížeč"), ("HTTP 403", "web stahování odmítl (HTTP 403)"), ("HTTP 429", "web hlásí příliš mnoho požadavků (HTTP 429)"),
            ("HTTP 202", "web chce ověřit prohlížeč (HTTP 202)"), ("HTTP 406", "web stahování odmítl (HTTP 406)"),
            ("HTTP 5", "web má poruchu (" + (Regex.Match(diagnostic, @"HTTP 5\d\d").Value is { Length: > 0 } code ? code : "HTTP 5xx") + ")"),
            ("Timeout", "web neodpověděl včas"), ("NameResolutionError", "web se nepodařilo najít"), ("ConnectionError", "k webu se nejde připojit"),
            ("ByteBudget", "obrázek je příliš velký"), ("ContentLengthBudget", "obrázek je příliš velký"), ("UnsupportedBitDepth", "obrázek má nepodporovanou barevnou hloubku"),
            ("UnsupportedFormat", "nepodporovaný formát obrázku"), ("DestinationAddress", "adresa nevede na veřejný web"), ("UrlPolicy", "adresu nejde použít"),
            ("ExistingTarget", "soubor s tímto názvem už existuje"), ("BatchNameReserved", "soubor s tímto názvem už existuje")
        })
            if (diagnostic.Contains(mark, StringComparison.Ordinal)) return text;
        return diagnostic;
    }
}
