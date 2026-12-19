using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using RadimHub.Archivist;

internal static partial class Program
{
    /// <summary>AR-03F: 10,000 records made from the typical fixture and two gigabytes of media. Medians of five runs.</summary>
    private static void Bench(string work)
    {
        File.WriteAllBytes(Path.Combine(work, "edge-cases.export.json"), LegacyExport.Prepare(ImportPlan.Create(Fixture("edge-cases.json")).Catalog).Bytes);
        string file = Path.Combine(work, "v10000.json");
        if (!File.Exists(file)) { Console.WriteLine("First: node migration/archivist/tools/fixtures.js volume 10000 " + file); return; }
        byte[] source = CatalogFolder.ReadSource(file);
        Console.WriteLine($"document {source.Length / 1048576.0:F1} MiB, {Environment.ProcessorCount} threads, {RuntimeInformation.FrameworkDescription}");
        byte[] native = [];
        ImportPlan plan = null!;
        NativeCatalog catalog = null!;
        JsonNode raw = null!;
        long memory = GC.GetTotalMemory(true);
        Time("plain JsonNode.Parse and touch (AR-02 operation)", () => { raw = JsonNode.Parse(source)!; _ = raw["postcards"]!.AsArray().Count(r => r!["title"] is null); });
        Time("strict parse: names, surrogates, depth", () => StrictJson.Parse(source));
        Time("plain write to a file with flush (AR-02 operation)", () => Flush(Path.Combine(work, "plain.json"), StrictJson.Write(raw)));
        raw = null!;
        Time("analysis with the lossless proof", () => plan = ImportPlan.Create(source));
        Time("native load with validation", () => catalog = NativeCatalog.Load(plan.CatalogBytes));
        Time("native round trip: load, edit of one record, serialization", () => { var c = NativeCatalog.Load(plan.CatalogBytes); c.Items.First().Set("title", "x"); native = c.ToBytes(); });
        Time("native serialization only", () => native = catalog.ToBytes());
        int run = 0;
        Time("apply: three files, flush, verification, rename, second verification", () => { string target = Path.Combine(work, "bench-" + run++); CatalogFolder.Apply(file, plan, plan.Id, target); Directory.Delete(target, true); });
        Time("legacy export with the model of losses", () => LegacyExport.Prepare(catalog));
        File.Delete(Path.Combine(work, "plain.json"));
        plan = null!; native = [];
        Console.WriteLine($"managed memory of the open catalogue {(GC.GetTotalMemory(true) - memory) / 1048576.0:F0} MiB, peak working set {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576} MiB");
        GC.KeepAlive(catalog);
        GC.KeepAlive(native);

        string media = Path.Combine(work, "bench-media");
        Directory.CreateDirectory(media);
        byte[] bytes = Image("jpg", 7, 4 << 20);
        for (int i = 0; i < 250; i++)
        {
            BitConverter.TryWriteBytes(bytes.AsSpan(100), i);
            File.WriteAllBytes(Path.Combine(media, $"{i:D4}.jpg"), bytes);
        }
        using (var big = new FileStream(Path.Combine(media, "big.jpg"), FileMode.Create)) for (int i = 0; i < 256; i++) big.Write(bytes);
        GC.Collect();
        long allocated = GC.GetTotalAllocatedBytes(true);
        var watch = Stopwatch.StartNew();
        var inventory = DiskInventory.Scan(media);
        Console.WriteLine($"media inventory: {inventory.Files.Count} files, {inventory.Files.Sum(f => f.Length) / 1048576} MiB, {watch.Elapsed.TotalSeconds:F2} s (warm cache), allocated {(GC.GetTotalAllocatedBytes(true) - allocated) / 1048576.0:F1} MiB in total");
        Directory.Delete(media, true);

        static void Flush(string path, byte[] content) { using var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.WriteThrough); output.Write(content); output.Flush(true); }
        static void Time(string name, Action action)
        {
            action();
            var runs = new double[5];
            for (int i = 0; i < runs.Length; i++) { GC.Collect(); long start = Stopwatch.GetTimestamp(); action(); runs[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds; }
            Array.Sort(runs);
            Console.WriteLine($"{name}: {runs[2]:F0} ms (max {runs[4]:F0})");
        }
    }
}
