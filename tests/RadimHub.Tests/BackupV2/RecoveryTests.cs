using RadimHub.Shell.BackupV2;
using RadimHub.Backup;
using RadimHub.Restore;

internal static partial class BackupLab
{
    private static async Task RecoveryTests()
    {
        using var lab = Lab.Create();
        var reader = new V2Context.Reader(lab);
        var gate = new RestoreGate(lab.Recovery);
        void Check(string? reason)
        {
            string snapshot = Audit(lab.Root);
            for (int i = 0; i < 2; i++)
            {
                var report = reader.Journal().Value;
                Require(report?.Reason == reason, report?.Reason ?? "unknown");
                Require(reader.Inventory().Value != null, "inventory");
            }
            var first = snapshot.Split('\n');
            var last = Audit(lab.Root).Split('\n');
            Require(first.Length == last.Length, "entry count");
            for (int i = 0; i < first.Length; i++)
            {
                if (first[i] == last[i]) continue;
                var columns = first[i].Split('|');
                int field = Array.FindIndex(columns, c => !last[i].Split('|').Contains(c));
                throw new InvalidOperationException($"row {i}, field {field}, recovery={columns[0] == lab.Recovery}, pending={columns[0] == gate.Pending}");
            }
        }
        Check("Clean");
        var selection = lab.InspectSelection([BackupComponentIds.Kalendar]);
        await lab.Publish(selection, true, null);
        Guid operation;
        await using (var plan = await lab.Preview(selection.File, selection.Ids, RestoreMode.Replace, false, []))
        {
            operation = plan.Operation;
            Require(lab.Apply(plan, plan.ConfirmationHash, default).Transaction.Outcome == RestoreOutcome.Committed, "fixture");
        }
        Check("Clean");
        Require(reader.Inventory().Value!.Contains(RecoveryArtifactKind.VerifiedV2Archive), "archive");
        RestoreJournal.WriteMarker(gate.Active, operation);
        Check("ArchivedMarker");
        Require(reader.Journal().Value?.State == JournalState.Committed, "terminal");
        string before = Audit(lab.Root);
        using (File.Open(gate.Active, FileMode.Open, FileAccess.Read, FileShare.None))
            Require(reader.Journal().Value?.Reason == "SharingViolation", "locked");
        Require(before == Audit(lab.Root), "lock");
        File.WriteAllText(gate.Active, Guid.NewGuid().ToString("N"));
        Check("UnverifiedJournalOrMarker");
        Directory.CreateDirectory(gate.Pending);
        Check("UnverifiedJournalOrMarker");
        File.WriteAllText(RestoreJournal.JournalPath(gate.Pending), "{}");
        Check("UnverifiedJournalOrMarker");
    }
}
