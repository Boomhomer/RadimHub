using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using RadimHub.Controls;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>Where a note is shown: a free card on the board, a frameless paragraph of a page, or a fixed card on Home.</summary>
internal enum NoteLook { Board, Page, Home }

/// <summary>
/// The rich text editor of a note. It passes the mouse wheel to the page when it has nothing to scroll itself and reports
/// the context menu key, because the editor takes Tab as a character and keeps the focus.
/// </summary>
internal sealed class NoteEditor : RichTextBox
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<bool>? PassWheel { get; set; }
    /// <summary>Takes a message that belongs to the whole note, not to its text.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<Message, bool>? Pick { get; set; }
    public event Action<Point>? MenuRequested;
    /// <summary>Ctrl+click on an http or https address.</summary>
    public event Action<Uri>? LinkChosen;

    /// <summary>The address under a point of the editor.</summary>
    internal Uri? LinkAt(Point point)
    {
        int index = GetCharIndexFromPosition(point);
        Point at = GetPositionFromCharIndex(index);
        // The nearest character is reported for an empty place as well.
        return point.Y < at.Y || point.Y > at.Y + 2 * LineHeight || point.X < at.X - LineHeight || point.X > at.X + LineHeight ? null : RichText.LinkAt(Text, index);
    }

    /// <summary>A line of plain text as it is shown.</summary>
    internal int LineHeight => (int)Math.Ceiling(Font.Height * ZoomFactor);

    private static Point Place(nint lParam) => new((short)(lParam & 0xFFFF), (short)((lParam >> 16) & 0xFFFF));

    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint wParam, ref Point lParam);

    /// <summary>Asks for the height of the content; the answer comes at once as <see cref="RichTextBox.ContentsResized"/>.</summary>
    public void RequestHeight() { if (IsHandleCreated) SendMessage(Handle, 0x441, 0, 0); } // EM_REQUESTRESIZE

    /// <summary>A growing editor scrolls by a line before it gets its new height; all of its text fits, so it returns to the top.</summary>
    public void ScrollToTop() { var top = Point.Empty; if (IsHandleCreated) SendMessage(Handle, 0x4DE, 0, ref top); } // EM_SETSCROLLPOS

    /// <summary>Pictures, objects and formatting are outside Memoir: every paste inserts the plain text only.</summary>
    public void PasteText()
    {
        if (!ReadOnly && Clipboard.ContainsText()) SelectedText = Clipboard.GetText();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg is 0x302 or 0x440) // WM_PASTE, EM_PASTESPECIAL
        {
            PasteText();
            m.Result = 0;
            return;
        }
        if ((m.Msg != 0x201 || ModifierKeys != Keys.Control || LinkAt(Place(m.LParam)) is null) && Pick?.Invoke(m) == true) return; // a link comes first
        if (m.Msg == 0x20A && PassWheel?.Invoke() == true) // WM_MOUSEWHEEL
        {
            for (Control? parent = Parent; parent is not null; parent = parent.Parent)
                if (parent is ScrollableControl { AutoScroll: true } panel) { PanelScroll.Wheel(panel, (short)((m.WParam >> 16) & 0xFFFF)); break; }
            m.Result = 0;
            return;
        }
        if (m.Msg == 0x201 && ModifierKeys == Keys.Control && LinkAt(Place(m.LParam)) is { } link) // WM_LBUTTONDOWN
        {
            LinkChosen?.Invoke(link);
            m.Result = 0;
            return;
        }
        if (m.Msg == 0x20 && ModifierKeys == Keys.Control && LinkAt(PointToClient(MousePosition)) is not null) // WM_SETCURSOR
        {
            Cursor.Current = Cursors.Hand;
            m.Result = 1;
            return;
        }
        if (m.Msg == 0x7B && MenuRequested is not null) // WM_CONTEXTMENU: −1 is the keyboard
        {
            Point caret = GetPositionFromCharIndex(SelectionStart);
            MenuRequested(m.LParam == -1 ? new(caret.X, caret.Y + LineHeight) : PointToClient(Place(m.LParam)));
            m.Result = 0;
            return;
        }
        base.WndProc(ref m);
    }
}

/// <summary>
/// One note: an optional title, a handle (drag moves, click opens the menu) and a borderless editor. The same block, with
/// the same editors and their undo history, serves the board, the page and Home (<see cref="NoteLook"/>). Typing never
/// moves a block. On a page the height follows the content and the stored board place and size never change.
/// The block edits its <see cref="MemoirNote"/> through <see cref="Commit"/>; the workspace owns placement and saving.
/// </summary>
internal sealed class NoteBlock : Control
{
    /// <summary>The top strip of a card that drags it, and the space left of a page column for the note's two buttons.</summary>
    internal const int Header = 34, Gutter = 56;
    private const int Corner = 16, Strip = 4, PinWidth = 18, Slack = 4;
    private readonly PickBox _title = new() { Name = "NoteTitle", BorderStyle = BorderStyle.None, PlaceholderText = "Nadpis", MaxLength = MemoirDocument.MaxName };
    private readonly Label _count = new() { Name = "NoteCount", AutoSize = true, UseMnemonic = false, Visible = false };
    private readonly ToolTip _tips;
    private MemoirPalette _palette = MemoirPalette.For(true);
    private bool _loading, _textDirty, _dragging, _resizing, _reordering, _measuring, _titleWanted, _titleVisible = true, _iconPressed;
    private Color _textColor = Color.Empty;
    private int _contentHeight;
    private Font? _countFont, _listFont;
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
        // The scroll bar setting stays the same in every look: changing it would recreate the editor and lose its undo history.
        Editor = new NoteEditor
        {
            Name = "NoteEditor", BorderStyle = BorderStyle.None, DetectUrls = false, ScrollBars = RichTextBoxScrollBars.Vertical,
            Font = new Font("Segoe UI", 10.5f), AcceptsTab = true, MaxLength = 200_000, ShortcutsEnabled = true,
            AccessibleName = note.Kind switch { NoteKind.Sticky => "Text lístku", NoteKind.Checklist => "Checklist", NoteKind.Callout => "Text rámečku", _ => "Text bloku" }
        };
        Editor.Pick = message => PickedBy(Editor, message);
        _title.Pick = message => PickedBy(_title, message);
        Editor.PassWheel = () => Look == NoteLook.Page || Look == NoteLook.Board && _contentHeight <= Editor.Height;
        _title.Font = TitleFont();
        _title.AccessibleName = note.Kind == NoteKind.Image ? "Popisek obrázku" : "Nadpis poznámky";
        if (note.Kind == NoteKind.Image) (_title.PlaceholderText, _title.TextAlign) = ("Popisek", HorizontalAlignment.Center);
        MenuButton = new NoteHandle { CanDrag = true, Name = "NoteMenu", Icon = MemoirIcon.Grip, AccessibleName = "Možnosti poznámky", TabStop = true, Visible = false };
        InsertButton = new QuietButton { Name = "NoteInsert", Icon = MemoirIcon.Plus, AccessibleName = "Vložit poznámku pod tuto", TabStop = true, Visible = false };
        MenuButton.Pick = message => PickedBy(MenuButton, message);
        Format = new RichText(Editor);
        if (note.Kind == NoteKind.Checklist)
        {
            List = new ChecklistView(note) { Font = Editor.Font };
            List.Pick = message => PickedBy(List, message);
            List.Edited += (before, typed) => { if (before is not null) ItemsEdited?.Invoke(this, before, typed); Edited(); };
            List.HeightChanged += () => { if (Look == NoteLook.Page && !_measuring) HeightChanged?.Invoke(this); };
            List.RowShown += row => CaretShown?.Invoke(this, List.Top + row.Top, List.Top + row.Bottom);
        }
        if (note.Kind == NoteKind.Table)
        {
            Table = new TableView(note) { Font = Editor.Font };
            Table.Pick = message => PickedBy(Table, message);
            Table.Edited += (before, typed, shape) => { TableEdited?.Invoke(this, before, typed, shape); Edited(); };
            Table.HeightChanged += () => { if (Look == NoteLook.Page && !_measuring) HeightChanged?.Invoke(this); };
            Table.RowShown += row => CaretShown?.Invoke(this, Table.Top + row.Top, Table.Top + row.Bottom);
            Table.MenuRequested += point => FaceMenu?.Invoke(this, point);
        }
        foreach (Control part in new Control?[] { List, List?.Box, Table, Table?.Box }.OfType<Control>())
        {
            part.GotFocus += (_, _) => { Activated?.Invoke(this); UpdateHover(); };
            part.LostFocus += (_, _) => UpdateHover();
            part.MouseEnter += (_, _) => UpdateHover();
            part.MouseLeave += (_, _) => UpdateHover();
        }
        if (note.Kind == NoteKind.Image)
        {
            Picture = new PictureView(note) { Font = Editor.Font, Corner = () => CornerBounds, CanDrag = true };
            Picture.Pick = message => PickedBy(Picture, message);
            Picture.Opened += () => PictureOpened?.Invoke(this);
            Picture.DragStarted += point => BeginPress(point, resize: false);
            Picture.DragMoved += DragTo;
            Picture.DragEnded += EndPress;
            Picture.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) FaceMenu?.Invoke(this, e.Location); };
        }
        if (note.Kind is NoteKind.File or NoteKind.Link)
        {
            Row = new NoteRow(note) { Font = Editor.Font, Corner = () => CornerBounds, CanDrag = true };
            Row.Pick = message => PickedBy(Row, message);
            Row.Opened += () => RowOpened?.Invoke(this);
            Row.MenuRequested += point => FaceMenu?.Invoke(this, point);
            Row.DragStarted += point => BeginPress(point, resize: false);
            Row.DragMoved += DragTo;
            Row.DragEnded += EndPress;
        }
        // The first one is on top: the buttons lie over an image.
        Controls.AddRange(Picture is null ? [_count, _title, Content, MenuButton, InsertButton] : [MenuButton, InsertButton, _title, Picture]);
        if (Row is not null) _title.Visible = false;
        _tips.SetToolTip(MenuButton, "Tažením přesunete, kliknutím otevřete možnosti");
        _tips.SetToolTip(InsertButton, "Vložit poznámku pod tuto");
        Load();
        Editor.TextChanged += (_, _) => { if (!_loading) { TextEdited?.Invoke(this); _textDirty = true; Edited(); } };
        Editor.LostFocus += (_, _) => Format.EndTyping();
        Editor.LinkChosen += uri => LinkChosen?.Invoke(uri);
        Editor.KeyPress += (_, e) =>
        {
            if (e.KeyChar != '/' || SlashTyped is null || Editor.ReadOnly || !OnEmptyLine) return;
            e.Handled = true;
            Editor.SelectedText = "/";
            SlashTyped(this);
        };
        Editor.ContentsResized += (_, e) =>
        {
            if (_contentHeight == e.NewRectangle.Height) return;
            _contentHeight = e.NewRectangle.Height;
            if (Look == NoteLook.Page && !_measuring) HeightChanged?.Invoke(this);
        };
        _title.TextChanged += (_, _) => { if (!_loading) TitleEdited?.Invoke(this); Edited(); TitleVisibility(); };
        _title.KeyDown += (_, e) => { if (e.KeyCode is Keys.Enter or Keys.Down) { FocusContent(); e.SuppressKeyPress = true; } };
        _title.LostFocus += (_, _) => { if (_title.TextLength == 0 && _titleWanted) { _titleWanted = false; TitleVisibility(); } };
        Editor.KeyDown += EditorKeyDown;
        foreach (Control child in new Control?[] { Editor, _title, MenuButton, InsertButton, Face }.OfType<Control>())
        {
            child.GotFocus += (_, _) => { Activated?.Invoke(this); UpdateHover(); };
            child.LostFocus += (_, _) => UpdateHover();
            child.MouseEnter += (_, _) => UpdateHover();
            child.MouseLeave += (_, _) => UpdateHover();
        }
        MenuButton.DragStarted += point => { if (Look == NoteLook.Page) _reordering = !ReadOnly; else BeginPress(point, resize: false); };
        MenuButton.DragMoved += point => { if (_reordering) Reordering?.Invoke(this, point); else DragTo(point); };
        MenuButton.DragEnded += apply =>
        {
            if (_reordering) { _reordering = false; ReorderEnded?.Invoke(this, apply); }
            else EndPress(apply);
        };
        UpdateAccessibleName();
        TitleVisibility();
    }

    public MemoirNote Note { get; }
    /// <summary>Blocked storage: the note can be read and scrolled but not changed or moved.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ReadOnly
    {
        get => _title.ReadOnly;
        set
        {
            Editor.ReadOnly = value;
            if (List is not null) List.ReadOnly = value;
            if (Table is not null) Table.ReadOnly = value;
            _title.ReadOnly = value; MenuButton.CanDrag = !value && Look != NoteLook.Home;
            if (Face is not null) Face.CanDrag = !value && Look == NoteLook.Board;
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public NoteLook Look
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            MenuButton.CanDrag = value != NoteLook.Home && !ReadOnly;
            if (List is not null) List.Scrolls = value != NoteLook.Page;
            if (Table is not null) Table.CanShape = value != NoteLook.Home;
            if (Face is not null) Face.CanDrag = value == NoteLook.Board && !ReadOnly;
            if (Picture is not null) Picture.Framed = value == NoteLook.Page;
            if (Row is not null) Row.Framed = value == NoteLook.Page;
            MenuButton.Icon = value == NoteLook.Home ? MemoirIcon.Dots : MemoirIcon.Grip;
            ApplyColors();
            UpdateHover();
            PerformLayout();
            Invalidate();
        }
    }

    /// <summary>The text of the note; a checklist never shows it.</summary>
    public NoteEditor Editor { get; }
    public RichText Format { get; }
    /// <summary>The items of a checklist, null for a text.</summary>
    public ChecklistView? List { get; }
    /// <summary>The cells of a table, null for every other kind.</summary>
    public TableView? Table { get; }
    /// <summary>The image, null for every other kind. Its caption is the title, shown below it.</summary>
    public PictureView? Picture { get; }
    /// <summary>The row of a file or a link, null for every other kind.</summary>
    public NoteRow? Row { get; }
    /// <summary>The image or the row: what fills the whole note, takes its focus and can be dragged.</summary>
    public NoteHandle? Face => (NoteHandle?)Picture ?? Row;
    internal bool HasEditor => List is null && Table is null && Face is null;
    /// <summary>The content the editor was loaded with: the state at the beginning of its undo history.</summary>
    public string BaseRtf { get; private set; } = "";
    /// <summary>The same content as the editor itself writes it.</summary>
    public string LoadedRtf { get; private set; } = "";
    public NoteHandle MenuButton { get; }
    public QuietButton InsertButton { get; }
    internal TextBox TitleBox => _title;
    /// <summary>Text, title or formatting changed since the last <see cref="Commit"/>.</summary>
    public bool ContentDirty { get; private set; }
    /// <summary>The board's grid: corrects the bounds while the block is moved (false) or resized (true).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<Rectangle, bool, Rectangle>? Snap { get; set; }
    /// <summary>The text, the title or the items changed; the note still holds the previous text and title.</summary>
    public event Action<NoteBlock>? TextEdited, TitleEdited;
    public event Action<NoteBlock, List<MemoirItem>, Guid?>? ItemsEdited;
    public event Action<NoteBlock, MemoirTable, (int Row, int Column)?, bool>? TableEdited;
    /// <summary>A slash was written on an empty line.</summary>
    public event Action<NoteBlock>? SlashTyped;
    public event Action<Uri>? LinkChosen;
    /// <summary>The keyboard moved to this height of a checklist (from, to).</summary>
    public event Action<NoteBlock, int, int>? CaretShown;
    /// <summary>Content, placement or size changed: the workspace schedules a save.</summary>
    public event Action<NoteBlock>? Changed;
    /// <summary>The user finished moving (false) or resizing (true) the block (device bounds relative to the canvas).</summary>
    public event Action<NoteBlock, bool>? Placed;
    /// <summary>A move on the board: the block was taken, it is somewhere else (also back at its start), it was let go.</summary>
    public event Action<NoteBlock>? Grabbed, Dragged, Released;
    /// <summary>Ctrl+click on the top strip of a card.</summary>
    public event Action<NoteBlock>? Picked;
    /// <summary>The wheel with Ctrl over a card: its turn and the point of the screen.</summary>
    public event Action<int, Point>? ZoomWheel;
    /// <summary>The image should be shown larger.</summary>
    public event Action<NoteBlock>? PictureOpened;
    /// <summary>The menu of an image, a row or a table should be opened at this point of it.</summary>
    public event Action<NoteBlock, Point>? FaceMenu;
    /// <summary>The file or the target of the link should be opened.</summary>
    public event Action<NoteBlock>? RowOpened;
    /// <summary>A click on the icon of a callout, at this point of the note: another kind can be chosen.</summary>
    public event Action<NoteBlock, Point>? CalloutPressed;
    /// <summary>A child of the block got the focus.</summary>
    public event Action<NoteBlock>? Activated;
    /// <summary>On a page the content needs another height, on the board an image with or without its caption.</summary>
    public event Action<NoteBlock>? HeightChanged;
    /// <summary>On a page the handle is dragged to a screen point, then released (true) or cancelled (false).</summary>
    public event Action<NoteBlock, Point>? Reordering;
    public event Action<NoteBlock, bool>? ReorderEnded;

    /// <summary>One of the notes selected on the board.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            AccessibleDescription = value ? "Vybráno" : null;
            UpdateHover();
        }
    }
    /// <summary>The mouse is moving or resizing the block.</summary>
    internal bool Moving => _dragging || _resizing;

    /// <summary>
    /// The zoom of the board. It only shows everything larger or smaller: the text and the sizes in it, the title and the
    /// stored place never change.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float Zoom
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            Font?[] before = [_title.Font, _countFont, _listFont];
            Font? Scaled(float size) => value == 1 ? null : new Font("Segoe UI", size * value);
            _title.Font = TitleFont();
            _count.Font = _countFont = Scaled(Font.SizeInPoints);
            _listFont = List is null && Table is null ? null : Scaled(Editor.Font.SizeInPoints);
            MenuButton.Zoom = InsertButton.Zoom = value;
            if (Picture is not null) { Picture.Zoom = value; Picture.Reload(); }
            if (Row is not null) Row.Zoom = value;
            if (List is not null) List.SetZoom(value, _listFont ?? Editor.Font);
            else if (Table is not null) Table.SetZoom(value, _listFont ?? Editor.Font);
            else if (HasEditor) { ShowZoom(); Editor.RequestHeight(); }
            foreach (Font? font in before) font?.Dispose();
            PerformLayout();
            Invalidate();
        }
    } = 1;

    /// <summary>The factor is read first: the control skips a value it believes to have already.</summary>
    private void ShowZoom() { if (Math.Abs(Editor.ZoomFactor - Zoom) > .001f) Editor.ZoomFactor = Zoom; }

    /// <summary>A length of the note at the zoom of the board, and one of the screen that does not follow it.</summary>
    private int Px(float logical) => (int)Math.Round(logical * Zoom * DeviceDpi / 96f);
    private int Dp(float logical) => (int)Math.Round(logical * DeviceDpi / 96f);
    private Font TitleFont() => Note.Kind == NoteKind.Image ? new("Segoe UI", 10f * Zoom) : new("Segoe UI", (Note.Kind == NoteKind.Callout ? 11f : 12f) * Zoom, FontStyle.Bold);
    private bool Sticky => Note.Kind == NoteKind.Sticky;
    private bool Callout => Note.Kind == NoteKind.Callout;
    private bool TitleShown => Row is null && (_title.TextLength > 0 || _titleWanted || Callout);

    /// <summary>Puts the keyboard into the text or the items.</summary>
    public void FocusContent() { if (List is not null) List.Activate(); else Content.Focus(); }

    /// <summary>The two checklist commands of the note's menu, in Memoir and on Home; another note hides them.</summary>
    internal void ShowListCommands(ToolStripMenuItem doneLast, ToolStripMenuItem startOver, bool on)
    {
        doneLast.Visible = startOver.Visible = List is not null;
        doneLast.Enabled = !ReadOnly;
        // The menus have no margin for a tick, it stands at the end of the row.
        doneLast.ShortcutKeyDisplayString = on ? "✓" : "";
        doneLast.AccessibleDescription = on ? "Zapnuto" : "Vypnuto";
        startOver.Enabled = !ReadOnly && Note.Items?.Exists(item => item.Done) == true;
    }

    /// <summary>The caret stands on a line without any text.</summary>
    internal bool OnEmptyLine
    {
        get
        {
            string text = Editor.Text;
            int caret = Editor.SelectionStart;
            return Editor.SelectionLength == 0 && (caret == 0 || text[caret - 1] == '\n') && (caret >= text.Length || text[caret] == '\n');
        }
    }

    /// <summary>One step of the editor's own history; its colours may come from the other theme.</summary>
    internal void RunNative(bool undo)
    {
        if (undo) Editor.Undo(); else Editor.Redo();
        Repaint();
        _textDirty = true;
        Edited();
    }

    private void Repaint()
    {
        bool loading = _loading;
        _loading = true;
        try { Format.Repaint(_palette); }
        finally { _loading = loading; }
    }

    private void Load()
    {
        _loading = true;
        try
        {
            _title.Text = Note.Title ?? "";
            BaseRtf = Note.Rtf;
            if (List is not null) { List.Relayout(); Remember(); return; }
            if (Table is not null) { Table.Relayout(); Remember(); return; }
            if (Picture is not null) { Picture.Reload(); Remember(); return; }
            if (Row is not null) { Row.Reload(); Remember(); return; }
            if (Note.Rtf.Length > 0)
            {
                try { Editor.Rtf = Note.Rtf; }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException) { Editor.Text = Note.Text; } // unreadable RTF keeps its plain text
            }
            else Editor.Text = Note.Text;
            ShowZoom(); // loading a text sets the editor back to 100 %
            Editor.ClearUndo();
            _textColor = Color.Empty;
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
        if (ContentDirty) { Invalidate(); return; }
        if (Note.Rtf == _loadedRtf && (!HasEditor || Note.Text == _loadedText))
        {
            // A title alone never touches the text and its undo history.
            if (Note.Title != _loadedTitle) { _loading = true; _title.Text = Note.Title ?? ""; _loading = false; UpdateAccessibleName(); }
            List?.Relayout();
            Table?.Relayout();
            Picture?.Reload();
            Row?.Reload();
            UpdateCount();
            Remember();
            Invalidate();
            return;
        }
        Load();
        ApplyColors();
    }

    private void Edited()
    {
        if (_loading) return;
        ContentDirty = true;
        UpdateAccessibleName();
        UpdateCount();
        Changed?.Invoke(this);
    }

    internal static string CalloutName(CalloutKind kind) => kind switch
    {
        CalloutKind.Tip => "Tip", CalloutKind.Warning => "Pozor", CalloutKind.Quote => "Citace", CalloutKind.Decision => "Rozhodnutí", _ => "Informace"
    };

    internal static MemoirIcon CalloutIcon(CalloutKind kind) => kind switch
    {
        CalloutKind.Tip => MemoirIcon.Tip, CalloutKind.Warning => MemoirIcon.Warning, CalloutKind.Quote => MemoirIcon.Quote, CalloutKind.Decision => MemoirIcon.Decision, _ => MemoirIcon.Info
    };

    private void UpdateAccessibleName()
    {
        AccessibleName = (Note.Kind switch { NoteKind.Sticky => "Lístek", NoteKind.Checklist => "Checklist", NoteKind.Table => "Tabulka", NoteKind.Image => "Obrázek",
            NoteKind.File => "Soubor", NoteKind.Link => "Odkaz", NoteKind.Callout => "Rámeček " + CalloutName(Note.Callout!.Value), _ => "Textový blok" }) +
        (_title.Text.Length > 0 ? ": " + _title.Text : Note.Media is { } media ? ": " + media.Name : Note.Target is { } target ? ": " + MemoirTarget.NameOf(target) : "");
        if (Row is not null) Row.AccessibleName = AccessibleName + ". " + Row.Detail;
        if (Callout) _title.PlaceholderText = CalloutName(Note.Callout!.Value);
        if (Picture is not null) Picture.AccessibleName = AccessibleName;
    }


    /// <summary>Writes the title and the editor content into the note when they changed. A title alone never rewrites the stored text.</summary>
    public void Commit()
    {
        if (!ContentDirty) return;
        Note.Title = string.IsNullOrWhiteSpace(_title.Text) ? null : _title.Text.Trim();
        ContentDirty = false;
        if (List is null && !_textDirty) { _loadedTitle = Note.Title; return; }
        if (List is null)
        {
            Note.Rtf = Editor.Rtf ?? "";
            Note.Text = Editor.Text;
        }
        _textDirty = false;
        Remember();
    }

    /// <summary>Opens the empty title for writing (the note's menu).</summary>
    public void EditTitle()
    {
        if (ReadOnly || Row is not null) return;
        _titleWanted = true;
        TitleVisibility();
        _title.Focus();
    }

    private void TitleVisibility()
    {
        if (_titleVisible == TitleShown) return;
        _titleVisible = _title.Visible = TitleShown;
        PerformLayout();
        if (Look == NoteLook.Page || Picture is not null && Look == NoteLook.Board) HeightChanged?.Invoke(this);
    }

    public void ApplyTheme(bool dark)
    {
        _palette = MemoirPalette.For(dark);
        ApplyColors();
    }

    private Color Surface => Callout ? _palette.CalloutPaper(Note.Callout!.Value) : Look == NoteLook.Page ? _palette.Page : Sticky ? _palette.Paper(Note.Color) : _palette.Card;

    /// <summary>
    /// Applies the theme or sticky colour. The text is repainted only for another theme or newly loaded text; it keeps its own
    /// colours, its undo history and is not marked changed.
    /// </summary>
    private void ApplyColors()
    {
        Color surface = Surface;
        // On a page the buttons stand beside the callout, on the paper of the page.
        Color outside = Look == NoteLook.Page ? _palette.Page : surface;
        BackColor = Editor.BackColor = _title.BackColor = surface;
        Editor.ForeColor = _palette.Text;
        _title.ForeColor = Picture is null ? _palette.Text : _palette.Muted;
        Picture?.Colour(_palette, surface);
        Row?.Colour(_palette, surface);
        _count.BackColor = surface; _count.ForeColor = _palette.Muted;
        List?.ApplyPalette(_palette, surface);
        Table?.ApplyPalette(_palette, surface);
        MenuButton.ApplyPalette(_palette, outside);
        InsertButton.ApplyPalette(_palette, outside);
        NativeTheme.Apply(Editor, _palette.Dark);
        if (_textColor != _palette.Text && HasEditor)
        {
            bool loaded = _textColor.IsEmpty;
            Repaint();
            _textColor = _palette.Text;
            if (loaded) LoadedRtf = Editor.Rtf ?? "";
        }
        Invalidate();
    }

    public void ToggleStyle(FontStyle style)
    {
        if (Editor.ReadOnly) return;
        Format.Toggle(style);
    }

    public void ToggleBullet()
    {
        if (Editor.ReadOnly) return;
        Format.ToggleList(RichText.Bullets);
    }

    private void EditorKeyDown(object? sender, KeyEventArgs e)
    {
        // The rich edit control pastes on these keys itself, with formatting and without any message to catch.
        if (!e.Alt && (e.KeyCode == Keys.V && e.Control || e.KeyCode == Keys.Insert && e.Shift))
        {
            Editor.PasteText();
            e.SuppressKeyPress = true;
            return;
        }
        if (!e.Control || e.Alt || Editor.ReadOnly) return;
        FontStyle? style = e.KeyCode switch { Keys.B => FontStyle.Bold, Keys.I => FontStyle.Italic, Keys.U => FontStyle.Underline, _ => null };
        if (style is { } chosen && !e.Shift) { ToggleStyle(chosen); e.SuppressKeyPress = true; return; }
        if (e.KeyCode == Keys.L && e.Shift) { ToggleBullet(); e.SuppressKeyPress = true; return; }
        TextLevel? level = e.KeyCode switch { Keys.D1 or Keys.NumPad1 => TextLevel.Heading, Keys.D2 or Keys.NumPad2 => TextLevel.Subheading, Keys.D0 or Keys.NumPad0 => TextLevel.Text, _ => null };
        if (level is { } wanted && !e.Shift) { Format.SetLevel(wanted); e.SuppressKeyPress = true; }
    }

    // ---- Layout ----------------------------------------------------------------------------------------------------

    private (int Left, int Top, int Right, int Bottom) Insets => Callout ? (Px(46) + (Look == NoteLook.Page ? Px(Gutter) : 0), Px(12), Px(Look == NoteLook.Page ? 16 : 12), Px(13)) : Look == NoteLook.Page
        ? Picture is not null ? (Px(Gutter), 0, 0, 0) : (Px(Gutter) + (Sticky ? Px(Strip + 16) : 0), Sticky ? Px(8) : 0, 0, Sticky ? Px(8) : 0)
        : Picture is not null ? (Dp(2), Dp(2), Dp(3), Dp(3)) : (Px(18), Px(12), Px(12), Px(12));

    /// <summary>The height the note needs as a part of a page of the given width (with the gutter).</summary>
    public int PageHeight(int width)
    {
        var (left, top, right, bottom) = Insets;
        if (List is not null) return top + TitleSpace + List.ContentHeight(Math.Max(Px(60), width - left - right - PinSpace)) + bottom;
        if (Table is not null) return top + TitleSpace + Table.ContentHeight(Math.Max(Px(60), width - left - right - PinSpace)) + bottom;
        if (Picture is not null) return PictureSize(width - left).Height + CaptionSpace;
        if (Row is not null) return Px(MemoirDocument.RowHeight);
        _measuring = true;
        try
        {
            // The layout of the note gives the editor its width; set on the editor alone, it would be laid out back to the old one.
            if (Width != width) Width = width;
            Editor.RequestHeight();
        }
        finally { _measuring = false; }
        return top + TitleSpace + EditorHeight + bottom;
    }

    private int TitleSpace => TitleShown ? _title.PreferredHeight + Px(Look == NoteLook.Page ? 4 : 3) : 0;
    /// <summary>On a page the pin stands beside the title, without one it takes its width from the content.</summary>
    private int PinSpace => Note.Pinned && !TitleShown ? Px(PinWidth) : 0;
    /// <summary>The caption below an image and the gap around it.</summary>
    private int CaptionSpace => TitleShown ? _title.PreferredHeight + Px(Look == NoteLook.Page ? 6 : 13) : 0;

    /// <summary>The image on a page with the space of its focus ring: the chosen width, never more than it has or than fits.</summary>
    private Size PictureSize(int column)
    {
        MemoirMedia media = Note.Media!;
        int ring = PictureView.Ring(Zoom, DeviceDpi), widest = Math.Min(Px(media.Width), column - 2 * ring);
        int width = Math.Max(1, media.Size switch { MediaSize.Small => Math.Min(widest, Px(220)), MediaSize.Medium => Math.Min(widest, Px(440)), _ => widest });
        return new(width + 2 * ring, Math.Max(1, (int)Math.Round((double)width * media.Height / media.Width)) + 2 * ring);
    }

    /// <summary>The height of a card on the board that shows the whole image at this width (logical units), with its caption.</summary>
    internal int PictureHeight(int width)
    {
        double height = (width - Dp(5) / Zoom * 96 / DeviceDpi) * Note.Media!.Height / Note.Media.Width + (Dp(5) + CaptionSpace) / Zoom * 96 / DeviceDpi;
        return Math.Clamp((int)Math.Round(height), MemoirDocument.MinHeight, MemoirDocument.MaxSize);
    }

    private void LayPicture(int button)
    {
        if (Look == NoteLook.Page)
        {
            int left = Px(Gutter);
            Size size = PictureSize(Width - left);
            Picture!.SetBounds(left + (Width - left - size.Width) / 2, 0, size.Width, size.Height);
            _title.SetBounds(left, size.Height + Px(2), Math.Max(Px(20), Width - left), _title.PreferredHeight);
            InsertButton.SetBounds(0, Px(4), button, Px(26));
            MenuButton.SetBounds(button + Px(2), Px(4), button, Px(26));
            return;
        }
        var (x, y, right, bottom) = Insets;
        Picture!.SetBounds(x, y, Math.Max(1, Width - x - right), Math.Max(1, Height - y - bottom - CaptionSpace));
        _title.SetBounds(Px(14), Picture.Bottom + Px(5), Math.Max(Px(20), Width - 2 * Px(14)), _title.PreferredHeight);
        MenuButton.SetBounds(Width - button - Px(8), Px(8), button, button);
    }

    private void LayRow(int button)
    {
        if (Look == NoteLook.Page)
        {
            Row!.SetBounds(Px(Gutter), 0, Math.Max(1, Width - Px(Gutter)), Height);
            InsertButton.SetBounds(0, (Height - Px(26)) / 2, button, Px(26));
            MenuButton.SetBounds(button + Px(2), (Height - Px(26)) / 2, button, Px(26));
        }
        else Row!.SetBounds(Dp(2), Dp(2), Math.Max(1, Width - Dp(5)), Math.Max(1, Height - Dp(5)));
    }

    /// <summary>The icon of a callout, also the button that changes its kind.</summary>
    private Rectangle IconBounds => new(Insets.Left - Px(30), Insets.Top + Px(2), Px(18), Px(18));

    private int EditorHeight => Math.Max(Editor.LineHeight, _contentHeight) + Px(Slack);

    /// <summary>The number of finished items stands behind the title; a checklist without one shows it in its last row.</summary>
    private void UpdateCount()
    {
        if (List is null) return;
        _count.Text = List.Count;
        List.ShowsCount = !TitleShown;
        _count.Visible = TitleShown && _count.Text != "0 z 0";
        int text = TextRenderer.MeasureText(_title.Text.Length > 0 ? _title.Text : _title.PlaceholderText, _title.Font).Width;
        _count.Location = new(Math.Max(_title.Left, Math.Min(_title.Left + text + Px(4), _title.Right - _count.Width)), _title.Top + (_title.Height - _count.Height) / 2 + Px(1));
        _count.BringToFront();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (MenuButton is null) return;
        var (left, top, right, bottom) = Insets;
        int button = Px(24), pin = Note.Pinned ? Px(PinWidth) : 0, y = top + TitleSpace;
        if (Picture is not null) { LayPicture(button); return; }
        if (Row is not null) { LayRow(button); return; }
        if (Look == NoteLook.Page)
        {
            _title.SetBounds(left, top, Math.Max(Px(20), Width - left - right - pin), _title.PreferredHeight);
            Content.SetBounds(left, y, Math.Max(Px(20), Width - left - right - PinSpace), Math.Max(Px(16), Height - y - bottom));
            if (HasEditor) Editor.ScrollToTop();
            UpdateCount();
            InsertButton.SetBounds(0, Math.Max(0, top - Px(2)), button, Px(26));
            MenuButton.SetBounds(button + Px(2), Math.Max(0, top - Px(2)), button, Px(26));
            return;
        }
        int reserved = button + Px(6) + pin;
        MenuButton.SetBounds(Width - button - Px(6), Px(7), button, button);
        _title.SetBounds(left, top, Math.Max(Px(20), Width - left - reserved - Px(4)), _title.PreferredHeight);
        Content.SetBounds(left, y, Math.Max(Px(20), Width - left - (TitleShown ? right : reserved + Px(4))), Math.Max(Px(20), Height - y - bottom));
        UpdateCount();
    }

    private Control Content => (Control?)List ?? (Control?)Table ?? (Control?)Face ?? Editor;

    /// <summary>The note's buttons show on Home always, elsewhere only under the pointer or with the focus inside.</summary>
    private void UpdateHover()
    {
        if (IsDisposed || !IsHandleCreated) return;
        bool inside = ContainsFocus || ClientRectangle.Contains(PointToClient(MousePosition)) || _dragging || _reordering;
        // A row has its own menu mark, on a card the button would only cover it.
        MenuButton.Visible = (inside || Selected || Look == NoteLook.Home) && (Row is null || Look == NoteLook.Page);
        InsertButton.Visible = inside && Look == NoteLook.Page && !ReadOnly;
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); NativeTheme.Apply(Editor, _palette.Dark); UpdateHover(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); UpdateHover(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); UpdateHover(); }

    // ---- Moving and resizing on the board --------------------------------------------------------------------------

    /// <summary>The corner that resizes a card; on a small zoom it stays large enough to hit.</summary>
    private Rectangle CornerBounds { get { int size = Math.Max(Dp(12), Px(Corner + 2)); return new(Width - size, Height - size, size, size); } }

    private void BeginPress(Point screen, bool resize)
    {
        if (ReadOnly || Look != NoteLook.Board) return;
        _resizing = resize;
        _dragging = !resize;
        BringToFront();
        _pressScreen = screen;
        _pressBounds = Bounds;
        if (_dragging) Grabbed?.Invoke(this);
    }

    private void DragTo(Point screen)
    {
        if (!_dragging && !_resizing) return;
        Size delta = (Size)screen - (Size)_pressScreen;
        Rectangle next = _dragging ? _pressBounds with { X = Math.Max(0, _pressBounds.X + delta.Width), Y = Math.Max(0, _pressBounds.Y + delta.Height) }
            : _pressBounds with { Width = _pressBounds.Width + delta.Width, Height = _pressBounds.Height + delta.Height };
        if (Snap is not null) next = Snap(next, _resizing);
        next = next with { Width = Math.Max(Px(MemoirDocument.MinWidth), next.Width), Height = Math.Max(Px(MemoirDocument.LeastHeight(Note.Kind)), next.Height) };
        if (_resizing && Row is not null) next = next with { Height = Px(MemoirDocument.RowHeight) };
        // An image keeps its proportions: the width decides, or the height when it was pulled further.
        if (_resizing && Picture is not null)
        {
            int width = Math.Max(next.Width, delta.Height > delta.Width ? (int)((double)(next.Height - Dp(5) - CaptionSpace) * Note.Media!.Width / Note.Media.Height) : 0);
            width = Math.Min(width, Px(MemoirDocument.MaxSize));
            next = next with { Width = width, Height = Px(PictureHeight((int)Math.Round(width / Zoom * 96 / DeviceDpi))) };
        }
        Bounds = next;
        if (_dragging) Dragged?.Invoke(this);
    }

    /// <summary>
    /// A press with Ctrl on the top strip of a card, wherever the pointer is there, picks the note. Below it Ctrl+click
    /// belongs to the text. The wheel with Ctrl zooms the board; elsewhere it does nothing, never the text alone.
    /// </summary>
    private bool PickedBy(Control part, in Message m)
    {
        if (m.Msg == 0x20A && (m.WParam & 8) != 0) // WM_MOUSEWHEEL with MK_CONTROL
        {
            if (Look == NoteLook.Board) ZoomWheel?.Invoke((short)((m.WParam >> 16) & 0xFFFF), new Point((short)(m.LParam & 0xFFFF), (short)((m.LParam >> 16) & 0xFFFF)));
            return true;
        }
        if (m.Msg is not (0x201 or 0x203) || (m.WParam & 8) == 0 || Look != NoteLook.Board) return false; // WM_LBUTTONDOWN, WM_LBUTTONDBLCLK with MK_CONTROL
        var at = new Point((short)(m.LParam & 0xFFFF), (short)((m.LParam >> 16) & 0xFFFF));
        if (part != this) at.Y += part.Top;
        if (at.Y >= Px(Header) && (Face is null || part != Face)) return false; // an image and a row have no text that Ctrl+click could belong to
        Picked?.Invoke(this);
        return true;
    }

    protected override void WndProc(ref Message m)
    {
        if (!PickedBy(this, m)) base.WndProc(ref m);
    }

    /// <summary>The title on one line; Ctrl+click on it picks the note.</summary>
    private sealed class PickBox : TextBox
    {
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<Message, bool>? Pick { get; set; }
        protected override void WndProc(ref Message m) { if (Pick?.Invoke(m) != true) base.WndProc(ref m); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging || _resizing) { DragTo(PointToScreen(e.Location)); return; }
        Cursor = Callout && !ReadOnly && IconBounds.Contains(e.Location) ? Cursors.Hand : Look != NoteLook.Board ? Cursors.Default : CornerBounds.Contains(e.Location) ? Cursors.SizeNWSE
            : e.Y < Px(Header) ? Cursors.SizeAll : Cursors.Default;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _iconPressed = Callout && !ReadOnly && e.Button == MouseButtons.Left && IconBounds.Contains(e.Location);
        if (e.Button != MouseButtons.Left || Look != NoteLook.Board) return;
        bool corner = CornerBounds.Contains(e.Location);
        if (corner || e.Y < Px(Header)) BeginPress(PointToScreen(e.Location), corner);
        else FocusContent();
        Capture = _dragging || _resizing;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        bool icon = _iconPressed && IconBounds.Contains(e.Location) && (!_dragging || Bounds == _pressBounds);
        _iconPressed = false;
        EndPress(apply: true);
        if (icon) CalloutPressed?.Invoke(this, new(IconBounds.Left, IconBounds.Bottom + Px(4)));
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && !MenuButton.Capture && Face?.Capture != true) EndPress(apply: true);
    }

    private void EndPress(bool apply)
    {
        if (!_dragging && !_resizing) return;
        bool moved = _dragging, resized = _resizing;
        _dragging = _resizing = false;
        Capture = false;
        if (!apply) { Bounds = _pressBounds; if (moved) Dragged?.Invoke(this); }
        else if (Bounds != _pressBounds) { Placed?.Invoke(this, resized); Changed?.Invoke(this); }
        Released?.Invoke(this);
        UpdateHover();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && (_dragging || _resizing || _reordering))
        {
            CancelMove();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>Escape: the block returns to where the mouse took it.</summary>
    internal void CancelMove()
    {
        MenuButton.CancelDrag();
        Face?.CancelDrag();
        if (_reordering) { _reordering = false; ReorderEnded?.Invoke(this, false); }
        EndPress(apply: false);
    }

    // ---- Painting --------------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        bool page = Look == NoteLook.Page;
        g.Clear(page ? _palette.Page : Parent?.BackColor ?? _palette.Page);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (page)
        {
            if (Callout)
            {
                using GraphicsPath paper = MemoirIcons.Rounded(new RectangleF(Px(Gutter) + .5f, .5f, Width - Px(Gutter) - 1.5f, Height - 1.5f), Px(9));
                using (var fill = new SolidBrush(Surface)) g.FillPath(fill, paper);
                if (SystemInformation.HighContrast) using (var edge = new Pen(_palette.Line)) g.DrawPath(edge, paper);
            }
            if (Sticky) using (var strip = new SolidBrush(_palette.Strip(Note.Color))) g.FillRectangle(strip, Px(Gutter), 0, Px(Strip), Height);
        }
        else
        {
            bool focused = ContainsFocus || Selected;
            float width = focused ? Dp(2) : 1;
            using GraphicsPath path = MemoirIcons.Rounded(new RectangleF(width / 2, width / 2, Width - width - .5f, Height - width - .5f), Px(10));
            using (var fill = new SolidBrush(Surface)) g.FillPath(fill, path);
            if (Sticky)
            {
                GraphicsState state = g.Save();
                g.SetClip(path);
                using (var strip = new SolidBrush(_palette.Strip(Note.Color))) g.FillRectangle(strip, 0, 0, Px(Strip) + width, Height);
                g.Restore(state);
            }
            using (var edge = new Pen(focused ? _palette.Accent : Callout && !SystemInformation.HighContrast ? Surface : _palette.Line, width)) g.DrawPath(edge, path);
            if (Look == NoteLook.Board)
            {
                using var corner = new Pen(_palette.Faint, Math.Max(1, Px(1.2f))) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                int r = Width - Px(6), b = Height - Px(6);
                g.DrawLine(corner, r, b - Px(8), r - Px(8), b);
                g.DrawLine(corner, r, b - Px(4), r - Px(4), b);
            }
        }
        if (Callout) MemoirIcons.Draw(g, CalloutIcon(Note.Callout!.Value), IconBounds, _palette.CalloutInk(Note.Callout.Value));
        if (!Note.Pinned) return;
        float size = Px(14);
        // The image covers the card, so its pin stands in the margin of the page; elsewhere the image draws it.
        if (Picture is not null)
        {
            if (page) DrawPin(g, new RectangleF(Px(Gutter) - size - Px(6), Px(36), size, size), _palette.Accent);
            return;
        }
        if (Row is not null)
        {
            if (page) DrawPin(g, new RectangleF(Px(Gutter) - size - Px(3), Px(2), size, size), _palette.Accent);
            return;
        }
        DrawPin(g, page ? new RectangleF(Width - size - (Callout ? Px(12) : 0), Insets.Top + Px(3), size, size)
            : new RectangleF(MenuButton.Left - size - Px(3), MenuButton.Top + (MenuButton.Height - size) / 2f, size, size), _palette.Accent);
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
        if (disposing && !HasEditor) Editor.Dispose();
        if (disposing) { editor.Dispose(); title.Dispose(); _countFont?.Dispose(); _listFont?.Dispose(); }
    }
}
