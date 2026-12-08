using ImageMagick;
using RadimHub.ImageProcessing;
using static Program;

/// <summary>
/// IC-D7: regression tests of the findings of the independent review of IC-D in the engine – target compression with a
/// non-monotonic encoder (P3-01), attempts over the output limit (P3-02) and the decoded size of graphic assets (P2-02).
/// </summary>
internal static class IcdReviewTests
{
    private static readonly ImageConversionOptions Jpeg = new() { Format = ImageFileFormat.Jpeg, Quality = 90 };

    private static async Task<(ImageConversionResult Result, byte[] Output)> Run(ImageProcessor processor, byte[] source, ImageConversionOptions options,
        ImageTargetSize? target, ImageEditPipeline? pipeline = null, CancellationToken token = default)
    {
        using var input = new MemoryStream(source, writable: false);
        using var output = new MemoryStream();
        var result = await processor.ConvertAsync(input, output, options, pipeline, target, token);
        return (result, output.ToArray());
    }

    private static async Task<long> SizeAt(byte[] source, ImageConversionOptions options, int quality)
    {
        var (result, output) = await Run(new ImageProcessor(), source, options with { Quality = quality }, null);
        Check(result.Succeeded, "" + result.Error);
        return output.LongLength;
    }

    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        var photo = IcdTargetMeasure.Noise(400, 300, 11);

        await test("IC-D7 P3-02: an attempt over the output limit counts as too large; a lower quality is still tried and saved", async () =>
        {
            long at90 = await SizeAt(photo, Jpeg, 90), at60 = await SizeAt(photo, Jpeg, 60), at50 = await SizeAt(photo, Jpeg, 50);
            Check(at90 > at60 && at60 > at50, "sizes not ordered");
            // The output limit lies between the sizes at 60 and 90: the start quality cannot even be encoded within it.
            var limits = new ImageProcessingLimits { MaxOutputBytes = (at60 + at90) / 2 };
            var tried = new List<int>();
            var processor = new ImageProcessor(limits) { TargetAttemptForTest = (q, _) => tried.Add(q) };
            var (result, output) = await Run(processor, photo, Jpeg, new ImageTargetSize { MaxBytes = at50 });
            var report = result.Image?.TargetSize;
            Check(result.Succeeded && report is { Met: true } && report.Quality >= 50 && output.LongLength <= at50 && output.LongLength == report.Bytes,
                $"met target after an over-limit attempt: {result.Error} {report}");
            Check(tried[0] == 90 && tried.Count == report!.Attempts, "attempts: " + string.Join(",", tried));

            // Both policies when nothing fits: the smallest real result is saved, or nothing at all; never an over-limit one.
            long at40 = await SizeAt(photo, Jpeg, 40);
            var unreachable = new ImageTargetSize { MaxBytes = at40 / 2 };
            var (saved, bytes) = await Run(new ImageProcessor(limits), photo, Jpeg, unreachable);
            Check(saved.Succeeded && saved.Image!.TargetSize is { Met: false } s && s.Bytes == bytes.LongLength && bytes.LongLength <= limits.MaxOutputBytes &&
                s.Quality == 40, $"save best: {saved.Error} {saved.Image?.TargetSize}");
            var (failed, nothing) = await Run(new ImageProcessor(limits), photo, Jpeg, unreachable with { Policy = TargetSizePolicy.Fail });
            Check(failed.Error?.Code == ImageErrorCode.TargetSizeNotMet && nothing.Length == 0, "fail policy: " + failed.Error);

            // Every attempt over the limit: nothing can be saved under either policy; the error names the limit.
            var tight = new ImageProcessingLimits { MaxOutputBytes = at40 - 1 };
            foreach (var policy in new[] { TargetSizePolicy.SaveBestWithWarning, TargetSizePolicy.Fail })
            {
                var (none, empty) = await Run(new ImageProcessor(tight), photo, Jpeg, new ImageTargetSize { MaxBytes = tight.MaxOutputBytes, Policy = policy });
                Check(none.Error?.Code == ImageErrorCode.ResourceLimit && empty.Length == 0 && none.Error!.Message.Contains("velikostní limit výstupu", StringComparison.Ordinal),
                    $"{policy}: {none.Error}");
            }

            // With downscaling the over-limit minimum still gives an estimate and a fitting smaller result.
            var (scaled, scaledBytes) = await Run(new ImageProcessor(tight), photo, Jpeg,
                new ImageTargetSize { MaxBytes = at40 / 3, AllowDownscale = true, MinScalePercent = 20 });
            Check(scaled.Succeeded && scaled.Image!.TargetSize is { Met: true, Downscaled: true } && scaledBytes.LongLength <= at40 / 3,
                $"downscale after over-limit attempts: {scaled.Error} {scaled.Image?.TargetSize}");
            Evidence.Add(new { test = "icd7-p3-02", at90, at60, at50, limit = limits.MaxOutputBytes, chosen = report!.Quality, attempts = string.Join(",", tried) });
        });

        await test("IC-D7 P3-01: a minimum just over the limit tries the qualities above it; a smaller one of them is saved", async () =>
        {
            // A real inversion of lossy WebP on a graphic: a quality q whose next or second next quality is smaller.
            var graphic = IcdTargetMeasure.Graphic(640, 480);
            var webp = new ImageConversionOptions { Format = ImageFileFormat.WebP, Quality = 90 };
            var size = new Dictionary<int, long>();
            for (int q = 20; q <= 90; q++) size[q] = await SizeAt(graphic, webp, q);
            var found = Enumerable.Range(20, 60)
                .SelectMany(q => ImageTargetSize.Supplement(q, 90).Take(2).Select(next => (Min: q, Next: next)))
                .FirstOrDefault(p => size[p.Next] < size[p.Min] && size[p.Min] <= size[p.Next] * (1 + ImageTargetSize.SupplementBand));
            Check(found != default, "no inversion found: " + string.Join(",", size.Values));
            var tried = new List<int>();
            var processor = new ImageProcessor { TargetAttemptForTest = (q, _) => tried.Add(q) };
            var target = new ImageTargetSize { MaxBytes = size[found.Next], MinQuality = found.Min };
            var (result, output) = await Run(processor, graphic, webp, target);
            var report = result.Image?.TargetSize;
            Check(result.Succeeded && report is { Met: true } && report.Quality > found.Min && output.LongLength <= target.MaxBytes &&
                output.LongLength == size[report.Quality], $"inversion {found}: {result.Error} {report}; tried {string.Join(",", tried)}");
            Check(tried.Count <= 12 && tried.Distinct().Count() == tried.Count, "attempts: " + string.Join(",", tried));
            // Deterministic: the same input and settings give the same bytes.
            var (again, second) = await Run(new ImageProcessor(), graphic, webp, target);
            Check(second.AsSpan().SequenceEqual(output) && again.Image!.TargetSize == report, "not deterministic");

            // A minimum far over the limit tries nothing more than before: start and minimum only.
            tried.Clear();
            var (far, _) = await Run(processor, graphic, webp, new ImageTargetSize { MaxBytes = size[found.Min] / 2, MinQuality = found.Min });
            Check(far.Image?.TargetSize is { Met: false } && tried.Count == 2, "far over: " + string.Join(",", tried));
            Evidence.Add(new { test = "icd7-p3-01", found.Min, found.Next, sizeMin = size[found.Min], sizeNext = size[found.Next], chosen = report!.Quality, attempts = string.Join(",", tried) });
        });
    }
}
