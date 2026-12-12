using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Shell.UI;

namespace RadimHub.Shell.BackupV2;

/// <summary>
/// SPB-V2-07B-INT-2: the internal V2 settings window over one <see cref="V2Context"/>. It reuses the Shell's settings
/// pages, palette and buttons, but is not part of <see cref="MainForm"/> and has no navigation entry: only the explicit
/// test entry that created the context can open it. V1 navigation is unchanged.
/// </summary>
internal sealed class V2Window : Form
{
    internal readonly FluentTabControl Tabs = new() { Dock = DockStyle.Fill, AccessibleName = "Nastavení záloh" };
    internal readonly ManualPage Manual;
    internal readonly RestorePage Restore;
    internal readonly DiagnosticsPage Diagnostics;
    internal readonly V2Context Context;
    private readonly Label _activity = new() { AutoSize = true, Margin = new(12, 10, 8, 0) };
    private readonly HubButton _cancel;
    private readonly HubButton _theme;

    internal V2Window(V2Context context)
    {
        Context = context ?? throw new ArgumentNullException(nameof(context));
        Text = "RadimNexus  •  Nastavení záloh";
        Font = new Font("Segoe UI", 10);
        MinimumSize = new(690, 540);
        ClientSize = new(940, 810);
        AutoScaleMode = AutoScaleMode.Dpi;
        var banner = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(8, 5, 8, 5) };
        _theme = SettingsPage.Action("theme", "Světlý motiv", () => Theme(CurrentTheme == HubTheme.Dark ? HubTheme.Light : HubTheme.Dark));
        _cancel = SettingsPage.Action("cancel", "Zrušit operaci", context.Work.Cancel);
        banner.Controls.AddRange([_activity, _theme, _cancel]);
        Controls.Add(Tabs);
        Controls.Add(banner);
        Manual = new(context);
        Page("Ruční záloha", Manual);
        Page("Automatické zálohy", new DraftPage(context));
        Restore = new(context);
        Page("Obnova", Restore);
        Diagnostics = new(context, Restore);
        Page("Diagnostika", Diagnostics);
        Tabs.Selecting += (_, e) => { if (context.Work.Blocked && e.TabPageIndex != 3) e.Cancel = true; };
        Tabs.SelectedIndexChanged += (_, _) => { if (Tabs.SelectedIndex == 2) Restore.Reload(); };
        Tabs.Deselecting += (_, e) =>
        {
            if (context.Work.Busy || Diagnostics.Reading) e.Cancel = true;
            else if (e.TabPage?.Controls[0] is V2Page page) page.LeavePage();
        };
        FormClosing += (_, e) => { if (context.Work.Busy || Diagnostics.Reading) e.Cancel = true; };
        context.Work.Changed += Status;
        Disposed += (_, _) => context.Work.Changed -= Status;
        Status();
        Theme(HubTheme.Dark);
    }

    internal HubTheme CurrentTheme { get; private set; }

    private void Page(string title, V2Page content)
    {
        var tab = new TabPage(title);
        content.Dock = DockStyle.Fill;
        tab.Controls.Add(content);
        Tabs.TabPages.Add(tab);
    }

    private void Status()
    {
        if (Context.Work.Blocked && !Context.Work.Busy && Tabs.SelectedIndex != 3) Tabs.SelectedIndex = 3;
        for (int i = 0; i < 3; i++) Tabs.TabPages[i].Enabled = !Context.Work.Blocked;
        Tabs.Enabled = !Context.Work.Busy;
        _cancel.Visible = Context.Work.Busy;
        _activity.Text = "Testovací profil – V2 není aktivní pro běžná data" +
            (Diagnostics.Reading ? "  •  Čtu přehled…" : Context.Work.Busy ? "  •  " + Context.Work.Status : Context.Work.Blocked ? "\n" + Context.Work.Status : "");
    }

    internal void Theme(HubTheme theme)
    {
        CurrentTheme = theme;
        _theme.Text = _theme.AccessibleName = theme == HubTheme.Dark ? "Světlý motiv" : "Tmavý motiv";
        SettingsPage.PaintTree(this, ShellPalette.For(theme));
        Invalidate(true);
    }
}
