using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;
using M = RadimHub.Shell.BackupV2.ManagedAction;

// SPB-V2-07B-CLOSE (FIN-7): the scenarios the FIN-7b window run did not walk, through the real internal WinForms page:
// a non-empty synthetic V1 migration, the budget hold of the page and of the engine, a cancellation during long simulated
// I/O, a profile held by another long operation, and a decision that is opened again after the composition restarts.
internal static partial class BackupLab
{
    private static int ManagedWindowClose()
    {
        string root;
        Guid item;
        using (var lab = V2Context.Create(Lab.Grant))
        {
            root = Path.GetFileName(lab.Root);
            // A synthetic V1 automatic backup in the managed folder: the input of a non-empty migration.
            var legacy = new AutomaticBackups(lab.Engine, lab.Managed).RunIfDueAsync(new BackupSchedule { Enabled = true },
                [BackupComponentIds.Shell]).GetAwaiter().GetResult();
            Require(legacy.Status == ScheduledBackupStatus.Created, "V1 fixture " + legacy.Status);
            item = RunWindow(lab, FirstSession);
            lab.Dispose();
            Require(lab.Drained.Wait(TimeSpan.FromSeconds(60)), "drain");
        }
        using (var lab = V2Context.Resume(Lab.Grant, root))
        {
            Require(lab.Startup.Outcome == RadimHub.Restore.RestoreOutcome.Clean, "restart " + lab.Startup.Outcome);
            RunWindow(lab, (form, page) => Reopened(form, page, lab, item));
        }
        Console.WriteLine("PASS managed-ui-close");
        return 0;
    }

    private static Guid RunWindow(V2Context lab, Func<V2Window, DraftPage, Task<Guid>> steps)
    {
        using var form = new V2Window(lab);
        Guid result = default;
        Exception? failure = null;
        form.Shown += async (_, _) =>
        {
            try
            {
                form.Tabs.SelectedIndex = 1;
                result = await steps(form, (DraftPage)form.Tabs.SelectedTab!.Controls[0]);
            }
            catch (Exception ex) { failure = ex; }
            finally { form.Close(); }
        };
        Application.Run(form);
        if (failure != null) throw new Exception("managed-ui-close", failure);
        return result;
    }

    private static async Task<string> Command(DraftPage page, M action, Func<DraftPage.Command, bool>? pick = null)
    {
        await page.LoadManaged();
        var commands = Find<ComboBox>(page, "command");
        commands.SelectedItem = commands.Items.Cast<DraftPage.Command>().First(c => c.Request.Action == action && (pick?.Invoke(c) ?? true));
        Find<CheckBox>(page, "authorize").Checked = true;
        await page.Execute();
        string text = Find<Label>(page, "terminal").Text;
        Console.WriteLine(action + " " + text);
        return text;
    }

    private static async Task<Guid> FirstSession(V2Window form, DraftPage page)
    {
        var lab = form.Context;
        var owner = new AutomaticBackups(lab.Engine, lab.Managed);
        var evidence = Find<Label>(page, "evidence");

        // 1. Non-empty V1 migration: offered only under the fixture grant, the V1 record stays protected and unordered.
        await page.LoadManaged();
        var offer = Find<ComboBox>(page, "command").Items.Cast<DraftPage.Command>().Single();
        Require(offer.Request.Action == M.Initialize && offer.Caption == "Převést testovací evidenci" && offer.Impact.Contains("Vstupních souborů"),
            offer.Caption + offer.Impact);
        Require((await Command(page, M.Initialize)).Contains("připravena"), "migration");
        var migrated = owner.InspectManaged(lab.ProfileId);
        Require(migrated.Backups is [{ Format: 1, Sequence: null }], "V1 record");
        await page.LoadManaged();
        Require(evidence.Text.Contains("historická ochrana") || evidence.Text.Contains("chráněno"), evidence.Text);
        form.ShotThemes("close-migrated");

        Find<ComboBox>(page, "preset").SelectedIndex = 2;
        Find<CheckBox>(page, "plan" + BackupComponentIds.Shell).Checked = true;
        Find<TextBox>(page, "hours").Text = "24";
        Find<TextBox>(page, "count").Text = "3";
        Find<TextBox>(page, "budget").Text = "32";
        Find<CheckBox>(page, "enabledPlan").Checked = true;
        Find<CheckBox>(page, "simulate").Checked = true;
        Require((await Command(page, M.Save)).Contains("uložen"), "plan");

        // 2. Budget hold of the page: the simulated free space covers the reserve but not the operation budget. Nothing is
        //    reserved or written, the result says so and is no success.
        long before = owner.InspectManaged(lab.ProfileId).Revision;
        lab.ManagedAvailable = _ => 2L * Budgets.GiB + 1024 * 1024;
        string hold = await Command(page, M.Now);
        Require(hold.Contains("Nedostatek místa") && owner.InspectManaged(lab.ProfileId) is { Capture: null } s1 &&
            s1.Revision == before && s1.Backups.Length == 1, hold);
        form.ShotThemes("close-budget");

        // 3. Budget hold of the engine: the page measured enough space, the engine's own check before the reservation does
        //    not. The plan is held for a decision; nothing is reserved and the page does not report a success.
        //    a) Not even the metadata fits: nothing at all is written, not even the hold.
        int calls = 0;
        long low = 2L * Budgets.GiB + 1024 * 1024;
        lab.ManagedAvailable = _ => ++calls <= 1 ? long.MaxValue / 4 : low;
        string engine = await Command(page, M.Now, _ => { calls = 0; return true; });
        var held = owner.InspectManaged(lab.ProfileId);
        Require(engine.Contains("nedostatek místa") && held.Capture == null && held.Backups.Length == 1 && held.Revision == before &&
            !held.Plans.Single().NeedsDecision, engine + " calls=" + calls);
        //    b) The metadata fits, the capture does not: the plan is held for a decision, still without a reservation.
        low = 2L * Budgets.GiB + 3L * AutomaticEvidence.MaximumBytes + 1024 * 1024;
        engine = await Command(page, M.Now, _ => { calls = 0; return true; });
        held = owner.InspectManaged(lab.ProfileId);
        Require(engine.Contains("nedostatek místa") && held.Capture == null && held.Backups.Length == 1 && held.Plans.Single().NeedsDecision,
            engine + " calls=" + calls);
        form.ShotThemes("close-engine-hold");
        lab.ManagedAvailable = null;
        await page.LoadManaged();
        Require(!Find<ComboBox>(page, "command").Items.Cast<DraftPage.Command>().Any(c => c.Request.Action == M.Remove), "removal offered");
        Find<TextBox>(page, "count").Text = "4";
        Require((await Command(page, M.Save, c => c.Caption.StartsWith("Nahradit"))).Contains("uložen"), "replan");

        // 4. Cancellation during long simulated I/O: the request is only a request; the result is not a success and the
        //    evidence keeps no open capture.
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        lab.ManagedCheckpoint = point =>
        {
            if (point != ManagedPoint.StagingCreated) return;
            entered.TrySetResult();
            release.Wait(TimeSpan.FromSeconds(60));
        };
        await page.LoadManaged();
        var commands = Find<ComboBox>(page, "command");
        commands.SelectedItem = commands.Items.Cast<DraftPage.Command>().First(c => c.Request.Action == M.Now);
        Find<CheckBox>(page, "authorize").Checked = true;
        var running = page.Execute();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(60));
        Require(lab.Work.Busy && !Find<HubButton>(page, "execute").Enabled, "busy");
        await page.LoadManaged();
        Require(Find<ComboBox>(page, "command").Items.Count == 0, "second command while busy");
        form.ShotThemes("close-busy");
        lab.Work.Cancel();
        release.Set();
        await running;
        lab.ManagedCheckpoint = null;
        string cancelled = Find<Label>(page, "terminal").Text;
        Console.WriteLine("Cancel " + cancelled);
        var after = owner.InspectManaged(lab.ProfileId);
        Require(!cancelled.Contains("ověřena") && (cancelled.Contains("Zrušeno") || cancelled.Contains("Přerušeno")) &&
            after.Capture == null && after.Backups.Length == 1, cancelled);
        form.ShotThemes("close-cancelled");

        // 5. Another long operation holds the profile: the page waits for nothing and changes nothing.
        var blocker = new AutomaticBackups(lab.Engine, lab.Managed);
        var inside = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var free = new ManualResetEventSlim();
        blocker.Checkpoint = point =>
        {
            if (point != ManagedPoint.StagingCreated) return;
            inside.TrySetResult();
            free.Wait(TimeSpan.FromSeconds(60));
        };
        var plan = after.Plans.Single().Policy;
        var other = Task.Run(() => blocker.CaptureManagedAsync(lab.ProfileId, plan.Id, plan.Revision, CancellationToken.None, true));
        await inside.Task.WaitAsync(TimeSpan.FromSeconds(60));
        long revision = owner.InspectManaged(lab.ProfileId).Revision;
        // The page sees the reservation of the other operation and offers only its recovery, which must not interfere.
        string busy = await Command(page, M.Recover);
        Require((busy.Contains("obsazen") || busy.Contains("jiná úloha") || busy.Contains("zastaral")) &&
            owner.InspectManaged(lab.ProfileId).Revision == revision, busy);
        form.ShotThemes("close-held");
        free.Set();
        var finished = await other.WaitAsync(TimeSpan.FromSeconds(60));
        Require(finished.Outcome == LocalOutcome.Verified, "blocker " + finished.Outcome);

        // 6. A transfer that needs a decision, acknowledged only; the decision itself stays open across the restart.
        Find<CheckBox>(page, "enabledPlan").Checked = false;
        Require((await Command(page, M.Save, c => c.Caption.StartsWith("Nahradit"))).Contains("uložen"), "disable");
        Require((await Command(page, M.Mirror)).Contains("rozhodnutí"), "mirror");
        Require((await Command(page, M.Acknowledge)).Contains("Ochrana zůstává"), "acknowledge");
        var state = owner.InspectManaged(lab.ProfileId);
        var open = state.Backups.Single(b => b.External is { State: MirrorState.NeedsDecision });
        Require(open.External!.Acknowledged, "acknowledged");
        return open.Id;
    }

    private static async Task<Guid> Reopened(V2Window form, DraftPage page, V2Context lab, Guid id)
    {
        await page.LoadManaged();
        var offers = Find<ComboBox>(page, "command").Items.Cast<DraftPage.Command>().Where(c => c.Request.Id == id).ToArray();
        Require(offers.Any(c => c.Request.Action == M.Retry) && offers.Any(c => c.Request.Action == M.LocalOnly) &&
            offers.Any(c => c.Request.Action == M.Acknowledge), string.Join(", ", offers.Select(c => c.Caption)));
        var evidence = Find<Label>(page, "evidence");
        ((ScrollableControl)evidence.Parent!.Parent!).ScrollControlIntoView(evidence);
        Require(evidence.Text.Contains("nutné rozhodnutí") && evidence.Text.Contains("důkaz none"), evidence.Text);
        form.ShotThemes("close-reopened");
        string local = await Command(page, M.LocalOnly, c => c.Request.Id == id);
        var item = new AutomaticBackups(lab.Engine, lab.Managed).InspectManaged(lab.ProfileId).Backups.Single(b => b.Id == id);
        Require(local.Contains("výslovně jen místní") ? item.External!.Settled : item.External!.State == MirrorState.NeedsDecision, local);
        form.ShotThemes("close-decided");
        return id;
    }
}
