using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Restore;

[SupportedOSPlatform("windows")]
internal static class V2DiskQualification
{
    internal static async Task RunAsync(string work)
    {
        const long mib = 1L << 20;
        const long length = 4 * Budgets.GiB + 64 * mib;
        string parent = Path.GetFullPath(work);
        var drive = new DriveInfo(Path.GetPathRoot(parent)!);
        if (drive.DriveType != DriveType.Fixed || drive.DriveFormat != "NTFS" ||
            drive.AvailableFreeSpace < 4 * length + 3 * Budgets.GiB)
            throw new IOException("The physical fixture requires local NTFS and space for three real copies, a future copy and reserve.");
        for (var ancestor = new DirectoryInfo(parent); ancestor is not null; ancestor = ancestor.Parent)
            if ((ancestor.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Compressed)) != 0)
                throw new IOException("The fixture requires an uncompressed, non-redirected workspace.");

        Console.WriteLine($"ENV {Environment.Version} {Environment.OSVersion.Version} {drive.DriveFormat} free={drive.AvailableFreeSpace}");
        string root = Path.Combine(parent, "disk-04-" + Guid.NewGuid().ToString("N"));
        DiskPreviewTests.CreatePrivate(root);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(20));
        var elapsed = Stopwatch.StartNew();
        var sources = DiskPreviewTests.CreateResources(root, length, timeout.Token);
        double sourceSeconds = elapsed.Elapsed.TotalSeconds;
        var fixture = new DiskPreviewTests.Fixture(root, sources);
        var known = new List<(string Path, LocalBackupIdentity Identity)>();
        known.AddRange(sources.Append(fixture.UnusedSource).Select(file =>
            (Path.Combine(root, "resources", file.FileName), file.Identity)));
        string archive = Path.Combine(fixture.Published, "physical.rhbackup");
        Console.WriteLine("Synthetic source created; starting production capture.");

        using var process = Process.GetCurrentProcess();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        process.Refresh();
        long baselineRss = process.WorkingSet64, baselinePrivate = process.PrivateMemorySize64, peakPrivate = baselinePrivate;
        double captureSeconds, previewSeconds;
        long archiveBytes, stagedBytes;
        using var stopped = new CancellationTokenSource();
        var sample = SampleAsync();
        try
        {
            elapsed.Restart();
            using (var candidate = LocalBackupFile.CreateOwned(archive))
            {
                known.Add((archive, LocalBackupFile.Identify(candidate.SafeFileHandle, archive)));
                await fixture.Engine.WriteV2CandidateAsync(candidate, null, timeout.Token);
                candidate.Flush(flushToDisk: true);
                archiveBytes = candidate.Length;
            }
            captureSeconds = elapsed.Elapsed.TotalSeconds;
            Console.WriteLine("Production capture written; starting selective materialization and preview.");
            elapsed.Restart();
            await using (var preview = await fixture.PreviewAsync(archive, token: timeout.Token))
            {
                previewSeconds = elapsed.Elapsed.TotalSeconds;
                var files = preview.Disk.Single().Candidates;
                DiskPreviewTests.Require(files.Count == 3 && files[0].Seal.Length == length && archiveBytes > 4 * Budgets.GiB &&
                    files[0].Seal.Sha256 == sources[0].Sha256);
                stagedBytes = files.Sum(file => new FileInfo(file.OwnedPath).Length);
                foreach (string path in files.Select(file => file.OwnedPath).Append(archive)
                    .Append(Path.Combine(root, "resources", "document.bin")))
                    DiskPreviewTests.Require((File.GetAttributes(path) & (FileAttributes.Compressed | FileAttributes.SparseFile)) == 0);
            }
            DiskPreviewTests.Require(!Directory.EnumerateFiles(fixture.Stage, "candidate-*").Any());
        }
        finally
        {
            stopped.Cancel();
            await sample;
        }
        process.Refresh();
        long rss = process.PeakWorkingSet64 - baselineRss;
        long privateBytes = Math.Max(peakPrivate, process.PrivateMemorySize64) - baselinePrivate;
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            sourceSeconds, captureSeconds, previewSeconds, domainSeconds = fixture.Target.PlanningSeconds,
            verifyAndMaterializeSeconds = previewSeconds - fixture.Target.PlanningSeconds,
            sourceBytes = sources.Sum(file => file.Length) + fixture.UnusedSource.Length, archiveBytes, stagedBytes,
            peakLogicalFootprint = sources.Sum(file => file.Length) + fixture.UnusedSource.Length + archiveBytes + stagedBytes,
            largestItem = length, extraRss = rss, extraPrivate = privateBytes
        }));
        DiskPreviewTests.Require(rss <= 256 * mib);
        foreach (string path in new[] { fixture.Live, fixture.Sentinel, Path.Combine(fixture.Stage, ".v2-preview.lock") })
        {
            using var file = File.OpenRead(path);
            known.Add((path, LocalBackupFile.Identify(file.SafeFileHandle, path)));
        }
        foreach (var file in known)
            LocalBackupFile.DeleteOwned(file.Path, file.Identity);
        foreach (string path in new[] { fixture.Stage, fixture.Recovery, fixture.Published, Path.Combine(root, "resources") })
            Directory.Delete(path);
        Directory.Delete(root);
        Console.WriteLine("PASS owned physical fixture removed.");

        async Task SampleAsync()
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
            using var sampling = Process.GetCurrentProcess();
            try
            {
                while (await timer.WaitForNextTickAsync(stopped.Token))
                {
                    sampling.Refresh();
                    peakPrivate = Math.Max(peakPrivate, sampling.PrivateMemorySize64);
                }
            }
            catch (OperationCanceledException) when (stopped.IsCancellationRequested) { }
        }
    }
}
