using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ImageMagick;
using RadimHub.ImageProcessing;

namespace RadimHub.Archivist;

/// <summary>Abstraction for fetching one raster map tile (256x256 PNG/JPEG) so tests stay 100% offline.</summary>
public interface IMapTileProvider : IDisposable
{
    Task<byte[]?> GetTileAsync(int z, int x, int y, CancellationToken token = default);
}

/// <summary>A provider that can also answer from what it already has, without any request (HER-DETAIL: the small map of a record).</summary>
public interface IMapTileCache
{
    /// <summary>The tile from the disk cache, also an expired one, or null. Never asks the server.</summary>
    byte[]? CachedTile(int z, int x, int y);
}

/// <summary>
/// OpenStreetMap tile client compliant with the OSM Tile Usage Policy (AR-06B-02, RV-03):
/// - Fixed application User-Agent, no Referer header.
/// - Bounded concurrency (max 2 simultaneous downloads).
/// - Profile-isolated bounded LRU disk cache (64 MiB) respecting HTTP Cache-Control / Expires,
///   supporting ETag / Last-Modified conditional requests (HTTP 304 Not Modified), and falling back
///   to 7-day default retention when the server omits expiry headers.
/// - A tile is used only after its whole content was decoded, never by its header alone. Corrupt cached tiles are purged with
///   their metadata and regenerated; a server that keeps sending a corrupt tile is asked again only after a growing pause.
/// - Offline degradation returns valid stale tiles or null.
/// </summary>
public sealed class OsmMapTileService : IMapTileProvider, IMapTileCache
{
    public const string UserAgentProduct = "RadimNexus-Heritage";
    public static readonly string UserAgentVersion = typeof(OsmMapTileService).Assembly.GetName().Version!.ToString(3);
    public const string AttributionText = "© OpenStreetMap contributors";
    public const long DefaultMaxCacheBytes = 64L * 1024 * 1024;
    private static readonly TimeSpan DefaultFallbackDuration = TimeSpan.FromDays(7);
    private static readonly TimeSpan MaxCacheDuration = TimeSpan.FromDays(30);
    private static readonly TimeSpan FirstCorruptPause = TimeSpan.FromMinutes(1), LongestCorruptPause = TimeSpan.FromHours(1);
    /// <summary>A tile has 256×256 px, at most 512×512 px. Anything larger is not decoded.</summary>
    private const int MaxTileEdge = 1024;
    private const int MaxCorruptRemembered = 512;

    private sealed record TileMeta(DateTimeOffset ExpiresUtc, string? ETag, DateTimeOffset? LastModifiedUtc);

    private readonly string _cacheRoot;
    private readonly long _maxCacheBytes;
    private readonly HttpClient _http;
    private readonly Func<DateTimeOffset> _clock;
    private readonly SemaphoreSlim _gate = new(2, 2);
    // Tiles that the server itself sent corrupt: when it may be asked again and how long the next pause will be.
    private readonly ConcurrentDictionary<(int Z, int X, int Y), (DateTimeOffset Until, TimeSpan Next)> _corrupt = new();
    private int _writes;

    internal static string FolderOf(string moduleDirectory) => Path.Combine(Path.GetFullPath(moduleDirectory), "cache", "tiles");

    public OsmMapTileService(string moduleDirectory, long maxCacheBytes = DefaultMaxCacheBytes, HttpMessageHandler? handler = null, Func<DateTimeOffset>? clock = null)
    {
        _cacheRoot = FolderOf(moduleDirectory);
        _maxCacheBytes = Math.Max(4 * 1024 * 1024, maxCacheBytes);
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _http = handler != null ? new HttpClient(handler, disposeHandler: false) : new HttpClient();
        _http.Timeout = TimeSpan.FromSeconds(10);
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(UserAgentProduct, UserAgentVersion));
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(+https://github.com/Boomhomer/RadimHub)"));
        _http.DefaultRequestHeaders.Referrer = null; // Explicitly send no Referer per OSM policy.
    }

    /// <summary>Reads and decodes on a worker thread, whatever thread asks.</summary>
    public Task<byte[]?> GetTileAsync(int z, int x, int y, CancellationToken token = default) =>
        token.IsCancellationRequested ? Task.FromResult<byte[]?>(null) : Task.Run(() => GetTileCoreAsync(z, x, y, token), CancellationToken.None);

    public byte[]? CachedTile(int z, int x, int y)
    {
        if (z < GeoMath.MinZoom || z > GeoMath.MaxZoom) return null;
        int maxIndex = 1 << z;
        if (y < 0 || y >= maxIndex) return null;
        x = ((x % maxIndex) + maxIndex) % maxIndex;
        string file = Path.Combine(_cacheRoot, z.ToString(CultureInfo.InvariantCulture), x.ToString(CultureInfo.InvariantCulture), $"{y}.png");
        try { return ReadCached(file, file + ".meta.json", _clock(), out _, out _); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    private async Task<byte[]?> GetTileCoreAsync(int z, int x, int y, CancellationToken token)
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
        if (_corrupt.TryGetValue((z, x, y), out var pause) && now < pause.Until)
            return cached; // The server has just sent a corrupt one; do not ask in a loop.

        // 2. Fetch or conditionally revalidate single visible tile with bounded concurrency.
        try { await _gate.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return null; }

        try
        {
            now = _clock();
            cached = ReadCached(file, metaFile, now, out fresh, out meta);
            if (cached != null && fresh) return cached;
            if (_corrupt.TryGetValue((z, x, y), out pause) && now < pause.Until) return cached;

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
            {
                RememberCorrupt((z, x, y), now);
                return cached;
            }
            _corrupt.TryRemove((z, x, y), out _);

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

    private void RememberCorrupt((int Z, int X, int Y) key, DateTimeOffset now)
    {
        if (_corrupt.Count >= MaxCorruptRemembered)
            foreach (var old in _corrupt) if (now >= old.Value.Until) _corrupt.TryRemove(old.Key, out _);
        if (_corrupt.Count >= MaxCorruptRemembered) _corrupt.Clear();
        var wait = _corrupt.TryGetValue(key, out var last) ? last.Next : FirstCorruptPause;
        _corrupt[key] = (now + wait, wait + wait < LongestCorruptPause ? wait + wait : LongestCorruptPause);
    }

    /// <summary>
    /// Decodes every pixel. A header proves nothing about the rest, and a tile that cannot be drawn must not stay in the cache.
    /// Damage that the decoder only warns about, such as missing rows, counts as well; a remark about a colour profile does not.
    /// </summary>
    private static bool IsValidTileImage(byte[]? data)
    {
        if (data is not { Length: >= 16 }) return false;
        string format = ImageFormat.Of(data.AsSpan(0, Math.Min(data.Length, ImageFormat.HeaderBytes)));
        if (format is not ("png" or "jpg")) return false; // what the map can draw
        try
        {
            ImageRuntime.EnsureInitialized();
            var settings = new MagickReadSettings { Format = format == "png" ? MagickFormat.Png : MagickFormat.Jpeg };
            var info = new MagickImageInfo(data, settings);
            if (info.Width is 0 or > MaxTileEdge || info.Height is 0 or > MaxTileEdge) return false;
            bool damaged = false;
            using var image = new MagickImage();
            image.Warning += (_, e) => damaged |= e.Exception is MagickCorruptImageWarningException;
            image.Read(data, settings);
            return !damaged && image.Width == info.Width && image.Height == info.Height;
        }
        catch (MagickException) { return false; }
    }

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
                // Corrupt cached tile: purge it with its metadata so it can be cleanly regenerated.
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
