using System.Runtime.Versioning;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Restore;

[SupportedOSPlatform("windows")]
internal static class DiskPreviewTests
{
    internal static async Task ClaimContract(string root)
    {
        root = Path.GetFullPath(root);
        var fixture = new Fixture(root, CreateResources(root, 1024));
        string archive = Path.Combine(fixture.Published, "claim.rhbackup");
        await fixture.Engine.ExportV2InternalAsync(archive, Guid.NewGuid());
        var clock = new TestClock();
        await using var preview = await fixture.PreviewAsync(archive, clock: clock);
        var file = preview.Disk.Single().Candidates.First();
        var claim = preview.BeginClaim(preview.ConfirmationHash, default);
        var dispose = preview.DisposeAsync().AsTask();
        try
        {
            clock.Now = clock.Now.AddHours(1);
            await Fail(() => Task.FromResult(preview.BeginClaim(preview.ConfirmationHash, default)));
            await Fail(() => { claim.Check(); return Task.CompletedTask; });
            Require(!dispose.IsCompleted && File.Exists(file.OwnedPath));
        }
        finally { claim.Dispose(); }
        await dispose;
        Require(!File.Exists(file.OwnedPath));

        var step = new JournalStep("Fixture.target", fixture.Live, RestoreRevision.Missing,
            new(true, new string('A', 64)), null);
        var legacy = new RestoreJournal(1, Guid.NewGuid(), preview.ConfirmationHash, JournalState.Prepared, [step]);
        legacy.Write(root);
        Require(RestoreJournal.Read(root).Steps.Single() == step);
        var id = new LocalBackupIdentity(1, 123);
        var current = legacy with { Version = 2, Claim = new(preview.PlanId, preview.Source, id, new(1, 124), false, null),
            Steps = [step with { Swap = new(id, false, 32, preview.ConfirmationHash, SwapPhase.Ready) }] };
        current.Write(root);
        var read = RestoreJournal.Read(root);
        Require(read.Claim == current.Claim && read.Steps.Single() == current.Steps.Single());
        foreach (var bad in new[] { current with { Version = 3 }, current with { Claim = null },
            current with { State = JournalState.Committed }, current with { Steps = [step, step] },
            current with { Steps = [step with { State = StepState.Applied, Swap = current.Steps[0].Swap }] } })
            await Fail(() => { bad.Write(root); return Task.CompletedTask; });
    }

    internal static async Task DiskPreview(string root)
    {
        root = Path.GetFullPath(root);
        var fixture = new Fixture(root, CreateResources(root, 512 * 1024));
        string archive = Path.Combine(fixture.Published, "preview.rhbackup");
        var published = await fixture.Engine.ExportV2InternalAsync(archive, Guid.NewGuid());
        Require(published.Local.State == V2PublicationState.Verified);
        var source = await fixture.Engine.ReadInternalAsync(archive);
        Func<Task<V2RestorePreview>> preview = () => fixture.PreviewAsync(archive);
        var liveProof = ReadProof(fixture.Live);
        var sentinelProof = ReadProof(fixture.Sentinel);

        await using (var plan = await preview())
        {
            Require(plan.Disk is [{ Candidates.Count: 3 }] && !plan.LegacyProjection.CanApply && plan.Components.Count == 2);
            Require(plan.Warnings is [{ Text: V2WarningText.ComponentIncomplete }] && plan.Incomplete);
            Require(plan.UnknownCapacity.Count == 0 && plan.Capacity.Count >= 1 && fixture.Unselected.Reads == 0);
            await fixture.Planner.RevalidateV2Async(plan, plan.ConfirmationHash);
            await Fail(() => fixture.Planner.RevalidateV2Async(plan, new string('A', 64)));
            await Fail(async () => { await using var concurrent = await preview(); });
            await Fail(() => Task.FromResult(new RestoreCoordinator(new RestoreGate(fixture.Recovery), fixture.Planner)
                .Apply(plan.LegacyProjection, plan.LegacyProjection.ConfirmationHash)));

            var candidate = plan.Disk[0].Candidates[0];
            string stagedPath = candidate.OwnedPath, displaced = stagedPath + ".original";
            var bytes = File.ReadAllBytes(stagedPath);
            using (var locked = new FileStream(stagedPath, FileMode.Open, FileAccess.Read, FileShare.None))
                await Fail(() => candidate.ReadAsync((_, _) => Task.FromResult(0), CancellationToken.None));
            File.Move(stagedPath, displaced);
            await Fail(() => fixture.Planner.RevalidateV2Async(plan, plan.ConfirmationHash));
            File.WriteAllBytes(stagedPath, bytes);
            await Fail(() => fixture.Planner.RevalidateV2Async(plan, plan.ConfirmationHash));
            File.Delete(stagedPath);
            File.CreateSymbolicLink(stagedPath, displaced);
            await Fail(() => fixture.Planner.RevalidateV2Async(plan, plan.ConfirmationHash));
            File.Delete(stagedPath);
            File.Move(displaced, stagedPath);
            bytes[0] ^= 1;
            File.WriteAllBytes(stagedPath, bytes);
            await Fail(() => fixture.Planner.RevalidateV2Async(plan, plan.ConfirmationHash));
            bytes[0] ^= 1;
            File.WriteAllBytes(stagedPath, bytes);

            using (var sourceLock = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.None))
                await Fail(() => fixture.Planner.RevalidateV2Async(plan, plan.ConfirmationHash));
            byte[] archiveBytes = File.ReadAllBytes(archive);
            File.Move(archive, archive + ".original");
            File.WriteAllBytes(archive, archiveBytes);
            await Fail(() => fixture.Planner.RevalidateV2Async(plan, plan.ConfirmationHash));
            File.Delete(archive);
            File.Move(archive + ".original", archive);
            fixture.Target.ChangeReportedRevision = true;
            await Fail(() => fixture.Planner.RevalidateV2Async(plan, plan.ConfirmationHash));
            fixture.Target.ChangeReportedRevision = false;
            fixture.Target.Dependencies = ["Other.target"];
            await Fail(() => fixture.Planner.RevalidateV2Async(plan, plan.ConfirmationHash));
            fixture.Target.Dependencies = [];
            await fixture.Planner.RevalidateV2Async(plan, plan.ConfirmationHash);
            Require(candidate.Seal.Length == bytes.Length && fixture.Unselected.Reads == 0 && ReadProof(fixture.Live) == liveProof);
        }
        Require(!Directory.EnumerateFiles(fixture.Stage, "candidate-*").Any());

        string corrupted = Path.Combine(root, "corrupt.rhbackup");
        fixture.Target.Dependencies = ["Other.target"];
        await Fail(async () => { await using var missingDependency = await preview(); });
        fixture.Target.Dependencies = [];
        byte[] raw = File.ReadAllBytes(archive);
        var index = ZipPreflight.Read(new MemoryStream(raw), Budgets.Internal, CancellationToken.None);
        string unused = source.Components.Single(component => component.Id == "Other").Files.Single().Entry;
        raw[checked((int)index.Members[unused].DataOffset)] ^= 1;
        File.WriteAllBytes(corrupted, raw);
        int readsBeforeInvalid = fixture.Target.Reads;
        await Fail(async () => { await using var bad = await fixture.PreviewAsync(corrupted); });
        Require(fixture.Target.Reads == readsBeforeInvalid && !Directory.EnumerateFiles(fixture.Stage, "candidate-*").Any());
        await Fail(async () => { await using var merge = await fixture.PreviewAsync(archive, mode: RestoreMode.Merge); });
        await Fail(async () => { await using var omitted = await fixture.Planner.PreviewV2Async(archive, fixture.Stage,
            fixture.Recovery, ["Fixture"], RestoreMode.Replace, omitTargets: [fixture.Target.TargetId]); });
        await Fail(async () => { await using var unknown = await fixture.Planner.PreviewV2Async(archive, fixture.Stage,
            fixture.Recovery, ["Unknown"], RestoreMode.Replace); });
        using (var cancel = new CancellationTokenSource())
            await Fail(async () =>
            {
                await using var cancelled = await fixture.PreviewAsync(archive, token: cancel.Token,
                    progress: bytes => { if (bytes >= V2Reader.BufferSize) cancel.Cancel(); });
            });
        await Fail(async () => { await using var noSpace = await fixture.PreviewAsync(archive,
            volumes: _ => new RestoreVolume("full", DiskRestoreWorkspace.ReserveBytes)); });
        bool consumedSpace = false;
        await Fail(async () =>
        {
            await using var noSpace = await fixture.PreviewAsync(archive,
                volumes: _ => new RestoreVolume("changing", consumedSpace ? DiskRestoreWorkspace.ReserveBytes : 20 * Budgets.GiB),
                progress: bytes => { if (bytes >= V2Reader.BufferSize) consumedSpace = true; });
        });
        Require(consumedSpace && ReadProof(fixture.Sentinel) == sentinelProof);
        Require(!Directory.EnumerateFiles(fixture.Stage, "candidate-*").Any());

        var clock = new TestClock();
        bool advanced = false;
        await using (var slow = await fixture.PreviewAsync(archive, clock: clock, progress: _ =>
        {
            if (!advanced) clock.Elapsed += TimeSpan.FromMinutes(45);
            advanced = true;
        }))
        {
            Require(advanced);
            clock.Now = clock.Now.AddHours(8);
            clock.Elapsed += TimeSpan.FromMinutes(29);
            using var claim = slow.BeginClaim(slow.ConfirmationHash, default);
            clock.Elapsed += TimeSpan.FromMinutes(60);
            claim.Check();
            clock.Elapsed += TimeSpan.FromMinutes(61);
            await Fail(() => { claim.Check(); return Task.CompletedTask; });
        }
        await Fail(() => fixture.PreviewAsync(archive, clock: clock, progress: _ => clock.Elapsed += TimeSpan.FromHours(3)));
        await using (var expiring = await fixture.PreviewAsync(archive, clock: clock))
        {
            clock.Now = clock.Now.AddHours(-1);
            clock.Elapsed += TimeSpan.FromMinutes(30);
            await Fail(() => fixture.Planner.RevalidateV2Async(expiring, expiring.ConfirmationHash));
        }
        await using (var racing = await preview())
        {
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var reader = racing.Disk[0].Candidates[0].ReadAsync(async (file, ct) =>
            {
                started.SetResult();
                await done.Task.WaitAsync(ct);
                return file.ReadByte();
            }, CancellationToken.None);
            await started.Task;
            var dispose = racing.DisposeAsync().AsTask();
            Require(!dispose.IsCompleted);
            done.SetResult();
            Require(await reader >= 0);
            await dispose;
            await Fail(() => fixture.Planner.RevalidateV2Async(racing, racing.ConfirmationHash));
        }

        await using (var replaced = await preview())
        {
            string requested = replaced.Disk[0].Candidates[0].OwnedPath;
            File.Move(requested, requested + ".original");
            File.WriteAllBytes(requested, [0x42]);
            await replaced.DisposeAsync();
            Require(!replaced.CleanupComplete && File.ReadAllBytes(requested).SequenceEqual(new byte[] { 0x42 }));
        }
        Require(ReadProof(fixture.Live) == liveProof && ReadProof(fixture.Sentinel) == sentinelProof && fixture.Unselected.Reads == 0);
        Capacity(root);
        Console.WriteLine("04B source, selective staging, identity, confirmation, capacity, lifecycle, no-apply and sentinels passed.");
    }

    internal static async Task Child(string root, string point)
    {
        Require(Path.IsPathFullyQualified(root) && point is "staging" or "bound" &&
            File.ReadAllText(Path.Combine(root, "preview-child.marker")) == point);
        var engine = new BackupEngine(new(new[] { "Fixture", "Other" }.Select(id =>
            BackupAdapter.Create(id, 1, _ => ValueTask.FromResult(new { resources = Array.Empty<string>() }))).ToArray()));
        string recovery = Path.Combine(root, "recovery");
        var planner = new RestorePlanner(engine, [new FixtureTarget("Fixture", Path.Combine(root, "live.bin"), recovery)]);
        await using var preview = await planner.PreviewV2Async(Path.Combine(root, "published", "restart.rhbackup"),
            Path.Combine(root, "staging"), recovery, ["Fixture"], RestoreMode.Replace,
            progress: bytes => { if (point == "staging" && bytes >= V2Reader.BufferSize) Pause("staging"); });
        Pause("bound " + preview.ConfirmationHash);

        static void Pause(string proof)
        {
            Console.WriteLine(proof);
            Console.Out.Flush();
            Thread.Sleep(TimeSpan.FromSeconds(60));
            throw new TimeoutException();
        }
    }

    internal static async Task DiskPreviewRestart(string root)
    {
        root = Path.GetFullPath(root);
        var fixture = new Fixture(root, CreateResources(root, 512 * 1024));
        string archive = Path.Combine(fixture.Published, "restart.rhbackup");
        Require((await fixture.Engine.ExportV2InternalAsync(archive, Guid.NewGuid())).Local.State == V2PublicationState.Verified);
        var live = ReadProof(fixture.Live);
        foreach (var point in new[] { "staging", "bound" })
        {
            File.WriteAllText(Path.Combine(root, "preview-child.marker"), point);
            var before = Directory.GetFiles(fixture.Stage, "candidate-*");
            var start = new ProcessStartInfo(Environment.ProcessPath!)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                start.ArgumentList.Add(typeof(DiskPreviewTests).Assembly.Location);
            start.ArgumentList.Add(root);
            start.ArgumentList.Add("--v2-04-preview-child");
            start.ArgumentList.Add(point);
            using var child = Process.Start(start)!;
            string line;
            try
            {
                line = await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)) ?? "";
                Require(point == "bound" ? line.StartsWith("bound ") && line.Length == 70 : line == point);
            }
            finally
            {
                if (!child.HasExited) child.Kill();
                await child.WaitForExitAsync();
            }
            // Windows can signal process exit while file cleanup is still completing.
            // Wait for this child's lease only. Production preview still fails closed.
            var elapsed = Stopwatch.StartNew();
            while (true)
            {
                try
                {
                    using var lease = LocalBackupFile.OpenExclusiveLease(Path.Combine(fixture.Stage, ".v2-preview.lock"));
                    break;
                }
                catch (IOException error) when (error.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode: 32 }
                    && elapsed.Elapsed < TimeSpan.FromSeconds(5))
                {
                    await Task.Delay(50);
                }
            }
            var old = Directory.GetFiles(fixture.Stage, "candidate-*").ToDictionary(path => path, ReadProof);
            Require(old.Count > before.Length);
            await using (var fresh = await fixture.PreviewAsync(archive))
            {
                Require(fresh.HasUnclaimedEntries && fresh.Disk.Single().Candidates.All(item => !old.ContainsKey(item.OwnedPath)));
                if (point == "bound")
                    await Fail(() => fixture.Planner.RevalidateV2Async(fresh, line[6..]));
                await fixture.Planner.RevalidateV2Async(fresh, fresh.ConfirmationHash);
            }
            Require(old.All(pair => ReadProof(pair.Key) == pair.Value) && ReadProof(fixture.Live) == live);
        }
    }

    private static void Capacity(string root)
    {
        string a = Path.Combine(root, "A"), b = Path.Combine(root, "B");
        const long gi = Budgets.GiB;
        PreviewSpaceDemand[] demands = [new(a, 5 * gi, PreviewSpaceKind.Candidate, true),
            new(a, 5 * gi, PreviewSpaceKind.Protection), new(b, 5 * gi, PreviewSpaceKind.Publication)];
        RestoreVolume Space(string path) => new(path, 7 * gi);
        var result = PreviewCapacity.Check(demands, Space, 2 * gi);
        Require(result.Count == 2 && result.Single(volume => volume.Volume == a).Existing == 5 * gi);
        Reject(() => PreviewCapacity.Check(demands, path => new(path, 7 * gi - 1), 2 * gi));
        Reject(() => PreviewCapacity.Check([new(a, long.MaxValue, PreviewSpaceKind.Protection),
            new(a, 1, PreviewSpaceKind.Working)], Space, 0));
        Reject(() => PreviewCapacity.Check([new(a, -1, PreviewSpaceKind.ImportedSource)], Space, 0));
        Reject(() => PreviewCapacity.Check(demands, _ => new("", -1), 0));

        static void Reject(Action action)
        {
            try { action(); }
            catch (Exception error) when (error is IOException or InvalidDataException) { return; }
            throw new InvalidOperationException("Expected capacity rejection.");
        }
    }

    internal static BinaryBackupFile[] CreateResources(string root, long length, CancellationToken token = default)
    {
        string sources = Path.Combine(root, "resources");
        CreatePrivate(sources);
        var first = Generate(Path.Combine(sources, "document.bin"), "document", length, false, token);
        var second = Generate(Path.Combine(sources, "extra.bin"), "extra", 32_000, true);
        var third = Generate(Path.Combine(sources, "empty.bin"), "empty", 0, false);
        return [first, second, third];
    }

    private static BinaryBackupFile Generate(string path, string id, long length, bool compress, CancellationToken token = default)
    {
        using var file = LocalBackupFile.CreateOwned(path);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] block = new byte[128 * 1024];
        if (!compress)
            new Random(224).NextBytes(block);
        long left = length;
        while (left != 0)
        {
            token.ThrowIfCancellationRequested();
            int count = (int)Math.Min(left, block.Length);
            file.Write(block.AsSpan(0, count));
            sha.AppendData(block.AsSpan(0, count));
            left -= count;
        }
        file.Flush(flushToDisk: true);
        return new(id, Path.GetFileName(path), file.Length, LocalBackupFile.Identify(file.SafeFileHandle, path),
            Convert.ToHexStringLower(sha.GetHashAndReset()), compress);
    }

    internal sealed class Fixture
    {
        internal BackupEngine Engine { get; }
        internal RestorePlanner Planner { get; }
        internal FixtureTarget Target { get; }
        internal FixtureTarget Unselected { get; }
        internal string Stage { get; }
        internal string Recovery { get; }
        internal string Live { get; }
        internal string Published { get; }
        internal string Sentinel { get; }
        internal BinaryBackupFile UnusedSource { get; }

        internal Fixture(string root, BinaryBackupFile[] resources, params BackupAdapter[] additional)
        {
            Stage = Path.Combine(root, "staging");
            Recovery = Path.Combine(root, "recovery");
            Published = Path.Combine(root, "published");
            Live = Path.Combine(root, "live.bin");
            Sentinel = Path.Combine(root, "sentinel.bin");
            CreatePrivate(Stage);
            CreatePrivate(Recovery);
            CreatePrivate(Published);
            File.WriteAllBytes(Live, [7, 9]);
            File.WriteAllBytes(Sentinel, [42]);
            string source = Path.Combine(root, "resources");
            UnusedSource = Generate(Path.Combine(source, "unused.bin"), "unused", 256, false);
            var adapter = BackupAdapter.Create("Fixture", 1, _ => ValueTask.FromResult(new Payload([])))
                .WithFiles(_ => ValueTask.FromResult(Snapshot(resources, [new("fixture.partial")])));
            var other = BackupAdapter.Create("Other", 1, _ => ValueTask.FromResult(new Payload([])))
                .WithFiles(_ => ValueTask.FromResult(Snapshot([UnusedSource], [])));
            Engine = new BackupEngine(new([adapter, other, .. additional]));
            Target = new FixtureTarget("Fixture", Live, Recovery);
            Unselected = new FixtureTarget("Other", Sentinel, Recovery);
            Planner = new RestorePlanner(Engine, [Target, Unselected]);

            BinaryBackupSnapshot Snapshot(BinaryBackupFile[] files, BackupCaptureWarning[] warnings) =>
                BinaryBackupSnapshot.Create(source, JsonSerializer.SerializeToElement(new
                { resources = files.Select(file => file.Id) }), files, warnings, new Lease(), () => true);
        }

        internal Task<V2RestorePreview> PreviewAsync(string archive, RestoreMode mode = RestoreMode.Replace,
            CancellationToken token = default, Action<long>? progress = null, TimeProvider? clock = null,
            Func<string, RestoreVolume>? volumes = null) =>
            Planner.PreviewV2Async(archive, Stage, Recovery, ["fixture"], mode, token: token, progress: progress,
                clock: clock, volumes: volumes);

        private sealed record Payload(string[] Resources);
        private sealed class Lease : IDisposable { public void Dispose() { } }
    }

    internal class FixtureTarget(string component, string live, string recovery) : IDiskPreviewTarget
    {
        public string ComponentId => component;
        public string TargetId => component + ".target";
        public virtual string StorageIdentity => live;
        internal int Reads;
        internal bool ChangeReportedRevision;
        internal double PlanningSeconds;
        internal string[] Dependencies = [];
        public IReadOnlyList<string> PreviewDependencies => Dependencies;

        public virtual RestoreRevision ReadRevision()
        {
            Reads++;
            return new(true, ChangeReportedRevision ? "changed" : Integrity.HashFile(live));
        }

        public virtual async Task<DiskTargetProjection> PlanDiskAsync(BackupComponent input, RestoreMode mode,
            IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths, IReadOnlyList<DiskRestoreCandidate> candidates,
            string recoveryRoot, CancellationToken token)
        {
            if (mode != RestoreMode.Replace)
                throw new InvalidDataException("This synthetic file-set domain only supports Replace.");
            var elapsed = Stopwatch.StartNew();
            string?[] logical = input.Payload.GetProperty("resources").EnumerateArray().Select(id => id.GetString()).ToArray();
            Require(logical.Order().SequenceEqual(candidates.Select(item => item.Seal.LogicalId).Order()));
            foreach (var candidate in candidates)
                await candidate.ReadAsync((file, _) => Task.FromResult(file.Length), token);
            PlanningSeconds = elapsed.Elapsed.TotalSeconds;
            return new(ReadRevision(), [], [],
                [new(live, 2, PreviewSpaceKind.Original, AlreadyAllocated: true),
                    new(recovery, 2, PreviewSpaceKind.Protection),
                    new(live, candidates.Sum(file => file.Seal.Length), PreviewSpaceKind.Publication)]);
        }

        public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
            PathRemapper paths) => throw new InvalidOperationException("Binary data has no legacy projection.");
        public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) => throw new NotSupportedException();
        public long Preflight(ReadOnlyMemory<byte> candidate) => throw new NotSupportedException();
        public void CreateRecoveryCopy(string path) => throw new NotSupportedException();
        public void VerifyRecoveryCopy(string path, RestoreRevision original) => throw new NotSupportedException();
        public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId) => throw new NotSupportedException();
        public void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original) => throw new NotSupportedException();
    }

    internal static void CreatePrivate(string path)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var acl = new DirectorySecurity();
        acl.SetOwner(identity.User!);
        acl.SetAccessRuleProtection(true, false);
        acl.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(path).Create(acl);
    }

    private static (LocalBackupIdentity Identity, string Digest) ReadProof(string path)
    {
        using var file = File.OpenRead(path);
        return (LocalBackupFile.Identify(file.SafeFileHandle, path), Convert.ToHexString(SHA256.HashData(file)));
    }

    private static async Task Fail(Func<Task> action)
    {
        try { await action(); }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or OperationCanceledException)
        { return; }
        throw new Exception("Expected preview rejection.");
    }

    internal static void Require(bool condition)
    {
        if (!condition)
            throw new Exception("Disk preview assertion failed.");
    }

    private sealed class TestClock : TimeProvider
    {
        internal TimeSpan Elapsed { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Elapsed.Ticks;
        internal DateTimeOffset Now { get; set; } = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
