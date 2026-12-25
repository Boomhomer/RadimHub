using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed class XmlTreePane : UserControl
{
    private const int ChildrenPerPage = 128, SearchResultLimit = 64;
    private readonly TreeView _tree;
    private readonly FluentTextBox _structureSearch;
    private readonly FluentComboBox _structureMatches;
    private readonly FluentComboBox _mode;
    private readonly FluentTextBox _ordinal;
    private readonly FluentCheckBox _hideText;
    private readonly FluentCheckBox? _hideMapped;
    private readonly Panel _viewport;
    private readonly Control _sampleTools;
    private readonly Control? _structureSample;
    private readonly Label _sampleStatus = ExplorerUi.Label("");
    private readonly FluentTextBox _path;
    private readonly Func<NodePath,string> CompactName;
    private readonly Func<NodePath,string> FullPath;
    private readonly Dictionary<string, PathStatistics[]> _children = new(StringComparer.Ordinal);
    private IReadOnlyDictionary<string, PathStatistics> _stats = new Dictionary<string,PathStatistics>();
    private Func<string,long,CancellationToken,Task<ViewerFragment?>>? _read;
    private PathStatistics? _scope, _defaultScope;
    private ViewerFragment? _fragment;
    private CancellationTokenSource? _cancel;
    private Task _reading = Task.CompletedTask;
    private long _position = 1;
    private bool _dark, _restoring, _stopping;
    private readonly CancellationToken _lifetime;
    private sealed record MoreNodes(string Parent, int Offset);
    private sealed record StructureMatch(PathStatistics? Stats, string Caption)
    {
        public override string ToString() => Caption;
    }
    private sealed record SampleNode(int Index, ViewerValue Node, string? Value, bool Limited);
    private SampleNode[] _samples = [];
    private Dictionary<int, SampleNode[]> _sampleChildren = new();
    private IReadOnlyDictionary<string, List<string>> _mappedSources = new Dictionary<string, List<string>>();
    private readonly HashSet<string> _structureContext = new(StringComparer.Ordinal);
    private bool[] _sampleContext = [];

    public TreeView Tree => _tree;
    public Panel Viewport => _viewport;
    public FluentTextBox Search => _structureSearch;
    public PathStatistics? SelectedPath => StructuralPath(_tree.SelectedNode);
    public PathStatistics? StructuralPath(TreeNode? node) => node?.Tag switch
    {
        PathStatistics path => path,
        SampleNode sample => _stats.GetValueOrDefault(sample.Node.Path.Canonical),
        _ => null
    };
    public bool SampleMode => _mode.SelectedIndex == 1;
    public bool CanHideMapped => _hideMapped != null;
    public bool HideMapped => _hideMapped?.Checked == true;
    public bool Busy => _cancel is not null;
    public Task Pending => _reading;
    public event EventHandler? SelectionChanged, ModeChanged, BusyChanged;
    public event EventHandler? HideMappedChanged;

    public XmlTreePane(string prefix, string treeName, Func<NodePath,string> name, Func<NodePath,string> path,
        FluentTextBox selectedPath, Control? structureSample, CancellationToken lifetime, bool mapping = false, params Control[] tools)
    {
        Name = prefix + "TreePane";
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        _lifetime = lifetime;
        CompactName = name;
        FullPath = path;
        _path = selectedPath;
        _structureSample = structureSample;
        _tree = new() { Dock = DockStyle.Fill, Name = treeName, AccessibleName = "Strom XML",
            HideSelection = false, ShowNodeToolTips = true };
        _viewport = new() { Dock = DockStyle.Fill, Margin = _tree.Margin };
        _viewport.Controls.Add(_tree);
        _structureSearch = ExplorerUi.TextBox(prefix + "StructureSearch", maxLength: 256);
        _structureMatches = ExplorerUi.Choice(prefix + "StructureMatches", "Výsledky hledání");
        _ordinal = ExplorerUi.TextBox(prefix + "SampleOrdinal", "1", maxLength: 15);
        _ordinal.Dock = DockStyle.Fill;
        _ordinal.AccessibleName = "Pořadí výskytu ve vybrané větvi";
        _hideText = new() { Name = prefix + "HideText", AutoSize = true, Text = "Skrýt text()" };
        _mode = ExplorerUi.Choice(prefix + "TreeMode", "Režim XML stromu");
        _mode.Dock = DockStyle.None;
        _mode.Width = 173;
        _mode.Items.AddRange(["Struktura", "Ukázková data"]);
        _mode.SelectedIndex = 0;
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
            if (_structureMatches.Items.Count > 1) Reveal(_structureMatches.Items[1]);
        };
        _structureMatches.SelectionChangeCommitted += (_, _) =>
        {
            Reveal(_structureMatches.SelectedItem);
        };
        var actions = ExplorerUi.Actions();
        actions.Controls.Add(_mode);
        if (mapping)
        {
            _hideMapped = new() { Name = prefix + "HideMapped", AutoSize = true, Text = "Skrýt namapované",
                AccessibleDescription = "Ponechá větve s dosud nenamapovanými elementy nebo atributy." };
            actions.Controls.Add(_hideMapped);
            _hideMapped.CheckedChanged += (_, _) =>
            {
                UpdateStructureContext();
                RebuildStructure();
                HideMappedChanged?.Invoke(this, EventArgs.Empty);
            };
        }
        else actions.Controls.Add(_hideText);
        _hideText.CheckedChanged += (_, _) => RebuildStructure();
        if (structureSample != null)
        {
            var expand = ExplorerUi.Button("Rozbalit uzel", prefix + "ExpandBranch", 105);
            var collapse = ExplorerUi.Button("Sbalit vše", prefix + "CollapseTree", 88);
            expand.Click += (_, _) => ExpandSelection();
            collapse.Click += (_, _) => _tree.CollapseAll();
            actions.Controls.AddRange([expand,collapse]);
        }
        actions.Controls.AddRange(tools);

        _tree.BeforeExpand += (_, e) => ExpandNode(e.Node);
        _tree.AfterSelect += (_, _) => PresentSelection();
        _tree.NodeMouseClick += (_, e) => { if (e.Button == MouseButtons.Right) _tree.SelectedNode = e.Node; };
        _tree.KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.C && _path.Text.Length != 0)
            {
                e.SuppressKeyPress = true;
                Copy(_path.Text);
            }
        };
        _tree.ContextMenuStrip = new ContextMenuStrip();
        Disposed += (_, _) => _tree.ContextMenuStrip?.Dispose();
        _tree.ContextMenuStrip.Items.Add("Rozbalit uzel", null, (_, _) => ExpandSelection());
        _tree.ContextMenuStrip.Items.Add("Sbalit vše", null, (_, _) => _tree.CollapseAll());
        if (mapping)
        {
            var hideText = new ToolStripMenuItem("Skrýt text()") { CheckOnClick = true };
            hideText.CheckedChanged += (_, _) => _hideText.Checked = hideText.Checked;
            _tree.ContextMenuStrip.Items.Add(hideText);
            Disposed += (_, _) => _hideText.Dispose();
        }
        var explore = _tree.ContextMenuStrip.Items.Add("Prozkoumat výskyty této větve", null, (_, _) =>
        {
            _scope = SelectedPath;
            _position = 1;
            _mode.SelectedIndex = 1;
        });
        var back = _tree.ContextMenuStrip.Items.Add("Ukázka záznamové cesty", null, (_, _) =>
        {
            _scope = _defaultScope;
            _position = 1;
            RequestSample();
        });
        var copyName = _tree.ContextMenuStrip.Items.Add("Kopírovat název", null, (_, _) =>
        {
            if (SelectedNodePath() is { } node) Copy(CompactName(node));
        });
        var copyPath = _tree.ContextMenuStrip.Items.Add("Kopírovat úplnou cestu", null, (_, _) => Copy(_path.Text));
        var copyValue = _tree.ContextMenuStrip.Items.Add("Kopírovat hodnotu", null, (_, _) =>
        {
            if (_tree.SelectedNode?.Tag is SampleNode { Value: string value } sample)
                Copy((sample.Node.BoundaryLimited ? ViewerPresentation.PartialMark : "") +
                    (sample.Limited ? ViewerPresentation.TruncatedMark : "") + value);
        });
        _tree.ContextMenuStrip.Opening += (_, _) =>
        {
            explore.Enabled = !SampleMode && SelectedPath != null && _read != null;
            back.Visible = SampleMode && _defaultScope != null && _scope != _defaultScope;
            copyName.Enabled = copyPath.Enabled = SelectedNodePath() != null;
            copyValue.Visible = SampleMode;
            copyValue.Enabled = _tree.SelectedNode?.Tag is SampleNode { Value: not null };
        };

        var occurrence = new TableLayoutPanel { ColumnCount = 5, AutoSize = true, Dock = DockStyle.Top, Margin = Padding.Empty };
        occurrence.ColumnStyles.Add(new(SizeType.AutoSize));
        occurrence.ColumnStyles.Add(new(SizeType.Absolute,78));
        occurrence.ColumnStyles.Add(new(SizeType.AutoSize));
        occurrence.ColumnStyles.Add(new(SizeType.AutoSize));
        occurrence.ColumnStyles.Add(new(SizeType.Percent,100));
        var previous = ExplorerUi.Button("‹", prefix + "SamplePrevious", 34);
        previous.AccessibleName = "Předchozí výskyt";
        var next = ExplorerUi.Button("›", prefix + "SampleNext", 34);
        next.AccessibleName = "Následující výskyt";
        occurrence.Controls.Add(ExplorerUi.Label("Výskyt"), 0, 0);
        occurrence.Controls.Add(_ordinal, 1, 0);
        occurrence.Controls.Add(previous, 2, 0);
        occurrence.Controls.Add(next, 3, 0);
        occurrence.Controls.Add(_sampleStatus,4,0);
        _sampleTools = occurrence;
        _sampleTools.Visible = false;
        _sampleStatus.AutoEllipsis = true;
        _sampleStatus.Name = prefix + "SampleStatus";
        _sampleStatus.AutoSize = false;
        _sampleStatus.Dock = DockStyle.Fill;
        _sampleStatus.TextAlign = ContentAlignment.MiddleLeft;
        previous.Click += (_, _) => MoveSample(_position - 1);
        next.Click += (_, _) => MoveSample(_position + 1);
        _ordinal.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (long.TryParse(_ordinal.Text, out long index)) MoveSample(index);
            else _ordinal.InvalidInput = true;
        };
        BusyChanged += (_, _) =>
        {
            previous.Enabled = _position > 1;
            next.Enabled = _scope != null && _position < _scope.Occurrences;
        };
        _mode.SelectedIndexChanged += (_, _) =>
        {
            _sampleTools.Visible = SampleMode;
            if (_structureSample != null) _structureSample.Visible = !SampleMode;
            _structureSearch.Clear();
            if (SampleMode) RequestSample();
            else
            {
                _cancel?.Cancel();
                RebuildStructure();
            }
            if (!_restoring) ModeChanged?.Invoke(this, EventArgs.Empty);
        };
        _path.ReadOnly = true;
        _path.Dock = DockStyle.Top;
        _path.AccessibleName = "Úplná cesta vybraného uzlu";
        List<(Control, bool)> rows = mapping ? [(MappingSearchBar(actions), false)] :
            [(actions, false), (_structureSearch, false)];
        rows.AddRange([(_structureMatches, false), (_sampleTools, false), (_viewport, true), (_path, false)]);
        if (_structureSample != null) rows.Add((_structureSample, false));
        Controls.Add(ExplorerUi.Rows(rows.ToArray()));
    }

    private Control MappingSearchBar(FlowLayoutPanel actions)
    {
        var tools = actions.Controls.Cast<Control>().ToArray();
        _structureSearch.Dock = DockStyle.None;
        actions.Controls.Add(_structureSearch);
        actions.ClientSizeChanged += (_, _) => Fit();
        DpiChangedAfterParent += (_, _) => Fit();
        return actions;

        void Fit()
        {
            int width = actions.ClientSize.Width - actions.Padding.Horizontal - _structureSearch.Margin.Horizontal;
            int available = width - tools.Sum(c => (c.AutoSize ? c.GetPreferredSize(Size.Empty).Width : c.Width)
                + c.Margin.Horizontal);
            _structureSearch.Width = Math.Max(0, available >= LogicalToDeviceUnits(130) ? available : width);
        }
    }

    public void SetMode(bool sampleMode)
    {
        _restoring = true;
        try { _mode.SelectedIndex = sampleMode ? 1 : 0; }
        finally { _restoring = false; }
    }

    public void SetHideMapped(bool hide)
    {
        if (_hideMapped != null) _hideMapped.Checked = hide;
    }

    public void SetMappedSources(IReadOnlyDictionary<string, List<string>> sources)
    {
        bool pathsChanged = sources.Count != _mappedSources.Count || sources.Keys.Any(path => !_mappedSources.ContainsKey(path));
        if (!pathsChanged && sources.All(pair => pair.Value.SequenceEqual(_mappedSources[pair.Key]))) return;
        _mappedSources = sources;
        if (HideMapped && pathsChanged)
        {
            UpdateStructureContext();
            RebuildStructure();
        }
        else
        {
            RefreshTooltips(_tree.Nodes);
            _tree.Invalidate();
        }
    }

    public void SetDocument(IReadOnlyDictionary<string, PathStatistics> paths,
        Func<string,long,CancellationToken,Task<ViewerFragment?>>? read, PathStatistics? record = null)
    {
        _cancel?.Cancel();
        _stats = paths;
        _read = read;
        _children.Clear();
        foreach (var group in paths.Values.GroupBy(item => MappingRules.ParentPath(item.Path)))
            _children.Add(group.Key, group.ToArray());
        UpdateStructureContext();
        _scope = _defaultScope = record ?? RootPath();
        _position = 1;
        _tree.SelectedNode = null;
        _tree.Nodes.Clear();
        _structureSearch.Clear();
        _fragment = null;
        ClearSample();
        if (SampleMode) RequestSample();
        else
        {
            RebuildStructure();
            if (CanHideMapped && record!=null) OpenRecord(record);
        }
        PresentSelection();
    }

    public void SetRecord(PathStatistics? record)
    {
        record ??= RootPath();
        if (_defaultScope == record) return;
        _defaultScope = _scope = record;
        _position = 1;
        if (SampleMode) RequestSample();
        else if (CanHideMapped && record!=null) OpenRecord(record);
    }

    private void OpenRecord(PathStatistics record)
    {
        if (!VisiblePath(record) || FindStructureNode(record,expandAncestors:true) is not { } node) return;
        node.Expand();
        _tree.SelectedNode=node;
        node.EnsureVisible();
        _tree.TopNode=node;
    }

    private PathStatistics? RootPath() => _children.GetValueOrDefault("")?.FirstOrDefault(p => p.Path.Kind == NodeKind.Element);

    public void Cancel() => _cancel?.Cancel();

    public async Task StopAsync()
    {
        _stopping = true;
        Cancel();
        await _reading;
    }

    public void UseTheme(bool dark)
    {
        _dark = dark;
        var colors = ControlTokens.For(dark);
        _tree.BackColor = colors.Panel;
        _tree.ForeColor = colors.Text;
        _tree.Invalidate();
    }

    private void MoveSample(long position)
    {
        if (_scope == null || position < 1 || position > _scope.Occurrences)
        {
            _ordinal.InvalidInput = true;
            return;
        }
        _position = position;
        RequestSample();
    }

    private void ExpandSelection()
    {
        if (_tree.SelectedNode?.Tag is MoreNodes) ShowMore(_tree.SelectedNode);
        else _tree.SelectedNode?.Expand();
    }

    private void RequestSample()
    {
        _cancel?.Cancel();
        _fragment = null;
        ClearSample();
        _tree.Nodes.Clear();
        PresentSelection();
        _ordinal.InvalidInput = false;
        _ordinal.Text = _position.ToString();
        if (_stopping || _scope is not { } scope || _read is not { } read)
        {
            _sampleStatus.Text = "Ukázka zatím není dostupná.";
            BusyChanged?.Invoke(this, EventArgs.Empty);
            return;
        }
        long position = _position;
        var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _cancel = request;
        _sampleStatus.Text = "Načítám ukázková data…";
        _reading = Load(_reading);
        BusyChanged?.Invoke(this, EventArgs.Empty);

        async Task Load(Task previous)
        {
            bool Current() => !_stopping && !IsDisposed && SampleMode && ReferenceEquals(request, _cancel);
            try
            {
                await previous;
                request.Token.ThrowIfCancellationRequested();
                var result = await read(scope.Path.Canonical, position, request.Token);
                if (!Current()) return;
                request.Token.ThrowIfCancellationRequested();
                _fragment = result;
                if (result != null)
                {
                    PrepareSample(result);
                    RenderSample();
                }
                _sampleStatus.Text = result == null ? "Výskyt chybí nebo jeho data nejsou dostupná." :
                    (result.Limited ? "Omezená ukázka · " : "") +
                    $"{position:N0} / {scope.Occurrences:N0} · {CompactName(scope.Path)}";
                _sampleStatus.AccessibleDescription = _sampleStatus.Text;
            }
            catch (OperationCanceledException) { if (Current() && ReferenceEquals(scope, _scope)) _sampleStatus.Text = "Načtení ukázky zrušeno."; }
            catch (Exception error) { if (Current()) _sampleStatus.Text = "Ukázka nedostupná · " + FeedText.Error(error); }
            finally
            {
                if (ReferenceEquals(request, _cancel)) _cancel = null;
                request.Dispose();
                if (!_stopping && !IsDisposed) BusyChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private void ClearSample()
    {
        _samples = [];
        _sampleChildren.Clear();
    }

    private void PrepareSample(ViewerFragment fragment)
    {
        var directText = new Dictionary<int, System.Text.StringBuilder>();
        var limited = new HashSet<int>();
        _samples = new SampleNode[fragment.Values.Count];
        for (int i = 0; i < _samples.Length; i++)
        {
            var value = fragment.Values[i];
            if (value.Parent < 0 || value.Path.Kind is not (NodeKind.Text or NodeKind.CData or NodeKind.Whitespace)) continue;
            if (!directText.TryGetValue(value.Parent, out var text))
                directText.Add(value.Parent, text = new());
            text.Append(value.Text);
            if (value.Limited) limited.Add(value.Parent);
        }
        for (int i = 0; i < _samples.Length; i++)
        {
            var value = fragment.Values[i];
            string? text = value.Text;
            if (value.Path.Kind == NodeKind.Element)
                text = directText.GetValueOrDefault(i)?.ToString() ?? (value.BoundaryLimited ? null : "");
            _samples[i] = new(i, value, text, value.Limited || limited.Contains(i));
        }
        _sampleChildren = _samples.GroupBy(s => s.Node.Parent).ToDictionary(g => g.Key, g => g.ToArray());
    }

    private bool VisibleSample(SampleNode node)
    {
        if (!VisibleKind(node.Node.Path.Kind)) return false;
        if (!HideMapped) return true;
        if (HiddenSample(node)) return false;
        return Assignable(node.Node.Path) || node.Node.Parent < 0 || !HiddenSample(_samples[node.Node.Parent]);
    }

    private bool HiddenSample(SampleNode node) =>
        _mappedSources.ContainsKey(node.Node.Path.Canonical) && !_sampleContext[node.Index];

    private TreeNode MakeSampleNode(SampleNode sample)
    {
        string? value = sample.Value;
        bool container = sample.Node.Path.Kind == NodeKind.Element &&
            _sampleChildren.GetValueOrDefault(sample.Index)?.Any(s => s.Node.Path.Kind == NodeKind.Element) == true;
        string caption = sample.Node.BoundaryLimited ? ViewerPresentation.PartialMark : "";
        if (sample.Limited || value is { Length: > 160 }) caption += ViewerPresentation.TruncatedMark;
        if (value == null) caption += "[Nedostupná hodnota]";
        else if (value.Length > 0) caption += ViewerPresentation.Short(value, 160).Replace("\r", "␍").Replace("\n", "↵");
        else if (!container) caption += "[Prázdná hodnota]";
        var node = new TreeNode(CompactName(sample.Node.Path) + (caption.Length > 0 ? "  ·  " + caption : ""))
        {
            Tag = sample, ToolTipText = NodeTooltip(sample.Node.Path,
                CanHideMapped ? _stats.GetValueOrDefault(sample.Node.Path.Canonical) : null)
        };
        if (_sampleChildren.GetValueOrDefault(sample.Index)?.Any(VisibleSample) == true) node.Nodes.Add("");
        return node;
    }

    private void RenderSample()
    {
        int? selected = (_tree.SelectedNode?.Tag as SampleNode)?.Index;
        var expanded = ExpandedNodes(_tree.Nodes).Select(n => n.Tag).OfType<SampleNode>().Select(n => n.Index).ToArray();
        _sampleContext = HideMapped ? new bool[_samples.Length] : [];
        for (int i = _sampleContext.Length - 1; i >= 0; i--)
        {
            var value = _samples[i].Node;
            _sampleContext[i] |= value.BoundaryLimited || IsUnmappedAssignable(value.Path);
            if (value.Parent >= 0 && _sampleContext[i]) _sampleContext[value.Parent] = true;
        }
        _tree.BeginUpdate();
        try
        {
            _tree.Nodes.Clear();
            if (_sampleChildren.TryGetValue(-1, out var roots))
                foreach (var root in roots.Where(VisibleSample)) _tree.Nodes.Add(MakeSampleNode(root));
            if (_tree.Nodes.Count > 0)
            {
                _tree.Nodes[0].Expand();
                foreach (int index in expanded)
                    if (index < _samples.Length && VisibleSample(_samples[index])) FindSampleNode(index)?.Expand();
                while (selected is int index && index < _samples.Length && !VisibleSample(_samples[index]))
                {
                    int parent = _samples[index].Node.Parent;
                    selected = parent >= 0 ? parent : null;
                }
                _tree.SelectedNode = selected is int at && at < _samples.Length ? FindSampleNode(at) ?? _tree.Nodes[0] : _tree.Nodes[0];
            }
            FindStructure();
            PresentSelection();
        }
        finally { _tree.EndUpdate(); }
    }

    private NodePath? SelectedNodePath() => NodePathOf(_tree.SelectedNode);

    private static NodePath? NodePathOf(TreeNode? node) => node?.Tag switch
    {
        PathStatistics stats => stats.Path, SampleNode sample => sample.Node.Path, _ => null
    };

    private void PresentSelection()
    {
        _path.Text = SelectedNodePath() is { } path ? FullPath(path) : "";
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ExpandNode(TreeNode? node)
    {
        if (node == null || node.Nodes.Count != 1 || node.Nodes[0].Tag != null) return;
        node.Nodes.Clear();
        if (node.Tag is PathStatistics stats) FillStructure(node.Nodes, stats.Path.Canonical, 0);
        else if (node.Tag is SampleNode sample && _sampleChildren.TryGetValue(sample.Index, out var children))
            foreach (var child in children.Where(VisibleSample)) node.Nodes.Add(MakeSampleNode(child));
    }

    private TreeNode StructureNode(PathStatistics stats)
    {
        var node = new TreeNode(CompactName(stats.Path))
        {
            Tag = stats,
            ToolTipText = NodeTooltip(stats.Path, stats)
        };
        if (_children.TryGetValue(stats.Path.Canonical, out var paths) && paths.Any(VisiblePath)) node.Nodes.Add("");
        return node;
    }

    private string NodeTooltip(NodePath path, PathStatistics? stats)
    {
        string title = stats == null ? FullPath(path) :
            $"{ViewerPresentation.Kind(path.Kind)} · {stats.Occurrences:N0} výskytů · " +
            $"{stats.Minimum}–{stats.Maximum} na rodiče · {FullPath(path)}";
        return _mappedSources.TryGetValue(path.Canonical, out var targets)
            ? title + "\nPřiřazeno k · " + string.Join(" · ", targets) : title;
    }

    private void RefreshTooltips(TreeNodeCollection nodes)
    {
        foreach (TreeNode node in nodes)
        {
            if (NodePathOf(node) is { } path)
                node.ToolTipText = NodeTooltip(path, _stats.GetValueOrDefault(path.Canonical));
            RefreshTooltips(node.Nodes);
        }
    }

    private static bool Assignable(NodePath path) => path.Kind is NodeKind.Element or NodeKind.Attribute;

    private bool IsUnmappedAssignable(NodePath path) =>
        Assignable(path) && !_mappedSources.ContainsKey(path.Canonical);

    private void UpdateStructureContext()
    {
        _structureContext.Clear();
        if (!HideMapped || _mappedSources.Count == 0) return;
        foreach (var item in _stats.Values)
        {
            if (!IsUnmappedAssignable(item.Path)) continue;
            string parent = MappingRules.ParentPath(item.Path);
            while (_stats.TryGetValue(parent, out var ancestor) && _structureContext.Add(parent))
                parent = MappingRules.ParentPath(ancestor.Path);
        }
    }

    private static void Copy(string value)
    {
        try
        {
            if (value.Length == 0) Clipboard.Clear();
            else Clipboard.SetText(value);
        }
        catch (System.Runtime.InteropServices.ExternalException) { }
    }
    private void SetTreeMetrics()
    {
        _tree.ItemHeight = LogicalToDeviceUnits(25);
        _tree.Indent = LogicalToDeviceUnits(17);
    }

    private bool VisibleKind(NodeKind kind) => kind != NodeKind.Whitespace && (!_hideText.Checked || kind != NodeKind.Text);

    public bool VisiblePath(PathStatistics stats)
    {
        var path = stats.Path;
        if (!VisibleKind(path.Kind)) return false;
        if (!HideMapped) return true;
        return !HiddenPath(path.Canonical) && (Assignable(path) || !HiddenPath(MappingRules.ParentPath(path)));
    }

    private bool HiddenPath(string path) => _mappedSources.ContainsKey(path) && !_structureContext.Contains(path);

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
        if (SampleMode) { RenderSample(); return; }
        var selected = SelectedPath;
        var expanded = ExpandedNodes(_tree.Nodes).Select(node => node.Tag).OfType<PathStatistics>().ToArray();
        _tree.BeginUpdate();
        try
        {
            _tree.Nodes.Clear();
            FillStructure(_tree.Nodes, "", 0);
            foreach (var path in expanded.Where(VisiblePath)) FindStructureNode(path)?.Expand();
            while (selected != null && !VisiblePath(selected))
                selected = _stats.GetValueOrDefault(MappingRules.ParentPath(selected.Path));
            if (selected != null) RevealStructure(selected);
            FindStructure();
            PresentSelection();
        }
        finally { _tree.EndUpdate(); }
    }

    private void FindStructure()
    {
        string query = _structureSearch.Text.Trim();
        _structureMatches.Items.Clear();
        _structureMatches.Visible = query.Length != 0 && _stats.Count > 0;
        if (!_structureMatches.Visible) return;
        if (SampleMode)
        {
            var found = _samples.Where(item => VisibleSample(item) &&
                (Matches(CompactName(item.Node.Path), query) || Matches(FullPath(item.Node.Path), query) ||
                    Matches(item.Value ?? "", query))).Take(SearchResultLimit + 1).ToArray();
            _structureMatches.Items.Add(found.Length == 0 ? (_fragment == null
                ? (Busy ? "Načítám ukázková data…" : "Ukázka není dostupná.")
                : _fragment.Limited ? "V dostupném výřezu bez shody" : "Ve výskytu chybí hledaný uzel nebo hodnota") :
                found.Length > SearchResultLimit ? "Prvních 64 výsledků · upřesněte dotaz" : $"{found.Length} výsledků");
            _structureMatches.Items.AddRange(found.Take(SearchResultLimit).Select(item =>
                new SampleMatch(item, MakeSampleNode(item).Text)).ToArray());
            _structureMatches.SelectedIndex = 0;
            return;
        }
        var matches = _stats.Values.Where(item => VisiblePath(item) &&
            (CompactName(item.Path).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                FullPath(item.Path).Contains(query, StringComparison.OrdinalIgnoreCase))).Take(SearchResultLimit + 1).ToArray();
        _structureMatches.Items.Add(new StructureMatch(null, matches.Length == 0 ? "Žádné cesty" :
            matches.Length > SearchResultLimit ? "Prvních 64 cest · upřesněte dotaz" : $"{matches.Length} cest · vyberte výsledek"));
        _structureMatches.Items.AddRange(matches.Take(SearchResultLimit).Select(item =>
            new StructureMatch(item, ViewerPresentation.Short(FullPath(item.Path), 240))).ToArray());
        _structureMatches.SelectedIndex = 0;
    }

    public void RevealStructure(PathStatistics stats)
    {
        if (!VisiblePath(stats) || FindStructureNode(stats) is not { } node) return;
        _tree.SelectedNode = node;
        node.EnsureVisible();
    }

    private TreeNode? FindStructureNode(PathStatistics stats,bool expandAncestors=false)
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
            if (expandAncestors && ancestors.Count>0) current.Expand();
            nodes = current.Nodes;
        }
        return current;
    }

    private static IEnumerable<TreeNode> ExpandedNodes(TreeNodeCollection nodes)
    {
        foreach (TreeNode node in nodes)
        {
            if (!node.IsExpanded || node.Tag is not (PathStatistics or SampleNode)) continue;
            yield return node;
            foreach (var child in ExpandedNodes(node.Nodes)) yield return child;
        }
    }

    private void DrawStructureNode(object? sender, DrawTreeNodeEventArgs e)
    {
        bool mapped = NodePathOf(e.Node) is { } path && _mappedSources.ContainsKey(path.Canonical);
        bool highContrast = SystemInformation.HighContrast;
        if (e.Node == null || highContrast && !mapped) { e.DrawDefault = true; return; }
        var palette = ControlTokens.For(_dark);
        int right = _tree.ClientSize.Width - LogicalToDeviceUnits(8);
        var row = new Rectangle(e.Bounds.X, e.Bounds.Y, Math.Max(0, right - e.Bounds.X), _tree.ItemHeight);
        if (row.Width == 0) return;
        bool selected = (e.State & TreeNodeStates.Selected) != 0;
        var background = highContrast ? (selected ? SystemColors.Highlight : SystemColors.Window) :
            selected ? palette.Raised : palette.Panel;
        var ink = highContrast ? (selected ? SystemColors.HighlightText : SystemColors.WindowText) : palette.Text;
        var mappedInk = highContrast ? ink : _dark ? Color.FromArgb(0xA8, 0xE8, 0xB4) : Color.FromArgb(0x20, 0x55, 0x28);
        using var fill = new SolidBrush(background);
        e.Graphics.FillRectangle(fill, row);
        var stats = e.Node.Tag as PathStatistics;
        var sample = e.Node.Tag as SampleNode;
        string glyph = (stats?.Path.Kind ?? sample?.Node.Path.Kind) switch
        {
            NodeKind.Element when (stats ?? StructuralPath(e.Node))?.Maximum > 1 => "▤",
            NodeKind.Element => "◇", NodeKind.Attribute => "@", NodeKind.Namespace => "↳",
            NodeKind.Text or NodeKind.CData => "·", _ => "○"
        };
        int marker = LogicalToDeviceUnits(21), countWidth = stats == null || row.Width < 105 ? 0 : LogicalToDeviceUnits(66);
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        int textLeft = row.X;
        if (mapped)
        {
            TextRenderer.DrawText(e.Graphics, "✓", _tree.Font, new Rectangle(textLeft, row.Y, marker, row.Height), mappedInk, flags);
            textLeft += marker;
        }
        TextRenderer.DrawText(e.Graphics, glyph, _tree.Font, new Rectangle(textLeft, row.Y, marker, row.Height),
            highContrast ? ink : ModuleIdentity.For(XmlFeedExplorerModule.Id).AccentFor(_dark), flags);
        textLeft += marker;
        TextRenderer.DrawText(e.Graphics, e.Node.Text, _tree.Font, new Rectangle(textLeft,row.Y,
            Math.Max(0, right - textLeft - countWidth), row.Height), mapped ? mappedInk : ink, flags);
        if (countWidth > 0 && stats != null)
            TextRenderer.DrawText(e.Graphics, stats.Occurrences.ToString("N0"), _tree.Font,
                new Rectangle(right-countWidth, row.Y, countWidth, row.Height), highContrast ? ink : palette.Muted, flags | TextFormatFlags.Right);
        if (selected && _tree.Focused) ControlPaint.DrawFocusRectangle(e.Graphics, row);
    }


    private static bool Matches(string value, string query) => value.Contains(query, StringComparison.OrdinalIgnoreCase);

    private sealed record SampleMatch(SampleNode Value, string Caption)
    {
        public override string ToString() => Caption;
    }

    private void Reveal(object? match)
    {
        if (match is StructureMatch { Stats: { } path }) RevealStructure(path);
        if (match is not SampleMatch sample || FindSampleNode(sample.Value.Index) is not { } current) return;
        _tree.SelectedNode = current;
        current.EnsureVisible();
    }

    private TreeNode? FindSampleNode(int index)
    {
        var ancestors = new Stack<int>();
        for (int i = index; i >= 0; i = _samples[i].Node.Parent) ancestors.Push(i);
        var nodes = _tree.Nodes;
        TreeNode? current = null;
        while (ancestors.TryPop(out int part))
        {
            current = nodes.Cast<TreeNode>().FirstOrDefault(n => n.Tag is SampleNode child && child.Index == part);
            if (current == null) return null;
            if (ancestors.Count > 0) current.Expand();
            nodes = current.Nodes;
        }
        return current;
    }
}
