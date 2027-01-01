using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// The navigation tree: notebook, topic, subpage. The native tree keeps its keyboard and accessibility behaviour, only the
/// rows are drawn here. The highlighted row is the shown page (<see cref="Current"/>); the focus ring is the keyboard position,
/// which may stand on a notebook without closing the page. Clicking a notebook or an arrow only opens or closes it.
/// The plus at the end of a notebook or topic adds a page or subpage right there.
/// </summary>
internal sealed class MemoirTree : TreeView
{
    private const int Row = 34, PlusSize = 26, CountRight = 38;
    private MemoirPalette _palette = MemoirPalette.For(true);
    private readonly HashSet<Guid> _collapsed = [];
    private string _shape = "";
    private bool _quiet, _hotPlus;
    private TreeNode? _hot, _pressedPlus;
    private readonly ToolTip _tip = new();
    private string _tipText = "";

    public MemoirTree()
    {
        Name = "MemoirTree";
        AccessibleName = "Bloky, témata a podstránky";
        BorderStyle = BorderStyle.None;
        DrawMode = TreeViewDrawMode.OwnerDrawAll;
        FullRowSelect = true; HideSelection = false;
        ShowLines = ShowPlusMinus = ShowRootLines = false;
    }

    /// <summary>The page shown in the workspace.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MemoirPage? Current { get; private set; }
    public IReadOnlyCollection<Guid> Collapsed => _collapsed;
    /// <summary>The user chose a page with the mouse or keyboard.</summary>
    public event Action<MemoirPage>? PageChosen;
    public event Action<TreeNode, Point>? MenuRequested;
    /// <summary>The plus of a notebook or topic was clicked.</summary>
    public event Action<TreeNode>? AddRequested;
    /// <summary>Read-only notes show no plus.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CanAdd { get; set { if (field == value) return; field = value; Invalidate(); } } = true;
    public event Action? CollapsedChanged;

    protected override CreateParams CreateParams
    {
        get { CreateParams p = base.CreateParams; p.Style |= 0x8000; return p; } // TVS_NOHSCROLL: long names end with an ellipsis
    }

    private int Px(float logical) => (int)Math.Round(logical * DeviceDpi / 96f);
    /// <summary>An odd height makes the tree create its window again, which fails while the window is being created (150 % scale).</summary>
    private int EvenRow => (Px(Row) + 1) / 2 * 2;

    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SendMessage(Handle, 0x112C, 4, 4); // TVM_SETEXTENDEDSTYLE, TVS_EX_DOUBLEBUFFER
        ItemHeight = EvenRow;
        NativeTheme.Apply(this, _palette.Dark);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); ItemHeight = EvenRow; }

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
        string shape = string.Join('\n', document.Notebooks.SelectMany(notebook => notebook.Pages.Select(page => $"{page.Id}{page.ParentId}{page.State}{page.Favorite}{page.Title}")
            .Prepend($"#{notebook.Id}{notebook.Name}")));
        if (shape == _shape) { Invalidate(); return; }
        _shape = shape;
        object? selected = SelectedNode?.Tag, top = TopNode?.Tag;
        _quiet = true;
        BeginUpdate();
        try
        {
            _hot = _pressedPlus = null;
            Nodes.Clear();
            foreach (MemoirNotebook notebook in document.Notebooks)
            {
                TreeNode root = Node(notebook.Name, notebook);
                foreach (MemoirPage topic in notebook.Topics())
                {
                    TreeNode node = Node(topic.Favorite ? "★ " + topic.Title : topic.Title, topic);
                    foreach (MemoirPage page in notebook.Subpages(topic)) node.Nodes.Add(Node(page.Favorite ? "★ " + page.Title : page.Title, page));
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

    private static TreeNode Node(string text, object tag) => new(text) { Tag = tag };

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

    private int RowIndent(TreeNode node) => Px(node.Level switch { 0 => 4, 1 => 22, _ => 44 });

    private bool HasPlus(TreeNode node) => CanAdd && node.Level < 2;

    /// <summary>The place of the plus in a row (its top and height); empty for a subpage.</summary>
    internal Rectangle PlusBounds(TreeNode node)
    {
        if (!HasPlus(node)) return Rectangle.Empty;
        Rectangle row = node.Bounds;
        return new(ClientSize.Width - Px(4) - Px(PlusSize), row.Y + (row.Height - Px(PlusSize)) / 2, Px(PlusSize), Px(PlusSize));
    }

    /// <summary>A notebook shows its plus always, a topic under the pointer and on the row the keyboard stands on.</summary>
    internal bool PlusVisible(TreeNode node) => HasPlus(node) && (node.Level == 0 || node == _hot || Focused && node == SelectedNode);

    private void SetHot(TreeNode? node, bool plus)
    {
        if (node == _hot && plus == _hotPlus) return;
        TreeNode? before = _hot;
        (_hot, _hotPlus) = (node, plus);
        foreach (TreeNode? changed in new[] { before, node }) if (changed?.TreeView == this) Invalidate(new Rectangle(0, changed.Bounds.Y, ClientSize.Width, ItemHeight));
        string text = node is null ? "" : plus ? node.Level == 0 ? "Nová stránka" : "Nová podstránka" : Shortened(node) ? node.Text : "";
        if (text == _tipText) return;
        _tipText = text;
        _tip.SetToolTip(this, null);
        if (text.Length > 0) _tip.SetToolTip(this, text);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        TreeNode? node = GetNodeAt(e.Location);
        SetHot(node, node is not null && PlusBounds(node).Contains(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHot(null, false); }

    protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }

    protected override void WndProc(ref Message m)
    {
        const int LeftDown = 0x201, LeftUp = 0x202, LeftDouble = 0x203, RightDown = 0x204, RightUp = 0x205, ContextMenu = 0x7B;
        if (m.Msg == LeftUp && _pressedPlus is { } pressed)
        {
            _pressedPlus = null;
            Capture = false;
            m.Result = 0;
            if (pressed.TreeView == this && PlusBounds(pressed).Contains(new Point((short)(m.LParam & 0xFFFF), (short)((m.LParam >> 16) & 0xFFFF)))) AddRequested?.Invoke(pressed);
            return;
        }
        if (m.Msg is LeftDown or LeftDouble or RightDown or RightUp)
        {
            _pressedPlus = null;
            var point = new Point((short)(m.LParam & 0xFFFF), (short)((m.LParam >> 16) & 0xFFFF));
            TreeNode? node = GetNodeAt(point);
            if (m.Msg != RightUp) Focus();
            if (m.Msg is LeftDown or LeftDouble && node is not null && PlusBounds(node).Contains(point))
            {
                _pressedPlus = node; // the row neither opens nor closes
                Capture = true;
            }
            else if (m.Msg is LeftDown or LeftDouble && node is not null)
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

    private int TextLeft(TreeNode node) => Px(node.Level switch { 0 => 50, 1 => 60, _ => 64 });
    private static string Hidden(TreeNode node) => node.GetNodeCount(includeSubTrees: true).ToString();

    /// <summary>The end of the row's text and number; the place of the plus stays free, so nothing moves under the pointer.</summary>
    private int TextRight(TreeNode node) => ClientSize.Width - Px(HasPlus(node) ? CountRight : 8);

    /// <summary>The name does not fit into its row.</summary>
    private bool Shortened(TreeNode node)
    {
        using var small = new Font(Font.FontFamily, Font.SizeInPoints - 1f);
        using var font = new Font(node.Level == 2 ? small : Font, node.Level == 0 || node.Tag == Current ? FontStyle.Bold : FontStyle.Regular);
        int right = TextRight(node);
        if (node.Nodes.Count > 0 && !node.IsExpanded) right -= TextRenderer.MeasureText(Hidden(node), small, Size.Empty, TextFormatFlags.NoPadding).Width + Px(8);
        return TextRenderer.MeasureText(node.Text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width > right - TextLeft(node);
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
        // The shown page also has the accent on its edge, so it does not rely on a pale surface alone.
        if (shown) using (GraphicsPath bar = MemoirIcons.Rounded(new RectangleF(0, row.Y + Px(7), Px(3), row.Height - 2 * Px(7)), Px(1.5f)))
            using (var fill = new SolidBrush(_palette.Accent)) g.FillPath(fill, bar);
        Color ink = shown ? _palette.SelectedText : node.Level == 2 ? _palette.Muted : _palette.Text;
        float middle = row.Y + row.Height / 2f;
        int arrow = Px(12);
        if (node.Nodes.Count > 0)
            MemoirIcons.Draw(g, open ? MemoirIcon.ChevronDown : MemoirIcon.ChevronRight, new RectangleF(RowIndent(node), middle - arrow / 2f, arrow, arrow), _palette.Muted);
        int x = TextLeft(node);
        switch (node.Level)
        {
            case 0: // a notebook: a tile of the module's colour, a line separates it from the previous one
                if (node.Index > 0) using (var line = new Pen(_palette.Line)) g.DrawLine(line, 0, row.Y, row.Width, row.Y);
                var tile = new RectangleF(Px(20), middle - Px(11), Px(22), Px(22));
                using (GraphicsPath path = MemoirIcons.Rounded(tile, Px(6))) using (var fill = new SolidBrush(_palette.Tint)) g.FillPath(fill, path);
                MemoirIcons.Draw(g, MemoirIcon.Notebook, RectangleF.Inflate(tile, -Px(4), -Px(4)), _palette.TintText);
                break;
            case 1:
                MemoirIcons.Draw(g, MemoirIcon.Page, new RectangleF(Px(38), middle - Px(7.5f), Px(15), Px(15)), shown ? _palette.Accent : _palette.Muted);
                break;
            default: // a subpage hangs on a line from its topic
                float stem = Px(45.5f), turn = Px(6);
                using (var guide = new Pen(_palette.Guide, Math.Max(1, Px(1.2f))))
                {
                    if (node.NextNode is not null) g.DrawLine(guide, stem, row.Y, stem, row.Bottom);
                    else g.DrawLine(guide, stem, row.Y, stem, middle - turn);
                    using var elbow = new GraphicsPath();
                    elbow.AddArc(stem, middle - 2 * turn, 2 * turn, 2 * turn, 180, -90);
                    elbow.AddLine(stem + turn, middle, Px(58), middle);
                    g.DrawPath(guide, elbow);
                }
                break;
        }
        g.SmoothingMode = mode;
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        using var small = new Font(Font.FontFamily, Font.SizeInPoints - 1f);
        if (PlusVisible(node))
        {
            Rectangle plus = PlusBounds(node) with { Y = row.Y + (row.Height - Px(PlusSize)) / 2 };
            bool hot = node == _hot && _hotPlus;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // On the shown page the surface has the colour of the row, so the page colour marks the plus there.
            if (hot) using (GraphicsPath path = MemoirIcons.Rounded(plus, Px(6))) using (var fill = new SolidBrush(shown ? _palette.Page : _palette.Selected)) g.FillPath(fill, path);
            MemoirIcons.Draw(g, MemoirIcon.Plus, new RectangleF(plus.X + (plus.Width - Px(16)) / 2f, plus.Y + (plus.Height - Px(16)) / 2f, Px(16), Px(16)),
                hot ? shown ? _palette.Text : _palette.SelectedText : shown ? _palette.SelectedText : _palette.Muted);
            g.SmoothingMode = mode;
        }
        int right = TextRight(node);
        if (node.Nodes.Count > 0 && !open) // how much a closed row hides
        {
            string count = Hidden(node);
            int width = TextRenderer.MeasureText(g, count, small, Size.Empty, TextFormatFlags.NoPadding).Width;
            TextRenderer.DrawText(g, count, small, new Rectangle(right - width, row.Y, width, row.Height), _palette.Muted, flags);
            right -= width + Px(8);
        }
        Font normal = node.Level == 2 ? small : Font;
        using var bold = shown || node.Level == 0 ? new Font(normal, FontStyle.Bold) : null;
        TextRenderer.DrawText(g, node.Text, bold ?? normal, new Rectangle(x, row.Y, Math.Max(1, right - x), row.Height), ink, flags | TextFormatFlags.EndEllipsis);
    }
}
