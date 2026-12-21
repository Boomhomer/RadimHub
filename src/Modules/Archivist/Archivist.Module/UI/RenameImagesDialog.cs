using System.Globalization;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

internal enum RenameScope { CurrentRecord, SelectedRecords, WholeCatalog }

/// <summary>
/// Native manual R3 image filename unification dialog (AR-06A-08C / 08F).
/// Shows a strictly read-only preview table and summary counts before requiring explicit user confirmation.
/// </summary>
internal sealed class RenameImagesDialog : ArchivistDialog
{
    private readonly CatalogStore _store;
    private readonly OpenCatalog _open;
    private readonly string _mediaFolder;
    private readonly string? _currentId;
    private readonly IReadOnlyList<string> _selectedIds;
    private readonly FluentComboBox _scopeBox = new() { Name = "ArchivistRenameScope", DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
    private readonly Label _summary = new() { Name = "ArchivistRenameSummary", AutoSize = true, UseMnemonic = false, Margin = new(0, 6, 0, 8) };
    private readonly ListView _table = new() { Name = "ArchivistRenameTable", View = View.Details, FullRowSelect = true, GridLines = false, Dock = DockStyle.Fill };
    private readonly ProgressBar _progress = new() { Name = "ArchivistRenameProgress", Dock = DockStyle.Bottom, Height = 8, Visible = false, Maximum = 100 };
    private readonly Label _resultLabel = new() { Name = "ArchivistRenameResult", AutoSize = true, UseMnemonic = false, Visible = false, Margin = new(0, 6, 0, 4) };
    private readonly FluentButton _execute = new() { Name = "ArchivistRenameExecute", Text = "Sjednotit názvy", Size = new(148, 34), Primary = true, Enabled = false };
    private readonly FluentButton _cancelBtn = new() { Name = "ArchivistRenameCancel", Text = "Zavřít", Size = new(96, 34), DialogResult = DialogResult.Cancel };

    private ImageRenamePlan? _plan;
    private CancellationTokenSource? _cts;
    private bool _running;

    public ImageRenameResult? ExecutionResult { get; private set; }

    public RenameImagesDialog(DialogTheme look, CatalogStore store, OpenCatalog open, string mediaFolder, string? currentId, IReadOnlyList<string> selectedIds, RenameScope initialScope)
        : base("ArchivistRenameImages", "Sjednotit názvy obrázků (R3)", look, new(940, 580), sizable: true)
    {
        _store = store;
        _open = open;
        _mediaFolder = mediaFolder;
        _currentId = currentId;
        _selectedIds = selectedIds;

        _table.Columns.Add("ID", 85);
        _table.Columns.Add("Strana / součást", 130);
        _table.Columns.Add("Původní název", 190);
        _table.Columns.Add("Navrhovaný název", 170);
        _table.Columns.Add("Složka", 110);
        _table.Columns.Add("Stav", 110);
        _table.Columns.Add("Poznámka", 200);

        int totalRecords = _open.Catalog.Items.Count();
        if (_selectedIds.Count > 0) _scopeBox.Items.Add($"Vybrané záznamy ({_selectedIds.Count:N0})");
        _scopeBox.Items.Add($"Celý katalog ({totalRecords:N0})");
        if (_currentId != null) _scopeBox.Items.Add($"Aktuální záznam ({_currentId}, 1)");

        int wantIdx = initialScope switch
        {
            RenameScope.CurrentRecord when _currentId != null => _scopeBox.Items.Count - 1,
            RenameScope.SelectedRecords when _selectedIds.Count > 0 => 0,
            RenameScope.WholeCatalog => _selectedIds.Count > 0 ? 1 : 0,
            _ => 0
        };
        _scopeBox.SelectedIndex = Math.Clamp(wantIdx, 0, _scopeBox.Items.Count - 1);

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        var scopeLbl = new Label { Text = "Rozsah:", AutoSize = true, UseMnemonic = false, Margin = new(0, 7, 8, 0), ForeColor = look.Tokens.Text };
        top.Controls.AddRange([scopeLbl, _scopeBox]);

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        body.ColumnStyles.Add(new(SizeType.Percent, 100));
        body.RowStyles.Add(new(SizeType.AutoSize));
        body.RowStyles.Add(new(SizeType.AutoSize));
        body.RowStyles.Add(new(SizeType.Percent, 100));
        body.RowStyles.Add(new(SizeType.AutoSize));
        body.Controls.Add(top, 0, 0);
        body.Controls.Add(_summary, 0, 1);
        body.Controls.Add(_table, 0, 2);
        body.Controls.Add(_resultLabel, 0, 3);

        var actions = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right, WrapContents = false, Padding = new(0, 8, 0, 0) };
        actions.Controls.AddRange([_cancelBtn, _execute]);

        Row(body, fill: true);
        Row(_progress);
        Row(actions);

        var t = look.Tokens;
        top.BackColor = body.BackColor = actions.BackColor = t.Canvas;
        _summary.ForeColor = _resultLabel.ForeColor = t.Text;
        _scopeBox.Accent = look.Accent;
        _scopeBox.BackColor = t.Raised;
        _scopeBox.ForeColor = t.Text;
        look.Apply(_table);
        foreach (var b in (FluentButton[])[_execute, _cancelBtn]) look.Apply(b, t.Canvas);

        _scopeBox.SelectedIndexChanged += (_, _) => BuildPreview();
        _execute.Click += async (_, _) => await RunExecutionAsync();
        _cancelBtn.Click += (_, _) => { if (_running) _cts?.Cancel(); else Close(); };

        Shown += (_, _) => BuildPreview();
        Ready();
    }

    internal ImageRenamePlan? CurrentPlan => _plan;

    private IReadOnlySet<string>? ActiveScopeIds()
    {
        string text = _scopeBox.SelectedItem?.ToString() ?? "";
        if (text.StartsWith("Aktuální", StringComparison.Ordinal) && _currentId != null)
            return new HashSet<string>(StringComparer.Ordinal) { _currentId };
        if (text.StartsWith("Vybrané", StringComparison.Ordinal) && _selectedIds.Count > 0)
            return new HashSet<string>(_selectedIds, StringComparer.Ordinal);
        return null;
    }

    private void BuildPreview()
    {
        if (_running) return;
        _table.Items.Clear();
        _resultLabel.Visible = false;
        try
        {
            _plan = ImageRenamePlan.Build(_open.Catalog, _mediaFolder, ActiveScopeIds());
            _summary.Text = string.Create(CultureInfo.GetCultureInfo("cs-CZ"),
                $"Připraveno k přejmenování: {_plan.ReadyCount:N0} · Již správně: {_plan.AlreadyCanonicalCount:N0} · Kolize: {_plan.CollisionCount:N0} · Chybějící: {_plan.MissingCount:N0} · Ostatní konflikty: {_plan.OtherConflictCount:N0}");

            _table.BeginUpdate();
            foreach (var item in _plan.Items)
            {
                var lvi = new ListViewItem(item.RecordId);
                lvi.SubItems.Add(item.SideLabel);
                lvi.SubItems.Add(item.CurrentFileName);
                lvi.SubItems.Add(item.ProposedFileName);
                lvi.SubItems.Add(item.DirectoryRelative.Length > 0 ? item.DirectoryRelative : "(kořen)");
                lvi.SubItems.Add(StatusText(item.Status));
                lvi.SubItems.Add(item.Reason);
                _table.Items.Add(lvi);
            }
            _table.EndUpdate();
            _execute.Enabled = _plan.ReadyCount > 0;
        }
        catch (Exception ex)
        {
            _plan = null;
            _execute.Enabled = false;
            _summary.Text = "Náhled se nepodařilo sestavit: " + ex.Message;
        }
    }

    private async Task RunExecutionAsync()
    {
        if (_running || _plan == null || _plan.ReadyCount == 0) return;
        _running = true;
        _execute.Enabled = _scopeBox.Enabled = false;
        _cancelBtn.Text = "Přerušit";
        _cancelBtn.DialogResult = DialogResult.None;
        _progress.Value = 0;
        _progress.Visible = true;
        _cts = new CancellationTokenSource();
        var progress = new Progress<double>(p => { if (!IsDisposed) _progress.Value = Math.Clamp((int)Math.Round(p * 100), 0, 100); });

        try
        {
            ExecutionResult = await Task.Run(() => ImageRenameEngine.Execute(_store, _open, _mediaFolder, _plan, progress, _cts.Token));
            if (IsDisposed) return;
            _resultLabel.Text = ExecutionResult.SummaryMessage;
            _resultLabel.Visible = true;
            _cancelBtn.Text = "Hotovo";
            _cancelBtn.DialogResult = DialogResult.OK;
            DialogResult = DialogResult.None;
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _resultLabel.Text = "Operace selhala: " + ex.Message;
                _resultLabel.Visible = true;
                _cancelBtn.Text = "Zavřít";
                _cancelBtn.DialogResult = DialogResult.Cancel;
            }
        }
        finally
        {
            _running = false;
            _progress.Visible = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private static string StatusText(RenameItemStatus s) => s switch
    {
        RenameItemStatus.Ready => "Připraveno",
        RenameItemStatus.AlreadyCanonical => "Již správně",
        RenameItemStatus.MissingFile => "Chybí soubor",
        RenameItemStatus.TargetExistsCollision => "Kolize souboru",
        RenameItemStatus.BatchCollision => "Kolize v dávce",
        RenameItemStatus.SharedFileConflict => "Sdílený soubor",
        RenameItemStatus.InvalidSourcePath => "Neplatná cesta",
        RenameItemStatus.InvalidTargetName => "Neplatný název",
        RenameItemStatus.UnstablePartId => "Nestabilní ID",
        _ => "Bez souboru"
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing && _cts != null) { _cts.Cancel(); _cts.Dispose(); _cts = null; }
        base.Dispose(disposing);
    }
}
