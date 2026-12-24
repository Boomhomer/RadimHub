using System.Globalization;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// Native media diagnostics and manual relinking dialog (AR-06A-07).
/// Reuses <see cref="DiskInventory"/> and <see cref="Concordance"/> from AR-03.
/// Never auto-selects among multiple matches; every link change requires explicit user choice and confirmation.
/// Heritage 1.2.0 RV-09: the list also previews the unambiguous repairs of <see cref="MediaRelinkPlan"/>, which are stored
/// together after one confirmation. Files are never moved, renamed or deleted.
/// </summary>
internal sealed class MediaDiagnosticsDialog : ArchivistDialog
{
    private readonly Func<OpenCatalog?> _current;
    private readonly string _mediaFolder;
    private readonly Func<string, string, string, Task<bool>> _relinkAsync;
    private readonly Func<MediaRelinkPlan, Task<int?>> _relinkAllAsync;
    private readonly Func<IReadOnlyList<MediaSlot>, Task<int?>>? _clearEmptyAsync;
    private readonly Label _summary = new() { Name = "ArchivistDiagSummary", AutoSize = true, UseMnemonic = false, Margin = new(0, 0, 0, 8) };
    private readonly ListView _list = new() { Name = "ArchivistDiagList", View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false, Dock = DockStyle.Fill };
    private readonly ListBox _candidates = new() { Name = "ArchivistDiagCandidates", Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Label _candTitle = new() { Text = "Navržené shody (vyberte ručně):", AutoSize = true, UseMnemonic = false, Margin = new(0, 8, 0, 4) };
    private readonly FluentButton _apply = new() { Name = "ArchivistDiagApply", Text = "Přiřadit vybraný soubor", Size = new(186, 34), Primary = true, Enabled = false };
    private readonly FluentButton _relinkAll = new() { Name = "ArchivistDiagRelinkAll", Text = "Opravit jednoznačné", Size = new(176, 34), Enabled = false };
    private readonly FluentButton _clearEmpty = new() { Name = "ArchivistDiagClearEmpty", Text = "Vyčistit prázdné vazby", Size = new(182, 34), Enabled = false };
    private readonly FluentButton _rescan = new() { Name = "ArchivistDiagRescan", Text = "Zkontrolovat znovu", Size = new(156, 34) };
    private readonly FluentButton _close = new() { Name = "ArchivistDiagClose", Text = "Zavřít", Size = new(86, 34), DialogResult = DialogResult.OK };
    private Concordance? _concordance;
    private MediaRelinkPlan? _plan;
    private SlotResult[] _problems = [];
    private MediaSlot[] _emptySlots = [];
    private CancellationTokenSource? _cts;

    /// <param name="current">The catalogue as it is now; every repair saves a new version of it.</param>
    /// <param name="relinkAllAsync">Asks for the confirmation and stores the repairs of a plan; gives their number, or null when nothing was saved.</param>
    public MediaDiagnosticsDialog(DialogTheme look, Func<OpenCatalog?> current, string mediaFolder, Func<string, string, string, Task<bool>> relinkAsync, Func<MediaRelinkPlan, Task<int?>> relinkAllAsync, Func<IReadOnlyList<MediaSlot>, Task<int?>>? clearEmptyAsync = null)
        : base("ArchivistMediaDiagnostics", "Diagnostika a párování obrázků", look, new(940, 560), sizable: true)
    {
        _current = current;
        _mediaFolder = mediaFolder;
        _relinkAsync = relinkAsync;
        _relinkAllAsync = relinkAllAsync;
        _clearEmptyAsync = clearEmptyAsync;

        _list.Columns.Add("Záznam", 90);
        _list.Columns.Add("Strana / součást", 130);
        _list.Columns.Add("Stav", 170);
        _list.Columns.Add("Uložená cesta / soubor", 230);
        _list.Columns.Add("Kandidáti", 180);

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        body.ColumnStyles.Add(new(SizeType.Percent, 100));
        body.RowStyles.Add(new(SizeType.AutoSize));
        body.RowStyles.Add(new(SizeType.Percent, 68));
        body.RowStyles.Add(new(SizeType.AutoSize));
        body.RowStyles.Add(new(SizeType.Percent, 32));
        body.Controls.Add(_summary, 0, 0);
        body.Controls.Add(_list, 0, 1);
        body.Controls.Add(_candTitle, 0, 2);
        body.Controls.Add(_candidates, 0, 3);

        var actions = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right, WrapContents = false, Padding = new(0, 8, 0, 0) };
        actions.Controls.AddRange([_close, _apply, _relinkAll, _clearEmpty, _rescan]);
        _clearEmpty.Visible = _clearEmptyAsync != null;

        Row(body, fill: true);
        Row(actions);

        var t = look.Tokens;
        _summary.ForeColor = _candTitle.ForeColor = t.Text;
        look.Apply(_list);
        look.Apply(_candidates);
        body.BackColor = actions.BackColor = t.Canvas;
        foreach (var b in (FluentButton[])[_apply, _relinkAll, _clearEmpty, _rescan, _close]) look.Apply(b, t.Canvas);

        _list.SelectedIndexChanged += (_, _) => ShowCandidates();
        _candidates.SelectedIndexChanged += (_, _) => _apply.Enabled = SelectedSlot != null && _candidates.SelectedItem is string;
        _rescan.Click += (_, _) => _ = ScanAsync();
        _apply.Click += async (_, _) => await ApplySelectedAsync();
        _relinkAll.Click += async (_, _) => await RelinkAllAsync();
        _clearEmpty.Click += async (_, _) => await ClearEmptyAsync();

        Shown += (_, _) => _ = ScanAsync();
        Ready();
    }

    internal Concordance? LastConcordance => _concordance;
    internal MediaRelinkPlan? Plan => _plan;
    internal string Summary => _summary.Text;
    internal bool Working => _cts != null;
    private SlotResult? SelectedSlot => _list.SelectedIndices.Count == 1 ? _problems[_list.SelectedIndices[0]] : null;

    internal async Task ScanAsync()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        _summary.Text = "Kontroluji obrazovou složku a vazby katalogu…";
        _apply.Enabled = _rescan.Enabled = _relinkAll.Enabled = _clearEmpty.Enabled = false;
        _plan = null;
        _emptySlots = [];
        _list.Items.Clear();
        _candidates.Items.Clear();

        try
        {
            var open = _current() ?? throw new InvalidOperationException("Katalog není otevřený.");
            var (concordance, plan) = await Task.Run(() =>
            {
                var built = Concordance.Build(open.Catalog, DiskInventory.Scan(_mediaFolder, token), browser: null);
                return (built, MediaRelinkPlan.From(built));
            }, token);

            if (IsDisposed || token.IsCancellationRequested) return;
            (_concordance, _plan) = (concordance, plan);
            var fixes = plan.Fixes.ToDictionary(f => f.Slot);

            int present = concordance.Slots.Count(s => s.Disk == "present");
            int missing = concordance.Slots.Count(s => s.Disk == "absent");
            int invalid = concordance.Slots.Count(s => s.Disk == "invalid");
            int orphans = concordance.OrphanFiles.Count;
            _emptySlots = [.. concordance.Slots.Where(s => s.Slot.Path.Length == 0 && !s.Slot.Embedded && !s.Slot.IsMainDocumentMirror).Select(s => s.Slot)];

            var cs = CultureInfo.GetCultureInfo("cs-CZ");
            string emptyNote = _emptySlots.Length > 0 ? string.Create(cs, $" · Bez souboru (prázdné vazby): {_emptySlots.Length:N0}") : "";
            _summary.Text = string.Create(cs,
                $"V pořádku: {present:N0} · Chybějící: {missing:N0} · Neplatné cesty: {invalid:N0} · Nepřiřazené soubory ve složce: {orphans:N0}{emptyNote}") + Environment.NewLine +
                (plan.Broken == 0 ? "Žádnou vazbu není třeba opravovat." : string.Create(cs,
                $"Jednoznačně opravitelné: {plan.Fixes.Count:N0} · Nejednoznačné: {plan.Ambiguous:N0} · Shoda už použitá jinde: {plan.Taken:N0} · Bez shody: {plan.NotFound:N0}"));
            _relinkAll.Text = plan.Fixes.Count > 0 ? string.Create(cs, $"Opravit jednoznačné ({plan.Fixes.Count:N0})…") : "Opravit jednoznačné";
            _relinkAll.Width = Math.Max(LogicalToDeviceUnits(176), TextRenderer.MeasureText(_relinkAll.Text, _relinkAll.Font).Width + LogicalToDeviceUnits(28));
            _relinkAll.Enabled = plan.Fixes.Count > 0;
            _clearEmpty.Text = _emptySlots.Length > 0 ? string.Create(cs, $"Vyčistit prázdné vazby ({_emptySlots.Length:N0})…") : "Vyčistit prázdné vazby";
            _clearEmpty.Width = Math.Max(LogicalToDeviceUnits(182), TextRenderer.MeasureText(_clearEmpty.Text, _clearEmpty.Font).Width + LogicalToDeviceUnits(28));
            _clearEmpty.Enabled = _clearEmptyAsync != null && _emptySlots.Length > 0;

            _problems = [.. concordance.Slots.Where(s => s.Disk is "absent" or "invalid" || s.Flags.Contains("sharedPath") || (s.Slot.Path.Length == 0 && !s.Slot.Embedded && !s.Slot.IsMainDocumentMirror))];
            _list.BeginUpdate();
            foreach (var p in _problems)
            {
                var cands = CandidatesOf(p);
                var fix = fixes.GetValueOrDefault(p.Slot);
                bool isEmpty = p.Slot.Path.Length == 0 && !p.Slot.Embedded;
                string statusText = fix != null ? (fix.Match == RelinkMatch.Content ? "Oprava podle obsahu" : "Oprava podle názvu")
                    : isEmpty ? "Bez souboru (prázdná vazba)"
                    : p.Disk == "invalid" ? "Neplatná cesta"
                    : p.Disk == "absent" ? (cands.Length > 1 ? $"Nejednoznačné ({cands.Length})" : cands.Length == 1 ? "Nalezena 1 shoda" : "Chybí soubor")
                    : "Sdílený soubor";
                var lvi = new ListViewItem(p.Slot.RecordId);
                lvi.SubItems.Add(StableImageNaming.DescribeRole(p.Slot));
                lvi.SubItems.Add(statusText);
                lvi.SubItems.Add(p.Slot.Path.Length > 0 ? p.Slot.Path : p.Slot.FileName);
                lvi.SubItems.Add(fix != null ? "→ " + fix.NewPath : cands.Length > 0 ? string.Join(", ", cands.Take(2)) + (cands.Length > 2 ? $" (+{cands.Length - 2})" : "") : "—");
                _list.Items.Add(lvi);
            }
            _list.EndUpdate();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!IsDisposed) _summary.Text = "Kontrola se nezdařila: " + ex.Message;
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            if (!IsDisposed) _rescan.Enabled = true;
        }
    }

    private void ShowCandidates()
    {
        _candidates.Items.Clear();
        _apply.Enabled = false;
        if (SelectedSlot is not { } slot) return;
        foreach (string c in CandidatesOf(slot)) _candidates.Items.Add(c);
    }

    private async Task ApplySelectedAsync()
    {
        if (SelectedSlot is not { } slot || _candidates.SelectedItem is not string chosenRel) return;
        _apply.Enabled = _rescan.Enabled = false;
        bool ok = await _relinkAsync(slot.Slot.RecordId, slot.Slot.Role, chosenRel);
        if (ok && !IsDisposed) await ScanAsync();
        else if (!IsDisposed) _rescan.Enabled = true;
    }

    private async Task RelinkAllAsync()
    {
        if (_plan is not { Fixes.Count: > 0 } plan) return;
        var cs = CultureInfo.GetCultureInfo("cs-CZ");
        _apply.Enabled = _rescan.Enabled = _relinkAll.Enabled = false;
        int? done = await _relinkAllAsync(plan);
        if (IsDisposed) return;
        if (done != null) await ScanAsync();
        else { _rescan.Enabled = true; _relinkAll.Enabled = true; }
        if (done is { } count && !IsDisposed) _summary.Text = string.Create(cs, $"Opraveno vazeb: {count:N0}.") + Environment.NewLine + _summary.Text;
    }

    internal IReadOnlyList<MediaSlot> EmptySlots => _emptySlots;

    private async Task ClearEmptyAsync()
    {
        if (_clearEmptyAsync is not { } clear || _emptySlots.Length == 0) return;
        var cs = CultureInfo.GetCultureInfo("cs-CZ");
        _apply.Enabled = _rescan.Enabled = _relinkAll.Enabled = _clearEmpty.Enabled = false;
        int? done = await clear(_emptySlots);
        if (IsDisposed) return;
        if (done != null) await ScanAsync();
        else { _rescan.Enabled = true; _relinkAll.Enabled = _plan is { Fixes.Count: > 0 }; _clearEmpty.Enabled = _emptySlots.Length > 0; }
        if (done is { } count && !IsDisposed) _summary.Text = string.Create(cs, $"Vyčištěno prázdných vazeb: {count:N0}.") + Environment.NewLine + _summary.Text;
    }

    private static string[] CandidatesOf(SlotResult result) =>
        [.. result.Hints
            .Where(h => h.StartsWith("sameName:", StringComparison.Ordinal) || h.StartsWith("sameContent:", StringComparison.Ordinal))
            .Select(h => h[(h.IndexOf(':') + 1)..])
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    protected override void Dispose(bool disposing)
    {
        if (disposing && _cts != null) { _cts.Cancel(); _cts.Dispose(); _cts = null; }
        base.Dispose(disposing);
    }
}
