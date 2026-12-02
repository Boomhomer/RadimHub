using RadimHub.ImageProcessing;

namespace RadimHub.ImageDownloading;

internal static class ImagePreview
{
    internal static async Task<ImageDownloadPreview> RetrieveAsync(DownloadNetwork network, ImageDownloadSettings settings,
        string url, CancellationToken token)
    {
        OriginalImageInformation? image = null;
        Transfer? origin = null;
        try
        {
            var uri = DownloadNetwork.Target(url, (settings.Network ?? new()).AllowPublicHttp);
            var budget = settings.Limits ?? new();
            var limits = new ImageProcessingLimits { MaxInputBytes = Math.Min(8 << 20, budget.MaxImageBytes),
                MaxDimension = Math.Min(8192, budget.MaxDimension), MaxPixels = Math.Min(16_000_000, budget.MaxPixels) };
            using var permit = new SemaphoreSlim(1);
            using var source = new TemporaryFile();
            origin = await network.FetchAsync(uri, source.Stream, limits.MaxInputBytes, _ => permit, _ => { },
                (_, _) => { }, _ => { }, token).ConfigureAwait(false);
            await source.Stream.FlushAsync(token).ConfigureAwait(false);
            image = await DownloadImageProcessing.InspectAsync(source.Stream, new(limits), limits, token).ConfigureAwait(false);
            using var png = new TemporaryFile();
            var conversion = new ImageConversionOptions { Format = ImageFileFormat.Png, Resize = new()
                { Mode = ImageResizeMode.Fit, Width = 720, Height = 720 } };
            _ = await DownloadImageProcessing.ConvertAsync(source.Stream, png.Stream, image,
                new(false, conversion, new(720, 720), TiffPage: 1), limits, token).ConfigureAwait(false);
            if (png.Stream.Length > 4 << 20) throw new DownloadFailure(Failure.ByteLimit, "PreviewByteBudget");
            byte[] data = new byte[png.Stream.Length];
            png.Stream.Position = 0;
            await png.Stream.ReadExactlyAsync(data, token).ConfigureAwait(false);
            return new(image, origin.Value.Bytes, origin.Value.Sha256, data, null);
        }
        catch (Exception error) when (error is DownloadFailure || ImageProcessor.Handleable(error))
        {
            token.ThrowIfCancellationRequested();
            string diagnostic = error is DownloadFailure or ArgumentException ? error.Message : ImageProcessor.Map(error).Message;
            return new(image, origin?.Bytes, origin?.Sha256, null, diagnostic);
        }
    }
}
