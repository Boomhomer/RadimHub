using System.Text;
using System.Drawing.Drawing2D;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <param name="Key">Identifies the row in the next version of the catalogue.</param>
/// <param name="Item">What the row stands for; the actions get it.</param>
/// <param name="Search">More text for the search than what is seen.</param>
internal sealed record ManagerRow(string Key, string First, string Second, object Item, string Search = "", TagStyle? Look = null);

/// <summary>
/// One page for collections, tags and places: a search, a list, the description of the chosen row and what can be done with
/// it. It holds no data of its own; every version of the catalogue gives it new rows and the chosen one stays by its key.
/// </summary>
internal sealed class ManagerView : Panel
{
    private readonly TableLayoutPanel _rows = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
    private readonly TableLayoutPanel _top = new() { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Padding = new(16, 0, 12, 4) };
    private readonly FluentTextBox _search;
    private readonly FlowLayoutPanel _tools = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
    private readonly RatioSplitContainer _split = new() { Dock = DockStyle.Fill, DefaultRatio = .42, Ratio = .42, FirstMinimum = 220, SecondMinimum = 280, SplitterName = "Dělič seznamu a podrobností" };
    private readonly ListBox _list = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, Margin = Padding.Empty };
    private readonly TableLayoutPanel _pane = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
    private readonly FlowLayoutPanel _actions = new() { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new(13, 0, 6, 0) };
    private readonly List<(FluentButton Button, Func<object, bool> When, bool Deletes)> _commands = [];
    private readonly List<Control> _toolOrder = [], _filters = [];
    private readonly ReportView _detail;
    private readonly Font _bold = new("Segoe UI", 10f, FontStyle.Bold);
    private IReadOnlyList<ManagerRow> _all = [];
    private Func<object?, ReportText> _describe = _ => new();
    private DialogTheme _look = new(true);
    private bool _filling, _allowed = true;

    public ManagerView(string name, string spoken, string hint)
    {
        Name = name;
        AccessibleName = spoken;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        Visible = false;
        _search = new() { Name = name + "Search", AccessibleName = hint.TrimEnd('…'), PlaceholderText = hint, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new(0, 0, 8, 4) };
        _list.Name = name + "List";
        _list.AccessibleName = spoken;
        _detail = new(name + "Detail", spoken + ", podrobnosti") { Dock = DockStyle.Fill };
        _top.ColumnStyles.Add(new(SizeType.Percent, 100)); _top.ColumnStyles.Add(new(SizeType.AutoSize));
        _top.Controls.Add(_search, 0, 0); _top.Controls.Add(_tools, 1, 0);
        _pane.ColumnStyles.Add(new(SizeType.Percent, 100));
        _pane.RowStyles.Add(new(SizeType.AutoSize)); _pane.RowStyles.Add(new(SizeType.Percent, 100));
        _pane.Controls.Add(_actions, 0, 0); _pane.Controls.Add(_detail, 0, 1);
        _split.First.Padding = new(12, 4, 0, 8);
        _split.First.Controls.Add(_list);
        _split.Second.Controls.Add(_pane);
        _rows.ColumnStyles.Add(new(SizeType.Percent, 100));
        _rows.RowStyles.Add(new(SizeType.AutoSize)); _rows.RowStyles.Add(new(SizeType.Percent, 100));
        _rows.Controls.Add(_top, 0, 0); _rows.Controls.Add(_split, 0, 1);
        Controls.Add(_rows);
        _list.HandleCreated += (_, _) => { _list.ItemHeight = LogicalToDeviceUnits(50); ReportView.Scrollbars(_list, _look.Dark); };
        _list.DrawItem += DrawRow;
        _list.SelectedIndexChanged += (_, _) => { if (!_filling) ShowSelected(); };
        _list.DoubleClick += (_, _) => Run(deletes: false);
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyData == Keys.Enter) Run(deletes: false); else if (e.KeyData == Keys.Delete) Run(deletes: true); else return;
            e.Handled = e.SuppressKeyPress = true;
        };
        _search.TextChanged += (_, _) => Fill(Selected?.Key);
        _search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape && _search.TextLength > 0) _search.Clear(); else if (e.KeyCode is Keys.Down or Keys.Enter) FocusList(); else return;
            e.Handled = e.SuppressKeyPress = true;
        };
    }

    private CollectionPortfolio? _portfolio;
    internal void UsePortfolio(CollectionPortfolio portfolio)
    {
        _portfolio = portfolio;
        _split.Panels = RatioSplitPanels.First;
        _split.First.Padding = Padding.Empty;
        _list.Visible = false;
        _split.First.Controls.Add(portfolio);
    }

    public ManagerRow? Selected => _list.SelectedItem as ManagerRow;
    public ReportView Detail => _detail;
    public IEnumerable<ManagerRow> Shown => _list.Items.Cast<ManagerRow>();
    public FluentTextBox Search => _search;

    /// <summary>A button for the whole page.</summary>
    public FluentButton Tool(string name, string text, int width, Action click, bool primary = false)
    {
        var button = Button(_tools, name, text, width, click, primary, new(0, 0, 6, 4), 36);
        _toolOrder.Add(button);
        return button;
    }

    /// <summary>A filter of the list (such as a combo box), shown over the list so that the search keeps its width.</summary>
    public void ListFilter(Control control)
    {
        control.Dock = DockStyle.Top;
        control.Margin = Padding.Empty;
        _split.First.Controls.Add(control);
        _list.BringToFront();
        _filters.Add(control);
    }

    /// <summary>A button for the chosen row. The first usable one also answers to Enter, the deleting one to Delete.</summary>
    public FluentButton Action(string name, string text, int width, Action<object> click, Func<object, bool>? when = null, bool deletes = false)
    {
        var button = Button(_actions, name, text, width, () => { if (Selected is { } row) click(row.Item); }, primary: false, new(3), 34);
        _commands.Add((button, when ?? (_ => true), deletes));
        return button;
    }

    private static FluentButton Button(Control to, string name, string text, int width, Action click, bool primary, Padding margin, int height)
    {
        var button = new FluentButton { Name = name, Text = text, Size = new(width, height), Margin = margin, Primary = primary };
        button.Click += (_, _) => click();
        to.Controls.Add(button);
        return button;
    }

    private void Run(bool deletes)
    {
        if (Selected is { } row && _commands.FirstOrDefault(c => c.Deletes == deletes && c.When(row.Item)) is { Button: { Enabled: true } button }) button.PerformClick();
    }

    /// <param name="describe">The text for a chosen item, or for null when there is nothing to choose.</param>
    /// <param name="select">The row to choose; without it the chosen one stays, or its neighbour when it is gone.</param>
    public void Show(IReadOnlyList<ManagerRow> rows, Func<object?, ReportText> describe, string? select = null)
    {
        (_all, _describe) = (rows, describe);
        if (select != null && _search.TextLength > 0 && !Matches(rows.FirstOrDefault(r => r.Key == select))) { _filling = true; _search.Clear(); _filling = false; }
        Fill(select ?? Selected?.Key);
    }

    private bool Matches(ManagerRow? row)
    {
        string text = CatalogSearch.Fold(_search.Text).Trim();
        return row != null && (text.Length == 0 || CatalogSearch.Fold($"{row.First} {row.Second} {row.Search}").Contains(text, StringComparison.Ordinal));
    }

    private void Fill(string? key)
    {
        if (_filling) return;
        int before = _list.SelectedIndex;
        _filling = true;
        _list.BeginUpdate();
        _list.Items.Clear();
        ManagerRow[] rows = [.. _all.Where(Matches)];
        _list.Items.AddRange(rows);
        _portfolio?.Fill(rows);
        int at = Array.FindIndex(rows, r => r.Key == key);
        _list.SelectedIndex = at >= 0 ? at : Math.Min(Math.Max(0, before), rows.Length - 1);
        _list.EndUpdate();
        _filling = false;
        ShowSelected();
    }

    private void ShowSelected()
    {
        var row = Selected;
        if (row == null && _all.Count > 0)
        {
            var nothing = new ReportText();
            nothing.Title("Nic nenalezeno"); nothing.Text("Hledanému textu nic neodpovídá.");
            _detail.Show(nothing);
        }
        else _detail.Show(_describe(row?.Item));
        ShowCommands();
    }

    private void ShowCommands()
    {
        foreach (var (button, when, _) in _commands)
        {
            button.Visible = Selected is { } row && when(row.Item);
            button.Enabled = _allowed;
            _look.Apply(button, _look.Tokens.Canvas);
        }
        foreach (var control in _filters) control.Enabled = _allowed;
        foreach (var control in _toolOrder) { control.Enabled = _allowed; if (control is FluentButton button) _look.Apply(button, _look.Tokens.Canvas); }
        BarOrder.Keep(_tools, _toolOrder);
        BarOrder.Keep(_actions, [.. _commands.Select(c => c.Button)]);
    }

    /// <summary>While an operation runs, no other one can be started.</summary>
    public void Allow(bool allowed) { if (_allowed == allowed) return; _allowed = allowed; ShowCommands(); }

    public void FocusList()
    {
        if (_portfolio != null && _portfolio.Controls.OfType<Button>().FirstOrDefault() is { } first) first.Focus();
        else if (_list.Visible && _list.Items.Count > 0) _list.Focus();
        else _search.Focus();
    }

    private void DrawRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var row = (ManagerRow)_list.Items[e.Index];
        if (row.Item is TagInfo tag)
        {
            using var fill = new SolidBrush(e.State.HasFlag(DrawItemState.Selected) ? _look.Tokens.Raised : _look.Tokens.Canvas);
            e.Graphics.FillRectangle(fill, e.Bounds);
            int pad = LogicalToDeviceUnits(10), h = LogicalToDeviceUnits(28);
            var box = new Rectangle(e.Bounds.X + pad, e.Bounds.Y + (e.Bounds.Height - h) / 2, Math.Max(1, e.Bounds.Width - LogicalToDeviceUnits(128)), h);
            TagPaint.DrawTags(e.Graphics, box, [tag.Name], _ => row.Look ?? TagStyle.None, _look, _list.Font, false);
            TextRenderer.DrawText(e.Graphics, row.Second, _list.Font, new Rectangle(box.Right, box.Y, e.Bounds.Right - box.Right - pad, h), _look.Tokens.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
            e.DrawFocusRectangle();
            return;
        }
        RowPaint.Draw(e, _list, _look, row.First, row.Second, _bold);
    }

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        _portfolio?.Apply(look);
        var tokens = look.Tokens;
        foreach (Control surface in (Control[])[this, _rows, _top, _tools, _split.First, _split.Second, _pane, _actions, _list]) surface.BackColor = tokens.Canvas;
        _list.ForeColor = tokens.Text;
        _search.Accent = look.Accent; _search.BackColor = tokens.Raised; _search.ForeColor = tokens.Text;
        if (_list.IsHandleCreated) ReportView.Scrollbars(_list, look.Dark);
        _split.ApplyTheme(tokens, look.Accent);
        _detail.ApplyTheme(tokens, look.Ink, look.Dark);
        ShowCommands();
        _list.Invalidate();
    }

    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) _bold.Dispose(); }
}

/// <summary>
/// The order of the controls in a bar. Windows Forms takes over the order in which the windows of hidden controls appear
/// later, so a bar with optional buttons would be shuffled by the first one that is shown.
/// </summary>
internal static class BarOrder
{
    public static void Keep(Control bar, params IReadOnlyList<Control> order)
    {
        for (int i = 0; i < order.Count; i++) if (bar.Controls.GetChildIndex(order[i]) != i) bar.Controls.SetChildIndex(order[i], i);
    }
}

/// <summary>A tag in its stored colours. What is not stored comes from the theme.</summary>
internal static class TagPaint
{
    internal static string Caption(string name, TagStyle style)
    {
        // GDI font linking covers Segoe UI Symbol and Emoji. Never let a control or private glyph hide the name.
        var icon = style.Icon;
        foreach (Rune rune in icon.EnumerateRunes())
            if (Rune.GetUnicodeCategory(rune) is System.Globalization.UnicodeCategory.OtherNotAssigned or
                System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.PrivateUse)
                return "•  " + name;
        return icon.Length == 0 ? name : icon + "  " + name;
    }

    /// <summary>What <see cref="DrawTags"/> takes when every tag fits on one line.</summary>
    internal static int WidthOf(string[] names, Func<string, TagStyle> styleOf, Font font, int height)
    {
        int gap = Math.Max(3, height / 4);
        return names.Sum(n => TextRenderer.MeasureText(Caption(n, styleOf(n)), font).Width + 2 * gap) + Math.Max(0, names.Length - 1) * gap;
    }

    internal static int DrawTags(Graphics? g, Rectangle box, string[] names, Func<string, TagStyle> styleOf,
        DialogTheme look, Font font, bool wrap)
    {
        int x = box.X, y = box.Y, gap = Math.Max(3, box.Height / 4);
        for (int i = 0; i < names.Length; i++)
        {
            TagStyle style = styleOf(names[i]);
            string caption = Caption(names[i], style);
            int width = Math.Min(box.Width, TextRenderer.MeasureText(caption, font).Width + 2 * gap);
            if (wrap && x + width > box.Right) { x = box.X; y += box.Height + gap; }
            // Room for the number of the rest is needed only when the rest does not fit.
            if (!wrap && x + width + (i + 1 < names.Length && x + WidthOf(names[i..], styleOf, font, box.Height) > box.Right ? 2 * box.Height : 0) > box.Right)
            {
                // Not even the first one fits whole: shortened it still says more than a number alone.
                int room = box.Right - x - gap - 2 * box.Height;
                if (i == 0 && room >= 2 * box.Height)
                {
                    if (g != null) Draw(g, new(x, y, room, box.Height), caption, style, look, font);
                    x += room + gap; i++;
                }
                caption = "+" + (names.Length - i);
                if (g != null) Draw(g, new(x, y, Math.Min(box.Right - x, 2 * box.Height), box.Height), caption, TagStyle.None, look, font);
                break;
            }
            if (g != null) Draw(g, new(x, y, width, box.Height), caption, style, look, font);
            x += width + gap;
        }
        return names.Length == 0 ? 0 : y - box.Y + box.Height;
    }

    private static double Luminance(Color color)
    {
        static double Linear(double c) => c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        return .2126 * Linear(color.R / 255d) + .7152 * Linear(color.G / 255d) + .0722 * Linear(color.B / 255d);
    }

    public static void Draw(Graphics graphics, Rectangle box, string text, TagStyle style, DialogTheme look, Font font)
    {
        Color Of(string? color, Color other) => color == null ? other : ColorTranslator.FromHtml(color);
        // A stored background without a stored text has to stay readable in both themes.
        if (box.Width < 4 || box.Height < 4) return;
        var bg = Of(style.Color, look.Tokens.Raised);
        var ink = Of(style.Text, look.Tokens.Text);
        double a = Luminance(bg) + .05, b = Luminance(ink) + .05;
        if (Math.Max(a, b) / Math.Min(a, b) < 4.5) ink = a > .229 ? Color.Black : Color.White;
        var mode = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = GalleryView.Round(new(box.X, box.Y, box.Width - 1, box.Height - 1), Math.Min(box.Width, box.Height) / 4))
        {
            using var fill = new SolidBrush(Of(style.Color, look.Tokens.Raised));
            using var edge = new Pen(Of(style.Border, look.Tokens.Border));
            graphics.FillPath(fill, shape);
            graphics.DrawPath(edge, shape);
        }
        graphics.SmoothingMode = mode;
        const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        if (style.Shadow != null) TextRenderer.DrawText(graphics, text, font, new Rectangle(box.X + 1, box.Y + 1, box.Width, box.Height), Of(style.Shadow, Color.Black), flags);
        TextRenderer.DrawText(graphics, text, font, box, ink, flags);
    }
}
