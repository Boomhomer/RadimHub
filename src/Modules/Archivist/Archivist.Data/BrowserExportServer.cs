using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <param name="Exported">False means unknown: the database was not found or not readable and no folder was written.</param>
public sealed record BrowserExportResult(bool Exported, bool Complete, int Blobs, string? Reason);

/// <summary>
/// Copies the image database of PostcardCollector out of the user's own browser. A browser shows the database only to pages
/// of its origin, so a small server takes the address of the stopped application and offers one page under a secret path.
/// The user opens it in the right browser; nothing is launched, attached or written into a profile. The page opens the
/// existing database in one read-only transaction, which is a snapshot of all keys and images at one moment, and sends the
/// bytes here, where they go to a new folder. At the end it reads everything once more: a database that changed meanwhile was
/// still in use, so the copy is marked incomplete. Only the count of the rechecked images makes the copy a proven one.
/// </summary>
public sealed class BrowserExportServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly string _target, _origin, _path;
    private readonly OutputHooks? _hooks;
    private readonly JsonArray _entries = [];

    public BrowserExportServer(string target, int port = 8000) : this(target, port, null) { }

    internal BrowserExportServer(string target, int port, OutputHooks? hooks)
    {
        _target = target;
        _hooks = hooks;
        _origin = $"http://localhost:{port.ToString(CultureInfo.InvariantCulture)}";
        _path = "/archivist-export-" + RandomNumberGenerator.GetHexString(32, lowercase: true);
        using (new NewFolder(target, 0, hooks)) { } // refuses a bad target before the user opens anything
        _listener.Prefixes.Add(_origin + "/");
        try { _listener.Start(); }
        catch (HttpListenerException error) { throw new MigrationException("portInUse", "Adresu nelze použít. Nejdřív ukončete původní aplikaci (Ctrl+C v jejím okně).", error); }
    }

    public Uri Address => new(_origin + _path);

    public async Task<BrowserExportResult> RunAsync(CancellationToken token = default)
    {
        using var stop = token.Register(_listener.Stop);
        NewFolder? folder = null;
        JsonObject? database = null;
        try
        {
            while (true)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync().ConfigureAwait(false); }
                catch (Exception error) when (error is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    token.ThrowIfCancellationRequested();
                    throw new IOException("Místní server se zastavil.", error);
                }
                var request = context.Request;
                string path = request.Url!.AbsolutePath;
                if (request.HttpMethod == "GET" && path == _path) { await Page(context).ConfigureAwait(false); continue; }
                // Another page in the same browser knows neither the path nor may it claim this origin.
                if (request.HttpMethod != "POST" || !path.StartsWith(_path + "/", StringComparison.Ordinal) || request.Headers["Origin"] != _origin) { Refuse(context, 404); continue; }
                try
                {
                    switch (path[_path.Length..])
                    {
                        case "/unavailable" when folder == null:
                            string reason = Code(await Body(request, token).ConfigureAwait(false));
                            await Reply(context, new()).ConfigureAwait(false);
                            return new(false, false, 0, reason);
                        case "/begin" when folder == null:
                            database = await Body(request, token).ConfigureAwait(false);
                            folder = new NewFolder(_target, 0, _hooks);
                            folder.AddFolder(BrowserExport.BlobFolder);
                            await Reply(context, new()).ConfigureAwait(false);
                            break;
                        case "/blob" when folder != null:
                            await Save(folder, request, token).ConfigureAwait(false);
                            await Reply(context, new()).ConfigureAwait(false);
                            break;
                        case "/finish" when folder != null:
                            var finish = await Body(request, token).ConfigureAwait(false);
                            var problems = finish["problems"]!.DeepClone().AsArray();
                            int keys = database!["keyCount"]!.GetValue<int>(), rechecked = finish["recheckedKeys"]?.GetValue<int>() ?? -1;
                            if (rechecked != keys) problems.Add((JsonNode)new JsonObject { ["ordinal"] = -1, ["reason"] = BrowserExport.NotProven });
                            bool complete = problems.Count == 0 && keys == _entries.Count;
                            folder.Write(BrowserExport.ManifestName, StrictJson.Write(new JsonObject
                            {
                                ["format"] = BrowserExport.Format, ["version"] = 1, ["origin"] = _origin, ["database"] = BrowserExport.Database, ["databaseVersion"] = database["version"]?.DeepClone(),
                                ["stores"] = database["stores"]?.DeepClone(), ["store"] = BrowserExport.Store, ["complete"] = complete, ["keyCount"] = keys, ["recheckedKeys"] = rechecked, ["entries"] = _entries, ["problems"] = problems
                            }));
                            folder.Publish(token);
                            await Reply(context, new() { ["complete"] = complete, ["blobs"] = _entries.Count }).ConfigureAwait(false);
                            return new(true, complete, _entries.Count, null);
                        case "/abort": Refuse(context, 200); throw new MigrationException("exportInterrupted", "Kopírování z prohlížeče se přerušilo. Nic nebylo označeno za hotové.");
                        default: Refuse(context, 409); break;
                    }
                }
                catch (Exception error) when (error is not MigrationException { Code: "exportInterrupted" }) { Refuse(context, 500); throw; }
            }
        }
        catch (Exception error) { folder?.Abandon(error); throw; }
        finally { folder?.Dispose(); }
    }

    private async Task Save(NewFolder folder, HttpListenerRequest request, CancellationToken token)
    {
        // HttpListener decodes a query by its own code page; the raw text is always UTF-8 here.
        var query = request.RawUrl![(request.RawUrl!.IndexOf('?') + 1)..].Split('&').Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1].Replace('+', ' ')), StringComparer.Ordinal);
        string name = (_entries.Count + 1).ToString("D6", CultureInfo.InvariantCulture);
        using var body = new HeadStream(request.InputStream);
        string format = ImageFormat.Of(await body.ReadHeadAsync(token).ConfigureAwait(false));
        name = $"{name}.{format}";
        var (length, sha) = await folder.WriteAsync($"{BrowserExport.BlobFolder}/{name}", body, token).ConfigureAwait(false);
        if (length.ToString(CultureInfo.InvariantCulture) != query["bytes"] || sha != query["sha256"])
            throw new MigrationException("transferDamaged", "Přenesený obrázek se liší od obrázku v prohlížeči. Nic nebylo označeno za hotové.");
        var entry = new JsonObject { ["key"] = query["key"], ["file"] = name, ["bytes"] = length, ["sha256"] = sha, ["type"] = query["type"] };
        if (query["name"].Length > 0) entry["originalName"] = query["name"];
        if (long.TryParse(query["modified"], CultureInfo.InvariantCulture, out long modified)) entry["lastModified"] = modified;
        _entries.Add((JsonNode)entry);
    }

    private static async Task<JsonObject> Body(HttpListenerRequest request, CancellationToken token)
    {
        if (request.ContentLength64 is < 0 or > 64 << 20) throw new MigrationException("badRequest", "Neplatný požadavek stránky.");
        byte[] bytes = new byte[request.ContentLength64];
        await request.InputStream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return StrictJson.Parse(bytes) as JsonObject ?? throw new MigrationException("badRequest", "Neplatný požadavek stránky.");
    }

    private static string Code(JsonObject body) => StrictJson.Text(body["reason"]) is { Length: > 0 and <= 40 } text && text.All(char.IsAsciiLetter) ? text : "unknown";

    private static async Task Page(HttpListenerContext context)
    {
        using var page = typeof(BrowserExportServer).Assembly.GetManifestResourceStream("browser-export.html")!;
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers["Cache-Control"] = "no-store";
        context.Response.Headers["Content-Security-Policy"] = "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'";
        await page.CopyToAsync(context.Response.OutputStream).ConfigureAwait(false);
        context.Response.Close();
    }

    private static async Task Reply(HttpListenerContext context, JsonObject value)
    {
        context.Response.ContentType = "application/json";
        context.Response.Headers["Cache-Control"] = "no-store";
        await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(value.ToJsonString())).ConfigureAwait(false);
        context.Response.Close();
    }

    private static void Refuse(HttpListenerContext context, int status)
    {
        try { context.Response.StatusCode = status; context.Response.Close(); }
        catch (Exception error) when (error is HttpListenerException or ObjectDisposedException or InvalidOperationException) { }
    }

    public void Dispose() => _listener.Close();

    /// <summary>Shows the first bytes of a stream and then returns them again as part of it.</summary>
    private sealed class HeadStream(Stream inner) : Stream
    {
        private byte[] _head = [];
        private int _used;

        internal async Task<byte[]> ReadHeadAsync(CancellationToken token)
        {
            byte[] buffer = new byte[ImageFormat.HeaderBytes];
            int read = await inner.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, token).ConfigureAwait(false);
            return _head = buffer[..read];
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            if (_used == _head.Length) return inner.ReadAsync(buffer, token);
            int count = Math.Min(buffer.Length, _head.Length - _used);
            _head.AsMemory(_used, count).CopyTo(buffer);
            _used += count;
            return ValueTask.FromResult(count);
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
