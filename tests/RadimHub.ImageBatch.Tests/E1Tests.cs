using System.Diagnostics;
using System.Security.Cryptography;
using ImageMagick;
using ImageMagick.Drawing;
using RadimHub.ImageProcessing;
using static Program;

// Complements existing C/D stress evidence: repeated mixed-format batches in ONE
// process, sampled total and managed memory, errors, cancellation and prior outputs.
internal static class E1Tests
{
    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("E1 mixed-format sustained batches, errors, repeated cancellation and SHA-256", async () =>
        {
            using var t = new TestDirectory();
            EngineRuntime.EnsureInitialized();
            var seeds = new List<string>();
            var formats = new[] { MagickFormat.Jpeg, MagickFormat.Png, MagickFormat.WebP, MagickFormat.Avif };
            for (int i = 0; i < formats.Length; i++)
            {
                string path = t.PathOf("seeds/seed-" + i + "." + formats[i]);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var image = new MagickImage(new MagickColor(40, 80, 160), (uint)(320 * (i + 1)), (uint)(200 * (i + 1)));
                new Drawables().FillColor(MagickColors.Orange).Rectangle(20, 20, 140, 120).Draw(image);
                image.Depth = 8; image.Settings.SetDefine(MagickFormat.Heic, "speed", "8");
                image.Write(path, formats[i]); seeds.Add(path);
            }
            string sources = t.PathOf("sources"); Directory.CreateDirectory(sources);
            for (int i = 0; i < 200; i++) File.Copy(seeds[i % 4], Path.Combine(sources, $"image-{i:D4}." + formats[i % 4]));
            File.WriteAllText(Path.Combine(sources, "image-0100.bad.png"), "E1 deliberately invalid synthetic image");
            // One 24 MP image goes through the production batch path on every round.
            using (var large = new MagickImage(MagickColors.SkyBlue, 6000, 4000))
            { large.Depth = 8; large.Write(Path.Combine(sources, "large-24mp.png"), MagickFormat.Png); }
            var sourceHashes = Hashes(sources);
            var publishedHashes = new Dictionary<string, string>();
            var rounds = new List<object>();
            using var meter = new Meter(); var elapsed = Stopwatch.StartNew();
            // Warmup is measured separately; then at least two minutes and eight
            // rounds. No infinite run, no artificial sleep, no global policy change.
            int round = 0;
            do
            {
                var before = meter.Point(); using var stop = new CancellationTokenSource();
                bool cancel = round % 4 == 3;
                int maxActive = 0, maxQueued = 0;
                var progress = new InlineProgress(p =>
                {
                    maxActive = Math.Max(maxActive, p.Active); maxQueued = Math.Max(maxQueued, p.Queued);
                    if (cancel && p.Completed >= 5) stop.Cancel();
                });
                var options = new ImageBatchSettings
                {
                    OutputDirectory = t.PathOf("outputs/round-" + round), Workers = 2, QueueCapacity = 3,
                    ValidateBeforeProcessing = true,
                    Conversion = new() { Format = (ImageFileFormat)(round % 4),
                        Resize = new() { Mode = ImageResizeMode.Fit, Width = 640, Height = 480 } },
                };
                var watch = Stopwatch.StartNew();
                var result = await new ImageBatchEngine().RunAsync(new([new(sources)], options), progress, stop.Token);
                Check(result.Error is null && result.Items.Length == 202);
                Check(result.PeakActive <= 2 && result.PeakQueued <= 3 && maxActive <= 2 && maxQueued <= 3);
                Check(cancel ? result.Canceled && result.Items.Any(i => i.State == BatchItemState.Canceled)
                    : !result.Canceled && result.Items.Count(i => i.State == BatchItemState.Completed) == 201 && result.Items.Count(i => i.State == BatchItemState.Failed) == 1);
                int decoded = 0;
                foreach (var item in result.Items.Where(i => i.State == BatchItemState.Completed))
                {
                    string path = item.Image!.OutputPath!;
                    using var image = new MagickImage(path);
                    Check(image.Width <= 640 && image.Height <= 480);
                    publishedHashes.Add(path, Hash(path)); decoded++;
                }
                foreach (var pair in sourceHashes) Check(Hash(pair.Key) == pair.Value, "Source changed: " + pair.Key);
                foreach (var pair in publishedHashes) Check(Hash(pair.Key) == pair.Value, "Earlier result changed: " + pair.Key);
                t.CleanTemps();
                Check(EngineRuntime.Budget.ActiveCount == 0 && EngineRuntime.Budget.ReservedRam == 0 && EngineRuntime.Budget.ReservedDisk == 0 &&
                    !Directory.EnumerateFiles(EngineRuntime.Root, "work-*").Any() &&
                    !Directory.EnumerateFiles(Path.Combine(EngineRuntime.Root, "cache")).Any());
                rounds.Add(new { round, cancel, milliseconds = watch.Elapsed.TotalMilliseconds,
                    completed = decoded, failed = result.Items.Count(i => i.State == BatchItemState.Failed),
                    canceled = result.Items.Count(i => i.State == BatchItemState.Canceled),
                    result.PeakActive, result.PeakQueued, before, after = meter.Point(),
                    imagesPerSecond = decoded / watch.Elapsed.TotalSeconds });
                Console.WriteLine($"E1 round {round}: completed {decoded}, canceled {result.Canceled}, {watch.Elapsed.TotalSeconds:F2}s");
                round++;
            } while (round < 8 || elapsed.Elapsed < TimeSpan.FromMinutes(2));
            Evidence.Add(new { test = "E1 sustained mixed-format production batches", milliseconds = elapsed.Elapsed.TotalMilliseconds,
                rounds, meter = meter.Summary(), sourceHashes, publishedHashes, allHashesVerifiedAfterEveryRound = true,
                note = "Synthetic patches; native-only bytes cannot be isolated from CLR overhead. Private minus GC heap is a proxy, not a native allocator measurement. Not an hours-long endurance qualification." });
        });
    }
    private static string Hash(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)); }
    private static Dictionary<string, string> Hashes(string root) => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToDictionary(p => p, Hash);
    private sealed class Meter : IDisposable
    {
        private readonly Process _process = Process.GetCurrentProcess();
        private readonly object _gate = new();
        private readonly System.Threading.Timer _timer;
        private long _private, _working, _heap;
        private int _handles;
        internal Meter() { Sample(); _timer = new(_ => Sample(), null, 25, 25); }
        private void Sample()
        {
            lock (_gate)
            {
                _process.Refresh(); _private = Math.Max(_private, _process.PrivateMemorySize64);
                _working = Math.Max(_working, _process.WorkingSet64); _handles = Math.Max(_handles, _process.HandleCount);
                _heap = Math.Max(_heap, GC.GetTotalMemory(false));
            }
        }
        internal object Point()
        {
            lock (_gate)
            {
                _process.Refresh(); long heap = GC.GetTotalMemory(false);
                return new { privateBytes = _process.PrivateMemorySize64, workingSetBytes = _process.WorkingSet64,
                    managedHeapBytes = heap, managedAllocatedBytes = GC.GetTotalAllocatedBytes(), handles = _process.HandleCount,
                    nonManagedPrivateProxyBytes = Math.Max(0, _process.PrivateMemorySize64 - heap) };
            }
        }
        internal object Summary() { Sample(); lock (_gate) return new { peakPrivateBytes = _private, peakWorkingSetBytes = _working,
            peakManagedHeapBytes = _heap, peakHandles = _handles, sampleIntervalMs = 25, final = Point() }; }
        public void Dispose() { _timer.DisposeAsync().AsTask().GetAwaiter().GetResult(); _process.Dispose(); }
    }
}
