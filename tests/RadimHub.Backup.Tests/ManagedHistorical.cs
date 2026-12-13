using System.Runtime.Versioning;
using RadimHub.Backup;
using static RadimHub.Backup.AutomaticEvidence;

internal static partial class ManagedTests
{
    [SupportedOSPlatform("windows")]
    private static async Task Historical(string root)
    {
        foreach (string scenario in new[] { "same", "quota", "proof", "scope", "count", "failures" })
        {
            var (owner, path, clock) = Fresh(root, Policy with { Count = 5 });
            owner.Checkpoint = point => { if (point == ManagedPoint.PublicationRenamed) throw new IOException("fixture"); };
            Require((await owner.CaptureManagedAsync(Profile, PlanId, 1)).Outcome == LocalOutcome.Uncertain);
            var file = Directory.GetFiles(path, "*.rhbackup").Single();
            var digest = Hash(File.ReadAllBytes(file));
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
                await owner.RecoverCaptureAsync(Profile);
            var state = owner.InspectManaged(Profile);
            var open = state.Open.Single();
            await owner.DecideManagedAsync(Profile, state.Revision, open.Operation, AutomaticBackups.ManagedDecision.Retain);
            owner = Owner(path, clock);
            state = owner.InspectManaged(Profile);
            if (scenario == "failures")
            {
                var broken = OrderedOwner(path, clock, () => throw new IOException("fixture"));
                foreach (int delay in new[] { 15, 30, 60, 0 })
                {
                    Require((await broken.RunManagedAsync(Profile, null, default)).Single().Outcome == LocalOutcome.Failed);
                    clock.Now = clock.Now.AddMinutes(delay);
                }
                clock.Now = clock.Now.AddDays(40);
            }
            else
            {
                if (scenario == "count")
                {
                    Require((await owner.CaptureManagedAsync(Profile, PlanId, 1, runNow: true)).Outcome == LocalOutcome.Verified);
                    state = owner.InspectManaged(Profile);
                }
                if (scenario is "scope" or "proof")
                {
                    var changed = scenario == "scope" ? open with { Scope = (Policy with { Versions = [2] }).Scope }
                        : open with { Intent = null, Reserved = open.Bound!.Value };
                    File.WriteAllBytes(Path.Combine(path, "automatic-state.json"),
                        Pack(state.WithOpen([changed with { Acknowledged = true }])));
                }
                owner.ConfigureManaged(Profile, state.Revision, Policy with { Revision = 2,
                    Bytes = scenario == "quota" ? open.Reserved - 1 : Policy.Bytes, Count = 1 });
            }
            var before = owner.InspectManaged(Profile);
            var result = await owner.DecideManagedAsync(Profile, before.Revision, open.Operation, AutomaticBackups.ManagedDecision.Reconcile);
            var after = Owner(path, clock).InspectManaged(Profile);
            Require(Encode(before.Plans).SequenceEqual(Encode(after.Plans)) && Hash(File.ReadAllBytes(file)) == digest);
            if (scenario == "same")
            {
                Require(result.Artifact is { HistoricalRevision: 1, Sequence: 1 } && after.Open.Length == 0 &&
                    ManagedRetention.Keep(after, after.Plans.Single().Policy) == null &&
                    ManagedRetention.Plan(after, after.Backups.Select(b => b.Id).ToHashSet()).Rows.Single().Reason == "historical");
                Reject(() => owner.DecideManagedAsync(Profile, before.Revision, open.Operation,
                    AutomaticBackups.ManagedDecision.Reconcile).GetAwaiter().GetResult());
            }
            else if (scenario == "failures")
                Require(after.Plans.Single() is { NeedsDecision: true, Failures: 4, Verified: null } &&
                    after.LastSequence == 5 && result.Artifact?.Sequence == 1 && (await owner.RunManagedAsync(Profile, null, default)).Count == 0);
            else Require(after.Revision == before.Revision && result.Outcome == LocalOutcome.NeedsDecision &&
                result.Reason == (scenario == "quota" ? "reservation-budget" : "historical-" + scenario));
        }

        var (normal, directory, time) = Fresh(root, Policy);
        var limited = OrderedOwner(directory, time, () => throw new BackupReadException(BackupReadIssue.Limit, "fixture"));
        var failure = await limited.CaptureManagedAsync(Profile, PlanId, 1);
        Require(failure is { Outcome: LocalOutcome.Failed, Reason: "content-limit" } &&
            normal.InspectManaged(Profile).Plans.Single() is { Hold: null, Failures: 1, Retry: not null });
        time.Now = time.Now.AddMinutes(15);
        Require((await normal.RunManagedAsync(Profile, null, default)).Single().Outcome == LocalOutcome.Verified);
    }
}
