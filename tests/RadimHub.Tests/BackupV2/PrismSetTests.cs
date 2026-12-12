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
        foreach (var test in new[] { "lock", "cancel", "space", "rollback", "commit" })
        {
            await using var plan = await planner.PreviewV2Async(selection.File, stage, gate.Root, ids, RestoreMode.Replace);
            Require(plan.Disk.Count == 4 && plan.UnknownCapacity.Count == 0, "plan");
            RestoreResult Apply() => coordinator.ApplyV2(plan, plan.ConfirmationHash, new(test == "cancel")).Transaction;
            if (test == "lock") { using var held = to.Coordinate(); Reject(() => Apply()); }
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
