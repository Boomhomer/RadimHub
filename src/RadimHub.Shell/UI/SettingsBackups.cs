using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Integration;
using RadimHub.Modules.XmlFeedExplorer;

namespace RadimHub.Shell.UI;

internal sealed class SettingsBackups : UserControl
{
    internal SettingsBackups(SettingsAdapters adapters, SettingsWork work, IReadOnlyList<ModuleInfo> modules)
    {
        var tabs = new FluentTabControl { Name = "SettingsBackupTabs", Dock = DockStyle.Fill };
        Add("Ruční záloha", new ManualBackupPage(adapters, work, ComponentName));
        Add("Automatické zálohy", new ScheduledBackupPage(adapters, work));
        Add("Obnova", new SettingsRestore(adapters, work, ComponentName));
        foreach (var (title, page) in adapters.V2Pages?.Invoke(work) ?? []) Add(title, page);
        Controls.Add(tabs);

        string ComponentName(string id) => id.Equals(BackupComponentIds.Shell, StringComparison.OrdinalIgnoreCase)
            ? "Nastavení RadimNexusu"
            : modules.FirstOrDefault(module => module.Id.Equals(id, StringComparison.OrdinalIgnoreCase))?.Name ?? "Komponenta";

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
        internal ManualBackupPage(SettingsAdapters adapters, SettingsWork work, Func<string, string> componentName) : base("Ruční záloha")
        {
            Note("Přenosný JSON je nešifrovaný a může obsahovat osobní údaje.");
            Note("Místní záloha vznikne jako první. Externí kopie je volitelná. Interní bod návratu spravuje obnova.");
            var components = adapters.Components.Select(id =>
            {
                string text = componentName(id);
                return new FluentCheckBox
                { Text = text, Checked = true, Name = "BackupComponent" + id, Tag = id, AccessibleName = text, AutoSize = true };
            }).ToArray();
            Actions(components);
            var xml = components.FirstOrDefault(item =>
                BackupComponentIds.XmlFeedExplorer.Equals((string)item.Tag!, StringComparison.OrdinalIgnoreCase));
            var approval = adapters.XmlApproval is { } xmlApproval && xml is not null ? new XmlApprovalSection(this, xmlApproval, work) : null;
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
                approval?.Refresh(xml!.Checked);
            }

            async void Execute()
            {
                string destination = path.Text;
                string mirror = external.Text.Trim();
                string[] selection = components.Where(item => item.Checked).Select(item => (string)item.Tag!).ToArray();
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
                catch (Exception error) when (SettingsXmlApproval.IsRequired(error))
                {
                    // No silent omission: the whole backup is refused and the reason is said where it can be resolved.
                    status.Text = "Záloha nevznikla: " + SettingsXmlApproval.Pending +
                        " Zkontrolujte a schvalte obsah výše, nebo modul Synapse ze zálohy vyřaďte.";
                    approval?.Refresh(true);
                }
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
            if (adapters.Scheduler is { } scheduler)
            {
                // The production plan is local policy of this computer and runs in the background (SPB-07E.5).
                Production(scheduler);
                return;
            }
            work.Changed += Refresh;
            Refresh();
            void Refresh()
            {
                run.Enabled = !work.Busy && !work.Blocked;
                cancel.Enabled = work.Busy;
            }

            void Production(ShellBackupScheduler scheduler)
            {
                // The synthetic actions give way to the production ones; the status follows them.
                var synthetic = run.Parent!;
                Rows.Controls.Remove(synthetic);
                synthetic.Dispose();
                Rows.Controls.Remove(status);
                retention.Maximum = 100;
                Note("Automatická záloha obsahuje všechny komponenty RadimNexusu a vzniká v místní datové složce. RadimNexus termín " +
                    "kontroluje krátce po spuštění a potom každých 15 minut, dokud běží.");
                Note("Pokud modul Synapse obsahuje volný text, který není schválený, automatická záloha nevznikne a RadimNexus to " +
                    "oznámí ve stavovém řádku i zde. " + SettingsXmlApproval.Where);
                var notice = Note(scheduler.Notice ?? "", "ScheduleApproval");
                notice.Visible = scheduler.Notice is not null;
                ScheduleSnapshot? snapshot = null;
                bool checking = false;
                try
                {
                    snapshot = scheduler.Store.Load();
                    var preferences = snapshot.Preferences;
                    enabled.Checked = preferences.Enabled;
                    days.Value = Math.Clamp(preferences.IntervalDays, (int)days.Minimum, (int)days.Maximum);
                    retention.Value = Math.Clamp(preferences.Retention, (int)retention.Minimum, (int)retention.Maximum);
                    external.Text = preferences.ExternalDirectory ?? "";
                    status.Text = preferences.ExternalDirectory is not null && !snapshot.ExternalConfirmed
                        ? "Externí složka pochází z obnovené zálohy a zatím se nepoužívá. Potvrdíte ji uložením plánu."
                        : preferences.Enabled ? "Plán je zapnutý." : "Plán je vypnutý.";
                }
                catch (Exception error) when (SettingsFiles.IsExpected(error))
                {
                    status.Text = "Uložený plán automatických záloh nelze načíst.";
                }
                HubButton save = null!, check = null!;
                save = Action("ScheduleSave", "Uložit plán", Save);
                check = Action("ScheduleCheck", "Zkontrolovat termín", Check);
                Actions(Action("ScheduleBrowse", "Vybrat složku…", () => BrowseFolder(this, external)), save, check);
                Add(status);
                scheduler.Changed += Update;
                work.Changed += Update;
                Disposed += (_, _) => scheduler.Changed -= Update;
                Update();

                void Update()
                {
                    notice.Text = scheduler.Notice ?? "";
                    notice.Visible = scheduler.Notice is not null;
                    save.Enabled = snapshot is not null && !work.Blocked && !checking;
                    check.Enabled = !work.Blocked && !checking;
                }

                void Save()
                {
                    if (snapshot is null) return;
                    string? folder = string.IsNullOrWhiteSpace(external.Text) ? null : external.Text.Trim();
                    var preferences = snapshot.Preferences with { Enabled = enabled.Checked, IntervalDays = (int)days.Value,
                        Retention = (int)retention.Value, ExternalDirectory = folder };
                    try
                    {
                        // A folder chosen here is confirmed on this computer; a restored one never is.
                        snapshot = scheduler.Store.SaveLocal(snapshot, preferences, confirmExternal: folder is not null);
                        status.Text = enabled.Checked ? "Plán byl uložen. Termín se zkontroluje nejpozději do 15 minut." : "Plán byl uložen a je vypnutý.";
                    }
                    catch (ArgumentException) { status.Text = "Plán nebyl uložen: externí složka musí být úplná místní cesta."; }
                    catch (Exception error) when (SettingsFiles.IsExpected(error)) { status.Text = "Plán se nepodařilo uložit."; }
                    work.Status = status.Text;
                    work.Notify();
                }

                async void Check()
                {
                    checking = true;
                    status.Text = "Kontroluji termín uloženého plánu…";
                    Update();
                    try
                    {
                        var result = await scheduler.CheckAsync(manual: true);
                        // The notice above already says why and where to approve; the status does not repeat it.
                        status.Text = result.Status switch
                        {
                            ScheduledCheckStatus.ApprovalRequired => "Automatická záloha nevznikla, protože obsah modulu Synapse čeká na schválení.",
                            ScheduledCheckStatus.StateUnreadable => "Automatická záloha nevznikla, protože evidenci automatických záloh nelze přečíst.",
                            _ => result.Detail
                        };
                    }
                    finally { checking = false; }
                    work.Status = status.Text;
                    work.Notify();
                }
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

    /// <summary>
    /// The local approval of the XML free text inside the manual backup (SPB-07E.5): why it is needed, the review of the
    /// exact content and its approval. Shown while XML Feed Explorer is selected.
    /// </summary>
    private sealed class XmlApprovalSection
    {
        private readonly SettingsXmlApproval _approval;
        private readonly SettingsWork _work;
        private readonly Control[] _rows;
        private readonly Label _status;
        private readonly TextBox _text;
        private readonly HubButton _review, _approve;
        private XmlBackupReview? _reviewed;
        private bool _shown = true, _approving;

        internal XmlApprovalSection(SettingsPage page, SettingsXmlApproval approval, SettingsWork work)
        {
            _approval = approval;
            _work = work;
            int first = page.RowCount;
            var heading = page.Note("Schválení obsahu modulu Synapse", "XmlApprovalHeading");
            heading.Font = new Font("Segoe UI", 11, FontStyle.Bold);
            heading.Margin = new(3, 10, 3, 4);
            heading.Disposed += (_, _) => heading.Font.Dispose();
            page.Note("Konfigurace modulu Synapse může obsahovat volný text, například názvy a popisy feedů, cesty a adresy " +
                "zdrojů nebo názvy polí. Záloha je nešifrovaný soubor, proto RadimNexus tento text zálohuje až po vašem schválení.");
            page.Note("Schválení platí jen pro přesně zkontrolovaný obsah a jen na tomto počítači; do zálohy se neukládá. Každá " +
                "změna konfigurace modulu Synapse vyžaduje nové schválení. Bez něj ruční ani automatická záloha s modulem " +
                "Synapse nevznikne.");
            _status = page.Note("Obsah zatím nebyl zkontrolován.", "XmlApprovalStatus");
            _text = new TextBox { Name = "XmlReviewText", AccessibleName = "Volný text zálohy modulu Synapse", Multiline = true,
                ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = true, Height = 150, Visible = false };
            page.Add(_text);
            _review = SettingsPage.Action("XmlReview", "Zkontrolovat obsah XML", Review);
            _approve = SettingsPage.Action("XmlApprove", "Schválit tento obsah", Approve);
            page.Actions(_review, _approve);
            _rows = page.RowsFrom(first);
        }

        internal void Refresh(bool shown)
        {
            _shown = shown;
            foreach (var row in _rows) row.Visible = shown && (row != _text || _reviewed is { Text.Count: > 0 });
            _review.Enabled = !_work.Busy && !_work.Blocked && !_approving;
            _approve.Enabled = _review.Enabled && _reviewed is not null && _approval.NeedsApproval(_reviewed);
        }

        private async void Review()
        {
            _status.Text = "Kontroluji obsah modulu Synapse…";
            try
            {
                _reviewed = await _work.Run("Kontrola obsahu zálohy XML", token => Task.Run(() => _approval.Review(token), token));
                _text.Text = string.Join(Environment.NewLine, _reviewed.Text.Select(item => item.Field + ": " + item.Value));
                _status.Text = _reviewed.Text.Count == 0 ? "Konfigurace neobsahuje volný text. Schválení není potřeba."
                    : !_approval.NeedsApproval(_reviewed) ? $"Zkontrolovaný obsah ({_reviewed.Text.Count} položek) je schválený pro zálohu."
                    : $"Zkontrolujte {_reviewed.Text.Count} položek volného textu níže. Pokud je chcete zálohovat, schvalte je.";
            }
            catch (OperationCanceledException) { _reviewed = null; _status.Text = "Kontrola obsahu byla zrušena."; }
            catch (Exception error) when (SettingsFiles.IsExpected(error))
            {
                _reviewed = null;
                _status.Text = "Obsah modulu Synapse teď nelze přečíst. Zkuste kontrolu za chvíli znovu.";
            }
            _work.Status = _status.Text;
            _work.Notify();
        }

        private async void Approve()
        {
            if (_reviewed is not { } reviewed || !_approval.NeedsApproval(reviewed)) return;
            _approving = true;
            Refresh(_shown);
            try
            {
                await _approval.ApproveAsync(reviewed);
                _status.Text = "Obsah byl schválen pro zálohu. Po další změně konfigurace modulu Synapse bude potřeba nové schválení.";
            }
            catch (Exception error) when (SettingsFiles.IsExpected(error)) { _status.Text = "Schválení se nepodařilo uložit."; }
            finally { _approving = false; }
            _work.Status = _status.Text;
            _work.Notify();
        }
    }

    private static void BrowseFolder(Control owner, TextBox field)
    {
        using var dialog = new FolderBrowserDialog();
        if (dialog.ShowDialog(owner) == DialogResult.OK) field.Text = dialog.SelectedPath;
    }
}
