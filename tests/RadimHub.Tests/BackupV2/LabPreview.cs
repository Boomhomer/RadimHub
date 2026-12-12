using RadimHub.Shell.BackupV2;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Restore;


internal static partial class BackupLab
{
    private sealed class LabClock : TimeProvider
    {
        internal long Elapsed;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Elapsed;
    }

    private static async Task PreviewTests()
    {
        using var lab = Lab.Create();
        string[] ids = [BackupComponentIds.Kalendar, BackupComponentIds.XmlFeedExplorer];
        var seen = lab.InspectSelection(ids);
        var exported = await lab.Publish(seen, true, seen.XmlSnapshot!.Fingerprint);
        Require(exported.State == V2PublicationState.Verified, "export");
        var archive = await lab.Verify(seen.File, default);
        Require(archive.Components.Count == 2, "component count");
        var incompatible = await new BackupEngine(new BackupRegistry([])).ReadInternalAsync(seen.File);
        Require(incompatible.IsIncomplete && incompatible.Components.All(c => c.Status == BackupComponentStatus.UnknownComponent),
            "unknown component");
        string file = seen.File;
        string original = Fingerprint(lab.Target);
        Reject(() => lab.Verify(lab.Calendar, default).GetAwaiter().GetResult());
        Reject(() => lab.Preview(file, [ids[1]], RestoreMode.Replace, true, []).GetAwaiter().GetResult());
        Reject(() => lab.Planner.PreviewV2Async(file, lab.Stage, lab.Recovery, ids, RestoreMode.Replace,
            [CalendarTransfer.TargetId]).GetAwaiter().GetResult());
        var clock = new LabClock();
        await using (var plan = await lab.Preview(file, ids, RestoreMode.Replace, false, [], clock: clock))
        {
            Require(plan.LegacyProjection.Preview.Count == 4 && plan.Capacity.Count > 0, "Replace + Synapse");
            clock.Elapsed = TimeSpan.FromMinutes(31).Ticks;
            try { plan.RequireConfirmation(plan.ConfirmationHash); throw new Exception("expired"); }
            catch (InvalidOperationException) { }
        }
        await using (var plan = await lab.Preview(file, ids, RestoreMode.Merge, false, []))
        {
            var key = plan.LegacyProjection.Preview.SelectMany(x => x.Conflicts).Single().Key;
            await plan.DisposeAsync();
            await using var resolved = await lab.Preview(file, ids, RestoreMode.Merge, false, [new(key, RestoreChoice.UseIncoming)]);
            Require(plan.ConfirmationHash != resolved.ConfirmationHash &&
                resolved.LegacyProjection.Preview.All(x => x.Conflicts.Count == 0), "resolution");
            Reject(() => resolved.RequireConfirmation(plan.ConfirmationHash));
        }
        using (File.Open(lab.Layout, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Reject(() => lab.Preview(file, ids, RestoreMode.Replace, false, []).GetAwaiter().GetResult());
            // INT-2: the public CAL-R09 predicate accepts exactly this refusal and nothing that merely resembles it.
            try { await lab.Preview(file, ids, RestoreMode.Replace, false, []); throw new Exception("R09 refusal"); }
            catch (Exception refused) when (refused.Message != "R09 refusal")
            {
                Require(CalendarTransfer.IsLayoutUnavailable(refused), "R09 predicate");
                Require(!CalendarTransfer.IsLayoutUnavailable(new IOException(refused.Message)) &&
                    !CalendarTransfer.IsLayoutUnavailable(new InvalidDataException("jiná chyba")), "R09 predicate negative");
            }
            await using var plan = await lab.Preview(file, ids, RestoreMode.Replace, true, []);
            Require(plan.Incomplete && plan.Omitted.Single().Id == CalendarTransfer.LayoutTargetId &&
                plan.LegacyProjection.Preview.All(p => p.TargetId != CalendarTransfer.LayoutTargetId), "R09");
        }
        try { await using var bad = await lab.Preview(file, ids, RestoreMode.Merge, false, [], new(true)); throw new Exception("cancel"); }
        catch (OperationCanceledException) { }
        Require(File.ReadAllBytes(lab.Notes).SequenceEqual(CalendarTransfer.Read(Path.GetDirectoryName(lab.Notes)!).ToJson()), "valid notes");
        Require(original == Fingerprint(lab.Target), "preview changed target");
        File.AppendAllText(file, "x");
        Reject(() => lab.Verify(file, default).GetAwaiter().GetResult());
        foreach (byte[] bytes in new byte[][] { [1, 2, 3], [80, 75, 3, 4, 0] })
        {
            string bad = Path.Combine(lab.Archives, Guid.NewGuid().ToString("N") + ".rhbackup");
            File.WriteAllBytes(bad, bytes);
            Reject(() => lab.Engine.ReadInternalAsync(bad).GetAwaiter().GetResult());
        }
    }
}
