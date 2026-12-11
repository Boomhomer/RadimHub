using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Restore;
using static DiskPreviewTests;

[SupportedOSPlatform("windows")]
internal static class TransactionQualification
{
    internal static async Task Run(string work, bool large)
    {
        const long mib = 1L << 20;
        long length = large ? 4160 * mib : 2 * mib;
        string parent = Path.GetFullPath(work);
        var drive = new DriveInfo(Path.GetPathRoot(parent)!);
        long minimum = checked(6 * length + 4L * 1024 * mib);
        Require(drive.DriveType == DriveType.Fixed && drive.DriveFormat == "NTFS" && drive.AvailableFreeSpace >= minimum);
        for (var dir = new DirectoryInfo(parent); dir != null; dir = dir.Parent)
            Require((dir.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Compressed)) == 0);
        string root = Path.Combine(parent, $"tx05-{Guid.NewGuid():N}");
        CreatePrivate(root);
        var rootId = DiskTransaction.DirectoryId(root);
        Console.WriteLine($"ENV {Environment.Version} {Environment.OSVersion.Version} NTFS free={drive.AvailableFreeSpace} required={minimum}");
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(150));
        var token = limit.Token;
        var clock = Stopwatch.StartNew();
        var sources = CreateResources(root, length, token);
        var fixture = new Fixture(root, [sources[0]]);
        var original = DiskTransaction.Revision(fixture.Live);
        var sentinel = DiskTransaction.Revision(fixture.Sentinel);
        string data = Path.Combine(root, "data");
        CreatePrivate(data);
        var file = new TransactionTests.FileTarget(Path.Combine(data, "item"), fixture.Recovery);
        File.WriteAllBytes(file.LivePath, [1, 2, 3]);
        var old = file.ReadRevision();
        var planner = new RestorePlanner(fixture.Engine, [file]);
        var gate = new RestoreGate(fixture.Recovery);
        string archive = Path.Combine(fixture.Published, "transaction.rhbackup");
        var expected = new Dictionary<string, LocalBackupIdentity>();
        foreach (var resource in sources.Append(fixture.UnusedSource))
            expected.Add(Path.Combine(root, "resources", resource.FileName), resource.Identity);
        void Remember(string path)
        {
            using var input = BackupContentReader.OpenStableFile(path);
            expected.Add(path, LocalBackupFile.Identify(input.SafeFileHandle, path));
        }
        Remember(fixture.Live);
        Remember(fixture.Sentinel);
        Console.WriteLine($"source={clock.Elapsed.TotalSeconds:F3} length={length}");
        using var process = Process.GetCurrentProcess();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        process.Refresh();
        long baseline = process.WorkingSet64, initialPrivate = process.PrivateMemorySize64, peakPrivate = initialPrivate;
        long peakBytes = 0;
        using var stop = new CancellationTokenSource();
        var sampler = Sample();
        try
        {
            clock.Restart();
            using (var output = LocalBackupFile.CreateOwned(archive))
            {
                expected.Add(archive, LocalBackupFile.Identify(output.SafeFileHandle, archive));
                await fixture.Engine.WriteV2CandidateAsync(output, null, token);
                output.Flush(true);
                Console.WriteLine($"capture={clock.Elapsed.TotalSeconds:F3} archive={output.Length}");
            }
            foreach (bool rollback in new[] { true, false })
            {
                clock.Restart();
                await using var plan = await planner.PreviewV2Async(archive, fixture.Stage, gate.Root, ["Fixture"],
                    RestoreMode.Replace, token: token);
                Console.WriteLine($"rollback={rollback} preview={clock.Elapsed.TotalSeconds:F3}");
                var coordinator = new RestoreCoordinator(gate, planner);
                coordinator.Checkpoint = (p, i) =>
                {
                    if (p == RestorePoint.AfterClaim)
                    {
                        var files = new DirectoryInfo(root).EnumerateFiles("*", SearchOption.AllDirectories).ToArray();
                        Require(files.All(f => (f.Attributes & (FileAttributes.Compressed | FileAttributes.SparseFile | FileAttributes.ReparsePoint)) == 0));
                        peakBytes = Math.Max(peakBytes, files.Sum(f => f.Length));
                        Require(files.Count(f => f.Length >= length) == 4);
                    }
                    Console.WriteLine($"{p} t={clock.Elapsed.TotalSeconds:F3}");
                    if (rollback && p == RestorePoint.AfterApplied) throw new IOException("qualified rollback");
                };
                clock.Restart();
                var result = coordinator.ApplyV2(plan, plan.ConfirmationHash, token).Transaction;
                if (result.Outcome != (rollback ? RestoreOutcome.RolledBack : RestoreOutcome.Committed))
                    throw new Exception($"Unexpected result {result.Outcome}", result.Failure);
                string completed = Path.Combine(gate.Root, $"completed-{plan.Operation:N}");
                var journal = RestoreJournal.Read(completed);
                Require(journal.OperationId == plan.Operation && journal.PlanHash == plan.ConfirmationHash &&
                    journal.Claim!.DirectoryId == DiskTransaction.DirectoryId(completed) &&
                    journal.State == (rollback ? JournalState.RolledBack : JournalState.Committed));
                var step = journal.Steps.Single();
                Require(step.Original == old && file.ReadRevision() == (rollback ? old : step.Target));
                string candidate = rollback ? DiskTransaction.New(completed, 0) : file.LivePath;
                string protectedPath = rollback ? file.LivePath : DiskTransaction.Old(completed, 0);
                Require(DiskTransaction.Revision(protectedPath) == old && DiskTransaction.Revision(candidate) == step.Target);
                Remember(candidate);
                if (!rollback) Remember(protectedPath);
                Remember(RestoreJournal.JournalPath(completed));
                Require(coordinator.Recover().Outcome == RestoreOutcome.Clean);
                Console.WriteLine($"{result.Outcome} with verification={clock.Elapsed.TotalSeconds:F3}");
                if (rollback)
                {
                    LocalBackupFile.DeleteOwned(candidate, expected[candidate]);
                    expected.Remove(candidate);
                }
            }
        }
        finally { stop.Cancel(); await sampler; }
        process.Refresh();
        long rss = process.PeakWorkingSet64 - baseline;
        Console.WriteLine(JsonSerializer.Serialize(new { peakBytes, rss, privateDelta = peakPrivate - initialPrivate,
            peakRss = process.PeakWorkingSet64, peakPrivate, free = drive.AvailableFreeSpace }));
        clock.Restart();
        Require(DiskTransaction.DirectoryId(root) == rootId && DiskTransaction.Revision(fixture.Live) == original &&
            DiskTransaction.Revision(fixture.Sentinel) == sentinel && !Directory.Exists(gate.Pending) && !File.Exists(gate.Active));
        foreach (string path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            if (expected.ContainsKey(path)) continue;
            Require(Path.GetFileName(path) is ".v2-preview.lock" or "restore.lock" or "active.write.lock" or "journal.json.write.lock");
            Remember(path);
        }
        foreach (var pair in expected) LocalBackupFile.DeleteOwned(pair.Key, pair.Value);
        foreach (string path in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(p => p.Length))
            Directory.Delete(path);
        Directory.Delete(root);
        Console.WriteLine($"Owned fixture removed in {clock.Elapsed.TotalSeconds:F3}s");
        Require(rss <= 256 * mib);

        async Task Sample()
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
            using var current = Process.GetCurrentProcess();
            try
            {
                while (await timer.WaitForNextTickAsync(stop.Token))
                {
                    current.Refresh();
                    peakPrivate = Math.Max(peakPrivate, current.PrivateMemorySize64);
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        }
    }
}
