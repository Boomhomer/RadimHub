using RadimHub.Shell.BackupV2;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Shell.UI;
using M = RadimHub.Shell.BackupV2.ManagedAction;

internal static partial class BackupLab
{
    private static int ManagedWindow()
    {
        var clock = new ManagedClock();
        using var lab = V2Context.Create(Lab.Grant, clock);
        using var form = new V2Window(lab);
        int exit = 1;
        form.Shown += async (_, _) =>
        {
            try
            {
                form.Tabs.SelectedIndex = 1;
                var page = (DraftPage)form.Tabs.SelectedTab!.Controls[0];
                var commands = Find<ComboBox>(page, "command");
                var confirm = Find<CheckBox>(page, "authorize");
                var execute = Find<HubButton>(page, "execute");
                var result = Find<Label>(page, "terminal");
                Find<ComboBox>(page, "preset").SelectedIndex = 2;
                Find<CheckBox>(page, "plan" + BackupComponentIds.Shell).Checked = true;
                Find<TextBox>(page, "hours").Text = "24";
                Find<TextBox>(page, "count").Text = "1";
                Find<TextBox>(page, "budget").Text = "32";
                Find<CheckBox>(page, "enabledPlan").Checked = true;
                async Task Command(M action, string expected, int index = 0)
                {
                    await page.LoadManaged();
                    var items = commands.Items.Cast<DraftPage.Command>().ToArray();
                    commands.SelectedItem = items.Where(i => i.Request.Action == action).ElementAt(index);
                    Require(!execute.Enabled && confirm.Enabled, "confirmation");
                    confirm.Checked = true;
                    Require(execute.Enabled && confirm.Focus(), "focus");
                    if (action is M.Initialize or M.Remove or M.LocalOnly or M.Qualify)
                        form.Shot("manage-confirm-" + action);
                    await page.Execute();
                    Console.WriteLine(action + " " + result.Text);
                    Require(result.Text.Contains(expected) && !execute.Enabled && !confirm.Checked, action.ToString());
                }
                await Command(M.Initialize, "připravena");
                await Command(M.Save, "uložen");
                await Command(M.Now, "ověřena");
                form.Size = form.MinimumSize;
                form.Theme(HubTheme.Light);
                await Command(M.Now, "plný počet");
                form.Shot("manage-count");
                await Command(M.Pin, "Připnuto");
                await Command(M.Now, "ověřena");
                await Command(M.Unpin, "Odepnuto");
                await page.LoadManaged();
                Require(!commands.Items.Cast<DraftPage.Command>().Any(c => c.Request.Action == M.Remove), "unsafe removal");
                ScrollEnd(page);
                form.Shot("manage-protected");
                await Command(M.Qualify, "ověřena");
                await Command(M.Qualify, "ověřena", 1);
                form.Theme(HubTheme.Dark);
                form.ClientSize = new(940, 810);
                await Command(M.Remove, "splněna");
                Find<TextBox>(page, "count").Text = "3";
                Find<CheckBox>(page, "simulate").Checked = true;
                await Command(M.Save, "uložen", 1);
                await Command(M.Now, "ověřena");
                Find<CheckBox>(page, "enabledPlan").Checked = false;
                await Command(M.Save, "uložen", 1);
                await Command(M.Mirror, "rozhodnutí");
                await Command(M.Acknowledge, "Ochrana zůstává");
                await Command(M.LocalOnly, "výslovně jen místní");
                await page.LoadManaged();
                var evidence = Find<Label>(page, "evidence");
                ((ScrollableControl)evidence.Parent!.Parent!).ScrollControlIntoView(evidence);
                form.Shot("manage-inventory");
                Require(evidence.Text.Contains("výslovně jen místní") && evidence.Text.Contains("úklid není povolen"), "inventory");
                Find<CheckBox>(page, "enabledPlan").Checked = true;
                Find<CheckBox>(page, "simulate").Checked = false;
                Find<TextBox>(page, "count").Text = "1";
                await Command(M.Save, "uložen");
                var owner = new AutomaticBackups(lab.Engine, lab.Managed);
                var policy = owner.InspectManaged(lab.ProfileId).Plans.Single(p => p.Policy.Enabled).Policy;
                var start = clock.NowUtc;
                owner.Checkpoint = point => { if (point == ManagedPoint.Published) clock.NowUtc = start.AddDays(-1); };
                var run = await owner.CaptureManagedAsync(lab.ProfileId, policy.Id, 1);
                Require(run.Reason == "clock-during-publication", "clock");
                clock.NowUtc = start.AddHours(2);
                await Command(M.Retain, "Ponecháno");
                await Command(M.Now, "ověřena");
                await Command(M.Reconcile, "plný počet");
                form.Shot("manage-isolated");
                Find<TextBox>(page, "count").Text = "2";
                await Command(M.Save, "uložen", 2);
                await Command(M.Reconcile, "ověřena");
                Require(owner.InspectManaged(lab.ProfileId).Open.Length == 0, "accepted");
                await page.LoadManaged();
                commands.SelectedIndex = 0;
                confirm.Checked = true;
                var state = owner.InspectManaged(lab.ProfileId);
                owner.PinManaged(lab.ProfileId, state.Revision, state.Backups.Last().Id, true);
                await page.Execute();
                Require(result.Text.Contains("zastaral"), "stale");
                form.Shot("manage-stale");
                Console.WriteLine("PASS managed-ui");
                exit = 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            finally { form.Close(); }
        };
        Application.Run(form);
        return exit;
    }
}
