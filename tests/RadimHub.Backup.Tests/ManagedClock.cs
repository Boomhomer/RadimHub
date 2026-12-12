using System.Runtime.Versioning;
using RadimHub.Backup;
using static RadimHub.Backup.AutomaticEvidence;

internal static partial class ManagedTests
{
    [SupportedOSPlatform("windows")]
    private static async Task PublicationClock(string root)
    {
        foreach (var shift in new[] { TimeSpan.FromDays(-365), TimeSpan.FromTicks(-1), TimeSpan.FromDays(365) })
        {
            var (owner, path, clock) = Fresh(root, Policy);
            var other = Guid.NewGuid();
            owner.ConfigureManaged(Profile, 2, Policy with { Id = other });
            var start = clock.Now;
            using var cancel = new CancellationTokenSource();
            owner.Checkpoint = point =>
            {
                if (point != ManagedPoint.Published) return;
                clock.Now += shift;
                if (shift.Ticks == -1) cancel.Cancel();
            };
            var result = await owner.CaptureManagedAsync(Profile, PlanId, 1, token: cancel.Token);
            if (shift > TimeSpan.Zero)
            {
                Require(result.Artifact?.CapturedUtc == start && result.Artifact.PublishedUtc == clock.Now);
                continue;
            }
            var next = Owner(path, clock);
            var state = next.InspectManaged(Profile);
            var open = state.Open.Single();
            Require(result.Outcome == LocalOutcome.NeedsDecision && state.Capture == null &&
                open is { Reason: "clock-during-publication", Sequence: 1, Intent: not null } && open.Reserved > 0);
            var file = Path.Combine(path, ManagedArtifact.NameOf(open.Operation));
            var digest = Hash(File.ReadAllBytes(file));
            const AutomaticBackups.ManagedDecision reconcile = AutomaticBackups.ManagedDecision.Reconcile;
            Require((await next.DecideManagedAsync(Profile, state.Revision, open.Operation, reconcile)).Reason == open.Reason);
            Require(next.InspectManaged(Profile).Revision == state.Revision);
            Require((await next.CaptureManagedAsync(Profile, other, 1)).Outcome == LocalOutcome.Verified);
            clock.Now = start.AddHours(1);
            Reject(() => next.DecideManagedAsync(Profile, state.Revision, open.Operation, reconcile).GetAwaiter().GetResult());
            var late = await next.DecideManagedAsync(Profile, next.InspectManaged(Profile).Revision, open.Operation, reconcile);
            Require(late.Artifact?.Sequence == 1 && late.Artifact.CapturedUtc == start && late.Artifact.PublishedUtc == clock.Now &&
                next.InspectManaged(Profile).Plans.Single(p => p.Policy.Id == PlanId).Verified == null &&
                Hash(File.ReadAllBytes(file)) == digest);
        }
        var (edge, directory, time) = Fresh(root, Policy);
        foreach (var invalid in new[] { DateTimeOffset.MinValue, DateTimeOffset.MaxValue, time.Now.ToOffset(TimeSpan.FromHours(1)) })
        {
            time.Now = invalid;
            Require((await edge.CaptureManagedAsync(Profile, PlanId, 1)).Reason == "clock-range");
            Require(edge.InspectManaged(Profile).Revision == 2);
        }
        await Restart(directory, ManagedPoint.PublicationRenamed, rollback: true);
    }
}
