using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Text;
using RadimHub.Backup;
using RadimHub.Restore;

internal static class Program
{
    private const int MappedBytes = 32768;
    private static readonly Guid A = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid B = Guid.Parse("b0000000-0000-0000-0000-000000000002");
    private static readonly Guid C = Guid.Parse("c0000000-0000-0000-0000-000000000003");
    private static readonly Guid D = Guid.Parse("d0000000-0000-0000-0000-000000000004");
    private static readonly Guid E = Guid.Parse("e0000000-0000-0000-0000-000000000005");

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args is [var work, "--tx-large" or "--tx-small"] && Directory.Exists(work))
        {
            await TransactionQualification.Run(work, args[1] == "--tx-large");
            return 0;
        }
        if (args is [var collectionWork, "--tx-collection-large"] && Directory.Exists(collectionWork))
        {
            await TransactionTests.LargeCollection(collectionWork);
            return 0;
        }
        if (args is [var sizedWork, "--tx-collection", var sized] && Directory.Exists(sizedWork) && long.TryParse(sized, out long mib))
        {
            await TransactionTests.LargeCollection(sizedWork, mib);
            return 0;
        }
        if (args is [var txRoot, "--tx-child", var pointName])
            return await TransactionTests.Child(txRoot, pointName);
        if (args is [var previewRoot, "--v2-04-preview-child", var point])
        {
            await DiskPreviewTests.Child(previewRoot, point);
            return 3;
        }
        if (args is [var physicalRoot, "--v2-04-qualify"] && Directory.Exists(physicalRoot))
        {
            await V2DiskQualification.RunAsync(physicalRoot);
            return 0;
        }
        if (args is ["--child", var childRoot, var scenario])
        {
            RunChild(childRoot, scenario);
            return 3;
        }
        string? workDirectory = null;
        if (args.Length >= 1 && Directory.Exists(args[0]))
        {
            if (args.Length != 1 && (args.Length < 3 || args[1] != "--only")) return 2;
            workDirectory = args[0];
        }
        else if (args.Length == 0 || (args.Length >= 2 && args[0] == "--only"))
        {
            string? envRoot = Environment.GetEnvironmentVariable("RADIMHUB_TEST_WORKDIR");
            if (!string.IsNullOrWhiteSpace(envRoot))
            {
                Directory.CreateDirectory(envRoot);
                workDirectory = envRoot;
                if (args.Length >= 2 && args[0] == "--only")
                    args = [workDirectory, .. args];
            }
        }
        if (workDirectory is null) return 2;
        long freeBytes = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(workDirectory))!).AvailableFreeSpace;
        const long minRequiredBytes = 3L * 1024 * 1024 * 1024;
        if (freeBytes < minRequiredBytes)
        {
            Console.WriteLine($"NOT RUN / BLOCKED BY ENVIRONMENT: working root '{workDirectory}' has only {freeBytes / (1024.0 * 1024 * 1024):0.2} GiB free (minimum {minRequiredBytes / (1024 * 1024 * 1024)} GiB required; set RADIMHUB_TEST_WORKDIR or pass a directory on a volume with sufficient space).");
            return 3;
        }
        (string Name, Func<string, Task> Run)[] tests =
        [
            ("Selective replacement and merge", Selective),
            ("Preview is read-only and binds all reviewed inputs", Preview),
            ("Explicit ID, name and reference conflict decisions", Conflicts),
            ("Lexical typed path mapping and resulting collisions", Paths),
            ("Revision changes invalidate a reviewed plan", Stale),
            ("Capacity, permissions and verified recovery copy gate the first write", RequiresCopy),
            ("Unselected components stay outside planning, write and rollback", Unselected),
            ("Successful multi-store restore with SQLite transaction marker", MultiStore),
            ("Failure after individual writes rolls back in reverse", WriteFailure),
            ("Rollback restores original file absence", MissingOriginal),
            ("Cooperating writers and restore exclude each other", Gate),
            ("Process termination before and after file publication", FileCrash),
            ("Process termination before and after SQLite COMMIT", SqliteCrash),
            ("Terminated child released its mapped views before recovery reads", TerminationReleasesViews),
            ("Repeated process termination during rollback", InterruptedRollback),
            ("Foreign data and missing or corrupt evidence block writers", UnsafeState),
            ("Repeated startup recovery leaves terminal state alone", Idempotent),
            ("Unavailable copy and journal write failures", JournalFailure),
            ("Recovery pins all verified copies and their paths through rollback", PinnedRecoveryCopies),
            ("Startup recovery takes store locks first and rejects changed evidence", RecoveryLockOrder),
            ("Sharing violations and SQLite truncation defer and revalidate recovery", DeferredRecovery),
            ("Cancellation before publication and after the first write", Cancellation),
            ("CopyIncoming preserves identical local references", CopyPreservesLocalReferences),
            ("CopyIncoming remaps new and explicitly replaced references", CopyRemapsImportedReferences),
            ("Path conflicts identify the changed item in both orders", PathCollisionOrder),
            ("Resolving a path conflict preserves local paths", PathCollisionResolution),
            ("Per-volume capacity, staging cleanup and changed originals or copies (SPB-07D.4.3)", RecoveryCopies),
            ("SPB-V2-08 Q08 a foreign handle in the staging fails closed and the user's retry commits", ForeignHandle),
            ("Writers share the gate, exclusive entries wait a bounded time and a flow never waits for itself (SPB-07E.2)", SharedGate),
            .. ComponentPlanningTests.Cases,
            ("V2 disk preview, staging, capacity and no-apply", DiskPreviewTests.DiskPreview),
            ("V2 process termination during staging and after binding", DiskPreviewTests.DiskPreviewRestart),
            ("V2 claim exclusion and journal compatibility", DiskPreviewTests.ClaimContract),
            ("V2 gated disk transaction", TransactionTests.DiskApply),
            ("V2 bounded collection I/O", TransactionTests.Passes),
            ("V2 registered casing and disk revision authority", TransactionTests.DiskContracts),
            ("V2 single qualified Calendar omission", TransactionTests.Omissions),
            ("Managed archive restore qualification", TransactionTests.Managed),
            ("Managed retention and stale decisions", TransactionTests.Retention),
            ("Managed retention process interruption", TransactionTests.RemovalCrash),
            ("R13-E qualification restores only inside an isolated workspace", TransactionTests.QualificationIsolation),
            ("V2 memory and disk rollback", TransactionTests.Mixed),
            ("V2 complete collection Replace and disjoint Merge", TransactionTests.Collection),
            ("V2 collection restart", TransactionTests.CollectionCrash),
            ("V2 interrupted collection phases and foreign evidence", TransactionTests.CollectionEvidence),
            ("V2 copy, ACL, concurrent claim and result verification", TransactionTests.EvidenceGuards),
            ("V2 restart after interrupted claim and publication", TransactionTests.DiskCrash)
        ];
        if (args.Length > 1)
        {
            var selected = args[2..].ToHashSet(StringComparer.OrdinalIgnoreCase);
            tests = tests.Where(test => selected.Contains(test.Run.Method.Name)).ToArray();
            if (tests.Length != selected.Count)
            {
                Console.Error.WriteLine("Unknown scenario in --only.");
                return 2;
            }
        }
        string runRoot = Path.Combine(workDirectory, "run-" + Guid.NewGuid().ToString("N"));
        if (OperatingSystem.IsWindows()) RestoreGate.EnsurePrivateRoot(runRoot);
        else Directory.CreateDirectory(runRoot);
        int failures = 0;
        try
        {
            foreach (var test in tests)
            {
                string root = Path.Combine(runRoot, "restore-" + Guid.NewGuid().ToString("N"));
                if (OperatingSystem.IsWindows()) RestoreGate.EnsurePrivateRoot(root);
                else Directory.CreateDirectory(root);
                try
                {
                    await test.Run(root);
                    Console.WriteLine("PASS: " + test.Name);
                }
                catch (Exception error)
                {
                    failures++;
                    Console.WriteLine($"FAIL: {test.Name}\n{error}");
                }
                finally { Directory.Delete(root, recursive: true); }
            }
        }
        finally
        {
            try { Directory.Delete(runRoot, recursive: true); } catch { }
        }
        Console.WriteLine($"RESULT: {tests.Length - failures} passed, {failures} failed");
        return failures == 0 ? 0 : 1;
    }

    private static async Task Selective(string root)
    {
        foreach (var mode in Enum.GetValues<RestoreMode>())
        {
            var fixture = new Fixture(Sub(root, mode.ToString()));
            fixture.First.Seed(Item(A, "local"));
            fixture.Second.Seed(Item(B, "untouched"));
            await fixture.Backup(first: [Item(C, "incoming")], second: [Item(D, "other")]);
            var plan = fixture.Preview(mode, ["First"]);
            Check(plan.CanApply);
            Equal(0, fixture.Second.Reads);
            Equal(RestoreOutcome.Committed, fixture.Apply(plan).Outcome);
            Check(fixture.First.ReadItems().Select(item => item.Id).SequenceEqual(mode == RestoreMode.Merge ? [A, C] : [C]));
            Equal(B, fixture.Second.ReadItems().Single().Id);
        }
    }

    private static async Task Preview(string root)
    {
        var fixture = new Fixture(root);
        var same = Item(A, "stable");
        fixture.First.Seed(same, Item(B, "before"), Item(C, "removed"));
        fixture.Second.Seed(Item(D, "remain"));
        var newValue = Item(B, "after");
        await fixture.Backup(first: [same, newValue, Item(E, "added")], second: [Item(D, "remain")]);
        var before = File.ReadAllBytes(fixture.First.FilePath);
        var replace = fixture.Preview(RestoreMode.Replace, ["First"]);
        var changes = replace.Preview.Single().Changes.ToDictionary(change => change.ItemId);
        Equal(RestoreChangeKind.Preserved, changes[A].Kind);
        Equal(RestoreChangeKind.Changed, changes[B].Kind);
        Equal("before", changes[B].BeforeName);
        Equal("after", changes[B].AfterName);
        Equal(RestoreChangeKind.Removed, changes[C].Kind);
        Equal(RestoreChangeKind.Added, changes[E].Kind);
        Equal(replace.ConfirmationHash, fixture.Preview(RestoreMode.Replace, ["First"]).ConfirmationHash);
        Check(replace.ConfirmationHash != fixture.Preview(RestoreMode.Replace, ["First", "Second"]).ConfirmationHash);
        Check(replace.ConfirmationHash != fixture.Preview(RestoreMode.Merge, ["First"]).ConfirmationHash);
        Check(replace.ConfirmationHash != fixture.Preview(RestoreMode.Replace, ["First"], paths: [Rule(@"C:\Old", @"D:\New")]).ConfirmationHash);
        var bytes = File.ReadAllBytes(fixture.BackupPath);
        byte[] withWhitespace = [..bytes, (byte)' '];
        Check(replace.BackupHash != fixture.Planner.Preview(withWhitespace, ["First"], RestoreMode.Replace).BackupHash);
        Throws<InvalidOperationException>(() => fixture.Coordinator.Apply(replace, "wrong confirmation"));
        SameBytes(before, fixture.First.FilePath);
        Check(!Directory.Exists(fixture.Gate.Pending));
    }

    private static async Task Conflicts(string root)
    {
        var fixture = new Fixture(root);
        fixture.First.Seed(Item(A, "one"), Item(B, "two"));
        await fixture.Backup(first: [Item(A, "one edited"), Item(C, "TWO") with { References = [E] }]);
        var plan = fixture.Preview(RestoreMode.Merge, ["First"]);
        Check(!plan.CanApply);
        var initial = plan.Preview.Single().Conflicts.Select(conflict => conflict.Key).ToArray();
        Equal(RestoreConflictKind.Identity, initial[0].Kind);
        Equal(RestoreConflictKind.Name, initial[1].Kind);
        Throws<InvalidOperationException>(() => fixture.Apply(plan));
        RestoreResolution[] decisions =
        [
            new(initial[0], RestoreChoice.CopyIncoming, Name: "copied", Id: D),
            new(initial[1], RestoreChoice.RenameIncoming, Name: "three")
        ];
        var pending = fixture.Preview(RestoreMode.Merge, ["First"], decisions);
        var missing = pending.Preview.Single().Conflicts.Single().Key;
        Equal(RestoreConflictKind.Reference, missing.Kind);
        RestoreResolution[] confirmed = [..decisions, new(missing, RestoreChoice.RetargetReference, Id: D)];
        plan = fixture.Preview(RestoreMode.Merge, ["First"], confirmed);
        Check(plan.CanApply && plan.ConfirmationHash != pending.ConfirmationHash);
        Equal(RestoreOutcome.Committed, fixture.Apply(plan).Outcome);
        var items = fixture.First.ReadItems().ToDictionary(item => item.Id);
        Equal("one", items[A].Name);
        Equal("copied", items[D].Name);
        Equal(D, items[C].References.Single());
        Equal("two", items[B].Name);
    }

    private static async Task Paths(string root)
    {
        var rules = new PathRemapper([Rule(@"C:\Files", @"D:\Mapped"), Rule(@"C:\Files\Deep", @"\\host\share"), Rule(@"E:\", @"D:\E")]);
        Equal(@"\\host\share\a", rules.Remap(new(@"c:\files\deep\a")).Value);
        Equal(@"C:\Files2\a", rules.Remap(new(@"C:\Files2\a")).Value);
        Equal(@"D:\E\a", rules.Remap(new(@"E:\a")).Value);
        Equal(@"D:\Mapped", rules.Remap(new(@"C:\Files")).Value);
        Throws<ArgumentException>(() => _ = new WindowsAbsolutePath(@"C:\Data\..\x"));
        Throws<ArgumentException>(() => _ = new WindowsAbsolutePath(@"\\.\pipe\x"));
        Throws<ArgumentException>(() => _ = new WindowsAbsolutePath(@"\\host\pipe\x"));
        Throws<ArgumentException>(() => _ = new WindowsAbsolutePath(@"C:folder"));
        Throws<ArgumentException>(() => _ = new PathRemapper([Rule(@"C:\A", @"D:\A"), Rule(@"c:\a", @"D:\B")]));
        var fixture = new Fixture(root);
        await fixture.Backup(first: [Item(A, "one", @"C:\Files\a"), Item(B, "two", @"C:\Files2\a")]);
        PathRule[] colliding = [Rule(@"C:\Files", @"D:\Collision"), Rule(@"C:\Files2", @"D:\Collision")];
        var plan = fixture.Preview(RestoreMode.Replace, ["First"], paths: colliding);
        var conflict = plan.Preview.Single().Conflicts.Single().Key;
        Equal(RestoreConflictKind.Path, conflict.Kind);
        Check(!plan.CanApply && !File.Exists(fixture.First.FilePath));
        plan = fixture.Preview(RestoreMode.Replace, ["First"],
            [new(conflict, RestoreChoice.RemapItemPath, Path: new(@"D:\Other\a"))], colliding);
        Check(plan.CanApply);
        Equal(RestoreOutcome.Committed, fixture.Apply(plan).Outcome);
        Equal(@"D:\Collision\a", fixture.First.ReadItems().First().Path!.Value);
        Equal(@"D:\Other\a", fixture.First.ReadItems().Last().Path!.Value);
    }

    private static async Task Stale(string root)
    {
        var fixture = new Fixture(root);
        fixture.First.Seed(Item(A, "origin"));
        await fixture.Backup(first: [Item(A, "incoming")]);
        var plan = fixture.Preview(RestoreMode.Replace, ["First"]);
        using (fixture.Gate.EnterWriter()) fixture.First.Seed(Item(A, "new local"));
        Throws<RestorePlanChangedException>(() => fixture.Apply(plan));
        Equal("new local", fixture.First.ReadItems().Single().Name);
        Check(!Directory.Exists(fixture.Gate.Pending));
    }

    private static async Task RequiresCopy(string root)
    {
        foreach (var reason in new[] { "missing", "corrupt", "capacity", "access" })
        {
            var fixture = new Fixture(Sub(root, reason));
            fixture.First.Seed(Item(A, "original"));
            fixture.Second.Seed(Item(B, "second"));
            await fixture.Backup(first: [Item(A, "new")], second: [Item(B, "new")]);
            var plan = fixture.Preview(RestoreMode.Replace, ["First", "Second"]);
            byte[] original = File.ReadAllBytes(fixture.First.FilePath);
            using var denied = reason == "access" ? File.Open(fixture.Second.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
            if (reason == "missing") fixture.Second.CopyOverride = _ => { };
            if (reason == "corrupt") fixture.Second.CopyOverride = path => File.WriteAllText(path, "corrupt");
            if (reason == "capacity") fixture.Second.RequiredSpace = long.MaxValue / 2;
            ThrowsFile(() => fixture.Apply(plan));
            SameBytes(original, fixture.First.FilePath);
            Equal("second", fixture.Second.ReadItems().Single().Name);
            Check(!Directory.Exists(fixture.Gate.Pending));
        }
        string publicRoot = Sub(root, "inherited-acl");
        Throws<IOException>(() => _ = new RestoreGate(publicRoot));
    }

    private static async Task RecoveryCopies(string root)
    {
        // Capacity: demands summed per physical volume with checked arithmetic, all before the first copy.
        var fixture = await SeedCrashFixture(Sub(root, "capacity"));
        var plan = fixture.Preview(RestoreMode.Replace, ["First", "Second"]);
        string gateRoot = Path.GetFullPath(fixture.Gate.Root);
        string data = Path.Combine(root, "data-volume", "store.json");
        long recovery = 2L * 1024 * 1024 + plan.Steps.Sum(step => step.Target.Preflight(step.Preview.Candidate));
        fixture.First.Demands = [new(data, 1000)];
        fixture.Second.Demands = [new(data, 500)];
        fixture.First.CopyOverride = _ => throw new IOException("Kapacita prošla.");
        Func<string, RestoreVolume> Split(long recoveryFree, long dataFree) => path =>
            Path.GetFullPath(path).StartsWith(gateRoot, StringComparison.OrdinalIgnoreCase) ? new("R", recoveryFree) : new("D", dataFree);
        Func<string, RestoreVolume> Shared(long free) => _ => new("S", free);
        string Attempt(Func<string, RestoreVolume> volumes)
        {
            fixture.Coordinator.Volumes = volumes;
            string message;
            try
            {
                fixture.Apply(plan);
                message = "applied";
            }
            catch (Exception error) { message = error.Message; }
            Prepared(fixture, false);
            Original(fixture);
            return message;
        }
        const string Passed = "Kapacita prošla.", RecoveryShort = "Nedostatek místa pro bezpečnostní bod návratu.",
            DataShort = "Nedostatek místa na datovém svazku pro obnovu.", Overflow = "Kapacitní požadavek obnovy překročil číselný rozsah.";
        Equal(Passed, Attempt(Split(recovery, 1500)));
        Equal(RecoveryShort, Attempt(Split(recovery - 1, long.MaxValue)));
        Equal(DataShort, Attempt(Split(long.MaxValue, 1499)));
        Equal(Passed, Attempt(Shared(recovery + 1500)));
        Equal(RecoveryShort, Attempt(Shared(recovery + 1499)));
        Equal(Passed, Attempt(RestoreVolumes.Of));
        fixture.First.Demands = [new(data, long.MaxValue - 10)];
        Equal(Overflow, Attempt(Split(long.MaxValue, long.MaxValue)));
        fixture.First.Demands = [new(data, -1)];
        Equal("Neplatný odhad kapacity obnovy.", Attempt(Split(long.MaxValue, long.MaxValue)));
        fixture.First.Demands = null;
        fixture.First.RequiredSpace = long.MaxValue;
        Equal(Overflow, Attempt(Split(long.MaxValue, long.MaxValue)));
        fixture.First.RequiredSpace = null;

        // A failed copy or verification removes the staging of this process.
        fixture.Coordinator.Volumes = RestoreVolumes.Of;
        fixture.First.CopyOverride = path => File.WriteAllText(path, "corrupt");
        ThrowsFile(() => fixture.Apply(plan));
        Prepared(fixture, false);
        Original(fixture);

        // The original changes after its copy was verified: the final original check stops the preparation.
        var changing = await SeedCrashFixture(Sub(root, "changed-original"));
        var changingPlan = changing.Preview(RestoreMode.Replace, ["First", "Second"]);
        changing.First.CopyOverride = path =>
        {
            File.Copy(changing.First.FilePath, path);
            changing.First.Seed(Item(A, "foreign during preparation"));
        };
        Throws<RestorePlanChangedException>(() => changing.Apply(changingPlan));
        Prepared(changing, false);
        Equal("foreign during preparation", changing.First.ReadItems().Single().Name);
        Equal("second original", changing.Second.ReadItems().Single().Name);

        // The copy changes after its verification: the hash in the journal stops the operation, which stays blocked evidence.
        var tampered = await SeedCrashFixture(Sub(root, "changed-copy"));
        var tamperedPlan = tampered.Preview(RestoreMode.Replace, ["First"]);
        tampered.Coordinator.Checkpoint = (point, _) =>
        {
            if (point == RestorePoint.BeforePrepared)
                File.AppendAllText(RestoreJournal.CopyPath(Directory.GetDirectories(tampered.Gate.Root, "staging-*").Single(), 0), " ");
        };
        Equal(RestoreOutcome.Blocked, tampered.Apply(tamperedPlan).Outcome);
        Original(tampered);
        var artifacts = RecoveryArtifacts.Inspect(tampered.Gate).ToDictionary(item => item.Name, item => item.Kind);
        Equal(RecoveryArtifactKind.Blocked, artifacts["pending"]);
        Equal(RecoveryArtifactKind.ActiveEvidence, artifacts["active"]);
        Check(artifacts.Values.All(kind => RecoveryArtifacts.Cleanup(kind) == RecoveryCleanup.Never));
        Throws<IOException>(() => tampered.Gate.EnterWriter());
        Equal(RestoreOutcome.Blocked, new Fixture(tampered.Root).Coordinator.Recover().Outcome);
        Original(tampered);
    }

    // SPB-V2-08 (Q08): a foreign handle (a scanner or indexer) on a file of this staging makes Directory.Move report
    // IOException 0x80070005, which TransientFileSystem does not retry. The restore must fail before any active change and
    // must not be reported as done; once the handle closes, the user's retry with a new preview commits.
    private static async Task ForeignHandle(string root)
    {
        var fixture = await SeedCrashFixture(Sub(root, "foreign-handle"));
        var plan = fixture.Preview(RestoreMode.Replace, ["First"]);
        FileStream? held = null;
        fixture.Coordinator.Checkpoint = (point, _) =>
        {
            if (point == RestorePoint.BeforePrepared && held == null)
                held = new FileStream(RestoreJournal.CopyPath(Directory.GetDirectories(fixture.Gate.Root, "staging-*").Single(), 0),
                    FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        };
        Exception? error = null;
        try { fixture.Apply(plan); }
        catch (Exception e) { error = e; }
        finally { held?.Dispose(); }
        Console.WriteLine($"Q08 foreign handle: {error?.GetType().Name} 0x{error?.HResult:X8}");
        Check(error is IOException { HResult: unchecked((int)0x80070005) });
        Original(fixture);
        Check(!Directory.Exists(fixture.Gate.Pending) && !File.Exists(fixture.Gate.Active));
        var residue = Directory.GetDirectories(fixture.Gate.Root, "staging-*");
        Console.WriteLine($"Q08 staging left for review: {residue.Length}");
        Equal(RestoreOutcome.Clean, new Fixture(fixture.Root).Coordinator.Recover().Outcome);
        fixture.Coordinator.Checkpoint = null;
        Equal(RestoreOutcome.Committed, fixture.Apply(fixture.Preview(RestoreMode.Replace, ["First"])).Outcome);
        Equal("first new", fixture.First.ReadItems().Single().Name);
        Equal("second original", fixture.Second.ReadItems().Single().Name);
    }

    // No staging folder of this process; pending and the active marker only when expected.
    private static void Prepared(Fixture fixture, bool pending)
    {
        Check(!Directory.EnumerateDirectories(fixture.Gate.Root, "staging-*").Any());
        Check(Directory.Exists(fixture.Gate.Pending) == pending && File.Exists(fixture.Gate.Active) == pending);
    }

    private static async Task Unselected(string root)
    {
        var fixture = new Fixture(root);
        fixture.First.Seed(Item(A, "old"));
        fixture.Second.Seed(Item(B, "foreign format"));
        File.WriteAllText(fixture.Second.FilePath, "unsupported local format");
        byte[] untouched = File.ReadAllBytes(fixture.Second.FilePath);
        await fixture.Backup(first: [Item(A, "new")], second: [Item(B, "import")]);
        fixture.Coordinator.Checkpoint = (point, _) => { if (point == RestorePoint.AfterApply) throw new IOException("Synthetic failure"); };
        Equal(RestoreOutcome.RolledBack, fixture.Apply(fixture.Preview(RestoreMode.Replace, ["First"])).Outcome);
        Equal("old", fixture.First.ReadItems().Single().Name);
        Equal(0, fixture.Second.Reads);
        SameBytes(untouched, fixture.Second.FilePath);
    }

    private static async Task MultiStore(string root)
    {
        var fixture = await SeedCrashFixture(root);
        var result = fixture.Apply(fixture.Preview(RestoreMode.Replace, ["Db", "Second", "First"]));
        Equal(RestoreOutcome.Committed, result.Outcome);
        Equal("first new", fixture.First.ReadItems().Single().Name);
        Equal("second new", fixture.Second.ReadItems().Single().Name);
        Equal("sqlite new", fixture.Db.ReadItems().Single().Name);
        Check(fixture.Db.ReadRevision().Stamp.StartsWith(result.OperationId!.Value.ToString("N") + ":", StringComparison.Ordinal));
        var archive = Directory.EnumerateDirectories(fixture.Gate.Root, "completed-*").Single();
        Equal(JournalState.Committed, RestoreJournal.Read(archive).State);
        Check(File.Exists(RestoreJournal.CopyPath(archive, 2)));
        using var writer = fixture.Gate.EnterWriter();
    }

    private static async Task WriteFailure(string root)
    {
        for (int failure = 0; failure < 3; failure++)
        {
            var fixture = await SeedCrashFixture(Sub(root, "step-" + failure));
            var reversed = new List<int>();
            fixture.Coordinator.Checkpoint = (point, index) =>
            {
                if (point == RestorePoint.AfterApply && index == failure) throw new IOException("Synthetic publication failure");
                if (point == RestorePoint.BeforeUndo) reversed.Add(index);
            };
            var result = fixture.Apply(fixture.Preview(RestoreMode.Replace, ["First", "Second", "Db"]));
            if (result.Outcome != RestoreOutcome.RolledBack)
                throw new InvalidOperationException($"Expected rollback after step {failure}, got {result.Outcome}.", result.Failure);
            Check(result.Failure is IOException);
            Check(reversed.SequenceEqual(Enumerable.Range(0, failure + 1).Reverse()));
            Original(fixture);
        }
        var early = await SeedCrashFixture(Sub(root, "step-failure"));
        early.Second.ApplyFailure = () => throw new IOException("Synthetic write exception");
        Equal(RestoreOutcome.RolledBack, early.Apply(early.Preview(RestoreMode.Replace, ["First", "Second"])).Outcome);
        Original(early);
    }

    private static async Task MissingOriginal(string root)
    {
        var fixture = new Fixture(root);
        await fixture.Backup(first: [Item(A, "new in missing file")]);
        fixture.Coordinator.Checkpoint = (point, _) =>
        {
            if (point == RestorePoint.AfterApply)
            {
                Check(File.Exists(fixture.First.FilePath));
                throw new IOException("Return to absence");
            }
        };
        Equal(RestoreOutcome.RolledBack, fixture.Apply(fixture.Preview(RestoreMode.Replace, ["First"])).Outcome);
        Check(!File.Exists(fixture.First.FilePath));
    }

    private static async Task Gate(string root)
    {
        var fixture = new Fixture(root);
        await fixture.Backup(first: [Item(A, "new")]);
        var plan = fixture.Preview(RestoreMode.Replace, ["First"]);
        var competing = new RestoreGate(fixture.Gate.Root) { WriterWait = TimeSpan.FromMilliseconds(200) };
        // A writer of another flow keeps the restore out until the exclusive wait ends.
        using (var held = new ManualResetEventSlim())
        using (var release = new ManualResetEventSlim())
        {
            var writer = Task.Run(() => { using (competing.EnterWriter()) { held.Set(); release.Wait(); } });
            held.Wait();
            Throws<IOException>(() => fixture.Apply(plan));
            release.Set();
            await writer;
        }
        // The flow that holds a writer lease cannot start a restore: it would wait for itself (SPB-07E.2).
        using (competing.EnterWriter()) Throws<InvalidOperationException>(() => fixture.Apply(plan));
        fixture.Coordinator.Checkpoint = (point, _) =>
        {
            if (point == RestorePoint.BeforeApply) Throws<IOException>(() => competing.EnterWriter());
        };
        Equal(RestoreOutcome.Committed, fixture.Apply(plan).Outcome);
        using var lease = competing.EnterWriter();
    }

    private static async Task SharedGate(string root)
    {
        string path = Path.Combine(root, "private");
        TimeSpan brief = TimeSpan.FromMilliseconds(300), ample = TimeSpan.FromSeconds(10);
        var gate = new RestoreGate(path) { WriterWait = brief, ExclusiveWait = brief };
        var other = new RestoreGate(path) { WriterWait = brief, ExclusiveWait = brief };
        string lockFile = Path.Combine(path, "restore.lock");

        // Writers of different components share one hold, also through separate gate instances over the same root.
        using (gate.EnterWriter())
        using (other.EnterWriter())
            ThrowsFile(() => new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose());
        // The last writer releases the lock, so another process could take it.
        new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose();

        // A nested entry of the same flow never waits; the flow cannot enter exclusively and so never waits for itself.
        using (gate.EnterWriter())
        {
            Throws<InvalidOperationException>(() => gate.EnterExclusive());
            using (gate.EnterWriter()) { }
        }

        // An exclusive entry waits for a writer of another flow, refuses after its limit and enters once the writer leaves.
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var writer = Task.Run(() => { using (other.EnterWriter()) { held.Set(); release.Wait(); } });
        held.Wait();
        var watch = Stopwatch.StartNew();
        Throws<IOException>(() => gate.EnterExclusive());
        Check(watch.Elapsed >= TimeSpan.FromMilliseconds(250));
        var order = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var exclusive = Task.Run(() =>
        {
            using (new RestoreGate(path) { ExclusiveWait = ample }.EnterExclusive()) { order.Enqueue("exclusive"); Thread.Sleep(150); }
        });
        Thread.Sleep(150);
        // A new writer lets the waiting exclusive entry go first.
        var late = Task.Run(() => { using (new RestoreGate(path) { WriterWait = ample }.EnterWriter()) order.Enqueue("writer"); });
        Thread.Sleep(150);
        Check(!exclusive.IsCompleted && !late.IsCompleted && order.IsEmpty);
        release.Set();
        await writer;
        await exclusive;
        await late;
        Check(order.SequenceEqual(["exclusive", "writer"]));

        // During an exclusive phase writers wait their limit and refuse; one that arrives in time enters after it.
        using (gate.EnterExclusive())
        {
            watch.Restart();
            Throws<IOException>(() => other.EnterWriter());
            Check(watch.Elapsed >= TimeSpan.FromMilliseconds(250));
        }
        var phase = gate.EnterExclusive();
        var waiting = Task.Run(() => { using (new RestoreGate(path) { WriterWait = ample }.EnterWriter()) { } });
        Thread.Sleep(150);
        Check(!waiting.IsCompleted);
        phase.Dispose();
        await waiting;

        // A lock held by another process refuses writers and exclusive entries alike.
        using (new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            ThrowsFile(() => gate.EnterWriter());
            ThrowsFile(() => new RestoreGate(path) { ExclusiveWait = brief }.EnterExclusive());
        }
        using (gate.EnterWriter()) { }
    }

    private static async Task FileCrash(string root)
    {
        foreach (string scenario in new[] { "file-before", "file-after" })
        {
            var fixture = await SeedCrashFixture(Sub(root, scenario));
            await KillAt(fixture.Root, scenario);
            Equal(scenario == "file-before" ? "first original" : "first new", fixture.First.ReadItems().Single().Name);
            Throws<IOException>(() => fixture.Gate.EnterWriter());
            Outcome(RestoreOutcome.RolledBack, new Fixture(fixture.Root).Coordinator.Recover());
            Original(fixture);
        }
    }

    private static async Task SqliteCrash(string root)
    {
        foreach (string scenario in new[] { "sqlite-before", "sqlite-after" })
        {
            var fixture = await SeedCrashFixture(Sub(root, scenario));
            var original = fixture.Db.ReadRevision();
            await KillAt(fixture.Root, scenario);
            var journal = RestoreJournal.Read(fixture.Gate.Pending);
            Equal(StepState.ApplyIntent, journal.Steps[^1].State);
            if (scenario == "sqlite-before") Equal(original, fixture.Db.ReadRevision());
            else
            {
                Equal(journal.Steps[^1].Target, fixture.Db.ReadRevision());
                Equal("sqlite new", fixture.Db.ReadItems().Single().Name);
            }
            Outcome(RestoreOutcome.RolledBack, new Fixture(fixture.Root).Coordinator.Recover());
            Equal(original, fixture.Db.ReadRevision());
            Original(fixture);
        }
    }

    private static async Task TerminationReleasesViews(string root)
    {
        // A mapped view prevents truncation (ERROR_USER_MAPPED_FILE), as SQLite does on the first open after a crash.
        for (int i = 0; i < 10; i++)
        {
            string directory = Sub(root, "view-" + i);
            await KillAt(directory, "mapped-view");
            using var file = new FileStream(Path.Combine(directory, "mapped.bin"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            file.SetLength(0);
        }
    }

    private static async Task InterruptedRollback(string root)
    {
        var fixture = await SeedCrashFixture(root);
        await KillAt(root, "sqlite-after");
        await KillAt(root, "recover-before-undo");
        Equal("sqlite new", fixture.Db.ReadItems().Single().Name);
        await KillAt(root, "recover-after-undo");
        Equal("sqlite original", fixture.Db.ReadItems().Single().Name);
        Outcome(RestoreOutcome.RolledBack, new Fixture(root).Coordinator.Recover());
        Original(fixture);
        Outcome(RestoreOutcome.Clean, new Fixture(root).Coordinator.Recover());
    }

    private static async Task UnsafeState(string root)
    {
        foreach (string reason in new[] { "foreign", "bad-journal", "missing-journal", "missing-pending" })
        {
            var fixture = await SeedCrashFixture(Sub(root, reason));
            await KillAt(fixture.Root, "file-after");
            string journal = RestoreJournal.JournalPath(fixture.Gate.Pending);
            switch (reason)
            {
                case "foreign": fixture.First.Seed(Item(A, "foreign edit")); break;
                case "bad-journal": File.WriteAllText(journal, "corrupt"); break;
                case "missing-journal": File.Delete(journal); break;
                case "missing-pending": Directory.Move(fixture.Gate.Pending, Path.Combine(fixture.Gate.Root, "displaced")); break;
            }
            byte[] before = File.ReadAllBytes(fixture.First.FilePath);
            var reopened = new Fixture(fixture.Root);
            Equal(RestoreOutcome.Blocked, reopened.Coordinator.Recover().Outcome);
            Throws<IOException>(() => reopened.Gate.EnterWriter());
            Equal(RestoreOutcome.Blocked, reopened.Coordinator.Recover().Outcome);
            SameBytes(before, fixture.First.FilePath);
            Check(File.Exists(fixture.Gate.Active));
        }
    }

    private static async Task Idempotent(string root)
    {
        foreach (string scenario in new[] { "committed", "archived" })
        {
            var fixture = await SeedCrashFixture(Sub(root, scenario));
            await KillAt(fixture.Root, scenario);
            var first = new Fixture(fixture.Root);
            Outcome(RestoreOutcome.Committed, first.Coordinator.Recover());
            Check(!File.Exists(fixture.Gate.Active));
            byte[] contents = File.ReadAllBytes(fixture.First.FilePath);
            var sqlite = fixture.Db.ReadRevision();
            Outcome(RestoreOutcome.Clean, new Fixture(fixture.Root).Coordinator.Recover());
            SameBytes(contents, fixture.First.FilePath);
            Equal(sqlite, fixture.Db.ReadRevision());
        }
    }

    private static async Task JournalFailure(string root)
    {
        var missing = await SeedCrashFixture(Sub(root, "copy"));
        await KillAt(missing.Root, "file-after");
        File.Delete(RestoreJournal.CopyPath(missing.Gate.Pending, 0));
        Equal(RestoreOutcome.Blocked, new Fixture(missing.Root).Coordinator.Recover().Outcome);
        Equal("first new", missing.First.ReadItems().Single().Name);
        Throws<IOException>(() => missing.Gate.EnterWriter());
        foreach (string phase in new[] { "before-prepared", "after-publication" })
        {
            var fixture = await SeedCrashFixture(Sub(root, phase));
            int writes = 0;
            fixture.Coordinator.Checkpoint = (point, ordinal) =>
            {
                if ((phase == "before-prepared" && point == RestorePoint.BeforePrepared) ||
                    (phase == "after-publication" && point == RestorePoint.BeforeJournalWrite && ordinal == 0 && ++writes == 2))
                    throw new IOException("Injected journal persistence error");
            };
            var plan = fixture.Preview(RestoreMode.Replace, ["First"]);
            if (phase == "before-prepared") Throws<IOException>(() => fixture.Apply(plan));
            else Equal(RestoreOutcome.RolledBack, fixture.Apply(plan).Outcome);
            Original(fixture);
            Outcome(RestoreOutcome.Clean, new Fixture(fixture.Root).Coordinator.Recover());
        }
    }

    private static async Task PinnedRecoveryCopies(string root)
    {
        var fixture = await SeedCrashFixture(root);
        await KillAt(root, "sqlite-after");
        var journal = RestoreJournal.Read(fixture.Gate.Pending);
        var ordinals = new List<int>();
        fixture.Coordinator.Checkpoint = (point, ordinal) =>
        {
            if (point != RestorePoint.BeforeUndo) return;
            ordinals.Add(ordinal);
            for (int i = 0; i < journal.Steps.Length; i++)
            {
                string path = RestoreJournal.CopyPath(fixture.Gate.Pending, i);
                Equal(journal.Steps[i].CopyHash!, Integrity.HashFile(path));
                Throws<IOException>(() => File.Move(path, path + ".stolen"));
                Throws<IOException>(() => new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite).Dispose());
            }
            Throws<IOException>(() => Directory.Move(fixture.Gate.Pending, fixture.Gate.Pending + ".stolen"));
        };
        Outcome(RestoreOutcome.RolledBack, fixture.Coordinator.Recover());
        Check(ordinals.SequenceEqual([2, 1, 0]));
        var archived = Path.Combine(fixture.Gate.Root, $"completed-{journal.OperationId:N}");
        for (int i = 0; i < journal.Steps.Length; i++)
            Equal(journal.Steps[i].CopyHash!, Integrity.HashFile(RestoreJournal.CopyPath(archived, i)));
        Original(fixture);
    }

    private static async Task RecoveryLockOrder(string root)
    {
        foreach (bool newOperation in new[] { false, true })
        {
            var fixture = await SeedCrashFixture(Sub(root, newOperation.ToString()));
            await KillAt(fixture.Root, "sqlite-after");
            string path = Path.Combine(fixture.Root, "target.lock");
            fixture.Db.CoordinateRecovery = () =>
            {
                // Successful probe proves Recover has yet to take the gate.
                using var freeGate = fixture.Gate.EnterExclusive();
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            };
            Guid replacement = Guid.Empty;
            fixture.Coordinator.Checkpoint = (point, _) =>
            {
                if (point != RestorePoint.BeforeRecoveryGate) return;
                Throws<IOException>(() => new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose());
                using var freeGate = fixture.Gate.EnterExclusive();
                var journal = RestoreJournal.Read(fixture.Gate.Pending);
                replacement = newOperation ? Guid.NewGuid() : journal.OperationId;
                (journal with { OperationId = replacement, State = JournalState.RollingBack }).Write(fixture.Gate.Pending);
                RestoreJournal.WriteMarker(fixture.Gate.Active, replacement);
            };
            var mismatched = fixture.Coordinator.Recover();
            Outcome(RestoreOutcome.Blocked, mismatched);
            Check(mismatched.Failure is RestoreEvidenceMismatchException);
            Equal(replacement, RestoreJournal.ReadMarker(fixture.Gate.Active));
            Equal(JournalState.RollingBack, RestoreJournal.Read(fixture.Gate.Pending).State);
            Equal("sqlite new", fixture.Db.ReadItems().Single().Name);
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        }
    }

    private static async Task DeferredRecovery(string root)
    {
        var fixture = await SeedCrashFixture(Sub(root, "sharing"));
        await KillAt(fixture.Root, "sqlite-after");
        var journal = RestoreJournal.Read(fixture.Gate.Pending);
        string copy = RestoreJournal.CopyPath(fixture.Gate.Pending, 0);
        using (new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.None))
            Deferred(fixture, journal);
        Equal("sqlite new", fixture.Db.ReadItems().Single().Name);
        File.AppendAllText(copy, "foreign bytes");
        Outcome(RestoreOutcome.Blocked, fixture.Coordinator.Recover());
        Equal(JournalState.Blocked, RestoreJournal.Read(fixture.Gate.Pending).State);
        Equal("sqlite new", fixture.Db.ReadItems().Single().Name);

        fixture = await SeedCrashFixture(Sub(root, "sqlite"));
        await KillAt(fixture.Root, "sqlite-after");
        journal = RestoreJournal.Read(fixture.Gate.Pending);
        fixture.Db.BeforeRead = () => throw new Microsoft.Data.Sqlite.SqliteException("Injected truncation error", 10, 1546);
        Deferred(fixture, journal);
        fixture.Db.BeforeRead = null;
        Outcome(RestoreOutcome.RolledBack, fixture.Coordinator.Recover());
        Original(fixture);

        static void Deferred(Fixture pending, RestoreJournal journal)
        {
            var result = pending.Coordinator.Recover();
            Outcome(RestoreOutcome.Deferred, result);
            Check(result.RequiresRecovery);
            Equal(journal.OperationId, RestoreJournal.ReadMarker(pending.Gate.Active));
            Equal(journal.State, RestoreJournal.Read(pending.Gate.Pending).State);
            Throws<IOException>(() => pending.Gate.EnterWriter());
        }
    }

    private static async Task Cancellation(string root)
    {
        foreach (var checkpoint in new[] { RestorePoint.BeforeApply, RestorePoint.AfterApply, RestorePoint.AfterApplied })
        {
            var fixture = await SeedCrashFixture(Sub(root, checkpoint.ToString()));
            using var cancelled = new CancellationTokenSource();
            var plan = fixture.Preview(RestoreMode.Replace, ["First", "Second"]);
            Throws<OperationCanceledException>(() => fixture.Coordinator.Apply(plan, plan.ConfirmationHash, new(true)));
            fixture.Coordinator.Checkpoint = (point, index) =>
            {
                if (point == checkpoint && index == 0) cancelled.Cancel();
            };
            var result = fixture.Coordinator.Apply(plan, plan.ConfirmationHash, cancelled.Token);
            Equal(RestoreOutcome.RolledBack, result.Outcome);
            Check(result.Failure is OperationCanceledException);
            Original(fixture);
        }
    }

    private static Task CopyPreservesLocalReferences(string root)
    {
        var source = Item(A, "local");
        var referencing = Item(B, "unchanged") with { References = [A] };
        var preview = RestoreGraph.Plan("file", [source, referencing], [Item(A, "incoming"), referencing],
            RestoreMode.Merge, [CopyChoice()], new([]));
        Check(preview.Conflicts.Count == 0);
        Equal(A, preview.Candidate.Single(item => item.Id == B).References.Single());
        Equal(RestoreChangeKind.Preserved, preview.Changes.Single(change => change.ItemId == B).Kind);
        Equal("local", preview.Candidate.Single(item => item.Id == A).Name);
        Equal("incoming copy", preview.Candidate.Single(item => item.Id == D).Name);
        return Task.CompletedTask;
    }

    private static Task CopyRemapsImportedReferences(string root)
    {
        var local = Item(B, "local reference") with { References = [A] };
        var replacement = local with { Value = "replacement" };
        var addition = Item(C, "new reference") with { References = [A] };
        var preview = RestoreGraph.Plan("file", [Item(A, "local"), local], [Item(A, "incoming"), addition, replacement],
            RestoreMode.Merge, [CopyChoice(), new(new("file", B, RestoreConflictKind.Identity), RestoreChoice.UseIncoming)], new([]));
        Check(preview.Conflicts.Count == 0);
        Equal(D, preview.Candidate.Single(item => item.Id == C).References.Single());
        Equal(D, preview.Candidate.Single(item => item.Id == B).References.Single());
        Equal(RestoreChangeKind.Added, preview.Changes.Single(change => change.ItemId == C).Kind);
        Equal(RestoreChangeKind.Changed, preview.Changes.Single(change => change.ItemId == B).Kind);
        return Task.CompletedTask;
    }

    private static Task PathCollisionOrder(string root)
    {
        foreach (bool reversed in new[] { false, true })
        {
            var preview = PlanPathCollision(reversed, resolve: false);
            Equal(new ConflictKey("file", B, RestoreConflictKind.Path, A), preview.Conflicts.Single().Key);
        }
        return Task.CompletedTask;
    }

    private static Task PathCollisionResolution(string root)
    {
        foreach (bool reversed in new[] { false, true })
        {
            var preview = PlanPathCollision(reversed, resolve: true);
            Check(preview.Conflicts.Count == 0);
            Equal(@"D:\Data\shared", preview.Candidate.Single(item => item.Id == A).Path!.Value);
            Equal(@"D:\Data\renamed", preview.Candidate.Single(item => item.Id == B).Path!.Value);
            Equal(@"D:\Other\untouched", preview.Candidate.Single(item => item.Id == C).Path!.Value);
            Equal(RestoreChangeKind.Preserved, preview.Changes.Single(change => change.ItemId == A).Kind);
            Equal(RestoreChangeKind.Preserved, preview.Changes.Single(change => change.ItemId == C).Kind);
            Equal(RestoreChangeKind.Changed, preview.Changes.Single(change => change.ItemId == B).Kind);
        }
        return Task.CompletedTask;
    }

    private static RestoreResolution CopyChoice() =>
        new(new("file", A, RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, Name: "incoming copy", Id: D);

    private static GraphPreview PlanPathCollision(bool reversed, bool resolve)
    {
        var occupied = Item(A, "occupant", @"D:\Data\shared");
        var changed = Item(B, "changed", @"D:\Data\previous");
        var untouched = Item(C, "untouched", @"D:\Other\untouched");
        RestoreItem[] local = reversed ? [changed, occupied, untouched] : [occupied, changed, untouched];
        var incoming = changed with { Path = new(@"C:\Imported\shared") };
        RestoreResolution replacement = new(new("file", B, RestoreConflictKind.Identity), RestoreChoice.UseIncoming);
        RestoreResolution mapping = new(new("file", B, RestoreConflictKind.Path, A), RestoreChoice.RemapItemPath,
            Path: new(@"D:\Data\renamed"));
        return RestoreGraph.Plan("file", local, [incoming], RestoreMode.Merge,
            resolve ? [replacement, mapping] : [replacement], new([Rule(@"C:\Imported", @"D:\Data")]));
    }

    private static async Task<Fixture> SeedCrashFixture(string root)
    {
        var fixture = new Fixture(root);
        fixture.First.Seed(Item(A, "first original"));
        fixture.Second.Seed(Item(B, "second original"));
        fixture.Db.Seed(Item(C, "sqlite original"));
        await fixture.Backup([Item(A, "first new")], [Item(B, "second new")], [Item(C, "sqlite new")]);
        return fixture;
    }

    private static void Original(Fixture fixture)
    {
        Equal("first original", fixture.First.ReadItems().Single().Name);
        Equal("second original", fixture.Second.ReadItems().Single().Name);
        Equal("sqlite original", fixture.Db.ReadItems().Single().Name);
    }

    private static async Task KillAt(string root, string scenario)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            RedirectStandardInput = true, CreateNoWindow = true
        };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(Program).Assembly.Location);
        start.ArgumentList.Add("--child");
        start.ArgumentList.Add(root);
        start.ArgumentList.Add(scenario);
        using var child = Process.Start(start)!;
        try
        {
            string? reply = await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15));
            if (reply != "kill-here")
                throw new InvalidOperationException("Child missed checkpoint. " + await child.StandardError.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(5)));
            child.Kill();
            // HasExited and WaitForExitAsync trust the exit code that TerminateProcess sets first.
            // Only the process handle is signalled after Windows released its handles and mapped views.
            Check(child.WaitForExit(10_000));
            Check(child.ExitCode != 0);
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill();
                Check(child.WaitForExit(10_000));
            }
        }
    }

    private static void RunChild(string root, string scenario)
    {
        if (scenario == "mapped-view")
        {
            // Mirrors a SQLite writer that dies while its WAL index (-shm) is mapped.
            var file = new FileStream(Path.Combine(root, "mapped.bin"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.ReadWrite);
            file.SetLength(MappedBytes);
            var map = MemoryMappedFile.CreateFromFile(file, null, MappedBytes, MemoryMappedFileAccess.ReadWrite, HandleInheritability.None, leaveOpen: true);
            var view = map.CreateViewAccessor();
            view.Write(0, 1L);
            view.Flush();
            Console.WriteLine("kill-here");
            Console.Out.Flush();
            Console.ReadLine();
            GC.KeepAlive(view);
            throw new InvalidOperationException("Parent must terminate the child at this checkpoint.");
        }
        var fixture = new Fixture(root);
        void Ready()
        {
            Console.WriteLine("kill-here");
            Console.Out.Flush();
            Console.ReadLine();
            throw new InvalidOperationException("Parent must terminate the child at this checkpoint.");
        }
        if (scenario == "sqlite-before") fixture.Db.BeforeCommit = Ready;
        if (scenario == "sqlite-after") fixture.Db.AfterCommit = Ready;
        fixture.Coordinator.Checkpoint = (point, i) =>
        {
            if (scenario == "file-before" && point == RestorePoint.BeforeApply && i == 0 ||
                scenario == "file-after" && point == RestorePoint.AfterApply && i == 0 ||
                scenario == "recover-before-undo" && point == RestorePoint.BeforeUndo && i == 2 ||
                scenario == "recover-after-undo" && point == RestorePoint.AfterUndo && i == 2 ||
                scenario == "committed" && point == RestorePoint.AfterTerminal ||
                scenario == "archived" && point == RestorePoint.AfterArchive)
                Ready();
        };
        if (scenario.StartsWith("recover-", StringComparison.Ordinal)) fixture.Coordinator.Recover();
        else fixture.Apply(fixture.Preview(RestoreMode.Replace, ["First", "Second", "Db"]));
    }

    private static string Sub(string root, string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;
    private static RestoreItem Item(Guid id, string name, string? path = null) =>
        new(id, name, "synthetic", path is null ? null : new WindowsAbsolutePath(path), []);
    private static PathRule Rule(string from, string to) => new(new(from), new(to));

    private static void SameBytes(byte[] expected, string path) => Check(expected.AsSpan().SequenceEqual(File.ReadAllBytes(path)));
    private static void Check(bool success)
    {
        if (!success) throw new InvalidOperationException("Assertion failed.");
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }

    private static void Outcome(RestoreOutcome expected, RestoreResult result)
    {
        if (result.Outcome != expected)
            throw new InvalidOperationException($"Expected {expected}, got {result.Outcome}.", result.Failure);
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private static void ThrowsFile(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return; }
        throw new InvalidOperationException("Expected a file failure.");
    }

    private sealed class Fixture
    {
        public Fixture(string root)
        {
            Root = root;
            Gate = new(Path.Combine(root, "private")) { ExclusiveWait = TimeSpan.FromMilliseconds(500) };
            First = new("First", "a-file", Path.Combine(root, "first.json"));
            Second = new("Second", "b-file", Path.Combine(root, "second.json"));
            Db = new("Db", "c-db", Path.Combine(root, "catalog.db"));
            Planner = new(Engine([], [], []), [First, Second, Db]);
            Coordinator = new(Gate, Planner);
        }

        public string Root { get; }
        public string BackupPath => Path.Combine(Root, "portable.json");
        public RestoreGate Gate { get; }
        public FileTarget First { get; }
        public FileTarget Second { get; }
        public SqliteTarget Db { get; }
        public RestorePlanner Planner { get; }
        public RestoreCoordinator Coordinator { get; }

        public async Task Backup(RestoreItem[]? first = null, RestoreItem[]? second = null, RestoreItem[]? db = null) =>
            await Engine(first ?? [], second ?? [], db ?? []).ExportManualAsync(BackupPath);

        public RestorePlan Preview(RestoreMode mode, string[] ids, RestoreResolution[]? choices = null, IEnumerable<PathRule>? paths = null) =>
            Planner.Preview(File.ReadAllBytes(BackupPath), ids, mode, choices, paths);
        public RestoreResult Apply(RestorePlan plan) => Coordinator.Apply(plan, plan.ConfirmationHash);

        private static BackupEngine Engine(RestoreItem[] first, RestoreItem[] second, RestoreItem[] db) =>
            new(new([Adapter("First", first), Adapter("Second", second), Adapter("Db", db)]));

        private static BackupAdapter Adapter(string id, RestoreItem[] items) =>
            BackupAdapter.Create<Payload>(id, 1, _ => ValueTask.FromResult(new Payload(items)));
    }
}
