using System.Globalization;
using System.Text;
using RadimHub.FileNaming;
using RadimHub.ImageDownloading;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

/// <summary>What happened to one address of a URL import (IC-E5, RH-070).</summary>
internal enum UrlImportOutcome { Downloaded, Duplicate, Failed, Canceled }

/// <summary>
/// One address of a URL import. <see cref="DisplayUrl"/> is the address without credentials, query and fragment; the full
/// address is never kept, shown or written by Prism.
/// </summary>
internal sealed record UrlImportEntry(int Line, string DisplayUrl, UrlImportOutcome Outcome, string Message, string? Path)
{
    /// <summary>The engine's diagnostic code for a failure, e.g. "HttpStatus404".</summary>
    internal string? Diagnostic { get; init; }
}

internal sealed record UrlImportResult(IReadOnlyList<UrlImportEntry> Entries, string? Folder, string? Error = null)
{
    internal IEnumerable<string> Downloaded => Entries.Where(e => e.Outcome == UrlImportOutcome.Downloaded && e.Path is not null).Select(e => e.Path!);
    /// <summary>IC-E6.1: the identities of every file the download created (also one Prism does not convert).</summary>
    internal IReadOnlyList<ManagedFile> Owned { get; init; } = [];
    internal int Count(UrlImportOutcome outcome) => Entries.Count(e => e.Outcome == outcome);
}

/// <summary>Progress of a URL import: finished of all addresses.</summary>
internal readonly record struct UrlImportProgress(int Finished, int Total, long Bytes);

/// <summary>
/// IC-E5 (RH-070): images from web addresses through the existing download engine of RadimHub (its protocols, network
/// policy, redirects, limits, concurrency, format check, safe decoding and deduplication). Originals are kept as they are,
/// in the managed store <c>downloads\</c> of the Prism data folder, one new folder per import. Nothing downloaded is ever run;
/// pages are not searched for images.
/// </summary>
internal static class PrismUrlImport
{
    internal const string FolderName = "downloads";
    internal const int MaxAddresses = 200;
    private const string Group = "prism-url-import";

    /// <summary>The managed store of downloaded sources in a data folder.</summary>
    internal static string Root(string dataDirectory) => Path.Combine(Path.GetFullPath(dataDirectory), FolderName);

    /// <summary>A downloaded source in the managed store, as opposed to an external file of the user.</summary>
    internal static bool IsManaged(string dataDirectory, string path)
    {
        string root = Root(dataDirectory) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Addresses from text, one per line (also separated by spaces); empty lines and exact repetitions are left out.</summary>
    internal static IReadOnlyList<string> Parse(string text, out string? problem)
    {
        problem = null;
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string token in text.Split(['\r', '\n', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!seen.Add(token)) continue;
            if (result.Count == MaxAddresses) { problem = $"Najednou lze stáhnout nejvýše {MaxAddresses:N0} adres."; return result; }
            result.Add(token);
        }
        if (result.Count == 0) problem = "Zadejte alespoň jednu adresu obrázku, každou na samostatný řádek.";
        return result;
    }

    /// <summary>
    /// The address that may be shown: scheme, host, port and path, without user name, password, query and fragment, which
    /// often carry access keys. Text that is not an absolute address is shortened, never shown in full.
    /// </summary>
    internal static string Redact(string url)
    {
        if (Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "ftp" or "file" && !string.IsNullOrEmpty(uri.Host))
        {
            string path = uri.GetComponents(UriComponents.Path, UriFormat.Unescaped);
            string shown = uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.Unescaped) + "/" + path;
            if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) shown += "?…";
            return Clip(shown, 300);
        }
        string text = url.Trim();
        int cut = text.IndexOfAny(['?', '#', '@']);
        return Clip(cut >= 0 ? text[..cut] + "…" : text, 80);
    }

    private static string Clip(string text, int limit) => text.Length <= limit ? text : text[..(limit - 1)] + "…";

    /// <summary>
    /// The name of a downloaded file without its extension: the last segment of the address path without query and extension,
    /// cleaned of characters invalid in a name; otherwise <c>obrazek-N</c>. The extension is given by the real format.
    /// </summary>
    internal static string Stem(string url, int line)
    {
        string fallback = "obrazek-" + line.ToString(CultureInfo.InvariantCulture);
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return fallback;
        string segment = uri.Segments.Length > 0 ? uri.Segments[^1] : "";
        try { segment = Uri.UnescapeDataString(segment); } catch (UriFormatException) { }
        segment = segment.Trim('/');
        string extension = Path.GetExtension(segment);
        if (extension.Length is > 1 and <= 6 && extension.Skip(1).All(char.IsAsciiLetterOrDigit)) segment = segment[..^extension.Length];
        var cleaned = new StringBuilder(segment.Length);
        foreach (char c in segment.Normalize(NormalizationForm.FormC))
            cleaned.Append(char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format ||
                c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*' or '{' or '}' ? '_' : c);
        string stem = cleaned.ToString().Trim(' ', '.', '_');
        if (stem.Length > 80) stem = stem[..(char.IsHighSurrogate(stem[79]) ? 79 : 80)].TrimEnd(' ', '.');
        return stem.Length == 0 ? fallback : stem;
    }

    /// <summary>The settings of the engine for Prism: originals, names from the address, a unique name on a match.</summary>
    internal static ImageDownloadSettings Settings => new(
        Naming: new ImageNamingOptions("{Custom:Name}", Numbering: new(NumberMain: false, NumberGallery: false)),
        Collision: DownloadCollision.Unique,
        // One group: the same content from more addresses is kept once.
        GalleryDuplicates: GalleryDuplicatePolicy.SkipIdentical,
        Processing: new(PreserveOriginal: true));

    /// <summary>
    /// Downloads the addresses into a new folder of the managed store. A folder that stays empty is removed again; nothing
    /// else is ever removed.
    /// </summary>
    internal static async Task<UrlImportResult> DownloadAsync(string dataDirectory, IReadOnlyList<string> urls,
        Func<ImageDownloadSettings, ImageDownloadEngine> engineFactory, IProgress<UrlImportProgress>? progress, CancellationToken token)
    {
        string root = Root(dataDirectory);
        string folder = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..8]);
        try { Directory.CreateDirectory(folder); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new([], null, "Složku pro stažené obrázky nelze vytvořit: " + error.Message);
        }
        if (ImageDownloadEngine.CheckOutputDirectory(folder) is { } problem)
            return new([], null, "Složku pro stažené obrázky nelze použít (" + problem + ").");
        var requests = urls.Select((url, index) => new ImageDownloadRequest(
            "u" + index.ToString(CultureInfo.InvariantCulture), url,
            new ImageIdentifiers(Custom: new Dictionary<string, string> { ["Name"] = Stem(url, index + 1) }),
            Role: ImageRole.Gallery, GalleryOrdinal: index + 1) { OutputGroup = Group, GroupIncludesMain = false }).ToArray();
        ImageDownloadBatch batch;
        await using (var engine = engineFactory(Settings))
        {
            var reporter = progress is null ? null : new Progress(progress);
            try { batch = await engine.DownloadAsync(requests, folder, reporter, token).ConfigureAwait(false); }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException)
            {
                RemoveIfEmpty(folder);
                return new([], null, "Stahování nelze spustit: " + error.Message);
            }
        }
        var entries = batch.Results.OrderBy(r => r.Ordinal).Select(r => Entry(r, urls)).ToList();
        // IC-E6.1: recorded right after the download: only a file whose identity is proven here can ever be removed later.
        var owned = batch.Results.Where(r => r.State == DownloadState.Completed && r.OutputPath is not null)
            .Select(r => ManagedFiles.Identify(root, r.OutputPath!)).OfType<ManagedFile>().ToArray();
        bool kept = RemoveIfEmpty(folder) is false;
        return new(entries, kept ? folder : null) { Owned = owned };
    }

    private static bool RemoveIfEmpty(string folder)
    {
        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) { Directory.Delete(folder); return true; }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return false;
    }

    private static UrlImportEntry Entry(ImageDownloadResult result, IReadOnlyList<string> urls)
    {
        int index = int.Parse(result.RequestId.AsSpan(1), CultureInfo.InvariantCulture);
        string shown = Redact(urls[index]);
        var (outcome, message) = result.State switch
        {
            DownloadState.Completed when result.OutputPath is { } path && !ImageFormats.IsImagePath(path) =>
                (UrlImportOutcome.Failed, $"Staženo, ale formát {Format(result.Image)} Prism nepřevádí."),
            DownloadState.Completed => (UrlImportOutcome.Downloaded, "Staženo"),
            DownloadState.DuplicateUrl => (UrlImportOutcome.Duplicate, "Stejná adresa je v seznamu vícekrát."),
            DownloadState.DuplicateContent => (UrlImportOutcome.Duplicate, "Stejný obrázek jako jiná adresa; přidá se jednou."),
            DownloadState.RejectedUrl => (UrlImportOutcome.Failed, "Adresu nelze použít (jen https na veřejné adrese)."),
            DownloadState.UnsupportedFormat or DownloadState.InvalidContent => (UrlImportOutcome.Failed, "Adresa nevrací podporovaný obrázek."),
            DownloadState.LimitExceeded => (UrlImportOutcome.Failed, "Obrázek překračuje povolenou velikost nebo rozměry."),
            DownloadState.NetworkError => (UrlImportOutcome.Failed, "Obrázek se nepodařilo stáhnout (síťová chyba nebo odpověď serveru)."),
            DownloadState.FileError or DownloadState.PublicationUncertain or DownloadState.NameConflict =>
                (UrlImportOutcome.Failed, "Stažený obrázek se nepodařilo uložit."),
            DownloadState.InvalidName => (UrlImportOutcome.Failed, "Z adresy nelze odvodit platný název."),
            DownloadState.Canceled => (UrlImportOutcome.Canceled, "Zrušeno"),
            _ => (UrlImportOutcome.Failed, "Stažení selhalo.")
        };
        return new(index + 1, shown, outcome, message, outcome == UrlImportOutcome.Downloaded ? result.OutputPath : null)
        {
            Diagnostic = outcome == UrlImportOutcome.Failed ? result.Diagnostic : null
        };
    }

    private static string Format(OriginalImageInformation? image) => image?.Format.ToString().ToUpperInvariant() ?? "souboru";

    private sealed class Progress(IProgress<UrlImportProgress> target) : IProgress<ImageDownloadProgress>
    {
        public void Report(ImageDownloadProgress value) =>
            target.Report(new(value.Batch.Finished, value.Batch.Total, value.Batch.TransferredBytes));
    }
}
