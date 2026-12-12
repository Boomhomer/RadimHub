using RadimHub.Shell.BackupV2;
using RadimHub.Backup;
using static RadimHub.Backup.AutomaticEvidence;

internal static partial class BackupLab
{
    private static void SpaceTests()
    {
        using var lab = Lab.Create();
        var reader = new V2Context.Reader(lab);
        void Unavailable(V2Context owner)
        {
            var probe = new V2Context.Reader(owner);
            string snapshot = Audit(owner.Root);
            Require(probe.Index().Value == null && probe.Space().Value == null, "must reject");
            Require(snapshot == Audit(owner.Root), "no repair");
        }
        Unavailable(lab);
        SampleEvidence.Seed(lab);
        var before = Audit(lab.Root);
        var index = reader.Index();
        var space = reader.Space();
        Require(space.Value is { Room: 0, RecordedBytes: 5120, SidecarBytes: 2, BlockedTransfers.Length: 1,
            UnreferencedStaging.Length: 1 } f && f.ReservedBytes == TotalBudget - 5120, "32 GiB");
        Require(index.Value is { Capture: not null } m && m.Backups.All(b => b.Sequence == null) &&
            m.Backups.Count(b => b.Pinned) == 1 && m.Open.Any(u => u.Acknowledged && u.Kind == UnresolvedOperation.Removal), "held");
        var text = SpaceView.Describe(index, space);
        Require(text.Contains("nutné rozhodnutí") && text.Contains("nelze potvrdit") && text.Contains("pořadí nedoloženo") &&
            Enum.GetValues<MirrorState>().Select(SpaceView.Copy).Distinct().Count() == 8 &&
            SpaceView.Bytes(long.MaxValue).Contains(long.MaxValue.ToString("N0")), "presentation");
        Require(before == Audit(lab.Root), "read only");
        var file = Path.Combine(lab.Managed, "automatic-state.json");
        var doc = Decode<Envelope>(File.ReadAllBytes(file));
        foreach (var bad in new[] { doc with { Version = 3 }, doc with { Digest = Hash([0]) } })
        {
            File.WriteAllBytes(file, Encode(bad));
            Unavailable(lab);
        }
        using var other = Lab.Create();
        SampleEvidence.Seed(other, foreign: true);
        Unavailable(other);
    }
}
