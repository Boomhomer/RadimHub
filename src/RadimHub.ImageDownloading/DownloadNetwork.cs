using System.Buffers;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace RadimHub.ImageDownloading;

public sealed record DownloadNetworkOptions(int Workers = 4, int PerHost = 2, int ConnectSeconds = 10,
    int AttemptSeconds = 30, int Retries = 2, int RetryDelayMilliseconds = 250, int Redirects = 5,
    bool AllowPublicHttp = false)
{
    /// <summary>Request headers sent instead of the default RadimHub user agent. Null keeps the default.</summary>
    public string? UserAgent { get; init; }
    public string? AcceptLanguage { get; init; }

    internal void Validate()
    {
        if (Workers is < 1 or > 8 || PerHost is < 1 or > 8 || ConnectSeconds is < 1 or > 30 ||
            AttemptSeconds < ConnectSeconds || AttemptSeconds > 120 || Retries is < 0 or > 3 ||
            RetryDelayMilliseconds is < 50 or > 5000 || Redirects is < 0 or > 8)
            throw new ArgumentOutOfRangeException(nameof(DownloadNetworkOptions));
    }
}

internal enum Failure { Url, Http, Network, Timeout, ByteLimit, Disk, Invalid, Format }

internal sealed class DownloadFailure(Failure kind, string code, bool retry = false, TimeSpan? wait = null) : Exception(code)
{
    internal Failure Kind { get; } = kind;
    internal bool Retry { get; } = retry;
    internal TimeSpan? Wait { get; } = wait;
}

internal readonly record struct Transfer(long Bytes, string Sha256);

internal sealed class DownloadNetwork : IDisposable
{
    private readonly HttpClient _client;
    private readonly DownloadNetworkOptions _options;

    internal DownloadNetwork(DownloadNetworkOptions options, HttpMessageHandler? testHandler = null)
    {
        _options = options;
        _client = new(testHandler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false,
            MaxResponseHeadersLength = 32, ConnectTimeout = TimeSpan.FromSeconds(options.ConnectSeconds),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2), MaxConnectionsPerServer = options.PerHost,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            ConnectCallback = Connect
        }) { Timeout = Timeout.InfiniteTimeSpan };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent ?? "RadimHub-ImageDownloading/1.0");
        if (options.AcceptLanguage != null) _client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(options.AcceptLanguage);
    }

    internal static Uri Target(string raw, bool http, Uri? previous = null)
    {
        if (string.IsNullOrEmpty(raw) || raw.Length > 8192 || raw.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\') ||
            !Uri.TryCreate(raw, UriKind.Absolute, out var uri) || uri.HostNameType is UriHostNameType.Unknown or UriHostNameType.Basic ||
            uri.UserInfo.Length != 0 || raw.Contains('#') || uri.IdnHost.Length == 0 ||
            (uri.Scheme != "https" && !(uri.Scheme == "http" && http && uri.Query.Length == 0 && previous?.Scheme != "https")))
            throw new DownloadFailure(Failure.Url, "UrlPolicy");
        string host = uri.IdnHost.TrimEnd('.');
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
            (IPAddress.TryParse(host.Trim('[', ']'), out var ip) && !PublicAddress(ip)))
            throw new DownloadFailure(Failure.Url, "DestinationAddress");
        return uri;
    }

    /// <summary>Copies public request headers. Credentials never pass through this library.</summary>
    internal static void Apply(HttpRequestMessage message, IReadOnlyDictionary<string, string>? headers)
    {
        if (headers == null) return;
        foreach (var (name, value) in headers)
        {
            if (Private(name)) throw new DownloadFailure(Failure.Url, "HeaderPolicy");
            message.Headers.Remove(name);
            message.Headers.TryAddWithoutValidation(name, value);
        }
    }

    private static bool Private(string name) => name.Trim().ToLowerInvariant() is "cookie" or "authorization" or "proxy-authorization" or "host";

    internal static string Display(Uri? uri) => uri == null ? "[unavailable]" : uri.GetLeftPart(UriPartial.Authority);

    private static readonly IPNetwork[] Restricted = new[]
    {
        "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12",
        "192.0.0.0/24", "192.0.2.0/24", "192.88.99.0/24", "192.168.0.0/16", "198.18.0.0/15", "198.51.100.0/24",
        "203.0.113.0/24", "224.0.0.0/4", "240.0.0.0/4", "2001::/23", "2001:db8::/32", "2002::/16", "3fff::/20"
    }.Select(IPNetwork.Parse).ToArray();
    private static readonly IPNetwork GlobalV6 = IPNetwork.Parse("2000::/3");

    internal static bool PublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        return (address.AddressFamily == AddressFamily.InterNetwork ||
            address.AddressFamily == AddressFamily.InterNetworkV6 && address.ScopeId == 0 && GlobalV6.Contains(address)) &&
            !Restricted.Any(network => network.Contains(address));
    }

    private static ValueTask<Stream> Connect(SocketsHttpConnectionContext context, CancellationToken token) =>
        ConnectChecked(context.DnsEndPoint.Host, context.DnsEndPoint.Port, Dns.GetHostAddressesAsync, Dial, token);

    internal static async ValueTask<Stream> ConnectChecked(string host, int port,
        Func<string, CancellationToken, Task<IPAddress[]>> resolve,
        Func<IPAddress, int, CancellationToken, ValueTask<Stream>> dial, CancellationToken token)
    {
        IPAddress[] candidates = await resolve(host, token).ConfigureAwait(false);
        if (candidates.Length == 0) throw new SocketException((int)SocketError.HostNotFound);
        if (candidates.Length > 64 || candidates.Any(address => !PublicAddress(address)))
            throw new DownloadFailure(Failure.Url, "DestinationAddress");
        SocketException? last = null;
        foreach (var address in candidates)
        {
            token.ThrowIfCancellationRequested();
            try { return await dial(address, port, token).ConfigureAwait(false); }
            catch (SocketException error) { last = error; }
        }
        throw last!;
    }

    private static async ValueTask<Stream> Dial(IPAddress address, int port, CancellationToken token)
    {
        var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(address, port, token).ConfigureAwait(false);
            if (socket.RemoteEndPoint is not IPEndPoint peer || !peer.Address.Equals(address) || peer.Port != port)
                throw new DownloadFailure(Failure.Url, "EndpointMismatch");
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch { socket.Dispose(); throw; }
    }

    internal async Task<Transfer> FetchAsync(Uri initial, Stream target, long maxBytes,
        Func<string, SemaphoreSlim> hostGate, Action<int> attemptStarted,
        Action<int, long?> bytesReceived, Action<int> activity, CancellationToken cancellation,
        Action<HttpRequestMessage>? prepare = null, Action<Uri, HttpContent>? answered = null)
    {
        for (int attempt = 1; ; attempt++)
        {
            cancellation.ThrowIfCancellationRequested();
            attemptStarted(attempt);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(_options.AttemptSeconds));
            DownloadFailure failure;
            try { return await OnceAsync(initial, target, maxBytes, hostGate, bytesReceived, activity, timeout.Token, prepare, answered).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { failure = new(Failure.Timeout, "AttemptTimeout", true); }
            catch (HttpRequestException error) { failure = HttpFailure(error); }
            catch (DownloadFailure error) { failure = error; }
            cancellation.ThrowIfCancellationRequested();
            var minimum = TimeSpan.FromMilliseconds(Math.Min(10_000, _options.RetryDelayMilliseconds * attempt + Random.Shared.Next(50)));
            var delay = failure.Wait is { } retryAfter && retryAfter > minimum ? retryAfter : minimum;
            if (!failure.Retry || attempt > _options.Retries || delay > TimeSpan.FromSeconds(15)) throw failure;
            target.SetLength(0);
            target.Position = 0;
            await Task.Delay(delay, cancellation).ConfigureAwait(false);
        }
    }

    private async Task<Transfer> OnceAsync(Uri uri, Stream target, long maxBytes, Func<string, SemaphoreSlim> hostGate,
        Action<int, long?> bytesReceived, Action<int> activity, CancellationToken token,
        Action<HttpRequestMessage>? prepare, Action<Uri, HttpContent>? answered)
    {
        for (int redirect = 0; ; redirect++)
        {
            var gate = hostGate(uri.IdnHost.TrimEnd('.'));
            await gate.WaitAsync(token).ConfigureAwait(false);
            activity(1);
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                prepare?.Invoke(request);
                using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                int status = (int)response.StatusCode;
                if (status is 301 or 302 or 303 or 307 or 308)
                {
                    if (redirect == _options.Redirects || response.Headers.Location is not { } location) throw new DownloadFailure(Failure.Url, "RedirectPolicy");
                    // Reject ambiguities in the original Location before escaping or resolving it. Only a plain space after the server name is read as browsers read it.
                    string raw = location.OriginalString;
                    if (raw.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) && c != ' ' || c == '\\') || raw.StartsWith(' ') || raw.EndsWith(' ') ||
                        Regex.IsMatch(raw, "^(?:[^/?#]*:)?//[^/?#]* |^[^/?#]* [^/?#]*:") || !Uri.TryCreate(uri, raw.Replace(" ", "%20"), out var next))
                        throw new DownloadFailure(Failure.Url, "RedirectPolicy");
                    var destination = Target(next.AbsoluteUri, _options.AllowPublicHttp, uri);
                    if (!destination.Authority.Equals(uri.Authority, StringComparison.OrdinalIgnoreCase) &&
                        uri.Query.Length != 0 && destination.Query.Equals(uri.Query, StringComparison.Ordinal))
                        throw new DownloadFailure(Failure.Url, "RedirectQueryForwarding");
                    uri = destination;
                    continue;
                }
                if (status != 200)
                {
                    var after = response.Headers.RetryAfter;
                    throw new DownloadFailure(Failure.Http, "HTTP " + status, status is 408 or 429 or 500 or 502 or 503 or 504,
                        after?.Delta ?? (after?.Date - DateTimeOffset.UtcNow));
                }
                answered?.Invoke(uri, response.Content);
                return await ReceiveAsync(response.Content, target, maxBytes, bytesReceived, token).ConfigureAwait(false);
            }
            finally { activity(-1); gate.Release(); }
        }
    }

    private static async Task<Transfer> ReceiveAsync(HttpContent content, Stream target, long maxBytes,
        Action<int, long?> received, CancellationToken token)
    {
        long? length = content.Headers.ContentLength;
        if (length > maxBytes) throw new DownloadFailure(Failure.ByteLimit, "ContentLengthBudget");
        if (content.Headers.ContentEncoding.Count != 0) throw new DownloadFailure(Failure.Invalid, "UnsupportedContentEncoding");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var body = await OpenBodyAsync(content, token).ConfigureAwait(false);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            long total = 0;
            while (true)
            {
                int count;
                try { count = await body.ReadAsync(buffer.AsMemory(0, 65536), token).ConfigureAwait(false); }
                catch (IOException) { throw new DownloadFailure(Failure.Network, "ResponseInterrupted", true); }
                if (count == 0) break;
                total += count;
                received(count, length);
                if (total > maxBytes) throw new DownloadFailure(Failure.ByteLimit, "StreamByteBudget");
                hash.AppendData(buffer, 0, count);
                await target.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            }
            if (length != null && length != total) throw new DownloadFailure(Failure.Network, "IncompleteResponse", true);
            return new(total, Convert.ToHexString(hash.GetHashAndReset()));
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static async Task<Stream> OpenBodyAsync(HttpContent content, CancellationToken token)
    {
        try { return await content.ReadAsStreamAsync(token).ConfigureAwait(false); }
        catch (IOException) { throw new DownloadFailure(Failure.Network, "ResponseInterrupted", true); }
    }

    private static DownloadFailure HttpFailure(HttpRequestException error)
    {
        if (error.HttpRequestError == HttpRequestError.SecureConnectionError)
            return new(Failure.Network, "SecureConnectionError");
        for (Exception? cause = error; cause != null; cause = cause.InnerException)
        {
            if (cause is DownloadFailure policy) return policy;
            if (cause is TimeoutException) return new(Failure.Timeout, "ConnectTimeout", true);
        }
        return new(Failure.Network, error.HttpRequestError.ToString(), error.HttpRequestError is
            HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.ResponseEnded);
    }

    public void Dispose() => _client.Dispose();
}
