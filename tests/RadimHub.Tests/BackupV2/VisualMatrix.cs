using RadimHub.Shell.BackupV2;
using RadimHub.Contracts;
using RadimHub.Shell.UI;
using RadimHub.Restore;

internal static partial class BackupLab
{
    private static async Task Matrix(V2Window form, int percent)
    {
        await Task.Yield();
        float factor = percent / 100f;
        using var font = new Font(form.Font.FontFamily, 10 * factor);
        using var heading = new Font("Segoe UI", 18 * factor, FontStyle.Bold);
        using var button = new Font("Segoe UI", 10 * factor, FontStyle.Bold);
        void ScaleExplicitFonts(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (child is HubButton) child.Font = button;
                if (child is Label && child.Font.Bold && child.Font.Size >= 18) child.Font = heading;
                ScaleExplicitFonts(child);
            }
        }
        if (percent != 100)
        {
            form.Scale(new SizeF(factor, factor));
            form.Font = font;
            ScaleExplicitFonts(form);
        }
        form.MinimumSize = new((int)(690 * factor), (int)(540 * factor));
        form.Size = form.MinimumSize;
        var marker = Path.Combine(form.Context.Root, "v1-schedule.test");
        File.WriteAllText(marker, "V1");
        var before = Fingerprint(form.Context.Root);
        var scope = Find<ComboBox>(form.Manual, "scope");
        Require(scope.Focus() && scope.AccessibleName?.Length > 0, "focus");
        Require(form.SelectNextControl(scope, true, true, true, true) && !scope.Focused, "Tab");
        Require(form.SelectNextControl(form.ActiveControl, false, true, true, true), "Shift+Tab");
        foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
        {
            form.Theme(theme);
            form.Tabs.SelectedIndex = 0;
            scope.Focus();
            form.Shot("focus", percent);
            form.Tabs.SelectedIndex = 1;
            var draft = (V2Page)form.Tabs.SelectedTab!.Controls[0];
            ScrollEnd(draft);
            var view = (ScrollableControl)draft.Controls[0];
            var position = view.AutoScrollPosition;
            form.Theme(theme == HubTheme.Dark ? HubTheme.Light : HubTheme.Dark);
            form.Theme(theme);
            Require(position.Y < 0 && position == view.AutoScrollPosition, "scroll");
            form.Shot("policy", percent);
            form.Tabs.SelectedIndex = 2;
            form.Shot("empty", percent);
            var status = Find<Label>(form.Restore, "restoreStatus");
            status.Text = "Ukázka dlouhého konfliktu • " + string.Concat(Enumerable.Repeat("název testovací položky ", 18)) +
                "• konec upozornění";
            ScrollEnd(form.Restore);
            form.Shot("wrap", percent);
            form.Tabs.SelectedIndex = 3;
            var diagnostic = form.Diagnostics;
            var refresh = Find<HubButton>(diagnostic, "refresh");
            refresh.Focus();
            await diagnostic.ReadAsync();
            Require(refresh.Focused && refresh.AccessibleName == "Obnovit přehled", "diagnostic focus");
            form.Shot("overview", percent);
            ScrollEnd(diagnostic);
            var scroll = (ScrollableControl)diagnostic.Controls[0];
            var end = scroll.AutoScrollPosition;
            form.Theme(theme == HubTheme.Dark ? HubTheme.Light : HubTheme.Dark);
            Require(end.Y < 0 && end == scroll.AutoScrollPosition, "diagnostic scroll");
            form.Shot("budget", percent);
        }
        Require(before == Fingerprint(form.Context.Root), "theme I/O");
        if (percent != 100) return;
        form.Tabs.SelectedIndex = 2;
        form.ClientSize = new(1150, 940);
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var operation = form.Context.Work.Run("Test uzavření při práci", _ => release.Task);
        try
        {
            form.Close();
            Require(form.Visible && !form.Tabs.Enabled, "busy close");
            form.Shot("busy");
        }
        finally { release.SetResult(1); await operation; }
        foreach (var outcome in new[] { RestoreOutcome.Committed, RestoreOutcome.RolledBack,
            RestoreOutcome.Deferred, RestoreOutcome.Blocked })
        {
            var result = new V2RestoreResult(new(outcome), false, [], []);
            string caption = "Ukázka výsledku • " + RestorePage.Outcome(result).Detail;
            Find<Label>(form.Restore, "restoreStatus").Text = caption;
            form.Context.Observe(result.Transaction);
            form.Context.Work.Status = caption;
            form.Context.Work.Notify();
            Require(form.Tabs.TabPages[2].Enabled != result.Transaction.RequiresRecovery, "recovery interlock");
            form.Shot("fixture-" + outcome);
        }
    }
}
