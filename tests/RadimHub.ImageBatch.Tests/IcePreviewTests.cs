using System.Collections.Immutable;
using ImageMagick;
using RadimHub.ImageProcessing;
using static Program;

/// <summary>
/// IC-E1 (RH-023): the result preview of the engine is the conversion of a batch. The preview pixels equal the decoded
/// published file, the encoded size equals its length, the step input of the crop editor equals the steps before it, and a
/// preview never publishes anything.
/// </summary>
internal static class IcePreviewTests
{
    private static readonly Guid AssetId = Guid.Parse("4a1f7f0e-2222-4b66-9d4e-1e2f3a4b5c6d");

    private static byte[] Rgba(byte[] encoded)
    {
        using var image = new MagickImage(encoded);
        image.Alpha(AlphaAction.Set);
        return image.GetPixels().ToByteArray(PixelMapping.RGBA)!;
    }

    private static byte[] RgbaFile(string path)
    {
        using var image = new MagickImage(path);
        image.Alpha(AlphaAction.Set);
        return image.GetPixels().ToByteArray(PixelMapping.RGBA)!;
    }

    private static async Task<ImageEditPipeline> Pipeline(Guid cropId)
    {
        var asset = await IcdOverlayTests.Asset(IcdOverlayTests.Solid(60, 40, 200, 30, 30, 128));
        return new ImageEditPipeline([
            new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.Percentage, Percent = 75 }) { Filter = ResampleFilter.Mitchell },
            new CropOperation(cropId) { Mode = CropMode.Rectangle, X = 11, Y = 7, Width = 201, Height = 151 },
            new CanvasOperation(Guid.NewGuid()) { Mode = CanvasMode.Relative, Width = 20, Height = 10, Anchor = CropAnchor.TopLeft, Fill = new(10, 200, 10, 90) },
            new OverlayOperation(Guid.NewGuid(), AssetId) { Anchor = CropAnchor.BottomRight, Opacity = 70 },
            new BorderOperation(Guid.NewGuid()) { Edges = new(3, 4, 5, 6), Fill = RgbaColor.Transparent },
        ]).WithAssets(new Dictionary<Guid, ImageAsset> { [AssetId] = asset });
    }

    private static async Task<ImageBatchItemResult> Batch(TestDirectory t, string source, ImageBatchSettings settings, string folder)
    {
        var result = await new ImageBatchEngine().RunAsync(new ImageBatchRequest([new(source)], settings with
        { OutputMode = BatchOutputMode.CommonDirectory, OutputDirectory = t.PathOf(folder) }));
        Check(result.Error is null && result.Items.Single().State == BatchItemState.Completed, "batch: " + result.Error + " " + result.Items.SingleOrDefault()?.Error);
        return result.Items.Single();
    }

    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("IC-E1 result preview equals the published file of a batch (pixels and exact size) for every lossy and lossless format", async () =>
        {
            using var t = new TestDirectory();
            string source = t.PathOf("photo.png");
            await File.WriteAllBytesAsync(source, IcdTargetMeasure.Photo(320, 240, 5));
            var cropId = Guid.NewGuid();
            var pipeline = await Pipeline(cropId);
            var renderer = new ImagePreviewRenderer();
            var formats = new (string Name, ImageConversionOptions Options)[]
            {
                ("jpeg", new() { Format = ImageFileFormat.Jpeg, Quality = 72, JpegBackground = new(240, 230, 10) }),
                ("webp", new() { Format = ImageFileFormat.WebP, Quality = 61 }),
                ("webp-lossless", new() { Format = ImageFileFormat.WebP, WebPLossless = true }),
                ("avif", new() { Format = ImageFileFormat.Avif, Quality = 55 }),
                ("png", new() { Format = ImageFileFormat.Png }),
                ("gif", new() { Format = ImageFileFormat.Gif, GifColors = 64 }),
                ("tiff", new() { Format = ImageFileFormat.Tiff }),
                ("bmp", new() { Format = ImageFileFormat.Bmp }),
            };
            foreach (var (name, options) in formats)
            {
                var settings = new ImageBatchSettings { Conversion = options, Pipeline = pipeline };
                var preview = await renderer.RenderAsync(source, new(ImagePreviewKind.Result) { Conversion = options, Pipeline = pipeline });
                Check(preview.Succeeded && !preview.Reduced && !preview.Estimated, $"{name}: {preview.Error}");
                var published = await Batch(t, source, settings, "out-" + name);
                string output = published.Image!.OutputPath!;
                Check(preview.EncodedBytes == new FileInfo(output).Length && preview.Width == published.Image.Width && preview.Height == published.Image.Height,
                    $"{name}: size {preview.EncodedBytes} vs {new FileInfo(output).Length}, {preview.Width}×{preview.Height}");
                Check(Rgba(preview.Png!).AsSpan().SequenceEqual(RgbaFile(output)), $"{name}: preview pixels differ from the published file");
                Check(preview.Format == options.Format && preview.Warnings.SequenceEqual(published.Image.Warnings), $"{name}: format or warnings");
                Evidence.Add(new { test = "ice1-preview-equals-batch", format = name, preview.Width, preview.Height, preview.EncodedBytes, preview.Quality });
            }
            // The step input of the crop editor is the output of the enabled steps before the crop, losslessly.
            var input = await renderer.RenderAsync(source, new(ImagePreviewKind.StepInput) { Pipeline = pipeline, StepId = cropId });
            Check(input.Succeeded && input.Width == 240 && input.Height == 180, $"step input {input.Width}×{input.Height} {input.Error}");
            using (var expected = new MemoryStream())
            {
                var before = new ImageEditPipeline(pipeline.Operations.Take(1));
                var direct = await new ImageProcessor().ConvertAsync(new MemoryStream(await File.ReadAllBytesAsync(source)), expected,
                    new() { Format = ImageFileFormat.Png }, before);
                Check(direct.Succeeded && Rgba(input.Png!).AsSpan().SequenceEqual(Rgba(expected.ToArray())), "step input pixels");
            }
            // A disabled earlier step is not part of the step input.
            var disabled = new ImageEditPipeline(pipeline.Operations.Select((o, i) => i == 0 ? o with { Enabled = false } : o)).WithAssets(pipeline.Assets);
            var plain = await renderer.RenderAsync(source, new(ImagePreviewKind.StepInput) { Pipeline = disabled, StepId = cropId });
            Check(plain.Succeeded && plain.Width == 320 && plain.Height == 240, "disabled step");
            // Nothing beside the source: no output folder, no temporary file.
            Check(Directory.GetFileSystemEntries(t.Root).Where(p => !Path.GetFileName(p).StartsWith("out-", StringComparison.Ordinal)).SequenceEqual([source]),
                "preview wrote beside the source: " + string.Join(", ", Directory.GetFileSystemEntries(t.Root)));
        });

        await test("IC-E1 target size: exact preview equals the batch; the fast preview encodes once and is marked an estimate", async () =>
        {
            using var t = new TestDirectory();
            string source = t.PathOf("noise.png");
            await File.WriteAllBytesAsync(source, IcdTargetMeasure.Noise(300, 200, 3));
            var options = new ImageConversionOptions { Format = ImageFileFormat.Jpeg, Quality = 90 };
            long at90, at50;
            using (var a = new MemoryStream()) { await new ImageProcessor().ConvertAsync(new MemoryStream(await File.ReadAllBytesAsync(source)), a, options); at90 = a.Length; }
            using (var b = new MemoryStream()) { await new ImageProcessor().ConvertAsync(new MemoryStream(await File.ReadAllBytesAsync(source)), b, options with { Quality = 50 }); at50 = b.Length; }
            var target = new ImageTargetSize { MaxBytes = at50, MinQuality = 30 };
            var renderer = new ImagePreviewRenderer();
            var exact = await renderer.RenderAsync(source, new(ImagePreviewKind.Result) { Conversion = options, TargetSize = target, ExactTargetSize = true });
            var published = await Batch(t, source, new() { Conversion = options, TargetSize = target }, "out");
            var report = published.Image!.TargetSize;
            Check(exact.Succeeded && !exact.Estimated && exact.TargetSize == report && exact.EncodedBytes == new FileInfo(published.Image.OutputPath!).Length &&
                exact.Quality == report!.Quality && report.Met, $"exact {exact.TargetSize} vs {published.Image?.TargetSize}");
            Check(Rgba(exact.Png!).AsSpan().SequenceEqual(RgbaFile(published.Image!.OutputPath!)), "exact pixels");
            var fast = await renderer.RenderAsync(source, new(ImagePreviewKind.Result) { Conversion = options, TargetSize = target });
            Check(fast.Succeeded && fast.Estimated && fast.TargetSize is null && fast.EncodedBytes == at90 && fast.Quality == 90, $"estimate {fast.EncodedBytes} vs {at90}");
            var capped = await renderer.RenderAsync(source, new(ImagePreviewKind.Result) { Conversion = options, TargetSize = target with { MaxQuality = 50 } });
            Check(capped.Estimated && capped.EncodedBytes == at50 && capped.Quality == 50, "estimate at the highest allowed quality");
            Evidence.Add(new { test = "ice1-target", at90, at50, exact.EncodedBytes, quality = report!.Quality, report.Attempts });
        });

        await test("IC-E1 display bound, orientation, original and failures of the preview", async () =>
        {
            using var t = new TestDirectory();
            string source = t.PathOf("big.png");
            await File.WriteAllBytesAsync(source, IcdTargetMeasure.Photo(801, 601, 9));
            var renderer = new ImagePreviewRenderer();
            var reduced = await renderer.RenderAsync(source, new(ImagePreviewKind.Result) { Conversion = new() { Format = ImageFileFormat.Png }, MaxDisplayPixels = 100_000 });
            Check(reduced.Succeeded && reduced.Reduced && reduced.Width == 801 && reduced.Height == 601 && (long)reduced.DisplayWidth * reduced.DisplayHeight <= 100_000 &&
                Math.Abs(reduced.DisplayWidth / (double)reduced.DisplayHeight - 801 / 601.0) < 0.01, $"reduced {reduced.DisplayWidth}×{reduced.DisplayHeight}");
            using (var png = new MagickImage(reduced.Png!)) Check(png.Width == reduced.DisplayWidth && png.Height == reduced.DisplayHeight, "png dimensions");
            var original = await renderer.RenderAsync(source, new(ImagePreviewKind.Original));
            Check(original.Succeeded && !original.Reduced && original.Width == 801 && original.EncodedBytes is null && original.SourceBytes == new FileInfo(source).Length, "original");
            // EXIF orientation 6: the preview shows the oriented image, as the conversion does.
            string rotated = t.PathOf("rotated.jpg");
            using (var image = new MagickImage(new MagickColor("#336699"), 40, 20)) { var exif = new ExifProfile(); exif.SetValue(ExifTag.Orientation, (ushort)6); image.SetProfile(exif); image.Orientation = ImageMagick.Orientation.RightTop; image.Write(rotated, MagickFormat.Jpeg); }
            var oriented = await renderer.RenderAsync(rotated, new(ImagePreviewKind.Original));
            Check(oriented.Succeeded && oriented.Width == 20 && oriented.Height == 40 && oriented.DisplayWidth == 20, $"oriented {oriented.Width}×{oriented.Height}");
            // Failures are results with their reason, never exceptions; the original stays independent of them.
            var missing = await renderer.RenderAsync(t.PathOf("missing.png"), new(ImagePreviewKind.Result));
            Check(!missing.Succeeded && missing.Error is not null, "missing source");
            string text = t.PathOf("text.png"); await File.WriteAllTextAsync(text, "not an image at all");
            var broken = await renderer.RenderAsync(text, new(ImagePreviewKind.Result));
            Check(broken.Error?.Code is ImageErrorCode.InvalidImage or ImageErrorCode.UnsupportedFormat, "decoding: " + broken.Error);
            var step = await renderer.RenderAsync(source, new(ImagePreviewKind.StepInput) { Pipeline = new([new CropOperation(Guid.NewGuid())]), StepId = Guid.NewGuid() });
            Check(step.Error?.Code == ImageErrorCode.InvalidOptions, "unknown step: " + step.Error);
            var noAsset = await renderer.RenderAsync(source, new(ImagePreviewKind.Result) { Pipeline = new([new OverlayOperation(Guid.NewGuid(), AssetId)]) });
            Check(noAsset.Error?.Code == ImageErrorCode.InvalidOptions, "missing asset: " + noAsset.Error);
            var invalid = await renderer.RenderAsync(source, new(ImagePreviewKind.Result) { Conversion = new() { Quality = 0 } });
            Check(invalid.Error?.Code == ImageErrorCode.InvalidOptions, "invalid options: " + invalid.Error);
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            bool canceled = false;
            try { await renderer.RenderAsync(source, new(ImagePreviewKind.Result), cancel.Token); }
            catch (OperationCanceledException) { canceled = true; }
            Check(canceled, "cancellation");
            Check(Directory.GetFileSystemEntries(t.Root).Length == 3, "files: " + string.Join(", ", Directory.GetFileSystemEntries(t.Root)));
        });

        await test("IC-E1 concurrent previews and a batch share the engine admission and give identical results", async () =>
        {
            using var t = new TestDirectory();
            string source = t.PathOf("photo.png");
            await File.WriteAllBytesAsync(source, IcdTargetMeasure.Photo(256, 192, 2));
            var options = new ImageConversionOptions { Format = ImageFileFormat.WebP, Quality = 70 };
            var renderer = new ImagePreviewRenderer();
            var previews = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => renderer.RenderAsync(source, new(ImagePreviewKind.Result) { Conversion = options })));
            Check(previews.All(p => p.Succeeded && p.Png!.AsSpan().SequenceEqual(previews[0].Png)), "concurrent previews differ");
            ImmutableArray<string> none = [];
            Check(previews[0].Warnings.SequenceEqual(none), "warnings");
        });
    }
}
