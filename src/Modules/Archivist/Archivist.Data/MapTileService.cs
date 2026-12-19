using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace RadimHub.Archivist;

/// <summary>Abstraction for fetching one raster map tile (256x256 PNG/JPEG) so tests stay 100% offline.</summary>
public interface IMapTileProvider : IDisposable
{
    Task<byte[]?> GetTileAsync(int z, int x, int y, CancellationToken token = default);
}

/// <summary>
/// OpenStreetMap tile client compliant with the OSM Tile Usage Policy (AR-06B-02, RV-03):
/// - Fixed application User-Agent, no Referer header.
/// - Bounded concurrency (max 2 simultaneous downloads).
/// - Profile-isolated bounded LRU disk cache (64 MiB) respecting HTTP Cache-Control / Expires,
///   supporting ETag / Last-Modified conditional requests (HTTP 304 Not Modified), and falling back
///   to 7-day default retention when the server omits expiry headers.
/// - Corrupt cached tiles are purged and regenerated; offline degradation returns valid stale tiles or null.
/// </summary>
public sealed class OsmMapTileService : IMapTileProvider
{
    public const string UserAgentProduct = "RadimNexus-Archivist";
    public const string UserAgentVersion = "0.0.0";
    public const string AttributionText = "© OpenStreetMap contributors";
    public const long DefaultMaxCacheBytes = 64L * 1024 * 1024;
    private static readonly TimeSpan DefaultFallbackDuration = TimeSpan.FromDays(7);
    private static readonly TimeSpan MaxCacheDuration = TimeSpan.FromDays(30);

    private sealed record TileMeta(DateTimeOffset ExpiresUtc, string? ETag, DateTimeOffset? LastModifiedUtc);

    private readonly string _cacheRoot;
    private readonly long _maxCacheBytes;
    private readonly HttpClient _http;
    private readonly Func<DateTimeOffset> _clock;
    private readonly SemaphoreSlim _gate = new(2, 2);
    private int _writes;

    public OsmMapTileService(string moduleDirectory, long maxCacheBytes = DefaultMaxCacheBytes, HttpMessageHandler? handler = null, Func<DateTimeOffset>? clock = null)
    {
        _cacheRoot = Path.Combine(Path.GetFullPath(moduleDirectory), "cache", "tiles");
        _maxCacheBytes = Math.Max(4 * 1024 * 1024, maxCacheBytes);
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _http = handler != null ? new HttpClient(handler, disposeHandler: false) : new HttpClient();
        _http.Timeout = TimeSpan.FromSeconds(10);
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(UserAgentProduct, UserAgentVersion));
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(+https://github.com/Boomhomer/RadimHub)"));
        _http.DefaultRequestHeaders.Referrer = null; // Explicitly send no Referer per OSM policy.
    }

    public async Task<byte[]?> GetTileAsync(int z, int x, int y, CancellationToken token = default)
    {
        if (z < GeoMath.MinZoom || z > GeoMath.MaxZoom) return null;
        int maxIndex = 1 << z;
        if (y < 0 || y >= maxIndex) return null;
        x = ((x % maxIndex) + maxIndex) % maxIndex;

        string file = Path.Combine(_cacheRoot, z.ToString(CultureInfo.InvariantCulture), x.ToString(CultureInfo.InvariantCulture), $"{y}.png");
        string metaFile = file + ".meta.json";
        DateTimeOffset now = _clock();

        // 1. Fresh disk cache hit (respects stored HTTP expiry; purges corrupt tiles).
        var cached = ReadCached(file, metaFile, now, out bool fresh, out TileMeta? meta);
        if (cached != null && fresh)
            return cached;

        // 2. Fetch or conditionally revalidate single visible tile with bounded concurrency.
        try { await _gate.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return null; }

        try
        {
            now = _clock();
            cached = ReadCached(file, metaFile, now, out fresh, out meta);
            if (cached != null && fresh) return cached;

            string url = string.Create(CultureInfo.InvariantCulture, $"https://tile.openstreetmap.org/{z}/{x}/{y}.png");
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (cached != null && meta != null)
            {
                if (!string.IsNullOrWhiteSpace(meta.ETag) && EntityTagHeaderValue.TryParse(meta.ETag, out var etag))
                    req.Headers.IfNoneMatch.Add(etag);
                if (meta.LastModifiedUtc is { } lm)
                    req.Headers.IfModifiedSince = lm;
            }

            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);

            if (resp.StatusCode == HttpStatusCode.NotModified && cached != null)
            {
                var updated = BuildMeta(resp, now, meta, out bool noStore);
                if (!noStore) TryWriteMeta(metaFile, updated);
                return cached;
            }

            if (!resp.IsSuccessStatusCode)
                return cached; // Stale valid tile fallback if available, else null

            byte[] bytes = await resp.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
            if (!IsValidTileImage(bytes))
                return cached;

            var newMeta = BuildMeta(resp, now, null, out bool skipStore);
            if (!skipStore)
            {
                TryWriteAtomic(file, bytes);
                TryWriteMeta(metaFile, newMeta);
                if (Interlocked.Increment(ref _writes) % 48 == 0)
                    _ = Task.Run(PruneIfNeeded, CancellationToken.None);
            }
            return bytes;
        }
        catch (OperationCanceledException) { return null; }
        catch (Exception) { return cached; }
        finally { _gate.Release(); }
    }

    private static bool IsValidTileImage(byte[]? data) =>
        data is { Length: >= 16 } && ImageFormat.Of(data.AsSpan(0, Math.Min(data.Length, ImageFormat.HeaderBytes))) != ImageFormat.Unknown;

    private static byte[]? ReadCached(string file, string metaFile, DateTimeOffset now, out bool fresh, out TileMeta? meta)
    {
        fresh = false;
        meta = null;
        if (!File.Exists(file)) return null;
        try
        {
            byte[] data = File.ReadAllBytes(file);
            if (!IsValidTileImage(data))
            {
                // Corrupt cached tile: purge so it can be cleanly regenerated.
                TryDelete(file);
                TryDelete(metaFile);
                return null;
            }

            meta = TryReadMeta(metaFile);
            if (meta != null)
            {
                fresh = now < meta.ExpiresUtc;
            }
            else
            {
                // Legacy/meta-less valid file: fallback to 7-day retention from file write time.
                var mtime = new DateTimeOffset(File.GetLastWriteTimeUtc(file), TimeSpan.Zero);
                fresh = now < mtime + DefaultFallbackDuration;
            }
            return data;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static TileMeta BuildMeta(HttpResponseMessage resp, DateTimeOffset now, TileMeta? previous, out bool noStore)
    {
        var cc = resp.Headers.CacheControl;
        noStore = cc?.NoStore == true;
        DateTimeOffset expires;

        if (cc?.NoCache == true || (cc?.MaxAge is { } ma && ma <= TimeSpan.Zero))
        {
            expires = now; // Force conditional revalidation on next access
        }
        else if (cc?.MaxAge is { } maxAge && maxAge > TimeSpan.Zero)
        {
            var clamped = maxAge > MaxCacheDuration ? MaxCacheDuration : maxAge;
            expires = now + clamped;
        }
        else if (resp.Content?.Headers?.Expires is { } exp)
        {
            var span = exp - now;
            if (span <= TimeSpan.Zero) expires = now;
            else if (span > MaxCacheDuration) expires = now + MaxCacheDuration;
            else expires = exp;
        }
        else
        {
            expires = now + DefaultFallbackDuration;
        }

        string? etag = resp.Headers.ETag?.ToString() ?? previous?.ETag;
        DateTimeOffset? lastMod = resp.Content?.Headers?.LastModified ?? previous?.LastModifiedUtc;
        return new TileMeta(expires, etag, lastMod);
    }

    private static TileMeta? TryReadMeta(string metaFile)
    {
        if (!File.Exists(metaFile)) return null;
        try { return JsonSerializer.Deserialize<TileMeta>(File.ReadAllBytes(metaFile)); }
        catch { TryDelete(metaFile); return null; }
    }

    private static void TryWriteMeta(string metaFile, TileMeta meta)
    {
        try { TryWriteAtomic(metaFile, JsonSerializer.SerializeToUtf8Bytes(meta)); }
        catch { }
    }

    private static void TryWriteAtomic(string file, byte[] bytes)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            string tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, file, overwrite: true);
        }
        catch { }
    }

    private static void TryDelete(string file)
    {
        try { if (File.Exists(file)) File.Delete(file); } catch { }
    }

    private void PruneIfNeeded()
    {
        try
        {
            if (!Directory.Exists(_cacheRoot)) return;
            var files = new DirectoryInfo(_cacheRoot).EnumerateFiles("*", SearchOption.AllDirectories)
                .Select(f => (f.FullName, f.Length, f.LastWriteTimeUtc))
                .ToList();
            long total = files.Sum(f => f.Length);
            if (total <= _maxCacheBytes) return;
            long target = (long)(_maxCacheBytes * 0.8);
            foreach (var f in files.OrderBy(x => x.LastWriteTimeUtc))
            {
                if (total <= target) break;
                try { File.Delete(f.FullName); total -= f.Length; } catch { }
            }
        }
        catch { }
    }

    public void Dispose()
    {
        _http.Dispose();
        _gate.Dispose();
    }
}
