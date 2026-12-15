using System.Globalization;
using RadimHub.Backup;
using RadimHub.Controls;
using RadimHub.Restore;
using RadimHub.Shell.UI;
using M = RadimHub.Shell.BackupV2.ManagedAction;

namespace RadimHub.Shell.BackupV2;

/// <summary>
/// SET-08: the simple form of the automatic backups in production. It shows the state read from the evidence (nothing is
/// created by reading), one toggle and the plan, and one "Uložit nastavení" button. The button reads the evidence, checks
/// its revision and saves the one plan; a real conflict (an interrupted operation, unknown files, several plans) is shown
/// and left to Pokročilé možnosti. Off by default; the cap still stops the plan and nothing is deleted automatically.
/// </summary>
internal sealed partial class DraftPage
{
    private static readonly (string Text, int Hours)[] Intervals =
        [("Každou hodinu", 1), ("Každých 12 hodin", 12), ("Jednou denně", 24), ("Každé 3 dny", 72), ("Jednou týdně", 168), ("Vlastní", 0)];

    private FluentToggle? _toggle;
    private FluentComboBox? _interval;
    private Label? _status, _saveResult;
    private HubButton? _save;
    private bool _keep, _syncingInterval, _edited;

    private void BeginSimple()
    {
        Section("Stav", HubIcon.Shield);
        _status = Info("Zjišťuji stav…", "autoStatus");
        Hint("Dřívější automatické zálohy formátu V1 se už nevytvářejí; jejich soubory zůstávají na disku beze změny.");
    }

    private void InitToggle()
    {
        _toggle = Toggle("autoEnabled", "Zapnout automatické zálohy");
        _toggle.CheckedChanged += (_, _) => { if (!_changing) _edited = true; };
        Row("Automatické zálohy", _toggle, "Zálohy poběží na pozadí, dokud je RadimNexus spuštěný (i v oznamovací oblasti).");
    }

    private void InitInterval()
    {
        _interval = Menu("autoInterval", "Jak často", Intervals.Select(i => i.Text).ToArray());
        _interval.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingInterval || _interval.SelectedIndex is < 0 or >= 5) return;
            _hours.Text = Intervals[_interval.SelectedIndex].Hours.ToString(CultureInfo.InvariantCulture);
        };
    }

    private void EndSimple()
    {
        _save = Action("autoSave", "Uložit nastavení", async () => await SaveSettings());
        Actions(_save);
        _saveResult = Info("", "autoResult");
        BeginDetails("draftAdvanced", "Pokročilé možnosti");
        // Each visit shows the current state; the form follows the saved plan until the user edits it.
        VisibleChanged += (_, _) =>
        {
            if (!Visible || Context.Work.Busy) return;
            if (_edited) _ = RefreshStatus();
            else LoadSimple();
        };
    }

    // A component chosen by hand turns the preset into Vlastní without clearing the values.
    private void KeepCustom()
    {
        if (_changing || _mode.SelectedIndex == 2) return;
        _keep = true;
        try { _mode.SelectedIndex = 2; }
        finally { _keep = false; }
    }

    private void SyncInterval()
    {
        if (_interval is null) return;
        int index = Array.FindIndex(Intervals, i => i.Hours > 0 && i.Hours.ToString(CultureInfo.InvariantCulture) == _hours.Text.Trim());
        _syncingInterval = true;
        try { _interval.SelectedIndex = index < 0 ? 5 : index; }
        finally { _syncingInterval = false; }
    }

    // The saved plan fills the form once; the state is read off the UI thread.
    private async void LoadSimple()
    {
        var status = await RefreshStatus();
        if (IsDisposed) return;
        if (status?.Plan is not { } plan) { _edited = false; return; }
        _keep = true;
        _changing = true;
        try
        {
            _toggle!.Checked = plan.Enabled;
            _mode.SelectedIndex = (int)plan.Mode;
            foreach (var item in _items) item.Checked = plan.Components.Contains((string)item.Tag!, StringComparer.Ordinal);
            _hours.Text = plan.Hours.ToString(CultureInfo.InvariantCulture);
            _count.Text = plan.Count.ToString(CultureInfo.InvariantCulture);
            _budget.Text = (plan.Bytes >> 20).ToString(CultureInfo.InvariantCulture);
            _incomplete.Checked = plan.AllowIncomplete;
        }
        finally { _changing = false; _keep = false; }
        ValidateDraft();
        _edited = false;
    }

    private async Task<V2Live.PlanStatus?> RefreshStatus()
    {
        if (Context is not V2Live live || _status is null) return null;
        var status = await Task.Run(live.ReadPlan);
        if (!IsDisposed) _status.Text = status.Text;
        return status;
    }

    /// <summary>Saves the form as the one plan of the evidence (production). Never deletes and never decides for the user.</summary>
    internal async Task SaveSettings()
    {
        if (_toggle is null || _save is null || _saveResult is null || Context.Work.Busy || Context.Work.Blocked) return;
        bool enable = _toggle.Checked;
        ManagedPlan draft;
        try
        {
            draft = Draft(Context.Engine.Registry, (ManagedMode)_mode.SelectedIndex, _items.Where(i => i.Checked).Select(i => (string)i.Tag!).ToArray(),
                _hours.Text, _count.Text, _budget.Text, _incomplete.Checked) with { Enabled = enable };
        }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException or InvalidDataException)
        {
            Reveal(_saveResult, "Nastavení nelze uložit. Zkontrolujte rozsah, interval, počet a limit.");
            return;
        }
        _save.Enabled = false;
        _saveResult.Text = "Ukládám…";
        string message;
        try
        {
            var view = await Context.Work.Run("Čtu evidenci", ct => Task.Run(() => Context.ReadManaged(ct), ct));
            if (view.Index is null)
            {
                if (!enable) message = "Automatické zálohy zůstávají vypnuté. Nic se neuložilo.";
                else if (view.Files != 0) message = "Ve složce evidence automatických záloh jsou neznámé soubory. Nic se nezměnilo; " +
                    "pokračujte v Pokročilých možnostech.";
                else
                {
                    await Context.Work.Run("Zakládám evidenci", ct => Context.ExecuteManaged(new(M.Initialize, 0, Seal: view.Seal), ct), r => r);
                    view = await Context.Work.Run("Čtu evidenci", ct => Task.Run(() => Context.ReadManaged(ct), ct));
                    message = await SavePlan(view, draft);
                }
            }
            else message = await SavePlan(view, draft);
        }
        catch (RestorePlanChangedException) { message = "Evidence se mezitím změnila. Nic se neuložilo; uložte nastavení znovu."; }
        catch (ManagedBusyException) { message = "Právě probíhá jiná práce se zálohami. Uložte nastavení po jejím dokončení."; }
        catch (OperationCanceledException) { message = "Ukládání bylo přerušeno. Zkontrolujte stav."; }
        catch (Exception) { message = "Nastavení není potvrzeno. Ověřte místo na disku a stav zotavení."; }
        if (IsDisposed) return;
        _save.Enabled = true;
        Reveal(_saveResult, message);
        await RefreshStatus();
        _edited = false;
    }

    private async Task<string> SavePlan(ManagedView view, ManagedPlan draft)
    {
        var state = view.Index!;
        if (state.Capture != null || state.Deleting != null)
            return "Automatická záloha byla přerušena a čeká na zotavení. Nic se neuložilo; dokončete ho v Pokročilých možnostech.";
        if (state.Plans.Length > 1)
            return "V evidenci je více plánů. Nic se neuložilo; upravte je v Pokročilých možnostech.";
        var existing = state.Plans.FirstOrDefault()?.Policy;
        if (existing is null && !draft.Enabled) return "Automatické zálohy zůstávají vypnuté. Nic se neuložilo.";
        var plan = existing is null ? draft : draft with { Id = existing.Id, Revision = checked(existing.Revision + 1) };
        var result = await Context.Work.Run("Ukládám plán", ct => Context.ExecuteManaged(new(M.Save, state.Revision, plan.Id, Draft: plan), ct), r => r);
        if (result.State != RadimHub.Contracts.WorkState.Completed) return "Nastavení není potvrzeno. " + result.Detail;
        return plan.Enabled ? "Nastavení uloženo. Zálohy poběží na pozadí podle plánu; první při nejbližší kontrole plánovače."
            : "Nastavení uloženo. Automatické zálohy jsou vypnuté; dosavadní zálohy zůstávají.";
    }
}
