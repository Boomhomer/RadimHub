using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using RadimHub.Archivist;

/// <summary>
/// AR-07B, B-08: how long the backup of the media takes and what it reads. Local synthetic files only, so it says nothing about
/// a network. The bytes are counted twice: by the backup itself and by Windows for the whole process.
/// </summary>
internal static partial class Program
{
    [StructLayout(LayoutKind.Sequential)] private struct IoCounters { public ulong Reads, Writes, Others, ReadBytes, WrittenBytes, OtherBytes; }
    [DllImport("kernel32.dll")] private static extern bool GetProcessIoCounters(nint process, out IoCounters counters);

    private static void MediaBench(string work, int records, long total)
    {
        _root = Path.Combine(Path.GetFullPath(work), "vykon-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        try
        {
            int unpaired = records / 10, count = records * 2 + unpaired, size = (int)(total / count * 8 / 7); // each file is up to a quarter shorter, an eighth on average
            var noise = new byte[size + 256];
            var random = new Random(records);
            string photos = At("originaly");
            string Place(int i, string name) => Path.Combine(photos, (i / 250).ToString("000", System.Globalization.CultureInfo.InvariantCulture), name);
            void Make(string file) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); random.NextBytes(noise); File.WriteAllBytes(file, noise.AsSpan(0, size - random.Next(size / 4)).ToArray()); }
            var cards = new JsonArray();
            for (int i = 0; i < records; i++)
            {
                var card = new JsonObject { ["id"] = $"P{i + 1:000000}", ["title"] = "Pohlednice " + i, ["notes"] = "Syntetický záznam pro měření, žluťoučký kůň " + i };
                foreach (string side in (string[])["front", "back"])
                {
                    string file = Place(i, $"P{i + 1:000000}_{side}.jpg");
                    Make(file);
                    string key = side == "front" ? "Front" : "Back";
                    card[$"image{key}RelativePath"] = Path.GetRelativePath(photos, file).Replace('\\', '/');
                    card[$"image{key}FileName"] = Path.GetFileName(file);
                }
                cards.Add((JsonNode)card);
            }
            for (int i = 0; i < unpaired; i++) Make(Place(i, $"volny {i}.jpg"));
            string json = Save("in.json", Utf8(new JsonObject { ["version"] = "1.7.0", ["postcards"] = cards }.ToJsonString()));
            var plan = ImportPlan.Create(CatalogFolder.ReadSource(json));
            var store = new CatalogStore(At("modul"));
            store.Import(json, plan, plan.Id, "Měření");
            store.SetMediaFolder("Měření", photos);
            string repository = Directory.CreateDirectory(At("uloziste")).FullName, archive = ArchiveOf(At("modul"), At("katalogy", "z.rhbackup"));
            MediaRepository.Create(repository).Dispose();
            store.SetMediaBackup(new(MediaBackupMode.CatalogAndMedia, repository));
            Console.WriteLine($"{records} records, {count} files, {Directory.EnumerateFiles(photos, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) / 1048576.0:0} MiB");
            Thread.Sleep(2500); // the times of the last files leave the window of the index

            MediaBackupResult Backup(string name, bool full = false) => Measure(name, () => { var p = MediaBackup.Prepare(store, repository, archive, full); return MediaBackup.Run(store, p, p.Id, false); },
                r => $"new {r.NewObjects}, reused {r.ReusedFiles}, originals read {r.ReadFiles} ({Mib(r.SourceBytesRead)}), stored {Mib(r.BytesWritten)}");
            var first = Backup("first backup");
            Check(first.NewObjects == count && first.Snapshot.Complete, "the first backup");
            var same = Backup("no change");
            Check(same is { NewObjects: 0, ReadFiles: 0, BytesWritten: 0, SourceBytesRead: 0 }, "an unchanged backup read or wrote contents");
            Check(_lastRead < total / 20, $"an unchanged backup read {_lastRead} bytes from the disk");
            for (int i = 0; i < 10; i++) { Make(Place(i, $"P{i + 1:000000}_front.jpg")); Make(Place(i, $"nova {i}.jpg")); File.Delete(Place(i, $"volny {i}.jpg")); }
            Thread.Sleep(2500);
            Check(Backup("10 changed, 10 new, 10 deleted").NewObjects == 20, "the small change");
            for (int i = 20; i < 120; i++) File.Move(Place(i, $"volny {i}.jpg"), Place(i, $"prejmenovany {i}.jpg"));
            Check(Backup("100 renamed") is { NewObjects: 0, BytesWritten: 0, ReadFiles: 100 }, "the rename");
            Check(Backup("no change, all originals read", full: true) is { NewObjects: 0, BytesWritten: 0 } all && all.ReadFiles == count, "the complete reading");
            Check(Measure("complete check of the repository", () => MediaBackup.Verify(store, repository), r => $"objects {r.Objects}, {Mib(r.Bytes)}").Healthy, "the check");
            string target = Directory.CreateDirectory(At("obnova")).FullName;
            var restored = Measure("restore of the first snapshot", () =>
            {
                var p = MediaRestore.Prepare(store, repository, first.Snapshot.Id, new Dictionary<string, string> { [first.Snapshot.Trees.Single().Id] = target }, archive);
                return MediaRestore.Run(store, p, p.Id, false);
            }, r => $"files {r.Files}, {Mib(r.Bytes)}");
            Check(restored.Files == count && first.Snapshot.Files.AsParallel().All(f => { using var s = File.OpenRead(Path.Combine(target, f.Path)); return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(s)) == f.Sha256; }), "the restored files");
            using var process = Process.GetCurrentProcess();
            Console.WriteLine($"peak working set of the process {Mib(process.PeakWorkingSet64)}");
        }
        finally { Remove(_root); }
    }

    private static long _lastRead;
    private static string Mib(long bytes) => $"{bytes / 1048576.0:0.0} MiB";

    private static T Measure<T>(string name, Func<T> work, Func<T, string> facts)
    {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        using var process = Process.GetCurrentProcess();
        GetProcessIoCounters(process.Handle, out var before);
        long start = Environment.WorkingSet, peak = start;
        using var done = new ManualResetEventSlim();
        var sampler = new Thread(() => { while (!done.Wait(25)) peak = Math.Max(peak, Environment.WorkingSet); }) { IsBackground = true };
        sampler.Start();
        var watch = Stopwatch.StartNew();
        T result = work();
        watch.Stop();
        done.Set(); sampler.Join();
        GetProcessIoCounters(process.Handle, out var after);
        _lastRead = (long)(after.ReadBytes - before.ReadBytes);
        Console.WriteLine($"{name}: {watch.Elapsed.TotalSeconds:0.00} s; {facts(result)}; Windows: read {Mib(_lastRead)}, written {Mib((long)(after.WrittenBytes - before.WrittenBytes))}; memory {Mib(start)} -> peak {Mib(peak)}");
        return result;
    }
}
