using RadimHub.Shell.BackupV2;
using RadimHub.Contracts;
using RadimHub.Restore;
using RadimHub.Shell.UI;

internal static partial class BackupLab
{
    private static async Task DiagnosticUi(V2Window form)
    {
        await Task.Yield();
        var lab = form.Context;
        var view = form.Diagnostics;
        form.Tabs.SelectedIndex = 3;
        var refresh = Find<HubButton>(view, "refresh");
        Require(refresh.Focus() && refresh.AccessibleName == "Obnovit přehled", "focus");
        form.Shot("empty-ro");
        string before = Audit(lab.Root);
        var reading = view.ReadAsync();
        await view.ReadAsync();
        form.Close();
        form.Tabs.SelectedIndex = 0;
        Require(view.Reading && form.Visible && form.Tabs.SelectedIndex == 3 && !refresh.Enabled, "reading close");
        form.Shot("reading");
        await reading;
        Require(Find<Label>(view, "jobs").Text.Contains("Dosud žádné"), "empty jobs");
        form.Shot("clean");
        form.Theme(HubTheme.Light);
        form.Tabs.SelectedIndex = 1;
        var hours = Find<TextBox>(form.Tabs.SelectedTab!, "hours");
        Find<ComboBox>(form.Tabs.SelectedTab!, "preset").SelectedIndex = 2;
        hours.Text = "72";
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = lab.Work.Run("Ukázka ruční úlohy", async token =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return 0;
        });
        await started.Task;
        form.Close();
        Require(form.Visible && lab.Work.Busy, "manual close");
        Find<HubButton>(form, "cancel").PerformClick();
        form.Shot("cancel-request");
        try { await running; throw new InvalidOperationException("cancel"); }
        catch (OperationCanceledException) { }
        form.Tabs.SelectedIndex = 3;
        await view.ReadAsync();
        Require(Find<Label>(view, "jobs").Text.Contains("zrušena"), "cancellation state");
        ScrollEnd(view);
        form.Shot("cancelled");
        form.Tabs.SelectedIndex = 1;
        Require(hours.Text == "72" && before == Audit(lab.Root), "draft");
        form.Tabs.SelectedIndex = 2;
        lab.Observe(new(RestoreOutcome.Blocked));
        lab.Work.Status = "Ukázka • blokace zápisů, zachovejte důkazy.";
        lab.Work.Notify();
        Require(form.Tabs.SelectedIndex == 3, "blocked route");
        form.Tabs.SelectedIndex = 0;
        form.Theme(HubTheme.Dark);
        Require(form.Tabs.SelectedIndex == 3 && !form.Manual.Enabled, "blocked navigation");
        await view.ReadAsync();
        Require(lab.Work.Blocked && before == Audit(lab.Root), "blocked read");
        form.Shot("blocked-ro");
        Directory.CreateDirectory(new RestoreGate(lab.Recovery).Pending);
        var evidence = Audit(lab.Root);
        await view.ReadAsync();
        Require(Find<Label>(view, "journal").Text.Contains("nelze ověřit") && Audit(lab.Root) == evidence, "pending");
        form.Shot("pending");
    }
}
