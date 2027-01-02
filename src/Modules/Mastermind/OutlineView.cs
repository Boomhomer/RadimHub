using System.Runtime.InteropServices;
using RadimHub.Controls;

namespace RadimHub.Mastermind;

/// <summary>
/// Živá editovatelná osnova (odrážkový strom) nad stejným modelem aktivního listu.
/// Podporuje rychlé psaní klávesnicí: Enter = sourozenec, Tab = podtéma, F2 = přejmenovat,
/// Delete = smazat, Alt+↑/↓ = změna pořadí sourozenců.
/// </summary>
internal sealed class OutlineView : Panel
{
    /// <summary>The tree control hands over at most 259 characters of an edited label, so a longer text would lose its end.</summary>
    internal const int MaxLabelLength = 259;
    private const int TvmGetEditControl = 0x110F, WmSetText = 0x000C;

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);
    [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)]
    private static extern nint SendText(nint window, int message, nint wParam, string text);

    private readonly Panel header = new() { Dock = DockStyle.Top, Height = 40, Padding = new(10, 5, 10, 5) };
    private readonly FlowLayoutPanel actions = new() { Dock = DockStyle.Left, AutoSize = true, WrapContents = false };
    private readonly FluentButton addChildBtn = new() { Text = "+ Podtéma (Tab)", AutoSize = true, Height = 28 };
    private readonly FluentButton addSiblingBtn = new() { Text = "+ Sourozenec (Enter)", AutoSize = true, Height = 28 };
    private readonly FluentButton renameBtn = new() { Text = "Přejmenovat (F2)", AutoSize = true, Height = 28 };
    private readonly FluentButton deleteBtn = new() { Text = "Smazat", AutoSize = true, Height = 28 };
    private readonly FluentButton expandBtn = new() { Text = "Rozbalit vše", AutoSize = true, Height = 28 };
    private readonly FluentButton collapseBtn = new() { Text = "Sbalit", AutoSize = true, Height = 28 };
    private readonly FluentButton backToMapBtn = new() { Text = "Zpět na mapu", AutoSize = true, Primary = true, Height = 28, Dock = DockStyle.Right };

    private readonly TreeView tree = new()
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        FullRowSelect = true,
        HideSelection = false,
        LabelEdit = true,
        ItemHeight = 28,
        Indent = 24,
        ShowLines = true,
        ShowPlusMinus = true,
        ShowRootLines = true,
        Font = new Font("Segoe UI", 10f),
        AccessibleName = "Osnova mapy"
    };

    private readonly Dictionary<Guid, TreeNode> nodeIndex = [];
    private readonly Dictionary<Guid, string> rawTexts = [];
    private bool rebuilding;
    private bool dark;
    private Color accent = SystemColors.Highlight;
    private Guid rootId;

    public event Action<Guid>? SelectionChanged;
    public event Action<Guid, string>? NodeRenamed;
    public event Action? RenameTooLong;
    public event Action<Guid>? AddChildRequested;
    public event Action<Guid>? AddSiblingRequested;
    public event Action<Guid>? DeleteRequested;
    public event Action<Guid, int>? ReorderRequested;
    public event Action? UndoRequested;
    public event Action? RedoRequested;
    public event Action? CloseOutlineRequested;

    public Guid? SelectedNodeId => tree.SelectedNode?.Tag is Guid id ? id : null;
    internal int VisibleNodeCount => nodeIndex.Count;

    public OutlineView()
    {
        Padding = new(0);
        header.Paint += (_, e) =>
        {
            var t = ControlTokens.For(dark);
            using var pen = new Pen(t.Border);
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };
        actions.Controls.AddRange([addChildBtn, addSiblingBtn, renameBtn, deleteBtn, expandBtn, collapseBtn]);
        header.Controls.Add(actions);
        header.Controls.Add(backToMapBtn);

        var treeHost = new Panel { Dock = DockStyle.Fill, Padding = new(12, 8, 12, 8) };
        treeHost.Controls.Add(tree);
        Controls.Add(treeHost);
        Controls.Add(header);

        addChildBtn.Click += (_, _) => { if (SelectedNodeId is Guid id) AddChildRequested?.Invoke(id); };
        addSiblingBtn.Click += (_, _) => { if (SelectedNodeId is Guid id) AddSiblingRequested?.Invoke(id); };
        renameBtn.Click += (_, _) => BeginEditSelected();
        deleteBtn.Click += (_, _) => { if (SelectedNodeId is Guid id && id != rootId) DeleteRequested?.Invoke(id); };
        expandBtn.Click += (_, _) => tree.ExpandAll();
        collapseBtn.Click += (_, _) =>
        {
            tree.BeginUpdate();
            try
            {
                tree.CollapseAll();
                if (tree.Nodes.Count > 0) tree.Nodes[0].Expand();
            }
            finally { tree.EndUpdate(); }
        };
        backToMapBtn.Click += (_, _) => CloseOutlineRequested?.Invoke();

        tree.AfterSelect += (_, e) =>
        {
            if (rebuilding || e.Node?.Tag is not Guid id) return;
            deleteBtn.Enabled = id != rootId;
            SelectionChanged?.Invoke(id);
        };
        tree.BeforeLabelEdit += (_, e) =>
        {
            if (e.Node?.Tag is not Guid id || !rawTexts.TryGetValue(id, out var raw)) return;
            if (raw.Length > MaxLabelLength)
            {
                e.CancelEdit = true;
                RenameTooLong?.Invoke();
                return;
            }
            // The edit box already holds the displayed label with its marks; changing the node text would not reach it.
            nint box = SendMessage(tree.Handle, TvmGetEditControl, 0, 0);
            if (box != 0) SendText(box, WmSetText, 0, raw);
            else e.CancelEdit = true;
        };
        tree.AfterLabelEdit += (_, e) =>
        {
            if (e.Node?.Tag is not Guid id) return;
            // The tree must not write the bare label over the displayed one: a rename rebuilds it from the map.
            string? label = e.CancelEdit ? null : e.Label?.Trim();
            e.CancelEdit = true;
            // An unchanged label is no rename: it would flatten a text of several lines into one.
            if (string.IsNullOrEmpty(label) || rawTexts.TryGetValue(id, out var raw) && label == raw) return;
            string trimmed = label;
            NodeRenamed?.Invoke(id, trimmed);
        };
        tree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Node != null) e.Node.BeginEdit();
        };
        tree.KeyDown += OnTreeKeyDown;
    }

    private readonly Dictionary<Guid, string> displayMeta = [];

    private HashSet<Guid>? lastFilterMatches;

    private string FormatDisplay(Guid id, string raw) =>
        displayMeta.TryGetValue(id, out var meta) && meta.Length > 0 ? $"{raw}   {meta}" : raw;

    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (tree.SelectedNode?.IsEditing == true) return;
        if (e.Control && e.KeyCode == Keys.Z) { e.SuppressKeyPress = true; UndoRequested?.Invoke(); return; }
        if (e.Control && e.KeyCode == Keys.Y) { e.SuppressKeyPress = true; RedoRequested?.Invoke(); return; }
        if (SelectedNodeId is not Guid id) return;

        if (e.Alt && e.KeyCode == Keys.Up)
        {
            e.SuppressKeyPress = true;
            ReorderRequested?.Invoke(id, -1);
            return;
        }
        if (e.Alt && e.KeyCode == Keys.Down)
        {
            e.SuppressKeyPress = true;
            ReorderRequested?.Invoke(id, 1);
            return;
        }
        if (e.KeyCode == Keys.Tab && !e.Control && !e.Alt)
        {
            e.SuppressKeyPress = true;
            AddChildRequested?.Invoke(id);
            return;
        }
        if (e.KeyCode == Keys.Enter && !e.Control && !e.Alt)
        {
            e.SuppressKeyPress = true;
            AddSiblingRequested?.Invoke(id);
            return;
        }
        if (e.KeyCode == Keys.F2)
        {
            e.SuppressKeyPress = true;
            BeginEditSelected();
            return;
        }
        if (e.KeyCode == Keys.Delete && id != rootId)
        {
            e.SuppressKeyPress = true;
            DeleteRequested?.Invoke(id);
        }
    }

    public void BeginEditSelected()
    {
        if (tree.SelectedNode != null && !tree.SelectedNode.IsEditing)
            tree.SelectedNode.BeginEdit();
    }

    public void Sync(Map projectedMap, Guid? selectedId, HashSet<Guid>? filterMatches = null)
    {
        lastFilterMatches = filterMatches;
        rebuilding = true;
        tree.BeginUpdate();
        try
        {
            var collapsed = new HashSet<Guid>();
            void CaptureCollapsed(TreeNodeCollection col)
            {
                foreach (TreeNode tn in col)
                {
                    if (tn.Tag is Guid gid && tn.Nodes.Count > 0 && !tn.IsExpanded) collapsed.Add(gid);
                    CaptureCollapsed(tn.Nodes);
                }
            }
            CaptureCollapsed(tree.Nodes);

            tree.Nodes.Clear();
            nodeIndex.Clear();
            rawTexts.Clear();
            displayMeta.Clear();
            rootId = projectedMap.RootId;

            var t = ControlTokens.For(dark);
            var byId = projectedMap.Nodes.ToDictionary(n => n.Id);
            var children = projectedMap.Nodes
                .Where(n => n.ParentId is Guid p && byId.ContainsKey(p))
                .GroupBy(n => n.ParentId!.Value)
                .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Order).ToArray());

            TreeNode MakeNode(Node n, int depth)
            {
                string raw = n.Text.ReplaceLineEndings(" ").Trim();
                rawTexts[n.Id] = raw;

                var metaParts = new List<string>(4);
                if (n.Done is bool d) metaParts.Add(d ? "[Hotovo]" : "[Úkol]");
                if (n.Priority > 0) metaParts.Add($"[P{n.Priority}]");
                if (n.Status.Length > 0) metaParts.Add($"[{n.Status}]");
                if (n.Tags.Length > 0) metaParts.Add(string.Join(" ", n.Tags.Take(3).Select(tg => "#" + tg.Name)));
                if (n.InternalLink != null) metaParts.Add("[Odkaz]");
                string meta = string.Join(" ", metaParts);
                displayMeta[n.Id] = meta;

                var tn = new TreeNode(FormatDisplay(n.Id, raw)) { Tag = n.Id };
                if (depth == 0) tn.NodeFont = new Font("Segoe UI", 10.5f, FontStyle.Bold);
                else if (depth == 1) tn.NodeFont = new Font("Segoe UI", 10f, FontStyle.Bold);

                if (filterMatches != null && !filterMatches.Contains(n.Id))
                    tn.ForeColor = t.Muted;
                else
                    tn.ForeColor = t.Text;

                nodeIndex[n.Id] = tn;
                if (children.TryGetValue(n.Id, out var kids))
                {
                    foreach (var kid in kids)
                        tn.Nodes.Add(MakeNode(kid, depth + 1));
                }
                return tn;
            }

            if (byId.TryGetValue(projectedMap.RootId, out var rootNode))
            {
                var rootTn = MakeNode(rootNode, 0);
                tree.Nodes.Add(rootTn);
            }
            // Volná témata bez rodiče (např. v Síti nebo Volném rozložení)
            foreach (var free in projectedMap.Nodes.Where(n => n.Id != projectedMap.RootId && (n.ParentId == null || !byId.ContainsKey(n.ParentId.Value))).OrderBy(n => n.Order))
                tree.Nodes.Add(MakeNode(free, 1));

            tree.ExpandAll();
            foreach (var cid in collapsed)
                if (nodeIndex.TryGetValue(cid, out var cn)) cn.Collapse();

            Guid targetSel = selectedId is Guid sid && nodeIndex.ContainsKey(sid) ? sid : projectedMap.RootId;
            if (nodeIndex.TryGetValue(targetSel, out var selTn))
            {
                tree.SelectedNode = selTn;
                selTn.EnsureVisible();
            }
            deleteBtn.Enabled = SelectedNodeId is Guid curId && curId != rootId;
        }
        finally
        {
            tree.EndUpdate();
            rebuilding = false;
        }
    }

    public void SelectNode(Guid id)
    {
        if (rebuilding || !nodeIndex.TryGetValue(id, out var tn)) return;
        rebuilding = true;
        try
        {
            tree.SelectedNode = tn;
            tn.EnsureVisible();
            deleteBtn.Enabled = id != rootId;
        }
        finally { rebuilding = false; }
    }

    public void ApplyTheme(bool isDark, Color accentColor)
    {
        dark = isDark;
        accent = accentColor;
        var t = ControlTokens.For(dark);
        BackColor = t.Canvas;
        ForeColor = t.Text;
        header.BackColor = t.Panel;
        actions.BackColor = t.Panel;
        tree.BackColor = t.Canvas;
        tree.ForeColor = t.Text;
        tree.LineColor = t.Border;
        if (tree.Parent != null) tree.Parent.BackColor = t.Canvas;
        UiChrome.ThemeScrollBars(tree, dark);

        foreach (FluentButton fb in new[] { addChildBtn, addSiblingBtn, renameBtn, deleteBtn, expandBtn, collapseBtn, backToMapBtn })
        {
            fb.Accent = accent;
            fb.BackColor = fb.Primary ? accent : t.Raised;
            fb.ForeColor = fb.Primary ? Color.White : t.Text;
        }
        RecolorNodes(tree.Nodes, t);
    }

    private void RecolorNodes(TreeNodeCollection nodes, ControlTokens t)
    {
        foreach (TreeNode tn in nodes)
        {
            if (tn.Tag is Guid id && lastFilterMatches != null && !lastFilterMatches.Contains(id))
                tn.ForeColor = t.Muted;
            else
                tn.ForeColor = t.Text;
            if (tn.Nodes.Count > 0) RecolorNodes(tn.Nodes, t);
        }
    }
}
