using System.Security.Cryptography;
using System.Text;
using ImageMagick;
using RadimHub.ImageDownloading;
using RadimHub.ImageProcessing;

internal static partial class Program
{
    private static async Task Processing()
    {
        using var sample = new MagickImage(MagickColors.White, 192, 128);
        using (var pixels = sample.GetPixels())
            for (int y = 16; y < 112; y++)
                for (int x = 16; x < 176; x++) pixels.SetPixel(x, y, [(byte)(x * 17 + y * 5), (byte)(x * 13 + y * 23), (byte)(x * y)]);
        var detailed = sample.ToByteArray(MagickFormat.Png);
        var vector = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 32'><g transform='translate(4 2)'><path d='M 8 4 L 40 4 Q 48 10 40 20 L 8 20 Z' fill='#ed451c'/></g></svg>");
        var stats = new List<object>();
        async Task<ImageDownloadResult> Run(string test, string url, ImageConversionOptions options, SvgRasterOptions? svg = null,
            int? icon = null, int? page = null)
        {
            using var server = new Handler((uri, _, _) => Task.FromResult(Reply(uri.Segments[^1] switch
            {
                "vector" => vector, "heif" => _fixtures[OriginalImageFormat.Heif], "gif" => _fixtures[OriginalImageFormat.Gif],
                "tiff" => _fixtures[OriginalImageFormat.Tiff], "unsafe" => Xml("<image href='https://invalid.example/a'/>") , _ => detailed
            })));
            await using var engine = new ImageDownloadEngine(new(Processing: new(false, options, svg, icon, page)), server);
            var result = (await engine.DownloadAsync([Request(test, url)], Dir(test))).Results.Single();
            Clean(Dir(test));
            if (result.State == DownloadState.Completed)
            {
                Need(result.Output!.Sha256 == Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(result.OutputPath!))), test + " output hash");
                Need(Directory.EnumerateFiles(Dir(test)).Count() == 1, test + " leaked original");
            }
            stats.Add(new { test, result.State, result.Image, result.Output, result.Diagnostic });
            return result;
        }

        foreach (var format in new[] { ImageFileFormat.Jpeg, ImageFileFormat.WebP, ImageFileFormat.Avif })
        {
            var low = await Run(format + "-20", "raster", new() { Format = format, Quality = 20 });
            var high = await Run(format + "-90", "raster", new() { Format = format, Quality = 90, JpegProgressive = format == ImageFileFormat.Jpeg });
            Need(low.State == DownloadState.Completed && high.State == DownloadState.Completed && low.Sha256 == high.Sha256 &&
                low.Output!.Sha256 != high.Output!.Sha256, $"{format} quality: {low.Diagnostic} / {high.Diagnostic}");
            using var lo = new MagickImage(low.OutputPath!);
            using var hi = new MagickImage(high.OutputPath!);
            Need(lo.Compare(sample, ErrorMetric.RootMeanSquared) > hi.Compare(sample, ErrorMetric.RootMeanSquared), format + " decoded pixel error did not improve");
        }
        var one = await Run("png-1", "raster", new() { Format = ImageFileFormat.Png, PngCompression = 1 });
        var nine = await Run("png-9", "raster", new() { Format = ImageFileFormat.Png, PngCompression = 9 });
        using (var png1 = new MagickImage(one.OutputPath!))
        using (var png9 = new MagickImage(nine.OutputPath!))
            Need(png1.Compare(png9, ErrorMetric.RootMeanSquared) == 0, "PNG compression altered pixels");
        var lossless = await Run("webp-lossless", "raster", new() { Format = ImageFileFormat.WebP, WebPLossless = true });
        using (var decoded = new MagickImage(lossless.OutputPath!))
            Need(decoded.Compare(sample, ErrorMetric.RootMeanSquared) == 0, "Lossless WebP altered pixels");
        foreach (var compression in Enum.GetValues<TiffCompression>())
        {
            var tiff = await Run("tiff-" + compression, "tiff", new() { Format = ImageFileFormat.Tiff, TiffCompression = compression });
            Need(tiff.Output?.Image.Frames == 2, tiff.Diagnostic ?? "TIFF pages");
        }
        var png = await Run("svg-png", "vector", new() { Format = ImageFileFormat.Png }, new(96));
        Need(png.Output?.Image is { Width: 96, Height: 48, HasAlpha: true }, png.Diagnostic ?? "Vector ratio/alpha");
        using (var raster = new MagickImage(png.OutputPath!))
        using (var pixels = raster.GetPixels())
            Need(pixels.GetPixel(0, 0).ToColor()!.A == 0 && pixels.GetPixel(37, 19).ToColor()!.A > 240, "SVG transparent and painted pixels");
        var jpg = await Run("svg-jpeg", "vector", new() { Format = ImageFileFormat.Jpeg, JpegBackground = new(25, 70, 118) }, new(80, 80));
        using (var raster = new MagickImage(jpg.OutputPath!))
        using (var pixels = raster.GetPixels())
            Need(pixels.GetPixel(0, 0).ToColor()!.B is > 100 and < 130, "JPEG flatten color");
        var ico = await Run("svg-icon", "vector", new() { Format = ImageFileFormat.Png }, new(64, 32), icon: 48);
        Need(ico.Output?.Image is { Width: 48, Height: 48, Format: OriginalImageFormat.Ico }, ico.Diagnostic ?? "ICO");
        var bad = await Run("invalid-svg", "unsafe", new() { Format = ImageFileFormat.Png });
        Need(bad.State == DownloadState.InvalidContent && bad.OutputPath == null, "Unsafe vector output");
        var heif = await Run("reject-heif", "heif", new() { Format = ImageFileFormat.Jpeg });
        Need(heif.State == DownloadState.ConversionError && heif.Image?.Format == OriginalImageFormat.Heif && heif.Output == null && heif.OutputPath == null,
            "Unsupported decode published a fallback");
        var resized = await Run("longest", "raster", new() { Format = ImageFileFormat.Png, Resize = new() { Mode = ImageResizeMode.Fit, Width = 96, Height = 96 },
            WhiteBorderTrim = new() { Enabled = true, Padding = 0 } });
        Need(resized.Output?.Image is { Width: 96, Height: 58 }, resized.Diagnostic ?? "Trim then longest side");
        await using var previewEngine = new ImageDownloadEngine(new(), new Handler((_, _, _) => Task.FromResult(Reply(vector))));
        var preview = await previewEngine.PreviewAsync("https://pictures.example/vector");
        Need(preview is { Png.Length: > 0, Image.Format: OriginalImageFormat.Svg }, preview.Diagnostic ?? "SVG preview");
        Write("processing.json", stats);
    }
}
