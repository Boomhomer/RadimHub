using RadimHub.Controls;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class ExplorerUi
{
    public static FluentButton Button(string text, string name, int width = 136, bool primary = false) => new()
    {
        Text = text, AccessibleName = text, Name = name, Width = width, Height = ControlTokens.Height,
        Primary = primary, Margin = new(0, 0, 6, 4)
    };

    public static FluentComboBox Choice(string name, string accessibleName) => new()
    {
        Name = name, AccessibleName = accessibleName, DropDownStyle = ComboBoxStyle.DropDownList,
        Dock = DockStyle.Fill, Margin = new(0, 0, 8, 5), Height = ControlTokens.Height
    };

    public static FlowLayoutPanel Actions() => new()
    {
        Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new(0, 0, 0, 4)
    };

    public static Label Label(string text) => new()
    {
        Text = text, AutoSize = true, UseMnemonic = false, Margin = new(0, 4, 0, 5)
    };

    public static TableLayoutPanel FormFields() => new()
    {
        AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, ColumnCount = 2,
        ColumnStyles = { new ColumnStyle(SizeType.Absolute, 182), new ColumnStyle(SizeType.Percent, 100) }
    };

    public static void Field(TableLayoutPanel fields, string label, Control control)
    {
        int row = fields.RowCount++;
        fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        fields.Controls.Add(Label(label), 0, row);
        if (control is not System.Windows.Forms.Label)
        {
            control.Dock = DockStyle.Top;
            control.Margin = new(0, 0, 0, 7);
            control.AccessibleName ??= label;
        }
        fields.Controls.Add(control, 1, row);
    }

    public static FluentTextBox TextBox(string name, string? text = null, int maxLength = 8192, int height = ControlTokens.Height) => new()
    {
        Name = name, Text = text, MaxLength = maxLength, Multiline = height > ControlTokens.Height,
        Height = height, ScrollBars = height > ControlTokens.Height ? ScrollBars.Vertical : ScrollBars.None
    };

    public static TableLayoutPanel Rows(params (Control Control, bool Fill)[] items)
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = Padding.Empty };
        panel.ColumnStyles.Add(new(SizeType.Percent, 100));
        foreach (var (item, fill) in items)
        {
            panel.RowStyles.Add(new(fill ? SizeType.Percent : SizeType.AutoSize, fill ? 100 : 0));
            panel.Controls.Add(item, 0, panel.RowCount++);
        }
        return panel;
    }

    public static string[] Lines(string value) => value.Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public static TabPage Tab(string title, Control content, bool scroll = false)
    {
        var page = new TabPage(title) { Padding = new(12), AutoScroll = scroll };
        page.Controls.Add(content);
        return page;
    }

    public static Form Dialog(Control parent, string title, Size size)
    {
        var dialog = new Form
        {
            Text = title, ClientSize = size, StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false,
            AutoScaleDimensions = new(96, 96), AutoScaleMode = AutoScaleMode.Dpi, Font = parent.Font, Padding = new(14)
        };
        FitDialog(dialog, parent, new Size(540, 405));
        return dialog;
    }

    public static void FitDialog(Form dialog, Control parent, Size minimum)
    {
        dialog.Shown += (_, _) => Fit();
        dialog.DpiChanged += (_, _) => dialog.BeginInvoke(Fit);
        void Fit()
        {
            var area = Screen.FromControl(dialog.IsHandleCreated ? dialog : parent).WorkingArea;
            dialog.MinimumSize = new(Math.Min(area.Width, dialog.LogicalToDeviceUnits(minimum.Width)),
                Math.Min(area.Height, dialog.LogicalToDeviceUnits(minimum.Height)));
            int width = Math.Min(area.Width, dialog.Width), height = Math.Min(area.Height, dialog.Height);
            if (dialog.WindowState == FormWindowState.Normal)
                dialog.Bounds = new Rectangle(Math.Clamp(dialog.Left, area.Left, area.Right - width),
                    Math.Clamp(dialog.Top, area.Top, area.Bottom - height), width, height);
        }
    }

    public static void Theme(Control control, bool dark)
    {
        ControlTokens colors = ControlTokens.For(dark);
        var identity = ModuleIdentity.For(XmlFeedExplorerModule.Id);
        Apply(control);
        void Apply(Control area)
        {
            area.BackColor = area is System.Windows.Forms.Button or TextBoxBase or ListControl or TabPage or NumericUpDown or TreeView ? colors.Panel : colors.Canvas;
            area.ForeColor = colors.Text;
            if (area is IAccentControl themed) themed.Accent = identity.AccentFor(dark);
            if (area is FluentButton { Primary: true } primary)
            {
                primary.Accent = dark ? identity.Accent : identity.LightInk;
                primary.ForeColor = dark ? Color.Black : Color.White;
            }
            if (area is DataGridView grid)
            {
                grid.BackgroundColor = colors.Panel;
                grid.GridColor = colors.Border;
                grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
                grid.DefaultCellStyle.BackColor = colors.Panel;
                grid.DefaultCellStyle.ForeColor = colors.Text;
                grid.DefaultCellStyle.SelectionBackColor = Selection(colors, identity.AccentFor(dark));
                grid.DefaultCellStyle.SelectionForeColor = colors.Text;
                grid.ColumnHeadersDefaultCellStyle.BackColor = colors.Raised;
                grid.ColumnHeadersDefaultCellStyle.ForeColor = colors.Text;
                grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = colors.Raised;
                grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = colors.Text;
            }
            if (area is TreeView { DrawMode: TreeViewDrawMode.Normal } tree)
            {
                tree.DrawMode = TreeViewDrawMode.OwnerDrawText;
                tree.DrawNode += DrawNode;
                tree.GotFocus += (_, _) => tree.Invalidate();
                tree.LostFocus += (_, _) => tree.Invalidate();
            }
            if (area is ListBox { DrawMode: DrawMode.Normal } list && area is not CheckedListBox)
            {
                list.DrawMode = DrawMode.OwnerDrawFixed;
                list.DrawItem += DrawListItem;
            }
            if (area.ContextMenuStrip is { } menu) ThemeMenu(menu, dark);
            foreach (Control child in area.Controls) Apply(child);
            area.Invalidate();
        }
    }

    private static Color Selection(ControlTokens colors, Color accent) => Color.FromArgb(
        (colors.Raised.R * 7 + accent.R) / 8, (colors.Raised.G * 7 + accent.G) / 8, (colors.Raised.B * 7 + accent.B) / 8);

    private static (ControlTokens Colors, Color Accent) Ink(Control area)
    {
        bool dark = area.BackColor.GetBrightness() < .5f;
        return (ControlTokens.For(dark), ModuleIdentity.For(XmlFeedExplorerModule.Id).AccentFor(dark));
    }

    private static void DrawNode(object? sender, DrawTreeNodeEventArgs e)
    {
        if (sender is not TreeView tree || e.Bounds.IsEmpty || e.Node is null) return;
        if (SystemInformation.HighContrast) { e.DrawDefault = true; return; }
        var (colors, accent) = Ink(tree);
        bool selected = e.Node.IsSelected;
        Color background = selected ? Selection(colors, accent) : tree.BackColor;
        using var fill = new SolidBrush(background);
        e.Graphics.FillRectangle(fill, e.Bounds);
        TextRenderer.DrawText(e.Graphics, e.Node.Text, tree.Font, e.Bounds, tree.Enabled ? colors.Text : colors.Muted,
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
        if (selected && tree.Focused) ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, accent, background);
    }

    private static void DrawListItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ListBox list || e.Index < 0) return;
        var (colors, accent) = Ink(list);
        bool selected = (e.State & DrawItemState.Selected) != 0;
        Color background = SystemInformation.HighContrast ? e.BackColor : selected ? Selection(colors, accent) : list.BackColor;
        using var fill = new SolidBrush(background);
        e.Graphics.FillRectangle(fill, e.Bounds);
        TextRenderer.DrawText(e.Graphics, list.GetItemText(list.Items[e.Index]), e.Font, e.Bounds,
            SystemInformation.HighContrast ? e.ForeColor : list.Enabled ? colors.Text : colors.Muted,
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
        e.DrawFocusRectangle();
    }

    public static void ThemeMenu(ContextMenuStrip menu, bool dark)
    {
        if (SystemInformation.HighContrast) return;
        var colors = ControlTokens.For(dark);
        if (menu.Renderer is not ToolStripProfessionalRenderer { ColorTable: MenuColors pal } || pal.Palette != colors)
            menu.Renderer = new ToolStripProfessionalRenderer(new MenuColors(colors, ModuleIdentity.For(XmlFeedExplorerModule.Id).AccentFor(dark)));
        SetItems(menu.Items);
        menu.BackColor = colors.Panel;
        menu.ForeColor = colors.Text;

        void SetItems(ToolStripItemCollection items)
        {
            foreach (ToolStripItem item in items)
            {
                item.ForeColor = colors.Text;
                if (item is ToolStripDropDownItem child) SetItems(child.DropDownItems);
            }
        }
    }

    private sealed class MenuColors(ControlTokens colors, Color accent) : ProfessionalColorTable
    {
        public ControlTokens Palette => colors;
        public override Color ToolStripDropDownBackground => colors.Panel;
        public override Color ImageMarginGradientBegin => colors.Panel;
        public override Color ImageMarginGradientMiddle => colors.Panel;
        public override Color ImageMarginGradientEnd => colors.Panel;
        public override Color MenuItemSelected => Selection(colors, accent);
        public override Color MenuItemBorder => accent;
        public override Color MenuBorder => colors.Border;
        public override Color SeparatorDark => colors.Border;
        public override Color SeparatorLight => colors.Panel;
    }

    /// <summary>Zrušení je na kartě vidět jen během běhu; jinak ho nese stavový řádek a Úlohy.</summary>
    public static void Running(Control cancel, bool running, bool enabled = true)
    {
        cancel.Visible = running;
        cancel.Enabled = running && enabled;
    }

    public static void ColumnKeys(DataGridView grid, params string[] keys)
    {
        for (int i = 0; i < keys.Length; i++) grid.Columns[i].Name = keys[i];
    }
}

/// <summary>
/// Sloupec tabulky. Technický sloupec (např. zkrácený identifikátor generace) je ve výchozím stavu skrytý;
/// uživatel ho zapne v nabídce záhlaví sloupců, pokud má tabulka pojmenované sloupce.
/// </summary>
internal sealed record ExplorerColumn<T>(string Header, int Width, Func<T, string> Value, Func<T, IComparable?>? Sort = null,
    bool Technical = false);

/// <summary>Akce nad řádkem tabulky. Nabídka ji zobrazí vždy, <see cref="Available"/> určuje, zda je povolená.</summary>
internal sealed record GridCommand(string Text, string Name, Action Run, Func<bool>? Available = null)
{
    public bool Ready => Available?.Invoke() ?? true;
}

/// <summary>
/// Dočítání při posunu místo stránkování: když je poslední načtený řádek (téměř) vidět, zavolá se
/// <c>more</c>. Sekce v něm sama ověří, zda další data existují a zda zrovna neběží jiná operace;
/// po skončení operace zavolá <see cref="Check"/>, aby se dočetlo i bez dalšího posunu.
/// </summary>
internal static class GridPaging
{
    private const int Margin = 3;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridView, Action> Checks = new();

    public static void LoadOnScroll(DataGridView grid, Action more)
    {
        void Run() { if (NearEnd(grid)) more(); }
        Checks.AddOrUpdate(grid, Run);
        grid.Scroll += (_, e) => { if (e.ScrollOrientation == ScrollOrientation.VerticalScroll) Run(); };
        grid.SizeChanged += (_, _) => Run();
        grid.VisibleChanged += (_, _) => Run();
        grid.CurrentCellChanged += (_, _) => Run();
    }

    /// <summary>Po načtení nebo dokončení operace znovu ověří, zda je potřeba dočíst další data.</summary>
    public static void Check(DataGridView grid)
    {
        if (!grid.IsHandleCreated || grid.IsDisposed || !Checks.TryGetValue(grid, out var run)) return;
        grid.BeginInvoke(() => { if (!grid.IsDisposed) run(); });
    }

    private static bool NearEnd(DataGridView grid) =>
        grid.IsHandleCreated && grid.Visible && grid.RowCount > 0 &&
        Math.Max(0, grid.FirstDisplayedScrollingRowIndex) + grid.DisplayedRowCount(true) >= grid.RowCount - Margin;
}

/// <summary>Kontextová nabídka tabulky: příkazy nahoře, kopírování dole, dostupnost se vyhodnotí při otevření.</summary>
internal static class GridMenu
{
    public static void Commands(DataGridView grid, GridCommand[] commands, bool bold)
    {
        var menu = Menu(grid);
        int at = 0;
        foreach (var command in commands)
        {
            var item = new ToolStripMenuItem(command.Text) { Name = command.Name, Tag = (Func<bool>)(() => command.Ready) };
            item.Click += (_, _) => { if (command.Ready) command.Run(); };
            menu.Items.Insert(at++, item);
        }
        if (at > 0 && at < menu.Items.Count && menu.Items[at] is not ToolStripSeparator) menu.Items.Insert(at, new ToolStripSeparator());
        if (bold && at > 0) menu.Items[0].Font = new Font(menu.Font, FontStyle.Bold);
    }

    public static void Copy(DataGridView grid, string name, Action copy, string text = "Kopírovat výběr")
    {
        var menu = Menu(grid);
        if (menu.Items.Count > 0) menu.Items.Add(new ToolStripSeparator());
        var item = new ToolStripMenuItem(text) { Name = name, ShortcutKeyDisplayString = "Ctrl+C" };
        item.Click += (_, _) => copy();
        menu.Items.Add(item);
        grid.KeyDown += (_, e) => { if (e.Control && e.KeyCode == Keys.C) { e.SuppressKeyPress = true; copy(); } };
    }

    private static ContextMenuStrip Menu(DataGridView grid)
    {
        if (grid.ContextMenuStrip is { } menu) return menu;
        menu = new ContextMenuStrip();
        menu.Opening += (_, _) =>
        {
            // Stejné písmo jako tabulka (zděděné až po vložení do okna), aby nabídka nebyla drobnější než obsah.
            if (!Equals(menu.Font, grid.Font))
            {
                menu.Font = grid.Font;
                foreach (ToolStripItem item in menu.Items)
                    if (item.Font.Bold) item.Font = new Font(grid.Font, FontStyle.Bold);
            }
            foreach (ToolStripItem item in menu.Items)
                if (item.Tag is Func<bool> ready) item.Enabled = ready();
        };
        grid.ContextMenuStrip = menu;
        grid.Disposed += (_, _) => menu.Dispose();
        return menu;
    }
}

// WinForms supplies a native accessible table. Only visible values are formatted by the virtual grid.
internal sealed class ExplorerGrid<T> : DataGridView
{
    private readonly Func<T, Guid> _identity;
    private readonly ExplorerColumn<T>[] _columns;
    private readonly Func<T, bool, Color?>? _stateInk;
    private T[] _input = [], _rows = [];
    private int _sort = -1;
    private bool _descending;
    private bool _dark;
    private bool _replacing;

    public ExplorerGrid(string name, string accessibleName, Func<T, Guid> identity, ExplorerColumn<T>[] columns,
        Func<T, bool, Color?>? stateInk = null)
    {
        _identity = identity;
        _columns = columns;
        _stateInk = stateInk;
        Name = name;
        AccessibleName = accessibleName;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        VirtualMode = true;
        ReadOnly = true;
        AllowUserToAddRows = AllowUserToDeleteRows = AllowUserToResizeRows = false;
        AllowUserToOrderColumns = true;
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        RowHeadersVisible = false;
        EnableHeadersVisualStyles = false;
        ColumnHeadersHeight = 31;
        RowTemplate.Height = 29;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        BorderStyle = BorderStyle.FixedSingle;
        DoubleBuffered = true;
        foreach (var column in columns)
            Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = column.Header, Width = column.Width, SortMode = DataGridViewColumnSortMode.Programmatic,
                Visible = !column.Technical
            });
        CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _rows.Length)
                e.Value = _columns[e.ColumnIndex].Value(_rows[e.RowIndex]);
        };
        CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex == 0 && e.RowIndex >= 0 && e.RowIndex < _rows.Length && _stateInk?.Invoke(_rows[e.RowIndex], _dark) is Color ink)
                e.CellStyle!.ForeColor = e.CellStyle.SelectionForeColor = ink;
        };
        ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || Columns[e.ColumnIndex].SortMode != DataGridViewColumnSortMode.Programmatic) return;
            _descending = _sort == e.ColumnIndex && !_descending;
            _sort = e.ColumnIndex;
            foreach (DataGridViewColumn column in Columns)
                column.HeaderCell.SortGlyphDirection = column.Index != _sort ? SortOrder.None
                    : _descending ? SortOrder.Descending : SortOrder.Ascending;
            Present(SelectionIds());
        };
        CellMouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
            var cell=Rows[e.RowIndex].Cells[Math.Max(0,e.ColumnIndex)];
            if(SelectionMode==DataGridViewSelectionMode.CellSelect)
            {
                if(cell.Selected) return;
                ClearSelection();
                CurrentCell=cell;
                cell.Selected=true;
                return;
            }
            if(Rows[e.RowIndex].Selected) return;
            ClearSelection();
            Rows[e.RowIndex].Selected = true;
            CurrentCell = cell;
        };
    }

    public event EventHandler? SelectionUpdated;
    protected override void OnSelectionChanged(EventArgs e)
    {
        base.OnSelectionChanged(e);
        if (!_replacing) SelectionUpdated?.Invoke(this, e);
    }

    public IReadOnlyList<T> SelectedItems => SelectedRows.Cast<DataGridViewRow>()
        .Where(row => row.Index >= 0 && row.Index < _rows.Length).OrderBy(row => row.Index)
        .Select(row => _rows[row.Index]).ToArray();

    public bool TryItemAt(int index, out T item)
    {
        if (index >= 0 && index < _rows.Length) { item = _rows[index]; return true; }
        item = default!;
        return false;
    }

    private HashSet<Guid> SelectionIds() => SelectedItems.Select(_identity).ToHashSet();

    public void SetRows(T[] rows)
    {
        if (_input.SequenceEqual(rows)) return;
        _input = rows;
        Present(SelectionIds());
    }

    /// <summary>Připojí další dočtené řádky; výběr a pozice posunu zůstanou.</summary>
    public void AppendRows(IReadOnlyCollection<T> rows)
    {
        if (rows.Count == 0) return;
        _input = [.. _input, .. rows];
        Present(SelectionIds());
    }

    public int LoadedCount => _input.Length;

    public void UseTheme(bool dark) { _dark = dark; Invalidate(); }

    private GridCommand? _activate;

    /// <summary>
    /// Přidá příkazy na začátek kontextové nabídky. První příkaz první skupiny je výchozí:
    /// v nabídce je tučně a spustí ho dvojklik nebo Enter na řádku.
    /// </summary>
    public void AddCommands(params GridCommand[] commands)
    {
        GridMenu.Commands(this, commands, bold: _activate == null);
        _activate ??= commands.FirstOrDefault();
    }

    /// <summary>Připojí kopírování výběru do nabídky (za ostatní příkazy) a na Ctrl+C.</summary>
    public void AddCopy(string name, Action copy, string text = "Kopírovat výběr") => GridMenu.Copy(this, name, copy, text);

    protected override void OnCellDoubleClick(DataGridViewCellEventArgs e)
    {
        base.OnCellDoubleClick(e);
        if (e.RowIndex >= 0 && _activate is { Ready: true } command) command.Run();
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Enter && _activate != null && CurrentCell != null)
        {
            if (_activate.Ready) _activate.Run();
            return true;
        }
        return base.ProcessDialogKey(keyData);
    }

    protected override bool ProcessDataGridViewKey(KeyEventArgs e)
    {
        if (e.KeyData == Keys.Enter && _activate != null && CurrentCell != null)
        {
            if (_activate.Ready) _activate.Run();
            return true;
        }
        return base.ProcessDataGridViewKey(e);
    }

    public void SelectId(Guid id)
    {
        int index = Array.FindIndex(_rows, item => _identity(item) == id);
        if (index < 0) return;
        CurrentCell = Rows[index].Cells[0];
        Rows[index].Selected = true;
    }

    private void Present(HashSet<Guid> selection)
    {
        _replacing = true;
        try
        {
            int top = IsHandleCreated && RowCount > 0 ? FirstDisplayedScrollingRowIndex : -1;
            if (_sort >= 0)
            {
                var column = _columns[_sort];
                IComparable? Key(T item) => column.Sort is null ? column.Value(item) : column.Sort(item);
                _rows = (_descending ? _input.OrderByDescending(Key) : _input.OrderBy(Key)).ToArray();
            }
            else _rows = _input;
            RowCount = _rows.Length;
            ClearSelection();
            if (top >= 0 && top < _rows.Length) FirstDisplayedScrollingRowIndex = top;
            for (int i = 0; i < _rows.Length && selection.Count > 0; i++)
                if (selection.Remove(_identity(_rows[i]))) Rows[i].Selected = true;
            Invalidate();
        }
        finally { _replacing = false; }
        SelectionUpdated?.Invoke(this, EventArgs.Empty);
    }
}
