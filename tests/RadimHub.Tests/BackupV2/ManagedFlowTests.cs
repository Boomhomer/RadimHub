using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Shell.BackupV2;

// SPB-V2-07B-INT-5: the managed flow in a controlled test only, through the existing engine over the internal composition's
// own profile and its own writer (the composition's RecoveryLifecycle). Neither the window nor a scheduler calls it; the
// boundary audit enforces that. Retention runs only with an explicit test coverage and nothing proven absent is removed.
internal static partial class BackupLab
{
    private sealed class TestCoverage(Func<ManagedArtifact, bool> covers) : IManagedCoverage
    {
        public bool Covers(ManagedArtifact item) => covers(item);
    }

    private static async Task ManagedFlowTests()
    {
        using var lab = Lab.Create();
        lab.RequireOwned(lab.Managed);
        var owner = new AutomaticBackups(lab.Engine, lab.Managed);
        var reader = new V2Context.Reader(lab);
        Require(reader.Index().Value == null, "no evidence before initialization");
        owner.MigrateManaged(lab.ProfileId, initialize: true);
        var draft = DraftPage.Draft(lab.Engine.Registry, ManagedMode.Custom,
            [BackupComponentIds.Shell, BackupComponentIds.Kalendar], "24", "1", "1024", false);
        var plan = draft with { Enabled = true };
        owner.ConfigureManaged(lab.ProfileId, owner.InspectManaged(lab.ProfileId).Revision, plan);

        // A verified capture through the composition's engine and writer; Sequence orders captures, not the clock.
        string[] Files() => [.. Directory.GetFiles(lab.Managed).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];
        var first = await owner.CaptureManagedAsync(lab.ProfileId, plan.Id, plan.Revision);
        Require(first is { Outcome: LocalOutcome.Verified, Artifact.Sequence: 1 } && first.Artifact!.CapturedUtc != null &&
            first.Artifact.PublishedUtc != null, "first capture " + first.Outcome);

        // Count=1 is full: the engine asks for a decision instead of capturing or removing anything (RUBY-BFX-01).
        var files = Files();
        var full = await owner.CaptureManagedAsync(lab.ProfileId, plan.Id, plan.Revision, runNow: true);
        Require(full is { Outcome: LocalOutcome.NeedsDecision, Reason: "count-limit", Artifact: null } && Files().SequenceEqual(files) &&
            owner.InspectManaged(lab.ProfileId).Backups.Length == 1, "count limit " + full.Outcome + " " + full.Reason);

        // An explicit pin takes the item out of Count; the next capture then fits and gets the next Sequence.
        owner.PinManaged(lab.ProfileId, owner.InspectManaged(lab.ProfileId).Revision, first.Artifact!.Id, true);
        var second = await owner.CaptureManagedAsync(lab.ProfileId, plan.Id, plan.Revision, runNow: true);
        Require(second is { Outcome: LocalOutcome.Verified, Artifact.Sequence: 2 }, "after pin " + second.Outcome);

        // With the pin Count=1 is satisfied: retention has nothing to do, whatever the coverage.
        files = Files();
        var pinned = await owner.RetainManagedAsync(lab.ProfileId, owner.InspectManaged(lab.ProfileId).Revision, new TestCoverage(_ => false));
        Require(pinned == RetentionStatus.Satisfied && Files().SequenceEqual(files), "pinned retention " + pinned);

        // Unpinned again, the older item exceeds Count=1. Without proof of a restorable newer copy the engine removes
        // nothing and reports it. Removal with coverage is GC and stays outside INT-5.
        owner.PinManaged(lab.ProfileId, owner.InspectManaged(lab.ProfileId).Revision, first.Artifact.Id, false);
        var unproven = await owner.RetainManagedAsync(lab.ProfileId, owner.InspectManaged(lab.ProfileId).Revision, new TestCoverage(_ => false));
        Require(unproven is not (RetentionStatus.Satisfied or RetentionStatus.NotRequested) && Files().SequenceEqual(files) &&
            owner.InspectManaged(lab.ProfileId).Backups.Length == 2, "unproven retention " + unproven);
        owner.PinManaged(lab.ProfileId, owner.InspectManaged(lab.ProfileId).Revision, first.Artifact.Id, true);

        // The diagnostics read the real evidence: no sample wording, real Sequence and times, the pin as a separate figure.
        var text = SpaceView.Describe(reader.Index(), reader.Space(), reader.Volume(), lab.SampleEvidence);
        Require(!lab.SampleEvidence && !text.Contains("Ukázka") && text.Contains("pořadí 1") && text.Contains("pořadí 2") &&
            !text.Contains("Čas manifestu • nedoloženo") && text.Contains("Připnuté  •  1,") && text.Contains("Nečíslované  •  0,"), text);

        // A cancelled capture (with room in Count, so the token is what stops it) leaves no item and no reservation behind.
        owner.PinManaged(lab.ProfileId, owner.InspectManaged(lab.ProfileId).Revision, second.Artifact!.Id, true);
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            LocalRun? run = null;
            try { run = await owner.CaptureManagedAsync(lab.ProfileId, plan.Id, plan.Revision, cancelled.Token, runNow: true); }
            catch (OperationCanceledException) { }
            var after = owner.InspectManaged(lab.ProfileId);
            Require(run is null or { Outcome: LocalOutcome.Cancelled or LocalOutcome.Skipped } && after.Backups.Length == 2 &&
                after.Capture == null && after.Open.Length == 0, "cancel " + run?.Outcome);
        }

        // The window still offers no managed action; its draft remains disabled and in memory only.
        Require(!draft.Enabled, "draft enabled");
        Console.WriteLine($"MANAGED PASS sequences=1,2 unproven={unproven} pinned={pinned}");
    }
}
