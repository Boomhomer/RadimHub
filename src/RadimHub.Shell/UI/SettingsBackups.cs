using RadimHub.Controls;

namespace RadimHub.Shell.UI;

/// <summary>
/// Settings › Zálohování a údržba. SPB-V2-CLEANUP: Backup V2 is the only global backup; its pages (manual backup, automatic
/// backups, restore) come from the production composition. SET-C: the fourth card, Diagnostika a úložiště, joins the former
/// Úložiště and Diagnostika pages.
/// </summary>
internal sealed class SettingsBackups : UserControl
{
    internal SettingsBackups(SettingsAdapters adapters, SettingsWork work, SettingsPage? maintenance = null)
    {
        var tabs = new FluentTabControl { Name = "SettingsBackupTabs", Dock = DockStyle.Fill };
        var pages = adapters.V2Pages?.Invoke(work) ?? [];
        foreach (var (title, page) in pages) Add(title, page);
        if (pages.Count == 0)
        {
            var unavailable = new SettingsPage("Zálohování");
            unavailable.Note("Zálohování a obnova nejsou v tomto hostiteli dostupné.", "SettingsUnavailable");
            Add("Zálohování", unavailable);
        }
        if (maintenance is not null) Add("Diagnostika a úložiště", maintenance);
        Controls.Add(tabs);

        void Add(string title, SettingsPage page)
        {
            var tab = new TabPage(title);
            page.Dock = DockStyle.Fill;
            tab.Controls.Add(page);
            tabs.TabPages.Add(tab);
        }
    }
}
