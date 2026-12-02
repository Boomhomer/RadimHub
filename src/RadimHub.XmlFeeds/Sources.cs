using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace RadimHub.XmlFeeds;

internal sealed record Transfer(DateTimeOffset? Modified, string? Endpoint = null, string? ETag = null, bool Unchanged = false);
internal interface ISourceAdapter
{
    // The caller owns the stream. Ask for staging only when a response has a body to copy.
    Task<Transfer> Copy(Source source, Func<long?, (Stream Stream, long Limit)> staging, Validator? validator, CancellationToken token);
}

internal sealed class CopyPolicy(AcquisitionLimits limits, Action<AcquisitionProgress>? progress)
{
    internal async Task<long> Copy(Stream input, Stream output, long maximum, string stage, CancellationToken token, bool diskLimited = false)
    {
        byte[] buffer = new byte[65536];
        long total = 0, reported = 0;
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(token);
        while (true)
        {
            idle.CancelAfter(limits.Idle);
            int n;
            try { n = await input.ReadAsync(buffer,idle.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new TimeoutException("IdleTimeout"); }
            idle.CancelAfter(Timeout.InfiniteTimeSpan);
            if (n == 0) return total;
            if (n > maximum-total)
            {
                if (diskLimited) throw new AcquisitionException("TransferDiskBudget");
                throw new InvalidDataException("ByteLimit");
            }
            await output.WriteAsync(buffer.AsMemory(0,n),token).ConfigureAwait(false);
            total += n;
            if (total-reported >= 1<<20) { progress?.Invoke(new(stage,total)); reported = total; }
        }
    }
}

internal sealed class FileSource(AcquisitionLimits limits, CopyPolicy copy) : ISourceAdapter
{
    public async Task<Transfer> Copy(Source s, Func<long?, (Stream Stream, long Limit)> staging, Validator? validator, CancellationToken token)
    {
        if (s.ApprovalRequired) throw new InvalidOperationException("ApprovalRequired");
        string path = Path.GetFullPath(s.Location);
        if (Paths.Network(path) && (!s.TrustNetwork || !path.StartsWith(@"\\")))
            throw new InvalidDataException("NetworkTrust");
        Paths.CheckLinks(path);
        if (s.Kind == SourceKind.Folder)
        {
            FileInfo? best = null;
            foreach (var candidate in new DirectoryInfo(path).EnumerateFiles(s.Pattern,SearchOption.TopDirectoryOnly))
            {
                token.ThrowIfCancellationRequested();
                if (candidate.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                int order = best == null ? 0 : candidate.LastWriteTimeUtc.CompareTo(best.LastWriteTimeUtc);
                if (best == null || (s.OldestFirst ? order < 0 : order > 0) ||
                    (order == 0 && string.CompareOrdinal(candidate.Name,best.Name) < 0)) best = candidate;
            }
            path = best?.FullName ?? throw new FileNotFoundException();
        }
        Paths.CheckLinks(path);
        using var input = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
        long length = input.Length;
        var modified = File.GetLastWriteTimeUtc(path);
        if (length > limits.InputBytes) throw new InvalidDataException("ByteLimit");
        var (output, maximum) = staging(length);
        long copied = await copy.Copy(input,output,maximum,"Copying",token,maximum<limits.InputBytes);
        if (copied != length || input.Length != length || File.GetLastWriteTimeUtc(path) != modified)
            throw new IOException("SourceChanged");
        if (Paths.Network(path))
        {
            using var reopened = File.OpenRead(path);
            byte[] check = await SHA256.HashDataAsync(reopened,token);
            output.Position = 0;
            byte[] received = await SHA256.HashDataAsync(output,token);
            if (!check.SequenceEqual(received)) throw new IOException("SourceChanged");
        }
        return new(modified);
    }
}

internal sealed class HttpSource(AcquisitionLimits limits, CopyPolicy copy, SecretVault? vault,
    System.Security.Cryptography.X509Certificates.X509ChainPolicy? chainPolicy = null,
    SourceSecret? sessionSecret = null) : ISourceAdapter
{
    // Connect to the actual address checked here, including after every redirect.
    private static readonly System.Net.IPNetwork[] PrivateOrSpecial = new[]
    {
        "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16",
        "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24", "192.88.99.0/24", "192.168.0.0/16",
        "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/4", "240.0.0.0/4",
        "2001::/23", "2001:db8::/32", "2002::/16", "3fff::/20"
    }.Select(s => System.Net.IPNetwork.Parse(s)).ToArray();
    private static readonly System.Net.IPNetwork GlobalV6 = System.Net.IPNetwork.Parse("2000::/3");
    internal static bool IsPublic(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily == AddressFamily.InterNetworkV6 && !GlobalV6.Contains(ip)) return false;
        return !PrivateOrSpecial.Any(range => range.Contains(ip));
    }
    internal static bool AllowsAddress(Source source, Uri target, IPAddress address)
    {
        if (source.ApprovalRequired) return false;
        var initial = new Uri(source.Location);
        string origin = target.GetLeftPart(UriPartial.Authority);
        bool first = origin.Equals(initial.GetLeftPart(UriPartial.Authority),StringComparison.OrdinalIgnoreCase);
        if (!first && !(source.RedirectOrigins ?? []).Contains(origin,StringComparer.OrdinalIgnoreCase)) return false;
        if (first && source.TrustedAddresses is { Length: > 0 } pins)
            return source.TrustNetwork && pins.Any(pin=>IPAddress.Parse(pin).Equals(address));
        if (IsPublic(address)) return true;
        // A private literal is its own pin. A redirect hostname cannot inherit the initial pins.
        return source.TrustNetwork && IPAddress.TryParse(target.IdnHost,out var literal) && literal.Equals(address);
    }
    private static async ValueTask<Stream> Connect(SocketsHttpConnectionContext context,Source source,CancellationToken ct)
    {
        var endpoint = context.DnsEndPoint;
        foreach (var ip in await Dns.GetHostAddressesAsync(endpoint.Host,ct))
        {
            if (!AllowsAddress(source,context.InitialRequestMessage.RequestUri!,ip)) continue;
            var socket = new Socket(ip.AddressFamily,SocketType.Stream,ProtocolType.Tcp);
            try { await socket.ConnectAsync(ip,endpoint.Port,ct); return new NetworkStream(socket,true); }
            catch (SocketException) { socket.Dispose(); }
            catch { socket.Dispose(); throw; }
        }
        throw new HttpRequestException("DestinationUnavailable");
    }

    internal static bool ValidateTarget(Source source,Uri initial,Uri target)
    {
        bool same=Uri.Compare(target,initial,UriComponents.SchemeAndServer,UriFormat.SafeUnescaped,StringComparison.OrdinalIgnoreCase)==0;
        if (!same && !(source.RedirectOrigins ?? []).Contains(target.GetLeftPart(UriPartial.Authority),StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("RedirectTrust");
        if (target.UserInfo.Length!=0 || target.Fragment.Length!=0 ||
            !(target.Scheme=="https" || (target.Scheme=="http" && source.PublicHttp && source.Auth==Authentication.None &&
            !source.PrivateQuery && target.Query.Length==0 && initial.Scheme=="http"))) throw new InvalidDataException("RedirectPolicy");
        return same;
    }

    public async Task<Transfer> Copy(Source s, Func<long?, (Stream Stream, long Limit)> staging, Validator? validator, CancellationToken token)
    {
        if (s.ApprovalRequired) throw new InvalidOperationException("ApprovalRequired");
        var initial = new Uri(s.Location);
        SourceSecret? secret = null;
        if (s.Auth != Authentication.None || s.PrivateQuery)
            secret = sessionSecret ?? vault?.Get(s.SecretId ?? throw new InvalidDataException("SecretRequired"))
                ?? throw new InvalidDataException("SecretRequired");
        var uri = s.PrivateQuery ? ProtectedUri(initial, secret!) : initial;
        using var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false,
            MaxResponseHeadersLength = 32, ConnectTimeout = limits.Connect,
            ConnectCallback = (ctx,ct) => Connect(ctx,s,ct) };
        if (chainPolicy != null) handler.SslOptions.CertificateChainPolicy = chainPolicy;
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        bool credentialsAllowed = true;
        for (int hop = 0; hop <= 5; hop++)
        {
            credentialsAllowed &= ValidateTarget(s,initial,uri);
            string endpoint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri.AbsoluteUri)));
            using var request = new HttpRequestMessage(HttpMethod.Get,uri);
            if (credentialsAllowed && s.Auth == Authentication.Basic)
            {
                if (secret?.User == null || secret.Password == null || secret.User.Contains(':')) throw new InvalidDataException("SecretRequired");
                request.Headers.Authorization = new("Basic",Convert.ToBase64String(Encoding.UTF8.GetBytes(secret.User+":"+secret.Password)));
            }
            if (credentialsAllowed && s.Auth == Authentication.Bearer)
                request.Headers.Authorization = new("Bearer",secret?.Token ?? throw new InvalidDataException("SecretRequired"));
            bool conditional = validator?.Endpoint == endpoint && (validator.Tag != null || validator.Modified != null);
            if (conditional)
            {
                if (validator!.Tag != null) request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Parse(validator.Tag));
                request.Headers.IfModifiedSince = validator.Modified;
            }
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(token);
            idle.CancelAfter(limits.Idle);
            HttpResponseMessage response;
            try { response = await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,idle.Token); }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new TimeoutException("HeadersTimeout"); }
            using (response)
            {
                if (response.StatusCode == HttpStatusCode.NotModified && conditional)
                    return new(response.Content.Headers.LastModified ?? validator!.Modified,endpoint,response.Headers.ETag?.ToString() ?? validator!.Tag,true);
                if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
                {
                    var next = new Uri(uri,response.Headers.Location ?? throw new InvalidDataException("RedirectLocation"));
                    if (!string.Equals(uri.Authority,next.Authority,StringComparison.OrdinalIgnoreCase) &&
                        (next.Query.Length != 0 || s.PrivateQuery)) throw new InvalidDataException("RedirectSecret");
                    uri = next;
                    continue;
                }
                if (response.StatusCode != HttpStatusCode.OK) throw new HttpRequestException("HttpStatus",null,response.StatusCode);
                long? length = response.Content.Headers.ContentLength;
                if (length > limits.InputBytes) throw new InvalidDataException("ByteLimit");
                var (output, maximum) = staging(length);
                using var body = await response.Content.ReadAsStreamAsync(token);
                long actual = await copy.Copy(body,output,maximum,"Downloading",token,maximum<limits.InputBytes);
                if (length != null && actual != length) throw new EndOfStreamException();
                return new(response.Content.Headers.LastModified,endpoint,response.Headers.ETag?.ToString());
            }
        }
        throw new InvalidDataException("RedirectLimit");
    }

    internal static Uri ProtectedUri(Uri initial, SourceSecret secret)
    {
        if (string.IsNullOrEmpty(secret.Query) && string.IsNullOrEmpty(secret.Path)) throw new InvalidDataException("SecretRequired");
        var builder = new UriBuilder(initial) { Path = secret.Path ?? initial.AbsolutePath, Query = "" };
        if (string.IsNullOrEmpty(secret.Query)) return builder.Uri;
        if (!SourceQuery.IsEscaped(secret.Query))
        {
            // Older protected settings accepted text that UriBuilder had to encode.
            builder.Query = secret.Query;
            return builder.Uri;
        }
        var validated = builder.Uri;
        return new Uri(validated.AbsoluteUri + "?" + secret.Query, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
    }
}
