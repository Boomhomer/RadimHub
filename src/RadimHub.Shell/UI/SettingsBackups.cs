using RadimHub.Backup;
using RadimHub.Controls;

namespace RadimHub.Shell.UI;

internal sealed class SettingsBackups : UserControl
{
    internal SettingsBackups(SettingsAdapters adapters, SettingsWork work)
    {
        var tabs = new FluentTabControl { Name = "SettingsBackupTabs", Dock = DockStyle.Fill };
        Add("Ruční záloha", new ManualBackupPage(adapters, work));
        Add("Automatické zálohy", new ScheduledBackupPage(adapters, work));
        Add("Obnova", new SettingsRestore(adapters, work));
        Controls.Add(tabs);

        void Add(string title, SettingsPage page)
        {
            var tab = new TabPage(title);
            page.Dock = DockStyle.Fill;
            tab.Controls.Add(page);
            tabs.TabPages.Add(tab);
        }
    }

    private sealed class ManualBackupPage : SettingsPage
    {
        internal ManualBackupPage(SettingsAdapters adapters, SettingsWork work) : base("Ruční záloha")
        {
            Note("Přenosný JSON je nešifrovaný a může obsahovat osobní údaje.");
            Note("Místní záloha vznikne jako první. Externí kopie je volitelná. Interní bod návratu spravuje obnova.");
            var components = adapters.Components.Select(id => new FluentCheckBox
            { Text = id, Checked = true, Name = "BackupComponent" + id, AccessibleName = id, AutoSize = true }).ToArray();
            Actions(components);
            var path = Field("BackupLocal", "Soubor místní zálohy");
            Button("BackupBrowse", "Vybrat místní soubor…", () => path.Text = SettingsFiles.Choose(this, save: true) ?? path.Text);
            var external = Field("BackupExternal", "Složka externí kopie (volitelné)");
            var browse = Action("BackupExternalBrowse", "Vybrat složku…", () => BrowseFolder(this, external));
            var status = Note("Vyberte komponenty a místní umístění.", "BackupStatus");
            var run = Action("BackupRun", "Vytvořit zálohu", Execute);
            var cancel = Action("BackupCancel", "Zrušit operaci", work.Cancel);
            Actions(browse, run, cancel);
            foreach (var component in components) component.CheckedChanged += (_, _) => Refresh();
            path.TextChanged += (_, _) => Refresh();
            work.Changed += Refresh;
            Refresh();

            void Refresh()
            {
                run.Enabled = !work.Blocked && !work.Busy && !string.IsNullOrWhiteSpace(path.Text) && components.Any(c => c.Checked);
                cancel.Enabled = work.Busy;
            }

            async void Execute()
            {
                string destination = path.Text;
                string mirror = external.Text.Trim();
                string[] selection = components.Where(item => item.Checked).Select(item => item.Text).ToArray();
                status.Text = "Zapisuji místní zálohu…";
                try
                {
                    var result = await work.Run("Ruční zálohování", async token =>
                    {
                        var local = await adapters.Backup.ExportManualAsync(destination, selection, token).ConfigureAwait(false);
                        if (mirror.Length == 0) return (local, "Externí kopie nebyla vyžádána.");
                        if (token.IsCancellationRequested) return (local, "Externí kopie byla zrušena.");
                        try { adapters.Backup.PublishCopy(local, mirror); return (local, "Externí kopie byla ověřena."); }
                        catch (Exception error) when (SettingsFiles.IsExpected(error)) { return (local, "Externí kopii se nepodařilo ověřit."); }
                    });
                    status.Text = "Místní záloha byla ověřena. " + result.Item2;
                }
                catch (OperationCanceledException) { status.Text = "Operace byla bezpečně ukončena po zrušení."; }
                catch (Exception error) when (SettingsFiles.IsExpected(error)) { status.Text = "Místní zálohu se nepodařilo ověřit."; }
                work.Status = status.Text;
                work.Notify();
            }
        }
    }

    private sealed class ScheduledBackupPage : SettingsPage
    {
        internal ScheduledBackupPage(SettingsAdapters adapters, SettingsWork work) : base("Automatické zálohy")
        {
            var enabled = new FluentCheckBox { Text = "Zapnout automatické zálohování", Name = "ScheduleEnabled", AutoSize = true };
            Add(enabled);
            Note("Interval ve dnech");
            var days = new NumericUpDown { Name = "ScheduleDays", AccessibleName = "Interval ve dnech", Minimum = 1, Maximum = 365, Value = 1 };
            Add(days);
            Note("Počet uchovávaných automatických záloh");
            var retention = new NumericUpDown { Name = "ScheduleRetention", AccessibleName = "Počet uchovávaných záloh", Minimum = 1, Maximum = 1000, Value = 10 };
            Add(retention);
            var external = Field("ScheduleExternal", "Složka externí kopie (volitelné)");
            var status = Note("Plán je vypnutý. Kontrola termínu používá izolované místní úložiště.", "ScheduleStatus");
            var run = Action("ScheduleCheck", "Zkontrolovat termín", Execute);
            var cancel = Action("ScheduleCancel", "Zrušit operaci", work.Cancel);
            Actions(Action("ScheduleBrowse", "Vybrat složku…", () => BrowseFolder(this, external)), run, cancel);
            work.Changed += Refresh;
            Refresh();
            void Refresh()
            {
                run.Enabled = !work.Busy && !work.Blocked;
                cancel.Enabled = work.Busy;
            }
            async void Execute()
            {
                var schedule = new BackupSchedule { Enabled = enabled.Checked, Cadence = TimeSpan.FromDays((double)days.Value),
                    Retention = (int)retention.Value, ExternalDirectory = string.IsNullOrWhiteSpace(external.Text) ? null : external.Text };
                status.Text = "Kontroluji termín…";
                try
                {
                    var result = await work.Run("Automatické zálohování", token => adapters.Schedule.RunIfDueAsync(schedule, cancellationToken: token));
                    status.Text = result.Status switch
                    {
                        ScheduledBackupStatus.Disabled => "Plán je vypnutý.",
                        ScheduledBackupStatus.NotDue => "Termín zálohy zatím nenastal.",
                        ScheduledBackupStatus.Busy => "Jiné zálohování právě probíhá.",
                        _ when result.ExternalError is not null => "Místní záloha byla ověřena. Externí kopii se nepodařilo ověřit.",
                        _ when result.ExternalPath is not null => "Místní záloha i externí kopie byly ověřeny.",
                        _ => "Místní záloha byla ověřena."
                    };
                }
                catch (OperationCanceledException) { status.Text = "Operace byla bezpečně ukončena po zrušení."; }
                catch (Exception error) when (SettingsFiles.IsExpected(error)) { status.Text = "Automatickou zálohu se nepodařilo ověřit."; }
                work.Status = status.Text;
                work.Notify();
            }
        }
    }

    private static void BrowseFolder(Control owner, TextBox field)
    {
        using var dialog = new FolderBrowserDialog();
        if (dialog.ShowDialog(owner) == DialogResult.OK) field.Text = dialog.SelectedPath;
    }
}
