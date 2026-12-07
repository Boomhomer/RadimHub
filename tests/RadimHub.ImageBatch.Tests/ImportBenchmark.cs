using System.Collections.Immutable;
using System.Diagnostics;
using ImageMagick;
using RadimHub.ImageProcessing;
using static Program;

/// <summary>
/// IC-B F-05: import measurement. Prism rescans the whole list on every import (existing items plus new inputs), so the
/// measured scenarios are the first import of 5000 files and the import of one more file into that list.
/// Run: <c>--icb-import-bench</c>. Timings are wall clock medians of several rounds on the local disk.
/// </summary>
internal static class ImportBenchmark
{
    private const int Count = 5000, Rounds = 3;

    internal static async Task Run(Func<string, Func<Task>, Task> test) => await test("IC-B F-05 import measurement (5000 items, then one more file)", async () =>
    {
        using var t = new TestDirectory();
        string folder = t.PathOf("many"); Directory.CreateDirectory(folder);
        string seed = t.PathOf("seed.jpg");
        using (var image = new MagickImage(new MagickColor("#3a6ea5"), 320, 240)) { image.Quality = 85; image.Write(seed, MagickFormat.Jpeg); }
        for (int i = 0; i < Count; i++) File.Copy(seed, Path.Combine(folder, $"image-{i:D5}.jpg"));
        string extra = t.PathOf("extra/new.jpg"); Directory.CreateDirectory(Path.GetDirectoryName(extra)!); File.Copy(seed, extra);
        var catalog = new ImageSourceCatalog();
        // Warm-up: JIT, Magick initialization and the file system cache of the measured files.
        Check((await catalog.ScanAsync([new(folder)])).Items.Length == Count);

        var first = new List<double>(); var plusOne = new List<double>(); var plusOneFull = new List<double>();
        var planFirst = new List<double>(); var planPlusOne = new List<double>();
        ImmutableArray<ImageSourceItem> items = [];
        for (int round = 0; round < Rounds; round++)
        {
            var watch = Stopwatch.StartNew();
            var scan = await catalog.ScanAsync([new(folder)]);
            first.Add(watch.Elapsed.TotalMilliseconds);
            Check(scan.Error is null && scan.Items.Length == Count, scan.Error?.Message ?? "count");
            items = scan.Items;

            // The same snapshot Prism builds for a second import: every listed file plus the new input.
            var snapshot = items.Select(i => new ImageBatchInput(i.Path)).Append(new ImageBatchInput(extra)).ToArray();
            watch.Restart();
            var full = await catalog.ScanAsync(snapshot);
            plusOneFull.Add(watch.Elapsed.TotalMilliseconds);
            Check(full.Error is null && full.Items.Length == Count + 1, full.Error?.Message ?? "count");
            // As Prism does since IC-B: the listed items are passed as known, unchanged files keep their inspection.
            watch.Restart();
            var next = await catalog.ScanAsync(snapshot, known: items);
            plusOne.Add(watch.Elapsed.TotalMilliseconds);
            Check(next.Error is null && next.Items.Length == Count + 1, next.Error?.Message ?? "count");
            Check(next.Items.Select(i => (i.Path, i.Image)).SequenceEqual(full.Items.Select(i => (i.Path, i.Image))), "Reused inspection differs");

            watch.Restart();
            using (BatchPlan.Create(new ImageBatchRequest([new(folder)], new ImageBatchSettings { OutputMode = BatchOutputMode.ConvertedBesideSource }), CancellationToken.None)) { }
            planFirst.Add(watch.Elapsed.TotalMilliseconds);
            watch.Restart();
            using (BatchPlan.Create(new ImageBatchRequest(snapshot, new ImageBatchSettings { OutputMode = BatchOutputMode.ConvertedBesideSource }), CancellationToken.None)) { }
            planPlusOne.Add(watch.Elapsed.TotalMilliseconds);
        }
        static double Median(List<double> values) { values.Sort(); return Math.Round(values[values.Count / 2], 1); }
        var result = new
        {
            test = "icb-f05-import", items = Count, rounds = Rounds,
            firstImportMs = Median(first), importOneMoreMs = Median(plusOne), importOneMoreFullInspectionMs = Median(plusOneFull),
            planOnlyFirstMs = Median(planFirst), planOnlyOneMoreMs = Median(planPlusOne),
            processors = Environment.ProcessorCount
        };
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(result));
        Evidence.Add(result);
    });
}
