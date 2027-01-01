using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using RadimHub.Controls;
using RadimHub.Modules.PdfConverter.Data;
using RadimHub.PdfProcessing;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.PdfConverter.UI;

/// <summary>Colours of the module in one theme; high contrast takes the colours of the system.</summary>
internal sealed record ScribeLook(bool Dark)
{
    internal static bool? ContrastForTests { get; set; }
    public static bool Contrast => ContrastForTests ?? SystemInformation.HighContrast;
    public ControlTokens Tokens { get; } = Contrast
        ? new(SystemColors.Window, SystemColors.Window, SystemColors.Window, SystemColors.WindowText, SystemColors.WindowText, SystemColors.WindowText, SystemColors.WindowText)
        : ControlTokens.For(Dark);
    public Color Accent { get; } = Contrast ? SystemColors.Highlight : ModuleIdentity.For(ScribeModule.Id).AccentFor(Dark);
    /// <summary>The bright accent of the dark theme needs dark text.</summary>
    public Color OnAccent { get; } = Contrast ? SystemColors.HighlightText : Dark ? ControlTokens.Dark.Canvas : Color.White;

    public void Apply(FluentButton button)
    {
        button.Accent = Accent;
        button.BackColor = button.Primary ? Accent : Tokens.Raised;
        button.ForeColor = button.Primary ? OnAccent : Tokens.Text;
        button.Invalidate();
    }

    public void Apply(FluentTextBox box)
    {
        box.Accent = Accent;
        box.BackColor = Tokens.Raised;
        box.ForeColor = Tokens.Text;
    }

    public void Apply(ContextMenuStrip menu)
    {
        if (Contrast) { menu.RenderMode = ToolStripRenderMode.System; menu.ForeColor = SystemColors.MenuText; return; }
        menu.Renderer = new MenuRenderer(this);
        menu.ForeColor = Tokens.Text;
    }

    public static Color Mix(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100, (a.G * (100 - percent) + b.G * percent) / 100, (a.B * (100 - percent) + b.B * percent) / 100);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(nint window, string? app, string? id);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    public void ScrollBars(Control control)
    {
        if (control.IsHandleCreated) _ = SetWindowTheme(control.Handle, Contrast ? null : Dark ? "DarkMode_Explorer" : "Explorer", null);
    }

    public void TitleBar(Form form)
    {
        int dark = Dark && !Contrast ? 1 : 0;
        _ = DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
    }

    private sealed class MenuRenderer(ScribeLook look) : ToolStripProfessionalRenderer(new MenuColors(look))
    {
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? look.Tokens.Text : look.Tokens.Muted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var box = e.ImageRectangle;
            float unit = Math.Min(box.Width, box.Height) / 16f;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(look.Accent, 2 * unit) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            e.Graphics.DrawLines(pen, [new PointF(box.X + 3.5f * unit, box.Y + 8.5f * unit), new PointF(box.X + 6.5f * unit, box.Y + 11.5f * unit), new PointF(box.X + 12.5f * unit, box.Y + 4.5f * unit)]);
        }
    }

    private sealed class MenuColors(ScribeLook look) : ProfessionalColorTable
    {
        private readonly Color _hover = Mix(look.Tokens.Raised, look.Accent, 25);
        public override Color ToolStripDropDownBackground => look.Tokens.Raised;
        public override Color ImageMarginGradientBegin => look.Tokens.Raised;
        public override Color ImageMarginGradientMiddle => look.Tokens.Raised;
        public override Color ImageMarginGradientEnd => look.Tokens.Raised;
        public override Color MenuBorder => look.Tokens.Border;
        public override Color MenuItemBorder => _hover;
        public override Color MenuItemSelected => _hover;
        public override Color MenuItemSelectedGradientBegin => _hover;
        public override Color MenuItemSelectedGradientEnd => _hover;
    }
}

/// <summary>One file of the list. Its state is null until a batch reaches it.</summary>
internal sealed class PdfItem(string path, ScribeMode mode)
{
    public readonly string Path = path;
    public readonly ScribeMode Mode = mode;
    public bool Inspected;
    /// <summary>Pages of the file; Total and Done count only those the batch works with.</summary>
    public int Pages, Total, Done, Images;
    public PdfFileState? State;
    public string? Error, Note;
    /// <summary>Found before the batch: the size of an image or what a PDF loses when it is joined.</summary>
    public string Info = "";
    /// <summary>True when inspection or conversion failed because the PDF requires a password.</summary>
    public bool NeedsPassword;
    /// <summary>The file becomes a part of one common PDF; otherwise a PDF is only copied and loses nothing.</summary>
    public bool Common = true;

    public bool Failed => State == PdfFileState.Failed || State is null && Error is not null;
    public bool Finished => State is not (null or PdfFileState.Running);
    /// <summary>Its pages wait in memory for the common PDF.</summary>
    public bool Loaded => Mode == ScribeMode.Compose && Common && State == PdfFileState.Running && Total > 0 && Done >= Total;
    public bool Active => State == PdfFileState.Running && !Loaded;
    public string PagesText => Pages > 0 ? Pages.ToString() : "–";
    public string StateText => Failed ? "! Chyba" : Loaded ? "Načteno" : State switch
    {
        PdfFileState.Running => Mode switch
        {
            ScribeMode.Compose => "Načítá se",
            ScribeMode.ExtractImages => "Prohledává se",
            ScribeMode.Compress => "Zmenšuje se",
            ScribeMode.PdfToText => "Čte se text",
            _ => "Převádí se"
        },
        PdfFileState.Completed => "✓ Hotovo", PdfFileState.Canceled => "Zrušeno", PdfFileState.Skipped => "Nepoužito", _ => "Čeká"
    };

    private string InfoText => !Common && PdfComposition.IsPdf(Path) ? "" : Info;
    private string? NoteText => Note is null || InfoText.Contains(Note) ? null : Note;
    public string Details => State switch
    {
        null => Error ?? InfoText,
        _ when Mode == ScribeMode.Compose => Error ?? string.Join(", ", new[] { InfoText, NoteText }.Where(text => !string.IsNullOrEmpty(text))),
        PdfFileState.Running => Total > 0 ? $"stránka {Math.Min(Done + 1, Total)} {Czech.Of(Total)}" : "",
        PdfFileState.Completed when Mode is ScribeMode.Compress or ScribeMode.PdfToText => Note ?? (Mode == ScribeMode.Compress ? "uloženo PDF" : "uložen text"),
        PdfFileState.Completed => (Images > 0 ? Czech.Images(Images) : "žádné obrázky") + (Note is null ? "" : ", " + Note),
        PdfFileState.Canceled when Mode is ScribeMode.Compress or ScribeMode.PdfToText => "",
        PdfFileState.Canceled => Images > 0 ? "uloženo: " + Czech.Images(Images) : "",
        _ => Images > 0 && Mode is ScribeMode.PdfToImages or ScribeMode.ExtractImages ? $"{Error} Uloženo: {Czech.Images(Images)}." : Error ?? ""
    };

    /// <summary>Forgets the last batch. A page count stays; a file without one is inspected again, so its error comes back.</summary>
    public void Reset() { State = null; Error = Note = null; Done = Total = Images = 0; Inspected = Pages > 0; }
}

internal static class Czech
{
    public static string Images(int n) => Count(n, "obrázek", "obrázky", "obrázků");
    public static string Pages(int n) => Count(n, "stránka", "stránky", "stránek");
    public static string Files(int n) => Count(n, "soubor", "soubory", "souborů");
    public static string Errors(int n) => Count(n, "chyba", "chyby", "chyb");
    public static string Of(int n) => (n is 2 or 3 or 4 or 6 or 7 ? "ze " : "z ") + n;
    private static string Count(int n, string one, string few, string many) => $"{n} {(n == 1 ? one : n is >= 2 and <= 4 ? few : many)}";
}

/// <summary>
/// The card of files: a header with the count and the buttons of the list, rows of two lines and a place for more files.
/// </summary>
internal sealed class PdfTable : Control
{
    // The rows show the pages and the details below the name; their columns only carry the texts.
    private static readonly string[] Titles = ["Soubor", "Stránky", "Stav", "Podrobnosti"];
    private readonly Rows _rows;
    private readonly Label _hint = new() { Name = "ScribeEmpty", TextAlign = ContentAlignment.MiddleCenter, UseMnemonic = false };
    private readonly Panel _mark = new() { Visible = false }; // where the dragged rows will land
    private ScribeLook _look = new(true);
    private bool _ordered, _common = true;
    private readonly Header _head;

    public PdfTable()
    {
        Name = "ScribeTable";
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable, false);
        _rows = new(this) { Name = "ScribeFiles", AccessibleName = "Soubory PDF k převodu" };
        _head = new(this);
        Controls.AddRange([_mark, _hint, _rows, _head]);
    }

    /// <summary>The buttons of the list in the header: the order, clear and add.</summary>
    public void SetTools(Control up, Control down, Control clear, Control add) => _head.SetTools([up, down], [clear, add]);

    /// <summary>False while a batch runs, when no file can be added.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool AcceptsFiles { get; set { if (field == value) return; field = value; Invalidate(); } } = true;

    public ListView List => _rows;
    private int Px(int value) => LogicalToDeviceUnits(value);
    private int HeaderHeight => Px(50);
    private int DropHeight => Px(56);
    /// <summary>The round corners stay free below the last row.</summary>
    private int Below => Px(8);
    private int RowsHeight => _rows.Items.Count * _rows.RowHeight;

    /// <summary>The height that shows every row and the place for more files, or the empty state.</summary>
    public int ContentHeight => HeaderHeight + (_rows.Items.Count == 0 ? Px(190) : RowsHeight + DropHeight);

    /// <summary>The largest height up to the given one that cuts no row; the place for more files goes first.</summary>
    public int FitHeight(int available)
    {
        if (_rows.Items.Count == 0 || available >= ContentHeight) return Math.Min(ContentHeight, available);
        return HeaderHeight + Math.Max(1, Math.Min(_rows.Items.Count, (available - HeaderHeight - Below) / _rows.RowHeight)) * _rows.RowHeight + Below;
    }

    /// <summary>An ordered table numbers its rows; they can be dragged by the owner.</summary>
    public void SetMode(bool ordered)
    {
        _ordered = ordered;
        _head.PerformLayout();
        _rows.AccessibleName = ordered ? "Soubory ke složení do PDF" : "Soubory PDF k převodu";
        _hint.Text = (ordered ? "Přetáhněte sem PDF, obrázky nebo složku" : "Přetáhněte sem soubory PDF nebo složku") + ",\nnebo použijte tlačítko Přidat.";
    }

    /// <summary>Tells the rows whether they become one PDF.</summary>
    public void SetCommon(bool common)
    {
        if (_common == common) return;
        _common = common;
        for (int i = 0; i < _rows.Items.Count; i++) Update(i);
    }

    public void Select(IReadOnlyList<PdfItem> items, PdfItem visible)
    {
        foreach (ListViewItem row in _rows.Items)
        {
            row.Selected = items.Contains((PdfItem)row.Tag!);
            if (row.Tag == visible) { row.Focused = true; row.EnsureVisible(); }
        }
    }

    /// <summary>The row before which a drop at the screen point belongs; the number of rows means the end.</summary>
    public int InsertionAt(Point screen, bool scroll = false)
    {
        if (_rows.Items.Count == 0) return 0;
        int y = _rows.PointToClient(screen).Y, height = _rows.RowHeight;
        int index = Math.Clamp((int)Math.Round((y - _rows.GetItemRect(0).Y) / (double)height), 0, _rows.Items.Count);
        if (scroll && y < height / 2 && index > 0) _rows.EnsureVisible(index - 1);
        else if (scroll && y > _rows.Height - height / 2 && index < _rows.Items.Count) _rows.EnsureVisible(index);
        return index;
    }

    public void ShowInsertion(int? index)
    {
        _mark.Visible = index is not null;
        if (index is not { } row || _rows.Items.Count == 0) return;
        int thick = Math.Max(2, Px(3)), y = _rows.Top + _rows.GetItemRect(0).Y + row * _rows.RowHeight - thick / 2;
        _mark.SetBounds(1, Math.Clamp(y, _rows.Top, _rows.Bottom - thick), Width - 2, thick);
    }

    public void SetItems(IReadOnlyList<PdfItem> items)
    {
        _rows.BeginUpdate();
        _rows.Items.Clear();
        foreach (var item in items)
        {
            var row = new ListViewItem([(_ordered ? $"{_rows.Items.Count + 1}. " : "") + Path.GetFileName(item.Path), "", "", ""]) { Tag = item };
            Fill(row, item);
            _rows.Items.Add(row);
        }
        _rows.Arrange(_rows.Size);
        _rows.EndUpdate();
        _rows.Visible = items.Count > 0;
        _hint.Visible = items.Count == 0;
        _head.Invalidate();
        Invalidate();
    }

    /// <summary>Shows the current values of one item; unchanged cells are not touched.</summary>
    public void Update(int index)
    {
        var row = _rows.Items[index];
        if (!Fill(row, (PdfItem)row.Tag!)) return;
        _rows.Invalidate(row.Bounds);
        _head.Invalidate();
    }

    private bool Fill(ListViewItem row, PdfItem item)
    {
        item.Common = _common;
        bool changed = false;
        string[] texts = [item.PagesText, item.StateText, item.Details];
        for (int i = 0; i < texts.Length; i++)
        {
            if (row.SubItems[i + 1].Text == texts[i]) continue;
            row.SubItems[i + 1].Text = texts[i];
            changed = true;
        }
        if (changed || row.ToolTipText.Length == 0) row.ToolTipText = item.Details.Length > 0 ? item.Path + Environment.NewLine + item.Details : item.Path;
        return changed;
    }

    public void ApplyTheme(ScribeLook look)
    {
        _look = look;
        BackColor = look.Tokens.Canvas;
        _head.BackColor = _rows.BackColor = _hint.BackColor = look.Tokens.Panel;
        _rows.ForeColor = look.Tokens.Text;
        _hint.ForeColor = look.Tokens.Muted;
        _mark.BackColor = look.Accent;
        look.ScrollBars(_rows);
        Invalidate(true);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        // The frame stays free on the sides; the rows start below the header.
        _head.SetBounds(Px(8), Px(2), Math.Max(0, Width - 2 * Px(8)), HeaderHeight - Px(2) - 1);
        int free = Math.Max(0, Height - HeaderHeight - Below);
        var area = new Rectangle(1, HeaderHeight, Math.Max(0, Width - 2), _rows.Items.Count == 0 ? free : Math.Min(free, RowsHeight));
        // Narrower columns first, then the list: the native list keeps a horizontal scroll bar that appeared in between.
        if (area.Width < _rows.Width || area.Height < _rows.Height) _rows.Arrange(area.Size);
        // A scrolled native list that grows leaves its rows below or outside the view, so it grows from the top.
        int top = area.Height > _rows.Height ? _rows.ScrollToTop() : 0;
        _rows.Bounds = area;
        _hint.Bounds = area;
        _rows.Arrange(area.Size);
        if (top > 0) _rows.EnsureVisible(Math.Min(_rows.Items.Count, top + area.Height / _rows.RowHeight) - 1);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var frame = new Pen(_look.Tokens.Border);
        using (var fill = new SolidBrush(_look.Tokens.Panel)) g.FillRoundedRectangle(fill, new Rectangle(0, 0, Width - 1, Height - 1), new Size(Px(10), Px(10)));
        g.DrawRoundedRectangle(frame, new Rectangle(0, 0, Width - 1, Height - 1), new Size(Px(10), Px(10)));
        g.SmoothingMode = SmoothingMode.None;
        g.DrawLine(frame, 0, HeaderHeight - 1, Width, HeaderHeight - 1);
        if (!AcceptsFiles || _rows.Items.Count == 0 || Height < ContentHeight) return;
        TextRenderer.DrawText(g, _ordered ? "Přetáhněte sem další PDF, obrázky nebo složku" : "Přetáhněte sem další PDF nebo složku", Font,
            new Rectangle(Px(8), Height - DropHeight, Width - 2 * Px(8), DropHeight), _look.Tokens.Muted, Rows.Flags | TextFormatFlags.HorizontalCenter);
    }

    /// <summary>The title with the count on the left, the buttons on the right.</summary>
    private sealed class Header : Panel
    {
        private readonly PdfTable _table;
        private readonly Font _bold = new("Segoe UI", 10f, FontStyle.Bold);
        private Control[] _order = [], _list = [];
        private int _buttons; // where they start

        public Header(PdfTable table) { _table = table; Name = "ScribeHeader"; DoubleBuffered = true; ResizeRedraw = true; }

        public void SetTools(Control[] order, Control[] list)
        {
            (_order, _list) = (order, list);
            Controls.AddRange([.. order, .. list]);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_order is null || _order.Length == 0) return;
            int x = Width, height = _table.Px(32), y = (Height - height) / 2;
            foreach (var button in ((Control[])[.. _order, .. _list]).Where(b => _table._ordered || !_order.Contains(b)).Reverse())
            {
                int width = _order.Contains(button) ? height : TextRenderer.MeasureText(button.Text, button.Font).Width + _table.Px(20);
                button.SetBounds(x - width, y, width, height);
                x -= width + _table.Px(button == _list[0] ? 12 : 4);
            }
            _buttons = x;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            const string title = "Soubory";
            var tokens = _table._look.Tokens;
            int x = _table.Px(6), width = TextRenderer.MeasureText(title, _bold).Width;
            var items = _table._rows.Items.Cast<ListViewItem>().Select(row => (PdfItem)row.Tag!).ToArray();
            if (x + width > _buttons) return;
            TextRenderer.DrawText(e.Graphics, title, _bold, new Rectangle(x, 0, width, Height), tokens.Text, Rows.Flags);
            string count = $"{Czech.Files(items.Length)}, {Czech.Pages(items.Sum(item => item.Pages))}";
            x += width + _table.Px(6);
            // Half of a count says nothing, so it shows only when it fits.
            if (items.Length > 0 && x + TextRenderer.MeasureText(count, Font).Width <= _buttons)
                TextRenderer.DrawText(e.Graphics, count, Font, new Rectangle(x, 0, _buttons - x, Height), tokens.Muted, Rows.Flags);
        }

        protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) _bold.Dispose(); }
    }

    private sealed class Rows : ListView
    {
        internal const TextFormatFlags Flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
            TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        private readonly PdfTable _table;
        // The row height of the details view comes from the small image list.
        private readonly ImageList _metrics = new();
        private bool _arranging, _filled; // filled: the native list exists and has its rows, also after it was created again

        public Rows(PdfTable table)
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
            SmallImageList = _metrics;
            foreach (string title in Titles) Columns.Add(title);
        }

        /// <summary>The native row is a pixel higher than its image, so the real one is asked when it exists.</summary>
        public int RowHeight => _filled && Items.Count > 0 ? GetItemRect(0).Height : _metrics.ImageSize.Height + 1;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowScrollBar(nint window, int bar, bool show);

        /// <summary>Returns the row that was the first one in view.</summary>
        internal int ScrollToTop()
        {
            int top = _filled && Items.Count > 0 ? TopItem?.Index ?? 0 : 0;
            if (top > 0) EnsureVisible(0);
            return top;
        }

        internal static Rectangle Cell(Control owner, Rectangle bounds)
        {
            int pad = owner.LogicalToDeviceUnits(14);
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

        /// <summary>Measured, because the height of the font does not follow the scale of the window.</summary>
        private int LineHeight => TextRenderer.MeasureText("Áy", Font, Size.Empty, TextFormatFlags.NoPadding).Height;

        private void Measure()
        {
            int height = Math.Min(256, Math.Max(LogicalToDeviceUnits(52), 2 * LineHeight + LogicalToDeviceUnits(14)));
            if (_metrics.ImageSize.Height != height) _metrics.ImageSize = new(1, height);
            _table.Parent?.PerformLayout();
        }

        /// <summary>The columns always fill the width exactly, so no horizontal scroll bar appears.</summary>
        internal void Arrange(Size size)
        {
            if (_arranging || Columns.Count < 4) return;
            _arranging = true;
            try
            {
                // The scroll bar is counted from the rows: the client width is still the old one while the columns change.
                int width = size.Width - (Items.Count * RowHeight > size.Height ? SystemInformation.GetVerticalScrollBarWidthForDpi(DeviceDpi) : 0);
                int state = LogicalToDeviceUnits(118);
                int[] widths = [Math.Max(LogicalToDeviceUnits(100), width - state), 0, state, 0];
                bool changed = false;
                for (int i = 0; i < 4; i++) if (Columns[i].Width != widths[i]) { Columns[i].Width = widths[i]; changed = true; }
                if (changed) _table.Invalidate();
                if (IsHandleCreated && Items.Count > 0) ShowScrollBar(Handle, 0, false);
            }
            finally { _arranging = false; }
        }

        /// <summary>A row draws itself whole in its first cell; the system would draw the cells without the second line.</summary>
        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            if (e.ColumnIndex != 0) return;
            var look = _table._look;
            var g = e.Graphics;
            var item = (PdfItem)e.Item!.Tag!;
            var row = new Rectangle(e.Bounds.X, e.Bounds.Y, Columns[0].Width + Columns[2].Width, e.Bounds.Height);
            bool active = item.Active, selected = e.Item.Selected, contrast = ScribeLook.Contrast;
            Color fill = active && !contrast ? look.Tokens.Raised : look.Tokens.Panel;
            if (selected) fill = contrast ? SystemColors.Highlight : ScribeLook.Mix(fill, look.Accent, Focused ? 20 : 12);
            Color Ink(Color color) => selected && contrast ? SystemColors.HighlightText : color;
            using (var brush = new SolidBrush(fill)) g.FillRectangle(brush, row);
            using (var rule = new Pen(look.Tokens.Border)) g.DrawLine(rule, row.Left, row.Bottom - 1, row.Right, row.Bottom - 1);
            if (active || Focused && e.Item.Focused)
                using (var bar = new SolidBrush(Ink(look.Accent))) g.FillRectangle(bar, row.X, row.Y, LogicalToDeviceUnits(3), row.Height - 1);

            int left = row.Left + LogicalToDeviceUnits(14), right = row.Right - LogicalToDeviceUnits(14), state = Columns[2].Width - LogicalToDeviceUnits(14);
            if (_table._ordered)
            {
                TextRenderer.DrawText(g, (e.ItemIndex + 1).ToString(), Font, new Rectangle(left, row.Y, LogicalToDeviceUnits(28), row.Height), Ink(look.Tokens.Muted), Flags);
                left += LogicalToDeviceUnits(30);
                Grip(g, right - LogicalToDeviceUnits(8), row.Y + row.Height / 2, Ink(look.Tokens.Muted));
                right -= LogicalToDeviceUnits(18);
            }
            // An untouched file needs no state, its place serves the name.
            int text = right - left;
            if (item.State is not null || item.Failed)
            {
                TextRenderer.DrawText(g, item.StateText, Font, new Rectangle(right - state, row.Y, state, row.Height),
                    Ink(item.Failed ? look.Tokens.Error : active ? look.Accent : look.Tokens.Text), Flags | TextFormatFlags.Right);
                text -= TextRenderer.MeasureText(item.StateText, Font).Width + LogicalToDeviceUnits(10);
            }
            int line = LineHeight, top = row.Y + (row.Height - 2 * line - LogicalToDeviceUnits(2)) / 2;
            string second = string.Join(" · ", new[] { item.Pages > 0 ? Czech.Pages(item.Pages) : "", item.Details }.Where(part => part.Length > 0));
            TextRenderer.DrawText(g, System.IO.Path.GetFileName(item.Path), Font, new Rectangle(left, top, text, line), Ink(look.Tokens.Text), Flags);
            TextRenderer.DrawText(g, second, Font, new Rectangle(left, top + line + LogicalToDeviceUnits(2), text, line), Ink(item.Failed ? look.Tokens.Error : look.Tokens.Muted), Flags);
        }

        /// <summary>The dots say that the row can be dragged.</summary>
        private void Grip(Graphics g, int x, int y, Color color)
        {
            int dot = Math.Max(2, LogicalToDeviceUnits(2)), step = LogicalToDeviceUnits(5);
            using var brush = new SolidBrush(color);
            for (int column = 0; column < 2; column++) for (int i = -1; i <= 1; i++) g.FillRectangle(brush, x + column * step, y + i * step - dot / 2, dot, dot);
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

/// <summary>A button without a frame for a minor action; it gets a surface under the mouse and with the focus.</summary>
internal sealed class QuietButton : FluentButton
{
    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
        Color back = Parent?.BackColor ?? BackColor;
        e.Graphics.Clear(back);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int round = LogicalToDeviceUnits(8);
        var box = new Rectangle(1, 1, Width - 3, Height - 3);
        if (Enabled && (Hovered || Pressed)) using (var fill = new SolidBrush(ScribeLook.Mix(back, Accent, Pressed ? 28 : 16))) e.Graphics.FillRoundedRectangle(fill, box, new Size(round, round));
        if (Focused && ShowFocusCues) using (var pen = new Pen(Accent, LogicalToDeviceUnits(2))) e.Graphics.DrawRoundedRectangle(pen, box, new Size(round, round));
        bool left = TextAlign == ContentAlignment.MiddleLeft;
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? ForeColor : ScribeLook.Mix(back, ForeColor, 40),
            (left ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Two buttons that share the width.</summary>
internal sealed class ButtonPair : Panel
{
    private readonly Control _first, _second;

    public ButtonPair(Control first, Control second)
    {
        (_first, _second) = (first, second);
        Height = 36;
        Margin = new(0, 0, 0, 8);
        TabStop = false;
        Controls.AddRange([first, second]);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_first is null) return;
        int gap = LogicalToDeviceUnits(8), width = (Width - gap) / 2;
        _first.SetBounds(0, 0, width, Height);
        _second.SetBounds(width + gap, 0, Width - width - gap, Height);
    }
}

/// <summary>The right panel: scrolling settings and, always in view below them, the main action.</summary>
internal sealed class SettingsPanel : Panel
{
    private readonly Control _body, _cancel, _main;
    private ScribeLook _look = new(true);

    public SettingsPanel(Control body, Control cancel, Control main)
    {
        (_body, _cancel, _main) = (body, cancel, main);
        Name = "ScribePanel";
        ResizeRedraw = true;
        body.Dock = DockStyle.None;
        Controls.AddRange([body, cancel, main]);
        cancel.VisibleChanged += (_, _) => PerformLayout();
    }

    public void ApplyTheme(ScribeLook look) { _look = look; BackColor = _body.BackColor = look.Tokens.Panel; Invalidate(); }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_body is null) return;
        int Px(int value) => LogicalToDeviceUnits(value);
        int side = Px(16), width = Width - 2 * side, y = Height - Px(16) - Px(48);
        _main.SetBounds(side, y, width, Px(48));
        // Cancel appears above, so a double click on the main action cannot hit it.
        if (_cancel.Visible) { y -= Px(8 + 36); _cancel.SetBounds(side, y, width, Px(36)); }
        _body.SetBounds(side, Px(20), width, Math.Max(0, y - Px(12) - Px(20)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var edge = new Pen(_look.Tokens.Border);
        e.Graphics.DrawLine(edge, 0, 0, 0, Height);
    }
}

/// <summary>A thin progress bar in the accent of the module.</summary>
internal sealed class ScribeProgress : Control
{
    private ScribeLook _look = new(true);

    public ScribeProgress()
    {
        Name = "ScribeProgress";
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.ProgressBar;
        AccessibleName = "Průběh převodu";
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double Value
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            AccessibleDescription = $"{value:P0}";
            Invalidate();
        }
    }

    public void ApplyTheme(ScribeLook look) { _look = look; BackColor = look.Tokens.Canvas; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Bar(e.Graphics, Width - 1, ScribeLook.Contrast ? SystemColors.GrayText : ScribeLook.Mix(_look.Tokens.Raised, _look.Tokens.Border, 40));
        if (Value > 0) Bar(e.Graphics, Math.Max(Height, (int)((Width - 1) * Value)), _look.Accent);
    }

    private void Bar(Graphics g, int width, Color color)
    {
        if (width < 1 || Height < 2) return;
        using var brush = new SolidBrush(color);
        g.FillRoundedRectangle(brush, new Rectangle(0, 0, width, Height - 1), new Size(Height - 1, Height - 1));
    }
}

/// <summary>Asks for the name of a new profile; stays open with the reason when it cannot be saved.</summary>
internal sealed class ProfileNameDialog : Form
{
    private readonly FluentTextBox _name = new() { Name = "ScribeProfileName", AccessibleName = "Název profilu", MaxLength = 100, Dock = DockStyle.Fill, Margin = new(0, 6, 0, 0) };
    private readonly Label _error = new() { Name = "ScribeProfileError", Dock = DockStyle.Fill, UseMnemonic = false, Margin = new(0, 4, 0, 4) };
    private readonly ScribeLook _look;

    /// <param name="save">Saves the profile; returns the reason when it did not.</param>
    public ProfileNameDialog(ScribeLook look, string summary, Func<string, string?> save)
    {
        _look = look;
        SuspendLayout();
        Name = "ScribeProfileDialog";
        Text = "Uložit jako profil";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new(400, 186);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        BackColor = look.Tokens.Panel;
        ForeColor = look.Tokens.Text;

        var rows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new(16, 14, 16, 12) };
        rows.ColumnStyles.Add(new(SizeType.Percent, 100));
        rows.RowStyles.Add(new(SizeType.AutoSize));
        rows.RowStyles.Add(new(SizeType.AutoSize));
        rows.RowStyles.Add(new(SizeType.Percent, 100));
        rows.RowStyles.Add(new(SizeType.AutoSize));
        var ok = new FluentButton { Name = "ScribeProfileSave", Text = "Uložit", Primary = true, Size = new(96, 36), Margin = new(8, 0, 0, 0) };
        var cancel = new FluentButton { Text = "Zrušit", Size = new(96, 36), DialogResult = DialogResult.Cancel, Margin = Padding.Empty };
        var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = Padding.Empty };
        buttons.Controls.AddRange([cancel, ok]);
        rows.Controls.Add(new Label { Text = $"Název profilu ({summary}):", AutoSize = true, UseMnemonic = false, Margin = Padding.Empty }, 0, 0);
        rows.Controls.Add(_name, 0, 1);
        rows.Controls.Add(_error, 0, 2);
        rows.Controls.Add(buttons, 0, 3);
        Controls.Add(rows);
        foreach (var button in (FluentButton[])[ok, cancel]) look.Apply(button);
        look.Apply(_name);
        _error.ForeColor = look.Tokens.Error;
        AcceptButton = ok;
        CancelButton = cancel;
        _name.TextChanged += (_, _) => { _error.Text = ""; _name.InvalidInput = false; };
        ok.Click += (_, _) =>
        {
            if (save(_name.Text) is not { } problem) { DialogResult = DialogResult.OK; return; }
            _error.Text = problem;
            _name.InvalidInput = true;
            _name.Focus();
        };
        ResumeLayout(true);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); _look.TitleBar(this); }
}
