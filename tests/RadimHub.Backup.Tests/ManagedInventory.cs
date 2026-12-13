using RadimHub.Backup;
using RadimHub.Backup.V2;
using static RadimHub.Backup.AutomaticEvidence;

internal static partial class ManagedTests
{
    internal static async Task Inventory(string root)
    {
        if (OperatingSystem.IsWindows()) await InventoryWindows(root);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static async Task InventoryWindows(string root)
    {
        var (owner, path, _) = Fresh(root, Policy);
        string side = Private(root);
        File.WriteAllText(Path.Combine(side, "work"), "work");
        owner.Checkpoint = point =>
        {
            if (point != ManagedPoint.Reserved) return;
            var active = owner.InspectManaged(Profile);
            Require(owner.InventoryManaged(Profile, active.Revision).Reserved == active.Capture!.Limit);
        };
        var local = (await owner.CaptureManagedAsync(Profile, PlanId, 1)).Artifact!;
        var index = owner.InspectManaged(Profile);
        PhysicalInventory Scan() => owner.InventoryManaged(Profile, index.Revision, side);
        var report = Scan();
        Require(report.Complete && report.Candidates == 0 && report.Entries.Count(e => e.Proven && e.Role == "publication") == 2 &&
            report.Measured == Directory.GetFiles(path).Sum(name => new FileInfo(name).Length) + 4);
        owner.Available = _ => 2 * Budgets.GiB + 100;
        Require(Scan().Fits(100) && !Scan().Fits(101) && !Scan().FitsCapture(1));
        string other = Path.Combine(path, "unknown.sentinel");
        File.WriteAllText(other, "untouched");
        Require(Scan().Entries.Any(e => e.Role == "unknown" && e.Bytes == 9));
        using (File.Open(other, FileMode.Open, FileAccess.Read, FileShare.None))
            Require(!Scan().Fits(0));
        string receipt = Path.Combine(path, $".radimhub-v2-{local.Receipt!.Operation:N}.complete");
        File.Move(receipt, receipt + ".old");
        Require(!Scan().Complete);
        File.Move(receipt + ".old", receipt);
        string archive = Path.Combine(path, local.Name);
        File.Move(archive, archive + ".old");
        File.Copy(archive + ".old", archive);
        Require(!Scan().Complete);
        File.Move(archive + ".old", archive, true);
        Require(CreateHardLink(Path.Combine(path, "alias"), other, IntPtr.Zero));
        Require(!Scan().Complete && Scan().Candidates == 0);
        Directory.CreateSymbolicLink(Path.Combine(path, "redirect"), side);
        Require(!Scan().Complete && File.ReadAllText(other) == "untouched");
        owner.Available = null;
        owner.PinManaged(Profile, index.Revision, local.Id, true);
        Reject(() => Scan());
    }
}
