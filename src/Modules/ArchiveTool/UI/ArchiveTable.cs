using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using RadimHub.Controls;

namespace RadimHub.Modules.ArchiveTool.UI;

/// <param name="Width">Logical width; for a filling column its smallest one.</param>
/// <param name="Fill">Share of the free width, 0 for a fixed column.</param>
/// <param name="State">Shows the icon and the colour of the state of the row.</param>
/// <param name="Details">Takes the colour of the state only for an error.</param>
/// <param name="Drop">Order in which columns leave a narrow list, 0 stays always.</param>
internal sealed record TableColumn(string Title, int Width, int Fill = 0, int Drop = 0, bool Right = false, Tone Tone = Tone.Text, bool State = false, bool Details = false);

/// <summary>What a row shows besides its texts: its icon and the colour and icon of its state columns.</summary>
internal sealed record RowLook(string Icon, Tone IconTone = Tone.Accent, Tone State = Tone.Text, string? StateIcon = null);

/// <summary>
/// A list of the module: frame, header, rows and the empty state in its colours. The rows are a native list, also a virtual
/// one; in high contrast the system draws them. The free space under the rows belongs to the background motif.
/// </summary>
internal sealed class ArchiveTable : Control
{
    private readonly TableColumn[] _columns;
    private readonly Rows _rows;
    private readonly WorkspaceBackdrop _backdrop;
    private readonly Font _promptFont = new("Segoe UI", 11.5f, FontStyle.Bold);
    private readonly bool _smallRows;
    private ArchiveLook _look = new(true);
    private Rectangle _promptArea;

    /// <summary>Invitation shown while the list is empty.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string PromptTitle { get; init; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string PromptNote { get; init; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string PromptIcon { get; init; } = ArchiveIcons.Drop;
    /// <summary>A line under the last row, while there is room for it.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string More { get; init; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IconButton[] PromptButtons { get; init { field = value; Controls.AddRange(value); } } = [];
    /// <summary>A click on a header sorts; without it the header is only a caption.</summary>
    public event Action<int>? HeaderClicked;
    private int _sortColumn = -1;
    private bool _sortDescending;

    public ArchiveTable(string name, string caption, bool isVirtual, bool smallRows, params TableColumn[] columns)
    {
        _columns = columns;
        _smallRows = smallRows;
        Name = name + "Frame";
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable, false);
        _rows = new(this, isVirtual) { Name = name, AccessibleName = caption, TabIndex = 0 };
        Controls.Add(_rows);
        _backdrop = new(this, ArchiveToolModule.Id, Occupied);
        _rows.Visible = false;
    }

    public ListView List => _rows;
    public int Count => _rows.VirtualMode ? _rows.VirtualListSize : _rows.Items.Count;
    private int Px(int value) => LogicalToDeviceUnits(value);
    private int HeaderHeight => Px(34);

    public void SetRows(IEnumerable<ListViewItem> rows)
    {
        _rows.BeginUpdate();
        _rows.Items.Clear();
        _rows.Items.AddRange([.. rows]);
        _rows.EndUpdate();
        Changed();
    }

    /// <summary>The number of rows of a virtual list.</summary>
    public void SetVirtualCount(int count)
    {
        _rows.ScrollToTop();
        _rows.VirtualListSize = count;
        Changed();
        _rows.Invalidate();
    }

    public void ShowSort(int column, bool descending)
    {
        _sortColumn = column;
        _sortDescending = descending;
        Invalidate();
    }

    private void Changed()
    {
        _rows.Visible = Count > 0;
        foreach (var button in PromptButtons) button.Visible = Count == 0;
        PerformLayout();
        Invalidate();
    }

    public void ApplyTheme(ArchiveLook look)
    {
        _look = look;
        BackColor = _rows.BackColor = look.Tokens.Canvas;
        ForeColor = _rows.ForeColor = look.Tokens.Text;
        foreach (var button in PromptButtons) look.Apply(button);
        look.ScrollBars(_rows);
        _backdrop.ApplyTheme(look.Dark);
        Invalidate(true);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_rows is null) return;
        if (Count == 0) { ArrangePrompt(); return; }
        // One pixel stays free for the frame; the rows end below the last one, the rest shows the motif.
        int height = Math.Max(0, Height - HeaderHeight - 1);
        var area = new Rectangle(1, HeaderHeight, Math.Max(0, Width - 2), (int)Math.Min(height, (long)Count * _rows.RowHeight));
        // Narrower columns first, then the list: the native list keeps a horizontal scroll bar that appeared in between.
        if (area.Width < _rows.Width || area.Height < _rows.Height) _rows.Arrange(area.Size);
        // A scrolled native list that grows leaves its rows below or outside the view, so it grows from the top.
        int top = area.Height > _rows.Height ? _rows.ScrollToTop() : 0;
        _rows.Bounds = area;
        _rows.Arrange(area.Size);
        if (top > 0) _rows.EnsureVisible(Math.Min(Count, top + area.Height / _rows.RowHeight) - 1);
    }

    private void ArrangePrompt()
    {
        int gap = Px(10), icon = Px(38), title = _promptFont.Height + Px(6), button = Px(ControlTokens.Height);
        int width = PromptButtons.Sum(b => b.FitWidth) + gap * Math.Max(0, PromptButtons.Length - 1);
        int noteWidth = Math.Min(Px(460), Width - Px(40));
        int note = PromptNote.Length == 0 ? 0 : TextRenderer.MeasureText(PromptNote, Font, new(noteWidth, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
        int height = icon + Px(12) + title + Px(12) + button + Px(16) + note;
        int y = Math.Max(Px(8), (Height - height) / 2);
        _promptArea = new(Math.Max(1, (Width - noteWidth) / 2), y, noteWidth, height);
        int x = (Width - width) / 2;
        foreach (var b in PromptButtons)
        {
            b.SetBounds(x, y + icon + Px(12) + title + Px(12), b.FitWidth, button);
            x += b.Width + gap;
        }
    }

    private IEnumerable<Rectangle> Occupied()
    {
        if (Count == 0) return [_promptArea];
        int more = More.Length > 0 ? Px(44) : 0;
        return [new(0, 0, Width, Math.Min(Height, _rows.Bottom + more))];
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Color frame = _look.Tokens.Border;
        if (Count > 0)
        {
            using var header = new SolidBrush(_look.Tokens.Panel);
            g.FillRectangle(header, 0, 0, Width, HeaderHeight);
        }
        base.OnPaint(e); // the motif
        using var pen = new Pen(frame);
        if (Count == 0)
        {
            pen.DashStyle = DashStyle.Dash;
            g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            PaintPrompt(g);
            return;
        }
        g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        g.DrawLine(pen, 0, HeaderHeight - 1, Width, HeaderHeight - 1);
        int x = 1;
        for (int i = 0; i < _columns.Length; i++)
        {
            int width = _rows.Columns[i].Width;
            if (width == 0) continue;
            var cell = Rows.Cell(this, new(x, 1, width, HeaderHeight - 2));
            if (i == _sortColumn)
            {
                int size = Px(10), text = Math.Min(cell.Width - size - Px(4), TextRenderer.MeasureText(g, _columns[i].Title, Font, new(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width);
                int left = _columns[i].Right ? cell.Right - size : cell.X + text + Px(4);
                float middle = cell.Y + cell.Height / 2f;
                var state = g.Save();
                g.TranslateTransform(left + size / 2f, middle);
                if (!_sortDescending) g.RotateTransform(180);
                ArchiveIcons.Draw(g, ArchiveIcons.Chevron, new RectangleF(-size / 2f, -size / 2f, size, size), _look.Of(Tone.Accent), _look.Tokens.Panel);
                g.Restore(state);
                cell.Width -= size + Px(4);
            }
            TextRenderer.DrawText(g, _columns[i].Title, Font, cell, _look.Tokens.Muted, Rows.Flags | (_columns[i].Right ? TextFormatFlags.Right : 0));
            x += width;
        }
        if (More.Length > 0 && Height - _rows.Bottom > Px(44))
        {
            int size = Px(16), middle = _rows.Bottom + Px(22);
            ArchiveIcons.Draw(g, ArchiveIcons.Drop, new RectangleF(Px(16), middle - size / 2f, size, size), _look.Tokens.Muted, BackColor);
            TextRenderer.DrawText(g, More, Font, new Rectangle(Px(41), middle - Px(12), Width - Px(50), Px(24)), _look.Tokens.Muted, Rows.Flags);
        }
    }

    private void PaintPrompt(Graphics g)
    {
        int icon = Px(38), y = _promptArea.Y;
        ArchiveIcons.Draw(g, PromptIcon, new RectangleF((Width - icon) / 2f, y, icon, icon), _look.Of(Tone.Accent), BackColor);
        y += icon + Px(12);
        int title = _promptFont.Height + Px(6);
        const TextFormatFlags center = TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(g, PromptTitle, _promptFont, new Rectangle(Px(8), y, Width - Px(16), title), _look.Tokens.Text, center | TextFormatFlags.EndEllipsis);
        y += title + Px(12) + Px(ControlTokens.Height) + Px(16);
        TextRenderer.DrawText(g, PromptNote, Font, new Rectangle(_promptArea.X, y, _promptArea.Width, _promptArea.Bottom - y + Px(4)), _look.Tokens.Muted, center | TextFormatFlags.WordBreak);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (Count == 0) return;
        _rows.Focus();
        if (e.Y >= HeaderHeight) { _rows.SelectedIndices.Clear(); return; }
        if (HeaderClicked is null) return;
        int x = 1;
        for (int i = 0; i < _columns.Length; i++)
        {
            x += _rows.Columns[i].Width;
            if (e.X < x) { ClickHeader(i); return; }
        }
    }

    internal void ClickHeader(int column) => HeaderClicked?.Invoke(column);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = HeaderClicked is not null && Count > 0 && e.Y < HeaderHeight ? Cursors.Hand : Cursors.Default;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _backdrop.Dispose(); _promptFont.Dispose(); }
        base.Dispose(disposing);
    }

    private sealed class Rows : ListView
    {
        internal const TextFormatFlags Flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
            TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        private readonly ArchiveTable _table;
        // The row height of the details view comes from the small image list.
        private readonly ImageList _metrics = new();
        private bool _arranging, _filled; // filled: the native list exists and has its rows, also after it was created again

        public Rows(ArchiveTable table, bool isVirtual)
        {
            _table = table;
            View = View.Details;
            HeaderStyle = ColumnHeaderStyle.None;
            BorderStyle = BorderStyle.None;
            FullRowSelect = true;
            HideSelection = false;
            MultiSelect = true;
            ShowItemToolTips = true;
            OwnerDraw = true;
            DoubleBuffered = true;
            VirtualMode = isVirtual;
            SmallImageList = _metrics;
            foreach (var column in table._columns) Columns.Add(column.Title).TextAlign = column.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        }

        private int Count => _table.Count;
        /// <summary>The native row is a pixel higher than its image, so the real one is asked when it exists.</summary>
        public int RowHeight => _filled && Count > 0 ? GetItemRect(0).Height : _metrics.ImageSize.Height + 1;

        [DllImport("user32.dll")] private static extern bool ShowScrollBar(nint window, int bar, bool show);

        /// <summary>Returns the row that was the first one in view.</summary>
        internal int ScrollToTop()
        {
            int top = _filled && Count > 0 ? TopItem?.Index ?? 0 : 0;
            if (top > 0) EnsureVisible(0);
            return top;
        }

        internal static Rectangle Cell(Control owner, Rectangle bounds)
        {
            int pad = owner.LogicalToDeviceUnits(12);
            return new(bounds.X + pad, bounds.Y, Math.Max(0, bounds.Width - pad - pad / 2), bounds.Height);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _filled = true;
            _table._look.ScrollBars(this);
            Measure();
        }

        protected override void OnHandleDestroyed(EventArgs e) { _filled = false; base.OnHandleDestroyed(e); }
        protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); Measure(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Measure(); }
        protected override void OnClientSizeChanged(EventArgs e) { base.OnClientSizeChanged(e); Arrange(Size); }

        private void Measure()
        {
            int height = Math.Min(256, Math.Max(LogicalToDeviceUnits(_table._smallRows ? 34 : 40), Font.Height + LogicalToDeviceUnits(12)));
            if (_metrics.ImageSize.Height != height) _metrics.ImageSize = new(1, height);
            _table.PerformLayout();
        }

        /// <summary>The columns always fill the width exactly, so no horizontal scroll bar appears.</summary>
        internal void Arrange(Size size)
        {
            var columns = _table._columns;
            if (_arranging || Columns.Count < columns.Length) return;
            _arranging = true;
            try
            {
                // The scroll bar is counted from the rows: the client width is still the old one while the columns change.
                int width = size.Width - ((long)Count * RowHeight > size.Height ? SystemInformation.GetVerticalScrollBarWidthForDpi(DeviceDpi) : 0);
                var shown = new HashSet<int>(Enumerable.Range(0, columns.Length));
                foreach (int i in Enumerable.Range(0, columns.Length).Where(i => columns[i].Drop > 0).OrderBy(i => columns[i].Drop))
                    if (shown.Sum(c => LogicalToDeviceUnits(columns[c].Width)) > width) shown.Remove(i);
                int free = Math.Max(0, width - shown.Sum(c => LogicalToDeviceUnits(columns[c].Width))), shares = Math.Max(1, shown.Sum(c => columns[c].Fill));
                var widths = columns.Select((c, i) => shown.Contains(i) ? LogicalToDeviceUnits(c.Width) + free * c.Fill / shares : 0).ToArray();
                widths[0] = Math.Max(LogicalToDeviceUnits(60), widths[0] + width - widths.Sum());
                bool changed = false;
                for (int i = 0; i < widths.Length; i++) if (Columns[i].Width != widths[i]) { Columns[i].Width = widths[i]; changed = true; }
                if (changed) _table.Invalidate();
                if (IsHandleCreated && Count > 0)
                {
                    ShowScrollBar(Handle, 0, false);
                    // A list that grew keeps the bar it needed while it was still short.
                    if ((long)Count * RowHeight <= size.Height) ShowScrollBar(Handle, 1, false);
                }
            }
            finally { _arranging = false; }
        }

        protected override void OnDrawItem(DrawListViewItemEventArgs e) { if (ArchiveLook.Contrast) e.DrawDefault = true; }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            if (ArchiveLook.Contrast) { e.DrawDefault = true; return; }
            var bounds = e.Bounds;
            if (e.ColumnIndex == 0) bounds.Width = Columns[0].Width;
            if (bounds.Width <= 0) return;
            var look = _table._look;
            var column = _table._columns[e.ColumnIndex];
            var row = e.Item!.Tag as RowLook;
            Color fill = look.Tokens.Canvas;
            if (e.Item.Selected) fill = ArchiveLook.Mix(fill, look.Accent, Focused ? 20 : 12);
            using (var brush = new SolidBrush(fill)) e.Graphics.FillRectangle(brush, bounds);
            using (var rule = new Pen(look.Tokens.Border)) e.Graphics.DrawLine(rule, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
            if (e.ColumnIndex == 0 && Focused && e.Item.Focused)
                using (var bar = new SolidBrush(look.Accent)) e.Graphics.FillRectangle(bar, bounds.X, bounds.Y, LogicalToDeviceUnits(3), bounds.Height - 1);
            var cell = Cell(this, bounds);
            string? icon = e.ColumnIndex == 0 ? row?.Icon : column.State ? row?.StateIcon : null;
            Tone tone = row is not null && (column.State && row.State != Tone.Text || column.Details && row.State == Tone.Error) ? row.State : column.Tone;
            if (icon is not null)
            {
                int size = LogicalToDeviceUnits(16);
                ArchiveIcons.Draw(e.Graphics, icon, new RectangleF(cell.X, bounds.Y + (bounds.Height - size) / 2f, size, size), look.Of(e.ColumnIndex == 0 ? row!.IconTone : tone), fill);
                int step = size + LogicalToDeviceUnits(e.ColumnIndex == 0 ? 10 : 7);
                cell = new(cell.X + step, cell.Y, Math.Max(0, cell.Width - step), cell.Height);
            }
            TextRenderer.DrawText(e.Graphics, e.SubItem?.Text, Font, cell, look.Of(tone), Flags | (column.Right ? TextFormatFlags.Right : 0));
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) _metrics.Dispose();
        }
    }
}
