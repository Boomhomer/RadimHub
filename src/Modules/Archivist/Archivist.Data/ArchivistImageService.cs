using System.Globalization;
using ImageMagick;

namespace RadimHub.Archivist;

/// <summary>Outcome of loading or decoding one image slot.</summary>
public enum ImageLoadStatus
{
    Ready,
    NoImage,
    NoMediaFolder,
    Missing,
    InvalidPath,
    TooLarge,
    UnsupportedOrCorrupt,
    Cancelled
}

/// <summary>Encoded display image bytes (JPEG/PNG) and source metadata, safe to pass across threads without holding GDI handles.</summary>
public sealed record DecodedImage(
    ImageLoadStatus Status,
    byte[]? Bytes,
    int DisplayWidth,
    int DisplayHeight,
    int SourceWidth,
    int SourceHeight,
    long SourceBytes,
    string? ErrorMessage = null)
{
    public bool Succeeded => Status == ImageLoadStatus.Ready && Bytes is { Length: > 0 };
    public static DecodedImage Failed(ImageLoadStatus status, string? message = null) => new(status, null, 0, 0, 0, 0, 0, message);
}

/// <summary>
/// Safe, read-only native image decoding for Archivist using the shared RadimHub.ImageProcessing (Magick.NET) stack.
/// Opens files exclusively through <see cref="MediaRoot.OpenRead"/> (handle-verified, no symlinks/junctions, no traversal),
/// enforces file-size and pixel-dimension preflight limits, applies EXIF orientation, and never modifies originals.
/// </summary>
public sealed class ArchivistImageService : IDisposable
{
    /// <summary>Maximum accepted original file size (100 MiB) to protect memory.</summary>
    public const long MaxFileBytes = 100L * 1024 * 1024;
    /// <summary>Maximum accepted image pixel count (100 MP) before decoding.</summary>
    public const long MaxSourcePixels = 100_000_000L;
    /// <summary>Maximum accepted width or height (25 000 px) before decoding.</summary>
    public const int MaxSourceDimension = 25_000;
    /// <summary>Maximum accepted embedded data: URL payload (16 MiB).</summary>
    public const int MaxEmbeddedBytes = 16 * 1024 * 1024;
    /// <summary>Supported file extensions (lowercase, with leading dot).</summary>
    public static readonly IReadOnlySet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".tif", ".tiff", ".avif", ".heic", ".heif"
    };

    private readonly SemaphoreSlim _gate;

    public ArchivistImageService(int? maxConcurrency = null)
    {
        int conc = maxConcurrency ?? Math.Clamp(Environment.ProcessorCount / 2, 2, 4);
        _gate = new SemaphoreSlim(Math.Max(1, conc), Math.Max(1, conc));
    }

    public static bool IsSupportedExtension(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string ext = Path.GetExtension(path);
        return ext.Length > 0 && SupportedExtensions.Contains(ext);
    }

    /// <summary>
    /// Decodes a file below <paramref name="mediaFolder"/> into bounded display bytes (JPEG for photos/thumbnails, PNG if alpha/viewer requested).
    /// Originals are opened read-only and never modified.
    /// </summary>
    public async Task<DecodedImage> DecodeFileAsync(string? mediaFolder, string relativePath, int maxEdge, bool preferPng = false, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(relativePath)) return DecodedImage.Failed(ImageLoadStatus.NoImage);
        if (string.IsNullOrWhiteSpace(mediaFolder)) return DecodedImage.Failed(ImageLoadStatus.NoMediaFolder, "Složka médií není nastavená.");
        if (RelativePath.Refusal(relativePath, out _) is { } refusal)
            return DecodedImage.Failed(ImageLoadStatus.InvalidPath, $"Neplatná cesta k obrázku ({refusal}).");

        if (token.IsCancellationRequested) return DecodedImage.Failed(ImageLoadStatus.Cancelled);
        try { await _gate.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return DecodedImage.Failed(ImageLoadStatus.Cancelled); }
        try
        {
            return await Task.Run(() => DecodeFileCore(mediaFolder, relativePath, maxEdge, preferPng, token), token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { return DecodedImage.Failed(ImageLoadStatus.Cancelled); }
        finally { _gate.Release(); }
    }

    /// <summary>Decodes an embedded data:image/...;base64,... string safely without touching disk.</summary>
    public async Task<DecodedImage> DecodeEmbeddedAsync(string dataUrl, int maxEdge, bool preferPng = false, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(dataUrl) || !dataUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return DecodedImage.Failed(ImageLoadStatus.NoImage);

        if (token.IsCancellationRequested) return DecodedImage.Failed(ImageLoadStatus.Cancelled);
        try { await _gate.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) { return DecodedImage.Failed(ImageLoadStatus.Cancelled); }
        try
        {
            return await Task.Run(() => DecodeEmbeddedCore(dataUrl, maxEdge, preferPng, token), token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { return DecodedImage.Failed(ImageLoadStatus.Cancelled); }
        finally { _gate.Release(); }
    }

    /// <summary>Inspects file size and last-write timestamp safely through MediaRoot without decoding pixels.</summary>
    public static bool TryGetFileStamp(string mediaFolder, string relativePath, out long length, out long writeTicks, out ImageLoadStatus failure)
    {
        length = 0; writeTicks = 0; failure = ImageLoadStatus.Ready;
        if (string.IsNullOrWhiteSpace(relativePath)) { failure = ImageLoadStatus.NoImage; return false; }
        if (string.IsNullOrWhiteSpace(mediaFolder)) { failure = ImageLoadStatus.NoMediaFolder; return false; }
        if (RelativePath.Refusal(relativePath, out _) != null) { failure = ImageLoadStatus.InvalidPath; return false; }
        try
        {
            using var root = MediaRoot.Open(mediaFolder);
            using var stream = root.OpenRead(relativePath);
            length = stream.Length;
            writeTicks = File.GetLastWriteTimeUtc(stream.Name).Ticks;
            if (length == 0) { failure = ImageLoadStatus.UnsupportedOrCorrupt; return false; }
            if (length > MaxFileBytes) { failure = ImageLoadStatus.TooLarge; return false; }
            return true;
        }
        catch (PathRefusedException) { failure = ImageLoadStatus.InvalidPath; return false; }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { failure = ImageLoadStatus.Missing; return false; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failure = ImageLoadStatus.UnsupportedOrCorrupt; return false; }
    }

    private static DecodedImage DecodeFileCore(string mediaFolder, string relativePath, int maxEdge, bool preferPng, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            using var root = MediaRoot.Open(mediaFolder);
            using var stream = root.OpenRead(relativePath);
            long fileBytes = stream.Length;
            if (fileBytes <= 0) return DecodedImage.Failed(ImageLoadStatus.UnsupportedOrCorrupt, "Soubor obrázku je prázdný.");
            if (fileBytes > MaxFileBytes)
                return DecodedImage.Failed(ImageLoadStatus.TooLarge, $"Soubor přesahuje limit {MaxFileBytes / (1024 * 1024)} MB.");

            // Check magic header bytes first so non-image files fail fast before invoking native codec.
            Span<byte> header = stackalloc byte[ImageFormat.HeaderBytes];
            int read = stream.Read(header);
            if (ImageFormat.Of(header[..read]) == ImageFormat.Unknown)
                return DecodedImage.Failed(ImageLoadStatus.UnsupportedOrCorrupt, "Soubor není podporovaný obrazový formát.");

            stream.Position = 0;
            return DecodeStreamCore(stream, fileBytes, maxEdge, preferPng, token);
        }
        catch (OperationCanceledException) { return DecodedImage.Failed(ImageLoadStatus.Cancelled); }
        catch (PathRefusedException ex) { return DecodedImage.Failed(ImageLoadStatus.InvalidPath, ex.Message); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return DecodedImage.Failed(ImageLoadStatus.Missing, "Soubor obrázku nebyl nalezen."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return DecodedImage.Failed(ImageLoadStatus.UnsupportedOrCorrupt, "Obrázek se nepodařilo přečíst."); }
    }

    private static DecodedImage DecodeEmbeddedCore(string dataUrl, int maxEdge, bool preferPng, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        int comma = dataUrl.IndexOf(',');
        if (comma < 0 || !dataUrl[..comma].EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
            return DecodedImage.Failed(ImageLoadStatus.UnsupportedOrCorrupt, "Vložený obrázek nemá platný formát base64.");
        string payload = dataUrl[(comma + 1)..];
        if (payload.Length > MaxEmbeddedBytes * 4 / 3 + 16)
            return DecodedImage.Failed(ImageLoadStatus.TooLarge, "Vložený obrázek přesahuje povolenou velikost.");
        byte[] raw;
        try { raw = Convert.FromBase64String(payload); }
        catch (FormatException) { return DecodedImage.Failed(ImageLoadStatus.UnsupportedOrCorrupt, "Poškozená data vloženého obrázku."); }
        if (raw.Length == 0 || ImageFormat.Of(raw.AsSpan(0, Math.Min(raw.Length, ImageFormat.HeaderBytes))) == ImageFormat.Unknown)
            return DecodedImage.Failed(ImageLoadStatus.UnsupportedOrCorrupt, "Vložená data nejsou podporovaný obrázek.");
        using var ms = new MemoryStream(raw, writable: false);
        return DecodeStreamCore(ms, raw.Length, maxEdge, preferPng, token);
    }

    private static DecodedImage DecodeStreamCore(Stream stream, long sourceBytes, int maxEdge, bool preferPng, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            // Preflight header inspection before full pixel decode to guard against decompression bombs.
            var info = new MagickImageInfo(stream);
            uint w = info.Width, h = info.Height;
            if (w == 0 || h == 0)
                return DecodedImage.Failed(ImageLoadStatus.UnsupportedOrCorrupt, "Obrázek má nulové rozměry.");
            if (w > MaxSourceDimension || h > MaxSourceDimension || (long)w * h > MaxSourcePixels)
                return DecodedImage.Failed(ImageLoadStatus.TooLarge, string.Create(CultureInfo.InvariantCulture, $"Rozměry obrázku ({w}×{h}) přesahují povolený limit."));

            token.ThrowIfCancellationRequested();
            stream.Position = 0;

            var settings = new MagickReadSettings();
            if (info.Format is MagickFormat.Jpeg or MagickFormat.Jpg && maxEdge > 0 && Math.Max(w, h) > maxEdge * 2)
                settings.SetDefine(MagickFormat.Jpeg, "size", $"{maxEdge * 2}x{maxEdge * 2}");

            using var image = new MagickImage(stream, settings);
            token.ThrowIfCancellationRequested();

            // Apply EXIF orientation so rotated scans/photos display upright.
            image.AutoOrient();
            int srcW = (int)image.Width;
            int srcH = (int)image.Height;

            // Normalize to sRGB for consistent desktop display.
            if (image.ColorSpace != ColorSpace.sRGB)
                image.ColorSpace = ColorSpace.sRGB;

            if (maxEdge > 0 && (srcW > maxEdge || srcH > maxEdge))
            {
                var geom = new MagickGeometry((uint)maxEdge, (uint)maxEdge) { IgnoreAspectRatio = false, Greater = true };
                image.Resize(geom);
            }

            token.ThrowIfCancellationRequested();
            image.Strip(); // Drop EXIF/ICC from derived display/thumbnail bytes.

            bool usePng = preferPng && image.HasAlpha;
            image.Format = usePng ? MagickFormat.Png : MagickFormat.Jpeg;
            if (!usePng) image.Quality = (uint)(preferPng ? 92 : 84);

            byte[] output = image.ToByteArray();
            return new DecodedImage(ImageLoadStatus.Ready, output, (int)image.Width, (int)image.Height, srcW, srcH, sourceBytes);
        }
        catch (OperationCanceledException) { return DecodedImage.Failed(ImageLoadStatus.Cancelled); }
        catch (MagickException) { return DecodedImage.Failed(ImageLoadStatus.UnsupportedOrCorrupt, "Obrázek je poškozený nebo nepodporovaný."); }
    }

    public void Dispose() => _gate.Dispose();
}
