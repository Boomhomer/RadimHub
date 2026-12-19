using System.Globalization;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// Native media diagnostics and manual relinking dialog (AR-06A-07).
/// Reuses <see cref="DiskInventory"/> and <see cref="Concordance"/> from AR-03.
/// Never auto-selects among multiple matches; every link change requires explicit user choice and confirmation.
/// </summary>
internal sealed class MediaDiagnosticsDialog : ArchivistDialog
{
    private readonly OpenCatalog _open;
    private readonly string _mediaFolder;
    private readonly Func<string, string, string, Task<bool>> _relinkAsync;
    private readonly Label _summary = new() { Name = "ArchivistDiagSummary", AutoSize = true, UseMnemonic = false, Margin = new(0, 0, 0, 8) };
    private readonly ListView _list = new() { Name = "ArchivistDiagList", View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false, Dock = DockStyle.Fill };
    private readonly ListBox _candidates = new() { Name = "ArchivistDiagCandidates", Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Label _candTitle = new() { Text = "Navržené shody (vyberte ručně):", AutoSize = true, UseMnemonic = false, Margin = new(0, 8, 0, 4) };
    private readonly FluentButton _apply = new() { Name = "ArchivistDiagApply", Text = "Přiřadit vybraný soubor", Size = new(186, 34), Primary = true, Enabled = false };
    private readonly FluentButton _rescan = new() { Name = "ArchivistDiagRescan", Text = "Zkontrolovat znovu", Size = new(156, 34) };
    private readonly FluentButton _close = new() { Name = "ArchivistDiagClose", Text = "Zavřít", Size = new(86, 34), DialogResult = DialogResult.OK };
    private Concordance? _concordance;
    private SlotResult[] _problems = [];
    private CancellationTokenSource? _cts;

    public MediaDiagnosticsDialog(DialogTheme look, OpenCatalog open, string mediaFolder, Func<string, string, string, Task<bool>> relinkAsync)
        : base("ArchivistMediaDiagnostics", "Diagnostika a párování obrázků", look, new(860, 560), sizable: true)
    {
        _open = open;
        _mediaFolder = mediaFolder;
        _relinkAsync = relinkAsync;

        _list.Columns.Add("Záznam", 90);
        _list.Columns.Add("Strana / součást", 130);
        _list.Columns.Add("Stav", 140);
        _list.Columns.Add("Uložená cesta / soubor", 240);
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
        actions.Controls.AddRange([_close, _apply, _rescan]);

        Row(body, fill: true);
        Row(actions);

        var t = look.Tokens;
        _summary.ForeColor = _candTitle.ForeColor = t.Text;
        _list.BackColor = _candidates.BackColor = t.Raised;
        _list.ForeColor = _candidates.ForeColor = t.Text;
        body.BackColor = actions.BackColor = t.Canvas;
        foreach (var b in (FluentButton[])[_apply, _rescan, _close]) look.Apply(b, t.Canvas);

        _list.SelectedIndexChanged += (_, _) => ShowCandidates();
        _candidates.SelectedIndexChanged += (_, _) => _apply.Enabled = SelectedSlot != null && _candidates.SelectedItem is string;
        _rescan.Click += (_, _) => _ = ScanAsync();
        _apply.Click += async (_, _) => await ApplySelectedAsync();

        Shown += (_, _) => _ = ScanAsync();
        Ready();
    }

    internal Concordance? LastConcordance => _concordance;
    internal bool Working => _cts != null;
    private SlotResult? SelectedSlot => _list.SelectedIndices.Count == 1 ? _problems[_list.SelectedIndices[0]] : null;

    internal async Task ScanAsync()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        _summary.Text = "Kontroluji obrazovou složku a vazby katalogu…";
        _apply.Enabled = _rescan.Enabled = false;
        _list.Items.Clear();
        _candidates.Items.Clear();

        try
        {
            var concordance = await Task.Run(() =>
            {
                var disk = DiskInventory.Scan(_mediaFolder, token);
                return Concordance.Build(_open.Catalog, disk, browser: null);
            }, token);

            if (IsDisposed || token.IsCancellationRequested) return;
            _concordance = concordance;

            int present = concordance.Slots.Count(s => s.Disk == "present");
            int missing = concordance.Slots.Count(s => s.Disk == "absent");
            int invalid = concordance.Slots.Count(s => s.Disk == "invalid");
            int ambiguous = concordance.Slots.Count(s => s.Disk != "present" && CandidatesOf(s).Length > 1);
            int orphans = concordance.OrphanFiles.Count;

            _summary.Text = string.Create(CultureInfo.GetCultureInfo("cs-CZ"),
                $"V pořádku: {present:N0} · Chybějící: {missing:N0} · Nejednoznačné shody: {ambiguous:N0} · Neplatné cesty: {invalid:N0} · Nepřiřazené soubory ve složce: {orphans:N0}");

            _problems = [.. concordance.Slots.Where(s => s.Disk is "absent" or "invalid" || s.Flags.Contains("sharedPath"))];
            _list.BeginUpdate();
            foreach (var p in _problems)
            {
                var cands = CandidatesOf(p);
                string statusText = p.Disk == "invalid" ? "Neplatná cesta"
                    : p.Disk == "absent" ? (cands.Length > 1 ? $"Nejednoznačné ({cands.Length})" : cands.Length == 1 ? "Nalezena 1 shoda" : "Chybí soubor")
                    : "Sdílený soubor";
                var lvi = new ListViewItem(p.Slot.RecordId);
                lvi.SubItems.Add(StableImageNaming.DescribeRole(p.Slot));
                lvi.SubItems.Add(statusText);
                lvi.SubItems.Add(p.Slot.Path.Length > 0 ? p.Slot.Path : p.Slot.FileName);
                lvi.SubItems.Add(cands.Length > 0 ? string.Join(", ", cands.Take(2)) + (cands.Length > 2 ? $" (+{cands.Length - 2})" : "") : "—");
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
