using ImageMagick;
using RadimHub.ImageProcessing;
using static Program;

/// <summary>IC-D D4: compression to a target file size (RH-024) in the engine, the batch and the CSV report.</summary>
internal static class IcdTargetSizeTests
{
    private static readonly ImageConversionOptions Jpeg = new() { Format = ImageFileFormat.Jpeg, Quality = 90 };

    private static byte[] Noise(int width, int height, int seed)
    {
        using var image = new MagickImage(MagickColors.Black, (uint)width, (uint)height);
        var random = new Random(seed);
        using (var pixels = image.GetPixels())
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels.SetPixel(x, y, [(byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)]);
        return IcdOverlayTests.Encode(image, MagickFormat.Png);
    }

    private static async Task<(ImageConversionResult Result, byte[] Output)> Run(ImageProcessor processor, byte[] source, ImageConversionOptions options,
        ImageTargetSize? target, ImageEditPipeline? pipeline = null, CancellationToken token = default)
    {
        using var input = new MemoryStream(source, writable: false);
        using var output = new MemoryStream();
        var result = await processor.ConvertAsync(input, output, options, pipeline, target, token);
        return (result, output.ToArray());
    }

    private static async Task<long> SizeAt(byte[] source, ImageConversionOptions options, int quality, ImageEditPipeline? pipeline = null)
    {
        var (result, output) = await Run(new ImageProcessor(), source, options with { Quality = quality }, null, pipeline);
        Check(result.Succeeded, "" + result.Error);
        return output.LongLength;
    }

    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        var photo = Noise(400, 300, 11);

        await test("IC-D D4: validation – lossy formats only, limits of size, quality, scale and policy", async () =>
        {
            var processor = new ImageProcessor();
            var valid = new ImageTargetSize { MaxBytes = 50_000 };
            foreach (var options in new ImageConversionOptions[]
            {
                new() { Format = ImageFileFormat.Png }, new() { Format = ImageFileFormat.Tiff }, new() { Format = ImageFileFormat.Bmp },
                new() { Format = ImageFileFormat.WebP, WebPLossless = true },
            })
            {
                var (result, output) = await Run(processor, photo, options, valid);
                Check(result.Error?.Code == ImageErrorCode.InvalidOptions && output.Length == 0, $"{options.Format} accepted: {result.Error}");
            }
            Check(ImageTargetSize.Supports(Jpeg) && ImageTargetSize.Supports(new() { Format = ImageFileFormat.Avif }) &&
                ImageTargetSize.Supports(new() { Format = ImageFileFormat.WebP }), "lossy formats not supported");
            var limits = new ImageProcessingLimits();
            foreach (var invalid in new[]
            {
                valid with { MaxBytes = ImageTargetSize.MinimumBytes - 1 }, valid with { MaxBytes = limits.MaxOutputBytes + 1 },
                valid with { MinQuality = 0 }, valid with { MaxQuality = 101 }, valid with { MinQuality = 95 },
                valid with { MaxQuality = 30, MinQuality = 40 }, valid with { MinScalePercent = 0 }, valid with { MinScalePercent = 101 },
                valid with { Policy = (TargetSizePolicy)7 },
            })
            {
                var (result, output) = await Run(processor, photo, Jpeg, invalid);
                Check(result.Error?.Code == ImageErrorCode.InvalidOptions && output.Length == 0, $"invalid {invalid} accepted: {result.Error}");
            }
            // Exact boundaries are accepted.
            var (low, _) = await Run(processor, photo, Jpeg, valid with { MaxBytes = ImageTargetSize.MinimumBytes, MinQuality = 90 });
            Check(low.Error?.Code != ImageErrorCode.InvalidOptions, "minimum size refused");
        });

        await test("IC-D D4: a met target at the start quality equals the plain conversion; the limit is inclusive", async () =>
        {
            long plain = await SizeAt(photo, Jpeg, 90);
            foreach (long limit in new[] { plain, plain + 1, plain * 10 })
            {
                var (result, output) = await Run(new ImageProcessor(), photo, Jpeg, new ImageTargetSize { MaxBytes = limit });
                var report = result.Image?.TargetSize;
                Check(result.Succeeded && report is { Met: true, Quality: 90, Attempts: 1, Scale: 1, Downscaled: false }, $"limit {limit}: {report}");
                Check(output.LongLength == plain && report!.Bytes == plain && result.Image!.BytesWritten == plain, "size differs from the plain conversion");
                Check(result.Image!.Warnings.Length == 0, "warnings: " + string.Join(" | ", result.Image.Warnings));
            }
        });

        await test("IC-D D4: binary search keeps the highest fitting quality; the next quality was tried and did not fit", async () =>
        {
            var sizes = new Dictionary<int, long>();
            for (int q = 40; q <= 90; q++) sizes[q] = await SizeAt(photo, Jpeg, q);
            var rows = new List<object>();
            foreach (int wanted in new[] { 41, 55, 70, 89 })
            {
                long limit = sizes[wanted];
                var tried = new List<int>();
                var processor = new ImageProcessor { TargetAttemptForTest = (q, _) => tried.Add(q) };
                var (result, output) = await Run(processor, photo, Jpeg, new ImageTargetSize { MaxBytes = limit, MinQuality = 40 });
                var report = result.Image?.TargetSize;
                Check(result.Succeeded && report is { Met: true } && output.LongLength <= limit && output.LongLength == report.Bytes, $"limit {limit}: {report}");
                Check(output.LongLength == sizes[report!.Quality], "saved bytes are not the encoding at the reported quality");
                Check(report.Quality >= wanted, $"quality {report.Quality} below {wanted}, which fits");
                Check(report.Quality == 90 || (tried.Contains(report.Quality + 1) && sizes[report.Quality + 1] > limit), "next quality not refuted");
                Check(tried.Count == report.Attempts && tried.Count <= 9 && tried.Distinct().Count() == tried.Count, "attempts: " + string.Join(",", tried));
                rows.Add(new { limit, wanted, chosen = report.Quality, attempts = string.Join(",", tried) });
            }
            // The same input and settings give the same bytes.
            var target = new ImageTargetSize { MaxBytes = sizes[63] };
            var (a, first) = await Run(new ImageProcessor(), photo, Jpeg, target);
            var (b, second) = await Run(new ImageProcessor(), photo, Jpeg, target);
            Check(first.AsSpan().SequenceEqual(second) && a.Image!.TargetSize == b.Image!.TargetSize, "not deterministic");
            Evidence.Add(new { test = "icd-d4-search", rows });
        });

        await test("IC-D D4: an unreachable target – best result with a warning, or failure with nothing written", async () =>
        {
            long atMinimum = await SizeAt(photo, Jpeg, 40);
            var target = new ImageTargetSize { MaxBytes = atMinimum / 2, MinQuality = 40 };
            var (saved, output) = await Run(new ImageProcessor(), photo, Jpeg, target);
            var report = saved.Image?.TargetSize;
            Check(saved.Succeeded && report is { Met: false, Downscaled: false } && report.Bytes == output.LongLength, $"save best: {saved.Error} {report}");
            Check(output.LongLength <= atMinimum && report!.Quality <= 90, "not the smallest result");
            Check(saved.Image!.Warnings.Any(w => w.Contains("nebyla dosažena", StringComparison.Ordinal) && w.Contains("Uložen nejmenší", StringComparison.Ordinal)),
                "missing warning: " + string.Join(" | ", saved.Image.Warnings));
            var (failed, nothing) = await Run(new ImageProcessor(), photo, Jpeg, target with { Policy = TargetSizePolicy.Fail });
            Check(failed.Error?.Code == ImageErrorCode.TargetSizeNotMet && nothing.Length == 0 && failed.Image is null, "fail policy: " + failed.Error);
            Check(failed.Error!.Message.Contains("nebyl uložen", StringComparison.Ordinal), failed.Error.Message);
        });

        await test("IC-D D4: fallback downscale – off by default, keeps the ratio, never below the minimum scale, bounded attempts", async () =>
        {
            long atMinimum = await SizeAt(photo, Jpeg, 40);
            var target = new ImageTargetSize { MaxBytes = atMinimum * 45 / 100, MinQuality = 40 };
            var (plain, _) = await Run(new ImageProcessor(), photo, Jpeg, target);
            Check(plain.Image?.TargetSize is { Met: false, Downscaled: false }, "downscaled without permission");

            var (scaled, output) = await Run(new ImageProcessor(), photo, Jpeg, target with { AllowDownscale = true, MinScalePercent = 30 });
            var report = scaled.Image?.TargetSize;
            Check(scaled.Succeeded && report is { Met: true, Downscaled: true } && output.LongLength <= target.MaxBytes, $"downscale: {scaled.Error} {report}");
            Check(report!.Scale >= 0.3 && Math.Abs(report.Width / (double)report.Height - 4 / 3.0) < 0.02, $"ratio or scale: {report}");
            using (var decoded = new MagickImage(output))
                Check(decoded.Width == report.Width && decoded.Height == report.Height && scaled.Image!.Width == report.Width, "dimensions differ");
            Check(scaled.Image!.Warnings.Any(w => w.Contains($"na {report.Width} × {report.Height} px", StringComparison.Ordinal)), "missing downscale note");

            // A high minimum scale stops the reduction; the saved result is never smaller than allowed.
            var (bounded, _) = await Run(new ImageProcessor(), photo, Jpeg, target with { AllowDownscale = true, MinScalePercent = 95 });
            Check(bounded.Image?.TargetSize is { Met: false } b && b.Scale >= 0.95, "minimum scale: " + bounded.Image?.TargetSize);

            // An impossible target ends within the attempt bound.
            var tried = new List<(int, double)>();
            var processor = new ImageProcessor { TargetAttemptForTest = (q, s) => tried.Add((q, s)) };
            var (capped, _) = await Run(processor, photo, Jpeg, new ImageTargetSize { MaxBytes = 1000, MinQuality = 1, AllowDownscale = true, MinScalePercent = 1 });
            Check(capped.Image?.TargetSize is { } c && c.Attempts == tried.Count && tried.Count <= ImageTargetSize.MaxAttempts, $"attempts {tried.Count}");
            Check(tried.Select(t => t.Item2).Zip(tried.Skip(1).Select(t => t.Item2)).All(p => p.Second <= p.First), "scale grew");
            Evidence.Add(new { test = "icd-d4-downscale", scale = report.Scale, report.Width, report.Height, report.Attempts, cappedAttempts = tried.Count });
        });

        await test("IC-D D4: lossy WebP and AVIF; the edits run once and attempts start from the finished image", async () =>
        {
            foreach (var options in new ImageConversionOptions[] { new() { Format = ImageFileFormat.WebP, Quality = 90 }, new() { Format = ImageFileFormat.Avif, Quality = 80 } })
            {
                long minimum = await SizeAt(photo, options, 40), start = await SizeAt(photo, options, options.Quality);
                long limit = (minimum + start) / 2;
                var (result, output) = await Run(new ImageProcessor(), photo, options, new ImageTargetSize { MaxBytes = limit });
                Check(result.Succeeded && result.Image!.TargetSize is { Met: true } r && output.LongLength <= limit && r.Quality < options.Quality,
                    $"{options.Format}: {result.Error} {result.Image?.TargetSize}");
            }
            var pipeline = new ImageEditPipeline([new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.Width, Width = 200 })]);
            long full = await SizeAt(photo, Jpeg, 90, pipeline);
            var (edited, bytes) = await Run(new ImageProcessor(), photo, Jpeg, new ImageTargetSize { MaxBytes = full * 7 / 10 }, pipeline);
            var report = edited.Image!.TargetSize!;
            Check(edited.Succeeded && report.Met && report.Width == 200, $"pipeline: {report}");
            var (plain, reference) = await Run(new ImageProcessor(), photo, Jpeg with { Quality = report.Quality }, null, pipeline);
            Check(plain.Succeeded && bytes.AsSpan().SequenceEqual(reference), "the result differs from the edited image encoded at the chosen quality");
        });

        await test("IC-D D4: cancellation before and during the search writes nothing", async () =>
        {
            var target = new ImageTargetSize { MaxBytes = 2000, AllowDownscale = true, MinScalePercent = 10 };
            bool cancelled = false;
            try { await Run(new ImageProcessor(), photo, Jpeg, target, token: new CancellationToken(true)); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "pre-cancelled conversion completed");
            using var cts = new CancellationTokenSource();
            int attempts = 0;
            var processor = new ImageProcessor { TargetAttemptForTest = (_, _) => { if (++attempts == 3) cts.Cancel(); } };
            cancelled = false;
            try { await Run(processor, photo, Jpeg, target, token: cts.Token); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled && attempts == 3, $"cancel during search: {cancelled} after {attempts}");
        });

        await test("IC-D D4: batch – met and unmet items, fail policy publishes nothing for the item, CSV columns", async () =>
        {
            using var t = new TestDirectory();
            Directory.CreateDirectory(t.PathOf("in"));
            File.WriteAllBytes(t.PathOf("in/small.png"), Noise(60, 40, 1));
            File.WriteAllBytes(t.PathOf("in/large.png"), Noise(500, 400, 2));
            long smallSize = await SizeAt(Noise(60, 40, 1), Jpeg, 90);
            long largeMinimum = await SizeAt(Noise(500, 400, 2), Jpeg, 40);
            Check(largeMinimum > smallSize * 2, "test images too close");
            var target = new ImageTargetSize { MaxBytes = smallSize + 100 };
            var inputs = new List<ImageBatchInput> { new(t.PathOf("in/small.png")), new(t.PathOf("in/large.png")) };
            var settings = new ImageBatchSettings { OutputDirectory = t.PathOf("best"), Conversion = Jpeg, TargetSize = target, Workers = 2 };
            var best = await new ImageBatchEngine().RunAsync(t.Request(inputs, settings));
            Check(best.Error is null && best.Items.All(i => i.State == BatchItemState.Completed), "save best batch: " + best.Error);
            var small = best.Items.Single(i => i.SourcePath.EndsWith("small.png", StringComparison.Ordinal));
            var large = best.Items.Single(i => i.SourcePath.EndsWith("large.png", StringComparison.Ordinal));
            Check(small.Image!.TargetSize is { Met: true } && large.Image!.TargetSize is { Met: false } && large.Image.Warnings.Length > 0, "reports");
            Check(new FileInfo(large.Image!.OutputPath!).Length == large.Image.TargetSize!.Bytes, "published size differs");

            var failed = await new ImageBatchEngine().RunAsync(t.Request(inputs,
                settings with { OutputDirectory = t.PathOf("fail"), TargetSize = target with { Policy = TargetSizePolicy.Fail } }));
            var failedLarge = failed.Items.Single(i => i.SourcePath.EndsWith("large.png", StringComparison.Ordinal));
            Check(failedLarge.State == BatchItemState.Failed && failedLarge.Error?.Code == ImageErrorCode.TargetSizeNotMet, "fail item: " + failedLarge.Error);
            Check(File.Exists(t.PathOf("fail/small.jpg")) && !File.Exists(t.PathOf("fail/large.jpg")), "fail policy published the item");

            var rows = best.Items.Select(i => new ImageBatchCsvRow(new ImageSourceItem(i.SourcePath, t.PathOf("in"), new FileInfo(i.SourcePath).Length, null, null), i, settings));
            var csv = await new ImageBatchCsvExporter().SaveAsync(t.PathOf("report.csv"), rows);
            Check(csv.Succeeded, "csv: " + csv.Error);
            var lines = File.ReadAllLines(csv.OutputPath!);
            string[] Cells(string line) => line.Trim('﻿')[1..^1].Split("\";\"");
            var header = Cells(lines[0]);
            Check(header[^5..].SequenceEqual(["Cílová velikost B", "Cíl splněn", "Kvalita výsledku", "Pokusy komprese", "Měřítko komprese"]) && header[34] == "Úpravy",
                "header: " + lines[0]);
            var largeRow = lines.Skip(1).Select(Cells).Single(c => c[0] == "large.png");
            Check(largeRow.Length == header.Length && largeRow[^5] == target.MaxBytes.ToString() && largeRow[^4] == "False" &&
                largeRow[^2] == large.Image.TargetSize.Attempts.ToString() && largeRow[^1] == "1", "row: " + string.Join(";", largeRow));
            t.CleanTemps();
        });
    }
}
