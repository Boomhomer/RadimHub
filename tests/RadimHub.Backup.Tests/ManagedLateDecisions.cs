using System.Runtime.Versioning;
using RadimHub.Backup;
using static RadimHub.Backup.AutomaticEvidence;

// RV-BFX-01 and RV-BFX-02: two isolated captures that only an explicit Reconcile on the current revision can settle.
internal static partial class ManagedTests
{
    internal static async Task LateDecisions(string root)
    {
        if (!OperatingSystem.IsWindows()) return;
        foreach (string change in new[] { "revision", "scope", "interrupted" }) await UnusedAfterChange(root, change);
        foreach (var shift in new[] { TimeSpan.FromSeconds(-1), TimeSpan.FromTicks(-1), TimeSpan.FromDays(-365) })
            await ManifestBeforeStart(root, shift);
    }

    // RV-BFX-01: a crash after the ready record leaves no readable intent; the isolated capture keeps its whole bound.
    // A later plan revision or scope must not keep it open once its own closure proves nothing was published.
    [SupportedOSPlatform("windows")]
    internal static async Task UnusedAfterChange(string root, string change)
    {
        var (_, path, clock) = Fresh(root, Policy with { Count = 50 });
        await KillAt(path, ManagedPoint.PublicationReady);
        clock.Now = DateTimeOffset.UtcNow.AddMinutes(1); // the child used the real clock
        string index = Path.Combine(path, "automatic-state.json");
        string staging = Directory.GetFiles(path, ".radimhub-v2-*.archive").Single();
        var owner = Owner(path, clock);
        using (AfterKill(() => new FileStream(staging, FileMode.Open, FileAccess.Read, FileShare.None)))
            Require((await owner.RecoverCaptureAsync(Profile)).Outcome == LocalOutcome.NeedsDecision);
        var state = owner.InspectManaged(Profile);
        var open = state.Open.Single();
        Require(open is { Intent: null, Sequence: 1, Reason: "unproven-publication" } && open.Reserved == open.Bound &&
            open.Bound == Policy.Bytes && File.Exists(staging));
        if (change == "scope")
            File.WriteAllBytes(index, Pack(state.WithOpen([open with { Scope = (Policy with { Versions = [2] }).Scope }])));
        owner.ConfigureManaged(Profile, owner.InspectManaged(Profile).Revision, Policy with { Revision = 2, Count = 50 });
        // Retain lets the plan continue, but it has no room while the isolated capture holds its bound.
        await owner.DecideManagedAsync(Profile, owner.InspectManaged(Profile).Revision, open.Operation, AutomaticBackups.ManagedDecision.Retain);
        Require((await owner.CaptureManagedAsync(Profile, PlanId, 2, runNow: true)) is { Outcome: LocalOutcome.NeedsDecision, Reason: "budget" });
        if (change == "interrupted")
        {
            // An earlier Reconcile closed the files and was interrupted before its Save.
            var closed = await BackupFiles.RecoverUnpublishedAsync(path, open.Operation, ManagedArtifact.NameOf(open.Operation),
                new BackupRegistry([BackupAdapter.Create("Fixture", 1, _ => ValueTask.FromResult(new { value = "new" }))]), default);
            Require(closed.State == V2PublicationState.Unused && !File.Exists(staging));
        }
        var before = owner.InspectManaged(Profile);
        var plan = Hash(Encode(before.Plans.Single()));
        var items = Hash(Encode(before.Backups));
        var result = await Owner(path, clock).DecideManagedAsync(Profile, before.Revision, open.Operation,
            AutomaticBackups.ManagedDecision.Reconcile);
        var after = owner.InspectManaged(Profile);
        Require(result.Outcome == LocalOutcome.Failed && result.Artifact == null && after.Open.Length == 0 && !File.Exists(staging) &&
            after.Revision == before.Revision + 1 && after.LastSequence == 1 && Hash(Encode(after.Plans.Single())) == plan &&
            Hash(Encode(after.Backups)) == items);
        byte[] settled = File.ReadAllBytes(index);
        Reject(() => owner.DecideManagedAsync(Profile, after.Revision, open.Operation, AutomaticBackups.ManagedDecision.Reconcile).GetAwaiter().GetResult());
        Reject(() => owner.DecideManagedAsync(Profile, before.Revision, open.Operation, AutomaticBackups.ManagedDecision.Reconcile).GetAwaiter().GetResult());
        Require(File.ReadAllBytes(index).SequenceEqual(settled));
        var next = await Owner(path, clock).CaptureManagedAsync(Profile, PlanId, 2, runNow: true);
        Require(next.Outcome == LocalOutcome.Verified && next.Artifact!.Sequence == 2);
    }

    // RV-BFX-02: the clock steps back after the reservation, so the manifest time precedes the start. The capture itself is
    // held; Reconcile records it only once the clock is no longer behind the start, with its own number and times.
    [SupportedOSPlatform("windows")]
    internal static async Task ManifestBeforeStart(string root, TimeSpan shift)
    {
        var (owner, path, clock) = Fresh(root, Policy);
        var start = clock.Now;
        owner.Checkpoint = p => { if (p == ManagedPoint.Reserved) clock.Now += shift; };
        Require((await owner.CaptureManagedAsync(Profile, PlanId, 1)) is { Outcome: LocalOutcome.NeedsDecision, Reason: "clock-during-publication" });
        owner.Checkpoint = null;
        string index = Path.Combine(path, "automatic-state.json");
        var state = owner.InspectManaged(Profile);
        var open = state.Open.Single();
        var file = Path.Combine(path, ManagedArtifact.NameOf(open.Operation));
        var digest = Hash(File.ReadAllBytes(file));
        Require(open is { Reason: "clock-during-publication", Sequence: 1, Intent: not null } && open.Since == start && File.Exists(file));
        const AutomaticBackups.ManagedDecision reconcile = AutomaticBackups.ManagedDecision.Reconcile;
        // While the clock is still behind the start nothing changes.
        byte[] held = File.ReadAllBytes(index);
        Require((await owner.DecideManagedAsync(Profile, state.Revision, open.Operation, reconcile)).Reason == "clock-during-publication" &&
            File.ReadAllBytes(index).SequenceEqual(held));
        clock.Now = start.AddHours(1);
        var before = owner.InspectManaged(Profile);
        var plan = Hash(Encode(before.Plans.Single()));
        var late = await Owner(path, clock).DecideManagedAsync(Profile, before.Revision, open.Operation, reconcile);
        var after = owner.InspectManaged(Profile);
        Require(late.Artifact is { Sequence: 1 } item && item.CapturedUtc < start && item.CapturedUtc >= start + shift &&
            item.PublishedUtc == clock.Now && after.Open.Length == 0 && after.LastSequence == 1 &&
            Hash(Encode(after.Plans.Single())) == plan && Hash(File.ReadAllBytes(file)) == digest);
        Reject(() => owner.DecideManagedAsync(Profile, after.Revision, open.Operation, reconcile).GetAwaiter().GetResult());
        Require(Owner(path, clock).InspectManaged(Profile).Backups.Single().Sequence == 1);
    }
}
