using System.Runtime.Versioning;
using System.Text;
using RadimHub.Backup;
using RadimHub.Restore;
using static DiskPreviewTests;

// SPB-R01-F01: the only omission accepted by preview, revalidation and journal v2 is the Calendar layout next to
// kalendar.calendar. A generic opt-out of another component, a second omission or a dependent omission is refused before staging.
[SupportedOSPlatform("windows")]
internal static partial class TransactionTests
{
    private class Doc(string component, string id, string path) : DocumentRestoreTarget(component, id, path)
    {
        public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
            PathRemapper paths) => new(ReadCurrent().Revision, Encoding.UTF8.GetBytes(input.Payload.GetProperty("value").GetString()!), [], []);
        protected override void ValidateCandidate(ReadOnlySpan<byte> candidate)
        {
            if (!candidate.EndsWith("new"u8)) throw new InvalidDataException();
        }
    }

    private sealed class Optional(string component, string id, string path, bool allowed = true) : Doc(component, id, path), IIndependentPreviewOmission
    {
        public bool MayOmit(RestoreMode mode, IReadOnlyList<string> otherComponentTargets) => allowed;
    }

    internal static async Task Omissions(string root)
    {
        root = Path.GetFullPath(root);
        foreach (var d in new[] { "published", "staging" }) CreatePrivate(Path.Combine(root, d));
        var gate = new RestoreGate(Path.Combine(root, "recovery"));
        var engine = new BackupEngine(new([
            BackupAdapter.Create("Notes", 1, _ => ValueTask.FromResult(new { value = "new" })),
            BackupAdapter.Create(BackupComponentIds.Kalendar, 1, _ => ValueTask.FromResult(new { value = "new" }))]), null, gate.EnterWriter);
        string archive = Path.Combine(root, "published", "omission.rhbackup");
        Require((await engine.ExportV2InternalAsync(archive, Guid.NewGuid())).Local.State == V2PublicationState.Verified);
        string File(string name)
        {
            string path = Path.Combine(root, name);
            System.IO.File.WriteAllText(path, "old");
            return path;
        }
        var calendar = new Doc(BackupComponentIds.Kalendar, "kalendar.calendar", File("calendar.json"));
        var layout = new Optional(BackupComponentIds.Kalendar, "kalendar.workspace", File("workspace.json"));

        async Task Refused(string name, IRestoreTarget[] targets, string[] selection, string[] omit)
        {
            var planner = new RestorePlanner(engine, targets);
            try
            {
                await using var preview = await planner.PreviewV2Async(archive, Path.Combine(root, "staging"), gate.Root, selection,
                    RestoreMode.Replace, omitTargets: omit);
                throw new Exception("Omission accepted: " + name);
            }
            catch (InvalidDataException) { }
            Require(!Directory.EnumerateFiles(Path.Combine(root, "staging"), "candidate-*").Any() && !Directory.Exists(gate.Pending) &&
                targets.OfType<DocumentRestoreTarget>().All(t => System.IO.File.ReadAllText(t.FilePath) == "old"));
        }

        // A generic opt-out outside Calendar, even with a willing policy.
        await Refused("other component", [new Optional("Notes", "notes.extra", File("extra.txt")), new Doc("Notes", "A.notes", File("a.txt"))],
            ["Notes"], ["notes.extra"]);
        // Two omissions, one of them the supported layout.
        await Refused("second omission", [calendar, layout, new Optional(BackupComponentIds.Kalendar, "kalendar.extra", File("k-extra.json"))],
            [BackupComponentIds.Kalendar], ["kalendar.workspace", "kalendar.extra"]);
        // The mandatory calendar target cannot be omitted.
        await Refused("mandatory target", [calendar, layout], [BackupComponentIds.Kalendar], ["kalendar.calendar"]);
        // Layout without kalendar.calendar would leave no qualified peer.
        await Refused("dependent target", [layout, new Doc(BackupComponentIds.Kalendar, "kalendar.other", File("k-other.json"))],
            [BackupComponentIds.Kalendar], ["kalendar.workspace"]);
        // The domain policy refuses.
        await Refused("domain dependency", [calendar, new Optional(BackupComponentIds.Kalendar, "kalendar.workspace", File("ws2.json"), false)],
            [BackupComponentIds.Kalendar], ["kalendar.workspace"]);

        // Positive control: the qualified single omission plans, commits and journals the same contract.
        var planner = new RestorePlanner(engine, [calendar, layout]);
        await using var plan = await planner.PreviewV2Async(archive, Path.Combine(root, "staging"), gate.Root, [BackupComponentIds.Kalendar],
            RestoreMode.Replace, omitTargets: ["kalendar.workspace"]);
        Require(plan.Incomplete && plan.Omitted is [{ Id: "kalendar.workspace" }]);
        var result = new RestoreCoordinator(gate, planner).ApplyV2(plan, plan.ConfirmationHash);
        Expect(result.Transaction, RestoreOutcome.Committed);
        Require(result.Incomplete && System.IO.File.ReadAllText(calendar.FilePath) == "new" && System.IO.File.ReadAllText(layout.FilePath) == "old");
    }
}
