using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class ViewerSection
{
    private const int ChildrenPerPage = 128, SearchResultLimit = 64;
    private readonly FluentTextBox _structureSearch = ExplorerUi.TextBox("ViewerStructureSearch", maxLength: 256);
    private readonly FluentComboBox _structureMatches = ViewerChoice("ViewerStructureMatches", "Výsledky hledání struktury");
    private readonly FluentTextBox _sample = ExplorerUi.TextBox("ViewerStructureSample");
    private readonly FluentCheckBox _hideText = new() { Name = "ViewerHideText", AutoSize = true, Text = "Skrýt text()" };
    private Task _sampleReading = Task.CompletedTask;
    private CancellationTokenSource? _sampleCancel;
    private string? _sampleCopy;
    private sealed record MoreNodes(string Parent, int Offset);
    private sealed record StructureMatch(PathStatistics? Stats, string Caption)
    {
        public override string ToString() => Caption;
    }

    private Control ConfigureStructure()
    {
        _tree.DrawMode = TreeViewDrawMode.OwnerDrawText;
        _tree.ShowLines = false;
        _tree.DrawNode += DrawStructureNode;
        _tree.DpiChangedAfterParent += (_, _) => SetTreeMetrics();
        SetTreeMetrics();
        _tree.NodeMouseDoubleClick += (_, e) => ShowMore(e.Node);
        _tree.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && _tree.SelectedNode?.Tag is MoreNodes)
            {
                e.SuppressKeyPress = true;
                ShowMore(_tree.SelectedNode);
            }
        };
        _structureSearch.AccessibleName = "Hledat název nebo úplnou cestu ve struktuře";
        _structureSearch.PlaceholderText = "Hledat ve struktuře";
        _structureSearch.Dock = DockStyle.Fill;
        _structureMatches.Visible = false;
        _structureSearch.TextChanged += (_, _) => FindStructure();
        _structureSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (_structureMatches.Items.Count > 1 && _structureMatches.Items[1] is StructureMatch { Stats: {} stats })
                RevealStructure(stats);
        };
        _structureMatches.SelectionChangeCommitted += (_, _) =>
        {
            if (_structureMatches.SelectedItem is StructureMatch { Stats: {} stats }) RevealStructure(stats);
        };
        var actions = ExplorerUi.Actions();
        actions.Controls.Add(_hideText);
        var expand = ExplorerUi.Button("Rozbalit uzel", "ViewerExpandBranch", 105);
        var collapse = ExplorerUi.Button("Sbalit vše", "ViewerCollapseTree", 88);
        actions.Controls.AddRange([expand, collapse]);
        _hideText.CheckedChanged += (_, _) => RebuildStructure();
        expand.Click += (_, _) =>
        {
            if (_tree.SelectedNode?.Tag is MoreNodes) ShowMore(_tree.SelectedNode);
            else _tree.SelectedNode?.Expand();
        };
        collapse.Click += (_, _) => _tree.CollapseAll();
        _sample.ReadOnly = true;
        _sample.Dock = DockStyle.Fill;
        _sample.AccessibleName = "Ukázková hodnota prvního výskytu uzlu";
        _sample.PlaceholderText = "Ukázka prvního výskytu";
        return ExplorerUi.Rows((_structureSearch, false), (_structureMatches, false), (actions, false),
            (_tree, true), (_path, false), (ExplorerUi.Label("Ukázka prvního výskytu"), false), (_sample, false));
    }

    private void SetTreeMetrics()
    {
        _tree.ItemHeight = LogicalToDeviceUnits(25);
        _tree.Indent = LogicalToDeviceUnits(17);
    }

    private bool VisiblePath(PathStatistics stats) => stats.Path.Kind != NodeKind.Whitespace &&
        (!_hideText.Checked || stats.Path.Kind != NodeKind.Text);

    private void FillStructure(TreeNodeCollection nodes, string parent, int offset)
    {
        if (!_children.TryGetValue(parent, out var children)) return;
        var present = nodes.Cast<TreeNode>().Select(node => (node.Tag as PathStatistics)?.Path.Canonical).ToHashSet(StringComparer.Ordinal);
        int added = 0;
        while (offset < children.Length && added < ChildrenPerPage)
        {
            var item = children[offset++];
            if (!VisiblePath(item) || !present.Add(item.Path.Canonical)) continue;
            nodes.Add(StructureNode(item));
            added++;
        }
        if (offset < children.Length)
            nodes.Add(new TreeNode("Další uzly…") { Tag = new MoreNodes(parent, offset), ToolTipText = "Načíst další část této větve (Enter nebo dvojklik)" });
    }

    private void ShowMore(TreeNode? node)
    {
        if (node?.Tag is not MoreNodes more) return;
        var list = node.Parent?.Nodes ?? _tree.Nodes;
        int previous = node.Index;
        _tree.BeginUpdate();
        try
        {
            node.Remove();
            FillStructure(list, more.Parent, more.Offset);
            if (previous < list.Count) _tree.SelectedNode = list[previous];
        }
        finally { _tree.EndUpdate(); }
    }

    private void RebuildStructure()
    {
        var selected = _selectedPath;
        _tree.BeginUpdate();
        try
        {
            _tree.Nodes.Clear();
            FillStructure(_tree.Nodes, "", 0);
            if (selected is {} candidate)
            {
                if (VisiblePath(candidate)) RevealStructure(candidate);
                else if (_stats.TryGetValue(MappingRules.ParentPath(candidate.Path), out var parent)) RevealStructure(parent);
            }
            FindStructure();
        }
        finally { _tree.EndUpdate(); }
    }

    private void ResetStructureSearch()
    {
        _structureSearch.Clear();
        _structureMatches.Items.Clear();
        _structureMatches.Visible = false;
        ReadSample(null);
    }

    private void FindStructure()
    {
        string query = _structureSearch.Text.Trim();
        _structureMatches.Items.Clear();
        _structureMatches.Visible = query.Length != 0 && _current != null;
        if (!_structureMatches.Visible) return;
        var matches = _stats.Values.Where(item => VisiblePath(item) &&
            (CompactName(item.Path).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                FullPath(item.Path).Contains(query, StringComparison.OrdinalIgnoreCase))).Take(SearchResultLimit + 1).ToArray();
        _structureMatches.Items.Add(new StructureMatch(null, matches.Length == 0 ? "Žádné cesty" :
            matches.Length > SearchResultLimit ? "Prvních 64 cest · upřesněte dotaz" : $"{matches.Length} cest · vyberte výsledek"));
        _structureMatches.Items.AddRange(matches.Take(SearchResultLimit).Select(item =>
            new StructureMatch(item, ViewerPresentation.Short(FullPath(item.Path), 240))).ToArray());
        _structureMatches.SelectedIndex = 0;
    }

    private void RevealStructure(PathStatistics stats)
    {
        var ancestors = new Stack<PathStatistics>();
        for (var item = stats; ; )
        {
            ancestors.Push(item);
            if (!_stats.TryGetValue(MappingRules.ParentPath(item.Path), out var parent)) break;
            item = parent;
        }
        TreeNodeCollection nodes = _tree.Nodes;
        TreeNode? current = null;
        while (ancestors.TryPop(out var part))
        {
            // Search can jump straight to a path without expanding unrelated siblings.
            current = nodes.Cast<TreeNode>().FirstOrDefault(node =>
                node.Tag is PathStatistics match && match.Path.Canonical == part.Path.Canonical);
            if (current == null)
            {
                if (nodes.Count == 1 && nodes[0].Tag == null)
                {
                    nodes.Clear();
                    nodes.Add(new TreeNode("Další uzly…") { Tag = new MoreNodes(MappingRules.ParentPath(part.Path), 0) });
                }
                current = StructureNode(part);
                nodes.Insert(Math.Max(0, nodes.Count - (nodes.Count > 0 && nodes[^1].Tag is MoreNodes ? 1 : 0)), current);
            }
            nodes = current.Nodes;
        }
        if (current == null) return;
        _tree.SelectedNode = current;
        current.EnsureVisible();
    }

    private void DrawStructureNode(object? sender, DrawTreeNodeEventArgs e)
    {
        if (e.Node == null || SystemInformation.HighContrast) { e.DrawDefault = true; return; }
        var palette = ControlTokens.For(_dark);
        int right = _tree.ClientSize.Width - LogicalToDeviceUnits(8);
        var row = new Rectangle(e.Bounds.X, e.Bounds.Y, Math.Max(0, right - e.Bounds.X), _tree.ItemHeight);
        if (row.Width == 0) return;
        bool selected = (e.State & TreeNodeStates.Selected) != 0;
        using var fill = new SolidBrush(selected ? palette.Raised : palette.Panel);
        e.Graphics.FillRectangle(fill, row);
        var stats = e.Node.Tag as PathStatistics;
        string glyph = stats?.Path.Kind switch
        {
            NodeKind.Element when stats.Maximum > 1 => "▤",
            NodeKind.Element => "◇", NodeKind.Attribute => "@", NodeKind.Namespace => "↳",
            NodeKind.Text or NodeKind.CData => "·", _ => "○"
        };
        int marker = LogicalToDeviceUnits(21), countWidth = stats == null || row.Width < 105 ? 0 : LogicalToDeviceUnits(66);
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(e.Graphics, glyph, _tree.Font, new Rectangle(row.X, row.Y, marker, row.Height),
            ModuleIdentity.For(XmlFeedExplorerModule.Id).AccentFor(_dark), flags);
        TextRenderer.DrawText(e.Graphics, e.Node.Text, _tree.Font, new Rectangle(row.X + marker, row.Y,
            Math.Max(0, row.Width - marker - countWidth), row.Height), palette.Text, flags);
        if (countWidth > 0 && stats != null)
            TextRenderer.DrawText(e.Graphics, stats.Occurrences.ToString("N0"), _tree.Font,
                new Rectangle(right-countWidth, row.Y, countWidth, row.Height), palette.Muted, flags | TextFormatFlags.Right);
        if (selected && _tree.Focused) ControlPaint.DrawFocusRectangle(e.Graphics, row);
    }

    private void ReadSample(PathStatistics? stats)
    {
        _sampleCancel?.Cancel();
        _sampleCopy = null;
        _sample.Clear();
        if (_current is not {} document || stats == null) return;
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _sampleCancel = cancellation;
        _sample.Text = "Načítám ukázku…";
        _sampleReading = Read(_sampleReading);
        EnableNavigation();

        async Task Read(Task previous)
        {
            bool Current() => !_stopping && !IsDisposed && _current == document && ReferenceEquals(_sampleCancel, cancellation);
            try
            {
                await previous;
                var token = cancellation.Token;
                var sample = await Task.Run(() =>
                {
                    var fragment = document.ReadPage(stats.Path.Canonical, 1, 1, token).FirstOrDefault();
                    if (fragment?.Values is not { Count: > 0 } values) return ((string?)null, false);
                    if (stats.Path.Kind != NodeKind.Element) return (values[0].Text, fragment.Limited);
                    var cell = ViewerPresentation.Values(fragment, new HashSet<string>(StringComparer.Ordinal) { stats.Path.Canonical })
                        .GetValueOrDefault(stats.Path.Canonical);
                    return (cell?.Values.FirstOrDefault(), fragment.Limited || cell?.Truncated == true);
                }, token);
                if (!Current() || token.IsCancellationRequested) return;
                if (sample.Item1 is not string value) { _sample.Text = "Ukázková hodnota není dostupná."; return; }
                _sampleCopy = (sample.Item2 || value.Length > 240 ? ViewerPresentation.TruncatedMark : "") +
                    ViewerPresentation.Short(value, 240);
                _sample.Text = _sampleCopy.Replace("\r", "␍").Replace("\n", "↵");
            }
            catch (OperationCanceledException) { if (Current()) _sample.Text = "Načtení ukázky zrušeno."; }
            catch (Exception) { if (Current()) _sample.Text = "Ukázková hodnota není dostupná."; }
            finally
            {
                if (ReferenceEquals(_sampleCancel, cancellation)) _sampleCancel = null;
                cancellation.Dispose();
                if (!_stopping && !IsDisposed) EnableNavigation();
            }
        }
    }
}
