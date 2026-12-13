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
            Enum.GetValues<MirrorState>().Select(SpaceView.Copy).Distinct().Count() == Enum.GetValues<MirrorState>().Length &&
            Enum.GetValues<MirrorState>().All(s => SpaceView.Copy(s) != SpaceView.Copy((MirrorState)(-1))) &&
            SpaceView.Copy(MirrorState.LocalOnly) == "výslovně jen místní" &&
            SpaceView.Bytes(long.MaxValue).Contains(long.MaxValue.ToString("N0")), "presentation");
        Capacity(lab, reader, index, space);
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
        Require(SpaceView.Measure(null, null, 1) == null &&
            SpaceView.Describe(new(DateTimeOffset.UtcNow, null), new(DateTimeOffset.UtcNow, null), null, sample: false)
                .Contains("Prostor nelze zjistit"), "no evidence");
    }

    // INT-3: separate figures from InspectManaged, DescribeManaged and the volume; uncertainty named; nothing sensitive shown.
    private static void Capacity(V2Context lab, V2Context.Reader reader, Observation<ManagedIndex> index, Observation<ManagedFootprint> space)
    {
        var volume = reader.Volume();
        Require(volume.Value is { Bytes: > 0 }, "volume");
        var c = SpaceView.Measure(index.Value, space.Value, volume.Value!.Bytes)!;
        Require(c is { Recorded: 5120, ActiveCapture: 1024, ActiveUnknown: false, Room: 0, Pinned: 1, PinnedBytes: 1024,
            Unnumbered: 2, UnnumberedBytes: 5120, Historical: 0, Removals: 1, SidecarFiles: 1, SidecarBytes: 2, UnreferencedStaging: 1 } &&
            c.ReservedUnresolved == TotalBudget - 5120 && c.PhysicalFree == volume.Value.Bytes, "figures");
        Require(c.Uncertain.Any(u => u.Contains("přesahuje zůstatek")) && c.Uncertain.Any(u => u.Contains("aktivního pořízení není znám")) &&
            c.Uncertain.Any(u => u.Contains("Nejasná pořízení")) && c.Uncertain.Any(u => u.Contains("Odstranění není doloženo")) &&
            c.Uncertain.Any(u => u.Contains("Doprovodné")), "uncertainty");
        // A running capture without a recorded limit makes the room unknown instead of guessing.
        var legacy = index.Value! with { Capture = index.Value.Capture! with { Limit = null } };
        var unknown = SpaceView.Measure(legacy, space.Value, null)!;
        Require(unknown is { ActiveUnknown: true, ActiveCapture: null, Room: null, PhysicalFree: null } &&
            unknown.Uncertain.Any(u => u.Contains("nebylo zjištěno")), "unknown reservation");
        foreach (bool sample in new[] { true, false })
        {
            var text = SpaceView.Describe(index, space, volume, sample);
            Require(text.Contains("Ukázka") == sample && !text.Contains("neznámá rezervace") &&
                text.Contains("Rezervace aktivního pořízení  •  " + SpaceView.Bytes(1024)) &&
                text.Contains("Zůstatek v logickém stropu 32 GiB  •  " + SpaceView.Bytes(0)), "active " + sample);
            Require(text.Contains("Čas manifestu • nedoloženo") && text.Contains("zapsáno do evidence • 2026-12-12 08:00:00 UTC") &&
                text.Contains("Volné místo svazku  •  "), "times " + sample);
            var ids = index.Value!.Open.Select(u => u.Operation).Append(index.Value.Profile).Append(index.Value.Migration)
                .Concat(index.Value.Backups.Select(b => b.Id));
            Require(!text.Contains(lab.Root, StringComparison.OrdinalIgnoreCase) && !text.Contains("held") && !text.Contains("uncertain") &&
                !ids.Any(id => text.Contains(id.ToString("N")) || text.Contains(id.ToString("D"))), "sanitized " + sample);
        }
        Require(SpaceView.Describe(index, space, null, false).Contains("Volné místo svazku  •  nezjištěno"), "no volume");
    }
}
