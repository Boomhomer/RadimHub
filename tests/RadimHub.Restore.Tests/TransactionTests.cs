using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using RadimHub.Backup;
using RadimHub.Restore;
using static DiskPreviewTests;

[SupportedOSPlatform("windows")]
internal static class TransactionTests
{
    internal class FileTarget(string path, string recovery) : FixtureTarget("Fixture", path, recovery), IDiskTransactionTarget
    {
        public string LivePath => base.StorageIdentity;
        public override string StorageIdentity => Integrity.Hash(Encoding.UTF8.GetBytes(LivePath));
        public override RestoreRevision ReadRevision() => DiskTransaction.Revision(LivePath);
        public virtual void ValidateSelection(DiskPreviewStep step, RestoreMode mode)
        {
            if (mode != RestoreMode.Replace || step.Candidates is not [{ Seal.LogicalId: "document" }])
                throw new InvalidDataException("This target only accepts one document.");
        }
    }

    private sealed class Scenario
    {
        public string Root { get; }
        public string Archive => Path.Combine(Root, "published", "tx.rhbackup");
        public string Stage => Path.Combine(Root, "staging");
        public string Sentinel => Path.Combine(Root, "sentinel.bin");
        public RestoreGate Gate { get; }
        public FileTarget Target { get; }
        public RestorePlanner Planner { get; }
        public RestoreCoordinator Coordinator => new(Gate, Planner);

        public Scenario(string root, BackupEngine engine)
        {
            Root = root;
            Gate = new RestoreGate(Path.Combine(root, "recovery"));
            Target = new FileTarget(Path.Combine(root, "data", "item"), Gate.Root);
            Planner = new RestorePlanner(engine, [Target]);
        }

        public Task<V2RestorePreview> Preview() =>
            Planner.PreviewV2Async(Archive, Stage, Gate.Root, ["Fixture"], RestoreMode.Replace);

        public static async Task<Scenario> Create(string root)
        {
            root = Path.GetFullPath(root);
            var fixture = new Fixture(root, [CreateResources(root, 8192)[0]]);
            CreatePrivate(Path.Combine(root, "data"));
            var scenario = new Scenario(root, fixture.Engine);
            File.WriteAllBytes(scenario.Target.LivePath, [1, 3, 5]);
            await fixture.Engine.ExportV2InternalAsync(scenario.Archive, Guid.NewGuid());
            return scenario;
        }
    }

    internal static async Task DiskApply(string root)
    {
        var s = await Scenario.Create(root);
        var original = s.Target.ReadRevision();
        var sentinel = DiskTransaction.Revision(s.Sentinel);
        foreach (var point in new[] { RestorePoint.BeforeClaim, RestorePoint.AfterRevalidation, RestorePoint.AfterProtection,
            RestorePoint.BeforeClaimFlush, RestorePoint.ClaimFlushed, RestorePoint.ClaimPublished, RestorePoint.AfterClaim,
            RestorePoint.BeforeApply, RestorePoint.ProtectedOriginal, RestorePoint.PublishedCandidate,
            RestorePoint.AfterApplied, RestorePoint.BeforeCommit })
        {
            await using var plan = await s.Preview();
            var engine = s.Coordinator;
            bool injected = false;
            engine.Checkpoint = (p, _) => { if (p == point) { injected = true; throw new IOException("injected"); } };
            try
            {
                var result = engine.ApplyV2(plan, plan.ConfirmationHash);
                Expect(result.Transaction, RestoreOutcome.RolledBack);
            }
            catch (IOException e) when (e.Message == "injected" && !Directory.Exists(s.Gate.Pending)) { }
            Require(injected && s.Target.ReadRevision() == original && DiskTransaction.Revision(s.Sentinel) == sentinel);
            Expect(s.Coordinator.Recover(), RestoreOutcome.Clean);
        }
        foreach (string mutation in new[] { "token", "confirmation", "capacity", "source", "identity", "candidate", "lock", "dispose" })
        {
            await using var preview = await s.Preview();
            var engine = s.Coordinator;
            var candidate = preview.Disk.Single().Candidates.Single().OwnedPath;
            using var cancel = new CancellationTokenSource();
            using var locked = mutation is "source" or "lock" ?
                File.Open(mutation == "source" ? s.Archive : s.Target.LivePath, FileMode.Open, FileAccess.Read, FileShare.None) : null;
            if (mutation == "capacity") engine.Volumes = _ => new("full", 1);
            if (mutation == "token") cancel.Cancel();
            if (mutation == "candidate") File.WriteAllText(candidate, "invalid");
            if (mutation == "identity") { File.Move(candidate, candidate + ".old"); File.Copy(candidate + ".old", candidate); }
            if (mutation == "dispose") engine.Checkpoint = (p, i) => { if (p == RestorePoint.ClaimFlushed) _ = preview.DisposeAsync(); };
            Reject(() => engine.ApplyV2(preview, mutation == "confirmation" ? "" : preview.ConfirmationHash, cancel.Token));
            locked?.Dispose();
            Require(!Directory.Exists(s.Gate.Pending) && s.Target.ReadRevision() == original);
        }
        using (var cancel = new CancellationTokenSource())
        {
            await using var preview = await s.Preview();
            var engine = s.Coordinator;
            engine.Checkpoint = (point, _) => { if (point == RestorePoint.PublishedCandidate) cancel.Cancel(); };
            Expect(engine.ApplyV2(preview, preview.ConfirmationHash, cancel.Token).Transaction, RestoreOutcome.RolledBack);
            Require(s.Target.ReadRevision() == original);
        }
        await using var success = await s.Preview();
        var coordinator = s.Coordinator;
        coordinator.Checkpoint = (p, i) => { if (p == RestorePoint.AfterClaim) _ = success.DisposeAsync(); };
        var committed = coordinator.ApplyV2(success, success.ConfirmationHash);
        Expect(committed.Transaction, RestoreOutcome.Committed);
        Require(committed.Incomplete && committed.Warnings.Count == 1 && s.Target.ReadRevision() != original);
        Require(File.ReadAllBytes(s.Target.LivePath).SequenceEqual(File.ReadAllBytes(Path.Combine(s.Root, "resources", "document.bin"))));
        Reject(() => coordinator.ApplyV2(success, success.ConfirmationHash));
        Require(DiskTransaction.Revision(s.Sentinel) == sentinel);
    }

    private sealed class Notes(string id, string path) : DocumentRestoreTarget("Notes", id, path)
    {
        public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
            PathRemapper paths)
        {
            var current = ReadCurrent();
            string value = input.Payload.GetProperty("value").GetString()!;
            if (mode == RestoreMode.Merge) value = Encoding.UTF8.GetString(current.Bytes!) + value;
            return new(current.Revision, Encoding.UTF8.GetBytes(value), [], []);
        }
        protected override void ValidateCandidate(ReadOnlySpan<byte> candidate)
        {
            if (!candidate.EndsWith("new"u8)) throw new InvalidDataException();
        }
    }

    internal static async Task Mixed(string root)
    {
        root = Path.GetFullPath(root);
        var fixture = new Fixture(root, [CreateResources(root, 2048)[0]],
            BackupAdapter.Create("Notes", 1, _ => ValueTask.FromResult(new { value = "new" })));
        var s = new Scenario(root, fixture.Engine);
        CreatePrivate(Path.Combine(root, "data"));
        File.WriteAllText(s.Target.LivePath, "old");
        var notes = new[] { new Notes("A.notes", Path.Combine(root, "a.txt")), new Notes("Z.notes", Path.Combine(root, "z.txt")) };
        foreach (var note in notes) File.WriteAllText(note.FilePath, "old");
        await fixture.Engine.ExportV2InternalAsync(s.Archive, Guid.NewGuid());
        var planner = new RestorePlanner(fixture.Engine, [s.Target, .. notes]);
        var original = s.Target.ReadRevision();
        foreach (int failed in new[] { 0, 1, 2, -1 })
        {
            await using var plan = await planner.PreviewV2Async(s.Archive, s.Stage, s.Gate.Root, ["Notes", "Fixture"], RestoreMode.Replace);
            var engine = new RestoreCoordinator(s.Gate, planner);
            engine.Checkpoint = (p, i) => { if (p == RestorePoint.AfterApply && i == failed) throw new IOException("rollback"); };
            var result = engine.ApplyV2(plan, plan.ConfirmationHash);
            Expect(result.Transaction, failed < 0 ? RestoreOutcome.Committed : RestoreOutcome.RolledBack);
            Require(notes.All(n => File.ReadAllText(n.FilePath) == (failed < 0 ? "new" : "old")));
            Require((s.Target.ReadRevision() == original) == (failed >= 0));
        }
        await using var merge = await planner.PreviewV2Async(s.Archive, s.Stage, s.Gate.Root, ["Notes"], RestoreMode.Merge);
        Expect(new RestoreCoordinator(s.Gate, planner).ApplyV2(merge, merge.ConfirmationHash).Transaction, RestoreOutcome.Committed);
        Require(notes.All(n => File.ReadAllText(n.FilePath) == "newnew"));
    }

    private static void Reject(Action run)
    {
        try { run(); }
        catch (Exception e) when (e is IOException or InvalidOperationException or OperationCanceledException or InvalidDataException) { return; }
        throw new Exception("Expected preflight rejection.");
    }

    private static void Expect(RestoreResult result, RestoreOutcome expected)
    {
        if (result.Outcome != expected) throw new Exception($"Expected {expected}, got {result.Outcome}", result.Failure);
    }

    internal static async Task<int> Child(string root, string point)
    {
        if (!Path.IsPathFullyQualified(root) || File.ReadAllText(Path.Combine(root, "tx.marker")) != point) return 4;
        var engine = new BackupEngine(new(new[] { "Fixture", "Other" }.Select(id =>
            BackupAdapter.Create(id, 1, _ => ValueTask.FromResult(new { resources = Array.Empty<string>() }))).ToArray()));
        var s = new Scenario(root, engine);
        var coordinator = s.Coordinator;
        if (Enum.TryParse<RestoreOutcome>(point, out var outcome))
        {
            Expect(coordinator.Recover(), outcome);
            return 0;
        }
        var stop = Enum.Parse<RestorePoint>(point);
        await using var preview = await s.Preview();
        coordinator.Checkpoint = (p, _) =>
        {
            if (p == stop)
            {
                Console.WriteLine("STOP " + point);
                Console.Out.Flush();
                Thread.Sleep(60000);
                throw new TimeoutException();
            }
            if (p == RestorePoint.AfterApplied && stop is RestorePoint.WithdrawnCandidate or RestorePoint.ReturnedOriginal)
                throw new IOException("force rollback");
        };
        var result = coordinator.ApplyV2(preview, preview.ConfirmationHash);
        throw new Exception("Checkpoint not reached", result.Transaction.Failure);
    }

    private static async Task Run(string root, string point, bool kill)
    {
        File.WriteAllText(Path.Combine(root, "tx.marker"), point);
        var info = new ProcessStartInfo(Environment.ProcessPath!)
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        if (Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(typeof(TransactionTests).Assembly.Location);
        foreach (var arg in new[] { root, "--tx-child", point }) info.ArgumentList.Add(arg);
        using var child = Process.Start(info)!;
        try
        {
            if (kill)
                Require(await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)) == "STOP " + point);
            else
            {
                await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
                Require(child.ExitCode == 0);
            }
        }
        finally
        {
            if (!child.HasExited) child.Kill();
            await child.WaitForExitAsync();
        }
    }

    internal static async Task DiskCrash(string root)
    {
        var s = await Scenario.Create(root);
        var original = s.Target.ReadRevision();
        var sentinel = DiskTransaction.Revision(s.Sentinel);
        foreach (var point in new[] { RestorePoint.ClaimFlushed, RestorePoint.ClaimPublished, RestorePoint.AfterClaim,
            RestorePoint.ProtectedOriginal, RestorePoint.PublishedCandidate, RestorePoint.WithdrawnCandidate,
            RestorePoint.ReturnedOriginal, RestorePoint.AfterTerminal, RestorePoint.AfterArchive })
        {
            await Run(s.Root, point.ToString(), true);
            var expected = point switch
            {
                RestorePoint.ClaimFlushed => RestoreOutcome.Clean,
                RestorePoint.AfterTerminal or RestorePoint.AfterArchive => RestoreOutcome.Committed,
                _ => RestoreOutcome.RolledBack
            };
            var before = s.Target.ReadRevision();
            await Run(s.Root, expected.ToString(), false);
            await Run(s.Root, "Clean", false);
            Require(s.Target.ReadRevision() == (expected == RestoreOutcome.Committed ? before : original));
            Require(DiskTransaction.Revision(s.Sentinel) == sentinel);
            Console.WriteLine($"PASS killed {point} -> {expected} -> Clean");
        }
    }
}
