using System.Runtime.Versioning;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using static RadimHub.Backup.AutomaticEvidence;

internal static partial class ManagedTests
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool CreateHardLink(string link, string target, IntPtr reserved);
    private static readonly Guid PlanId = Guid.Parse("96edcdbc-9dae-4dfb-a978-bb3d68c4b270");
    private static ManagedPlan Policy => new(PlanId, 1, ManagedMode.Custom, ["Fixture"], true, 1, 1, Budgets.GiB, false, null, [1]);

    [SupportedOSPlatform("windows")]
    private static async Task Publication(string root)
    {
        foreach (var point in new[] { ManagedPoint.Reserved, ManagedPoint.StagingCreated, ManagedPoint.StagingRecorded,
            ManagedPoint.PublicationReady, ManagedPoint.PublicationRenamed, ManagedPoint.Published, ManagedPoint.Recording,
            ManagedPoint.Recorded })
        {
            string path = Private(root);
            var owner = Owner(path);
            await owner.RunIfDueAsync(new() { Enabled = true });
            owner.MigrateManaged(Profile);
            owner.ConfigureManaged(Profile, 1, Policy);
            await Restart(path, point);
            if (point is ManagedPoint.Reserved or ManagedPoint.StagingRecorded or ManagedPoint.PublicationReady)
            {
                // Retry is pending after the counted interruption; the profile itself is not blocked.
                Require((await owner.CaptureManagedAsync(Profile, PlanId, 1)).Outcome == LocalOutcome.Skipped);
                continue;
            }
            if (point == ManagedPoint.StagingCreated)
            {
                await Decide(owner, path);
                continue;
            }
            var state = owner.InspectManaged(Profile);
            var index = File.ReadAllBytes(Path.Combine(path, "automatic-state.json"));
            Reject(() => owner.SetPinned(state.Backups.First().Id, true));
            Reject(() => owner.RunIfDueAsync(new() { Enabled = true }).GetAwaiter().GetResult());
            Require(index.SequenceEqual(File.ReadAllBytes(Path.Combine(path, "automatic-state.json"))));
            var item = state.Backups.Last();
            using (var stream = await owner.OpenManagedAsync(Profile, item.Id)) Require(stream.Length == item.Size);
            var big = item with { Size = 5 * Budgets.GiB, Receipt = item.Receipt! with { Length = 5 * Budgets.GiB } };
            Require(Unpack(Pack(state with { Backups = [big] })).Backups.Single().Size == big.Size);
            Reject(() => Pack(state with { Backups = [big with { Format = 3 }] }));
            Reject(() => Pack(state with { Backups = [big with { Receipt = big.Receipt! with { FileName = "../foreign" } }] }));
            owner.PinManaged(Profile, 4, item.Id, true);
            Require(Owner(path).InspectManaged(Profile).Backups.Last().Pinned);
            owner.PinManaged(Profile, 5, item.Id, false);
            Require((await owner.CaptureManagedAsync(Profile, PlanId, 1)).Outcome == LocalOutcome.Skipped);
        }
        foreach (string fault in new[] { "lock", "swap", "intent", "link", "hard" })
        {
            string path = Private(root);
            var owner = Owner(path);
            await owner.RunIfDueAsync(new() { Enabled = true });
            string file = Path.Combine(path, "automatic-state.json");
            var bytes = File.ReadAllBytes(file);
            using var locked = fault == "lock" ? File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None) : null;
            if (fault is "link" or "hard")
            {
                string other = file + ".other";
                File.Move(file, other);
                if (fault == "link") File.CreateSymbolicLink(file, other);
                else Require(CreateHardLink(file, other, IntPtr.Zero));
            }
            owner.Checkpoint = point =>
            {
                if (point != ManagedPoint.BeforeReplace) return;
                if (fault == "swap") { File.Move(file, file + ".orig"); File.WriteAllBytes(file, bytes); }
                if (fault == "intent") File.WriteAllText(Path.Combine(path, ".managed-migration.intent"), "{}");
            };
            Reject(() => owner.MigrateManaged(Profile));
            locked?.Dispose();
            Require(File.ReadAllBytes(fault == "link" ? file + ".other" : file).SequenceEqual(bytes));
        }
        Reject(() => Owner(root).MigrateManaged(Profile));
        string interrupted = Private(root);
        var capture = Owner(interrupted);
        capture.MigrateManaged(Profile, true);
        capture.ConfigureManaged(Profile, 1, Policy);
        capture.Checkpoint = p => { if (p == ManagedPoint.Recording) throw new IOException("injected"); };
        Reject(() => capture.CaptureManagedAsync(Profile, PlanId, 1).GetAwaiter().GetResult());
        var pending = capture.InspectManaged(Profile).Capture!;
        string archive = Path.Combine(interrupted, ManagedArtifact.NameOf(pending.Operation));
        File.Move(archive, archive + ".saved");
        File.Copy(archive + ".saved", archive);
        Require((await Owner(interrupted).RecoverCaptureAsync(Profile)).Outcome == LocalOutcome.NeedsDecision &&
            File.Exists(archive) && capture.InspectManaged(Profile) is { Capture: null } isolated &&
            isolated.Open.Single().Operation == pending.Operation);
        capture.Checkpoint = null;
        await Decide(capture, interrupted);
        Require(File.Exists(archive) && File.Exists(archive + ".saved"));
    }

    // R13-B: an isolated operation leaves only bound, typed decisions; none of them removes anything.
    [SupportedOSPlatform("windows")]
    private static async Task Decide(AutomaticBackups owner, string path)
    {
        var state = owner.InspectManaged(Profile);
        var open = state.Open.Single();
        var files = Directory.GetFiles(path).Order().ToArray();
        Require((await owner.CaptureManagedAsync(Profile, PlanId, 1, runNow: true)).Outcome == LocalOutcome.NeedsDecision &&
            (await owner.RunManagedAsync(Profile, PlanId, default)).Count == 0);
        Reject(() => owner.DecideManagedAsync(Profile, state.Revision - 1, open.Operation,
            AutomaticBackups.ManagedDecision.Retain).GetAwaiter().GetResult());
        Reject(() => owner.DecideManagedAsync(Profile, state.Revision, Guid.NewGuid(),
            AutomaticBackups.ManagedDecision.Retain).GetAwaiter().GetResult());
        var again = await owner.DecideManagedAsync(Profile, state.Revision, open.Operation, AutomaticBackups.ManagedDecision.Reconcile);
        Require(again.Outcome == LocalOutcome.NeedsDecision && owner.InspectManaged(Profile).Revision == state.Revision &&
            Directory.GetFiles(path).Order().SequenceEqual(files));
        await owner.DecideManagedAsync(Profile, state.Revision, open.Operation, AutomaticBackups.ManagedDecision.Retain);
        var kept = owner.InspectManaged(Profile);
        Require(kept.Open.Single() == open with { Acknowledged = true } && !AutomaticBackups.Blocked(kept, PlanId) &&
            Directory.GetFiles(path).Where(f => !f.EndsWith("automatic-state.json")).Order()
                .SequenceEqual(files.Where(f => !f.EndsWith("automatic-state.json"))));
        // A replay at the same current revision must leave the acknowledged hold intact.
        Require((await owner.DecideManagedAsync(Profile, kept.Revision, open.Operation,
            AutomaticBackups.ManagedDecision.Retain)).Outcome == LocalOutcome.NeedsDecision &&
            owner.InspectManaged(Profile).Revision == kept.Revision);
        // Documents written before R13 keep their digest: the optional members are absent while unused.
        Require(!System.Text.Encoding.UTF8.GetString(Pack(kept with { Unresolved = null })).Contains("unresolved"));
        var resumed = await owner.CaptureManagedAsync(Profile, PlanId, 1, runNow: true);
        Require(owner.InspectManaged(Profile).Open.Single().Operation == open.Operation);
        if (open.Intent == null)
        {
            // StagingCreated has no durable length proof. Acknowledgment cannot free its entire plan budget.
            Require(open.Bound == Policy.Bytes && open.Reserved == open.Bound &&
                resumed is { Outcome: LocalOutcome.NeedsDecision, Reason: "budget" } &&
                owner.InspectManaged(Profile).Revision == kept.Revision);
            return;
        }
        Require(resumed.Outcome == LocalOutcome.Verified);
        // HOTFIX-Q04: the isolated operation keeps its reserved number; the next capture is numbered after it.
        Require(owner.InspectManaged(Profile) is { } numbered && numbered.Backups.Last().Sequence == open.Sequence + 1 &&
            numbered.LastSequence == open.Sequence + 1);
    }
}
