using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// The navigation tree: notebook, topic, subpage. The native tree keeps its keyboard and accessibility behaviour, only the
/// rows are drawn here. The highlighted row is the shown page (<see cref="Current"/>); the focus ring is the keyboard position,
/// which may stand on a notebook without closing the page. Clicking a notebook or an arrow only opens or closes it.
/// </summary>
internal sealed class MemoirTree : TreeView
{
    private const int Row = 32;
    private MemoirPalette _palette = MemoirPalette.For(true);
    private readonly HashSet<Guid> _collapsed = [];
    private string _shape = "";
    private bool _quiet;

    public MemoirTree()
    {
        Name = "MemoirTree";
        AccessibleName = "Bloky, témata a podstránky";
        BorderStyle = BorderStyle.None;
        DrawMode = TreeViewDrawMode.OwnerDrawAll;
        FullRowSelect = true; HideSelection = false;
        ShowLines = ShowPlusMinus = ShowRootLines = false;
        ShowNodeToolTips = true;
    }

    /// <summary>The page shown in the workspace.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MemoirPage? Current { get; private set; }
    public IReadOnlyCollection<Guid> Collapsed => _collapsed;
    /// <summary>The user chose a page with the mouse or keyboard.</summary>
    public event Action<MemoirPage>? PageChosen;
    public event Action<TreeNode, Point>? MenuRequested;
    public event Action? CollapsedChanged;

    protected override CreateParams CreateParams
    {
        get { CreateParams p = base.CreateParams; p.Style |= 0x8000; return p; } // TVS_NOHSCROLL: long names end with an ellipsis
    }

    private int Px(float logical) => (int)Math.Round(logical * DeviceDpi / 96f);

    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SendMessage(Handle, 0x112C, 4, 4); // TVM_SETEXTENDEDSTYLE, TVS_EX_DOUBLEBUFFER
        ItemHeight = Px(Row);
        NativeTheme.Apply(this, _palette.Dark);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); ItemHeight = Px(Row); }

    public void ApplyPalette(MemoirPalette palette)
    {
        _palette = palette;
        BackColor = palette.Nav; ForeColor = palette.Text;
        NativeTheme.Apply(this, palette.Dark);
        Invalidate();
    }

    public void SetCollapsed(IEnumerable<Guid> ids) { _collapsed.Clear(); _collapsed.UnionWith(ids); _shape = ""; }

    /// <summary>Shows the current structure; the scroll position and the open rows stay. Unchanged structure is not rebuilt.</summary>
    public void Rebuild(MemoirDocument document)
    {
        string shape = string.Join('\n', document.Notebooks.SelectMany(notebook => notebook.Pages.Select(page => $"{page.Id}{page.ParentId}{page.Title}")
            .Prepend($"#{notebook.Id}{notebook.Name}")));
        if (shape == _shape) { Invalidate(); return; }
        _shape = shape;
        object? selected = SelectedNode?.Tag, top = TopNode?.Tag;
        _quiet = true;
        BeginUpdate();
        try
        {
            Nodes.Clear();
            foreach (MemoirNotebook notebook in document.Notebooks)
            {
                TreeNode root = Node(notebook.Name, notebook);
                foreach (MemoirPage topic in notebook.Topics())
                {
                    TreeNode node = Node(topic.Title, topic);
                    foreach (MemoirPage page in notebook.Subpages(topic)) node.Nodes.Add(Node(page.Title, page));
                    if (!_collapsed.Contains(topic.Id)) node.Expand();
                    root.Nodes.Add(node);
                }
                if (!_collapsed.Contains(notebook.Id)) root.Expand();
                Nodes.Add(root);
            }
            if (Find(selected) is { } again) SelectedNode = again;
            if (Find(top) is { } first) TopNode = first;
        }
        finally { EndUpdate(); _quiet = false; }
    }

    private static TreeNode Node(string text, object tag) => new(text) { Tag = tag, ToolTipText = text.Length > 24 ? text : "" };

    public IEnumerable<TreeNode> AllNodes() => Nodes.Cast<TreeNode>().SelectMany(root => root.Nodes.Cast<TreeNode>()
        .SelectMany(topic => topic.Nodes.Cast<TreeNode>().Prepend(topic)).Prepend(root));

    public TreeNode? Find(object? tag) => tag is null ? null : AllNodes().FirstOrDefault(node => ReferenceEquals(node.Tag, tag));

    /// <summary>Moves the keyboard position without opening anything.</summary>
    public void SelectQuietly(object tag)
    {
        if (Find(tag) is not { } node) return;
        _quiet = true;
        try { SelectedNode = node; node.EnsureVisible(); }
        finally { _quiet = false; }
        TrackExpansion();
    }

    /// <summary>Highlights the shown page, opens its parents and moves the keyboard position to it.</summary>
    public void Show(MemoirPage? page)
    {
        Current = page;
        if (page is not null && !ReferenceEquals(SelectedNode?.Tag, page)) SelectQuietly(page);
        Invalidate();
    }

    /// <summary>Selecting a page opens its parents; the remembered state follows.</summary>
    private void TrackExpansion()
    {
        bool changed = false;
        foreach (TreeNode node in AllNodes().Where(node => node.Nodes.Count > 0 && node.IsExpanded)) changed |= _collapsed.Remove(IdOf(node));
        if (changed) CollapsedChanged?.Invoke();
    }

    private static Guid IdOf(TreeNode node) => node.Tag is MemoirNotebook notebook ? notebook.Id : ((MemoirPage)node.Tag!).Id;

    protected override void OnBeforeCollapse(TreeViewCancelEventArgs e) { _quiet = true; base.OnBeforeCollapse(e); }

    protected override void OnAfterCollapse(TreeViewEventArgs e)
    {
        _quiet = false;
        if (e.Node is { } node && _collapsed.Add(IdOf(node))) CollapsedChanged?.Invoke();
        base.OnAfterCollapse(e);
    }

    protected override void OnAfterExpand(TreeViewEventArgs e)
    {
        base.OnAfterExpand(e);
        if (!_quiet && e.Node is { } node && _collapsed.Remove(IdOf(node))) CollapsedChanged?.Invoke();
    }

    protected override void OnAfterSelect(TreeViewEventArgs e)
    {
        base.OnAfterSelect(e);
        if (!_quiet && e.Node?.Tag is MemoirPage page) PageChosen?.Invoke(page);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space && SelectedNode is { Tag: MemoirNotebook } node) { node.Toggle(); e.SuppressKeyPress = true; return; }
        base.OnKeyDown(e);
    }

    private int RowIndent(TreeNode node) => Px(node.Level switch { 0 => 8, 1 => 22, _ => 44 });

    protected override void WndProc(ref Message m)
    {
        const int LeftDown = 0x201, LeftDouble = 0x203, RightDown = 0x204, RightUp = 0x205, ContextMenu = 0x7B;
        if (m.Msg is LeftDown or LeftDouble or RightDown or RightUp)
        {
            var point = new Point((short)(m.LParam & 0xFFFF), (short)((m.LParam >> 16) & 0xFFFF));
            TreeNode? node = GetNodeAt(point);
            if (m.Msg != RightUp) Focus();
            if (m.Msg is LeftDown or LeftDouble && node is not null)
            {
                bool arrow = node.Nodes.Count > 0 && point.X >= RowIndent(node) - Px(6) && point.X < RowIndent(node) + Px(20);
                if (node.Tag is MemoirNotebook) SelectedNode = node;
                if (arrow || node.Tag is MemoirNotebook) node.Toggle();
                else if (SelectedNode == node && node.Tag is MemoirPage page) { if (page != Current) PageChosen?.Invoke(page); }
                else SelectedNode = node;
            }
            if (m.Msg == RightUp && node is not null) MenuRequested?.Invoke(node, point);
            m.Result = 0;
            return;
        }
        if (m.Msg == ContextMenu)
        {
            if (SelectedNode is { } node) MenuRequested?.Invoke(node, new Point(RowIndent(node), node.Bounds.Bottom));
            m.Result = 0;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnDrawNode(DrawTreeNodeEventArgs e)
    {
        if (e.Node is not { } node || e.Bounds.Height <= 0) return;
        Graphics g = e.Graphics;
        var row = new Rectangle(0, e.Bounds.Y, ClientSize.Width, e.Bounds.Height);
        using (var back = new SolidBrush(_palette.Nav)) g.FillRectangle(back, row);
        bool shown = node.Tag is MemoirPage page && page == Current, open = node.IsExpanded;
        SmoothingMode mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var box = new RectangleF(.5f, row.Y + .5f, row.Width - 1.5f, row.Height - 1.5f);
        if (shown) using (GraphicsPath path = MemoirIcons.Rounded(box, Px(7))) using (var fill = new SolidBrush(_palette.Selected)) g.FillPath(fill, path);
        if (Focused && node == SelectedNode)
            using (GraphicsPath path = MemoirIcons.Rounded(RectangleF.Inflate(box, -1, -1), Px(7))) using (var ring = new Pen(_palette.Accent, Px(1.5f))) g.DrawPath(ring, path);
        Color ink = shown ? _palette.SelectedText : node.Level == 2 ? _palette.Muted : _palette.Text;
        int x = RowIndent(node), arrow = Px(12);
        if (node.Nodes.Count > 0)
            MemoirIcons.Draw(g, open ? MemoirIcon.ChevronDown : MemoirIcon.ChevronRight, new RectangleF(x, row.Y + (row.Height - arrow) / 2f, arrow, arrow), ink);
        g.SmoothingMode = mode;
        using var bold = shown || node.Level == 0 ? new Font(Font, FontStyle.Bold) : null;
        x += Px(20);
        TextRenderer.DrawText(g, node.Text, bold ?? Font, new Rectangle(x, row.Y, Math.Max(1, row.Width - x - Px(6)), row.Height), ink,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
    }
}
