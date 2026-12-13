using RadimHub.Backup;
using static RadimHub.Backup.AutomaticEvidence;

internal static partial class ManagedTests
{
    internal static async Task ExternalDecisions(string root)
    {
        if (OperatingSystem.IsWindows()) await ExternalWindows(root);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static async Task ExternalWindows(string root)
    {
        foreach (var point in new[] { ManagedPoint.BeforeMirrorDecision, ManagedPoint.MirrorDecided })
        {
            var path = Private(root);
            var clock = new Clock();
            var owner = OrderedOwner(path, clock, () => new { value = "new" });
            owner.MigrateManaged(Profile, true);
            var dest = Path.Combine(path, "destination");
            V2PublicationTests.CreatePrivate(dest);
            owner.ConfigureManaged(Profile, 1, Policy with { Destination = AutomaticBackups.DirectoryIdentity(dest) });
            var local = (await owner.CaptureManagedAsync(Profile, PlanId, 1)).Artifact!;
            foreach (int delay in new[] { 15, 30, 60, 0 })
            {
                await owner.TransferManagedAsync(Profile, local.Id, null, default);
                clock.Now = clock.Now.AddMinutes(delay);
            }
            var before = owner.InspectManaged(Profile);
            await Restart(path, point);
            var after = owner.InspectManaged(Profile);
            Require(after.Revision == before.Revision + (point == ManagedPoint.MirrorDecided ? 1 : 0) &&
                Encode(after.Plans).SequenceEqual(Encode(before.Plans)) && after.LastSequence == before.LastSequence &&
                after.Backups.Single().Identity == local.Identity && !File.Exists(Path.Combine(dest, local.Name)) &&
                Hash(File.ReadAllBytes(Path.Combine(path, local.Name))) == local.Sha256);
            Console.WriteLine("Restart twice PASS " + point);
        }
        foreach (var scenario in new[] { "local", "retry", "verified", "collision", "lost", "staged", "unused" })
        {
            string dest = Private(root);
            var identity = AutomaticBackups.DirectoryIdentity(dest);
            var (owner, path, clock) = Fresh(root, Policy with { Destination = identity });
            owner = OrderedOwner(path, clock, () => new { value = "new" });
            var local = (await owner.CaptureManagedAsync(Profile, PlanId, 1)).Artifact!;
            string target = Path.Combine(dest, local.Name);
            string source = Path.Combine(path, local.Name);
            var op = local.External!.Operation;
            var progress = Encode(owner.InspectManaged(Profile).Plans);
            foreach (int delay in new[] { 15, 30, 60, 0 })
            {
                await owner.TransferManagedAsync(Profile, local.Id, null, default);
                clock.Now = clock.Now.AddMinutes(delay);
            }
            var state = owner.InspectManaged(Profile);
            long rev = state.Revision;
            Task<Mirror> Decide(ExternalDecision choice, string? directory = null, Guid? operation = null) =>
                owner.DecideExternalAsync(Profile, rev, local.Id, operation ?? op, identity, directory ?? dest, choice);
            const ExternalDecision retry = ExternalDecision.Retry;
            const ExternalDecision keep = ExternalDecision.KeepLocalOnly;
            const ExternalDecision ack = ExternalDecision.Acknowledge;
            Reject(() => Decide(retry, Private(root)).GetAwaiter().GetResult());
            Reject(() => Decide(retry, dest + ".missing").GetAwaiter().GetResult());
            Reject(() => Decide(ack, operation: Guid.NewGuid()).GetAwaiter().GetResult());
            using (File.Open(source, FileMode.Open, FileAccess.Read, FileShare.None))
                Reject(() => Decide(keep).GetAwaiter().GetResult());
            owner.Checkpoint = point =>
            {
                if (point != ManagedPoint.BeforeMirrorDecision) return;
                var busy = Owner(path, clock).CheckManagedAsync(Profile, PlanId, default).GetAwaiter().GetResult();
                Require(busy.Local.Single().Outcome == LocalOutcome.Busy);
                throw new IOException("before");
            };
            Reject(() => Decide(ack).GetAwaiter().GetResult());
            Require(owner.InspectManaged(Profile).Revision == rev);
            owner.Checkpoint = point => { if (point == ManagedPoint.MirrorDecided) throw new IOException("after"); };
            Reject(() => Decide(ack).GetAwaiter().GetResult());
            owner = OrderedOwner(path, clock, () => new { value = "new" });
            Reject(() => Decide(retry).GetAwaiter().GetResult());
            rev++;
            Require((await Decide(ack)) is { Acknowledged: true, Attempts: 4, Settled: false });
            Require(owner.DescribeManaged(Profile).BlockedTransfers.Single() == local.Id);
            if (scenario is "verified" or "lost" or "staged" or "unused")
            {
                await BackupFiles.CopyV2Async(path, local.Receipt!, target, op, new([BackupAdapter.Create("Fixture", 1,
                    _ => ValueTask.FromResult(new { value = "new" }))]), default, point =>
                {
                    if ((scenario == "lost" && point == V2PublicationPoint.Renamed) ||
                        (scenario is "staged" or "unused" && point == V2PublicationPoint.BeforeRename)) throw new IOException("stop");
                });
            }
            if (scenario == "collision") File.WriteAllText(target, "foreign");
            if (scenario == "unused")
                Require((await BackupFiles.CloseUnusedAsync(dest, op, new([BackupAdapter.Create("Fixture", 1,
                    _ => ValueTask.FromResult(new { value = "new" }))]), default)).State == V2PublicationState.Unused);
            var mirror = await Decide(scenario is "local" or "unused" ? keep : retry);
            if (scenario is "collision" or "staged")
            {
                Require(mirror.Acknowledged && mirror.Operation == op);
                Require((await Decide(keep)) is { State: MirrorState.NeedsDecision, Settled: false });
                if (scenario == "collision") Require(File.ReadAllText(target) == "foreign");
            }
            else if (scenario == "retry")
            {
                Require(!File.Exists(target) && mirror.Operation != op && mirror.Prior!.Single() == op &&
                    mirror.State == MirrorState.Pending && mirror.Attempts == 0);
                Require((await owner.TransferManagedAsync(Profile, local.Id, dest, default)).State == MirrorState.Verified);
            }
            else if (scenario is "local" or "unused")
                Require(mirror.Settled && (await owner.TransferManagedAsync(Profile, local.Id, dest, default)).Settled && !File.Exists(target));
            else Require(mirror.State == MirrorState.Verified && mirror.Operation == op && Hash(File.ReadAllBytes(target)) == local.Sha256);
            var final = Owner(path, clock).InspectManaged(Profile);
            Require(Encode(final.Plans).SequenceEqual(progress) && Hash(File.ReadAllBytes(source)) == local.Sha256 &&
                final.LastSequence == 1 && ManagedRetention.Replaceable(final.Backups.Single(), final.Plans.Single().Policy,
                    ManagedRetention.Held(final)) == (scenario is not ("collision" or "staged")));
            Reject(() => Pack(final with { Backups = [local with { External = mirror with { Decision = null, State = MirrorState.LocalOnly } }] }));
        }
    }
}
