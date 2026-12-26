using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// One note on the page canvas: a grip to move it, an optional title, a menu button, a borderless
/// <see cref="RichTextBox"/> and a corner to resize it. Typing never moves the block; only the grip and the corner do.
/// The block edits its <see cref="MemoirNote"/> through <see cref="Commit"/>; the workspace owns placement and saving.
/// </summary>
internal sealed class NoteBlock : Control
{
    internal const int Header = 30, GripWidth = 26, Corner = 14, MenuWidth = 28, PinWidth = 18;
    private readonly TextBox _title = new() { BorderStyle = BorderStyle.None, PlaceholderText = "Nadpis", MaxLength = MemoirDocument.MaxName };
    private readonly ToolTip _tips;
    private Color _surface, _headerColor, _text, _muted, _border, _accent;
    private bool _loading, _dragging, _resizing;
    private string _loadedRtf = "", _loadedText = "";
    private string? _loadedTitle;
    private Point _pressScreen;
    private Rectangle _pressBounds;

    public NoteBlock(MemoirNote note, ToolTip tips)
    {
        Note = note;
        _tips = tips;
        Name = "Note" + note.Id.ToString("N");
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AccessibleRole = AccessibleRole.Grouping;
        Editor = new RichTextBox
        {
            Name = "NoteEditor", BorderStyle = BorderStyle.None, DetectUrls = false, ScrollBars = RichTextBoxScrollBars.Vertical,
            Font = new Font("Segoe UI", 10.5f), AcceptsTab = true, MaxLength = 200_000, ShortcutsEnabled = true,
            AccessibleName = note.Kind == NoteKind.Sticky ? "Text lístku" : "Text bloku"
        };
        _title.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
        _title.AccessibleName = "Nadpis poznámky";
        MenuButton = new FluentButton { Name = "NoteMenu", Text = "⋯", AccessibleName = "Možnosti poznámky", TabStop = true };
        Controls.AddRange([_title, Editor, MenuButton]);
        _tips.SetToolTip(MenuButton, "Připnutí, barva a odstranění poznámky");
        Load();
        Editor.TextChanged += (_, _) => Edited();
        _title.TextChanged += (_, _) => Edited();
        Editor.KeyDown += EditorKeyDown;
        foreach (Control child in new Control[] { Editor, _title, MenuButton })
        {
            child.GotFocus += (_, _) => { Activated?.Invoke(this); Invalidate(); };
            child.LostFocus += (_, _) => Invalidate();
        }
        UpdateAccessibleName();
    }

    public MemoirNote Note { get; }
    /// <summary>Blocked storage: the note can be read and scrolled but not changed or moved.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool ReadOnly
    {
        get => _title.ReadOnly;
        // A checklist's text follows its items; the text editor only shows it and must never edit it on its own.
        set { Editor.ReadOnly = value || Note.Kind == NoteKind.Checklist; _title.ReadOnly = value; }
    }
    /// <summary>False on Home (MEM-02B): the block keeps its card place, no grip, no resize corner.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Movable { get; set { field = value; PerformLayout(); Invalidate(); } } = true;
    public RichTextBox Editor { get; }
    public FluentButton MenuButton { get; }
    internal TextBox TitleBox => _title;
    /// <summary>Text, title or formatting changed since the last <see cref="Commit"/>.</summary>
    public bool ContentDirty { get; private set; }
    /// <summary>Content, placement or size changed: the workspace schedules a save.</summary>
    public event Action<NoteBlock>? Changed;
    /// <summary>The user finished moving or resizing the block (device bounds relative to the canvas).</summary>
    public event Action<NoteBlock>? Placed;
    /// <summary>A child of the block got the focus.</summary>
    public event Action<NoteBlock>? Activated;

    private int Px(float logical) => (int)Math.Round(logical * DeviceDpi / 96f);

    private void Load()
    {
        _loading = true;
        try
        {
            _title.Text = Note.Title ?? "";
            if (Note.Rtf.Length > 0)
            {
                try { Editor.Rtf = Note.Rtf; }
                catch (ArgumentException) { Editor.Text = Note.Text; } // unreadable RTF keeps its plain text
            }
            else Editor.Text = Note.Text;
            Editor.ClearUndo();
            Remember();
        }
        finally { _loading = false; }
        UpdateAccessibleName();
        Invalidate();
    }

    private void Remember() => (_loadedRtf, _loadedText, _loadedTitle) = (Note.Rtf, Note.Text, Note.Title);

    /// <summary>
    /// Shows the note's current content after another editor changed it. Text typed here and not yet committed is never
    /// replaced; an unchanged note is not reloaded, so the caret and the scroll position stay.
    /// </summary>
    public void Reload()
    {
        if (ContentDirty || (Note.Rtf == _loadedRtf && Note.Text == _loadedText && Note.Title == _loadedTitle)) { Invalidate(); return; }
        Load();
    }

    private void Edited()
    {
        if (_loading) return;
        ContentDirty = true;
        UpdateAccessibleName();
        Changed?.Invoke(this);
    }

    private void UpdateAccessibleName() =>
        AccessibleName = (Note.Kind == NoteKind.Sticky ? "Lístek" : "Textový blok") + (_title.Text.Length > 0 ? ": " + _title.Text : "");

    /// <summary>Writes the editor content into the note when it changed.</summary>
    public void Commit()
    {
        if (!ContentDirty) return;
        Note.Title = string.IsNullOrWhiteSpace(_title.Text) ? null : _title.Text.Trim();
        Note.Rtf = Editor.Rtf ?? "";
        Note.Text = Editor.Text;
        ContentDirty = false;
        Remember();
    }

    /// <summary>Applies the theme or sticky colour. The text colour is normalised without marking the note changed.</summary>
    public void ApplyColors(Color surface, Color header, Color text, Color muted, Color border, Color accent)
    {
        (_surface, _headerColor, _text, _muted, _border, _accent) = (surface, header, text, muted, border, accent);
        BackColor = surface;
        Editor.BackColor = surface;
        _title.BackColor = header;
        _title.ForeColor = text;
        MenuButton.BackColor = header; MenuButton.ForeColor = text; MenuButton.Accent = accent;
        bool loading = _loading;
        _loading = true;
        try
        {
            int start = Editor.SelectionStart, length = Editor.SelectionLength;
            Editor.ForeColor = text;
            Editor.SelectAll();
            Editor.SelectionColor = text;
            Editor.Select(start, length);
            Editor.ClearUndo();
        }
        finally { _loading = loading; }
        Invalidate();
    }

    public void ToggleStyle(FontStyle style)
    {
        Font current = Editor.SelectionFont ?? Editor.Font;
        FontStyle next = current.Style.HasFlag(style) ? current.Style & ~style : current.Style | style;
        Editor.SelectionFont = new Font(current.FontFamily, current.Size, next);
        Edited();
    }

    public void ToggleBullet()
    {
        Editor.SelectionBullet = !Editor.SelectionBullet;
        Editor.BulletIndent = Px(14);
        Edited();
    }

    private void EditorKeyDown(object? sender, KeyEventArgs e)
    {
        // Pictures and objects are outside MEM-01: a paste inserts text only.
        if (e.KeyData is (Keys.Control | Keys.V) or (Keys.Shift | Keys.Insert))
        {
            if (!Editor.ReadOnly && Clipboard.ContainsText()) Editor.SelectedText = Clipboard.GetText();
            e.SuppressKeyPress = true;
            return;
        }
        if (!e.Control || e.Alt || Editor.ReadOnly) return;
        FontStyle? style = e.KeyCode switch { Keys.B => FontStyle.Bold, Keys.I => FontStyle.Italic, Keys.U => FontStyle.Underline, _ => null };
        if (style is { } chosen && !e.Shift) { ToggleStyle(chosen); e.SuppressKeyPress = true; return; }
        if (e.KeyCode == Keys.L && e.Shift) { ToggleBullet(); e.SuppressKeyPress = true; }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        int header = Px(Header), grip = Px(GripWidth), menu = Px(MenuWidth), pad = Px(8);
        int titleHeight = _title.PreferredHeight, left = Movable ? grip + Px(2) : Px(10), pin = Note.Pinned ? Px(PinWidth) : 0;
        _title.SetBounds(left, (header - titleHeight) / 2 + Px(1), Math.Max(Px(20), Width - left - menu - pin - Px(10)), titleHeight);
        MenuButton.SetBounds(Width - menu - Px(4), (header - Px(24)) / 2, menu, Px(24));
        Editor.SetBounds(pad, header + Px(4), Math.Max(Px(20), Width - 2 * pad),
            Math.Max(Px(20), Height - header - Px(4) - (Movable ? Px(Corner) : Px(8))));
    }

    private Rectangle GripBounds => new(0, 0, Px(GripWidth), Px(Header));
    private Rectangle CornerBounds => new(Width - Px(Corner) - Px(2), Height - Px(Corner) - Px(2), Px(Corner) + Px(2), Px(Corner) + Px(2));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging || _resizing)
        {
            Size delta = (Size)PointToScreen(e.Location) - (Size)_pressScreen;
            if (_dragging) Location = new(Math.Max(0, _pressBounds.X + delta.Width) , Math.Max(0, _pressBounds.Y + delta.Height));
            else Size = new(Math.Max(Px(MemoirDocument.MinWidth), _pressBounds.Width + delta.Width),
                Math.Max(Px(MemoirDocument.MinHeight), _pressBounds.Height + delta.Height));
            return;
        }
        if (!Movable) { Cursor = Cursors.Default; return; }
        Cursor = CornerBounds.Contains(e.Location) ? Cursors.SizeNWSE
            : GripBounds.Contains(e.Location) || e.Y < Px(Header) ? Cursors.SizeAll : Cursors.Default;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Movable) return;
        _resizing = CornerBounds.Contains(e.Location);
        _dragging = !_resizing && e.Y < Px(Header);
        if (!_dragging && !_resizing || ReadOnly) { _dragging = _resizing = false; return; }
        BringToFront();
        _pressScreen = PointToScreen(e.Location);
        _pressBounds = Bounds;
        Capture = true;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        EndPress(apply: true);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) EndPress(apply: true);
    }

    private void EndPress(bool apply)
    {
        if (!_dragging && !_resizing) return;
        _dragging = _resizing = false;
        Capture = false;
        if (apply && Bounds != _pressBounds) { Placed?.Invoke(this); Changed?.Invoke(this); }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && (_dragging || _resizing))
        {
            Bounds = _pressBounds;
            _dragging = _resizing = false;
            Capture = false;
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        g.Clear(contrast ? SystemColors.Window : _surface);
        int header = Px(Header);
        using (var top = new SolidBrush(contrast ? SystemColors.Control : _headerColor)) g.FillRectangle(top, 0, 0, Width, header);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Movable)
        {
            using (var dots = new SolidBrush(contrast ? SystemColors.WindowText : _muted))
            {
                float size = Math.Max(2, Px(3)), x = Px(9), y = (header - size * 5) / 2f;
                for (int row = 0; row < 3; row++)
                for (int column = 0; column < 2; column++)
                    g.FillEllipse(dots, x + column * size * 2, y + row * size * 2, size, size);
            }
            using var corner = new Pen(contrast ? SystemColors.WindowText : _muted, Math.Max(1, Px(1)));
            int r = Width - Px(4), b = Height - Px(4);
            for (int i = 1; i <= 3; i++) g.DrawLine(corner, r - Px(4) * i, b, r, b - Px(4) * i);
        }
        if (Note.Pinned) DrawPin(g, new RectangleF(Width - Px(MenuWidth) - Px(4) - Px(PinWidth), (header - Px(16)) / 2f, Px(16), Px(16)),
            contrast ? SystemColors.WindowText : _accent);
        g.SmoothingMode = SmoothingMode.None;
        bool focused = ContainsFocus;
        using var edge = new Pen(contrast ? SystemColors.WindowText : focused ? _accent : _border, focused ? Math.Max(2, Px(2)) : 1);
        float inset = edge.Width / 2;
        g.DrawRectangle(edge, inset, inset, Width - edge.Width, Height - edge.Width);
    }

    /// <summary>The pin mark of a note shown on Home: a round head on a short needle.</summary>
    internal static void DrawPin(Graphics g, RectangleF box, Color ink)
    {
        float unit = box.Width / 16f;
        using var pen = new Pen(ink, Math.Max(1.2f, 1.6f * unit)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var fill = new SolidBrush(ink);
        g.FillEllipse(fill, box.X + 5 * unit, box.Y + 1 * unit, 7 * unit, 7 * unit);
        g.DrawLine(pen, box.X + 4 * unit, box.Y + 8.5f * unit, box.X + 13 * unit, box.Y + 8.5f * unit);
        g.DrawLine(pen, box.X + 8.5f * unit, box.Y + 9 * unit, box.X + 8.5f * unit, box.Y + 15 * unit);
    }

    protected override void Dispose(bool disposing)
    {
        Font editor = Editor.Font, title = _title.Font;
        base.Dispose(disposing);
        if (disposing) { editor.Dispose(); title.Dispose(); }
    }
}
