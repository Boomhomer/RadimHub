using System.Diagnostics;
using RadimHub.ArchiveProcessing;
using RadimHub.Controls;
using RadimHub.Modules.ArchiveTool.Data;

namespace RadimHub.Modules.ArchiveTool.UI;

internal sealed partial class ArchiveToolWorkspace
{
    private readonly List<string> _verifyInputs = [];
    private readonly ListView _verifyList = new() { Name = "SingularityVerifyList", Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, AllowDrop = true };
    private readonly FluentButton _verAdd = new() { Name = "SingularityVerAdd", Text = "Přidat archivy…", Size = new(132, 32) };
    private readonly FluentButton _verRemove = new() { Name = "SingularityVerRemove", Text = "Odebrat", Size = new(86, 32) };
    private readonly FluentButton _verClear = new() { Name = "SingularityVerClear", Text = "Vyčistit", Size = new(84, 32) };
    private readonly FluentButton _verifyRun = new() { Name = "SingularityVerifyRun", Text = "Ověřit integritu", Primary = true, Size = new(144, 34), Enabled = false };
    private readonly TextBox _verifyReport = new() { Name = "SingularityVerifyReport", Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.FixedSingle };
    private readonly Label _verifyNote = new()
    {
        Text = "Ověření kontroluje strukturu ZIP/ZIP64, rozbalené délky a CRC32 všech položek bez zápisu na disk. CRC32 není kryptografická autenticita ani striktní bitová validace read-ahead okna Deflate (.NET 10).",
        AutoSize = false, Height = 44, UseMnemonic = false, Dock = DockStyle.Bottom, Padding = new(0, 6, 0, 0)
    };

    private void BuildVerifyPage()
    {
        _verifyList.Columns.Add("Archiv", 220);
        _verifyList.Columns.Add("Velikost", 100);
        _verifyList.Columns.Add("Cesta", 360);
        _verifyList.Columns.Add("Stav", 160);

        var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new(0, 0, 0, 6) };
        tools.Controls.AddRange([_verAdd, _verRemove, _verClear, _verifyRun]);

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        split.RowStyles.Add(new(SizeType.Percent, 55));
        split.RowStyles.Add(new(SizeType.Percent, 45));
        split.Controls.Add(_verifyList, 0, 0);
        split.Controls.Add(_verifyReport, 0, 1);

        _verifyPage.Controls.Add(split);
        _verifyPage.Controls.Add(tools);
        _verifyPage.Controls.Add(_verifyNote);

        _verAdd.Click += (_, _) => AddVerifyDialog();
        _verRemove.Click += (_, _) =>
        {
            foreach (int idx in _verifyList.SelectedIndices.Cast<int>().OrderByDescending(i => i))
                if (idx >= 0 && idx < _verifyInputs.Count) _verifyInputs.RemoveAt(idx);
            RefreshVerifyUi();
        };
        _verClear.Click += (_, _) => { _verifyInputs.Clear(); RefreshVerifyUi(); };
        _verifyRun.Click += (_, _) => _ = RunVerifyAsync();

        _verifyList.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        _verifyList.DragDrop += (_, e) =>
        {
            var (accepted, rejected) = ArchiveNaming.FilterDrop(e.Data);
            AddVerifyInputs(accepted.Where(File.Exists));
            if (rejected.Count > 0) _verifyReport.Text = "Odmítnuté položky:\r\n" + string.Join("\r\n", rejected);
        };

        RefreshVerifyUi();
    }

    internal void AddVerifyInputs(IEnumerable<string> paths)
    {
        foreach (string p in paths)
        {
            string full = Path.GetFullPath(p);
            if (!_verifyInputs.Any(x => x.Equals(full, StringComparison.OrdinalIgnoreCase)))
                _verifyInputs.Add(full);
        }
        RefreshVerifyUi();
    }

    private void AddVerifyDialog()
    {
        using var dlg = new OpenFileDialog { Title = "Vybrat ZIP archivy k ověření", Filter = "ZIP archivy (*.zip)|*.zip|Všechny soubory (*.*)|*.*", Multiselect = true, CheckFileExists = true };
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) AddVerifyInputs(dlg.FileNames);
    }

    private void RefreshVerifyUi()
    {
        _verifyList.BeginUpdate();
        try
        {
            _verifyList.Items.Clear();
            foreach (string p in _verifyInputs)
            {
                bool exists = File.Exists(p);
                _verifyList.Items.Add(new ListViewItem([
                    Path.GetFileName(p),
                    exists ? ArchiveNaming.FormatBytes(new FileInfo(p).Length) : "—",
                    p,
                    exists ? "Čeká na ověření" : "Chybí"
                ]));
            }
        }
        finally { _verifyList.EndUpdate(); }
        UpdateActionButtons();
    }

    internal async Task<List<(string Archive, bool Ok, string Summary)>> RunVerifyAsync()
    {
        var results = new List<(string Archive, bool Ok, string Summary)>();
        if (_running || _verifyInputs.Count == 0) return results;
        var targets = _verifyInputs.ToArray();

        var ran = await RunJobAsync("Ověření integrity ZIP", 0, (ct, report) =>
        {
            var list = new List<(string Archive, bool Ok, string Summary)>();
            for (int i = 0; i < targets.Length; i++)
            {
                string arch = targets[i];
                if (ct.IsCancellationRequested)
                {
                    list.Add((arch, false, "Zrušeno uživatelem."));
                    continue;
                }
                var sw = Stopwatch.StartNew();
                try
                {
                    PrepareDelayHook?.Invoke(arch, ct);
                    ct.ThrowIfCancellationRequested();
                    using var session = ZipSession.Open(arch, token: ct);
                    var v = session.Verify(u => report(u.Phase, u.Bytes, u.Entries, $"Archiv {i + 1}/{targets.Length}"), ct);
                    list.Add((arch, true, $"OK · {v.Entries:N0} položek · {ArchiveNaming.FormatBytes(v.Bytes)} · {sw.Elapsed.TotalSeconds:0.##} s (CRC32 a délky ověřeny)"));
                }
                catch (ArchiveError ex)
                {
                    list.Add((arch, false, $"ODMÍTNUTO ({ArchiveNaming.ProblemLabel(ex.Reason)}): {ex.Message}"));
                }
                catch (OperationCanceledException)
                {
                    list.Add((arch, false, "Zrušeno uživatelem."));
                }
                catch (Exception ex)
                {
                    list.Add((arch, false, $"CHYBA I/O: {ex.Message}"));
                }
            }
            return list;
        }, ClassifyVerifyResults);

        if (ran != null) results.AddRange(ran);
        var sb = new System.Text.StringBuilder();
        int ok = results.Count(r => r.Ok);
        sb.AppendLine($"Ověřeno bez chyby: {ok} z {results.Count}");
        for (int i = 0; i < results.Count; i++)
        {
            var (arch, isOk, summary) = results[i];
            sb.AppendLine($"  • {Path.GetFileName(arch)}: {summary}");
            if (i < _verifyList.Items.Count) _verifyList.Items[i].SubItems[3].Text = isOk ? "Ověřeno (OK)" : "Selhalo";
        }
        _verifyReport.Text = sb.ToString();
        _jobStatus.Text = $"Ověření dokončeno: {ok}/{results.Count} v pořádku.";
        return results;
    }

    private void ThemeVerifyPage()
    {
        _verifyPage.BackColor = _tokens.Canvas;
        _verifyList.BackColor = _tokens.Raised; _verifyList.ForeColor = _tokens.Text;
        _verifyReport.BackColor = _tokens.Raised; _verifyReport.ForeColor = _tokens.Text;
        _verifyNote.ForeColor = _tokens.Muted;
        foreach (var b in (FluentButton[])[_verAdd, _verRemove, _verClear, _verifyRun])
            b.ApplyTheme(_tokens, _accent);
    }
}
