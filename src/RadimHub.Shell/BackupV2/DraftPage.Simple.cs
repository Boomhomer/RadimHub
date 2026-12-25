using System.Globalization;
using RadimHub.Backup;
using RadimHub.Contracts;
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
    // SET-R05: a common 14-day interval; Vlastní is always the last item.
    private static readonly (string Text, int Hours)[] Intervals =
        [("Každou hodinu", 1), ("Každých 12 hodin", 12), ("Jednou denně", 24), ("Každé 3 dny", 72), ("Jednou týdně", 168),
         ("Každých 14 dní", 336), ("Vlastní", 0)];
    private static readonly int Custom = Intervals.Length - 1;
    // Exact factors of the units: hours, days and weeks; MiB and GiB (1 GiB = 1 024 MiB).
    private static readonly (string Text, int Factor)[] TimeUnits = [("hodiny", 1), ("dny", 24), ("týdny", 168)];
    private static readonly (string Text, int Factor)[] SizeUnits = [("MiB", 1), ("GiB", 1024)];

    private FluentToggle? _toggle;
    private FluentComboBox? _interval, _intervalUnit, _budgetUnit;
    private FluentTextBox? _intervalValue, _budgetValue;
    private Label? _status, _saveResult, _intervalLabel;
    private Control? _intervalRow;
    private HubButton? _save, _cleanup;
    private bool _keep, _syncingInterval, _edited, _syncingUnits;

    private void BeginSimple()
    {
        Section("Stav", HubIcon.Shield);
        _status = Info("Zjišťuji stav…", "autoStatus");
        _cleanup = Action("autoCleanup", "Uvolnit starší automatické zálohy…", OpenManualCleanup);
        Actions(_cleanup);
        Hint("Starší automatické zálohy se nikdy nemažou samy. Zde můžete po kontrole dopadu bezpečně uvolnit vybrané starší nepřipnuté zálohy.");
    }

    private async void OpenManualCleanup()
    {
        if (Context.Work.Busy || Context.Work.Blocked) return;
        var theme = BackColor.GetBrightness() < 0.5f ? HubTheme.Dark : HubTheme.Light;
        using var dialog = new ManualCleanupDialog(Context, theme);
        dialog.ShowDialog(FindForm());
        if (!IsDisposed) await RefreshStatus();
    }

    private void InitToggle()
    {
        _toggle = Toggle("autoEnabled", "Zapnout automatické zálohy");
        _toggle.CheckedChanged += (_, _) => { if (!_changing) _edited = true; };
        Row("Automatické zálohy", _toggle, "Zálohy poběží na pozadí, dokud je RadimNexus spuštěný (i v oznamovací oblasti).");
    }

    /// <summary>Jak často and, for Vlastní, a number with a unit; returns the hidden exact field in hours.</summary>
    private FluentTextBox IntervalRows()
    {
        _interval = Menu("autoInterval", "Jak často", Intervals.Select(i => i.Text).ToArray());
        var hours = new FluentTextBox { Name = "hours", AccessibleName = "Interval v hodinách", Visible = false };
        (_intervalValue, _intervalUnit, _intervalRow) = Pair("autoIntervalValue", "autoIntervalUnit", "Vlastní interval", TimeUnits, hours);
        _intervalLabel = Row("Vlastní interval", _intervalRow, "Celé číslo s jednotkou; převede se přesně na hodiny (1 hodina až 52 týdnů).");
        _interval.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingInterval || _interval.SelectedIndex < 0) return;
            if (_interval.SelectedIndex < Custom) hours.Text = Intervals[_interval.SelectedIndex].Hours.ToString(CultureInfo.InvariantCulture);
            ShowCustomInterval();
        };
        void FromUnits(object? sender, EventArgs e)
        {
            if (_syncingUnits) return;
            // While the user types a custom value the choice stays Vlastní, even when it equals a common interval.
            _syncingInterval = true;
            try { hours.Text = Exact(_intervalValue.Text, TimeUnits[Math.Max(0, _intervalUnit.SelectedIndex)].Factor); }
            finally { _syncingInterval = false; }
        }
        _intervalValue.TextChanged += FromUnits;
        _intervalUnit.SelectedIndexChanged += FromUnits;
        ShowCustomInterval();
        return hours;
    }

    /// <summary>Limit prostoru as a number with MiB or GiB; returns the hidden exact field in MiB.</summary>
    private FluentTextBox BudgetRow()
    {
        var budget = new FluentTextBox { Name = "budget", AccessibleName = "Limit prostoru v MiB", Visible = false };
        (_budgetValue, _budgetUnit, var row) = Pair("autoBudgetValue", "autoBudgetUnit", "Limit prostoru", SizeUnits, budget);
        Row("Limit prostoru", row, "Celé číslo, 1 MiB až 32 GiB. Převádí se přesně: 1 GiB = 1 024 MiB.");
        void FromUnits(object? sender, EventArgs e)
        {
            if (!_syncingUnits) budget.Text = Exact(_budgetValue.Text, SizeUnits[Math.Max(0, _budgetUnit.SelectedIndex)].Factor);
        }
        _budgetValue.TextChanged += FromUnits;
        _budgetUnit.SelectedIndexChanged += FromUnits;
        return budget;
    }

    private static (FluentTextBox, FluentComboBox, Control) Pair(string value, string unit, string caption,
        (string Text, int Factor)[] units, FluentTextBox hidden)
    {
        var number = new FluentTextBox { Name = value, AccessibleName = caption + " – počet", Width = 96, Margin = new(0, 0, 8, 0) };
        var choice = Choice(unit, caption + " – jednotka");
        choice.Items.AddRange(units.Select(u => u.Text).ToArray());
        choice.SelectedIndex = 0;
        choice.Width = 120;
        // The same native-combo guard as SettingsPage.Row: a fixed-size host.
        var host = new Panel { Size = choice.Size, Margin = Padding.Empty };
        choice.SizeChanged += (_, _) => host.Size = choice.Size;
        host.Controls.Add(choice);
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
        row.Controls.AddRange([number, host, hidden]);
        return (number, choice, row);
    }

    /// <summary>The exact whole value in the base unit, or the typed text itself when it is no whole number (then invalid).</summary>
    private static string Exact(string text, int factor) =>
        long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long n) && n is > 0 and <= int.MaxValue
            ? (n * factor).ToString(CultureInfo.InvariantCulture) : text.Trim().Length == 0 ? "" : "0";

    private static bool InRange(string text, int max) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n >= 1 && n <= max;

    /// <summary>Shows a saved or preset value in the largest unit that holds it exactly (168 h = 1 týdny, 2048 MiB = 2 GiB).</summary>
    private void SyncUnits()
    {
        if (_intervalValue is null || _intervalUnit is null || _budgetValue is null || _budgetUnit is null || _syncingUnits) return;
        _syncingUnits = true;
        try
        {
            static void Show(string exact, FluentTextBox value, FluentComboBox unit, (string Text, int Factor)[] units)
            {
                if (!int.TryParse(exact, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n <= 0)
                {
                    if (exact.Length == 0 && value.Text.Length > 0 && !value.Focused) value.Text = "";
                    return;
                }
                // The user's own unit stays while the value already matches it.
                int current = Math.Max(0, unit.SelectedIndex);
                if (long.TryParse(value.Text, NumberStyles.None, CultureInfo.InvariantCulture, out long typed) &&
                    typed * units[current].Factor == n) return;
                int index = Array.FindLastIndex(units, u => n % u.Factor == 0);
                unit.SelectedIndex = index;
                value.Text = (n / units[index].Factor).ToString(CultureInfo.InvariantCulture);
            }
            Show(_hours.Text.Trim(), _intervalValue, _intervalUnit, TimeUnits);
            Show(_budget.Text.Trim(), _budgetValue, _budgetUnit, SizeUnits);
        }
        finally { _syncingUnits = false; }
        ShowCustomInterval();
    }

    private void ShowCustomInterval()
    {
        if (_interval is null || _intervalRow is null || _intervalLabel is null) return;
        bool custom = _interval.SelectedIndex == Custom;
        _intervalRow.Visible = _intervalLabel.Visible = custom;
    }

    private void EndSimple()
    {
        _save = Action("autoSave", "Uložit nastavení", async () => await SaveSettings());
        _save.Primary = true;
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
        if (_interval is null || _syncingInterval) return;
        int index = Array.FindIndex(Intervals, i => i.Hours > 0 && i.Hours.ToString(CultureInfo.InvariantCulture) == _hours.Text.Trim());
        _syncingInterval = true;
        try { _interval.SelectedIndex = index < 0 ? Custom : index; }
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
