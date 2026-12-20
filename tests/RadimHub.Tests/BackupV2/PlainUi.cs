using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;

// SPB-V2-07B-INT-2: the Shell's internal V2 window without fixtures. It shows no fixture control and no invented
// inventory, keeps manifest time, check time and Sequence apart, and reaches CAL-R09 through a real foreign lock.
internal static partial class BackupLab
{
    private static int PlainUi()
    {
        using var lab = Lab.Create(fixtures: false);
        using var form = new V2Window(lab);
        int result = 0;
        Console.WriteLine(lab.Root);
        form.Shown += async (_, _) =>
        {
            try { await Plain(form); }
            catch (Exception ex) { Console.Error.WriteLine(ex); result = 1; }
            finally { form.Close(); }
        };
        Application.Run(form);
        return result;
    }

    private static IEnumerable<string> Texts(Control root) =>
        root.Controls.Cast<Control>().SelectMany(c => Texts(c).Prepend(c.Text));

    private static async Task Plain(V2Window form)
    {
        await Task.Yield();
        var lab = form.Context;
        Require(!lab.Grant.Fixtures, "grant");
        form.Tabs.SelectedIndex = 1;
        await Task.Yield();
        Require(!Texts(form.Tabs.SelectedTab!).Any(t => t.Contains("Příklady evidence", StringComparison.Ordinal) ||
            t.Contains("syntetická data", StringComparison.Ordinal)), "draft fixtures");
        form.Shot("plain-draft");
        form.Tabs.SelectedIndex = 0;
        var page = form.Manual;
        Find<CheckBox>(page, BackupComponentIds.XmlFeedExplorer).Checked = false;
        await page.Export();
        var publication = Find<Label>(page, "publication").Text;
        Require(lab.Published.Count == 1 && publication.Contains("Čas manifestu  •  ") &&
            publication.Contains("Ověřeno touto kontrolou  •  ") && publication.Contains("Pořadí v evidenci  •  nedoloženo"), publication);
        form.Shot("plain-manual");
        form.Tabs.SelectedIndex = 2;
        var restore = form.Restore;
        await Task.Yield();
        Require(!Find<CheckBox>(restore, "locked").Visible && Find<CheckBox>(restore, "restore" + BackupComponentIds.Kalendar).Visible,
            "fixture lock visible");
        await restore.Verify();
        var metadata = Find<Label>(restore, "metadata").Text;
        Require(metadata.Contains("Čas manifestu") && metadata.Contains("Pořadí v evidenci  •  nedoloženo"), metadata);
        // Only the production host (V2Live) prepares the folder of the collections of Mastermind and Archivist.
        foreach (var id in new[] { BackupComponentIds.ImageConverter, BackupComponentIds.Rozcestnik, "Mastermind", "Archivist" })
            Find<CheckBox>(restore, "restore" + id).Checked = false;
        Find<ComboBox>(restore, "mode").SelectedIndex = 1;
        // A foreign program holds the target layout: the same CAL-R09 refusal and offer as with the fixture lock.
        string before = Fingerprint(lab.Target);
        using (File.Open(lab.Layout, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await restore.Preview(false);
            Require(Find<HubButton>(restore, "omit").Visible && Find<Label>(restore, "plan").Text == "",
                Find<Label>(restore, "restoreStatus").Text);
            ScrollEnd(restore);
            form.Shot("plain-refused");
            await restore.Preview(true);
            Require(Find<Label>(restore, "plan").Text.Contains("nezmění"), Find<Label>(restore, "restoreStatus").Text);
            form.Theme(HubTheme.Light);
            ScrollEnd(restore);
            form.Shot("plain-omitted");
        }
        Require(Fingerprint(lab.Target) == before, "preview changed target");
        // Without the lock no omission is offered: a plain preview takes the full plan.
        Find<ComboBox>(restore, "mode").SelectedIndex = 0;
        Find<ComboBox>(restore, "mode").SelectedIndex = 1;
        await restore.Preview(false);
        Require(!Find<HubButton>(restore, "omit").Visible && Find<Label>(restore, "plan").Text.Length > 0,
            Find<Label>(restore, "restoreStatus").Text);
    }
}
