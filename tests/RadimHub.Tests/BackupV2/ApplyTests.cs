using RadimHub.Shell.BackupV2;
using RadimHub.Backup;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Restore;
using static RadimHub.Backup.BackupComponentIds;

internal static partial class BackupLab
{
    private static async Task ApplyTests()
    {
        foreach (var mode in new[] { RestoreMode.Merge, RestoreMode.Replace })
        foreach (bool omit in new[] { false, true })
        {
            using var lab = Lab.Create();
            string[] ids = [Kalendar, XmlFeedExplorer];
            var selection = lab.InspectSelection(ids);
            var exported = await lab.Publish(selection, true, selection.XmlSnapshot!.Fingerprint);
            Require(exported.State == V2PublicationState.Verified, "publication");
            await lab.Verify(selection.File, default);
            byte[] original = File.ReadAllBytes(lab.Notes);
            var identity = DiskTransaction.Revision(lab.Layout);
            using (omit ? File.Open(lab.Layout, FileMode.Open, FileAccess.Read, FileShare.None) : null)
            {
                RestoreResolution[] decisions = [];
                if (mode == RestoreMode.Merge)
                {
                    await using var draft = await lab.Preview(selection.File, ids, mode, omit, []);
                    var conflict = draft.LegacyProjection.Preview.SelectMany(t => t.Conflicts).Single();
                    decisions = [new(conflict.Key, RestoreChoice.UseIncoming)];
                }
                foreach (bool fail in new[] { true, false })
                {
                    await using var plan = await lab.Preview(selection.File, ids, mode, omit, decisions);
                    Require(File.ReadAllBytes(lab.Notes).SequenceEqual(original), "preview changed notes");
                    Reject(() => lab.Apply(plan, "stale", default));
                    try { lab.Apply(plan, plan.ConfirmationHash, new(true)); throw new Exception("cancel"); }
                    catch (OperationCanceledException) { }
                    bool reached = false;
                    lab.Coordinator.Checkpoint = (p, i) =>
                    {
                        if (p != RestorePoint.AfterApply || i != 0) return;
                        reached = true;
                        if (fail) throw new IOException("synthetic");
                    };
                    var result = lab.Apply(plan, plan.ConfirmationHash, default);
                    Require(reached && result.Transaction.Outcome == (fail ? RestoreOutcome.RolledBack : RestoreOutcome.Committed),
                        result.Transaction.Outcome.ToString());
                    var journal = RestoreJournal.Read(Path.Combine(lab.Recovery, $"completed-{plan.Operation:N}"));
                    Require(journal.Steps.Any(s => s.TargetId == CalendarTransfer.LayoutTargetId) != omit &&
                        result.Incomplete == omit && result.Omitted.Count == (omit ? 1 : 0), "omission journal");
                    if (fail) Require(File.ReadAllBytes(lab.Notes).SequenceEqual(original), "rollback bytes");
                    else
                    {
                        var notes = CalendarTransfer.Read(Path.GetDirectoryName(lab.Notes)!).Notes;
                        Require(notes.Any(n => n.Text == "Zkouška") && notes.Length == (mode == RestoreMode.Merge ? 2 : 1), "data");
                    }
                    Console.WriteLine($"{mode} omit={omit} {result.Transaction.Outcome}");
                }
            }
            if (omit) Require(DiskTransaction.Revision(lab.Layout) == identity, "layout touched");
        }
        await StaleTests();
        foreach (var outcome in new[] { RestoreOutcome.Blocked, RestoreOutcome.Deferred })
        {
            using var lab = Lab.Create();
            var example = new V2RestoreResult(new(outcome), false, [], []);
            lab.Observe(example.Transaction);
            Require(RestorePage.Outcome(example).State == RadimHub.Contracts.WorkState.Failed, "presentation");
            Reject(() => lab.InspectSelection([Kalendar]));
            Console.WriteLine("presentation fixture " + outcome);
        }
    }

    private static async Task StaleTests()
    {
        using var lab = Lab.Create();
        using var other = Lab.Create();
        var seen = lab.InspectSelection([Kalendar, XmlFeedExplorer]);
        await lab.Publish(seen, true, seen.XmlSnapshot!.Fingerprint);
        var sentinel = Fingerprint(other.Target);
        foreach (string path in new[] { other.Notes, lab.Calendar, @"\\?\" + lab.Notes, Path.Combine(lab.Target, "..", "forbidden") })
            Reject(() => lab.RequireTarget(path));
        Task<V2RestorePreview> Preview() => lab.Preview(seen.File, seen.Ids, RestoreMode.Replace, false, []);
        await using (var plan = await Preview())
        {
            Reject(() => other.Apply(plan, plan.ConfirmationHash, default));
            Require(Fingerprint(other.Target) == sentinel, "foreign target");
            string xml = Path.Combine(lab.Target, "Modules", XmlFeedExplorer, "workspace.json");
            File.WriteAllBytes(xml, """{"schemaVersion":2,"section":"Overview","group":null,"search":null,"layout":null}"""u8.ToArray());
            Reject(() => lab.Apply(plan, plan.ConfirmationHash, default));
        }
        await using (var plan = await Preview())
        {
            File.AppendAllText(lab.Notes, " ");
            Reject(() => lab.Apply(plan, plan.ConfirmationHash, default));
        }
        await using (var plan = await Preview())
        {
            Require(CreateHardLinkW(Path.Combine(lab.Target, "extra"), other.Notes, 0), "foreign hardlink");
            Reject(() => lab.Apply(plan, plan.ConfirmationHash, default));
            Require(Fingerprint(other.Target) == sentinel, "foreign bytes");
        }
        Console.WriteLine("rejected stale dependencies, targets, aliases and hardlink");
    }
}
