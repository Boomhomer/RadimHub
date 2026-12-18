using System.Buffers.Binary;
using ImageMagick;

namespace RadimHub.ImageProcessing;

public enum OriginalImageFormat { Jpeg, Png, WebP, Avif, Tiff, Bmp, Gif, Heif, Ico, Svg }
public enum OriginalValidationLevel { Container, PixelData, SafeSvg }
public sealed record OriginalImageInformation(OriginalImageFormat Format, int? Width, int? Height,
    int Frames, OriginalValidationLevel Validation)
{
    public bool? HasAlpha { get; init; }
}
public sealed record OriginalImageInspection(OriginalImageInformation? Image, ImageProcessingError? Error);

public sealed partial class ImageProcessor
{
    /// <summary>Validates an original raster without encoding or modifying the input.</summary>
    public async Task<OriginalImageInspection> ValidateRasterOriginalAsync(Stream input, CancellationToken cancellation = default)
    {
        try
        {
            cancellation.ThrowIfCancellationRequested();
            EngineRuntime.EnsureInitialized();
            using var lease = await InputLease.OpenAsync(input, _limits, cancellation).ConfigureAwait(false);
            OperationCost cost = OperationCost.ForImage(Math.Min(_limits.MaxPixels, 16_000_000), lease.Stream.Length,
                EngineRuntime.Budget.NativeMemoryCeiling, hasOutputSpool: false, hasTargetSearch: false, label: "validace originálu");
            using var budget = await EngineRuntime.Budget.AcquireAsync(cost, cancellation).ConfigureAwait(false);
            var result = await Task.Run(() => ValidateOriginalCore(lease.Stream, cancellation), CancellationToken.None).ConfigureAwait(false);
            return new(result, null);
        }
        catch (Exception error) when (Handleable(error))
        {
            cancellation.ThrowIfCancellationRequested();
            return new(null, Map(error));
        }
    }

    private OriginalImageInformation ValidateOriginalCore(Stream stream, CancellationToken token)
    {
        Span<byte> signature = stackalloc byte[12];
        if (stream.Length >= 4)
        {
            int count = (int)Math.Min(signature.Length, stream.Length);
            stream.ReadExactly(signature[..count]);
            stream.Position = 0;
            if (signature[..4].SequenceEqual(new byte[] { 0, 0, 1, 0 })) return ValidateIcon(stream, token);
            if (count == 12 && signature[4..8].SequenceEqual("ftyp"u8) && IsHeif(stream, token))
            {
                var header = AvifPreflight.Inspect(new(stream, _limits, token), heif: true);
                return new(OriginalImageFormat.Heif, header.Width, header.Height, 1, OriginalValidationLevel.Container);
            }
        }
        var image = Preflight.Inspect(stream, _limits, token, preserveGif: true);
        bool alpha = ValidatePixels(stream, image, token);
        return new(Enum.Parse<OriginalImageFormat>(image.Format.ToString()), image.Width, image.Height, image.Pages,
            OriginalValidationLevel.PixelData) { HasAlpha = alpha };
    }

    private bool IsHeif(Stream stream, CancellationToken token)
    {
        var reader = new ContainerReader(stream, _limits, token);
        uint end = reader.U32();
        reader.Seek(8);
        if (end < 16 || end > 264 || end > reader.Length || end % 4 != 0) { reader.Seek(0); return false; }
        string major = reader.FourCC();
        reader.U32();
        bool heif = major is "heic" or "heix";
        while (stream.Position < end) heif |= reader.FourCC() is "heic" or "heix";
        reader.Seek(0);
        return heif;
    }

    private bool ValidatePixels(Stream stream, ContainerInfo header, CancellationToken token)
    {
        long pixels = 0;
        bool alpha = false;
        for (int index = 0; index < header.Pages; index++)
        {
            token.ThrowIfCancellationRequested();
            stream.Position = 0;
            using var image = new MagickImage();
            int warnings = 0;
            image.Warning += (_, warning) => { if (NativeWarnings.Counts(warning)) Interlocked.Increment(ref warnings); };
            image.Progress += (_, progress) => progress.Cancel = token.IsCancellationRequested;
            var settings = new MagickReadSettings { Format = NativeFormat(header.Format) };
            if (header.Pages > 1) { settings.FrameIndex = (uint)index; settings.FrameCount = 1; }
            settings.SetDefine(MagickFormat.Png, "preserve-iCCP", true);
            image.Read(stream, settings);
            alpha |= image.HasAlpha;
            token.ThrowIfCancellationRequested();
            Validation.Dimensions(image.Width, image.Height, _limits);
            pixels += (long)image.Width * image.Height;
            Validation.Require(pixels <= _limits.MaxPixels, ImageErrorCode.ResourceLimit, "Snímky překračují pracovní rozpočet.");
            Validation.Require(image.Depth <= 8, ImageErrorCode.UnsupportedBitDepth, "Dekódovaná data mají vyšší bitovou hloubku.");
            ImageTransforms.NormalizeColors(image, _limits);
            Validation.Require(warnings == 0, ImageErrorCode.InvalidImage, "Dekódování nebo validace barev ohlásila chybu.");
        }
        return alpha;
    }

    private OriginalImageInformation ValidateIcon(Stream stream, CancellationToken token)
    {
        var r = new ContainerReader(stream, _limits, token);
        int Short() => BinaryPrimitives.ReverseEndianness(r.U16());
        r.Seek(4);
        int count = Short();
        Validation.Require(count is >= 1 and <= 32, ImageErrorCode.ResourceLimit, "ICO překračuje rozpočet obrázků.");
        var entries = new List<(int Width, int Height, long Offset, long Bytes)>(count);
        long pixels = 0;
        for (int i = 0; i < count; i++)
        {
            r.Entry();
            int width = r.U8(), height = r.U8();
            width = width == 0 ? 256 : width;
            height = height == 0 ? 256 : height;
            _ = r.U8();
            Validation.Require(r.U8() == 0, ImageErrorCode.InvalidImage, "Neplatná položka ICO.");
            int planes = Short(), depth = Short();
            Validation.Require(planes is 0 or 1 && depth <= 32, ImageErrorCode.InvalidImage, "Neplatná hlavička položky ICO.");
            long bytes = r.L32(), offset = r.L32();
            Validation.Require(bytes >= 12 && offset >= 6 + 16 * count && bytes <= r.Length - offset,
                ImageErrorCode.InvalidImage, "Položka ICO přesahuje kontejner.");
            Validation.Dimensions(width, height, _limits);
            pixels += (long)width * height;
            Validation.Require(pixels <= _limits.MaxPixels, ImageErrorCode.ResourceLimit, "ICO překračuje rozpočet pixelů.");
            entries.Add((width, height, offset, bytes));
        }
        long end = 6 + 16 * count;
        Span<byte> signature = stackalloc byte[8];
        foreach (var entry in entries.OrderBy(item => item.Offset))
        {
            Validation.Require(entry.Offset == end, ImageErrorCode.InvalidImage, "ICO obsahuje mezery nebo překryté položky.");
            end = entry.Offset + entry.Bytes;
            r.Seek(entry.Offset);
            r.Read(signature);
            if (signature.SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            {
                using var item = new WindowStream(stream, entry.Offset, entry.Bytes, token);
                var header = Preflight.Inspect(item, _limits, token);
                Validation.Require(header is { Format: ImageFileFormat.Png } && header.Width == entry.Width && header.Height == entry.Height,
                    ImageErrorCode.InvalidImage, "Rozměry PNG a ICO se neshodují.");
                ValidatePixels(item, header, token);
            }
            else
            {
                r.Seek(entry.Offset);
                uint size = r.L32(), width = r.L32(), height = r.L32();
                int planes = Short(), depth = Short();
                Validation.Require(size == 40 && width == entry.Width && height == 2 * entry.Height && planes == 1 && depth == 32 && r.L32() == 0,
                    ImageErrorCode.UnsupportedFeature, "ICO podporuje PNG nebo 32bitové nekomprimované DIB.");
                long xorBytes = 4L * width * entry.Height;
                long andBytes = ((width + 31) / 32) * 4L * entry.Height;
                r.Seek(entry.Offset + 20);
                uint declared = r.L32();
                Validation.Require((declared == 0 || declared == xorBytes || declared == xorBytes + andBytes) &&
                    entry.Bytes == 40 + xorBytes + andBytes, ImageErrorCode.InvalidImage, "ICO má neúplné DIB pixely nebo masku.");
            }
        }
        Validation.Require(end == r.Length, ImageErrorCode.InvalidImage, "ICO obsahuje data za poslední položkou.");
        var largest = entries.MaxBy(item => (long)item.Width * item.Height);
        return new(OriginalImageFormat.Ico, largest.Width, largest.Height, count, OriginalValidationLevel.PixelData);
    }
}
