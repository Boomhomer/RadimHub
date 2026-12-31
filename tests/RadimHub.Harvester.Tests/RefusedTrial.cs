using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using RadimHub.Harvester;

internal static partial class Program
{
    private sealed record Attempt(string Name, bool OwnName, bool Http2, bool Cookies);

    /// <summary>Tries the webs that refused the ordinary request with other honest requests, and keeps the first page that arrives.
    /// It never pretends to be another program on the connection level and never solves any challenge.</summary>
    private static async Task<int> RefusedTrial(string output, string? list)
    {
        output = Path.GetFullPath(output);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
        {
            Console.WriteLine("Složka už něco obsahuje, zadej prázdnou: " + output);
            return 2;
        }
        string pack = Path.Combine(output, "odmitnute"), stored = Path.Combine(pack, "stranky");
        Directory.CreateDirectory(stored);
        using var embedded = new StreamReader(typeof(Program).Assembly.GetManifestResourceStream("odmitnute.txt")!);
        var samples = MakerSamples(list == null ? await embedded.ReadToEndAsync() : await File.ReadAllTextAsync(list));
        Attempt[] attempts = [new("jako dnes", false, false, false), new("vlastní jméno", true, false, false), new("HTTP/2", false, true, false), new("HTTP/2 a cookies webu", false, true, true)];
        var report = new StringBuilder("# Weby, které zkoušku odmítly\n\n| Č. | Název | Způsob | Výsledek | Adresa |\n| --- | --- | --- | --- | --- |\n");
        int index = 0, arrived = 0;
        foreach (var sample in samples)
        {
            index++;
            if (sample.Address.StartsWith("presmerovani ", StringComparison.Ordinal))
            {
                foreach (string step in await Redirects(new(sample.Address["presmerovani ".Length..])))
                {
                    string line = $"| {index} | {sample.Name} | přesměrování | {step.Replace('|', '/')} | |";
                    report.Append(line).Append('\n');
                    Console.WriteLine(line);
                }
                arrived++;
                continue;
            }
            // Shops on one platform can share a limit, so one ordinary request follows a long silence.
            bool quiet = sample.Address.StartsWith("klid ", StringComparison.Ordinal);
            var page = new Uri(quiet ? sample.Address[5..] : sample.Address);
            var product = Regex.Match(page.AbsolutePath, "^((?:/[a-z]{2}(?:[-_][a-z]{2})?)?)(?:/collections/[^/]+)?(/products/[^/.]+)/?$", RegexOptions.IgnoreCase);
            // Shops on Shopify offer public product data beside the page.
            string[] addresses = quiet ? [page.AbsoluteUri] : product.Success ? [sample.Address, "https://" + page.Authority + product.Groups[1].Value + product.Groups[2].Value + ".js"] : [sample.Address];
            bool any = false;
            foreach (string address in addresses)
                foreach (var attempt in quiet ? attempts[..3] : attempts)
                {
                    if (quiet) await Task.Delay(TimeSpan.FromSeconds(90));
                    var (good, text, content) = await Ask(address, attempt);
                    string row = $"| {index} | {sample.Name} | {attempt.Name} | {text.Replace('|', '/')} | {address} |";
                    report.Append(row).Append('\n');
                    Console.WriteLine(row);
                    await Task.Delay(2000);
                    if (!good) continue;
                    await File.WriteAllBytesAsync(Path.Combine(stored, $"{index:D2}-{page.Host.Replace("www.", "")}{(address.EndsWith(".js", StringComparison.Ordinal) ? ".js.txt" : ".html")}"), content);
                    any = true;
                    break;
                }
            if (any) arrived++;
        }
        report.Append($"\nOdpovědělo {arrived} z {samples.Count}.\n");
        await File.WriteAllTextAsync(Path.Combine(pack, "zprava.md"), report.ToString());
        string zip = Path.Combine(output, "odmitnute.zip");
        ZipFile.CreateFromDirectory(pack, zip, CompressionLevel.SmallestSize, false);
        Console.WriteLine($"\nOdpovědělo {arrived} z {samples.Count}. Výsledek: {zip} ({new FileInfo(zip).Length / 1048576.0:F1} MB)");
        return 0;
    }

    /// <summary>Follows the first picture of a page, or the page itself when it does not load, and says where every step leads.</summary>
    private static async Task<List<string>> Redirects(Uri page)
    {
        var steps = new List<string>();
        using var documents = new RadimHub.ImageDownloading.DocumentDownloader(GalleryReader.Network);
        var reader = new GalleryReader(documents);
        var gallery = Sites.Find(page) == null ? await reader.DetectAsync(page) : await reader.ReadAsync(page);
        steps.Add(gallery.Succeeded ? $"obrázků {gallery.Images.Count}, první {gallery.Images[0]}" : "stránka: " + gallery.Error);
        var next = gallery.Succeeded ? new Uri(gallery.Images[0]) : page;
        using var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(10) };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
        try
        {
            for (int step = 0; step < 8; step++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, next);
                request.Headers.TryAddWithoutValidation("User-Agent", GalleryReader.Network.UserAgent);
                request.Headers.TryAddWithoutValidation("Accept", "image/avif,image/webp,image/*,*/*;q=0.8");
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
                string? target = response.Headers.TryGetValues("Location", out var values) ? string.Join(' ', values) : null;
                steps.Add($"HTTP {(int)response.StatusCode}, {response.Content.Headers.ContentType?.MediaType}, {response.Content.Headers.ContentLength} B" + (target == null ? "" : ", vede na [" + target + "]"));
                if (target == null || !Uri.TryCreate(next, target, out var resolved) || resolved.Scheme is not ("http" or "https")) break;
                next = resolved;
            }
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException) { steps.Add(error.GetType().Name + ": " + error.Message.ReplaceLineEndings(" ")); }
        return steps;
    }

    private static async Task<(bool Good, string Text, byte[] Content)> Ask(string address, Attempt attempt)
    {
        var clock = Stopwatch.StartNew();
        try
        {
            using var handler = new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, UseCookies = attempt.Cookies, MaxAutomaticRedirections = 8, ConnectTimeout = TimeSpan.FromSeconds(10) };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 16 << 20 };
            using var request = new HttpRequestMessage(HttpMethod.Get, address) { Version = attempt.Http2 ? HttpVersion.Version20 : HttpVersion.Version11 };
            request.Headers.TryAddWithoutValidation("User-Agent", attempt.OwnName ? "RadimHub-Harvester/0.2" : GalleryReader.Network.UserAgent);
            request.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/json,*/*;q=0.8");
            request.Headers.TryAddWithoutValidation("Accept-Language", GalleryReader.Network.AcceptLanguage);
            using var response = await client.SendAsync(request);
            byte[] content = await response.Content.ReadAsByteArrayAsync();
            string server = response.Headers.TryGetValues("Server", out var values) ? string.Join(' ', values) : "";
            bool good = response.StatusCode == HttpStatusCode.OK && content.Length > (address.EndsWith(".js", StringComparison.Ordinal) ? 100 : 5000);
            return (good, $"HTTP {(int)response.StatusCode}, {content.Length / 1024} kB, {response.Content.Headers.ContentType?.MediaType}, {server}, {clock.Elapsed.TotalSeconds:F1} s" +
                (response.Headers.RetryAfter is { } after ? ", Retry-After " + after : "") + (response.RequestMessage!.RequestUri!.AbsoluteUri != address ? ", přesměrováno na " + response.RequestMessage.RequestUri.AbsoluteUri : ""), content);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException)
        {
            return (false, (error is TaskCanceledException ? "bez odpovědi" : (error as HttpRequestException)?.HttpRequestError + " " + (error.InnerException ?? error).Message.ReplaceLineEndings(" ")) + $", {clock.Elapsed.TotalSeconds:F1} s", []);
        }
    }
}
