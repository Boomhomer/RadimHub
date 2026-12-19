using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using RadimHub.Archivist;

internal static partial class Program
{
    /// <summary>
    /// AR-05A-FIX RV-05: one save divided into its steps. One process per volume, because the peak of a process never falls.
    /// Medians of seven runs after one run for warming up; "allocated" is everything the step asked for, not what it kept.
    /// </summary>
    private static void SaveProfile(string work, string export)
    {
        _root = Path.Combine(Path.GetFullPath(work), "profile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        try
        {
            var store = Store();
            var plan = ImportPlan.Create(CatalogFolder.ReadSource(export));
            store.Import(export, plan, plan.Id, "Katalog");
            plan = null!;
            string folder = At("modul", "catalogs", "Katalog");
            var open = store.Open("Katalog");
            Console.WriteLine($"{open.Catalog.Records.Count} records, " + string.Join(", ", Directory.GetFiles(folder, "*.json").Select(f => $"{Path.GetFileName(f)} {new FileInfo(f).Length / 1048576.0:F1} MiB")));
            var files = Directory.GetFiles(folder, "*.json").ToDictionary(f => Path.GetFileName(f), File.ReadAllBytes, StringComparer.Ordinal);
            byte[] bytes = files["catalog.json"], report = files["import-report.json"], source = files["source.json"];
            var catalog = NativeCatalog.Load(bytes);
            JsonNode node = null!;
            string sourceSha = StrictJson.Sha256(source);
            Step("read three files", () => _ = Directory.GetFiles(folder, "*.json").Select(File.ReadAllBytes).ToArray());
            Step("SHA-256 of three files", () => { foreach (var f in files.Values) StrictJson.Sha256(f); });
            Step("parse catalog.json strictly", () => node = StrictJson.Parse(bytes, NativeCatalog.MaxDepth));
            Step("validate and materialise", () => { node = StrictJson.Parse(bytes, NativeCatalog.MaxDepth); }, () => NativeCatalog.Load(bytes), minus: true);
            Step("check the report", () => ImportPlan.ReportedCatalog(report, sourceSha));
            Step("private copy (deep clone)", () => catalog.Root.DeepClone());
            Step("serialise", () => catalog.ToBytes());
            Step("evidence", () => OpenCatalog.EvidenceOf(catalog));
            Step("check of the folder content", () => CatalogFolder.Check(files));
            Step("search index", () => _ = new CatalogSearch(catalog));
            (node, catalog, files, bytes, report, source) = (null!, null!, null!, null!, null!, null!);
            Settle();
            long before = Process.GetCurrentProcess().PeakWorkingSet64, live = GC.GetTotalMemory(true), working = Environment.WorkingSet;
            int turn = 0;
            Peak = 0;
            using (var stop = new CancellationTokenSource())
            {
                var watch = new Thread(() => { while (!stop.IsCancellationRequested) { Peak = Math.Max(Peak, Process.GetCurrentProcess().PrivateMemorySize64); Thread.Sleep(5); } });
                watch.Start();
                Step("WHOLE SAVE (Commit)", () => open = store.Commit(open, c => c.Items.First().Set("notes", "změna " + turn++)));
                stop.Cancel(); watch.Join();
                // The same save seen from its own steps.
                var stages = new Dictionary<string, List<double>>(StringComparer.Ordinal);
                for (int i = 0; i < 7; i++)
                {
                    long last = Stopwatch.GetTimestamp();
                    void Mark(string name) { if (!stages.TryGetValue(name, out var list)) stages[name] = list = []; list.Add(Stopwatch.GetElapsedTime(last).TotalMilliseconds); last = Stopwatch.GetTimestamp(); }
                    GC.Collect(); last = Stopwatch.GetTimestamp();
                    open = Store(new(Step: (step, _) => Mark("until " + step))).Commit(open, c => { Mark("until the change (read, hash, parse, validate)"); c.Items.First().Set("notes", "změna " + turn++); });
                    Mark("after saved (verify)");
                }
                foreach (var (name, times) in stages) { times.Sort(); Console.WriteLine($"    {name,-48} {times[times.Count / 2],6:F0} ms"); }
            }
            Console.WriteLine($"managed after opening {live / 1048576} MiB, working set {working / 1048576} MiB; during the saves: private bytes up to {Peak / 1048576} MiB, peak working set {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576} MiB (before them {before / 1048576})");
            GC.KeepAlive(open);
        }
        finally { Remove(_root); }

        static void Settle() { for (int i = 0; i < 3; i++) { GC.Collect(2, GCCollectionMode.Aggressive, true, true); GC.WaitForPendingFinalizers(); } }
        static (double, double) Measure(Action action)
        {
            action();
            var runs = new double[7];
            double allocated = 0;
            for (int i = 0; i < runs.Length; i++)
            {
                GC.Collect();
                long bytes = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                action();
                runs[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                allocated = (GC.GetAllocatedBytesForCurrentThread() - bytes) / 1048576.0;
            }
            Array.Sort(runs);
            return (runs[3], allocated);
        }
        static void Step(string name, Action action, Action? whole = null, bool minus = false)
        {
            var (time, allocated) = Measure(action);
            if (minus) { var (t, a) = Measure(whole!); (time, allocated) = (t - time, a - allocated); }
            Console.WriteLine($"  {name,-34} {time,7:F0} ms  {allocated,7:F0} MiB allocated");
        }
    }
    private static long Peak;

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
