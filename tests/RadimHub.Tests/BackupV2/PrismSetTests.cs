using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Shell.BackupV2;
using RadimHub.Modules.ImageConverter;
using RadimHub.Restore;
using System.Text.Json;

internal static partial class BackupLab
{
    private static PrismRestoreSet PrismStore(string root, Color? color)
    {
        string directory = new HubPaths(root).ModuleDirectory(BackupComponentIds.ImageConverter);
        var set = new PrismRestoreSet(directory);
        foreach (var dir in new[] { set.Library.Root, set.Library.BlobDirectory,
            Path.GetDirectoryName(Path.GetDirectoryName(set.Profiles)!)!, Path.GetDirectoryName(set.Profiles)! })
            RestoreGate.EnsurePrivateRoot(dir, exclusive: true);
        using (File.Open(set.LibraryLock, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None)) { }
        if (color.HasValue)
        {
            using var png = new MemoryStream();
            using var image = new Bitmap(20, 20);
            using (var graphics = Graphics.FromImage(image)) graphics.Clear(color.Value);
            image.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            var machine = new ImageConverterServices(directory);
            var logo = machine.Assets.ImportAsync(png.ToArray(), "logo.png", null, "Logo").GetAwaiter().GetResult();
            Require(logo.Succeeded, "import");
            machine.Profiles!.Create("Overlay", IcdReviewPrismTests.Uses(logo.Asset!.Id));
        }
        return set;
    }

    private static async Task PrismQualification()
    {
        using var lab = Lab.Create();
        var from = PrismStore(lab.Source, Color.Blue);
        var owner = new AutomaticBackups(lab.Engine, lab.Managed);
        var state = owner.MigrateManaged(lab.ProfileId, initialize: true);
        string[] ids = [BackupComponentIds.ImageConverter];
        var plan = DraftPage.Draft(lab.Engine.Registry, ManagedMode.Custom, ids, "24", "2", "64", false) with { Enabled = true };
        owner.ConfigureManaged(lab.ProfileId, state.Revision, plan);
        var run = await owner.CaptureManagedAsync(lab.ProfileId, plan.Id, plan.Revision);
        var item = run.Artifact ?? throw new Exception(run.Outcome.ToString());
        using var ws = QualificationWorkspace.CreateSynthetic(owner, lab.ProfileId, new RestoreGate(lab.Recovery),
            lab.Grant.Parent, lab.Source, lab.Target, lab.Stage, lab.Archives);
        var to = new PrismRestoreSet(ws.Targets);
        foreach (var dir in new[] { to.Library.Root, Path.GetDirectoryName(Path.GetDirectoryName(to.Profiles)!)!,
            Path.GetDirectoryName(to.Profiles)! }) RestoreGate.EnsurePrivateRoot(dir, exclusive: true);
        ws.SeedTarget(to.LibraryLock, []);
        var planner = new RestorePlanner(lab.Engine, to.Targets());
        var coordinator = new RestoreCoordinator(new RestoreGate(ws.Recovery), planner);
        await using var preview = await planner.PreviewV2Async(Path.Combine(lab.Managed, item.Name), ws.Staging,
            ws.Recovery, ids, RestoreMode.Replace);
        var coverage = new ManagedCoverage();
        Require(!coverage.Covers(item), "preview does not qualify");
        coverage.Qualify(coordinator, preview, ws);
        Require(to.Inspect(default).All(revision => revision.Exists) && coverage.Covers(item) &&
            !owner.PersistedCoverage(lab.ProfileId, V2Context.QualificationEnvironment).Covers(item), "session coverage");
        Require(Directory.GetFiles(from.Library.BlobDirectory).Select(Path.GetFileName)
            .SequenceEqual(Directory.GetFiles(to.Library.BlobDirectory).Select(Path.GetFileName)), "asset set");
    }

    private static async Task PrismTransactions()
    {
        using var lab = Lab.Create();
        var from = PrismStore(lab.Source, Color.Blue);
        var to = PrismStore(lab.Target, Color.Red);
        var before = to.Inspect(default);
        string[] ids = [BackupComponentIds.ImageConverter];
        var selection = lab.InspectSelection(ids);
        Require((await lab.Publish(selection, true, null)).State == V2PublicationState.Verified, "export");
        var gate = new RestoreGate(Path.Combine(lab.Stage, "prism-recovery"));
        var planner = new RestorePlanner(lab.Engine, to.Targets());
        var coordinator = new RestoreCoordinator(gate, planner);
        string stage = Path.Combine(lab.Stage, "prism-preview");
        RestoreGate.EnsurePrivateRoot(stage, exclusive: true);
        foreach (var test in new[] { "stale", "lock", "cancel", "space", "rollback", "commit" })
        {
            await using var plan = await planner.PreviewV2Async(selection.File, stage, gate.Root, ids, RestoreMode.Replace);
            Require(plan.Disk.Count == 4 && plan.UnknownCapacity.Count == 0, "plan");
            RestoreResult Apply() => coordinator.ApplyV2(plan, plan.ConfirmationHash, new(test == "cancel")).Transaction;
            if (test == "stale")
            {
                string sentinel = Path.Combine(to.Library.Root, "unexpected");
                File.WriteAllText(sentinel, "foreign");
                Reject(() => Apply());
                Require(File.ReadAllText(sentinel) == "foreign", "sentinel");
                File.Move(sentinel, Path.Combine(lab.Stage, "saved-sentinel"));
            }
            else if (test == "lock") { using var held = to.Coordinate(); Reject(() => Apply()); }
            else if (test == "cancel") { try { Apply(); throw new Exception("cancel"); } catch (OperationCanceledException) { } }
            else if (test == "space")
            {
                var old = coordinator.Volumes;
                coordinator.Volumes = path => new("disk", 1);
                Reject(() => Apply());
                coordinator.Volumes = old;
            }
            else
            {
                coordinator.Checkpoint = (point, _) => { if (point == RestorePoint.BeforeCommit && test == "rollback") throw new IOException(); };
                var result = Apply();
                if (result.Outcome != (test == "rollback" ? RestoreOutcome.RolledBack : RestoreOutcome.Committed))
                    throw new Exception(test + result.Outcome, result.Failure);
                Require(coordinator.Recover().Outcome == RestoreOutcome.Clean, "clean");
            }
            if (test != "commit") Require(to.Inspect(default).SequenceEqual(before), test);
            else
            {
                _ = to.Inspect(default);
                Require(File.ReadAllBytes(Directory.GetFiles(from.Library.BlobDirectory).Single()).SequenceEqual(
                    File.ReadAllBytes(Directory.GetFiles(to.Library.BlobDirectory).Single())), "restored");
            }
        }
    }

    private static async Task PrismCrash(string scenario)
    {
        static string Stamp(PrismRestoreSet store) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(store.Inspect(default))));
        if (scenario != "prism-crash")
        {
            using var lab = Lab.Create();
            PrismStore(lab.Source, Color.Blue);
            var to = PrismStore(lab.Target, Color.Red);
            string original = Stamp(to);
            string[] ids = [BackupComponentIds.ImageConverter];
            var selection = lab.InspectSelection(ids);
            Require((await lab.Publish(selection, true, null)).State == V2PublicationState.Verified, "export");
            var gate = new RestoreGate(Path.Combine(lab.Stage, "prism-recovery"));
            var planner = new RestorePlanner(lab.Engine, to.Targets());
            var coordinator = new RestoreCoordinator(gate, planner);
            string stage = Path.Combine(lab.Stage, "prism-preview");
            RestoreGate.EnsurePrivateRoot(stage, exclusive: true);
            await using var plan = await planner.PreviewV2Async(selection.File, stage, gate.Root, ids, RestoreMode.Replace);
            coordinator.Checkpoint = (point, i) =>
            {
                if (scenario.Contains("BeforeUndo") && point == RestorePoint.BeforeCommit) throw new IOException();
                if (scenario != $"prism-crash-{point}-{i}") return;
                Console.WriteLine(Path.GetFileName(lab.Root) + "|" + (point == RestorePoint.AfterTerminal ? Stamp(to) : original));
                Console.Out.Flush();
                Thread.Sleep(TimeSpan.FromMinutes(2));
            };
            throw new Exception("missing interruption", coordinator.ApplyV2(plan, plan.ConfirmationHash).Transaction.Failure);
        }
        foreach (var mark in new[] { "AfterProtection--1", "ClaimPublished--1", "BeforeCommit--1", "BeforeUndo-2", "AfterTerminal--1" }
            .Concat(Enumerable.Range(0, 4).SelectMany(i => new[] { "ProtectedOriginal-" + i, "PublishedCandidate-" + i })))
        {
            var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                start.ArgumentList.Add(typeof(BackupLab).Assembly.Location);
            start.ArgumentList.Add("--backup-v2-lab");
            start.ArgumentList.Add("prism-crash-" + mark);
            using var proc = System.Diagnostics.Process.Start(start)!;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            string[] parts;
            try { parts = (await proc.StandardOutput.ReadLineAsync(timeout.Token) ?? "").Split('|'); }
            finally { if (!proc.HasExited) proc.Kill(true); }
            await proc.WaitForExitAsync(timeout.Token);
            Require(parts.Length == 2, mark);
            for (int pass = 0; pass < 2; pass++)
            {
                using var lab = V2Context.Resume(Lab.Grant, parts[0]);
                var set = new PrismRestoreSet(new HubPaths(lab.Target).ModuleDirectory(BackupComponentIds.ImageConverter));
                var gate = new RestoreGate(Path.Combine(lab.Stage, "prism-recovery"));
                var recovery = new RestoreCoordinator(gate, new RestorePlanner(lab.Engine, set.Targets())).Recover();
                var expected = pass == 1 || mark.StartsWith("AfterProtection") ? RestoreOutcome.Clean :
                    mark.StartsWith("AfterTerminal") ? RestoreOutcome.Committed : RestoreOutcome.RolledBack;
                if (recovery.Outcome != expected) throw new Exception(mark + recovery.Outcome, recovery.Failure);
                Require(Stamp(set) == parts[1], mark);
            }
            Console.WriteLine(mark + " recovered twice " + parts[1][..12]);
        }
    }

    private static void PrismSetTests()
    {
        using var lab = Lab.Create();
        var from = PrismStore(lab.Source, Color.Blue);
        var to = PrismStore(lab.Target, Color.Red);
        var input = new BackupComponent(BackupComponentIds.ImageConverter, 3,
            JsonSerializer.SerializeToElement(ImageConverterTransfer.Capture(Path.GetDirectoryName(from.Library.Root)!),
                ImageConverterTransfer.PayloadJson), BackupComponentStatus.Supported);
        var projection = to.Project(input, RestoreMode.Replace, default);
        Require(projection.Files.Count == 4 && projection.Original.SequenceEqual(to.Inspect(default)), "projection");
        Reject(() => to.Project(input, RestoreMode.Merge, default));
        foreach (int version in new[] { 1, 2 }) Reject(() => to.Project(input with { PayloadVersion = version }, RestoreMode.Replace, default));
        using (to.Coordinate()) Reject(() => to.Project(input, RestoreMode.Replace, default));
        string blob = Directory.GetFiles(to.Library.BlobDirectory).Single();
        var bytes = File.ReadAllBytes(blob);
        File.Move(blob, Path.Combine(lab.Stage, "saved"));
        Reject(() => to.Inspect(default));
        File.WriteAllBytes(blob, bytes);
        Require(!projection.Original.SequenceEqual(to.Inspect(default)), "identity");
        bytes[^1] ^= 1;
        File.WriteAllBytes(blob, bytes);
        Reject(() => to.Inspect(default));
        Require(File.ReadAllBytes(blob).SequenceEqual(bytes), "no repair");
        File.WriteAllText(Path.Combine(to.Library.Root, "sentinel"), "foreign");
        Reject(() => to.Inspect(default));
    }
}
