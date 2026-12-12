using System.Runtime.Versioning;
using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Backup;

// R13-F (OBS-R13-03/04): a read-only account of what the profile occupies and what waits for a person. Nothing here
// cleans, resets or reclassifies; sidecars and unreferenced staging objects are only reported.
internal sealed record ManagedFootprint(long RecordedBytes, long ReservedBytes, long Room, int SidecarFiles, long SidecarBytes,
    Guid[] UnreferencedStaging, Guid[] BlockedTransfers, UnresolvedOperation[] Unresolved);

public sealed partial class AutomaticBackups
{
    [SupportedOSPlatform("windows")]
    internal ManagedFootprint DescribeManaged(Guid profile)
    {
        using var root = new PrivateBackupDirectory(_directory);
        var state = LoadIndex(profile);
        long recorded = state.Backups.Sum(b => b.Size);
        long reserved = state.Open.Where(u => u.Kind == UnresolvedOperation.Capture).Sum(u => u.Reserved);
        var known = state.Open.Select(u => u.Operation).ToHashSet();
        if (state.Capture is { } capture) known.Add(capture.Operation);
        int sidecars = 0;
        long sidecarBytes = 0;
        var staging = new List<Guid>();
        foreach (var file in new DirectoryInfo(_directory).EnumerateFiles())
        {
            string name = file.Name;
            bool publication = name.StartsWith(".radimhub-v2-", StringComparison.Ordinal);
            if (!publication && !(name.StartsWith(".managed-", StringComparison.Ordinal) && name.EndsWith(".removed", StringComparison.Ordinal)))
                continue;
            sidecars++;
            sidecarBytes = checked(sidecarBytes + file.Length);
            if (publication && name.EndsWith(".archive", StringComparison.Ordinal) &&
                Guid.TryParseExact(name[".radimhub-v2-".Length..^".archive".Length], "N", out var operation) && !known.Contains(operation))
                staging.Add(operation);
        }
        return new(recorded, reserved, Math.Max(0, TotalBudget - recorded - reserved), sidecars, sidecarBytes, [.. staging],
            state.Backups.Where(b => b.External?.State == MirrorState.NeedsDecision).Select(b => b.Id).ToArray(), state.Open);
    }
}
