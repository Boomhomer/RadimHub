using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using RadimHub.Controls;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Harvester.UI;

internal enum Tone { Normal, Good, Warning, Bad, Muted, Active }

/// <summary>Colours of the module in one theme; high contrast takes the colours of the system.</summary>
internal sealed record HarvesterLook(bool Dark)
{
    public static bool Contrast => SystemInformation.HighContrast;
    public ControlTokens Tokens { get; } = Contrast
        ? new(SystemColors.Window, SystemColors.Window, SystemColors.Window, SystemColors.WindowText, SystemColors.WindowText, SystemColors.WindowText, SystemColors.WindowText)
        : ControlTokens.For(Dark);
    public Color Accent { get; } = Contrast ? SystemColors.Highlight : ModuleIdentity.For(HarvesterModule.Id).AccentFor(Dark);
    /// <summary>The bright accent of the dark theme needs dark text.</summary>
    public Color OnAccent { get; } = Contrast ? SystemColors.HighlightText : Dark ? ControlTokens.Dark.Canvas : Color.White;

    public Color Ink(Tone tone) => Contrast ? SystemColors.WindowText : tone switch
    {
        Tone.Good => Dark ? Color.FromArgb(97, 211, 148) : Color.FromArgb(24, 112, 66),
        Tone.Warning => Dark ? Color.FromArgb(246, 184, 86) : Color.FromArgb(148, 84, 0),
        Tone.Bad => Tokens.Error, Tone.Muted => Tokens.Muted, Tone.Active => Accent, _ => Tokens.Text
    };

    public void Apply(FluentButton button)
    {
        button.Accent = Accent;
        button.BackColor = button.Primary ? Accent : Tokens.Raised;
        button.ForeColor = button.Primary ? OnAccent : Tokens.Text;
        button.Invalidate();
    }

    public static Color Mix(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100, (a.G * (100 - percent) + b.G * percent) / 100, (a.B * (100 - percent) + b.B * percent) / 100);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(nint window, string? app, string? id);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    public void TitleBar(Form form)
    {
        int dark = Dark && !Contrast ? 1 : 0;
        _ = DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
    }

    public void ScrollBars(Control control)
    {
        if (control.IsHandleCreated) _ = SetWindowTheme(control.Handle, Contrast ? null : Dark ? "DarkMode_Explorer" : "Explorer", null);
    }
}

internal static class Czech
{
    public static string Products(int n) => $"{n} {(n == 1 ? "produkt" : n is >= 2 and <= 4 ? "produkty" : "produktů")}";
    public static string Of(int n) => $"{n} {(n == 1 ? "obrázku" : "obrázků")}";
    public static string Images(int n) => $"{n} {(n == 1 ? "obrázek" : n is >= 2 and <= 4 ? "obrázky" : "obrázků")}";
}

/// <summary>A button without a frame for a minor action; it gets a surface under the mouse and with the focus.</summary>
internal sealed class QuietButton : FluentButton
{
    protected override void OnPaint(PaintEventArgs e)
    {
        if (HarvesterLook.Contrast) { base.OnPaint(e); return; }
        Color back = Parent?.BackColor ?? BackColor;
        e.Graphics.Clear(back);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var round = new Size(LogicalToDeviceUnits(8), LogicalToDeviceUnits(8));
        var box = new Rectangle(1, 1, Width - 3, Height - 3);
        if (Enabled && (Hovered || Pressed)) using (var fill = new SolidBrush(HarvesterLook.Mix(back, Accent, Pressed ? 28 : 16))) e.Graphics.FillRoundedRectangle(fill, box, round);
        if (Focused && ShowFocusCues) using (var pen = new Pen(Accent, LogicalToDeviceUnits(2))) e.Graphics.DrawRoundedRectangle(pen, box, round);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? ForeColor : HarvesterLook.Mix(back, ForeColor, 40),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>A filter of the list in the sidebar with the number of its products.</summary>
internal sealed class FilterItem : FluentButton
{
    private HarvesterLook _look = new(true);

    public FilterItem()
    {
        Height = 38;
        Margin = new(0, 0, 0, 4);
        UseMnemonic = false;
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 10);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Count { get; set { field = value; AccessibleName = $"{Text}: {value}"; Invalidate(); } } = -1;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsSelected { get; set { field = value; AccessibleDescription = value ? "Zobrazený filtr" : null; Invalidate(); } }

    public void ApplyTheme(HarvesterLook look) { _look = look; look.Apply(this); BackColor = look.Tokens.Panel; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(_look.Tokens.Panel);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int Px(int value) => LogicalToDeviceUnits(value);
        var box = new Rectangle(1, 1, Width - 3, Height - 3);
        var round = new Size(Px(8), Px(8));
        if (IsSelected || Hovered) using (var fill = new SolidBrush(_look.Tokens.Raised)) g.FillRoundedRectangle(fill, box, round);
        if (Focused && ShowFocusCues || IsSelected && HarvesterLook.Contrast) using (var pen = new Pen(_look.Accent, Px(2))) g.DrawRoundedRectangle(pen, box, round);
        if (IsSelected) using (var bar = new SolidBrush(_look.Accent)) g.FillRectangle(bar, Px(4), Px(8), Px(3), Height - Px(16));
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        string count = Count.ToString();
        int side = Px(14), number = TextRenderer.MeasureText(count, Font, Size.Empty, flags).Width;
        TextRenderer.DrawText(g, Text, Font, new Rectangle(side, 0, Width - 2 * side - number - Px(6), Height), _look.Tokens.Text, flags);
        TextRenderer.DrawText(g, count, Font, new Rectangle(Width - side - number, 0, number, Height), _look.Tokens.Muted, flags);
    }
}

/// <summary>One step of the work. A finished step leads back to its view.</summary>
internal sealed class StepItem : FluentButton
{
    private HarvesterLook _look = new(true);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Current { get; set { field = value; AccessibleDescription = value ? "Právě tady" : null; Invalidate(); } }

    public void ApplyTheme(HarvesterLook look) { _look = look; look.Apply(this); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? _look.Tokens.Canvas);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var box = new Rectangle(1, 1, Width - 3, Height - 3);
        var round = new Size(box.Height, box.Height);
        Color ink = Current ? _look.OnAccent : Enabled ? _look.Ink(Tone.Good) : _look.Tokens.Muted;
        if (Current) using (var fill = new SolidBrush(_look.Accent)) g.FillRoundedRectangle(fill, box, round);
        else
        {
            if (Enabled && Hovered) using (var fill = new SolidBrush(_look.Tokens.Raised)) g.FillRoundedRectangle(fill, box, round);
            using var pen = new Pen(Focused && ShowFocusCues ? _look.Accent : _look.Tokens.Border, Focused && ShowFocusCues ? 2 : 1);
            g.DrawRoundedRectangle(pen, box, round);
        }
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>A thin progress bar in the accent of the module.</summary>
internal sealed class HarvestBar : Control
{
    private HarvesterLook _look = new(true);

    public HarvestBar()
    {
        Name = "HarvesterProgress";
        DoubleBuffered = ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.ProgressBar;
        AccessibleName = "Průběh stahování";
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double Value { get; set { if (field == value) return; field = value; AccessibleDescription = $"{value:P0}"; Invalidate(); } }

    public void ApplyTheme(HarvesterLook look) { _look = look; BackColor = look.Tokens.Canvas; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Bar(Width - 1, HarvesterLook.Contrast ? SystemColors.GrayText : HarvesterLook.Mix(_look.Tokens.Raised, _look.Tokens.Border, 40));
        if (Value > 0) Bar(Math.Max(Height, (int)((Width - 1) * Value)), _look.Accent);

        void Bar(int width, Color color)
        {
            using var brush = new SolidBrush(color);
            e.Graphics.FillRoundedRectangle(brush, new Rectangle(0, 0, width, Height - 1), new Size(Height - 1, Height - 1));
        }
    }
}

/// <summary>The strip below the list: the selected product, its details and what can be done with it.</summary>
internal sealed class DetailStrip : Control
{
    private readonly List<Control> _buttons = [];
    private readonly Font _bold = new("Segoe UI", 9.5f, FontStyle.Bold);
    private readonly ToolTip _tips = new();
    private HarvesterLook _look = new(true);
    private string _title = "", _details = "";

    public DetailStrip()
    {
        Name = "HarvesterDetail";
        DoubleBuffered = ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable, false);
    }

    public string Details => _details;
    public void ApplyTheme(HarvesterLook look)
    {
        _look = look;
        BackColor = look.Tokens.Panel;
        foreach (var button in _buttons.OfType<FluentButton>()) look.Apply(button);
        Invalidate();
    }

    public void Show(string title, string details, params (string Name, string Text, Action Click)[] actions)
    {
        (_title, _details) = (title, details);
        AccessibleName = $"{title} {details}".Trim();
        _tips.SetToolTip(this, details);
        // The same buttons stay, so the focus does not jump while the text changes.
        if (!_buttons.Select(button => (button.Name, button.Text)).SequenceEqual(actions.Select(action => (action.Name, action.Text))))
        {
            foreach (var old in _buttons) old.Dispose();
            _buttons.Clear();
            foreach (var (name, text, _) in actions)
            {
                var button = new FluentButton { Name = name, Text = text, UseMnemonic = false };
                button.Click += (_, _) => ((Action)button.Tag!)();
                _look.Apply(button);
                _buttons.Add(button);
                Controls.Add(button);
            }
        }
        for (int i = 0; i < actions.Length; i++) _buttons[i].Tag = actions[i].Click;
        Parent?.PerformLayout();
        PerformLayout();
        Invalidate();
    }

    private int ButtonWidth(Control button) => TextRenderer.MeasureText(button.Text, button.Font).Width + LogicalToDeviceUnits(26);

    /// <summary>Without enough room for the text beside them the buttons go below it.</summary>
    private bool Stacked(int width) => _buttons.Count > 0 && width - _buttons.Sum(button => ButtonWidth(button) + LogicalToDeviceUnits(8)) < LogicalToDeviceUnits(240);

    public int HeightFor(int width) => LogicalToDeviceUnits(Stacked(width) ? 96 : 64);
    private int TextRight => (_buttons.Count == 0 || Stacked(Width) ? Width : _buttons[0].Left) - LogicalToDeviceUnits(14);
    private int TextHeight => Stacked(Width) ? Height - LogicalToDeviceUnits(46) : Height;

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_buttons is null) return;
        int x = Width - LogicalToDeviceUnits(14), height = LogicalToDeviceUnits(36);
        foreach (var button in Enumerable.Reverse(_buttons))
        {
            int width = ButtonWidth(button);
            button.SetBounds(x - width, Stacked(Width) ? Height - height - LogicalToDeviceUnits(10) : (Height - height) / 2, width, height);
            x -= width + LogicalToDeviceUnits(8);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        var round = new Size(LogicalToDeviceUnits(10), LogicalToDeviceUnits(10));
        using (var fill = new SolidBrush(_look.Tokens.Panel)) g.FillRoundedRectangle(fill, box, round);
        using (var pen = new Pen(_look.Tokens.Border)) g.DrawRoundedRectangle(pen, box, round);
        int left = LogicalToDeviceUnits(16);
        if (_title.Length > 0)
        {
            int width = Math.Min(TextRenderer.MeasureText(_title, _bold).Width, Math.Max(0, (TextRight - left) / 3));
            TextRenderer.DrawText(g, _title, _bold, new Rectangle(left, 0, width, TextHeight), _look.Tokens.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            left += width + LogicalToDeviceUnits(8);
        }
        const TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl;
        var area = new Rectangle(left, LogicalToDeviceUnits(6), Math.Max(1, TextRight - left), TextHeight - LogicalToDeviceUnits(12));
        int text = Math.Min(area.Height, TextRenderer.MeasureText(g, _details, Font, area.Size, flags).Height);
        TextRenderer.DrawText(g, _details, Font, new Rectangle(area.X, area.Y + (area.Height - text) / 2, area.Width, text), _look.Tokens.Text, flags);
    }

    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) { _bold.Dispose(); _tips.Dispose(); } }
}

/// <summary>The card with the products: a header and rows read from the owner, so thousands of them cost nothing.</summary>
internal sealed class ProductTable : Control
{
    internal readonly record struct Cell(string Text, Tone Tone = Tone.Normal);
    internal const TextFormatFlags Flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
    private readonly Func<int, Cell[]> _read;
    private readonly Rows _rows;
    private readonly Label _hint = new() { Name = "HarvesterEmpty", TextAlign = ContentAlignment.MiddleCenter, UseMnemonic = false };
    private HarvesterLook _look = new(true);
    private (string Title, int Width)[] _columns = [("", 100)];
    private int _count;

    public ProductTable(Func<int, Cell[]> read)
    {
        _read = read;
        Name = "HarvesterTable";
        DoubleBuffered = ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable, false);
        _rows = new(this) { Name = "HarvesterProducts", AccessibleName = "Produkty" };
        Controls.AddRange([_hint, _rows]);
        _hint.MouseDown += (_, _) => EmptyClick?.Invoke();
    }

    public ListView List => _rows;
    public event Action? EmptyClick;
    private int Px(int value) => LogicalToDeviceUnits(value);
    private int HeaderHeight => Px(38);

    /// <summary>The columns with their share of the width; a text of a row is in the same order.</summary>
    public void SetColumns(params (string Title, int Width)[] columns)
    {
        if (_columns.SequenceEqual(columns)) return;
        _columns = columns;
        _rows.SetColumns(columns.Select(column => column.Title));
        PerformLayout();
        Invalidate();
    }

    public void Show(int count, string hint)
    {
        _hint.Text = hint;
        _hint.Visible = count == 0;
        _rows.Visible = count > 0;
        _rows.SelectedIndices.Clear();
        // More rows need the higher list first, otherwise Windows adds scroll bars that stay.
        bool more = count > _count;
        _count = count;
        if (more) ArrangeRows();
        _rows.VirtualListSize = count;
        ArrangeRows();
        _rows.Invalidate();
        Invalidate();
    }

    public void Update(int row) { if (row < _rows.VirtualListSize && _rows.IsHandleCreated) _rows.RedrawItems(row, row, true); }

    public void ApplyTheme(HarvesterLook look)
    {
        _look = look;
        BackColor = look.Tokens.Canvas;
        _rows.BackColor = _hint.BackColor = look.Tokens.Panel;
        _rows.ForeColor = look.Tokens.Text;
        _hint.ForeColor = look.Tokens.Muted;
        look.ScrollBars(_rows);
        Invalidate(true);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_rows is null) return;
        ArrangeRows();
    }

    private void ArrangeRows()
    {
        int free = Math.Max(1, Height - HeaderHeight - Px(8)), row = _rows.RowHeight, before = _rows.Height;
        _hint.Bounds = new(1, HeaderHeight, Math.Max(1, Width - 2), free);
        // The last visible row is never cut. A list that fits ends with its last row, because Windows draws lines of columns below it.
        int all = _count * row;
        _rows.Place(_hint.Bounds with { Height = all > free ? free > row ? free / row * row : free : Math.Max(1, all) });
        // A shorter list keeps the chosen product in view.
        if (_rows.Height < before && _rows.IsHandleCreated && _rows.SelectedIndices.Count == 1) _rows.EnsureVisible(_rows.SelectedIndices[0]);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var frame = new Pen(_look.Tokens.Border);
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var fill = new SolidBrush(_look.Tokens.Panel)) g.FillRoundedRectangle(fill, box, new Size(Px(10), Px(10)));
        g.DrawRoundedRectangle(frame, box, new Size(Px(10), Px(10)));
        g.SmoothingMode = SmoothingMode.None;
        if (_rows.VirtualListSize == 0) return;
        g.DrawLine(frame, 0, HeaderHeight - 1, Width, HeaderHeight - 1);
        int x = 1;
        for (int i = 0; i < _columns.Length; i++)
        {
            TextRenderer.DrawText(g, _columns[i].Title, Font, new Rectangle(x + Px(14), 0, Math.Max(0, _rows.Columns[i].Width - Px(18)), HeaderHeight), _look.Tokens.Muted, Flags);
            x += _rows.Columns[i].Width;
        }
    }

    private sealed class Rows : ListView
    {
        private readonly ProductTable _table;
        private readonly ImageList _metrics = new(); // gives the row its height
        private bool _arranging;

        public Rows(ProductTable table)
        {
            _table = table;
            View = View.Details;
            HeaderStyle = ColumnHeaderStyle.None;
            BorderStyle = BorderStyle.None;
            FullRowSelect = MultiSelect = OwnerDraw = VirtualMode = DoubleBuffered = true;
            HideSelection = false;
            SmallImageList = _metrics;
        }

        public void SetColumns(IEnumerable<string> titles) { Columns.Clear(); foreach (string title in titles) Columns.Add(title); }

        protected override void OnRetrieveVirtualItem(RetrieveVirtualItemEventArgs e)
        {
            var cells = _table._read(e.ItemIndex).Select(cell => cell.Text).ToList();
            while (cells.Count < Columns.Count) cells.Add("");
            e.Item = new ListViewItem([.. cells]);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); _table._look.ScrollBars(this); Measure(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Measure(); }
        protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); Measure(); }
        protected override void OnClientSizeChanged(EventArgs e) { base.OnClientSizeChanged(e); Arrange(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        /// <summary>The native row is a pixel higher than its image.</summary>
        internal int RowHeight => _metrics.ImageSize.Height + 1;

        private void Measure()
        {
            int height = Math.Min(256, Math.Max(LogicalToDeviceUnits(36), TextRenderer.MeasureText("Áy", Font).Height + LogicalToDeviceUnits(12)));
            if (_metrics.ImageSize.Height != height) _metrics.ImageSize = new(1, height);
            _table?.ArrangeRows();
        }

        /// <summary>Windows stops drawing the rows of a scrolled list that gets higher, so it grows from the top and then scrolls back.</summary>
        internal void Place(Rectangle bounds)
        {
            int top = IsHandleCreated && bounds.Height > Height && VirtualListSize > 0 ? TopItem?.Index ?? 0 : 0;
            if (top > 0) EnsureVisible(0);
            Arrange(bounds.Size, true);
            Bounds = bounds;
            Arrange();
            if (top == 0) return;
            EnsureVisible(VirtualListSize - 1);
            EnsureVisible(Math.Min(top, VirtualListSize - 1));
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetStyle(nint window, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetStyle(nint window, int index, int value);

        protected override void WndProc(ref Message m)
        {
            // The columns always fit, but Windows keeps the horizontal scroll bar it adds before they get narrower.
            const int calculateSize = 0x0083, style = -16, horizontal = 0x00100000;
            if (m.Msg == calculateSize && GetStyle(m.HWnd, style) is int current && (current & horizontal) != 0) _ = SetStyle(m.HWnd, style, current & ~horizontal);
            base.WndProc(ref m);
        }

        /// <summary>The columns fill the width exactly, so no horizontal scroll bar appears.</summary>
        private void Arrange() => Arrange(Size, false);
        private void Arrange(Size size, bool narrower)
        {
            if (_arranging || _table is null || Columns.Count != _table._columns.Length) return;
            _arranging = true;
            try
            {
                int width = size.Width - (_table._count * RowHeight > size.Height ? SystemInformation.GetVerticalScrollBarWidthForDpi(DeviceDpi) : 0);
                if (narrower && width >= Columns.Cast<ColumnHeader>().Sum(column => column.Width)) return;
                int total = _table._columns.Sum(column => column.Width), left = width;
                for (int i = 0; i < Columns.Count; i++)
                {
                    int next = i == Columns.Count - 1 ? left : width * _table._columns[i].Width / total;
                    left -= next;
                    if (Columns[i].Width != next) Columns[i].Width = Math.Max(1, next);
                }
                _table.Invalidate();
            }
            finally { _arranging = false; }
        }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            var look = _table._look;
            var cells = _table._read(e.ItemIndex);
            bool selected = SelectedIndices.Contains(e.ItemIndex), contrast = HarvesterLook.Contrast;
            Color fill = !selected ? look.Tokens.Panel : contrast ? SystemColors.Highlight : HarvesterLook.Mix(look.Tokens.Panel, look.Accent, Focused ? 20 : 12);
            var cell = e.Bounds with { Width = Columns[e.ColumnIndex].Width };
            using (var brush = new SolidBrush(fill)) e.Graphics.FillRectangle(brush, cell);
            using (var rule = new Pen(look.Tokens.Border)) e.Graphics.DrawLine(rule, cell.Left, cell.Bottom - 1, cell.Right, cell.Bottom - 1);
            if (e.ColumnIndex >= cells.Length) return;
            var (text, tone) = cells[e.ColumnIndex];
            int pad = LogicalToDeviceUnits(14);
            TextRenderer.DrawText(e.Graphics, text, Font, new Rectangle(cell.X + pad, cell.Y, Math.Max(0, cell.Width - pad - pad / 3), cell.Height),
                selected && contrast ? SystemColors.HighlightText : look.Ink(tone), Flags);
        }

        protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) _metrics.Dispose(); }
    }
}
