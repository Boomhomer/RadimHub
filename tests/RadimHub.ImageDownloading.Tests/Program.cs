using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ImageMagick;
using RadimHub.FileNaming;
using RadimHub.ImageDownloading;
using RadimHub.ImageProcessing;

internal static partial class Program
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    private static string _root = "";
    private static Dictionary<OriginalImageFormat, byte[]> _fixtures = [];

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        _root = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(_root);
        await new ImageProcessor().InspectAsync(new MemoryStream([1]));
        _fixtures = Fixtures();
        var records = new List<object>();
        int failures = 0;
        var suites = new (string, Func<Task>)[]
        {
            ("Formats and actual persisted payload", Formats), ("Restricted SVG and byte-for-byte original", Svg),
            ("Network policy, redirects, rebinding, retry and limits", Network), ("Naming and deterministic gallery ordinals", Naming),
            ("URL, SHA and independent product results", Duplicates), ("Publication, collisions and owned cleanup", Publication),
            ("G6.1 output reservations and gallery priority", Hardening), ("G6.2 conversion, output verification and SVG", Processing),
            ("G6.2 representative conversion measurement", MeasureG62), ("1,000 controlled requests and cancellation", Measure)
        };
        foreach (var (name, test) in args.Contains("--hardening") ? suites[^4..^3] : args.Contains("--g62") ? suites[^4..^2] :
            args.Contains("--measure-g62") ? suites[^2..^1] : args.Contains("--checks-only") ? suites[..^2] : suites.Where(s=>s.Item2!=MeasureG62))
        {
            var watch = Stopwatch.StartNew();
            string? error = null;
            try { await test(); Console.WriteLine("PASS " + name); }
            catch (Exception exception) { error = exception.ToString(); failures++; Console.WriteLine("FAIL " + name + ": " + error); }
            records.Add(new { name, passed = error == null, milliseconds = watch.ElapsedMilliseconds, error });
        }
        Write("checks.json", new { passed = records.Count - failures, failed = failures, records });
        return failures == 0 ? 0 : 1;
    }

    private static ImageDownloadRequest Request(string id, string url, string? name = null,
        ImageRole role = ImageRole.Main, int? ordinal = null, string? product = null, string? supplier = null) =>
        new(id, url.StartsWith("http", StringComparison.Ordinal) || url.StartsWith("file:", StringComparison.Ordinal) ? url : "https://pictures.example/" + url,
            new(ProductId: product ?? id, Ean: name ?? id), supplier, role, ordinal, new("synthetic", id));

    private static Dictionary<OriginalImageFormat, byte[]> Fixtures()
    {
        var result = new Dictionary<OriginalImageFormat, byte[]>();
        foreach (var (format, coder) in new (OriginalImageFormat, MagickFormat)[]
        {
            (OriginalImageFormat.Jpeg, MagickFormat.Jpeg), (OriginalImageFormat.Png, MagickFormat.Png),
            (OriginalImageFormat.WebP, MagickFormat.WebP), (OriginalImageFormat.Avif, MagickFormat.Avif),
            (OriginalImageFormat.Bmp, MagickFormat.Bmp)
        })
        {
            using var image = new MagickImage(MagickColors.Crimson, 32, 24);
            image.Depth = 8;
            image.Settings.SetDefine(MagickFormat.Heic, "speed", "8");
            result[format] = image.ToByteArray(coder);
        }
        using (var heif = typeof(Program).Assembly.GetManifestResourceStream("RadimHub.ImageDownloading.Tests.Fixtures.still.heic")!)
        using (var bytes = new MemoryStream())
        {
            heif.CopyTo(bytes);
            result[OriginalImageFormat.Heif] = bytes.ToArray();
        }
        foreach (var (format, coder) in new[] { (OriginalImageFormat.Gif, MagickFormat.Gif), (OriginalImageFormat.Tiff, MagickFormat.Tiff) })
        {
            using var frames = new MagickImageCollection();
            frames.Add(new MagickImage(MagickColors.Blue, 32, 24) { AnimationDelay = 10 });
            frames.Add(new MagickImage(MagickColors.Green, 32, 24) { AnimationDelay = 10 });
            using var stream = new MemoryStream();
            frames.Write(stream, coder);
            result[format] = stream.ToArray();
        }
        byte[] png = result[OriginalImageFormat.Png];
        byte[] ico = new byte[22 + png.Length];
        ico[2] = ico[4] = 1;
        ico[6] = 32; ico[7] = 24; ico[10] = 1; ico[12] = 32;
        BinaryPrimitives.WriteInt32LittleEndian(ico.AsSpan(14), png.Length);
        ico[18] = 22;
        png.CopyTo(ico, 22);
        result[OriginalImageFormat.Ico] = ico;
        result[OriginalImageFormat.Svg] = Xml("<rect width='12' height='8' fill='#c08020'/>");
        return result;
    }

    private static byte[] Xml(string body) => Encoding.UTF8.GetBytes("<?xml version='1.0'?>\r\n<svg xmlns='http://www.w3.org/2000/svg' width='32' height='24' viewBox='0 0 32 24'>" + body + "</svg>\r\n");
    private static byte[] Png => _fixtures[OriginalImageFormat.Png];
    private static byte[] Jpeg => _fixtures[OriginalImageFormat.Jpeg];
    private static string Dir(string name) => Path.Combine(_root, name);
    private static void Write(string name, object value) => File.WriteAllText(Dir(name), JsonSerializer.Serialize(value, Json));
    private static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void States(ImageDownloadBatch batch, params DownloadState[] expected) =>
        Need(batch.Results.Select(r => r.State).SequenceEqual(expected), JsonSerializer.Serialize(batch.Results.Select(r => new { r.RequestId, r.State, r.Diagnostic, r.OutputPath }), Json));
    private static void Clean(string root) => Need(!Directory.EnumerateFiles(root, ".radimhub-batch-*.tmp", SearchOption.AllDirectories).Any(), "Owned temporary files leaked");
    private static HttpResponseMessage Reply(byte[] data, string type = "application/octet-stream") => new(HttpStatusCode.OK)
    { Content = new ByteArrayContent(data) { Headers = { ContentType = new(type) } } };
    private static HttpResponseMessage Redirect(string target) => new(HttpStatusCode.Found) { Headers = { Location = new(target, UriKind.RelativeOrAbsolute) } };

    private static async Task Formats()
    {
        var requests = _fixtures.Keys.Select((format, i) => Request(format.ToString(), $"{format}/" + (i % 2 == 0 ? "name.wrong" : "name") + "?secret=hidden&x=2", "Žárovka-" + i)).ToArray();
        using var server = new Handler((uri, _, _) => Task.FromResult(Reply(_fixtures[Enum.Parse<OriginalImageFormat>(uri.Segments[1].TrimEnd('/'))], "text/html")));
        await using var engine = new ImageDownloadEngine(new(), server);
        string target = Dir("formats");
        var batch = await engine.DownloadAsync(requests, target);
        States(batch, Enumerable.Repeat(DownloadState.Completed, _fixtures.Count).ToArray());
        foreach (var result in batch.Results)
        {
            var image = result.Image!;
            Need(image.Width == 32 && image.Height == 24 && result.OutputPath!.EndsWith(DownloadRun.Extension(image.Format), StringComparison.Ordinal) &&
                File.ReadAllBytes(result.OutputPath).SequenceEqual(_fixtures[image.Format]), result.RequestId);
            Need(image.Validation == (image.Format == OriginalImageFormat.Svg ? OriginalValidationLevel.SafeSvg : image.Format == OriginalImageFormat.Heif ?
                OriginalValidationLevel.Container : OriginalValidationLevel.PixelData), "Unexpected validation level");
            Need(image.Frames == (image.Format is OriginalImageFormat.Gif or OriginalImageFormat.Tiff ? 2 : 1), "Frame count");
        }
        Need(!JsonSerializer.Serialize(batch).Contains("secret=hidden", StringComparison.Ordinal), "Secret leaked");
        byte[] brokenHeif = [.. _fixtures[OriginalImageFormat.Heif]];
        int dataOffset = brokenHeif.AsSpan().IndexOf("mdat"u8) + 4;
        brokenHeif[dataOffset] = 0x40;
        using var bad = new MemoryStream(brokenHeif);
        var rejected = await new ImageProcessor().ValidateRasterOriginalAsync(bad);
        Need(rejected.Error?.Code == ImageErrorCode.InvalidImage, "Corrupt HEVC extent was accepted");
        Clean(target);
        Write("formats.json", batch.Results.Select(result => new { result.Image, result.Bytes, result.Sha256 }));
    }

    private static async Task Svg()
    {
        byte[][] blocked =
        [
            Encoding.UTF8.GetBytes("<!DOCTYPE svg SYSTEM 'https://forbidden.example/foreign.dtd'><svg xmlns='http://www.w3.org/2000/svg'/>"),
            Encoding.UTF8.GetBytes("<!DOCTYPE svg [<!ENTITY x SYSTEM 'https://forbidden.example/entity'>]><svg xmlns='http://www.w3.org/2000/svg'>&x;</svg>"),
            Xml("<script>blocked</script>"), Xml("<rect onload='blocked'/>"), Xml("<foreignObject/>"),
            Xml("<use href='https://forbidden.example/image.svg#one'/>"), Xml("<image href='https://forbidden.example/track.png'/>"),
            Xml("<style>@import 'https://forbidden.example/style.css';</style>"), Xml("<rect fill='url(https://forbidden.example/paint)'/>"),
            Xml("<rect fill='&#117;rl(https://forbidden.example/paint)'/>"), Xml("<?xml-stylesheet href='https://forbidden.example/style'?>"),
            Xml("<defs><linearGradient id='g'/></defs><rect fill='url(#g)'/>"),Xml("<clipPath id='clip'><rect width='1' height='1'/></clipPath>"),
            Xml("<rect style='fill:blue'/>"),
            Xml(string.Concat(Enumerable.Repeat("<g>", 34)) + string.Concat(Enumerable.Repeat("</g>", 34)))
        ];
        using var server = new Handler((uri, _, _) => Task.FromResult(Reply(blocked[int.Parse(uri.AbsolutePath[1..])])));
        await using var engine = new ImageDownloadEngine(new(), server);
        string root = Dir("svg-blocked");
        var result = await engine.DownloadAsync(blocked.Select((_, index) => Request("svg-" + index, index.ToString())), root);
        States(result, [.. Enumerable.Repeat(DownloadState.InvalidContent, blocked.Length - 1), DownloadState.LimitExceeded]);
        Need(server.Calls.Count == blocked.Length && server.Calls.Keys.All(key => key.StartsWith("https://pictures.example/", StringComparison.Ordinal)) &&
            !Directory.EnumerateFiles(root).Any(), "SVG external access or output");
    }

    private static async Task Network()
    {
        Need(DownloadNetwork.PublicAddress(IPAddress.Parse("93.184.216.34")), "Public IPv4");
        Need(DownloadNetwork.PublicAddress(IPAddress.Parse("2606:4700:4700::1111")), "Public IPv6");
        foreach (string value in new[] { "127.0.0.1", "10.20.30.40", "169.254.169.254", "224.0.0.1", "::1", "::ffff:10.0.0.1", "fe80::1", "fd00::1", "2001:db8::1" })
            Need(!DownloadNetwork.PublicAddress(IPAddress.Parse(value)), value);
        int dials = 0;
        ValueTask<Stream> Dial(IPAddress address, int port, CancellationToken _) { Need(DownloadNetwork.PublicAddress(address) && port == 443, "Endpoint pin"); dials++; return ValueTask.FromResult<Stream>(new MemoryStream()); }
        using (await DownloadNetwork.ConnectChecked("changes.example", 443, (_, _) => Task.FromResult(new[] { IPAddress.Parse("93.184.216.34") }), Dial, default)) { }
        try
        {
            using var unexpected = await DownloadNetwork.ConnectChecked("changes.example", 443, (_, _) => Task.FromResult(new[] { IPAddress.Loopback }), Dial, default);
            throw new InvalidOperationException("Rebinding accepted");
        }
        catch (DownloadFailure error) { Need(error.Kind == Failure.Url && dials == 1, "Rebinding dial"); }

        byte[] corrupt = [.. Png]; corrupt[29] ^= 1;
        using var server = new Handler(async (uri, call, token) =>
        {
            switch (uri.AbsolutePath)
            {
                case "/bad-redirect": return Redirect("https://169.254.169.254/image");
                case "/downgrade": return Redirect("http://cdn.example/image");
                case "/cdn": return Redirect("https://cdn.example/image");
                case "/space": return Redirect("https://cdn.example/JPG 72 dpi/image");
                case "/JPG%2072%20dpi/image": return Reply(Png);
                case "/tab": return Redirect("https://cdn.example/JPG\t72/image");
                case "/missing": return new(HttpStatusCode.NotFound);
                case "/tls": throw new HttpRequestException(HttpRequestError.SecureConnectionError, "synthetic certificate failure");
                case "/too-long": return Reply(new byte[2500]);
                case "/stream-over": return new(HttpStatusCode.OK) { Content = new StreamContent(new NetworkBody(new byte[2500], false)) };
                case "/without-length": return new(HttpStatusCode.OK) { Content = new StreamContent(new NetworkBody(Png, false)) };
                case "/interrupted": return new(HttpStatusCode.OK) { Content = new StreamContent(new NetworkBody(Png, true)) };
                case "/html": return Reply("<html>product server error</html>"u8.ToArray());
                case "/json": return Reply("{\"error\":\"not an image\"}"u8.ToArray());
                case "/broken.png": return Reply(corrupt);
                case "/timeout" when call == 1: await Task.Delay(Timeout.Infinite, token); break;
                case "/retry" when call == 1: return new(HttpStatusCode.ServiceUnavailable);
                case "/throttle" when call == 1: return new(HttpStatusCode.TooManyRequests)
                    { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMilliseconds(350)) } };
            }
            return Reply(Png);
        });
        string[] urls = ["bad-redirect", "downgrade", "cdn", "missing", "too-long", "stream-over", "without-length", "interrupted", "html", "json", "broken.png",
            "timeout", "retry", "throttle", "tls", "https://10.1.1.1/image", "https://localhost/a", "file:///D:/secret", "space", "tab"];
        await using var engine = new ImageDownloadEngine(new(Network: new(Workers: 4, PerHost: 4, ConnectSeconds: 1, AttemptSeconds: 1, Retries: 1,
            RetryDelayMilliseconds: 50, AllowPublicHttp: true), Limits: new(MaxImageBytes: 2048)), server);
        var batch = await engine.DownloadAsync(urls.Select((url, index) => Request("net-" + index, url)), Dir("network"));
        States(batch, DownloadState.RejectedUrl, DownloadState.RejectedUrl, DownloadState.Completed, DownloadState.NetworkError,
            DownloadState.LimitExceeded, DownloadState.LimitExceeded, DownloadState.Completed, DownloadState.NetworkError, DownloadState.InvalidContent,
            DownloadState.UnsupportedFormat, DownloadState.InvalidContent, DownloadState.Completed, DownloadState.Completed, DownloadState.Completed,
            DownloadState.NetworkError, DownloadState.RejectedUrl, DownloadState.RejectedUrl, DownloadState.RejectedUrl, DownloadState.Completed, DownloadState.RejectedUrl);
        Need(batch.Results[3].Attempts == 1 && batch.Results[7].Attempts == 2 && batch.Results[11].Attempts == 2 && batch.Results[12].Attempts == 2 &&
            batch.Results[13].Attempts == 2 && batch.Results[13].Elapsed >= TimeSpan.FromMilliseconds(350) && batch.Results[14].Attempts == 1 &&
            server.Calls.ContainsKey("https://cdn.example/image"), "Unexpected network behavior");
        await using var bounds = new ImageDownloadEngine(new(Limits: new(MaxDimension: 16)), new Handler((_, _, _) => Task.FromResult(Reply(Png))));
        States(await bounds.DownloadAsync([Request("dimension", "large-canvas")], Dir("dimensions")), DownloadState.LimitExceeded);
        using var sharedHost = new Handler(async (_, _, token) => { await Task.Delay(30, token); return Reply(Png); });
        await using var bounded = new ImageDownloadEngine(new(Network: new(Workers: 4, PerHost: 2)), sharedHost);
        var hostBatch = await bounded.DownloadAsync(Enumerable.Range(1, 8).Select(i => Request("host-" + i, "host-" + i)), Dir("per-host"));
        Need(hostBatch.Summary.Published == 8 && sharedHost.Peak == 2 && sharedHost.PeakPerHost == 2, "Same-host admission exceeded");
        var bodyStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var delayedBody = new Handler((_, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StreamContent(new NetworkBody(Png, false, TimeSpan.FromSeconds(30), bodyStarted)) }));
        await using var bodyEngine = new ImageDownloadEngine(new(), delayedBody);
        using var cancellation = new CancellationTokenSource();
        string canceledRoot = Dir("body-cancel");
        var pending = bodyEngine.DownloadAsync([Request("body-cancel", "cancel")], canceledRoot, cancellation: cancellation.Token);
        await bodyStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        cancellation.Cancel();
        var canceled = await pending;
        States(canceled, DownloadState.Canceled);
        Need(canceled.Summary.ActiveTransfers == 0 && !Directory.EnumerateFiles(canceledRoot).Any(), "Body cancellation left an active transfer or file");
        Clean(Dir("network"));
    }

    private static Task Naming()
    {
        var ids = new ImageIdentifiers("id", "00000", "Výrobce/PN", "SKU", "Internal", new Dictionary<string, string> { ["label"] = "Přívod" });
        string Pick(string template, string? fallback = null) => new ImageNamePlanner(new(template, fallback)).Plan(ids, null, ImageRole.Main, 1, true).Stem;
        Need(Pick("{InternalId}") == "Internal" && Pick("{EAN}") == "00000" && Pick("{MPN}") == "Výrobce_PN" &&
            Pick("{SKU}_{GTIN}") == "SKU_00000" && Pick("{Custom:label}") == "Přívod" && Pick("{Custom:none}", "SKU") == "SKU", "Templates");
        try { _ = Pick("{Custom:none}"); throw new InvalidOperationException("Missing value replaced silently"); }
        catch (ArgumentException error) { Need(error.Message.Contains("MissingIdentifier", StringComparison.Ordinal), "Missing diagnostic"); }
        try { _ = Pick("../../{EAN}"); throw new InvalidOperationException("Path-bearing template accepted"); }
        catch (ArgumentException error) { Need(error.Message.Contains("InvalidTemplateLiteral", StringComparison.Ordinal), "Template diagnostics"); }
        foreach (var (settings, main, gallery) in new[]
        {
            (new GalleryNumbering(), "00000", "00000_1"), (new GalleryNumbering(Width: 2, NumberMain: true), "00000_01", "00000_02"),
            (new GalleryNumbering(Width: 3), "00000", "00000_001")
        })
        {
            var planner = new ImageNamePlanner(new(Numbering: settings));
            Need(planner.Plan(ids, null, ImageRole.Main, 1, true).Stem == main && planner.Plan(ids, null, ImageRole.Gallery, 1, true).Stem == gallery, "Gallery numbering");
        }
        var structured = new ImageNamePlanner(new(Layout: ImageDirectoryLayout.SupplierProduct));
        string path = structured.Plan(ids with { Ean = "CoN.txt" }, "..\\D:/outside", ImageRole.Main, 1, true).RelativePath(".svg");
        Need(path == Path.Combine("_D__outside", "_CoN.txt", "_CoN.txt.svg"), path);
        return Task.CompletedTask;
    }

    private static async Task Duplicates()
    {
        using var server = new Handler((uri, _, _) => Task.FromResult(Reply(uri.AbsolutePath == "/different" ? Jpeg : Png)));
        var requests = new[]
        {
            Request("one", "img?sig=x&b=2", "00042", ImageRole.Main, product: "A", supplier: "Orion"),
            Request("same-url", "img?sig=x&b=2", "00042", ImageRole.Gallery, 1, "A", "Orion"),
            Request("same-content", "img?b=2&sig=x", "00042", ImageRole.Gallery, 2, "A", "Orion"),
            Request("other-product", "img?sig=x&b=2", "00043", ImageRole.Main, product: "B", supplier: "Orion"),
            Request("other-supplier", "img?sig=x&b=2", "00042", ImageRole.Main, product: "A", supplier: "Boreal"),
            Request("last", "different", "00042", ImageRole.Gallery, 3, "A", "Orion")
        };
        await using var engine = new ImageDownloadEngine(new(Naming: new(Layout: ImageDirectoryLayout.SupplierProduct),
            GalleryDuplicates: GalleryDuplicatePolicy.SkipIdentical), server);
        string root = Dir("duplicates");
        var batch = await engine.DownloadAsync(requests, root);
        States(batch, DownloadState.Completed, DownloadState.DuplicateUrl, DownloadState.DuplicateContent,
            DownloadState.Completed, DownloadState.Completed, DownloadState.Completed);
        Need(server.Calls.Count == 3 && batch.Results[1].Duplicates is { UrlRequest: "one", GalleryRequest: "one" } &&
            batch.Results[2].Duplicates is { ContentRequest: "one", GalleryRequest: "one" } &&
            batch.Results[3].Duplicates is { UrlRequest: "one", ContentRequest: "one" } &&
            batch.Results[4].OutputPath != batch.Results[0].OutputPath && batch.Results[3].OutputPath != batch.Results[0].OutputPath &&
            batch.Results[5].OutputPath!.EndsWith("00042_3.jpg", StringComparison.Ordinal) && batch.Results.All(r => r.Provenance?.Record == r.RequestId), "Duplicates/report");
        Write("synthetic-manifest.json", batch.Results.Select(result => result with
            { OutputPath = result.OutputPath == null ? null : Path.GetRelativePath(root, result.OutputPath) }));
        Write("directory-tree.json", Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(root, path)).Order().ToArray());
    }

    private static async Task Publication()
    {
        string root = Dir("publication");
        Directory.CreateDirectory(root);
        string existing = Path.Combine(root, "exists.png"), unrelated = Path.Combine(root, "unrelated.txt");
        File.WriteAllBytes(existing, "old"u8.ToArray());
        File.WriteAllText(unrelated, "retain me");
        File.WriteAllBytes(Path.Combine(root, "identical.png"), Png);
        async Task<ImageDownloadBatch> Run(DownloadCollision policy, params ImageDownloadRequest[] requests)
        {
            await using var engine = new ImageDownloadEngine(new(Collision: policy), new Handler((_, _, _) => Task.FromResult(Reply(Png))));
            return await engine.DownloadAsync(requests, root);
        }
        States(await Run(DownloadCollision.Conflict, Request("a", "a", "exists"), Request("b", "b", "identical")),
            DownloadState.NameConflict, DownloadState.ExistingIdentical);
        States(await Run(DownloadCollision.Skip, Request("a", "a", "exists")), DownloadState.SkippedExisting);
        var numbered = await Run(DownloadCollision.Unique, Request("a", "a", "exists"), Request("b", "b", "ExIsTs"));
        States(numbered, DownloadState.Completed, DownloadState.Completed);
        Need(numbered.Results[0].OutputPath!.EndsWith("exists (1).png", StringComparison.OrdinalIgnoreCase) &&
            numbered.Results[1].OutputPath!.EndsWith("exists (2).png", StringComparison.OrdinalIgnoreCase), "Collision numbering");
        using (var locked = new FileStream(existing, FileMode.Open, FileAccess.Read, FileShare.None))
            States(await Run(DownloadCollision.Overwrite, Request("a", "a", "exists")), DownloadState.FileError);
        Need(File.ReadAllText(existing) == "old", "Locked original damaged");
        States(await Run(DownloadCollision.Overwrite, Request("a", "a", "exists")), DownloadState.Completed);
        Need(File.ReadAllBytes(existing).SequenceEqual(Png), "Explicit overwrite did not publish");
        var collapsed = await Run(DownloadCollision.Conflict, Request("first", "slow", "A:B"), Request("second", "fast", "a?b"));
        States(collapsed, DownloadState.Completed, DownloadState.NameConflict);
        string obstructed = Path.Combine(root, "supplier");
        File.WriteAllText(obstructed, "no directory");
        await using var bad = new ImageDownloadEngine(new(Naming: new(Layout: ImageDirectoryLayout.Supplier)), new Handler((_, _, _) => Task.FromResult(Reply(Png))));
        States(await bad.DownloadAsync([Request("a", "a", supplier: "supplier")], root), DownloadState.FileError);
        Need(File.ReadAllText(obstructed) == "no directory" && File.ReadAllText(unrelated) == "retain me", "Foreign file changed");
        Clean(root);
    }

    private static async Task Hardening()
    {
        string reservedRoot = Dir("reserved");
        Directory.CreateDirectory(reservedRoot);
        string existing = Path.Combine(reservedRoot, "proof.png");
        File.WriteAllBytes(existing, Png);
        using var proofServer = new Handler((uri, _, _) => Task.FromResult(Reply(uri.AbsolutePath == "/different" ? OtherPng() : Png)));
        await using var proofEngine = new ImageDownloadEngine(new(Collision: DownloadCollision.Overwrite), proofServer);
        var proof = await proofEngine.DownloadAsync([Request("first", "same", "proof"), Request("also", "same", "PROOF"),
            Request("later", "different", "pRoOf")], reservedRoot);
        States(proof, DownloadState.ExistingIdentical, DownloadState.ExistingIdentical, DownloadState.NameConflict);
        Need(proof.Results[0].Sha256 == proof.Results[1].Sha256 && File.ReadAllBytes(existing).SequenceEqual(Png), "Confirmed file was modified");

        var requests = new[]
        {
            Request("shared-other", "a", "other", product: "other"),
            Request("late-gallery", "a", "same", ImageRole.Gallery, 3, "same"),
            Request("first-gallery", "b", "same", ImageRole.Gallery, 1, "same"),
            Request("eventual-main", "c", "same", ImageRole.Main, product: "same"),
            Request("early-fallback", "b", "blocked", ImageRole.Gallery, 1, "fallback"),
            Request("later-fallback", "a", "blocked", ImageRole.Gallery, 2, "fallback"),
            Request("blocked-main", "c", "blocked", ImageRole.Main, product: "fallback")
        };
        foreach (int workers in new[] { 1, 4 })
        {
            string root = Dir("hardening-" + workers);
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "blocked.png"), "previous content");
            using var server = new Handler(async (uri, _, token) =>
            {
                if (uri.AbsolutePath == "/c") await Task.Delay(20, token);
                return Reply(Png);
            });
            await using var engine = new ImageDownloadEngine(new(Network: new(Workers: workers), GalleryDuplicates: GalleryDuplicatePolicy.SkipIdentical), server);
            var result = await engine.DownloadAsync(requests, root);
            States(result, DownloadState.Completed, DownloadState.DuplicateUrl, DownloadState.DuplicateContent,
                DownloadState.Completed, DownloadState.Completed, DownloadState.DuplicateUrl, DownloadState.NameConflict);
            Need(result.Results[1].Duplicates.GalleryRequest == "eventual-main" && result.Results[2].Duplicates.GalleryRequest == "eventual-main" &&
                result.Results[5].Duplicates.GalleryRequest == "early-fallback" && result.Results[4].OutputPath!.EndsWith("blocked_1.png", StringComparison.Ordinal) &&
                server.Calls.Count == 3 && result.Results.Select(x => x.RequestId).SequenceEqual(requests.Select(x => x.Id)), "Gallery winner or shared transfer order");
            Clean(root);
        }
        using var shared=new Handler((_,_,_)=>Task.FromResult(Reply(Png)));
        await using var bounded=new ImageDownloadEngine(new(GalleryDuplicates:GalleryDuplicatePolicy.SkipIdentical),shared)
        {SharedStageLimit=Png.Length-1};
        string limited=Dir("shared-limit");
        var saturated=await bounded.DownloadAsync(requests[..4],limited);
        Need(saturated.Results[0].PublishedOwnFile && saturated.Results[1] is {State:DownloadState.LimitExceeded,Diagnostic:"SharedStageBudget"} &&
            saturated.Results[3].PublishedOwnFile && shared.Calls.Count==3,"Bounded retained payload leaves published files and records the late budget limit");
        Clean(limited);

        static byte[] OtherPng()
        {
            using var image = new MagickImage(MagickColors.Gold, 32, 24);
            return image.ToByteArray(MagickFormat.Png);
        }
    }

    private static async Task Measure()
    {
        byte[][] images = [Png, Jpeg, _fixtures[OriginalImageFormat.Bmp], _fixtures[OriginalImageFormat.Svg]];
        var input = Enumerable.Range(0, 1000).Select(index => Request("r" + index, "https://cdn" + (index % 5) + ".example/i/" + (index % 115),
            "P" + (index % 83).ToString("D3"), index < 83 ? ImageRole.Main : ImageRole.Gallery, product: "p" + index % 83)).ToArray();
        async Task<HttpResponseMessage> Receive(Uri uri, int _, CancellationToken token)
        {
            int value = int.Parse(uri.Segments[^1]);
            await Task.Delay(2 + value % 10, token);
            return value % 17 == 0 ? new(HttpStatusCode.NotFound) : value % 19 == 0 ? Reply("{\"error\":\"fixture\"}"u8.ToArray()) : Reply(images[value % images.Length]);
        }
        string parallel = Dir("measure-parallel"), serial = Dir("measure-serial");
        using var transport = new Handler(Receive);
        await using var engine = new ImageDownloadEngine(new(Network: new(PerHost: 2)), transport);
        using var sampleToken = new CancellationTokenSource();
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        long baseline = process.WorkingSet64, peak = baseline, temporary = 0;
        var sampler = Task.Run(async () =>
        {
            while (!sampleToken.IsCancellationRequested)
            {
                process.Refresh(); peak = Math.Max(peak, process.WorkingSet64);
                if (Directory.Exists(parallel)) temporary = Math.Max(temporary, Directory.EnumerateFiles(parallel, ".radimhub-batch-*.tmp").Sum(path =>
                {
                    try { return new FileInfo(path).Length; } catch (IOException) { return 0L; }
                }));
                await Task.Delay(10);
            }
        });
        ImageDownloadBatch batch;
        try { batch = await engine.DownloadAsync(input, parallel); }
        finally { sampleToken.Cancel(); await sampler; }
        Need(batch.Summary is { Finished: 1000, ActiveTransfers: 0 } && batch.Summary.Published > 800 && batch.Summary.Failed > 0 &&
            batch.Summary.HttpRequests == transport.Calls.Count && transport.Peak is > 1 and <= 4 && transport.PeakPerHost <= 2, "Bounded workers");

        await using var serialEngine = new ImageDownloadEngine(new(Network: new(Workers: 1)), new Handler(Receive));
        var comparison = await serialEngine.DownloadAsync(input, serial);
        string Row(ImageDownloadResult item) => string.Join('|', item.RequestId, item.State, item.Ordinal, item.OutputPath == null ? null : Path.GetFileName(item.OutputPath));
        Need(batch.Results.Select(Row).SequenceEqual(comparison.Results.Select(Row)), "Parallel naming differs");

        using var slow = new Handler((_, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StreamContent(new NetworkBody(Png, false, delay: TimeSpan.FromSeconds(30))) }));
        await using var cancelEngine = new ImageDownloadEngine(new(), slow);
        using var cancellation = new CancellationTokenSource();
        var pending = cancelEngine.DownloadAsync(input, Dir("measure-cancel"), cancellation: cancellation.Token);
        await slow.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var watch = Stopwatch.StartNew();
        cancellation.Cancel();
        var canceled = await pending;
        watch.Stop();
        Need(canceled.Summary is { Finished: 1000, Canceled: 1000, ActiveTransfers: 0 } && Directory.Exists(Dir("measure-cancel")), "Cancellation did not settle");
        Clean(parallel); Clean(serial); Clean(Dir("measure-cancel"));
        Write("measure.json", new
        {
            batch.Summary.Total, batch.Summary.HttpRequests, batch.Summary.Published, batch.Summary.Failed,
            duplicateUrl = batch.Results.Count(item => item.Duplicates.UrlRequest != null),
            duplicateContent = batch.Results.Count(item => item.Duplicates.ContentRequest != null), batch.Summary.TransferredBytes,
            milliseconds = batch.Elapsed.TotalMilliseconds, outputsPerSecond = batch.Summary.Published / batch.Elapsed.TotalSeconds,
            peakTransfers = transport.Peak, peakPerHost = transport.PeakPerHost, peakWorkingSetIncreaseBytes = peak - baseline,
            sampledPeakTemporaryBytes = temporary, cancellationMilliseconds = watch.Elapsed.TotalMilliseconds, deterministicAcrossConcurrency = true
        });
    }

    private sealed class Handler(Func<Uri, int, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        internal ConcurrentDictionary<string, int> Calls { get; } = new();
        private readonly ConcurrentDictionary<string, int> _hosts = new();
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _active, _peak, _peakPerHost;
        internal int Peak => _peak;
        internal int PeakPerHost => _peakPerHost;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            Need(request.Headers.Authorization == null && !request.Headers.Contains("Cookie"), "Credentials forwarded");
            int count = Calls.AddOrUpdate(uri.AbsoluteUri, 1, (_, value) => value + 1);
            Max(ref _peak, Interlocked.Increment(ref _active));
            Max(ref _peakPerHost, _hosts.AddOrUpdate(uri.IdnHost, 1, (_, value) => value + 1));
            Started.TrySetResult();
            try { return await send(uri, count, cancellationToken); }
            finally { Interlocked.Decrement(ref _active); _hosts.AddOrUpdate(uri.IdnHost, 0, (_, value) => value - 1); }
        }

        private static void Max(ref int location, int value)
        {
            int current;
            do { current = Volatile.Read(ref location); if (current >= value) return; }
            while (Interlocked.CompareExchange(ref location, value, current) != current);
        }
    }

    private sealed class NetworkBody(byte[] data, bool interrupt, TimeSpan delay = default, TaskCompletionSource? started = null) : Stream
    {
        private int _position;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            started?.TrySetResult();
            if (delay != TimeSpan.Zero) await Task.Delay(delay, token);
            if (interrupt && _position != 0) throw new IOException("Synthetic interrupted body");
            int count = Math.Min(Math.Min(buffer.Length, data.Length - _position), 128);
            data.AsMemory(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
