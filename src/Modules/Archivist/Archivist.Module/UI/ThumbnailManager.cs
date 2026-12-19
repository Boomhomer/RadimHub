using RadimHub.Archivist;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// UI-thread bounded LRU manager for decoded thumbnail <see cref="Bitmap"/>s.
/// Coordinates async decoding through <see cref="ThumbnailCache"/>, cancels stale off-page requests,
/// and disposes evicted bitmaps immediately so GDI handles and memory stay bounded.
/// </summary>
internal sealed class ThumbnailManager : IDisposable
{
    public const int DefaultMaxMemoryItems = 240;

    private sealed class Entry
    {
        public required string Key;
        public Bitmap? Bitmap;
        public ImageLoadStatus Status;
        public LinkedListNode<string>? LruNode;
    }

    private readonly ThumbnailCache _cache;
    private readonly ArchivistImageService _images;
    private readonly Control _uiHost;
    private readonly int _maxItems;
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly LinkedList<string> _lru = new();
    private readonly HashSet<string> _inFlight = new(StringComparer.Ordinal);
    private CancellationTokenSource _scopeCts = new();
    private bool _disposed;

    public ThumbnailManager(Control uiHost, ThumbnailCache cache, ArchivistImageService images, int maxItems = DefaultMaxMemoryItems)
    {
        _uiHost = uiHost;
        _cache = cache;
        _images = images;
        _maxItems = Math.Max(32, maxItems);
    }

    public event Action<string>? Ready;

    public int CachedBitmapCount => _lru.Count;

    /// <summary>Cancels all in-flight thumbnail requests (e.g. when switching gallery page or filter), keeping already decoded LRU bitmaps.</summary>
    public void CancelPending()
    {
        if (_disposed) return;
        _scopeCts.Cancel();
        _scopeCts.Dispose();
        _scopeCts = new CancellationTokenSource();
        _inFlight.Clear();
    }

    /// <summary>Cancels pending work and disposes all in-memory bitmaps (e.g. after media folder change, binding edit, or R3 rename).</summary>
    public void ClearMemory()
    {
        CancelPending();
        foreach (var entry in _entries.Values)
            entry.Bitmap?.Dispose();
        _entries.Clear();
        _lru.Clear();
    }

    public static string KeyFor(string catalogName, string? mediaFolder, string relativePath, string? embeddedSignature, int maxEdge) =>
        $"{catalogName}|{mediaFolder ?? ""}|{relativePath}|{embeddedSignature ?? ""}|{maxEdge}";

    /// <summary>
    /// Looks up a thumbnail synchronously; if not yet loaded, starts an async load and returns <paramref name="loading"/> = true.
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
            return (existing.Bitmap, existing.Status, false);
        }

        if (_inFlight.Add(key))
        {
            var token = _scopeCts.Token;
            _ = LoadAsync(key, catalogName, mediaFolder, relativePath, embeddedDataUrl, maxEdge, token);
        }

        return (null, ImageLoadStatus.Ready, true);
    }

    private async Task LoadAsync(string key, string catalogName, string? mediaFolder, string relativePath, string? embeddedDataUrl, int maxEdge, CancellationToken token)
    {
        DecodedImage result;
        try
        {
            result = !string.IsNullOrWhiteSpace(relativePath)
                ? await _cache.GetOrCreateAsync(catalogName, mediaFolder, relativePath, maxEdge, token).ConfigureAwait(false)
                : await _images.DecodeEmbeddedAsync(embeddedDataUrl!, maxEdge, preferPng: false, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            result = DecodedImage.Failed(ImageLoadStatus.Cancelled);
        }

        if (_disposed || token.IsCancellationRequested || result.Status == ImageLoadStatus.Cancelled) return;

        Bitmap? bmp = null;
        var status = result.Status;
        if (result.Succeeded && result.Bytes != null)
        {
            try
            {
                using var ms = new MemoryStream(result.Bytes, writable: false);
                using var temp = new Bitmap(ms);
                bmp = new Bitmap(temp); // Detach from MemoryStream so stream can be disposed immediately.
            }
            catch
            {
                bmp?.Dispose();
                bmp = null;
                status = ImageLoadStatus.UnsupportedOrCorrupt;
            }
        }

        void CommitOnUi()
        {
            if (_disposed || token.IsCancellationRequested) { bmp?.Dispose(); return; }
            _inFlight.Remove(key);
            if (_entries.TryGetValue(key, out var prev))
            {
                prev.Bitmap?.Dispose();
                if (prev.LruNode != null) _lru.Remove(prev.LruNode);
            }

            var entry = new Entry { Key = key, Bitmap = bmp, Status = status };
            if (bmp != null)
            {
                entry.LruNode = _lru.AddFirst(key);
                EvictIfNeeded();
            }
            _entries[key] = entry;
            Ready?.Invoke(key);
        }

        try
        {
            if (_uiHost.IsHandleCreated && !_uiHost.IsDisposed) _uiHost.BeginInvoke(CommitOnUi);
            else bmp?.Dispose();
        }
        catch (ObjectDisposedException) { bmp?.Dispose(); }
        catch (InvalidOperationException) { bmp?.Dispose(); }
    }

    private void EvictIfNeeded()
    {
        while (_lru.Count > _maxItems && _lru.Last is { } tail)
        {
            string victim = tail.Value;
            _lru.RemoveLast();
            if (_entries.Remove(victim, out var entry))
                entry.Bitmap?.Dispose();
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
