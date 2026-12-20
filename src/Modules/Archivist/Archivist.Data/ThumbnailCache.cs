using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace RadimHub.Archivist;

/// <summary>
/// Regeneratable disk thumbnail cache stored strictly inside the module profile folder, completely separated from
/// original images. Cache keys incorporate relative path, file size, last-write UTC ticks and target edge size,
/// so source edits, binding changes and R3 renames automatically invalidate stale thumbnails.
/// Corrupted or deleted cache files are transparently regenerated on demand.
/// </summary>
public sealed class ThumbnailCache
{
    /// <summary>Default disk cache budget (256 MiB) per profile.</summary>
    public const long DefaultMaxBytes = 256L * 1024 * 1024;
    /// <summary>Thumbnail max edge for gallery cards.</summary>
    public const int GalleryEdge = 320;
    /// <summary>Thumbnail max edge for detail preview strip.</summary>
    public const int DetailEdge = 640;

    private readonly string _root;
    private readonly long _maxBytes;
    private readonly ArchivistImageService _images;
    private int _writesSincePrune;

    internal static string FolderOf(string moduleDirectory) => Path.Combine(Path.GetFullPath(moduleDirectory), "cache", "thumbs");

    public ThumbnailCache(string moduleDirectory, ArchivistImageService images, long maxBytes = DefaultMaxBytes)
    {
        _root = FolderOf(moduleDirectory);
        _images = images;
        _maxBytes = Math.Max(1024 * 1024, maxBytes);
    }

    public string Root => _root;

    /// <summary>Returns cached thumbnail bytes or generates and persists them on demand, along with the current source file stamp.</summary>
    public async Task<(DecodedImage Image, long SourceLength, long SourceWriteTicks, bool FromDiskCache)> GetOrCreateWithStampAsync(
        string catalogName, string? mediaFolder, string relativePath, int maxEdge, bool forceRegenerate = false, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(relativePath)) return (DecodedImage.Failed(ImageLoadStatus.NoImage), 0, 0, false);
        if (string.IsNullOrWhiteSpace(mediaFolder)) return (DecodedImage.Failed(ImageLoadStatus.NoMediaFolder, "Složka médií není nastavená."), 0, 0, false);

        if (!ArchivistImageService.TryGetFileStamp(mediaFolder, relativePath, out long length, out long writeTicks, out var failure))
            return (DecodedImage.Failed(failure), 0, 0, false);

        string key = ComputeKey(catalogName, mediaFolder, relativePath, length, writeTicks, maxEdge);
        string cacheFile = PathFor(key);

        if (forceRegenerate)
        {
            try { if (File.Exists(cacheFile)) File.Delete(cacheFile); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        else if (TryReadValidCache(cacheFile, out byte[]? cached))
        {
            return (new DecodedImage(ImageLoadStatus.Ready, cached, 0, 0, 0, 0, length), length, writeTicks, true);
        }

        // Slow path: decode & resize from original (read-only), then atomically persist to cache.
        var decoded = await _images.DecodeFileAsync(mediaFolder, relativePath, maxEdge, preferPng: false, token).ConfigureAwait(false);
        if (!decoded.Succeeded || decoded.Bytes == null) return (decoded, length, writeTicks, false);

        TryWriteCache(cacheFile, decoded.Bytes);
        if (Interlocked.Increment(ref _writesSincePrune) % 64 == 0)
            _ = Task.Run(PruneIfNeeded, CancellationToken.None);

        return (decoded, length, writeTicks, false);
    }

    /// <summary>Returns cached thumbnail bytes or generates and persists them on demand.</summary>
    public async Task<DecodedImage> GetOrCreateAsync(string catalogName, string? mediaFolder, string relativePath, int maxEdge, CancellationToken token = default)
    {
        var (image, _, _, _) = await GetOrCreateWithStampAsync(catalogName, mediaFolder, relativePath, maxEdge, forceRegenerate: false, token).ConfigureAwait(false);
        return image;
    }

    /// <summary>Current total size of the disk cache in bytes.</summary>
    public long TotalBytes()
    {
        if (!Directory.Exists(_root)) return 0;
        long total = 0;
        try
        {
            foreach (var file in new DirectoryInfo(_root).EnumerateFiles("*.thumb", SearchOption.AllDirectories))
                total += file.Length;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return total;
    }

    /// <summary>Removes all cached thumbnails (safe; everything regenerates on demand).</summary>
    public void Clear()
    {
        if (!Directory.Exists(_root)) return;
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>Evicts least-recently-used thumbnails when disk usage exceeds <see cref="_maxBytes"/>.</summary>
    public void PruneIfNeeded()
    {
        if (!Directory.Exists(_root)) return;
        try
        {
            var files = new DirectoryInfo(_root).EnumerateFiles("*.thumb", SearchOption.AllDirectories).ToList();
            long total = files.Sum(f => f.Length);
            if (total <= _maxBytes) return;

            long target = (long)(_maxBytes * 0.80);
            foreach (var f in files.OrderBy(f => f.LastWriteTimeUtc))
            {
                if (total <= target) break;
                long len = f.Length;
                try { f.Delete(); total -= len; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static string ComputeKey(string catalogName, string mediaFolder, string relativePath, long length, long writeTicks, int maxEdge)
    {
        string normFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(mediaFolder)).ToLowerInvariant();
        string normRel = relativePath.Replace('\\', '/').Trim().ToLowerInvariant();
        string material = string.Create(CultureInfo.InvariantCulture, $"v1|{catalogName}|{normFolder}|{normRel}|{length}|{writeTicks}|{maxEdge}");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(material)));
    }

    private string PathFor(string key) => Path.Combine(_root, key[..2], key + ".thumb");

    private static bool TryReadValidCache(string file, out byte[]? bytes)
    {
        bytes = null;
        if (!File.Exists(file)) return false;
        try
        {
            byte[] data = File.ReadAllBytes(file);
            if (data.Length < 16 || ImageFormat.Of(data.AsSpan(0, Math.Min(data.Length, ImageFormat.HeaderBytes))) == ImageFormat.Unknown)
            {
                try { File.Delete(file); } catch (IOException) { }
                return false;
            }
            bytes = data;
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static void TryWriteCache(string file, byte[] bytes)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            string tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, file, overwrite: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
