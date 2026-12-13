using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Backup.V2;

internal static class V2Qualification
{
    private const long MiB = 1L << 20;
    private const long Goal = 10 * Budgets.GiB;

    public static async Task RunAsync(string directory, bool large)
    {
        directory = Path.GetFullPath(directory);
        var drive = new DriveInfo(Path.GetPathRoot(directory)!);
        if (drive.DriveType != DriveType.Fixed || drive.DriveFormat != "NTFS" ||
            drive.AvailableFreeSpace < (large ? Goal + 2 * Budgets.GiB : 256 * MiB))
            throw new IOException("Qualification needs local NTFS and free space.");
        for (var parent = new DirectoryInfo(directory); parent is not null; parent = parent.Parent)
            if ((parent.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Compressed)) != 0)
                throw new IOException("Qualification workspace must be local and uncompressed.");
        Console.WriteLine($"ENV {Environment.Version} {Environment.OSVersion.Version} {drive.DriveFormat} free={drive.AvailableFreeSpace} bytes");
        byte[] source = new byte[1024 * 1024];
        new Random(5407).NextBytes(source);
        using var watchdog = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        var token = watchdog.Token;
        V2FileSource[] items;
        if (large)
        {
            using var sizing = new MemoryStream();
            await WriteAsync(sizing, [Make("first", 16), Make("second", 16)], token);
            // One unsigned descriptor and two large-offset local extras, central ZIP64 extras and footer.
            const int zip64Overhead = 20 * 3 + 20 + 28 + 12 + 76;
            const int extraSizeDigits = 2 * (10 - 2);
            long first = 5 * Budgets.GiB, second = Goal - first - (sizing.Length - 32) - zip64Overhead - extraSizeDigits;
            items = [Make("first", first), Make("second", second)];
        }
        else
            items = Enumerable.Range(1, 9998).Select(i => Make($"file-{i}", 64)).ToArray();

        string path = Path.Combine(directory, "test-zip-" + Guid.NewGuid().ToString("N") + ".rhbackup");
        LocalBackupIdentity? owned = null;
        try
        {
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            LocalBackupIdentity identity = LocalBackupFile.Identify(file.SafeFileHandle, path);
            owned = identity;
            long bytes = items.Sum(item => item.Source.Length) + 2;
            using var process = Process.GetCurrentProcess();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            process.Refresh();
            long baselineRss = process.WorkingSet64, baselinePrivate = process.PrivateMemorySize64;
            await MeasureAsync("write+flush", async () =>
            {
                await WriteAsync(file, items, token);
                file.Flush(flushToDisk: true);
            });
            var reader = new BackupContentReader(new([]));
            VerifiedBackup? result = null;
            await MeasureAsync("verify", async () => result = await reader.ReadStableAsync(file, null, token));
            V2ReaderTests.Ensure(result is { FormatVersion: 2 } && result.Data.Count == (large ? 3 : 9999));
            if (large)
            {
                V2ReaderTests.Ensure(result!.UsesZip64 && file.Length == Goal && result.Data.Count(entry =>
                    entry.Size > 4 * Budgets.GiB && entry.Compression == "store") == 2);
                V2ReaderTests.Ensure((File.GetAttributes(path) & (FileAttributes.Compressed | FileAttributes.SparseFile)) == 0);
            }
            file.Position = 0;
            using (var independent = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true))
            {
                V2ReaderTests.Ensure(independent.Entries.Count == (large ? 4 : 10000));
                if (large)
                    V2ReaderTests.Ensure(independent.Entries.Count(entry => entry.CompressedLength > 4 * Budgets.GiB) == 2);
            }
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                archiveBytes = file.Length, contentEntries = result!.Data.Count, result.UsesZip64,
                largest = result.Data.Max(item => item.Size)
            }));
            V2ReaderTests.Ensure(LocalBackupFile.Identify(file.SafeFileHandle, path) == identity);

            async Task MeasureAsync(string phase, Func<Task> operation)
            {
                process.Refresh();
                var cpu = process.TotalProcessorTime;
                long peakPrivate = baselinePrivate;
                using var sampleToken = new CancellationTokenSource();
                using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
                var sample = SampleAsync();
                var elapsed = Stopwatch.StartNew();
                try { await operation(); }
                finally
                {
                    elapsed.Stop();
                    sampleToken.Cancel();
                    await sample;
                }
                process.Refresh();
                long extraRss = Math.Max(0, process.PeakWorkingSet64 - baselineRss);
                long extraPrivate = Math.Max(peakPrivate, process.PrivateMemorySize64) - baselinePrivate;
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    phase, elapsed = elapsed.Elapsed.TotalSeconds, cpu = (process.TotalProcessorTime - cpu).TotalSeconds,
                    mibPerSecond = bytes / (double)MiB / elapsed.Elapsed.TotalSeconds,
                    baselineRss, baselinePrivate, extraRss, extraPrivate
                }));
                V2ReaderTests.Ensure(extraRss <= 256 * MiB);

                async Task SampleAsync()
                {
                    try
                    {
                        while (await timer.WaitForNextTickAsync(sampleToken.Token))
                        {
                            process.Refresh();
                            peakPrivate = Math.Max(peakPrivate, process.PrivateMemorySize64);
                        }
                    }
                    catch (OperationCanceledException) when (sampleToken.IsCancellationRequested) { }
                }
            }
        }
        finally
        {
            if (owned is { } identity)
                LocalBackupFile.DeleteOwned(path, identity);
        }

        V2FileSource Make(string id, long size) => new(id, new(size, () => new RepeatingStream(source, size), false));
    }

    private static Task<Manifest> WriteAsync(Stream output, IReadOnlyList<V2FileSource> items, CancellationToken token) =>
        V2Writer.WriteAsync(output, Guid.NewGuid(), new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero),
            [_ => ValueTask.FromResult(new V2Capture("Benchmark", 1, new(2, () => new MemoryStream("{}"u8.ToArray()), true), items, []))], token);
}
