using System.Buffers.Binary;
using System.Security.Cryptography;
using RadimHub.ImageProcessing;

namespace RadimHub.ImageDownloading;

internal static class DownloadImageProcessing
{
    internal const int MaximumOutputBytes = 32 << 20;

    internal static void ValidateOptions(DownloadProcessingOptions options)
    {
        if (options.Conversion == null || options.IconSize is not (null or 16 or 24 or 32 or 48 or 64 or 128 or 256) ||
            options.TiffPage is < 1 or > 32 || options.SplitTiffPages && options.TiffPage.HasValue ||
            options.Svg is { Width: < 1 or > 2048 } or { Height: < 1 or > 2048 } ||
            options.IconSize != null && (options.Conversion.Format != ImageFileFormat.Png || options.Conversion.Resize.Mode != ImageResizeMode.None))
            throw new ArgumentException("InvalidDownloadProcessingOptions");
        var downloadLimits = new ImageProcessingLimits
        {
            MaxInputBytes = 64L * 1024 * 1024,
            MaxOutputBytes = MaximumOutputBytes,
            MaxDimension = 16_384,
            MaxPixels = 32_000_000,
        };
        if (new ImageProcessor(downloadLimits).ValidateOptions(options.Conversion) is { } error) throw new ArgumentException(error.Message);
    }

    internal sealed record StagedPage(int Page, long Offset, DownloadOutput Output);

    internal static async Task<StagedPage[]> ConvertPagesAsync(Stream source, Stream combined, OriginalImageInformation original,
        DownloadProcessingOptions options, ImageProcessingLimits limits, CancellationToken token)
    {
        var pages = new List<StagedPage>(original.Frames);
        using var scratch = new TemporaryFile();
        for (int page = 1; page <= original.Frames; page++)
        {
            token.ThrowIfCancellationRequested();
            scratch.Stream.SetLength(0);
            scratch.Stream.Position = 0;
            var output = await ConvertAsync(source, scratch.Stream, original, options with { TiffPage = page, SplitTiffPages = false },
                limits, token).ConfigureAwait(false);
            if (combined.Position + output.Bytes > MaximumOutputBytes) throw new DownloadFailure(Failure.ByteLimit, "SplitTiffOutputBudget");
            pages.Add(new(page, combined.Position, output));
            scratch.Stream.Position = 0;
            await scratch.Stream.CopyToAsync(combined, 65536, token).ConfigureAwait(false);
        }
        return pages.ToArray();
    }

    internal static async Task<OriginalImageInformation> InspectAsync(Stream source, ImageProcessor processor,
        ImageProcessingLimits limits, CancellationToken token)
    {
        source.Position = 0;
        if (SvgOriginal.LooksLikeXml(source)) return SvgOriginal.Validate(source, limits, token);
        var raster = await processor.ValidateRasterOriginalAsync(source, token).ConfigureAwait(false);
        if (raster.Image is { } image) return image;
        var error = raster.Error!;
        throw new DownloadFailure(error.Code switch
        {
            ImageErrorCode.ResourceLimit => Failure.ByteLimit,
            ImageErrorCode.UnsupportedFormat or ImageErrorCode.UnsupportedAnimation or ImageErrorCode.UnsupportedFeature or
                ImageErrorCode.UnsupportedBitDepth or ImageErrorCode.UnsupportedColorSpace => Failure.Format,
            _ => Failure.Invalid
        }, error.Code + ": " + error.Message);
    }

    internal static async Task<DownloadOutput> ConvertAsync(Stream source, Stream output, OriginalImageInformation original,
        DownloadProcessingOptions options, ImageProcessingLimits limits, CancellationToken token)
    {
        source.Position = 0;
        using var prepared = original.Format == OriginalImageFormat.Svg ?
            await SvgRasterizer.RenderAsync(source, options.Svg ?? new(), limits, token).ConfigureAwait(false) : null;
        using var embedded = original.Format == OriginalImageFormat.Ico ? IconPng(source, token) : null;
        if (original.Format == OriginalImageFormat.Heif) throw new ArgumentException("HEIF: dostupná je validace kontejneru bez dekodéru.");
        if (original is { Format: OriginalImageFormat.Gif, Frames: > 1 }) throw new ArgumentException("Animovaný GIF lze zachovat jako originál.");
        if (original is { Format: OriginalImageFormat.Tiff, Frames: > 1 } && options.TiffPage == null &&
            (options.IconSize != null || options.Conversion!.Format != ImageFileFormat.Tiff))
            throw new ArgumentException("Pro vícestránkový TIFF vyberte stránku nebo výstup TIFF.");
        if (options.TiffPage is int page && original.Format == OriginalImageFormat.Tiff && page > original.Frames)
            throw new ArgumentException("Požadovaná stránka TIFF neexistuje.");

        var codec = options.Conversion!;
        if (options.IconSize is int size) codec = codec with { Resize = new() { Mode = ImageResizeMode.Pad,
            Width = size, Height = size, AllowUpscale = true, PaddingColor = RgbaColor.Transparent } };
        using var png = options.IconSize == null ? null : new TemporaryFile();
        var processor = new ImageProcessor(limits with { MaxOutputBytes = MaximumOutputBytes, MaxInputBytes = Math.Max(limits.MaxInputBytes, MaximumOutputBytes) });
        var result = await processor.ConvertPageAsync(prepared?.Stream ?? (Stream?)embedded ?? source, png?.Stream ?? output,
            codec, original.Format == OriginalImageFormat.Tiff ? options.TiffPage - 1 : null, token).ConfigureAwait(false);
        if (!result.Succeeded) throw new ArgumentException("Kódování: " + result.Error!.Code + ": " + result.Error.Message);
        if (png != null) await WriteIconAsync(png.Stream, output, options.IconSize!.Value, token).ConfigureAwait(false);
        if (output.Length > MaximumOutputBytes) throw new DownloadFailure(Failure.ByteLimit, "ConvertedByteBudget");
        OriginalImageInformation verified;
        try { verified = await InspectAsync(output, processor, limits with { MaxInputBytes = MaximumOutputBytes }, token).ConfigureAwait(false); }
        catch (DownloadFailure error) { throw new ArgumentException("Ověření výstupu: " + error.Message); }
        var expected = options.IconSize == null ? Enum.Parse<OriginalImageFormat>(codec.Format.ToString()) : OriginalImageFormat.Ico;
        if (verified.Format != expected || verified.Width != result.Image!.Width || verified.Height != result.Image.Height)
            throw new ArgumentException("ConvertedFormatOrDimensionsMismatch");
        output.Position = 0;
        return new(verified, output.Length, Convert.ToHexString(await SHA256.HashDataAsync(output, token).ConfigureAwait(false)));
    }

    private static WindowStream IconPng(Stream stream, CancellationToken token)
    {
        Span<byte> header = stackalloc byte[16];
        stream.Position = 4;
        stream.ReadExactly(header[..2]);
        int count = BinaryPrimitives.ReadUInt16LittleEndian(header);
        long best = 0, offset = 0, bytes = 0;
        Span<byte> magic = stackalloc byte[8];
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            stream.Position = 6 + 16 * i;
            stream.ReadExactly(header);
            long pixels = (header[0] == 0 ? 256 : header[0]) * (header[1] == 0 ? 256 : header[1]);
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(header[8..]), start = BinaryPrimitives.ReadUInt32LittleEndian(header[12..]);
            if (pixels <= best) continue;
            stream.Position = start;
            stream.ReadExactly(magic);
            if (!magic.SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) continue;
            (best, offset, bytes) = (pixels, start, size);
        }
        return best > 0 ? new WindowStream(stream, offset, bytes, token) : throw new ArgumentException("ICO: pro konverzi chybí vložený PNG obraz.");
    }

    private static async Task WriteIconAsync(Stream png, Stream output, int size, CancellationToken token)
    {
        byte[] directory = new byte[22];
        directory[2] = directory[4] = 1;
        directory[6] = directory[7] = size == 256 ? (byte)0 : (byte)size;
        directory[10] = 1;
        directory[12] = 32;
        BinaryPrimitives.WriteUInt32LittleEndian(directory.AsSpan(14), checked((uint)png.Length));
        directory[18] = 22;
        png.Position = 0;
        await output.WriteAsync(directory, token).ConfigureAwait(false);
        await png.CopyToAsync(output, 65536, token).ConfigureAwait(false);
    }
}
