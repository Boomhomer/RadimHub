using System.Runtime.Versioning;
using RadimHub.Backup;
using static RadimHub.Backup.AutomaticEvidence;

internal static partial class ManagedTests
{
    [SupportedOSPlatform("windows")]
    private static async Task Reservations(string root)
    {
        foreach (var scenario in new[] { "tight", "room", "legacy", "broken", "missing", "over" })
        {
            long bytes = scenario == "room" ? 1600 : 1050;
            var (owner, path, clock) = Fresh(root, Policy with { Count = 8, Bytes = bytes });
            owner.Checkpoint = point => { if (point == ManagedPoint.PublicationRenamed) throw new IOException("fixture"); };
            Require((await owner.CaptureManagedAsync(Profile, PlanId, 1)).Outcome == LocalOutcome.Uncertain);
            var active = owner.InspectManaged(Profile).Capture!;
            string file = Path.Combine(path, ManagedArtifact.NameOf(active.Operation));
            string index = Path.Combine(path, "automatic-state.json");
            var digest = Hash(File.ReadAllBytes(file));
            long length = new FileInfo(file).Length;
            Require(length * 2 > 1050 && length * 2 < 1600);
            File.Move(file, file + ".aside");
            var intent = Directory.GetFiles(path, ".radimhub-v2-*.intent").Single();
            if (scenario == "broken") File.WriteAllText(intent, "{}");
            if (scenario == "missing") File.Move(intent, intent + ".aside");
            var next = Owner(path, clock);
            Require((await next.RecoverCaptureAsync(Profile)).Outcome == LocalOutcome.NeedsDecision);
            var state = next.InspectManaged(Profile);
            var open = state.Open.Single();
            Require(open.Bound == bytes && open.Sequence == 1 &&
                open.Reserved == (scenario is "broken" or "missing" ? bytes : length));
            await next.DecideManagedAsync(Profile, state.Revision, active.Operation, AutomaticBackups.ManagedDecision.Retain);
            state = next.InspectManaged(Profile);
            open = state.Open.Single();
            if (scenario == "legacy")
            {
                var old = state.WithOpen([open with { Bound = null, Intent = null, Reserved = 1 }]);
                File.WriteAllBytes(index, Pack(old));
                Require(!System.Text.Encoding.UTF8.GetString(Pack(old)).Contains("\"bound\""));
            }
            if (scenario == "over")
            {
                // Model a previously admitted commitment that leaves exactly one byte too little.
                long rest = bytes - length + 1;
                File.WriteAllBytes(index, Pack(state.WithOpen([open, open with { Operation = Guid.NewGuid(),
                    Intent = null, Bound = rest, Reserved = rest, Sequence = null }])));
            }
            clock.Now = clock.Now.AddHours(2);
            var second = await next.CaptureManagedAsync(Profile, PlanId, 1, runNow: true);
            Require(second.Outcome == (scenario == "room" ? LocalOutcome.Verified : LocalOutcome.NeedsDecision));
            if (scenario == "legacy") Require(second.Reason == "unknown-reservation");
            File.Move(file + ".aside", file);
            var restarted = Owner(path, clock);
            var revision = restarted.InspectManaged(Profile).Revision;
            var late = await restarted.DecideManagedAsync(Profile, revision, active.Operation, AutomaticBackups.ManagedDecision.Reconcile);
            var final = restarted.InspectManaged(Profile);
            Require(Hash(File.ReadAllBytes(file)) == digest && final.Backups.Sum(b => b.Size) <= bytes);
            if (scenario is "room" or "tight")
            {
                Require(late.Artifact?.Sequence == 1 && final.Open.Length == 0 &&
                    final.Backups.Length == (scenario == "room" ? 2 : 1));
                Reject(() => restarted.DecideManagedAsync(Profile, revision, active.Operation,
                    AutomaticBackups.ManagedDecision.Reconcile).GetAwaiter().GetResult());
            }
            else Require(late.Outcome == LocalOutcome.NeedsDecision && final.Open.Length > 0 && final.Revision == revision);
        }
    }
}
