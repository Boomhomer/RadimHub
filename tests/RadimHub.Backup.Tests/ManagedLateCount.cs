using System.Runtime.Versioning;
using RadimHub.Backup;
using static RadimHub.Backup.AutomaticEvidence;

// RUBY-BFX-01: a late Reconcile accepts an isolated publication only within the plan's Count, at the same revision too.
// Without room the archive, its evidence and its reservation stay; once room exists the same operation is accepted.
internal static partial class ManagedTests
{
    internal static async Task LateCount(string root)
    {
        if (!OperatingSystem.IsWindows()) return;
        foreach (string release in new[] { "pin", "count" }) await LateCountRelease(root, release);
    }

    [SupportedOSPlatform("windows")]
    internal static async Task LateCountRelease(string root, string release)
    {
        var (owner, path, clock) = Fresh(root, Policy with { Count = 1 });
        var start = clock.Now;
        // The first publication is held because the clock moved back after it was published.
        owner.Checkpoint = p => { if (p == ManagedPoint.Published) clock.Now = start.AddDays(-1); };
        Require((await owner.CaptureManagedAsync(Profile, PlanId, 1)) is { Outcome: LocalOutcome.NeedsDecision, Reason: "clock-during-publication" });
        owner.Checkpoint = null;
        var open = owner.InspectManaged(Profile).Open.Single();
        Require(open is { Sequence: 1, Intent: not null, Acknowledged: false });
        const AutomaticBackups.ManagedDecision reconcile = AutomaticBackups.ManagedDecision.Reconcile;
        await owner.DecideManagedAsync(Profile, owner.InspectManaged(Profile).Revision, open.Operation, AutomaticBackups.ManagedDecision.Retain);
        // The clock is corrected and the plan continues: a second capture of the same revision fills Count.
        clock.Now = start.AddHours(2);
        var second = await owner.CaptureManagedAsync(Profile, PlanId, 1, runNow: true);
        Require(second is { Outcome: LocalOutcome.Verified } && second.Artifact!.Sequence == 2);
        string index = Path.Combine(path, "automatic-state.json");
        string file = Path.Combine(path, ManagedArtifact.NameOf(open.Operation));
        string[] Files() => [.. Directory.GetFiles(path).Select(f => Path.GetFileName(f) + ":" + Hash(File.ReadAllBytes(f))).Order(StringComparer.Ordinal)];
        // Negative: no room in Count. Nothing is accepted, deleted or released, now or on a repeat.
        var full = owner.InspectManaged(Profile);
        byte[] evidence = File.ReadAllBytes(index);
        string[] files = Files();
        for (int attempt = 0; attempt < 2; attempt++)
            Require((await Owner(path, clock).DecideManagedAsync(Profile, full.Revision, open.Operation, reconcile))
                is { Outcome: LocalOutcome.NeedsDecision, Reason: "count-limit", Artifact: null });
        var kept = owner.InspectManaged(Profile);
        Require(File.ReadAllBytes(index).SequenceEqual(evidence) && Files().SequenceEqual(files) && File.Exists(file) &&
            kept.Backups.Length == 1 && kept.Open.Single() == open with { Acknowledged = true } && kept.Open.Single().Reserved == open.Reserved);
        // Positive: room is released explicitly, by a pin (pinned items do not count) or by a new revision with a higher Count.
        if (release == "pin") owner.PinManaged(Profile, kept.Revision, second.Artifact!.Id, true);
        else owner.ConfigureManaged(Profile, kept.Revision, Policy with { Revision = 2, Count = 2 });
        var before = owner.InspectManaged(Profile);
        var plan = Hash(Encode(before.Plans.Single()));
        var late = await Owner(path, clock).DecideManagedAsync(Profile, before.Revision, open.Operation, reconcile);
        var after = owner.InspectManaged(Profile);
        Require(late.Artifact is { Sequence: 1 } item && item.HistoricalRevision == (release == "count" ? 1 : null) &&
            after.Open.Length == 0 && after.Backups.Length == 2 && after.LastSequence == 2 && Hash(Encode(after.Plans.Single())) == plan);
        Reject(() => owner.DecideManagedAsync(Profile, after.Revision, open.Operation, reconcile).GetAwaiter().GetResult());
    }
}
