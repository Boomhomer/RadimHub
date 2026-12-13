using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using System.Runtime.InteropServices;
using RadimHub.Backup;
using RadimHub.Restore;
using static DiskPreviewTests;

[SupportedOSPlatform("windows")]
internal static partial class TransactionTests
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLinkW(string newName, string existingName, IntPtr reserved);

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

    internal class CollectionTarget(string path, string recovery) : FileTarget(path, recovery), ICollectionTransactionTarget
    {
        public string MemberName(string id) => id switch
        {
            "document" => "main.bin", "extra" => "detail.bin", "empty" => "empty.bin",
            _ => throw new InvalidDataException("Unknown logical resource.")
        };
        public void ValidateMembers(IReadOnlyCollection<string> members)
        {
            if (members.Any(n => n is not ("local.bin" or "main.bin" or "detail.bin" or "empty.bin")) ||
                members.Contains("detail.bin") != members.Contains("main.bin") ||
                members.Contains("empty.bin") != members.Contains("main.bin"))
                throw new InvalidDataException("Incomplete collection.");
        }
        public override RestoreRevision ReadRevision() => CollectionSnapshot.Read(this, LivePath).Revision;
        public override void ValidateSelection(DiskPreviewStep step, RestoreMode mode)
        {
            if (!step.Candidates.Select(c => c.Seal.LogicalId).Order().SequenceEqual(new[] { "document", "empty", "extra" }))
                throw new InvalidDataException("Missing references.");
        }
        public override async Task<DiskTargetProjection> PlanDiskAsync(BackupComponent input, RestoreMode mode,
            IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths, IReadOnlyList<DiskRestoreCandidate> candidates,
            string recoveryRoot, CancellationToken token)
        {
            var projection = await base.PlanDiskAsync(input, RestoreMode.Replace, resolutions, paths, candidates, recoveryRoot, token);
            var local = CollectionSnapshot.Read(this, LivePath, token);
            if (mode == RestoreMode.Merge && local.Members.Any(m => candidates.Any(c => MemberName(c.Seal.LogicalId) == m.Name)))
                throw new InvalidDataException("Merge requires disjoint keys.");
            return projection with { FutureSpace = [new(recoveryRoot, candidates.Sum(c => c.Seal.Length) +
                (mode == RestoreMode.Merge ? local.Bytes : 0), PreviewSpaceKind.Candidate)] };
        }
    }

    private sealed class Scenario
    {
        public string Root { get; }
        public string Archive => Path.Combine(Root, "published", "tx.rhbackup");
        public string Stage => Path.Combine(Root, "staging");
        public string Sentinel => Path.Combine(Root, "sentinel.bin");
        public RestoreGate Gate { get; }
        public BackupEngine Engine { get; }
        public FileTarget Target { get; }
        public RestorePlanner Planner { get; }
        public RestoreCoordinator Coordinator => new(Gate, Planner);

        public Scenario(string root, BackupEngine engine)
        {
            Root = root;
            Engine = engine;
            Gate = new RestoreGate(Path.Combine(root, "recovery"));
            string live = Path.Combine(root, "data", "item");
            Target = File.Exists(Path.Combine(root, "collection.marker")) ? new CollectionTarget(live, Gate.Root) : new FileTarget(live, Gate.Root);
            Planner = Target is CollectionTarget
                ? new RestorePlanner(engine, [Target, new Notes("Z.notes", Path.Combine(root, "notes.txt"))])
                : new RestorePlanner(engine, [Target]);
        }

        public Task<V2RestorePreview> Preview() =>
            Planner.PreviewV2Async(Archive, Stage, Gate.Root, Target is CollectionTarget ? ["Fixture", "Notes"] : ["Fixture"], RestoreMode.Replace);

        public static async Task<Scenario> Create(string root, bool collection = false, long length = 8192)
        {
            root = Path.GetFullPath(root);
            var resources = CreateResources(root, length);
            if (collection) File.WriteAllText(Path.Combine(root, "collection.marker"), "fixture");
            var fixture = new Fixture(root, collection ? resources : [resources[0]],
                collection ? [BackupAdapter.Create("Notes", 1, _ => ValueTask.FromResult(new { value = "new" }))] : []);
            CreatePrivate(Path.Combine(root, "data"));
            var scenario = new Scenario(root, fixture.Engine);
            if (collection)
            {
                File.WriteAllText(Path.Combine(root, "notes.txt"), "old");
                CreatePrivate(scenario.Target.LivePath);
                File.WriteAllBytes(Path.Combine(scenario.Target.LivePath, "local.bin"), [1, 3, 5]);
            }
            else File.WriteAllBytes(scenario.Target.LivePath, [1, 3, 5]);
            await fixture.Engine.ExportV2InternalAsync(scenario.Archive, Guid.NewGuid());
            return scenario;
        }
    }

    private sealed class WrongRevision(string path, string recovery) : FileTarget(path, recovery)
    {
        public override RestoreRevision ReadRevision() => new(true, Integrity.HashFile(LivePath));
    }

    internal static async Task DiskContracts(string root)
    {
        root = Path.GetFullPath(root);
        var resources = CreateResources(root, 8192);
        var fixture = new Fixture(root, [resources[0]]);
        var s = new Scenario(root, fixture.Engine);
        CreatePrivate(Path.Combine(root, "data"));
        File.WriteAllText(s.Target.LivePath, "old");
        var lower = BackupAdapter.Create("fixture", 1, _ => ValueTask.FromResult(new { resources = new[] { "document" } }))
            .WithFiles(_ => ValueTask.FromResult(BinaryBackupSnapshot.Create(Path.Combine(root, "resources"),
                System.Text.Json.JsonSerializer.SerializeToElement(new { resources = new[] { "document" } }),
                [resources[0]], [], new MemoryStream(), () => true)));
        var archive = await new BackupEngine(new([lower])).ExportV2InternalAsync(s.Archive, Guid.NewGuid());
        Require(archive.Local.Archive!.Components.Single().Id == "fixture");
        var wrong = new RestorePlanner(fixture.Engine, [new WrongRevision(s.Target.LivePath, s.Gate.Root)]);
        try
        {
            await using var rejected = await wrong.PreviewV2Async(s.Archive, s.Stage, s.Gate.Root, ["FIXTURE"], RestoreMode.Replace);
            throw new Exception("Content-only disk revision accepted");
        }
        catch (RestorePlanChangedException) { }
        Require(!Directory.Exists(s.Gate.Pending) && File.ReadAllText(s.Target.LivePath) == "old" &&
            !Directory.EnumerateFiles(s.Stage, "candidate-*").Any());

        // Same bytes under a new file identity between preview and apply: the core authority refuses under the gate.
        await using (var swapped = await s.Preview())
        {
            File.Move(s.Target.LivePath, s.Target.LivePath + ".previous");
            File.WriteAllText(s.Target.LivePath, "old");
            try
            {
                s.Coordinator.ApplyV2(swapped, swapped.ConfirmationHash);
                throw new Exception("Replaced identity with equal bytes accepted");
            }
            catch (RestorePlanChangedException) { }
            Require(!Directory.Exists(s.Gate.Pending) && File.ReadAllText(s.Target.LivePath) == "old");
            File.Delete(s.Target.LivePath + ".previous");
        }

        await using var plan = await s.Preview();
        Require(plan.Disk.Single().Candidates.Single().Seal.Component == "Fixture");
        Expect(s.Coordinator.ApplyV2(plan, plan.ConfirmationHash).Transaction, RestoreOutcome.Committed);

        // Collection: a content-only domain revision is refused before staging, the core-backed one is accepted.
        string collectionRoot = Directory.CreateDirectory(Path.Combine(root, "collection")).FullName;
        var c = await Scenario.Create(collectionRoot, true);
        var mismatched = new RestorePlanner(c.Engine, [new ContentOnlyCollection(c.Target.LivePath, c.Gate.Root)]);
        try
        {
            await using var rejected = await mismatched.PreviewV2Async(c.Archive, c.Stage, c.Gate.Root, ["Fixture"], RestoreMode.Replace);
            throw new Exception("Content-only collection revision accepted");
        }
        catch (RestorePlanChangedException) { }
        Require(!Directory.Exists(c.Gate.Pending) && !Directory.EnumerateFiles(c.Stage, "candidate-*").Any() &&
            File.ReadAllBytes(Path.Combine(c.Target.LivePath, "local.bin")).SequenceEqual(new byte[] { 1, 3, 5 }));
        await using var accepted = await c.Planner.PreviewV2Async(c.Archive, c.Stage, c.Gate.Root, ["Fixture", "Notes"], RestoreMode.Replace);
        Expect(c.Coordinator.ApplyV2(accepted, accepted.ConfirmationHash).Transaction, RestoreOutcome.Committed);
    }

    private sealed class ContentOnlyCollection(string path, string recovery) : CollectionTarget(path, recovery)
    {
        public override RestoreRevision ReadRevision() =>
            new(true, Integrity.Hash(Encoding.UTF8.GetBytes(string.Join("|", CollectionSnapshot.Read(this, LivePath).Members
                .Select(m => m.Name + ":" + m.Digest)))));
    }

    internal static Task Passes(string root) => Passes(root, [2, 32]);

    // SPB-V2-08 (GAP-02): the same passes over a collection with an original of the given size (4160 MiB = --tx-large; the
    // approved reduced qualification uses a representative 64-128 MiB). The fixed NTFS volume must hold six copies plus
    // 4 GiB (the --tx-large budget, above the 2 GiB reserve) before any write.
    internal static Task LargeCollection(string root, long mib = 4160)
    {
        var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root))!);
        Require(drive.DriveType == DriveType.Fixed && drive.DriveFormat == "NTFS" &&
            mib > 0 && drive.AvailableFreeSpace >= 6 * (mib << 20) + (4L << 30));
        Console.WriteLine($"ENV {Environment.Version} {drive.Name} NTFS free={drive.AvailableFreeSpace}");
        return Passes(root, [mib]);
    }

    private static async Task Passes(string root, long[] sizes)
    {
        foreach (var size in sizes)
        foreach (var mode in new[] { RestoreMode.Replace, RestoreMode.Merge })
        {
            string dir = Directory.CreateDirectory(Path.Combine(root, $"{mode}-{size}")).FullName;
            var s = await Scenario.Create(dir, true, size << 20);
            File.Copy(Path.Combine(dir, "resources", "document.bin"), Path.Combine(s.Target.LivePath, "local.bin"), true);
            using var process = Process.GetCurrentProcess();
            var cpu = process.TotalProcessorTime;
            var timer = Stopwatch.StartNew();
            var passes = new List<string>();
            string phase = "preview";
            long peak = 0, rss = 0, read = 0;
            void Sample()
            {
                peak = Math.Max(peak, new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length));
                rss = Math.Max(rss, Environment.WorkingSet);
            }
            DiskTransaction.OnPass.Value = (path, length) =>
            {
                read += length;
                string role = path == s.Archive ? "archive" : path.StartsWith(s.Target.LivePath, StringComparison.Ordinal) ?
                    "live" : path.StartsWith(s.Stage, StringComparison.Ordinal) ? "preview" :
                    path.Contains("protected-") ? "protected" : "candidate";
                passes.Add(phase + "/" + role);
            };
            try
            {
                await using var plan = await s.Planner.PreviewV2Async(s.Archive, s.Stage, s.Gate.Root, ["Fixture"], mode);
                Sample();
                phase = "apply";
                var coordinator = s.Coordinator;
                coordinator.Checkpoint = (_, _) => Sample();
                Expect(coordinator.ApplyV2(plan, plan.ConfirmationHash).Transaction, RestoreOutcome.Committed);
                Require(passes.Contains("apply/protected"));
                // SPB-V2-08: the content of every archived member is checked after the commit, not only the outcome.
                foreach (var (source, member) in new[] { ("document.bin", "main.bin"), ("extra.bin", "detail.bin"), ("empty.bin", "empty.bin") })
                    Require(Integrity.HashFile(Path.Combine(s.Target.LivePath, member)) == Integrity.HashFile(Path.Combine(dir, "resources", source)));
                Console.WriteLine($"{mode} {size}MiB wall={timer.ElapsedMilliseconds}ms cpu={(process.TotalProcessorTime - cpu).TotalMilliseconds:F0}ms " +
                    $"RSS={rss} disk={peak} hashed={read} " + string.Join(" ", passes.GroupBy(p => p).Select(g => $"{g.Key}={g.Count()}")));
            }
            finally { DiskTransaction.OnPass.Value = null; }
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
            if (point is RestorePoint.AfterProtection or RestorePoint.BeforeClaimFlush or RestorePoint.ClaimFlushed)
                Require(engine.PreclaimCleanupComplete == true && !Directory.EnumerateDirectories(s.Gate.Root, "staging-*").Any());
            Expect(s.Coordinator.Recover(), RestoreOutcome.Clean);
        }
        await using (var aborted = await s.Preview())
        {
            string staging = Path.Combine(s.Gate.Root, $"staging-{aborted.Operation:N}");
            var engine = s.Coordinator;
            engine.Checkpoint = (p, _) =>
            {
                if (p != RestorePoint.ClaimFlushed) return;
                File.WriteAllText(Path.Combine(staging, "foreign"), "sentinel");
                throw new IOException("injected");
            };
            Reject(() => engine.ApplyV2(aborted, aborted.ConfirmationHash));
            Require(engine.PreclaimCleanupComplete == false && File.ReadAllText(Path.Combine(staging, "foreign")) == "sentinel");
        }
        foreach (string mutation in new[] { "token", "confirmation", "capacity", "source", "identity", "candidate", "lock", "dispose",
            "late-capacity", "one-short", "unknown", "negative", "volume", "stale", "writer", "same-source" })
        {
            await using var preview = await s.Preview();
            var engine = s.Coordinator;
            var candidate = preview.Disk.Single().Candidates.Single().OwnedPath;
            using var cancel = new CancellationTokenSource();
            using var locked = mutation is "source" or "lock" ?
                File.Open(mutation == "source" ? s.Archive : s.Target.LivePath, FileMode.Open, FileAccess.Read, FileShare.None) : null;
            if (mutation == "capacity") engine.Volumes = _ => new("full", 1);
            if (mutation == "unknown") engine.Volumes = _ => new("", long.MaxValue);
            if (mutation == "volume") engine.Volumes = path => new(path, long.MaxValue);
            if (mutation == "negative") engine.Volumes = _ => new("invalid", -1);
            if (mutation == "one-short") engine.Volumes = _ => new("test", DiskRestoreWorkspace.ReserveBytes + (2L << 20) + 8191);
            if (mutation == "late-capacity") engine.Checkpoint = (p, _) =>
            {
                if (p == RestorePoint.ClaimFlushed) engine.Volumes = _ => new("late", DiskRestoreWorkspace.ReserveBytes);
            };
            if (mutation == "stale") File.WriteAllBytes(s.Target.LivePath, [1, 4, 5]);
            if (mutation == "same-source")
            {
                File.Move(s.Archive, s.Archive + ".old");
                File.Copy(s.Archive + ".old", s.Archive);
            }
            using var writer = mutation == "writer" ? s.Gate.EnterWriter() : null;
            if (mutation == "token") cancel.Cancel();
            if (mutation == "candidate") File.WriteAllText(candidate, "invalid");
            if (mutation == "identity") { File.Move(candidate, candidate + ".old"); File.Copy(candidate + ".old", candidate); }
            if (mutation == "dispose") engine.Checkpoint = (p, i) => { if (p == RestorePoint.ClaimFlushed) _ = preview.DisposeAsync(); };
            Reject(() => engine.ApplyV2(preview, mutation == "confirmation" ? "" : preview.ConfirmationHash, cancel.Token));
            locked?.Dispose();
            if (mutation == "stale") File.WriteAllBytes(s.Target.LivePath, [1, 3, 5]);
            if (mutation == "same-source") File.Move(s.Archive + ".old", s.Archive, true);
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
        coordinator.Volumes = _ => new("test", DiskRestoreWorkspace.ReserveBytes + (2L << 20) + 8192);
        Reject(() => new RestoreCoordinator(s.Gate, new RestorePlanner(
            new BackupEngine(new([BackupAdapter.Create("Fixture", 1, _ => ValueTask.FromResult(new { value = "x" }))])),
            [s.Target])).ApplyV2(success, success.ConfirmationHash));
        coordinator.Checkpoint = (p, i) => { if (p == RestorePoint.AfterClaim) _ = success.DisposeAsync(); };
        var committed = coordinator.ApplyV2(success, success.ConfirmationHash);
        Expect(committed.Transaction, RestoreOutcome.Committed);
        File.SetLastWriteTimeUtc(s.Target.LivePath, DateTime.UtcNow);
        CheckInventory(s.Gate);
        string archive = Path.Combine(s.Gate.Root, $"completed-{success.Operation:N}");
        string evidence = DiskTransaction.Old(archive, 0);
        using (File.Open(evidence, FileMode.Open, FileAccess.Read, FileShare.None))
            Require(RecoveryArtifacts.Inspect(s.Gate).Single(a => a.Name == Path.GetFileName(archive)).Kind == RecoveryArtifactKind.Unclassified);
        File.Move(evidence, evidence + ".old");
        File.Copy(evidence + ".old", evidence);
        File.Move(evidence + ".old", Path.Combine(root, "original.saved"));
        Require(RecoveryArtifacts.Inspect(s.Gate).Single(a => a.Name == Path.GetFileName(archive)).Kind == RecoveryArtifactKind.Unclassified);
        Require(committed.Incomplete && committed.Warnings.Count == 1 && s.Target.ReadRevision() != original);
        Require(File.ReadAllBytes(s.Target.LivePath).SequenceEqual(File.ReadAllBytes(Path.Combine(s.Root, "resources", "document.bin"))));
        Reject(() => coordinator.ApplyV2(success, success.ConfirmationHash));
        Require(DiskTransaction.Revision(s.Sentinel) == sentinel);
    }

    private static void CheckInventory(RestoreGate gate)
    {
        var archives = RecoveryArtifacts.Inspect(gate).Where(a => a.Name.StartsWith("completed-", StringComparison.Ordinal)).ToArray();
        Require(archives.Length > 0 && archives.All(a => a.Kind == RecoveryArtifactKind.VerifiedV2Archive &&
            RecoveryArtifacts.Cleanup(a.Kind) == RecoveryCleanup.Never));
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
        CheckInventory(s.Gate);
    }

    internal static async Task EvidenceGuards(string root)
    {
        foreach (string mutation in new[] { "copy", "missing", "replacement", "preflight", "wrong-result", "denied", "link", "concurrent" })
        {
            string dir = Directory.CreateDirectory(Path.Combine(root, mutation)).FullName;
            var s = await Scenario.Create(dir, true);
            var before = s.Target.ReadRevision();
            string notes = Path.Combine(dir, "notes.txt");
            var noteProof = DiskTransaction.Revision(notes);
            var sentinel = DiskTransaction.Revision(s.Sentinel);
            await using var preview = await s.Preview();
            var engine = s.Coordinator;
            bool hit = false;
            engine.Checkpoint = (p, i) =>
            {
                if (mutation == "wrong-result" && p == RestorePoint.AfterApply && i == 0)
                {
                    File.WriteAllText(Path.Combine(s.Target.LivePath, "main.bin"), "external");
                    hit = true;
                }
                if (p == RestorePoint.AfterProtection && mutation == "preflight")
                {
                    engine.Volumes = _ => new("full", 0);
                    hit = true;
                }
                if (p != RestorePoint.AfterClaim) return;
                string copy = RestoreJournal.CopyPath(s.Gate.Pending, 1);
                switch (mutation)
                {
                    case "missing": File.Move(copy, copy + ".away"); break;
                    case "copy": File.AppendAllText(copy, "foreign"); break;
                    case "replacement": File.Move(copy, copy + ".original"); File.Copy(copy + ".original", copy); break;
                    case "link": File.Move(copy, copy + ".original"); File.CreateSymbolicLink(copy, s.Sentinel); break;
                    case "concurrent":
                        Reject(() => engine.ApplyV2(preview, preview.ConfirmationHash));
                        Reject(() => { using var other = s.Gate.EnterWriter(); });
                        break;
                    default: return;
                }
                hit = true;
            };
            if (mutation == "denied")
            {
                var acl = new DirectoryInfo(s.Stage).GetAccessControl();
                acl.SetAccessRuleProtection(false, true);
                new DirectoryInfo(s.Stage).SetAccessControl(acl);
                try { engine.ApplyV2(preview, preview.ConfirmationHash); throw new Exception("Unprotected staging accepted."); }
                catch (UnauthorizedAccessException) { hit = true; }
            }
            else if (mutation == "preflight") Reject(() => engine.ApplyV2(preview, preview.ConfirmationHash));
            else
            {
                var result = engine.ApplyV2(preview, preview.ConfirmationHash);
                Expect(result.Transaction, mutation == "concurrent" ? RestoreOutcome.Committed : RestoreOutcome.Blocked);
                if (mutation == "link") File.Delete(RestoreJournal.CopyPath(s.Gate.Pending, 1));
            }
            Require(hit && DiskTransaction.Revision(s.Sentinel) == sentinel);
            if (mutation == "concurrent") continue;
            Require(DiskTransaction.Revision(notes) == noteProof);
            if (mutation == "wrong-result")
            {
                Require(File.ReadAllText(Path.Combine(s.Target.LivePath, "main.bin")) == "external");
                Require(CollectionSnapshot.Read((CollectionTarget)s.Target, DiskTransaction.Old(s.Gate.Pending, 0)).Revision == before);
            }
            else Require(s.Target.ReadRevision() == before);
        }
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
        if (point.StartsWith("managed-", StringComparison.Ordinal)) return await RemovalChild(root, point);
        var engine = new BackupEngine(new([
            BackupAdapter.Create("Fixture", 1, _ => ValueTask.FromResult(new { resources = Array.Empty<string>() })),
            BackupAdapter.Create("Other", 1, _ => ValueTask.FromResult(new { resources = Array.Empty<string>() })),
            BackupAdapter.Create("Notes", 1, _ => ValueTask.FromResult(new { value = "new" }))]));
        var s = new Scenario(root, engine);
        var coordinator = s.Coordinator;
        if (Enum.TryParse<RestoreOutcome>(point, out var outcome))
        {
            Expect(coordinator.Recover(), outcome);
            return 0;
        }
        var stop = Enum.Parse<RestorePoint>(point);
        await using var preview = await s.Preview();
        coordinator.Checkpoint = (p, index) =>
        {
            if (p == stop && (p != RestorePoint.AfterApply || index == 1))
            {
                Console.WriteLine("STOP " + point);
                Console.Out.Flush();
                Thread.Sleep(60000);
                throw new TimeoutException();
            }
            if (p == RestorePoint.AfterApplied && index == preview.LegacyProjection.Steps.Length &&
                stop is RestorePoint.WithdrawnCandidate or RestorePoint.ReturnedOriginal or RestorePoint.AfterUndo)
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

    internal static async Task Collection(string root)
    {
        foreach (string name in new[] { "nul.txt", "CoN", "AUX.a.b", "prn", "com1.jpg", "LPT9", "COM¹.bin", "LPT²", "CONOUT$", "../bad" })
            Require(!BinaryBackupSnapshot.IsPlainName(name) && !CollectionSnapshot.ValidMember(name));
        Require(BinaryBackupSnapshot.IsPlainName("console.txt") && CollectionSnapshot.ValidMember("Com10.dat"));
        var s = await Scenario.Create(root, true);
        string live = s.Target.LivePath, local = Path.Combine(live, "local.bin");
        File.WriteAllText(local + ":test", "synthetic");
        Reject(() => s.Target.ReadRevision());
        File.Delete(local + ":test");
        var sentinel = DiskTransaction.Revision(s.Sentinel);
        using (var locked = File.Open(local, FileMode.Open, FileAccess.Read, FileShare.None))
            Reject(() => s.Target.ReadRevision());
        string alias = Path.Combine(s.Root, "alias.bin");
        Require(CreateHardLinkW(alias, local, IntPtr.Zero));
        try { Reject(() => s.Target.ReadRevision()); }
        finally { File.Delete(alias); }
        string foreign = Path.Combine(live, "foreign.bin");
        File.WriteAllText(foreign, "foreign");
        Reject(() => s.Target.ReadRevision());
        File.Delete(foreign);
        File.CreateSymbolicLink(foreign, s.Sentinel);
        try { Reject(() => s.Target.ReadRevision()); }
        finally { File.Delete(foreign); }
        await using (var plan = await s.Planner.PreviewV2Async(s.Archive, s.Stage, s.Gate.Root, ["Fixture"], RestoreMode.Merge))
        {
            Expect(s.Coordinator.ApplyV2(plan, plan.ConfirmationHash).Transaction, RestoreOutcome.Committed);
            RestoreGate.EnsurePrivateRoot(live, create: false);
            Require(Directory.GetFiles(live).Length == 4 && File.ReadAllBytes(local).SequenceEqual(new byte[] { 1, 3, 5 }));
        }
        try
        {
            await using var collision = await s.Planner.PreviewV2Async(s.Archive, s.Stage, s.Gate.Root, ["Fixture"], RestoreMode.Merge);
            throw new Exception("Conflict accepted.");
        }
        catch (InvalidDataException) { }
        foreach (var state in new[] { "present", "missing", "empty" })
        {
            if (state == "missing") Directory.Move(live, live + ".saved");
            if (state == "empty") CreatePrivate(live);
            var prior = s.Target.ReadRevision();
            await using var plan = await s.Preview();
            var coordinator = s.Coordinator;
            coordinator.Checkpoint = (p, i) => { if (p == RestorePoint.AfterApplied && i == 1) throw new IOException("rollback"); };
            Expect(coordinator.ApplyV2(plan, plan.ConfirmationHash).Transaction, RestoreOutcome.RolledBack);
            Require(prior == s.Target.ReadRevision() && DiskTransaction.Revision(s.Sentinel) == sentinel);
            Require(File.ReadAllText(Path.Combine(s.Root, "notes.txt")) == "old");
        }
        await using var success = await s.Preview();
        Expect(s.Coordinator.ApplyV2(success, success.ConfirmationHash).Transaction, RestoreOutcome.Committed);
        CheckInventory(s.Gate);
        Require(Directory.GetFiles(live).Length == 3 && !File.Exists(local));
    }

    internal static async Task CollectionEvidence(string root)
    {
        Require(RestoreCoordinator.IsRecoveryTransient(new IOException("outer", new IOException("inner",
            new System.ComponentModel.Win32Exception(32)))));
        Require(!RestoreCoordinator.IsRecoveryTransient(new IOException("denied", new System.ComponentModel.Win32Exception(5))));
        var s = await Scenario.Create(root, true);
        var original = s.Target.ReadRevision();
        var sentinel = DiskTransaction.Revision(s.Sentinel);
        foreach (var phase in Enum.GetValues<SwapPhase>().Skip(1))
        {
            await using var plan = await s.Preview();
            var engine = s.Coordinator;
            bool hit = false;
            engine.PhaseSaved = p => { if (p == phase) { hit = true; throw new IOException("phase"); } };
            bool reversing = phase >= SwapPhase.WithdrawIntent;
            engine.Checkpoint = (p, i) => { if (reversing && p == RestorePoint.AfterApplied && i == 1) throw new IOException("undo"); };
            var result = engine.ApplyV2(plan, plan.ConfirmationHash);
            Require(hit);
            Expect(result.Transaction, reversing ? RestoreOutcome.Blocked : RestoreOutcome.RolledBack);
            Expect(s.Coordinator.Recover(), reversing ? RestoreOutcome.RolledBack : RestoreOutcome.Clean);
            Require(s.Target.ReadRevision() == original && DiskTransaction.Revision(s.Sentinel) == sentinel);
        }
        foreach (string change in new[] { "lock", "rename-lock", "space", "missing", "extra", "parent", "same", "foreign", "marker", "journal", "version" })
        {
            string dir = Directory.CreateDirectory(Path.Combine(s.Root, change)).FullName;
            var test = await Scenario.Create(dir, true);
            var prior = test.Target.ReadRevision();
            var proof = DiskTransaction.Revision(test.Sentinel);
            await using var plan = await test.Preview();
            var engine = test.Coordinator;
            engine.Checkpoint = (p, _) =>
            {
                if (p is RestorePoint.AfterApplied or RestorePoint.BeforeUndo) throw new IOException("pause recovery");
            };
            Expect(engine.ApplyV2(plan, plan.ConfirmationHash).Transaction, RestoreOutcome.Blocked);
            string pending = test.Gate.Pending, live = test.Target.LivePath;
            string saved = DiskTransaction.Old(pending, 0), local = Path.Combine(saved, "local.bin");
            string journal = RestoreJournal.JournalPath(pending);
            var recover = test.Coordinator;
            using var locked = change is "lock" or "rename-lock" ?
                File.Open(local, FileMode.Open, FileAccess.Read, change == "lock" ? FileShare.None : FileShare.ReadWrite) : null;
            switch (change)
            {
                case "space": recover.Volumes = _ => new("full", 0); break;
                case "missing": Directory.Move(saved, saved + ".moved"); break;
                case "extra": File.WriteAllText(Path.Combine(live, "unexpected"), "foreign"); break;
                case "parent":
                    string parent = Path.GetDirectoryName(live)!;
                    Directory.Move(parent, parent + ".old");
                    CreatePrivate(parent);
                    Directory.Move(Path.Combine(parent + ".old", "item"), live);
                    break;
                case "same":
                    string member = Path.Combine(live, "main.bin");
                    File.Move(member, member + ".old");
                    File.Copy(member + ".old", member);
                    File.Move(member + ".old", Path.Combine(dir, "saved.bin"));
                    break;
                case "foreign": Directory.Move(live, live + ".new"); CreatePrivate(live); break;
                case "marker": File.Move(test.Gate.Active, test.Gate.Active + ".saved"); break;
                case "journal": File.WriteAllText(journal, "{"); break;
                case "version":
                    var envelope = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(journal))!;
                    var body = System.Text.Json.Nodes.JsonNode.Parse(Convert.FromBase64String(envelope["Body"]!.GetValue<string>()))!;
                    body["Version"] = 99;
                    var bytes = Encoding.UTF8.GetBytes(body.ToJsonString());
                    envelope["Body"] = Convert.ToBase64String(bytes);
                    envelope["Hash"] = Integrity.Hash(bytes);
                    File.WriteAllText(journal, envelope.ToJsonString());
                    break;
            }
            var identity = DiskTransaction.DirectoryId(live);
            var beforeReport = File.ReadAllBytes(journal);
            var report = recover.Diagnose();
            if (change == "extra")
            {
                Require(report.Steps.Length == 2 && report.Advice == RecoveryAdvice.ExpertReview &&
                    report.Steps[0].Protection == ProofStatus.Verified && report.Steps[0].Physical != ProofStatus.Verified);
                string export = Path.Combine(dir, "diagnostics");
                CreatePrivate(export);
                var first = recover.ExportDiagnostic(export);
                var second = recover.ExportDiagnostic(export);
                Require(first != second && File.ReadAllBytes(first).SequenceEqual(File.ReadAllBytes(second)) &&
                    !File.ReadAllText(first).Contains(dir, StringComparison.OrdinalIgnoreCase));
            }
            if (change is "marker" or "journal" or "version") Require(report.Advice == RecoveryAdvice.ExpertReview);
            Require(File.ReadAllBytes(journal).SequenceEqual(beforeReport));
            var expected = change is "lock" or "rename-lock" ? RestoreOutcome.Deferred : RestoreOutcome.Blocked;
            Expect(recover.Recover(), expected);
            Expect(recover.Recover(), expected);
            if (change == "rename-lock")
                Require(!Directory.Exists(live) && DiskTransaction.DirectoryId(DiskTransaction.New(pending, 0)) == identity);
            else Require(DiskTransaction.DirectoryId(live) == identity);
            Require(Directory.Exists(pending));
            Reject(() => { using var writer = test.Gate.EnterWriter(); });
            locked?.Dispose();
            Require(CollectionSnapshot.Read((CollectionTarget)test.Target, change == "missing" ? saved + ".moved" : saved).Revision == prior);
            Require(DiskTransaction.Revision(test.Sentinel) == proof);
            if (change is "lock" or "rename-lock" or "space") Expect(test.Coordinator.Recover(), RestoreOutcome.RolledBack);
            Console.WriteLine($"PASS {change} -> {expected}, original and sentinel proved");
        }
    }

    internal static Task DiskCrash(string root) => Crashes(root, false);
    internal static Task CollectionCrash(string root) => Crashes(root, true);

    private static async Task Crashes(string root, bool collection)
    {
        var s = await Scenario.Create(root, collection);
        var original = s.Target.ReadRevision();
        var sentinel = DiskTransaction.Revision(s.Sentinel);
        foreach (var point in (collection ? new[] { RestorePoint.AfterApplied, RestorePoint.AfterApply, RestorePoint.AfterUndo } : [])
            .Concat(new[] { RestorePoint.ClaimFlushed, RestorePoint.ClaimPublished, RestorePoint.AfterClaim,
            RestorePoint.ProtectedOriginal, RestorePoint.PublishedCandidate, RestorePoint.WithdrawnCandidate,
            RestorePoint.ReturnedOriginal, RestorePoint.AfterTerminal, RestorePoint.AfterArchive }))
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
            if (collection) Require(File.ReadAllText(Path.Combine(s.Root, "notes.txt")) ==
                (expected == RestoreOutcome.Committed ? "new" : "old"));
            Require(DiskTransaction.Revision(s.Sentinel) == sentinel);
            Console.WriteLine($"PASS killed {point} -> {expected} -> Clean");
        }
    }
}
