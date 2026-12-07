using System.Diagnostics;
using ImageMagick;
using RadimHub.ImageProcessing;

// IC-B F-05: the same public-API measurement for the engine before and after IC-B. 5000 JPEG 320x240 files on the local
// disk; first import of the folder and the Prism-style rescan (every listed file + one new file). Median of 3 rounds.
const int Count = 5000, Rounds = 3;
string root = Directory.CreateTempSubdirectory("RadimHub-F05-").FullName;
try
{
    string folder = Path.Combine(root, "many"); Directory.CreateDirectory(folder);
    string seed = Path.Combine(root, "seed.jpg");
    using (var image = new MagickImage(new MagickColor("#3a6ea5"), 320, 240)) { image.Quality = 85; image.Write(seed, MagickFormat.Jpeg); }
    for (int i = 0; i < Count; i++) File.Copy(seed, Path.Combine(folder, $"image-{i:D5}.jpg"));
    string extra = Path.Combine(root, "extra", "new.jpg"); Directory.CreateDirectory(Path.GetDirectoryName(extra)!); File.Copy(seed, extra);
    var catalog = new ImageSourceCatalog();
    if ((await catalog.ScanAsync([new(folder)])).Items.Length != Count) throw new InvalidOperationException("warm-up");
    var first = new List<double>(); var more = new List<double>();
    for (int round = 0; round < Rounds; round++)
    {
        var watch = Stopwatch.StartNew();
        var scan = await catalog.ScanAsync([new(folder)]);
        first.Add(watch.Elapsed.TotalMilliseconds);
        var snapshot = scan.Items.Select(i => new ImageBatchInput(i.Path)).Append(new ImageBatchInput(extra)).ToArray();
        watch.Restart();
#if KNOWN
        var next = await catalog.ScanAsync(snapshot, known: scan.Items);
#else
        var next = await catalog.ScanAsync(snapshot);
#endif
        more.Add(watch.Elapsed.TotalMilliseconds);
        if (scan.Error is not null || next.Error is not null || next.Items.Length != Count + 1) throw new InvalidOperationException("scan");
    }
    static double Median(List<double> v) { v.Sort(); return Math.Round(v[v.Count / 2]); }
    Console.WriteLine($"firstImportMs={Median(first)} importOneMoreMs={Median(more)} rounds={string.Join(",", first.Select(x => Math.Round(x)))} / {string.Join(",", more.Select(x => Math.Round(x)))}");
}
finally { Directory.Delete(root, true); }
