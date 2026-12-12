using RadimHub.Backup;
using RadimHub.Core;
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
