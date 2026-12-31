using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using RadimHub.Harvester;
using RadimHub.Modules.Harvester.Data;

/// <summary>The real browser of Windows over made-up pages of a server on this computer. Nothing goes to the network.</summary>
internal static class HarvesterBrowserTests
{
    private static readonly WindowsBrowser.Limits Quick = new(TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(200));

    internal static void Register(Action<string, Action> run)
    {
        void Case(string name, Func<Task> test) => run("Harvester browser: " + name, () => Task.Run(test).GetAwaiter().GetResult());
        Case("a gallery drawn by a script, more pages in one browser", Script);
        Case("a check of the browser that reloads the page", Reload);
        Case("a refusal, a page without a gallery and no answer", Reasons);
        Case("cancel in the middle and the next job", Cancel);
        Case("addresses inside the network stay forbidden", Forbidden);
        Case("a missing browser does not stop the rest", Missing);
        Case("the profile and the processes are gone in the end", Cleanup);
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static int Count(Uri page, string html) => Regex.Count(html, "<img class=\"g\"");
    private static WindowsBrowser Browser() => new(address => address.Equals(IPAddress.Loopback), Quick);

    private static async Task Script()
    {
        using var web = new LocalWeb(path => path switch
        {
            "/a" => (200, "<body><script>setTimeout(() => document.body.innerHTML = '<img class=\"g\"><img class=\"g\">', 700)</script></body>"),
            "/b" => (200, "<body><img class=\"g\"></body>"), _ => (404, "")
        });
        await using var browser = Browser();
        var pages = await Task.WhenAll(browser.OpenAsync(web.Page("/a"), Count, default), browser.OpenAsync(web.Page("/b"), Count, default));
        Check(pages[0].Html is { } first && Count(web.Page("/a"), first) == 2 && pages[0].Address == web.Page("/a"), "script: " + pages[0].Error);
        Check(pages[1].Html is { } second && Count(web.Page("/b"), second) == 1 && pages[1].Address == web.Page("/b"), "second page: " + pages[1].Error);
    }

    private static async Task Reload()
    {
        int asked = 0;
        using var web = new LocalWeb(path => path != "/p" ? (404, "") : Interlocked.Increment(ref asked) == 1 ?
            (202, "<script>setTimeout(() => location.reload(), 500)</script>") : (200, "<body><img class=\"g\"></body>"));
        await using var browser = Browser();
        var page = await browser.OpenAsync(web.Page("/p"), Count, default);
        Check(asked == 2 && page.Html != null, $"{asked} {page.Error}");
    }

    private static async Task Reasons()
    {
        using var web = new LocalWeb(path => path switch { "/403" => (403, "<body>ne</body>"), "/prazdna" => (200, "<body>nic</body>"), "/ticho" => null, _ => (404, "") });
        await using var browser = Browser();
        var refused = await browser.OpenAsync(web.Page("/403"), Count, default);
        Check(refused is { Html: null, Error: "HTTP 403" }, "refused: " + refused.Error);
        var empty = await browser.OpenAsync(web.Page("/prazdna"), Count, default);
        Check(empty.Html?.Contains("nic", StringComparison.Ordinal) == true && empty.Error == null, "empty: " + empty.Error);
        var silent = await browser.OpenAsync(web.Page("/ticho"), Count, default);
        Check(silent is { Html: null, Error: "Timeout" }, "silent: " + silent.Error);
        // News of the silent page must not be taken for the next one.
        var after = await browser.OpenAsync(web.Page("/prazdna"), Count, default);
        Check(after.Html?.Contains("nic", StringComparison.Ordinal) == true, "after: " + after.Error);
    }

    private static async Task Cancel()
    {
        using var web = new LocalWeb(path => path == "/ticho" ? null : (200, "<body><img class=\"g\"></body>"));
        await using var browser = Browser();
        using var cancellation = new CancellationTokenSource();
        var pending = browser.OpenAsync(web.Page("/ticho"), Count, cancellation.Token);
        for (int i = 0; i < 300 && !web.Asked.Contains("/ticho"); i++) await Task.Delay(100);
        cancellation.Cancel();
        try { await pending; Check(false, "The page was not canceled."); }
        catch (OperationCanceledException) { }
        Check((await browser.OpenAsync(web.Page("/p"), Count, default)).Html != null, "The browser did not start again.");
    }

    private static async Task Forbidden()
    {
        using var inside = new LocalWeb(_ => (200, "tajne"), IPAddress.Parse("127.0.0.2"));
        using var web = new LocalWeb(path => path switch
        {
            "/p" => (200, $"<body><img class=\"g\"><img src=\"{inside.Page("/obrazek")}\"><iframe src=\"{inside.Page("/ram")}\"></iframe><script>fetch('{inside.Page("/dotaz")}', {{ mode: 'no-cors' }}).catch(() => 0)</script></body>"),
            "/ven" => (200, $"<body>nic<script>setTimeout(() => location.href = '{inside.Page("/stranka")}', 300)</script></body>"), _ => (404, "")
        });
        await using var browser = Browser();
        Check((await browser.OpenAsync(inside.Page("/primo"), Count, default)).Error == "DestinationAddress", "direct");
        Check((await browser.OpenAsync(web.Page("/p"), Count, default)).Html != null, "page");
        var away = await browser.OpenAsync(web.Page("/ven"), Count, default);
        Check(away.Html?.Contains("tajne", StringComparison.Ordinal) != true, "The page led inside.");
        Check(inside.Asked.IsEmpty, "The server inside was asked: " + string.Join(' ', inside.Asked));
    }

    private static async Task Missing()
    {
        await using var browser = new WindowsBrowser(_ => true, Quick, () => false);
        for (int i = 0; i < 2; i++) Check(await browser.OpenAsync(new("http://127.0.0.1:9/"), Count, default) is { Html: null, Error: Harvest.BrowserMissing }, "reason");
    }

    private static async Task Cleanup()
    {
        using var web = new LocalWeb(_ => (200, "<body><img class=\"g\"></body>"));
        var browser = Browser();
        Check((await browser.OpenAsync(web.Page("/p"), Count, default)).Html != null, "page");
        string profile = browser.Profile!;
        int id = browser.Process!.Id;
        Check(Directory.Exists(profile) && profile.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase), "profile " + profile);
        await browser.DisposeAsync();
        await browser.DisposeAsync();
        Check(!Directory.Exists(profile), "The profile is left: " + profile);
        bool running = true;
        try { using var process = System.Diagnostics.Process.GetProcessById(id); running = !process.HasExited; }
        catch (ArgumentException) { running = false; }
        Check(!running, "The browser still runs.");
    }

    /// <summary>A tiny server. No answer for a path (null) keeps the connection open and silent.</summary>
    private sealed class LocalWeb : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _end = new();
        private readonly Func<string, (int Status, string Body)?> _answer;
        public ConcurrentQueue<string> Asked { get; } = new();

        public LocalWeb(Func<string, (int, string)?> answer, IPAddress? address = null)
        {
            _answer = answer;
            _listener = new(address ?? IPAddress.Loopback, 0);
            _listener.Start();
            _ = AcceptAsync();
        }

        public Uri Page(string path) => new($"http://{_listener.LocalEndpoint}{path}");

        private async Task AcceptAsync()
        {
            try { while (true) _ = ServeAsync(await _listener.AcceptTcpClientAsync(_end.Token)); }
            catch (Exception error) when (error is OperationCanceledException or SocketException or ObjectDisposedException) { }
        }

        private async Task ServeAsync(TcpClient client)
        {
            using (client)
                try
                {
                    var stream = client.GetStream();
                    using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
                    if (await reader.ReadLineAsync(_end.Token) is not { Length: > 0 } line) return; // the browser opens spare connections
                    while (await reader.ReadLineAsync(_end.Token) is { Length: > 0 }) { }
                    string path = line.Split(' ')[1];
                    Asked.Enqueue(path);
                    if (_answer(path) is not { } answer) { await Task.Delay(Timeout.Infinite, _end.Token); return; }
                    byte[] body = Encoding.UTF8.GetBytes(answer.Body);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {answer.Status} X\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n"), _end.Token);
                    await stream.WriteAsync(body, _end.Token);
                }
                catch (Exception error) when (error is OperationCanceledException or IOException or ObjectDisposedException) { }
        }

        public void Dispose() { _end.Cancel(); _listener.Stop(); }
    }
}
