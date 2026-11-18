using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using ImageMagick;

namespace RadimHub.ImageEngine.Probe;

internal static class Measurements
{
    internal static async Task Register(ProbeSuite tests, string root)
    {
        await tests.Run("fixtures: streamed synthetic 3.84 MP and 24 MP PNG", () =>
        {
            Fixtures.Png(Path.Combine(root, "benchmark.png"), 2400, 1600);
            Fixtures.Png(Path.Combine(root, "large.png"), 6000, 4000);
            return new { benchmarkBytes = new FileInfo(Path.Combine(root, "benchmark.png")).Length,
                largeBytes = new FileInfo(Path.Combine(root, "large.png")).Length };
        });
        foreach (string scenario in new[] { "sequential", "parallel", "large", "memory-limit", "dimension-limit", "area-spill", "cancel-read", "cancel-write", "cancel-native-avif" })
            await tests.Run("isolated process: " + scenario, () => InvokeChild(scenario, root));
    }

    private static async Task<object?> InvokeChild(string scenario, string root)
    {
        string output = Path.Combine(root, "child-" + scenario + ".json");
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        foreach (string argument in new[] { "--child", scenario, root, output }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Probe child did not start");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync(), stderr = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(90)); }
        catch (TimeoutException)
        {
            // Only this test's own child, never Shell or another user process.
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new InvalidOperationException("Isolated probe exceeded 90 s: " + scenario);
        }
        string log = await stdout + await stderr;
        Check.That(process.ExitCode == 0, $"Child {scenario} failed ({process.ExitCode}): {log}");
        return JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(output));
    }

    internal static async Task<int> RunChild(string scenario, string root, string output)
    {
        try
        {
            root = Path.GetFullPath(root);
            output = Path.GetFullPath(output);
            Check.That(Path.GetDirectoryName(root) == Path.TrimEndingDirectorySeparator(Path.GetTempPath()) &&
                Path.GetFileName(root).StartsWith("RadimHub-ImageEngine-Probe-", StringComparison.Ordinal) &&
                File.Exists(Path.Combine(root, ".probe-root")) && Path.GetDirectoryName(output) == root,
                "Child accepts only private runner directories and direct output children");
            Program.Initialize(root);
            object evidence = scenario switch
            {
                "sequential" => await Benchmark(root, parallel: false),
                "parallel" => await Benchmark(root, parallel: true),
                "large" => Large(root),
                "memory-limit" => MemoryLimit(root),
                "dimension-limit" => DimensionLimit(root),
                "area-spill" => AreaSpill(root),
                "cancel-read" => await CancelIo(root, write: false),
                "cancel-write" => await CancelIo(root, write: true),
                "cancel-native-avif" => await CancelNativeAvif(root),
                _ => throw new ArgumentException("Unknown isolated scenario"),
            };
            await using var report = new FileStream(output, FileMode.CreateNew);
            await JsonSerializer.SerializeAsync(report, evidence, Program.Json);
            return 0;
        }
        catch (Exception exception) { Console.Error.WriteLine(exception); return 1; }
    }

    private static async Task<object> Benchmark(string root, bool parallel)
    {
        foreach (MagickFormat format in CodecTests.Formats)
        {
            string path = Path.Combine(root, $"warmup-{parallel}-{format}." + CodecTests.Extension(format));
            using var warmup = Fixtures.Patches();
            CodecTests.Encode(warmup, path, format);
            using var decoded = new MagickImage(path);
            Check.Dimensions(decoded, 192, 128);
        }
        using var sampler = new MemorySampler();
        var results = new List<object>();
        int active = 0, maxActive = 0;
        var watch = Stopwatch.StartNew();
        await Parallel.ForEachAsync(Enumerable.Range(0, 8), new ParallelOptions { MaxDegreeOfParallelism = parallel ? 2 : 1 },
            (index, _) =>
            {
                int count = Interlocked.Increment(ref active);
                lock (results) maxActive = Math.Max(maxActive, count);
                try
                {
                    MagickFormat format = CodecTests.Formats[index % 4];
                    string output = Path.Combine(root, $"bench-{parallel}-{index}." + CodecTests.Extension(format));
                    var itemWatch = Stopwatch.StartNew();
                    using var image = new MagickImage(Path.Combine(root, "benchmark.png"));
                    image.Resize(1600, 1200);
                    Check.Dimensions(image, 1600, 1067);
                    CodecTests.Encode(image, output, format);
                    using var decoded = new MagickImage(output);
                    Check.Dimensions(decoded, 1600, 1067);
                    lock (results) results.Add(new { index, format = format.ToString(), elapsedMs = itemWatch.Elapsed.TotalMilliseconds,
                        bytes = new FileInfo(output).Length });
                }
                finally { Interlocked.Decrement(ref active); }
                return ValueTask.CompletedTask;
            });
        Check.That(maxActive == (parallel ? 2 : 1), "Did not exercise requested concurrency");
        return new { mode = parallel ? "parallel-2" : "sequential-1", operations = results.Count, maxActive,
            elapsedMs = watch.Elapsed.TotalMilliseconds, memory = sampler.Snapshot(), limits = Program.Limits(), items = results,
            note = "Synthetic images, small-fixture warm-up of each codec; end-to-end decode/resize/encode/redecode, not a production photo benchmark." };
    }

    private static object Large(string root)
    {
        using var sampler = new MemorySampler();
        var watch = Stopwatch.StartNew();
        using var image = new MagickImage(Path.Combine(root, "large.png"));
        Check.Dimensions(image, 6000, 4000);
        image.Resize(3000, 2000);
        string output = Path.Combine(root, "large.webp");
        CodecTests.Encode(image, output, MagickFormat.WebP);
        using var decoded = new MagickImage(output);
        Check.Dimensions(decoded, 3000, 2000);
        return new { sourcePixels = 24_000_000, outputPixels = 6_000_000, elapsedMs = watch.Elapsed.TotalMilliseconds,
            bytes = new FileInfo(output).Length, memory = sampler.Snapshot() };
    }

    private static object MemoryLimit(string root)
    {
        ResourceLimits.Memory = Program.MiB;
        ResourceLimits.Disk = 0;
        using var sampler = new MemorySampler();
        try
        {
            using var image = new MagickImage(Path.Combine(root, "benchmark.png"));
            throw new InvalidOperationException("Pixel cache limits did not reject allocation");
        }
        catch (MagickException exception)
        {
            return new { exception = exception.GetType().Name, exception.Message, memory = sampler.Snapshot(),
                limits = Program.Limits(), note = "Pixel-cache limit is not a hard cap on total process/native delegate memory." };
        }
    }

    private static object DimensionLimit(string root)
    {
        ResourceLimits.Width = 1024;
        ResourceLimits.Height = 1024;
        try
        {
            using var image = new MagickImage(Path.Combine(root, "large.png"));
            throw new InvalidOperationException("Dimension limits did not reject real 6000x4000 input");
        }
        catch (MagickException exception)
        {
            return new { exception = exception.GetType().Name, exception.Message, limits = Program.Limits() };
        }
    }

    private static object AreaSpill(string root)
    {
        ResourceLimits.Area = 100;
        using var image = new MagickImage(Path.Combine(root, "benchmark.png"));
        Check.Dimensions(image, 2400, 1600);
        string temp = Path.Combine(root, "native-temp");
        long bytes = Directory.EnumerateFiles(temp).Sum(path => new FileInfo(path).Length);
        Check.That(bytes > 0, "Area did not create a disk-backed cache under map=0 policy");
        return new { pixels = 3_840_000, configuredArea = ResourceLimits.Area, cacheBytesWhileImageAlive = bytes,
            note = "Area is a spill threshold, not a maximum allowed pixel count. B needs a separate max-pixels check." };
    }

    private static async Task<object> CancelIo(string root, bool write)
    {
        using var cancel = new CancellationTokenSource();
        using var image = new MagickImage();
        if (write) image.Read(Path.Combine(root, "benchmark.png"));
        string path = Path.Combine(root, write ? "cancel-write.avif.tmp" : "benchmark.png");
        using var file = new FileStream(path, write ? FileMode.CreateNew : FileMode.Open,
            write ? FileAccess.ReadWrite : FileAccess.Read, FileShare.None);
        using var stream = new CancelingStream(file, cancel, write);
        var watch = Stopwatch.StartNew();
        bool canceled = false;
        try
        {
            if (write)
            {
                image.Settings.SetDefine(MagickFormat.Heic, "speed", "8");
                await image.WriteAsync(stream, MagickFormat.Avif, cancel.Token);
            }
            else await image.ReadAsync(stream, cancel.Token);
        }
        catch (OperationCanceledException) { canceled = true; }
        Check.That(stream.Triggered && canceled, "Async I/O cancellation not propagated after actual I/O began");
        // Native operation has returned before any stream/image is disposed.
        Check.That(file.CanRead, "Canceled operation disposed caller stream");
        using (var health = new MagickImage(Path.Combine(root, "input.png"))) Check.Dimensions(health, 192, 128);
        return new { canceled, stream.Triggered, elapsedMs = watch.Elapsed.TotalMilliseconds,
            outputIsTemporaryOnly = write, callerStreamStillOpen = file.CanRead,
            note = "Cancellation at a deterministic stream boundary; does not promise interruption inside an AV1 encoder call." };
    }

    private static async Task<object> CancelNativeAvif(string root)
    {
        using var cancel = new CancellationTokenSource();
        using var image = new MagickImage(Path.Combine(root, "benchmark.png"));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int callbacks = 0;
        bool nativeReturned = false, observed = false;
        bool handshakeTimedOut = false;
        image.Progress += (_, progress) =>
        {
            if (Interlocked.Increment(ref callbacks) == 1)
            {
                entered.Set();
                handshakeTimedOut = !release.Wait(TimeSpan.FromSeconds(10));
            }
            progress.Cancel = cancel.IsCancellationRequested || handshakeTimedOut;
        };
        string temp = Path.Combine(root, "cancel-native.avif.tmp");
        Task work = Task.Run(() =>
        {
            try { CodecTests.Encode(image, temp, MagickFormat.Avif); }
            catch (MagickException) when (cancel.IsCancellationRequested) { }
            finally { nativeReturned = true; }
            // Native cancellation need not throw. This checkpoint is required
            // before any future production publication of a temporary output.
            cancel.Token.ThrowIfCancellationRequested();
        });
        bool progressReached = entered.Wait(TimeSpan.FromSeconds(10));
        var watch = Stopwatch.StartNew();
        cancel.Cancel();
        release.Set();
        try { await work; }
        catch (OperationCanceledException) { observed = true; }
        Check.That(progressReached && !handshakeTimedOut && callbacks > 0 && nativeReturned && observed,
            "AVIF progress cancellation not exercised");
        long tempBytes = File.Exists(temp) ? new FileInfo(temp).Length : 0;
        if (File.Exists(temp)) File.Delete(temp);
        return new { callbacks, nativeReturned, observed, tempBytes, cancellationToNativeReturnMs = watch.Elapsed.TotalMilliseconds,
            note = "Progress-boundary cancellation before the opaque libheif/aom encode call. No constant latency guarantee inside that call." };
    }

    private sealed class CancelingStream(Stream inner, CancellationTokenSource cancel, bool triggerOnWrite) : Stream
    {
        public bool Triggered { get; private set; }
        private void Trigger()
        {
            if (Triggered) return;
            Triggered = true;
            cancel.Cancel();
        }
        public override int Read(byte[] buffer, int offset, int count)
        {
            int result = inner.Read(buffer, offset, Math.Min(count, 32768));
            if (!triggerOnWrite && result > 0) Trigger();
            return result;
        }
        public override int Read(Span<byte> buffer)
        {
            int result = inner.Read(buffer[..Math.Min(buffer.Length, 32768)]);
            if (!triggerOnWrite && result > 0) Trigger();
            return result;
        }
        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
            if (triggerOnWrite && count > 0) Trigger();
        }
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            inner.Write(buffer);
            if (triggerOnWrite && buffer.Length > 0) Trigger();
        }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            int result = await inner.ReadAsync(buffer[..Math.Min(buffer.Length, 32768)], token);
            if (!triggerOnWrite && result > 0) Trigger();
            return result;
        }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
        {
            await inner.WriteAsync(buffer, token);
            if (triggerOnWrite && buffer.Length > 0) Trigger();
        }
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => inner.Flush();
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        // Dispose intentionally leaves inner open: the test owns both lifetimes.
    }

    private sealed class MemorySampler : IDisposable
    {
        private readonly Process _process = Process.GetCurrentProcess();
        private readonly long _managedStart = GC.GetTotalAllocatedBytes(precise: true);
        private readonly Timer _timer;
        private readonly object _gate = new();
        private long _peakPrivate, _peakWorking;
        private int _peakThreads;
        internal MemorySampler()
        {
            Sample();
            _timer = new Timer(_ => Sample(), null, 20, 20);
        }
        private void Sample()
        {
            lock (_gate)
            {
                _process.Refresh();
                _peakPrivate = Math.Max(_peakPrivate, _process.PrivateMemorySize64);
                _peakWorking = Math.Max(_peakWorking, _process.WorkingSet64);
                _peakThreads = Math.Max(_peakThreads, _process.Threads.Count);
            }
        }
        internal object Snapshot()
        {
            Sample();
            lock (_gate) return new { sampledPeakPrivateBytes = _peakPrivate, sampledPeakWorkingSetBytes = _peakWorking,
                processLifetimePeakWorkingSetBytes = _process.PeakWorkingSet64,
                sampledPeakProcessThreads = _peakThreads,
                managedAllocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - _managedStart,
                sampleIntervalMs = 20, includesNativeAllocations = true };
        }
        public void Dispose()
        {
            _timer.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _process.Dispose();
        }
    }
}
