using System.Globalization;
using System.Runtime.Versioning;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Restore;
using RadimHub.Shell.UI;

namespace RadimHub.Shell.BackupV2;

/// <summary>
/// PLAT-F08 / P-06 Variant B: explicit, user-confirmed manual cleanup of older unpinned automatic V2 backups.
/// Shows every backup in evidence with its verification status, pin/protection reason, and exact space impact.
/// Protected backups (pinned, Heritage R4 paired, last verified complete of an active plan, unresolved, historical)
/// cannot be selected and are additionally enforced under lock by <see cref="AutomaticBackups.ExecuteManualCleanupAsync"/>.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class ManualCleanupDialog : Form
{
    private readonly V2Session _session;
    private readonly SettingsInfo _capacityBanner;
    private readonly ListView _list;
    private readonly SettingsInfo _impactBox;
    private readonly FluentCheckBox _confirm;
    private readonly HubButton _selectRemovable, _clearSelection, _refresh, _execute, _close;
    private readonly Label _resultLabel;
    private ManualCleanupPlan? _plan;
    private bool _populating, _busy;
    private ShellPalette _palette;

    internal ManualCleanupPlan? CurrentPlan => _plan;
    internal ManualCleanupResult? LastResult { get; private set; }
    internal bool AnyDeleted => LastResult is { DeletedCount: > 0 };

    internal ManualCleanupDialog(V2Session session, HubTheme theme)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _palette = ShellPalette.For(theme);

        Name = "ManualCleanupDialog";
        Text = "Uvolnit starší automatické zálohy";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = true;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new(96, 96);
        MinimumSize = new(700, 480);
        ClientSize = new(820, 560);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape && !_busy) { DialogResult = AnyDeleted ? DialogResult.OK : DialogResult.Cancel; Close(); } };

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Padding = new(18, 14, 18, 14)
        };
        root.ColumnStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.AutoSize)); // capacity banner
        root.RowStyles.Add(new(SizeType.AutoSize)); // helper buttons
        root.RowStyles.Add(new(SizeType.Percent, 100)); // list
        root.RowStyles.Add(new(SizeType.AutoSize)); // impact box
        root.RowStyles.Add(new(SizeType.AutoSize)); // confirmation + result
        root.RowStyles.Add(new(SizeType.AutoSize)); // action buttons

        _capacityBanner = new SettingsInfo("Načítám přehled automatických záloh…", warning: false)
        {
            Name = "ManualCleanupCapacityBanner",
            Dock = DockStyle.Top,
            Margin = new(0, 0, 0, 8)
        };
        _capacityBanner.Message.Name = "ManualCleanupCapacityText";
        root.Controls.Add(_capacityBanner, 0, 0);

        var toolsRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Margin = new(0, 0, 0, 8)
        };
        _selectRemovable = MakeDialogButton("ManualCleanupSelectRemovable", "Vybrat uvolnitelné", SelectAllRemovable, 160);
        _clearSelection = MakeDialogButton("ManualCleanupClearSelection", "Zrušit výběr", ClearSelection, 120);
        _refresh = MakeDialogButton("ManualCleanupRefresh", "Obnovit seznam", async () => await LoadPlanAsync(), 144);
        toolsRow.Controls.AddRange([_selectRemovable, _clearSelection, _refresh]);
        root.Controls.Add(toolsRow, 0, 1);

        _list = new ListView
        {
            Name = "ManualCleanupList",
            AccessibleName = "Seznam automatických záloh",
            Dock = DockStyle.Fill,
            View = View.Details,
            CheckBoxes = true,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new(0, 0, 0, 8)
        };
        _list.Columns.Add("Datum a čas", 136);
        _list.Columns.Add("Velikost", 82, HorizontalAlignment.Right);
        _list.Columns.Add("Ověření", 112);
        _list.Columns.Add("Stav / ochrana", 310);
        _list.Columns.Add("Komponenty", 148);
        _list.ItemCheck += OnItemCheck;
        _list.ItemChecked += (_, _) => { if (!_populating) UpdateImpactPreview(); };
        root.Controls.Add(_list, 0, 2);

        _impactBox = new SettingsInfo("Vyberte starší uvolnitelné zálohy, které chcete odstranit.", warning: false)
        {
            Name = "ManualCleanupImpactBox",
            Dock = DockStyle.Top,
            Margin = new(0, 0, 0, 8)
        };
        _impactBox.Message.Name = "ManualCleanupImpactText";
        root.Controls.Add(_impactBox, 0, 3);

        var confirmHost = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            Margin = new(0, 0, 0, 8)
        };
        confirmHost.ColumnStyles.Add(new(SizeType.Percent, 100));
        _confirm = new FluentCheckBox
        {
            Name = "ManualCleanupConfirm",
            Text = "Potvrzuji nevratné odstranění vybraných starších automatických záloh",
            AutoSize = true,
            Margin = new(0, 2, 0, 4)
        };
        _confirm.CheckedChanged += (_, _) => UpdateButtons();
        _resultLabel = new Label
        {
            Name = "ManualCleanupResult",
            AutoSize = true,
            UseMnemonic = false,
            Margin = new(0, 4, 0, 0),
            Visible = false
        };
        confirmHost.Controls.Add(_confirm, 0, 0);
        confirmHost.Controls.Add(_resultLabel, 0, 1);
        root.Controls.Add(confirmHost, 0, 4);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Margin = Padding.Empty
        };
        _close = MakeDialogButton("ManualCleanupClose", "Zavřít", () =>
        {
            if (_busy) return;
            DialogResult = AnyDeleted ? DialogResult.OK : DialogResult.Cancel;
            Close();
        }, 104);
        _execute = MakeDialogButton("ManualCleanupExecute", "Uvolnit vybrané zálohy", async () => await ExecuteSelectedAsync(), 196);
        _execute.Primary = true;
        _execute.Enabled = false;
        actions.Controls.AddRange([_close, _execute]);
        root.Controls.Add(actions, 0, 5);

        Controls.Add(root);
        ApplyPalette(_palette);
        Shown += async (_, _) => { if (_plan is null) await LoadPlanAsync(); };
    }

    private static HubButton MakeDialogButton(string name, string text, Action run, int minWidth)
    {
        var button = SettingsPage.Action(name, text, run);
        button.AutoSize = false;
        button.Size = new Size(minWidth, 34);
        return button;
    }

    internal void ApplyPalette(ShellPalette palette)
    {
        _palette = palette;
        BackColor = palette.Canvas;
        ForeColor = palette.Text;
        SettingsPage.PaintTree(this, palette);
        _list.BackColor = palette.Surface;
        _list.ForeColor = palette.Text;
        foreach (ListViewItem row in _list.Items)
        {
            if (row.Tag is ManualCleanupItem item)
                row.ForeColor = item.Removable ? palette.Text : palette.Muted;
        }
    }

    /// <summary>Loads a snapshot plan synchronously into the UI (also used for offscreen visual qualification).</summary>
    internal void BindPlan(ManualCleanupPlan plan)
    {
        _plan = plan;
        _populating = true;
        try
        {
            _list.BeginUpdate();
            _list.Items.Clear();
            var culture = CultureInfo.GetCultureInfo("cs-CZ");
            foreach (var item in plan.Items)
            {
                string when = (item.PublishedUtc ?? item.CapturedUtc) is { } dt
                    ? dt.ToLocalTime().ToString("d. M. yyyy HH:mm", culture)
                    : "nedoloženo";
                string size = ShellStorageUsage.Format(item.Size);
                string verification = item.Complete && item.VerifiedReceipt ? "Úplná ověřená"
                    : item.VerifiedReceipt ? "Neúplná ověřená"
                    : "Historická / V1";
                string status = item.Removable
                    ? "Lze bezpečně uvolnit"
                    : item.ProtectionReason;
                string components = item.Components.Length == 0
                    ? "—"
                    : string.Join(", ", item.Components.Select(V2Page.Caption));

                var row = new ListViewItem([when, size, verification, status, components])
                {
                    Tag = item,
                    Checked = false,
                    ForeColor = item.Removable ? _palette.Text : _palette.Muted
                };
                _list.Items.Add(row);
            }
        }
        finally
        {
            _list.EndUpdate();
            _populating = false;
        }

        _confirm.Checked = false;
        _capacityBanner.Warning = plan.BlockedGlobally || plan.CapacityBlocked;
        _capacityBanner.Message.Text = plan.BlockedGlobally
            ? plan.GlobalBlockReason!
            : plan.Items.Length == 0
                ? "V evidenci zatím nejsou žádné automatické zálohy."
                : $"{plan.CapacitySummary}  •  celkem {plan.Items.Length} záloh ({ShellStorageUsage.Format(plan.TotalBytes)})";

        UpdateImpactPreview();
        UpdateButtons();
    }

    internal async Task LoadPlanAsync()
    {
        if (_busy || _session.Work.Busy || _session.Work.Blocked) return;
        SetBusy(true, "Načítám evidenci automatických záloh…");
        try
        {
            var plan = await _session.Work.Run("Kontrola automatických záloh",
                ct => Task.Run(() => _session.PlanManualCleanup(ct), ct));
            if (IsDisposed) return;
            BindPlan(plan);
            _resultLabel.Visible = false;
        }
        catch (Exception)
        {
            if (IsDisposed) return;
            _capacityBanner.Warning = true;
            _capacityBanner.Message.Text = "Evidenci automatických záloh nelze bezpečně přečíst. Zkontrolujte diagnostiku obnovy.";
            _plan = null;
            _list.Items.Clear();
            UpdateImpactPreview();
        }
        finally
        {
            if (!IsDisposed) SetBusy(false, null);
        }
    }

    internal IReadOnlyList<ManualCleanupItem> SelectedItems =>
        _list.CheckedItems.Cast<ListViewItem>()
            .Select(i => i.Tag as ManualCleanupItem)
            .Where(i => i is { Removable: true })
            .Cast<ManualCleanupItem>()
            .ToArray();

    internal void SelectAllRemovable()
    {
        if (_busy || _plan is null) return;
        _populating = true;
        try
        {
            foreach (ListViewItem row in _list.Items)
                row.Checked = row.Tag is ManualCleanupItem { Removable: true };
        }
        finally { _populating = false; }
        UpdateImpactPreview();
        UpdateButtons();
    }

    internal void ClearSelection()
    {
        if (_busy) return;
        _populating = true;
        try
        {
            foreach (ListViewItem row in _list.Items) row.Checked = false;
        }
        finally { _populating = false; }
        _confirm.Checked = false;
        UpdateImpactPreview();
        UpdateButtons();
    }

    private void OnItemCheck(object? sender, ItemCheckEventArgs e)
    {
        if (_populating) return;
        if (_busy || _list.Items[e.Index].Tag is not ManualCleanupItem item || !item.Removable)
        {
            e.NewValue = CheckState.Unchecked;
            if (!_busy && _list.Items[e.Index].Tag is ManualCleanupItem blocked)
            {
                _impactBox.Warning = true;
                _impactBox.Message.Text = $"Tuto zálohu nelze vybrat k odstranění: {blocked.ProtectionReason}";
            }
        }
    }

    private void UpdateImpactPreview()
    {
        if (_plan is null)
        {
            _impactBox.Warning = false;
            _impactBox.Message.Text = "Přehled není načten.";
            UpdateButtons();
            return;
        }

        int removableCount = _plan.Items.Count(i => i.Removable);
        int protectedCount = _plan.Items.Length - removableCount;
        var selected = SelectedItems;

        if (_plan.BlockedGlobally)
        {
            _impactBox.Warning = true;
            _impactBox.Message.Text = _plan.GlobalBlockReason ?? "Uvolnění není nyní povoleno.";
        }
        else if (removableCount == 0)
        {
            _impactBox.Warning = false;
            _impactBox.Message.Text = _plan.Items.Length == 0
                ? "Žádné automatické zálohy k uvolnění."
                : $"Žádná starší záloha není uvolnitelná (chráněno: {protectedCount}). Připnuté zálohy, zálohy Heritage R4 a poslední ověřená úplná záloha aktivního plánu zůstávají vždy chráněné. Pro další zálohy zvyšte počet nebo limit prostoru v plánu.";
        }
        else if (selected.Count == 0)
        {
            long maxFreed = _plan.Items.Where(i => i.Removable).Sum(i => i.Size);
            _impactBox.Warning = false;
            _impactBox.Message.Text = $"Uvolnitelných starších záloh: {removableCount} (až {ShellStorageUsage.Format(maxFreed)}), chráněných: {protectedCount}. Zaškrtněte zálohy k uvolnění pro zobrazení přesného dopadu.";
        }
        else
        {
            long freed = selected.Sum(i => i.Size);
            int remaining = _plan.Items.Length - selected.Count;
            long remainingBytes = Math.Max(0, _plan.TotalBytes - freed);
            _impactBox.Warning = true;
            _impactBox.Message.Text =
                $"Náhled dopadu: bude nevratně odstraněno {selected.Count} starších automatických záloh, uvolní se {ShellStorageUsage.Format(freed)}. " +
                $"V evidenci zůstane {remaining} záloh ({ShellStorageUsage.Format(remainingBytes)}). " +
                "Připnuté zálohy, spárované zálohy Heritage R4, poslední ověřená záloha aktivního plánu, body návratu ani originální soubory nebudou dotčeny.";
        }
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool hasPlan = _plan is { BlockedGlobally: false };
        int removableCount = _plan?.Items.Count(i => i.Removable) ?? 0;
        int selectedCount = SelectedItems.Count;

        _selectRemovable.Enabled = !_busy && hasPlan && removableCount > 0;
        _clearSelection.Enabled = !_busy && selectedCount > 0;
        _refresh.Enabled = !_busy;
        _confirm.Enabled = !_busy && hasPlan && selectedCount > 0;
        if (!_confirm.Enabled && _confirm.Checked) _confirm.Checked = false;
        _execute.Enabled = !_busy && hasPlan && selectedCount > 0 && _confirm.Checked;
        _close.Enabled = !_busy;
    }

    private void SetBusy(bool busy, string? status)
    {
        _busy = busy;
        _list.Enabled = !busy;
        if (status is not null)
        {
            _resultLabel.Visible = true;
            _resultLabel.Text = status;
        }
        UpdateButtons();
    }

    internal async Task ExecuteSelectedAsync()
    {
        if (_busy || _plan is not { BlockedGlobally: false } plan || !_confirm.Checked) return;
        var selected = SelectedItems;
        if (selected.Count == 0) return;

        SetBusy(true, "Ověřuji identitu archivů a bezpečně uvolňuji vybrané zálohy…");
        string message;
        try
        {
            var ids = selected.Select(i => i.Id).ToArray();
            var result = await _session.Work.Run("Uvolnění starších automatických záloh",
                ct => _session.ExecuteManualCleanupAsync(plan, ids, ct),
                r => new WorkResult(WorkState.Completed, $"Uvolněno {r.DeletedCount} starších automatických záloh ({ShellStorageUsage.Format(r.FreedBytes)})."));
            LastResult = result;
            message = $"Hotovo: odstraněno {result.DeletedCount} starších záloh, uvolněno {ShellStorageUsage.Format(result.FreedBytes)}." +
                (result.ClearedBudgetHold ? " Pozastavení limitu bylo uvolněno pro další cyklus." : "");
        }
        catch (RestorePlanChangedException)
        {
            message = "Evidence nebo stav ochrany se mezitím změnily – žádný soubor nebyl smazán. Seznam bude obnoven.";
        }
        catch (ManagedBusyException)
        {
            message = "Právě probíhá jiná operace automatického zálohování. Zkuste akci po jejím dokončení.";
        }
        catch (OperationCanceledException)
        {
            message = "Uvolnění bylo přerušeno. Před dalším krokem zkontrolujte aktuální seznam.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            message = "Uvolnění nebylo dokončeno: " + ex.Message;
        }

        if (IsDisposed) return;
        SetBusy(false, message);
        await LoadPlanAsync();
        if (!IsDisposed)
        {
            _resultLabel.Visible = true;
            _resultLabel.Text = message;
        }
    }
}
