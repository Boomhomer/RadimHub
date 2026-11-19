using ImageMagick;
using RadimHub.ImageProcessing;
using static Program;

internal static class RasterFormatTests
{
    internal static async Task Run(Suite suite)
    {
        foreach (var compression in Enum.GetValues<TiffCompression>())
            await suite.Run("TIFF pages, pixels, DPI and " + compression, async () =>
            {
                string path = FilePath("document.tif");
                using (var source = new MagickImageCollection())
                {
                    source.Add(new MagickImage(MagickColors.Red, 40, 20));
                    source.Add(new MagickImage(MagickColors.Blue, 30, 60));
                    foreach (var image in source) { image.Depth = 8; image.Density = new Density(300); }
                    source.Write(path, MagickFormat.Tiff);
                }
                var info = await Processor.InspectFileAsync(path);
                Require(info.Image?.FrameCount == 2, info.ToString());
                using var input = File.OpenRead(path);
                using var output = new MemoryStream();
                var result = await Processor.ConvertAsync(input, output, new() { Format = ImageFileFormat.Tiff, TiffCompression = compression });
                Require(result.Succeeded, result.ToString());
                output.Position = 0;
                using var pages = new MagickImageCollection(output);
                Require(pages.Count == 2);
                for (int i = 0; i < 2; i++)
                {
                    var page = pages[i];
                    Require(page.Width == (i == 0 ? 40 : 30) && page.Height == (i == 0 ? 20 : 60));
                    Require(page.Depth <= 8 && Math.Abs(page.Density.X - 300) < 1);
                    var expected = compression switch { TiffCompression.None => CompressionMethod.NoCompression, TiffCompression.Lzw => CompressionMethod.LZW, _ => CompressionMethod.Zip };
                    Require(page.Compression == expected, page.Compression.ToString());
                    using var pixels = page.GetPixels();
                    var color = pixels.GetPixel(5, 5).ToColor()!;
                    Require(i == 0 ? color.R > 245 && color.B < 10 : color.B > 245 && color.R < 10);
                }
                input.Position = 0;
                using var flat = new MemoryStream();
                Require(!(await Processor.ConvertAsync(input, flat, new())).Succeeded && flat.Length == 0);
            });

        await suite.Run("Batch TIFF page filenames, collisions and source protection", async () =>
        {
            string input = FilePath("document.tif"), directory = FilePath("pages");
            var settings = new ImageBatchSettings { ValidateBeforeProcessing = true, OutputDirectory = directory, Conversion = new() { Format = ImageFileFormat.Png } };
            var engine = new ImageBatchEngine();
            var request = new ImageBatchRequest([new(input)], settings);
            var result = await engine.RunAsync(request);
            var row = result.Items.Single();
            Require(row.State == BatchItemState.Completed && row.PageOutputs.Length == 2, row.ToString());
            foreach (var (path, index) in row.PageOutputs.Select((path, index) => (path, index)))
            {
                Require(Path.GetFileName(path) == $"document-p{index + 1:D3}.png");
                using var page = new MagickImage(path);
                Require(page.Format == MagickFormat.Png && page.Height == (index == 0 ? 20 : 60));
            }
            Require((await engine.RunAsync(request)).Items.Single() is { State: BatchItemState.Skipped, SkippedPages: 2 });
            var numbered = await engine.RunAsync(new([new(input)], settings with { CollisionPolicy = BatchCollisionPolicy.Number }));
            Require(numbered.Items.Single().PageOutputs.Length == 2 && numbered.Items.Single().PageOutputs.All(p => !row.PageOutputs.Contains(p)));
            foreach (var mode in new[] { BatchOutputMode.BesideSource, BatchOutputMode.ConvertedBesideSource })
            {
                string parent = Path.GetDirectoryName(input)!;
                string destination = mode == BatchOutputMode.BesideSource ? parent : Path.Combine(parent, "Stránky");
                var pages = await engine.RunAsync(new([new(input)], settings with { OutputMode = mode, SubfolderName = "Stránky" }));
                Require(pages.Items.Single().PageOutputs.SequenceEqual(new[] { "document-p001.png", "document-p002.png" }
                    .Select(name => Path.Combine(destination, name))));
                Require(pages.Items.Single().PageOutputs.All(File.Exists));
            }
            byte[] original = File.ReadAllBytes(row.PageOutputs[1]);
            var protectedResult = await engine.RunAsync(new([new(input)], settings with { CollisionPolicy = BatchCollisionPolicy.Overwrite }, [row.PageOutputs[1]]));
            Require(protectedResult.Items.Single().State == BatchItemState.Failed && File.ReadAllBytes(row.PageOutputs[1]).SequenceEqual(original));
        });
        await suite.Run("Cancel after publishing TIFF page one", async () =>
        {
            string input = FilePath("document.tif"), directory = FilePath("canceled-pages");
            byte[] before = File.ReadAllBytes(input);
            using var cancel = new CancellationTokenSource();
            var engine = new ImageBatchEngine { TestHooks = new() { BeforePublish = path =>
            {
                if (path.EndsWith("-p002.jpg", StringComparison.Ordinal)) cancel.Cancel();
            } } };
            var result = await engine.RunAsync(new([new(input)], new() { OutputDirectory = directory }), cancellationToken: cancel.Token);
            var row = result.Items.Single();
            Require(result.Canceled && row.State == BatchItemState.Canceled && row.PageOutputs.Length == 1);
            using var first = new MagickImage(row.PageOutputs[0]);
            Require(first.Width == 40 && first.Height == 20 && Directory.GetFiles(directory).Length == 1);
            Require(before.SequenceEqual(File.ReadAllBytes(input)));
        });
        await suite.Run("Animated GIF requires explicit refusal", async () =>
        {
            using var frames = PreflightTests.Frames();
            using var bytes = new MemoryStream();
            frames.Write(bytes, MagickFormat.Gif); bytes.Position = 0;
            Error(await Processor.InspectAsync(bytes), ImageErrorCode.UnsupportedAnimation);
        });
        await suite.Run("TIFF grayscale, orientation, sRGB and GPS policy", async () =>
        {
            string path = FilePath("gray.tiff");
            using (var gray = new MagickImage(new MagickColor(120, 120, 120), 32, 20))
            {
                gray.ColorType = ColorType.Grayscale; gray.Depth = 8;
                gray.Orientation = Orientation.RightTop;
                var exif = new ExifProfile();
                exif.SetValue(ExifTag.Artist, "Fixture"); exif.SetValue(ExifTag.GPSLatitudeRef, "N");
                gray.SetProfile(exif); gray.Write(path, MagickFormat.Tiff);
            }
            using var output = await ConversionTests.Convert(new() { Format = ImageFileFormat.Tiff, Metadata = ImageMetadataMode.Preserve }, path);
            Require(output.Width == 20 && output.Height == 32 && output.GetColorProfile() is not null);
            using var pixels = output.GetPixels();
            var pixel = pixels.GetPixel(4, 4).ToColor()!;
            Require(Math.Abs(pixel.R - 120) <= 1 && pixel.R == pixel.G && pixel.G == pixel.B);
            Require(output.GetExifProfile()?.Values.All(v => !v.Tag.ToString().StartsWith("GPS")) != false);
        });
        await suite.Run("16-bit TIFF and BigTIFF are explicitly refused", async () =>
        {
            using var image = new MagickImage(MagickColors.Green, 12, 12);
            image.Depth = 16;
            using var encoded = new MemoryStream();
            image.Write(encoded, MagickFormat.Tiff); encoded.Position = 0;
            Error(await Processor.InspectAsync(encoded), ImageErrorCode.UnsupportedBitDepth);
            using var big = new MemoryStream(new byte[] { 73,73,43,0,8,0,0,0,16,0,0,0,0,0,0,0 });
            Error(await Processor.InspectAsync(big), ImageErrorCode.UnsupportedFeature);
        });
    }
}
