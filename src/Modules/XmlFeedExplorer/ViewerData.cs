using System.Text;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class ViewerSection
{
    private const int ColumnLimit = 24;

    private void ResetDocument()
    {
        _tree.Nodes.Clear();
        ResetStructureSearch();
        ResetXmlPage();
        _detail.Nodes.Clear();
        _detailValue.Clear();
        _detailPath.Clear();
        _stats.Clear();
        _children.Clear();
        _displayPaths.Clear();
        _aliases.Clear();
        _path.Clear();
        _ordinal.Clear();
        _ordinal.InvalidInput = false;
        _record = _selectedPath = null;
        _selectedRecord = null;
        _inspection = null;
        _firstRow = 1;
        _page = [];
        _cells = [];
        _columns = _availableFields = [];
        _table.RowCount = 0;
        _table.Columns.Clear();
        _candidates.Items.Clear();
        _xmlMode.SelectedIndex = 0;
        _xml.SetXml("");
        _xmlLabel.Text = "Otevřete dokument.";
        _pageLabel.Text = "";
        RenderDetail();
        RenderXml();
        RenderStatistics();
    }

    private void PresentDocument(ViewerDocument document)
    {
        foreach (var stats in document.Structure) _stats.Add(stats.Path.Canonical, stats);
        foreach (string uri in document.Structure.Select(stats => stats.Path.NamespaceUri)
            .Where(uri => uri.Length != 0 && uri != "http://www.w3.org/2000/xmlns/").Distinct(StringComparer.Ordinal))
            _aliases.Add(uri, "ns" + (_aliases.Count + 1));
        foreach (var group in document.Structure.GroupBy(stats => MappingRules.ParentPath(stats.Path)))
            _children.Add(group.Key, group.ToArray());
        foreach (var stats in document.Structure.OrderBy(stats => stats.Path.Canonical.Length))
            _displayPaths.Add(stats.Path.Canonical,
                _displayPaths.GetValueOrDefault(MappingRules.ParentPath(stats.Path), "") + "/" + ViewerPresentation.ExpandedName(stats.Path));
        _tree.BeginUpdate();
        FillStructure(_tree.Nodes, "", 0);
        var root = _children[""].First(item => item.Path.Kind == NodeKind.Element);
        RevealStructure(root);
        _tree.SelectedNode?.Expand();
        _tree.EndUpdate();
        _document.Text = ViewerPresentation.Short(_sourceName, 124) + $"  ·  {FeedText.Bytes(document.Profile.Bytes)}  ·  {document.Encoding}";
        var proposals = MappingRules.Propose(document.Structure).Where(proposal => _stats[proposal.Path].Maximum > 1).Take(24).ToArray();
        _candidates.Items.AddRange(proposals.Select(proposal =>
        {
            var stats = _stats[proposal.Path];
            return new Candidate(stats, $"{CompactPath(stats.Path)} · {stats.Occurrences:N0} výskytů · {proposal.Confidence:P0}");
        }).ToArray());
        if (proposals.Length != 0) SetRecord(_stats[proposals[0].Path]);
        else
        {
            _pageLabel.Text = "Nebyly nalezeny opakované záznamy. Element lze vybrat ze stromu.";
            _xmlMode.SelectedIndex = 1;
            RenderActive();
        }
    }

    private string FullPath(NodePath path) => _displayPaths.GetValueOrDefault(path.Canonical, ViewerPresentation.ExpandedName(path));

    private string CompactName(NodePath path)
    {
        if (!_aliases.TryGetValue(path.NamespaceUri, out var prefix)) return ViewerPresentation.Name(path);
        return (path.Kind == NodeKind.Attribute ? "@" : "") + prefix + ":" + path.LocalName;
    }

    private string CompactPath(NodePath path, string? relative = null)
    {
        var names = new Stack<string>();
        NodePath current = path;
        while (current.Canonical != relative)
        {
            names.Push(CompactName(current));
            if (!_stats.TryGetValue(MappingRules.ParentPath(current), out var parent)) break;
            current = parent.Path;
        }
        return names.Count == 0 ? "." : (relative is null ? "/" : "") + string.Join("/", names);
    }

    private TreeNode StructureNode(PathStatistics stats)
    {
        var node = new TreeNode(CompactName(stats.Path))
            { Tag = stats, ToolTipText = $"{ViewerPresentation.Kind(stats.Path.Kind)} · {stats.Occurrences:N0} výskytů · {FullPath(stats.Path)}" };
        if (_children.TryGetValue(stats.Path.Canonical, out var paths) && paths.Any(VisiblePath)) node.Nodes.Add("");
        return node;
    }

    private void ExpandStructure(TreeNode? node)
    {
        if (node?.Tag is not PathStatistics stats || node.Nodes.Count != 1 || node.Nodes[0].Tag is not null) return;
        node.Nodes.Clear();
        FillStructure(node.Nodes, stats.Path.Canonical, 0);
    }

    private void SelectPath(PathStatistics? stats)
    {
        _selectedPath = stats;
        _path.Text = stats is null ? "" : FullPath(stats.Path);
        ReadSample(stats);
        if (_tabs.SelectedIndex == 3) RenderStatistics();
    }

    private ContextMenuStrip MakeStructureMenu()
    {
        var menu = new ContextMenuStrip();
        var record = menu.Items.Add("Použít jako cestu k záznamům", null, (_, _) =>
        {
            if (_selectedPath is { Path.Kind: NodeKind.Element } stats)
            {
                _tabs.SelectedIndex = 0;
                SetRecord(stats);
            }
        });
        var preview = menu.Items.Add("Náhled prvního výskytu", null, (_, _) =>
        {
            if (_selectedPath is { } stats) Read(stats, 1, 1, 1, previewOnly: true);
        });
        menu.Items.Add("Kopírovat název", null, (_, _) => { if (_selectedPath is { } stats) Copy(CompactName(stats.Path)); });
        menu.Items.Add("Kopírovat úplnou cestu", null, (_, _) => Copy(_path.Text));
        var copySample = menu.Items.Add("Kopírovat ukázkovou hodnotu", null, (_, _) =>
        {
            if (_sampleCopy != null) Copy(_sampleCopy, allowEmpty: true);
        });
        menu.Opening += (_, e) =>
        {
            e.Cancel = _selectedPath is null;
            record.Enabled = _selectedPath?.Path.Kind == NodeKind.Element;
            preview.Enabled = _current is not null;
            copySample.Enabled = _sampleCopy != null;
        };
        return menu;
    }

    private void SetRecord(PathStatistics stats)
    {
        ResetXmlPage();
        _record = stats;
        _selectedRecord = null;
        _inspection = null;
        _firstRow = 1;
        _ordinal.InvalidInput = false;
        _ordinal.Text = "1";
        _page = [];
        _cells = [];
        _table.RowCount = 0;
        string key = stats.Path.Canonical;
        _settingPath = true;
        try
        {
            var choice = _candidates.Items.Cast<Candidate>().FirstOrDefault(candidate => candidate.Stats.Path.Canonical == key);
            if (choice is null)
            {
                choice = new(stats, $"{CompactPath(stats.Path)} · {stats.Occurrences:N0} výskytů · ruční výběr");
                _candidates.Items.Add(choice);
            }
            _candidates.SelectedItem = choice;
        }
        finally { _settingPath = false; }
        _availableFields = _current!.Structure.Where(item =>
            (item.Path.Canonical == key || item.Path.Canonical.StartsWith(key + "/", StringComparison.Ordinal)) &&
            (item.Path.Kind == NodeKind.Attribute || item.Path.Kind == NodeKind.Element && IsValue(item))).ToArray();
        SetColumns(_availableFields.Take(8).ToArray());
        ReadPage(1);
        RenderActive();

        bool IsValue(PathStatistics item) => !_children.TryGetValue(item.Path.Canonical, out var children) ||
            children.Any(child => child.Path.Kind is NodeKind.Text or NodeKind.CData) ||
            children.All(child => child.Path.Kind != NodeKind.Element);
    }

    private void SetColumns(PathStatistics[] columns)
    {
        int selectedRow = _table.CurrentCell?.RowIndex ?? -1;
        _presenting = true;
        try
        {
            _columns = columns;
            _table.RowCount = 0;
            _table.Columns.Clear();
            _table.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "#", Width = 70, Frozen = true, SortMode = DataGridViewColumnSortMode.NotSortable });
            foreach (var column in columns)
                _table.Columns.Add(new DataGridViewTextBoxColumn
                {
                    HeaderText = CompactPath(column.Path, _record!.Path.Canonical),
                    ToolTipText = FullPath(column.Path), Width = 148, SortMode = DataGridViewColumnSortMode.NotSortable
                });
            BuildCells();
            _table.RowCount = _page.Length;
            if (selectedRow >= 0 && selectedRow < _page.Length)
                _table.CurrentCell = _table[Math.Min(1, _table.Columns.Count - 1), selectedRow];
        }
        finally { _presenting = false; }
    }

    private void ChooseFields()
    {
        if (_record is null) return;
        using var dialog = ExplorerUi.Dialog(this, "Sloupce tabulky XML", new(660, 505));
        dialog.Name = "ViewerColumnPicker";
        var items = new CheckedListBox { CheckOnClick = true, Dock = DockStyle.Fill, Name = "ViewerColumnList" };
        var selected = _columns.ToHashSet();
        foreach (var field in _availableFields) items.Items.Add(CompactPath(field.Path, _record.Path.Canonical), selected.Contains(field));
        var hint = ExplorerUi.Label($"Zobrazit lze nejvýše {ColumnLimit} strukturálních polí.");
        var buttons = ExplorerUi.Actions();
        var apply = ExplorerUi.Button("Použít", "ViewerApplyColumns", 86, primary: true);
        var close = ExplorerUi.Button("Zrušit", "ViewerCloseColumns", 86);
        apply.DialogResult = DialogResult.OK;
        close.DialogResult = DialogResult.Cancel;
        buttons.Controls.AddRange([apply, close]);
        items.ItemCheck += (_, e) =>
        {
            if (e.NewValue == CheckState.Checked && items.CheckedItems.Count >= ColumnLimit) e.NewValue = e.CurrentValue;
        };
        dialog.Controls.Add(ExplorerUi.Rows((hint, false), (items, true), (buttons, false)));
        dialog.AcceptButton = apply;
        dialog.CancelButton = close;
        ExplorerUi.Theme(dialog, _dark);
        if (dialog.ShowDialog(this) == DialogResult.OK && !_stopping)
            SetColumns(items.CheckedIndices.Cast<int>().Select(index => _availableFields[index]).ToArray());
    }

    private void ReadPage(long first, long? target = null)
    {
        if (_record is { } record && first <= record.Occurrences)
            Read(record, first, RowsPerPage, target ?? first, previewOnly: false);
    }

    private void GoToRecord(long ordinal)
    {
        long row = ordinal - _firstRow;
        if (row < 0 || row >= _page.Length)
        {
            ReadPage((ordinal - 1) / RowsPerPage * RowsPerPage + 1, ordinal);
            return;
        }
        _presenting = true;
        try { _table.CurrentCell = _table[Math.Min(1, _table.Columns.Count - 1), (int)row]; }
        finally { _presenting = false; }
        ShowRecord((int)row);
    }

    private void ShowRecord(int row)
    {
        ResetXmlPage();
        if (_readCancel is { } old)
        {
            _pageVersion++;
            _readCancel = null;
            old.Cancel();
            if (_current is { } document) ShowPageStatus(document, _page);
        }
        _inspection = _page[row];
        _selectedRecord = _inspection.Ordinal;
        _ordinal.InvalidInput = false;
        _ordinal.Text = _inspection.Ordinal.ToString();
        EnableNavigation();
        RenderActive();
    }

    private void ShowPageStatus(ViewerDocument document, ViewerFragment[] fragments) =>
        _status.Text = fragments.Any(fragment => fragment.Limited)
            ? "Některé hodnoty nebo záznamy přesahují velikost výřezu. Omezení je uvedeno v detailu."
            : $"Analýza dokončena · {FeedText.Bytes(document.Profile.Bytes)} · {document.Duration.TotalSeconds:N1} s";

    private void Read(PathStatistics path, long first, int count, long target, bool previewOnly)
    {
        if (_stopping || _current is not { } document) return;
        _readCancel?.Cancel();
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _readCancel = cancellation;
        long version = ++_pageVersion, generation = _generation;
        _status.Text = previewOnly ? "Načítám výřez uzlu…" : "Načítám stránku záznamů…";
        EnableNavigation();
        _reading = ReadAfter(_reading);

        async Task ReadAfter(Task previous)
        {
            bool Current() => !_stopping && !IsDisposed && generation == _generation && version == _pageVersion;
            try
            {
                await previous;
                var token = cancellation.Token;
                var result = await Task.Run(() => document.ReadPage(path.Path.Canonical, first, count, token), token);
                if (!Current() || token.IsCancellationRequested || (previewOnly && _selectedPath?.Path != path.Path)) return;
                if (previewOnly)
                {
                    _inspection = result.FirstOrDefault();
                    _tabs.SelectedIndex = 1;
                }
                else
                {
                    _page = result;
                    _firstRow = first;
                    BuildCells();
                    _presenting = true;
                    try
                    {
                        _table.RowCount = result.Length;
                        _inspection = null;
                        _selectedRecord = null;
                        if (result.Length > 0)
                        {
                            int row = (int)Math.Clamp(target - first, 0, result.Length - 1);
                            _table.CurrentCell = _table[Math.Min(1, _table.Columns.Count - 1), row];
                            _inspection = result[row];
                            _selectedRecord = _inspection.Ordinal;
                            _ordinal.Text = _inspection.Ordinal.ToString();
                        }
                        _table.Invalidate();
                    }
                    finally { _presenting = false; }
                    _pageLabel.Text = $"{first:N0}–{first + result.Length - 1:N0} z {path.Occurrences:N0}";
                }
                ShowPageStatus(document, result);
                RenderActive();
            }
            catch (OperationCanceledException) { if (Current()) _status.Text = "Načítání bylo zrušeno."; }
            catch (Exception error) { if (Current()) _status.Text = ViewerError(error); }
            finally
            {
                if (ReferenceEquals(_readCancel, cancellation)) _readCancel = null;
                cancellation.Dispose();
                if (Current()) EnableNavigation();
            }
        }
    }

    private void BuildCells()
    {
        var fields = _columns.Select(field => field.Path.Canonical).ToHashSet(StringComparer.Ordinal);
        _cells = _page.Select(fragment => ViewerPresentation.Values(fragment, fields)).ToArray();
    }

    private string Cell(int row, int col, bool compact)
    {
        if (col == 0) return _page[row].Ordinal.ToString();
        string path = _columns[col - 1].Path.Canonical;
        _cells[row].TryGetValue(path, out var cell);
        int count = cell?.Values.Count ?? 0;
        bool mayHaveMore = _page[row].BoundaryLimited && CouldHaveMore(path, count);
        if (cell is null)
            return mayHaveMore ? ViewerPresentation.UnknownMark : compact ? "—" : "[Chybí]";

        string warning = (cell.Truncated ? ViewerPresentation.TruncatedMark : "") +
            (mayHaveMore ? ViewerPresentation.PartialListMark : cell.BoundaryLimited ? ViewerPresentation.PartialMark : "");
        if (!compact) return warning + string.Join("\n", cell.Values);
        string first = cell.Values[0].Length == 0 && !cell.BoundaryLimited ? "(prázdné)" : ViewerPresentation.Short(cell.Values[0], 100);
        return warning + first + (count == 1 && !mayHaveMore ? "" : $"  [{(mayHaveMore ? "≥" : "")}{count}×]");
    }

    private bool CouldHaveMore(string path, int count)
    {
        // Structural maxima are upper bounds even when several ancestors can repeat.
        long maximum = 1;
        while (path != _record!.Path.Canonical)
        {
            var item = _stats[path];
            maximum = Math.Min(count + 1L, maximum * item.Maximum);
            path = MappingRules.ParentPath(item.Path);
        }
        return maximum > count;
    }

    private void CopyCells()
    {
        var selection = _table.SelectedCells.Cast<DataGridViewCell>().Where(cell => cell.RowIndex < _page.Length).ToArray();
        if (selection.Length == 0) return;
        if (selection.Length == 1) { Copy(Cell(selection[0].RowIndex, selection[0].ColumnIndex, compact: false), allowEmpty: true); return; }
        var rows = selection.Select(cell => cell.RowIndex).Distinct().Order().ToArray();
        var columns = selection.Select(cell => cell.ColumnIndex).Distinct().OrderBy(col => _table.Columns[col].DisplayIndex).ToArray();
        var chosen = selection.Select(cell => (cell.RowIndex, cell.ColumnIndex)).ToHashSet();
        Copy(string.Join("\r\n", rows.Select(row => string.Join('\t', columns.Select(column =>
            chosen.Contains((row, column)) ? Excel(Cell(row, column, compact: false)) : "")))));

        static string Excel(string value)
        {
            if (value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@') value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }

    private void Copy(string text, bool allowEmpty = false)
    {
        if (text.Length == 0 && !allowEmpty) return;
        try
        {
            if (text.Length == 0) Clipboard.Clear();
            else Clipboard.SetText(text);
        }
        catch (System.Runtime.InteropServices.ExternalException) { _status.Text = "Schránka je právě nedostupná."; }
    }

    private void RenderActive()
    {
        switch (_tabs.SelectedIndex)
        {
            case 1: RenderDetail(); break;
            case 2: RenderXml(); break;
            case 3: RenderStatistics(); break;
        }
    }

    private void RenderDetail()
    {
        _detail.BeginUpdate();
        _detail.Nodes.Clear();
        _detailValue.Clear();
        _detailPath.Clear();
        _detailLabel.Text = "Vyberte řádek nebo otevřete náhled uzlu ze stromu.";
        if (_inspection is { Values.Count: > 0 } fragment)
        {
            var path = fragment.Values[0].Path;
            _detailLabel.Text = $"Výskyt {fragment.Ordinal:N0} · {ViewerPresentation.Short(CompactPath(path), 94)}" +
                (fragment.BoundaryLimited ? " · omezený výřez, může chybět část obsahu" :
                    fragment.Limited ? " · obsahuje zkrácené hodnoty" : "");
            _detailLabel.AccessibleDescription = FullPath(path);
            var nodes = new List<TreeNode>(fragment.Values.Count);
            foreach (var value in fragment.Values)
            {
                string summary = value.Text is null ? "" : "  " + ViewerPresentation.Short(value.Text.Replace("\r", "␍").Replace("\n", "↵"), 84);
                string warning = ViewerPresentation.Completeness(value);
                var node = new TreeNode(warning + CompactName(value.Path) + summary) { Tag = value };
                if (value.Parent < 0) _detail.Nodes.Add(node);
                else nodes[value.Parent].Nodes.Add(node);
                nodes.Add(node);
            }
            _detail.Nodes[0].Expand();
            foreach (TreeNode child in _detail.Nodes[0].Nodes)
                if (child.Nodes.Count <= 8) child.Expand();
            _detail.SelectedNode = _detail.Nodes[0];
        }
        _detail.EndUpdate();
    }

    private void RenderXml()
    {
        _xmlPrevious.Enabled = _xmlNext.Enabled = false;
        _xmlCount.Enabled = _record is not null && _xmlMode.SelectedIndex == 0;
        if (_tabs.SelectedIndex != 2) { _xmlCancel?.Cancel(); return; }
        if (_current is null)
        {
            _xmlLabel.Text = "Otevřete dokument.";
            _xml.SetXml("");
            return;
        }
        if (_xmlMode.SelectedIndex == 1)
        {
            _xmlCancel?.Cancel();
            _xmlRequest = null;
            _xmlLabel.Text = _current.SourceLimited ? "Původní zdrojový text · omezený začátek souboru (48 KiB)" : "Původní zdrojový text · celý dokument";
            _xml.SetXml(_current.SourcePrefix, _current.SourceLimited ? "Omezený začátek původního dokumentu" : null);
            return;
        }
        if (_record is {} record && (_inspection == null || _inspection.Values.Count == 0 ||
            _inspection.Values[0].Path.Canonical == record.Path.Canonical || _xmlCount.SelectedIndex > 0))
        {
            long first = _xmlFirst ??= _selectedRecord ?? 1;
            RenderXmlPage(_current, record, first, _xmlCount.SelectedItem is int size ? size : 1);
            return;
        }
        if (_inspection is not { Values.Count: > 0 } fragment)
        {
            _xmlLabel.Text = "Vyberte řádek nebo otevřete náhled uzlu.";
            _xml.SetXml("");
            return;
        }
        _xmlCancel?.Cancel();
        _xmlRequest = null;
        try
        {
            _xmlLabel.Text = (fragment.Values[0].Path.Kind == NodeKind.Element ? "Rekonstruovaný XML výřez" : "Text vybraného uzlu") +
                $" · výskyt {fragment.Ordinal:N0}" + (fragment.Limited ? " · zkráceno" : "");
            _xml.SetXml(ViewerPresentation.Reconstruct(fragment), fragment.Limited ? "Omezený výřez" : null);
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or System.Xml.XmlException)
        {
            _xmlLabel.Text = "Tento omezený výřez nelze znovu sestavit. Text je dostupný v detailu.";
            _xml.SetXml("");
        }
    }

    private void RenderStatistics()
    {
        if (_current is not { } document)
        {
            _statistics.SetRows([new(Guid.Empty, "Dokument", "Stav", "Statistiky budou dostupné po dokončení analýzy.")]);
            return;
        }
        var elements = document.Structure.Where(stats => stats.Path.Kind == NodeKind.Element).ToArray();
        var root = _children[""].Single(stats => stats.Path.Kind == NodeKind.Element);
        int depth = elements.Max(stats =>
        {
            int count = 1;
            while (_stats.TryGetValue(MappingRules.ParentPath(stats.Path), out var parent)) { count++; stats = parent; }
            return count;
        });
        var rows = new List<Statistic>();
        string group = "Dokument";
        void Line(string label, string value) => rows.Add(new(Guid.NewGuid(), group, label, value));
        Line("Zdroj", _sourceName);
        Line("Velikost", $"{FeedText.Bytes(document.Profile.Bytes)}  ({document.Profile.Bytes:N0} B)");
        Line("Kódování", document.Encoding);
        Line("Kořen", FullPath(root.Path));
        Line("Elementy", $"{elements.Sum(stats => stats.Occurrences):N0}");
        Line("Atributy", $"{document.Structure.Where(stats => stats.Path.Kind == NodeKind.Attribute).Sum(stats => stats.Occurrences):N0}");
        Line("Strukturální cesty", $"{document.Structure.Count:N0}");
        Line("Maximální hloubka", $"{depth:N0}");
        Line("Záznamy", _record is null ? "cesta nevybrána" : $"{_record.Occurrences:N0} · {CompactPath(_record.Path)}");
        Line("Analýza", $"Dokončena za {document.Duration.TotalSeconds:N1} s");
        Line("Navigační cache", FeedText.Bytes(document.CacheBytes));
        if (_selectedPath is { } current)
        {
            group = "Vybraný uzel";
            Line(ViewerPresentation.Kind(current.Path.Kind), FullPath(current.Path));
            Line("Výskyty", $"{current.Occurrences:N0} · {current.Minimum:N0}–{current.Maximum:N0} na rodiče");
            Line("Přítomnost", $"U {current.ParentsContaining:N0} z {current.ParentCount:N0} rodičů");
        }
        group = "Jmenné prostory";
        foreach (var pair in _aliases.Take(40)) Line(pair.Value, pair.Key);
        if (_aliases.Count > 40) Line("Zobrazeno", $"40 z {_aliases.Count:N0} jmenných prostorů");
        group = "Časté cesty";
        foreach (var path in document.Structure.Where(VisiblePath).OrderByDescending(stats => stats.Occurrences).Take(18))
            Line(CompactPath(path.Path), $"{path.Occurrences:N0} výskytů");
        _statistics.SetRows(rows.ToArray());
    }
}
