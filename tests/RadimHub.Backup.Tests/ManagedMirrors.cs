using RadimHub.Backup;
using static RadimHub.Backup.AutomaticEvidence;

internal static partial class ManagedTests
{
    internal static Task Mirrors(string root) => Mirrors(root, null);

    // SPB-V2-08 (P-05/GAP-03): the same scenarios with the mirror destination on another fixed NTFS volume, under a private
    // folder of the approved test target. Nothing outside that folder is written.
    internal static async Task Mirrors(string root, string? destinationRoot)
    {
        if (!OperatingSystem.IsWindows()) return;
        foreach (string scenario in new[] { "copy", "confirm", "retry", "limit", "collision", "replace", "cancel", "different" })
        {
            string path = Private(root);
            var clock = new Clock();
            var owner = Owner(path, clock);
            owner.MigrateManaged(Profile, true);
            string destination = destinationRoot is null ? Path.Combine(path, "destination") : Private(destinationRoot);
            if (destinationRoot is null) V2PublicationTests.CreatePrivate(destination);
            else
            {
                Require(Path.GetPathRoot(destination) != Path.GetPathRoot(path));
                File.WriteAllText(Path.Combine(path, ".managed-destination"), destination);
            }
            owner.ConfigureManaged(Profile, 1, Policy with { Destination = AutomaticBackups.DirectoryIdentity(destination) });
            var local = (await owner.RunManagedAsync(Profile, null, default)).Single().Artifact!;
            string target = Path.Combine(destination, local.Name);
            string source = Path.Combine(path, local.Name);
            var progress = owner.InspectManaged(Profile).Plans.Single();
            var operation = local.External!.Operation;
            if (scenario is "copy" or "confirm")
            {
                await Restart(path, scenario == "copy" ? ManagedPoint.Copying : ManagedPoint.Mirrored);
                var result = owner.InspectManaged(Profile).Backups.Single().External!;
                Require(result.Operation == operation && result.Attempts == 1 && File.Exists(target) == (scenario == "confirm"));
            }
            else if (scenario == "limit")
            {
                foreach (int delay in new[] { 15, 30, 60, 0 })
                {
                    var value = await owner.TransferManagedAsync(Profile, local.Id, null, default);
                    Require(value.Operation == operation && (delay == 0 ? value.State == MirrorState.NeedsDecision :
                        value.RetryUtc == clock.Now.AddMinutes(delay)));
                    clock.Now = clock.Now.AddMinutes(delay);
                }
                Require((await owner.TransferManagedAsync(Profile, local.Id, destination, default)).State == MirrorState.NeedsDecision);
            }
            else if (scenario == "collision")
            {
                File.WriteAllText(target, "foreign");
                var value = await owner.TransferManagedAsync(Profile, local.Id, destination, default);
                Require(value.State is MirrorState.NeedsDecision or MirrorState.Uncertain && File.ReadAllText(target) == "foreign");
            }
            else if (scenario == "different")
            {
                var value = await owner.TransferManagedAsync(Profile, local.Id, Private(root), default);
                Require(value.State == MirrorState.NeedsDecision && !File.Exists(target));
            }
            else
            {
                bool cancel = scenario == "cancel";
                var first = await owner.TransferManagedAsync(Profile, local.Id, null, new CancellationToken(cancel));
                Require(first.State == (cancel ? MirrorState.Cancelled : MirrorState.Failed));
                Require((await owner.TransferManagedAsync(Profile, local.Id, destination, default)) == first);
                clock.Now = clock.Now.AddMinutes(15);
                if (scenario == "replace")
                {
                    File.Move(source, source + ".saved");
                    File.Copy(source + ".saved", source);
                }
                var value = await owner.TransferManagedAsync(Profile, local.Id, destination, default);
                Require(value.Attempts == 2 && value.Operation == operation);
                if (scenario == "replace") Require(value.State == MirrorState.NeedsDecision && !File.Exists(target));
                else Require(value.State == MirrorState.Verified && value.Receipt!.Sha256 == local.Sha256 &&
                    Hash(File.ReadAllBytes(target)) == local.Sha256);
            }
            var after = owner.InspectManaged(Profile);
            Require(after.Plans.Single().Verified == progress.Verified && after.Backups.Single().Id == local.Id &&
                Hash(File.ReadAllBytes(source)) == local.Sha256);
        }
    }
}
