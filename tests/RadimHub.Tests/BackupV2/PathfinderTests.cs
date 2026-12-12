using RadimHub.Shell.BackupV2;
using System.Diagnostics;
using RadimHub.Backup;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Restore;

// No registration in HubComponents or the UI. Only the synthetic profile and its restart path use this bridge.
internal static partial class BackupLab
{
    private sealed class Pathfinder : IRestoreTarget, IReadOnlyPreviewCapacity
    {
        private readonly RozcestnikLocation _location;
        private readonly RozcestnikRestoreTarget _target;
        private readonly LocalBackupIdentity _file;
        public string LivePath => _location.FilePath;
        public string StorageIdentity => _target.StorageIdentity;
        public string ComponentId => _target.ComponentId;
        public string TargetId => _target.TargetId;

        internal Pathfinder(V2Context lab) : this(lab.Target) => lab.RequireTarget(LivePath);
        internal Pathfinder(PrivateBackupDirectory restarted) : this(restarted.Path) { }

        private Pathfinder(string directory)
        {
            _location = RozcestnikLocation.Of(Path.Combine(directory, "links.json"));
            _target = new(_location);
            using var file = BackupContentReader.OpenStableFile(LivePath);
            _file = LocalBackupFile.Identify(file.SafeFileHandle, LivePath);
        }

        private long Verify(RestoreRevision original)
        {
            using var file = BackupContentReader.OpenStableFile(LivePath);
            if (_file != LocalBackupFile.Identify(file.SafeFileHandle, LivePath) || ReadRevision() != original)
                throw new RestorePlanChangedException();
            return file.Length;
        }

        public IReadOnlyList<PreviewSpaceDemand> EstimatePreviewSpace(ReadOnlyMemory<byte> candidate,
            RestoreRevision original, string recoveryRoot)
        {
            long length = Verify(original);
            return [new(LivePath, length, PreviewSpaceKind.Original, true),
                new(recoveryRoot, length, PreviewSpaceKind.Protection),
                new(LivePath, checked(candidate.Length * 2L), PreviewSpaceKind.Publication)];
        }

        public IDisposable AcquireCoordination(RestoreRevision original) => RozcestnikLease.Acquire(_location.MutexName);
        public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
            PathRemapper paths) => _target.Plan(input, mode, resolutions, paths);
        public RestoreRevision ReadRevision() => _target.ReadRevision();
        public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) =>
            _target.ExpectedRevision(candidate, operationId);
        public long Preflight(ReadOnlyMemory<byte> candidate) => _target.Preflight(candidate);
        public void CreateRecoveryCopy(string path) => _target.CreateRecoveryCopy(path);
        public void VerifyRecoveryCopy(string path, RestoreRevision original) => _target.VerifyRecoveryCopy(path, original);
        public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId)
        {
            Verify(original);
            _target.Apply(candidate, original, operationId);
        }
        public void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original) =>
            _target.RestoreOriginal(copy, expected, original);
    }

    private static async Task PathfinderTests(bool child)
    {
        foreach (var mode in new[] { RestoreMode.Replace, RestoreMode.Merge })
        foreach (string test in new[] { "rollback", "commit", "identity", "revision", "lock" })
        {
            using var lab = Lab.Create();
            string source = Path.Combine(lab.Source, "links.json");
            string target = Path.Combine(lab.Target, "links.json");
            RozcestnikIntegrationTests.CreateFile(source);
            var original = File.ReadAllBytes(source);
            File.WriteAllText(target, System.Text.Encoding.UTF8.GetString(original).Replace("calc.exe", "other.exe"));
            original = File.ReadAllBytes(target);
            Reject(() => lab.RequireTarget(source));
            string[] ids = [BackupComponentIds.Rozcestnik];
            var selection = lab.InspectSelection(ids);
            Require((await lab.Publish(selection, true, null)).State == V2PublicationState.Verified, "export");
            await lab.Verify(selection.File, default);
            var bridge = new Pathfinder(lab);
            var gate = new RestoreGate(lab.Recovery);
            var planner = new RestorePlanner(new BackupEngine(new([RozcestnikTransfer.Backup(target)])), [bridge]);
            var coordinator = new RestoreCoordinator(gate, planner);
            RestoreResolution[] choices;
            await using (var draft = await planner.PreviewV2Async(selection.File, lab.Stage, lab.Recovery, ids, mode))
                choices = draft.LegacyProjection.Preview.SelectMany(t => t.Conflicts)
                    .Select(c => new RestoreResolution(c.Key, RestoreChoice.UseIncoming)).ToArray();
            await using var plan = await planner.PreviewV2Async(selection.File, lab.Stage, lab.Recovery, ids, mode, resolutions: choices);
            Require(!plan.Incomplete && plan.Omitted.Count == 0 && plan.UnknownCapacity.Count == 0 && plan.LegacyProjection.PreviewOnly &&
                plan.LegacyProjection.Preview.All(t => t.Conflicts.Count == 0), "incomplete " + mode);
            Reject(() => coordinator.ApplyV2(plan, "stale"));
            if (test == "identity")
            {
                File.Move(target, target + ".old");
                File.WriteAllBytes(target, original);
            }
            if (test == "revision") File.AppendAllText(target, " ");
            if (test is "identity" or "revision" or "lock")
            {
                var before = File.ReadAllBytes(target);
                using (test == "lock" ? File.Open(target, FileMode.Open, FileAccess.Read, FileShare.None) : null)
                    Reject(() => coordinator.ApplyV2(plan, plan.ConfirmationHash));
                Require(before.SequenceEqual(File.ReadAllBytes(target)), test);
                continue;
            }
            coordinator.Checkpoint = (point, _) =>
            {
                if (point != RestorePoint.AfterApply) return;
                if (child)
                {
                    Console.WriteLine(Path.GetFileName(lab.Root) + "|" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(original)));
                    Console.Out.Flush();
                    Environment.Exit(73);
                }
                if (test == "rollback") throw new IOException("synthetic rollback");
            };
            var outcome = coordinator.ApplyV2(plan, plan.ConfirmationHash).Transaction;
            Require(outcome.Outcome == (test == "commit" ? RestoreOutcome.Committed : RestoreOutcome.RolledBack),
                mode + " " + test + " " + outcome.Outcome + " " + outcome.Failure);
            Require(test == "commit" ? File.ReadAllText(target).Contains("calc.exe", StringComparison.Ordinal)
                : File.ReadAllBytes(target).SequenceEqual(original), test);
        }
        Require(!child, "missing interruption");
        await PathfinderRestart();
    }

    private static async Task PathfinderRestart()
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
        };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(BackupLab).Assembly.Location);
        start.ArgumentList.Add("--backup-v2-lab");
        start.ArgumentList.Add("pathfinder-child");
        using var child = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await child.WaitForExitAsync(timeout.Token);
        var parts = (await child.StandardOutput.ReadToEndAsync()).Trim().Split('|');
        Require(child.ExitCode == 73 && parts.Length == 2 && parts[0].StartsWith("v2int-", StringComparison.Ordinal) &&
            Guid.TryParseExact(parts[0]["v2int-".Length..], "N", out _), "restart marker");
        string root = Path.Combine(Lab.Output, parts[0]);
        using var anchor = new PrivateBackupDirectory(root);
        using var data = new PrivateBackupDirectory(Path.Combine(root, "target"));
        using var recovery = new PrivateBackupDirectory(Path.Combine(root, "recovery"));
        string path = Path.Combine(data.Path, "links.json");
        var planner = new RestorePlanner(new BackupEngine(new([RozcestnikTransfer.Backup(path)])), [RozcestnikTransfer.Restore(path)]);
        var gate = new RestoreGate(recovery.Path);
        // A restart without the bridge must not attempt rollback with unknown store capacity.
        var blocked = new RestoreCoordinator(gate, planner).Recover();
        Require(blocked is { Outcome: RestoreOutcome.Blocked, Failure: InvalidDataException }, "unqualified restart");
        var qualified = new RestorePlanner(new BackupEngine(new([RozcestnikTransfer.Backup(path)])), [new Pathfinder(data)]);
        var coordinator = new RestoreCoordinator(gate, qualified);
        var result = coordinator.Recover();
        Require(result.Outcome == RestoreOutcome.RolledBack && coordinator.Recover().Outcome == RestoreOutcome.Clean &&
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))) == parts[1],
            "restart " + result.Outcome + " " + result.Failure);
    }
}
