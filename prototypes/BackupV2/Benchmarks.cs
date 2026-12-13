using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace BackupV2;

internal static class Benchmarks
{
    private const long MiB = 1L << 20;
    private const long ArchiveGoal = 10 * Budgets.GiB;

    public static async Task RunAsync(string root, string scenario)
    {
        byte[] source = new byte[1024 * 1024];
        new Random(5407).NextBytes(source);
        long minimumFree = scenario == "large" ? ArchiveGoal + 2 * Budgets.GiB : 256 * MiB;
        var drive = new DriveInfo(Path.GetPathRoot(root)!);
        Container.Require(drive.DriveType == DriveType.Fixed && drive.DriveFormat == "NTFS"
            && drive.AvailableFreeSpace >= minimumFree, "Benchmark needs a local fixed NTFS volume and free space.");
        Container.Require((File.GetAttributes(root) & (FileAttributes.Compressed | FileAttributes.SparseFile)) == 0,
            "Benchmark directory must be physically uncompressed.");
        Console.WriteLine(FormattableString.Invariant(
            $"ENV {Environment.Version} {Environment.OSVersion.Version} {drive.DriveFormat} free={drive.AvailableFreeSpace} bytes"));

        if (scenario == "small")
        {
            var text = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("Řádek CSV,2026-12-11,1234.56\n", 1024)));
            await MeasureAsync(root, "text-store", [Item("text", 64 * MiB, text, false)]);
            await MeasureAsync(root, "text-deflate", [Item("text", 64 * MiB, text, true)]);

            using var compressed = new MemoryStream();
            using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
                gzip.Write(source);
            byte[] member = compressed.ToArray();
            long gzipLength = 64L * member.Length;
            await MeasureAsync(root, "gzip-store", [Item("gzip", gzipLength, member, false)]);
            await MeasureAsync(root, "gzip-deflate", [Item("gzip", gzipLength, member, true)]);
        }
        else if (scenario == "entries")
        {
            CaptureItem[] files = Enumerable.Range(1, 9998)
                .Select(i => Item(FormattableString.Invariant($"file-{i}"), 64, source, false)).ToArray();
            await MeasureAsync(root, "10000-physical-entries", files, expectedCount: 10_000);
        }
        else
        {
            const long first = 5 * Budgets.GiB;
            // The same names, methods, timestamps and hash widths determine the ordinary ZIP overhead.
            using var sizing = new MemoryStream();
            await Container.WriteAsync(sizing, Capture([Item("first", 16, source, false), Item("second", 16, source, false)]),
                [], CancellationToken.None);
            // First member: 64-bit descriptor. Second and manifest: 64-bit local headers due to their offsets.
            const int zip64Local = 20 + 20 + 20;
            const int zip64Central = 20 + 28 + 12;
            const int zip64Overhead = zip64Local + zip64Central + 76;
            const int extraSizeDigits = 2 * (10 - 2);
            long second = ArchiveGoal - first - (sizing.Length - 32) - zip64Overhead - extraSizeDigits;
            Container.Require(second > 4 * Budgets.GiB, "Expected two physical ZIP64 entries.");
            CaptureItem[] files = [Item("first", first, source, false), Item("second", second, source, false)];
            await MeasureAsync(root, "10-gib", files, expectedCount: 4, large: true);
            await CancelWriteAsync(root, files);
        }
    }

    private static CaptureComponent[] Capture(CaptureItem[] files) =>
        [new("Benchmark", 1, new(2, () => new MemoryStream("{}"u8.ToArray()), true), files)];

    private static CaptureItem Item(string id, long size, byte[] block, bool compress) =>
        new(size, () => new RepeatingStream(block, size), compress, id);

    private static async Task MeasureAsync(string root, string label, CaptureItem[] files, int? expectedCount = null, bool large = false)
    {
        using var stage = new OwnedStage(root);
        await using var archive = stage.Create("bench.rhbackup");
        using var output = new BoundedArchive(archive, large ? ArchiveGoal : 128 * MiB);
        long inputBytes = 2 + files.Sum(item => item.Size);
        var capture = Capture(files);
        using var measurements = new Measurements();
        await measurements.RunAsync(label, "write+flush", inputBytes, async () =>
        {
            await Container.WriteAsync(output, capture, [], CancellationToken.None);
            archive.Flush(flushToDisk: true);
        });
        await measurements.RunAsync(label, "read+verify", inputBytes,
            () => Container.VerifyAsync(archive, Budgets.Qualification, null, CancellationToken.None));

        var index = ZipPreflight.Read(archive, Budgets.Qualification, CancellationToken.None);
        Container.Require(expectedCount is null || index.Members.Count == expectedCount, "Unexpected ZIP entry count.");
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            label,
            bytes = archive.Length,
            entries = index.Members.Count,
            contentCompressedBytes = index.Members.Values.Where(member => member.Name != Manifest.EntryName).Sum(member => member.Compressed),
            zip64 = index.Zip64Directory,
            zip64Members = index.Members.Values.Count(member => member.Zip64Sizes),
            largestStored = index.Members.Values.Where(member => member.Method == 0).Max(member => member.Compressed)
        }));
        if (large)
        {
            Container.Require(archive.Length == ArchiveGoal && index.Zip64Directory
                && index.Members.Values.Count(member => member.Zip64Sizes && member.Method == 0
                    && member.Compressed > 4 * Budgets.GiB && member.Size == member.Compressed) == 2,
                "Did not qualify the physical 10 GiB and ZIP64 targets.");
            var attributes = File.GetAttributes(archive.Name);
            Container.Require((attributes & (FileAttributes.Compressed | FileAttributes.SparseFile)) == 0,
                "Archive is physically compressed or sparse.");
            await CheckLongCancelAsync("read", (token, progress) =>
                Container.VerifyAsync(archive, Budgets.Qualification, null, token, progress));
        }
    }

    private static async Task CancelWriteAsync(string root, CaptureItem[] files)
    {
        string path;
        using (var stage = new OwnedStage(root))
        {
            path = stage.DirectoryPath;
            await using var archive = stage.Create("cancel.rhbackup");
            using var output = new BoundedArchive(archive, ArchiveGoal);
            await CheckLongCancelAsync("write", (token, progress) =>
                Container.WriteAsync(output, Capture(files), [], token, progress));
        }
        Container.Require(!Directory.Exists(path), "Cancelled large write left test files.");
    }

    private static async Task CheckLongCancelAsync(string phase, Func<CancellationToken, Action<long>, Task> operation)
    {
        using var source = new CancellationTokenSource();
        long bytes = 0;
        var elapsed = Stopwatch.StartNew();
        TimeSpan? requested = null;
        try
        {
            await operation(source.Token, count =>
            {
                bytes += count;
                if (requested is null && bytes >= 256 * MiB)
                {
                    requested = elapsed.Elapsed;
                    source.Cancel();
                }
            });
        }
        catch (OperationCanceledException) when (requested is not null)
        {
            Console.WriteLine(FormattableString.Invariant(
                $"PASS long {phase} cancel bytes={bytes} beforeCancelSec={requested.Value.TotalSeconds:F3} requestToExitMs={(elapsed.Elapsed - requested.Value).TotalMilliseconds:F2}"));
            return;
        }
        throw new InvalidDataException($"Long {phase} did not cancel.");
    }

    private sealed class Measurements : IDisposable
    {
        private readonly Process _process = Process.GetCurrentProcess();
        private readonly long _baselineWorkingSet;
        private readonly long _baselinePrivate;
        private long _peakWorkingSet;
        private long _peakPrivate;

        public Measurements()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            _process.Refresh();
            _baselineWorkingSet = _process.WorkingSet64;
            _baselinePrivate = _process.PrivateMemorySize64;
        }

        public async Task RunAsync(string label, string phase, long bytes, Func<Task> operation)
        {
            _peakWorkingSet = _baselineWorkingSet;
            _peakPrivate = _baselinePrivate;
            _process.Refresh();
            var cpu = _process.TotalProcessorTime;
            using var stop = new CancellationTokenSource();
            var sampling = SampleAsync(stop.Token);
            var timer = Stopwatch.StartNew();
            try { await operation(); }
            finally
            {
                timer.Stop();
                await stop.CancelAsync();
                await sampling;
            }
            Sample();
            var additionalWorking = _peakWorkingSet - _baselineWorkingSet;
            var additionalPrivate = _peakPrivate - _baselinePrivate;
            // Process high-water RSS also covers spikes shorter than the private-byte sample interval.
            long highWaterWorking = Math.Max(0, _process.PeakWorkingSet64 - _baselineWorkingSet);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                label, phase, seconds = timer.Elapsed.TotalSeconds, cpuSeconds = (_process.TotalProcessorTime - cpu).TotalSeconds,
                mibPerSecond = bytes / (double)MiB / timer.Elapsed.TotalSeconds,
                baselineWorking = _baselineWorkingSet, baselinePrivate = _baselinePrivate,
                additionalWorking, additionalPrivate, highWaterWorking
            }));
            Container.Require(highWaterWorking <= 256 * MiB && additionalPrivate <= 256 * MiB, "RAM target exceeded.");
        }

        private async Task SampleAsync(CancellationToken token)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
            try
            {
                while (await timer.WaitForNextTickAsync(token))
                    Sample();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
        }

        private void Sample()
        {
            _process.Refresh();
            _peakWorkingSet = Math.Max(_peakWorkingSet, _process.WorkingSet64);
            _peakPrivate = Math.Max(_peakPrivate, _process.PrivateMemorySize64);
        }

        public void Dispose() => _process.Dispose();
    }
}
