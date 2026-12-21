using RadimHub.Archivist;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// UI-thread bounded LRU manager for decoded thumbnail <see cref="Bitmap"/>s.
/// Coordinates async decoding through <see cref="ThumbnailCache"/>, cancels stale off-page requests,
/// disposes evicted bitmaps immediately, detects external source file changes/deletions/reappearances
/// via lightweight throttled background stamp checks (zero disk I/O on paint), and transparently
/// regenerates corrupted disk cache files (even when the corrupted file has a valid image header).
/// </summary>
internal sealed class ThumbnailManager : IDisposable
{
    public const int DefaultMaxMemoryItems = 240;
    public const long DefaultRevalidateIntervalMs = 1500;

    private sealed class Entry
    {
        public required string Key;
        public Bitmap? Bitmap;
        public ImageLoadStatus Status;
        public long SourceLength;
        public long SourceWriteTicks;
        public long CheckedTickCount;
        public LinkedListNode<string>? LruNode;
    }

    private readonly ThumbnailCache _cache;
    private readonly ArchivistImageService _images;
    private readonly Control _uiHost;
    private readonly int _maxItems;
    private readonly long _revalidateIntervalMs;
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly LinkedList<string> _lru = new();
    private readonly HashSet<string> _inFlight = new(StringComparer.Ordinal);
    private CancellationTokenSource _scopeCts = new();
    private bool _disposed;

    public ThumbnailManager(Control uiHost, ThumbnailCache cache, ArchivistImageService images, int maxItems = DefaultMaxMemoryItems, long revalidateIntervalMs = DefaultRevalidateIntervalMs)
    {
        _uiHost = uiHost;
        _cache = cache;
        _images = images;
        _maxItems = Math.Max(32, maxItems);
        _revalidateIntervalMs = Math.Max(0, revalidateIntervalMs);
    }

    public event Action<string>? Ready;
    internal event Action? RefreshSource;

    internal long CachedBytes { get; private set; }
    internal const long MemoryLimit = 96L * 1024 * 1024;
    // TryDecodeBitmap detaches into a 32-bit bitmap, so stride is exactly four bytes per pixel.
    private static long Bytes(Bitmap? bitmap) => bitmap == null ? 0 : 4L * bitmap.Width * bitmap.Height;

    internal bool Pending => _inFlight.Count > 0;
    public int CachedBitmapCount => _entries.Values.Count(e => e.Bitmap != null);

    /// <summary>Cancels all in-flight thumbnail requests (e.g. when switching gallery page or filter), keeping already decoded LRU bitmaps.</summary>
    public void CancelPending()
    {
        if (_disposed) return;
        _scopeCts.Cancel();
        _scopeCts.Dispose();
        _scopeCts = new CancellationTokenSource();
        _inFlight.Clear();
    }

    /// <summary>Marks all cached stamps as due for immediate background revalidation on next access (e.g. when returning to the window).</summary>
    public void InvalidateStamps()
    {
        if (_disposed) return;
        RefreshSource?.Invoke();
        foreach (var entry in _entries.Values)
            entry.CheckedTickCount = 0;
    }

    /// <summary>Cancels pending work and disposes all in-memory bitmaps (e.g. after media folder change, binding edit, or R3 rename).</summary>
    public void ClearMemory()
    {
        CancelPending();
        foreach (var entry in _entries.Values)
            entry.Bitmap?.Dispose();
        _entries.Clear();
        _lru.Clear();
        CachedBytes = 0;
        if (!_disposed) RefreshSource?.Invoke();
    }

    public static string KeyFor(string catalogName, string? mediaFolder, string relativePath, string? embeddedSignature, int maxEdge) =>
        $"{catalogName}|{mediaFolder ?? ""}|{relativePath}|{embeddedSignature ?? ""}|{maxEdge}";

    /// <summary>
    /// Looks up a thumbnail synchronously (zero disk I/O on paint); if not yet loaded, starts an async load.
    /// If already cached and the revalidation interval has elapsed, schedules a lightweight async stamp check
    /// to detect external modifications, replacements, deletions, or reappearances without blocking UI.
    /// </summary>
    public (Bitmap? Bitmap, ImageLoadStatus Status, bool Loading) GetOrRequest(
        string catalogName,
        string? mediaFolder,
        string relativePath,
        string? embeddedDataUrl,
        int maxEdge)
    {
        if (_disposed) return (null, ImageLoadStatus.Cancelled, false);
        bool hasPath = !string.IsNullOrWhiteSpace(relativePath);
        bool hasEmbedded = !string.IsNullOrWhiteSpace(embeddedDataUrl);
        if (!hasPath && !hasEmbedded) return (null, ImageLoadStatus.NoImage, false);
        if (hasPath && string.IsNullOrWhiteSpace(mediaFolder) && !hasEmbedded) return (null, ImageLoadStatus.NoMediaFolder, false);

        string embSig = hasEmbedded ? embeddedDataUrl!.Length.ToString() + ":" + embeddedDataUrl[..Math.Min(32, embeddedDataUrl.Length)] : "";
        string key = KeyFor(catalogName, mediaFolder, relativePath, embSig, maxEdge);

        if (_entries.TryGetValue(key, out var existing))
        {
            if (existing.LruNode != null)
            {
                _lru.Remove(existing.LruNode);
                _lru.AddFirst(existing.LruNode);
            }

            // Lightweight throttled background stamp revalidation for file-backed entries (AR06A-RV-04).
            if (hasPath && !string.IsNullOrWhiteSpace(mediaFolder) &&
                Environment.TickCount64 - existing.CheckedTickCount >= _revalidateIntervalMs &&
                _inFlight.Add(key))
            {
                existing.CheckedTickCount = Environment.TickCount64;
                var token = _scopeCts.Token;
                _ = RevalidateAsync(key, catalogName, mediaFolder!, relativePath, maxEdge, existing.SourceLength, existing.SourceWriteTicks, existing.Status, token);
            }

            return (existing.Bitmap, existing.Status, false);
        }

        if (_inFlight.Add(key))
        {
            var token = _scopeCts.Token;
            // Even a hit on disk reads the stamp, bytes and bitmap before the first incomplete await.
            // Start the whole lookup off the painting thread, including the fast path.
            _ = Task.Run(() => LoadAsync(key, catalogName, mediaFolder, relativePath, embeddedDataUrl, maxEdge, token), token);
        }

        return (null, ImageLoadStatus.Ready, true);
    }

    private async Task RevalidateAsync(string key, string catalogName, string mediaFolder, string relativePath, int maxEdge, long prevLen, long prevTicks, ImageLoadStatus prevStatus, CancellationToken token)
    {
        bool ok;
        long curLen = 0, curTicks = 0;
        ImageLoadStatus curStatus = ImageLoadStatus.Ready;
        try
        {
            (ok, curLen, curTicks, curStatus) = await Task.Run(() =>
            {
                bool found = ArchivistImageService.TryGetFileStamp(mediaFolder, relativePath, out long len, out long ticks, out var fail);
                return (found, len, ticks, found ? ImageLoadStatus.Ready : fail);
            }, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { return; }

        if (_disposed || token.IsCancellationRequested) return;

        bool unchanged = ok
            ? (prevStatus == ImageLoadStatus.Ready && curLen == prevLen && curTicks == prevTicks)
            : (prevStatus == curStatus);

        if (unchanged)
        {
            PostUi(() =>
            {
                if (_disposed || token.IsCancellationRequested) return;
                _inFlight.Remove(key);
                if (_entries.TryGetValue(key, out var e)) e.CheckedTickCount = Environment.TickCount64;
            });
            return;
        }

        // Source file changed, was replaced, deleted, or reappeared -> reload cleanly.
        if (!ok)
        {
            CommitResultOnUi(key, null, curStatus, 0, 0, token);
            return;
        }

        await LoadAsync(key, catalogName, mediaFolder, relativePath, null, maxEdge, token).ConfigureAwait(false);
    }

    private async Task LoadAsync(string key, string catalogName, string? mediaFolder, string relativePath, string? embeddedDataUrl, int maxEdge, CancellationToken token)
    {
        DecodedImage result;
        long srcLen = 0, srcTicks = 0;
        bool fromDiskCache = false;
        try
        {
            if (!string.IsNullOrWhiteSpace(relativePath))
                (result, srcLen, srcTicks, fromDiskCache) = await _cache.GetOrCreateWithStampAsync(catalogName, mediaFolder, relativePath, maxEdge, forceRegenerate: false, token).ConfigureAwait(false);
            else
                result = await _images.DecodeEmbeddedAsync(embeddedDataUrl!, maxEdge, preferPng: false, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            result = DecodedImage.Failed(ImageLoadStatus.Cancelled);
        }

        if (_disposed || token.IsCancellationRequested || result.Status == ImageLoadStatus.Cancelled) return;

        Bitmap? bmp = TryDecodeBitmap(result);
        var status = result.Status;

        // AR06A-RV-04: If a disk cache file had a valid magic header but corrupted payload, invalidate & regenerate once from the original!
        if (bmp == null && fromDiskCache && !string.IsNullOrWhiteSpace(relativePath))
        {
            try
            {
                (result, srcLen, srcTicks, _) = await _cache.GetOrCreateWithStampAsync(catalogName, mediaFolder, relativePath, maxEdge, forceRegenerate: true, token).ConfigureAwait(false);
                if (_disposed || token.IsCancellationRequested || result.Status == ImageLoadStatus.Cancelled) return;
                bmp = TryDecodeBitmap(result);
                status = bmp != null ? ImageLoadStatus.Ready : (result.Succeeded ? ImageLoadStatus.UnsupportedOrCorrupt : result.Status);
            }
            catch (OperationCanceledException) { return; }
        }
        else if (bmp == null && result.Succeeded)
        {
            status = ImageLoadStatus.UnsupportedOrCorrupt;
        }

        CommitResultOnUi(key, bmp, status, srcLen, srcTicks, token);
    }

    internal static Bitmap? TryDecodeBitmap(DecodedImage result)
    {
        if (!result.Succeeded || result.Bytes == null) return null;
        try
        {
            using var ms = new MemoryStream(result.Bytes, writable: false);
            using var temp = new Bitmap(ms);
            return new Bitmap(temp); // Detach from MemoryStream so stream can be disposed immediately.
        }
        catch { return null; }
    }

    private void CommitResultOnUi(string key, Bitmap? bmp, ImageLoadStatus status, long srcLen, long srcTicks, CancellationToken token)
    {
        PostUi(() =>
        {
            if (_disposed || token.IsCancellationRequested) { bmp?.Dispose(); return; }
            _inFlight.Remove(key);
            if (_entries.TryGetValue(key, out var prev))
            {
                CachedBytes -= Bytes(prev.Bitmap);
                prev.Bitmap?.Dispose();
                if (prev.LruNode != null) _lru.Remove(prev.LruNode);
            }

            var entry = new Entry
            {
                Key = key,
                Bitmap = bmp,
                Status = status,
                SourceLength = srcLen,
                SourceWriteTicks = srcTicks,
                CheckedTickCount = Environment.TickCount64
            };
            _entries[key] = entry;
            CachedBytes += Bytes(bmp);
            entry.LruNode = _lru.AddFirst(key);
            EvictIfNeeded();
            Ready?.Invoke(key);
        }, () => bmp?.Dispose());
    }

    private void PostUi(Action action, Action? onFail = null)
    {
        try
        {
            if (_uiHost.IsHandleCreated && !_uiHost.IsDisposed) _uiHost.BeginInvoke(action);
            else onFail?.Invoke();
        }
        catch (ObjectDisposedException) { onFail?.Invoke(); }
        catch (InvalidOperationException) { onFail?.Invoke(); }
    }

    private void EvictIfNeeded()
    {
        while ((_lru.Count > _maxItems || CachedBytes > MemoryLimit) && _lru.Last is { } tail)
        {
            string victim = tail.Value;
            _lru.RemoveLast();
            if (_entries.Remove(victim, out var entry))
            {
                CachedBytes -= Bytes(entry.Bitmap);
                entry.Bitmap?.Dispose();
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _scopeCts.Cancel();
        _scopeCts.Dispose();
        foreach (var entry in _entries.Values)
            entry.Bitmap?.Dispose();
        _entries.Clear();
        _lru.Clear();
        _inFlight.Clear();
    }
}
