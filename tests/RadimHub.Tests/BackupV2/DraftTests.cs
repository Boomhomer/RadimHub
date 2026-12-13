using RadimHub.Shell.BackupV2;
using RadimHub.Backup;
using RadimHub.Backup.V2;

internal static partial class BackupLab
{
    private static void DraftTests()
    {
        using var lab = Lab.Create();
        var registry = lab.Engine.Registry;
        string[] selection = [BackupComponentIds.Shell];
        var config = DraftPage.Draft(registry, ManagedMode.Configuration, selection, "24", "10", "1024", false);
        var complete = DraftPage.Draft(registry, ManagedMode.Complete, selection, "336", "3", "30720", false);
        Require(!config.Enabled && !complete.Enabled && !config.AllowIncomplete && config.Maximum == 64L << 20 &&
            complete.Maximum == 10 * Budgets.GiB && complete.Bytes == 30 * Budgets.GiB, "presets");
        var max = DraftPage.Draft(registry, ManagedMode.Custom, selection, "8760", "4096", "32768", false);
        Require(max.Bytes == AutomaticEvidence.TotalBudget, "units");
        foreach (var invalid in new[] { "0", "32769", "-1", "1.5", "9223372036854775807" })
        {
            try { DraftPage.Draft(registry, ManagedMode.Custom, selection, "1", "1", invalid, false); }
            catch (Exception e) when (e is InvalidDataException or OverflowException or FormatException) { continue; }
            throw new Exception("budget");
        }
        Reject(() => DraftPage.Draft(registry, ManagedMode.Custom, [BackupComponentIds.XmlFeedExplorer], "1", "1", "1", false));
        Reject(() => DraftPage.Draft(registry, ManagedMode.Custom, selection, "0", "1", "1", false));
        Reject(() => DraftPage.Draft(registry, ManagedMode.Custom, selection, "1", "0", "1", false));
        Reject(() => DraftPage.Draft(registry, ManagedMode.Custom, selection, "1", "1", "1", true));
        Require(DraftPage.Samples.Count(s => !s.Pinned) == 3 && DraftPage.Samples.Sum(s => s.MiB) == 204 &&
            DraftPage.Samples[0].Sequence == null, "inventory");
    }
}
