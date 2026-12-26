using System.Collections.Immutable;
using System.ComponentModel;
using RadimHub.ArchiveProcessing;
using RadimHub.Controls;

namespace RadimHub.Modules.ArchiveTool.UI;

/// <summary>
/// Explicit user recovery dialog for pending extraction journals (AT-B-RV-01 / AT-C-RV-02 / AT-C-RV-03).
/// Runs inspection and recovery off the UI thread, never hides store errors or recovery failures,
/// requires explicit confirmation before safely deferring conflicted journals (preserving original bytes),
/// and never deletes published user data or modifies foreign directories.
/// </summary>
internal sealed class RecoveryDialog : Form
{
    private readonly RecoveryStore _store;
    private readonly ArchiveTable _table = new("SingularityRecoveryList", "Nedokončené záznamy zotavení", false, true,
        new("Stav", 200, 1), new("Cílová složka", 200, 4), new("Vytvořeno", 140)) { Dock = DockStyle.Fill, PromptTitle = "Žádné nedokončené záznamy", PromptIcon = ArchiveIcons.Recover };
    private ListView _list => _table.List;
    private readonly Label _detail = new() { Name = "SingularityRecoveryDetail", AutoSize = true, MaximumSize = new Size(660, 0), UseMnemonic = false };
    private readonly Label _outcomeBanner = new() { Name = "SingularityRecoveryOutcome", AutoSize = true, MaximumSize = new Size(660, 0), UseMnemonic = false, Visible = false };
    private readonly FluentButton _refresh = new() { Name = "SingularityRecoveryRefresh", Text = "Obnovit", Size = new(96, 34) };
    private readonly FluentButton _recover = new() { Name = "SingularityRecoveryRun", Text = "Dokončit zotavení", Primary = true, Size = new(156, 34) };
    private readonly FluentButton _defer = new() { Name = "SingularityRecoveryDefer", Text = "Odložit konflikt…", Size = new(156, 34) };
    private readonly FluentButton _close = new() { Name = "SingularityRecoveryClose", Text = "Zavřít", Size = new(90, 34), DialogResult = DialogResult.OK };

    private ImmutableArray<RecoveryEntry> _entries = [];
    private string? _storeError;
    private bool _busy;
    private readonly ArchiveLook _look;

    /// <summary>Optional test seam for explicit conflict-defer confirmation dialog.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<RecoveryEntry, bool>? ConfirmDeferOverride { get; set; }

    /// <summary>Optional test hook to inject deterministic I/O delay off the UI thread.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action? IoDelayHook { get; set; }

    internal bool HasStoreError => !string.IsNullOrEmpty(_storeError);
    internal string OutcomeText => _outcomeBanner.Text;
    internal bool OutcomeVisible => _outcomeBanner.Visible;
    internal ImmutableArray<RecoveryEntry> Entries => _entries;

    public RecoveryDialog(RecoveryStore store, bool dark)
    {
        _store = store;
        _look = new ArchiveLook(dark);

        Name = "SingularityRecoveryDialog";
        Text = "Zotavení nedokončených operací extrakce";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(740, 460);
        MinimumSize = new Size(580, 340);
        Font = new Font("Segoe UI", 9.5f);

        BackColor = _look.Tokens.Canvas;
        ForeColor = _look.Tokens.Text;

        _list.MultiSelect = false;
        _table.ApplyTheme(_look);
        HandleCreated += (_, _) => _look.TitleBar(this);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));

        var intro = new Label
        {
            AutoSize = true, MaximumSize = new Size(690, 0), UseMnemonic = false, ForeColor = _look.Tokens.Muted,
            Text = "Následující operace byly přerušeny. Zotavení dokončí přístupová práva k publikovaným složkám nebo bezpečně uklidí nepublikovaný dočasný staging. Publikované soubory se nikdy nemažou; konfliktní záznamy se po potvrzení bezpečně odkládají bez ztráty obsahu.",
            Margin = new Padding(0, 0, 0, 10)
        };
        _detail.ForeColor = _look.Tokens.Text;
        _detail.Margin = new Padding(0, 8, 0, 4);
        _outcomeBanner.ForeColor = _look.Of(Tone.Done);
        _outcomeBanner.Margin = new Padding(0, 2, 0, 8);

        var actions = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        _look.Apply(_refresh);
        _look.Apply(_recover);
        _look.Apply(_defer);
        _look.Apply(_close);
        actions.Controls.AddRange([_close, _defer, _recover, _refresh]);

        layout.Controls.Add(intro, 0, 0);
        layout.Controls.Add(_table, 0, 1);
        layout.Controls.Add(_detail, 0, 2);
        layout.Controls.Add(_outcomeBanner, 0, 3);
        layout.Controls.Add(actions, 0, 4);
        Controls.Add(layout);

        _list.SelectedIndexChanged += (_, _) => UpdateSelection();
        _refresh.Click += (_, _) => _ = RefreshListAsync();
        _recover.Click += (_, _) => _ = RunRecoverAsync();
        _defer.Click += (_, _) => _ = RunDeferAsync();
        CancelButton = _close;
        Shown += (_, _) => _ = RefreshListAsync();
    }

    internal async Task RefreshListAsync()
    {
        if (_busy || IsDisposed) return;
        SetBusy(true, "Kontroluji úložiště zotavení…");
        try
        {
            var inspection = await Task.Run(() =>
            {
                IoDelayHook?.Invoke();
                return _store.InspectDetailed();
            });
            if (IsDisposed) return;
            ApplyInspection(inspection);
        }
        finally
        {
            if (!IsDisposed) SetBusy(false);
        }
    }

    private void ApplyInspection(RecoveryInspection inspection)
    {
        _storeError = inspection.StoreError;
        _entries = inspection.Entries;
        var rows = new List<ListViewItem>();

        if (inspection.HasError)
        {
            _table.SetRows([]);
            _outcomeBanner.Text = "CHYBA KONTROLY ÚLOŽIŠTĚ: " + inspection.StoreError;
            _outcomeBanner.ForeColor = _look.Of(Tone.Error);
            _outcomeBanner.Visible = true;
            UpdateSelection();
            return;
        }

        foreach (var e in _entries)
        {
            string kind = e.Kind switch
            {
                RecoveryKind.PublishedAclPending => "Publikováno (dokončit práva)",
                RecoveryKind.UnpublishedStaging => "Nepublikovaný staging",
                _ => "Konflikt"
            };
            string created = e.Journal.CreatedUtc == DateTimeOffset.MinValue
                ? "—"
                : e.Journal.CreatedUtc.ToLocalTime().ToString("g");
            string target = string.IsNullOrEmpty(e.Journal.TargetPath)
                ? Path.GetFileName(e.JournalPath)
                : e.Journal.TargetPath;
            rows.Add(new ListViewItem([kind, target, created]) { ToolTipText = target, Tag = new RowLook(e.Kind == RecoveryKind.Conflict ? ArchiveIcons.Attention : ArchiveIcons.Partial, Tone.Warning) });
        }
        _table.SetRows(rows);
        if (_list.Items.Count > 0) _list.Items[0].Selected = true;
        UpdateSelection();
    }

    private RecoveryEntry? SelectedEntry =>
        _list.SelectedIndices.Count > 0 && _list.SelectedIndices[0] < _entries.Length
            ? _entries[_list.SelectedIndices[0]]
            : null;

    private void UpdateSelection()
    {
        var sel = SelectedEntry;
        if (_storeError != null)
        {
            _detail.Text = "Stav zotavení nelze ověřit kvůli chybě úložiště. Použijte „Obnovit“ po vyřešení chyby přístupu.";
            _recover.Enabled = false;
            _defer.Enabled = false;
            return;
        }
        if (sel == null)
        {
            _detail.Text = _entries.Length == 0 ? "Žádné nedokončené záznamy zotavení." : "Vyberte záznam.";
            _recover.Enabled = false;
            _defer.Enabled = false;
            return;
        }
        _detail.Text = sel.Summary;
        _recover.Enabled = !_busy && sel.Kind != RecoveryKind.Conflict;
        _defer.Enabled = !_busy && sel.Kind == RecoveryKind.Conflict;
    }

    internal async Task<RecoveryOutcome?> RunRecoverAsync()
    {
        if (_busy || SelectedEntry is not { } sel) return null;
        SetBusy(true, "Provádím ověřené zotavení…");
        RecoveryOutcome? outcome = null;
        try
        {
            outcome = await Task.Run(() =>
            {
                IoDelayHook?.Invoke();
                return _store.Recover(sel);
            });
            if (IsDisposed) return outcome;
            _outcomeBanner.Text = outcome.Resolved
                ? "DOKONČENO: " + outcome.Detail
                : "SELHÁNÍ ZOTAVENÍ: " + outcome.Detail;
            _outcomeBanner.ForeColor = outcome.Resolved ? _look.Of(Tone.Done) : _look.Of(Tone.Error);
            _outcomeBanner.Visible = true;
            var inspection = await Task.Run(_store.InspectDetailed);
            if (!IsDisposed) ApplyInspection(inspection);
            // Keep failure visibly highlighted even after refreshing the list (AT-C-RV-02).
            if (!IsDisposed && !outcome.Resolved)
            {
                _outcomeBanner.Text = "SELHÁNÍ ZOTAVENÍ: " + outcome.Detail;
                _outcomeBanner.ForeColor = _look.Of(Tone.Error);
                _outcomeBanner.Visible = true;
            }
            return outcome;
        }
        finally
        {
            if (!IsDisposed) SetBusy(false);
        }
    }

    internal async Task<string?> RunDeferAsync()
    {
        if (_busy || SelectedEntry is not { Kind: RecoveryKind.Conflict } sel) return null;

        bool confirmed = ConfirmDeferOverride != null
            ? ConfirmDeferOverride(sel)
            : MessageBox.Show(
                this,
                $"Opravdu chcete bezpečně odložit konfliktní záznam „{Path.GetFileName(sel.JournalPath)}“?\n\n" +
                $"Původní soubor záznamu bude beze změny obsahu přesunut do složky:\n{_store.DeferredDirectoryPath}\n\n" +
                "Žádné uživatelské složky ani rozbalené soubory nebudou upraveny ani smazány.",
                "Potvrzení odložení konfliktního záznamu",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;

        if (!confirmed) return null;

        SetBusy(true, "Odkládám konfliktní záznam…");
        try
        {
            string deferredPath = await Task.Run(() => _store.DeferConflict(sel));
            if (IsDisposed) return deferredPath;
            _outcomeBanner.Text = $"Konfliktní záznam byl bezpečně odložen (obsah zachován): {deferredPath}";
            _outcomeBanner.ForeColor = _look.Of(Tone.Done);
            _outcomeBanner.Visible = true;
            var inspection = await Task.Run(_store.InspectDetailed);
            if (!IsDisposed) ApplyInspection(inspection);
            return deferredPath;
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _outcomeBanner.Text = "SELHÁNÍ ODLOŽENÍ KONFLIKTU: " + ex.Message;
                _outcomeBanner.ForeColor = _look.Of(Tone.Error);
                _outcomeBanner.Visible = true;
            }
            return null;
        }
        finally
        {
            if (!IsDisposed) SetBusy(false);
        }
    }

    private void SetBusy(bool busy, string? status = null)
    {
        _busy = busy;
        _refresh.Enabled = !busy;
        _close.Enabled = !busy;
        if (busy)
        {
            _recover.Enabled = false;
            _defer.Enabled = false;
            if (!string.IsNullOrEmpty(status)) _detail.Text = status;
        }
        else
        {
            UpdateSelection();
        }
    }
}
