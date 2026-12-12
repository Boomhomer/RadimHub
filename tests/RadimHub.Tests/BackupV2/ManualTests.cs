using RadimHub.Shell.BackupV2;
using RadimHub.Backup;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.XmlFeeds;
using static RadimHub.Backup.BackupComponentIds;

internal static partial class BackupLab
{
    private static async Task ManualTests()
    {
        using var lab = Lab.Create();
        Reject(() => lab.InspectSelection([]));
        var review = lab.InspectSelection([Kalendar]);
        Reject(() => lab.Publish(review, false, null).GetAwaiter().GetResult());
        File.AppendAllText(lab.Calendar, " ");
        Reject(() => lab.Publish(review, true, null).GetAwaiter().GetResult());
        var xml = lab.InspectSelection([XmlFeedExplorer]);
        Require(xml.XmlSnapshot!.Text.Count > 0, "XML review");
        Reject(() => lab.Publish(xml, true, null).GetAwaiter().GetResult());
        new FeedCatalog(lab.Xml).SaveGroup(new FeedGroup(Guid.NewGuid(), "Další"));
        Reject(() => lab.Publish(xml, true, xml.XmlSnapshot.Fingerprint).GetAwaiter().GetResult());
        foreach (var id in lab.Engine.Registry.DefaultSelection)
        {
            var selection = lab.InspectSelection([id]);
            var local = await lab.Publish(selection, true, selection.XmlSnapshot?.Fingerprint);
            Require(local is { State: V2PublicationState.Verified, Receipt.Completed: true }, id + " " + local.State);
            var read = await lab.Engine.ReadInternalAsync(selection.File);
            Require(read.Kind == BackupKind.Manual && read.Components.Single().Id == id &&
                read.BackupId == local.Receipt!.BackupId, id);
            Console.WriteLine("Verified " + id);
        }

        Task<V2PublicationResult> CalendarExport(CancellationToken ct = default, Action<V2PublicationPoint>? fault = null) =>
            lab.Publish(lab.InspectSelection([Kalendar]), true, null, ct, fault);
        string file = lab.Next;
        File.WriteAllText(file, "sentinel");
        Require((await CalendarExport()).State == V2PublicationState.Conflict && File.ReadAllText(file) == "sentinel", "collision");
        Require((await CalendarExport(new(true))).State == V2PublicationState.Cancelled, "cancel");
        Require((await CalendarExport(fault: p => { if (p == V2PublicationPoint.Renamed) throw new IOException(); })).State
            == V2PublicationState.Uncertain, "uncertain");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(lab.Calendar)!, "workspace.json"), "invalid");
        var incomplete = await CalendarExport();
        Require(incomplete.Archive is { IsIncomplete: true } && ManualPage.Present(incomplete).Contains("neúplná"), "R07");
        Require(!LabPage.Warn(new(Kalendar, "unknown.message")).Contains("unknown.message"), "warning");
        File.WriteAllText(lab.Calendar, "invalid");
        Require((await CalendarExport()).State == V2PublicationState.Failed, "mandatory failure");
    }
}
