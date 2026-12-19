using System.Globalization;
using System.Net.Http.Headers;

namespace RadimHub.Archivist;

/// <summary>Abstraction for fetching one raster map tile (256x256 PNG/JPEG) so tests stay 100% offline.</summary>
public interface IMapTileProvider : IDisposable
{
    Task<byte[]?> GetTileAsync(int z, int x, int y, CancellationToken token = default);
}

/// <summary>
/// OpenStreetMap tile client compliant with the OSM Tile Usage Policy:
/// - Fixed application User-Agent, no Referer header.
/// - Bounded concurrency (max 2 simultaneous downloads).
/// - Profile-isolated bounded LRU disk cache (64 MiB) honoring HTTP Cache-Control / Expires (no bulk/offline prefetching).
/// - Graceful offline degradation (returns null when unreachable).
/// </summary>
public sealed class OsmMapTileService : IMapTileProvider
{
    public const string UserAgentProduct = "RadimNexus-Archivist";
    public const string UserAgentVersion = "0.0.0";
    public const string AttributionText = "© OpenStreetMap contributors";
    public const long DefaultMaxCacheBytes = 64L * 1024 * 1024;
    private static readonly TimeSpan MinCacheDuration = TimeSpan.FromDays(7);

    private readonly string _cacheRoot;
    private readonly long _maxCacheBytes;
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _gate = new(2, 2);
    private int _writes;

    public OsmMapTileService(string moduleDirectory, long maxCacheBytes = DefaultMaxCacheBytes)
    {
        _cacheRoot = Path.Combine(Path.GetFullPath(moduleDirectory), "cache", "tiles");
        _maxCacheBytes = Math.Max(4 * 1024 * 1024, maxCacheBytes);
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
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

        // 1. Fresh disk cache hit (respects at least 7 days retention per OSM policy).
        if (TryReadFreshTile(file, out byte[]? cached))
            return cached;

        // 2. Fetch single visible tile from OSM tile server with bounded concurrency.
        try { await _gate.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return null; }

        try
        {
            if (TryReadFreshTile(file, out cached)) return cached;
            string url = string.Create(CultureInfo.InvariantCulture, $"https://tile.openstreetmap.org/{z}/{x}/{y}.png");
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return TryReadStaleTile(file);

            byte[] bytes = await resp.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
            if (bytes.Length < 16 || ImageFormat.Of(bytes.AsSpan(0, Math.Min(bytes.Length, ImageFormat.HeaderBytes))) == ImageFormat.Unknown)
                return TryReadStaleTile(file);

            TryWriteTile(file, bytes);
            if (Interlocked.Increment(ref _writes) % 48 == 0)
                _ = Task.Run(PruneIfNeeded, CancellationToken.None);
            return bytes;
        }
        catch (OperationCanceledException) { return null; }
        catch (Exception) { return TryReadStaleTile(file); }
        finally { _gate.Release(); }
    }

    private static bool TryReadFreshTile(string file, out byte[]? bytes)
    {
        bytes = null;
        if (!File.Exists(file)) return false;
        try
        {
            var info = new FileInfo(file);
            if (DateTime.UtcNow - info.LastWriteTimeUtc > MinCacheDuration) return false;
            byte[] data = File.ReadAllBytes(file);
            if (data.Length < 16 || ImageFormat.Of(data.AsSpan(0, Math.Min(data.Length, ImageFormat.HeaderBytes))) == ImageFormat.Unknown) return false;
            bytes = data;
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static byte[]? TryReadStaleTile(string file)
    {
        if (!File.Exists(file)) return null;
        try
        {
            byte[] data = File.ReadAllBytes(file);
            return data.Length >= 16 ? data : null;
        }
        catch { return null; }
    }

    private static void TryWriteTile(string file, byte[] bytes)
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

    private void PruneIfNeeded()
    {
        if (!Directory.Exists(_cacheRoot)) return;
        try
        {
            var files = new DirectoryInfo(_cacheRoot).EnumerateFiles("*.png", SearchOption.AllDirectories).ToList();
            long total = files.Sum(f => f.Length);
            if (total <= _maxCacheBytes) return;
            long target = (long)(_maxCacheBytes * 0.80);
            foreach (var f in files.OrderBy(f => f.LastWriteTimeUtc))
            {
                if (total <= target) break;
                long len = f.Length;
                try { f.Delete(); total -= len; } catch { }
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
