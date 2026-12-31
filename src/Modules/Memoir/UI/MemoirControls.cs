using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using RadimHub.Controls;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// A quiet button of the light Memoir layout: an icon with an optional text, no frame until hovered, active or focused.
/// The keyboard and accessibility behaviour is the one of <see cref="FluentButton"/>.
/// </summary>
internal class QuietButton : FluentButton
{
    private MemoirPalette _palette = MemoirPalette.For(true);

    public QuietButton() => TabStop = true;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MemoirIcon Icon { get; set; }
    /// <summary>A switched-on toggle, or the chosen one of a group.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Active { get; set { field = value; Invalidate(); } }
    /// <summary>The chosen state is an accent line below the text (Stránka / Nástěnka) instead of a filled surface.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Underlined { get; init; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool LeftAligned { get; init; }
    /// <summary>A small arrow after the text: the button opens a list.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Drop { get; init; }
    /// <summary>The style of the text itself (the B, I and U buttons).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public FontStyle Style { get; init; }
    /// <summary>A colour shown by the button: a line below the letter, or its background.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? Mark { get; set { if (field != value) { field = value; Invalidate(); } } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool MarkBehind { get; init; }
    /// <summary>A click leaves the focus, and with it the selected text, in the editor.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool KeepsFocus { get; init { field = value; if (value) { SetStyle(ControlStyles.Selectable, false); TabStop = false; } } }

    public void ApplyPalette(MemoirPalette palette, Color back)
    {
        _palette = palette;
        BackColor = back;
        ForeColor = palette.Text;
        Accent = palette.Accent;
        Invalidate();
    }

    /// <summary>The zoom of the note the button belongs to.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float Zoom { get; set { if (field == value) return; field = value; Invalidate(); } } = 1;
    /// <summary>The command does not apply now: its bar leaves it out.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool LeftOut { get; set { if (field == value) return; field = value; Visible = !value; } }
    /// <summary>A narrow bar: only the icon is drawn, the name and the tip stay. A button without an icon keeps its text.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Compact { get; set { if (field == value) return; field = value; Invalidate(); } }
    private string Shown => Compact && Icon != MemoirIcon.None ? "" : Text;
    /// <summary>The longest text the button shows; its width stays the same for a shorter one.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? Longest { get; init; }

    private int Px(float logical) => (int)Math.Round(logical * Zoom * DeviceDpi / 96f);

    /// <summary>The width the icon and text need.</summary>
    public int ContentWidth()
    {
        using var bold = new Font(Font, FontStyle.Bold);
        int text = Shown.Length == 0 ? 0 : TextRenderer.MeasureText(Longest ?? Text, Underlined || Primary ? bold : Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
        if (Primary) return text + Px(16) + Px(9) + 2 * Px(18);
        return text + (Icon == MemoirIcon.None ? 0 : Px(16) + (text > 0 ? Px(6) : 0)) + (Underlined ? Px(4) : Px(16)) + (Drop ? Px(15) : 0);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Primary) { PaintPrimary(g); return; }
        bool filled = !Underlined && Enabled && (Active || Hovered || Pressed);
        var box = new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f);
        if (filled) using (GraphicsPath path = MemoirIcons.Rounded(box, Px(6))) using (var fill = new SolidBrush(_palette.Selected)) g.FillPath(fill, path);
        Color ink = !Enabled ? _palette.Faint : filled ? _palette.SelectedText : Active || Hovered ? _palette.Text : _palette.Muted;
        using var bold = Underlined && Active ? new Font(Font, FontStyle.Bold) : Style != FontStyle.Regular ? new Font(Font, Style) : null;
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        int icon = Icon == MemoirIcon.None ? 0 : Px(16), gap = icon > 0 && Shown.Length > 0 ? Px(6) : 0;
        int text = Shown.Length == 0 ? 0 : TextRenderer.MeasureText(g, Text, bold ?? Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width; // with an ellipsis it would measure the shortened text
        int x = LeftAligned ? Px(8) : Math.Max(0, (Width - icon - gap - text - (Drop ? Px(15) : 0)) / 2);
        if (Mark is { } mark)
            using (var fill = new SolidBrush(mark))
            {
                if (MarkBehind) g.FillRectangle(fill, x - Px(4), Height / 2f - Px(9), text + Px(8), Px(18));
                else g.FillRectangle(fill, x - Px(1), Height / 2f + Px(8), text + Px(2), Px(3));
            }
        if (Mark is not null || Style != FontStyle.Regular) ink = Enabled ? _palette.Text : _palette.Faint;
        if (Drop) MemoirIcons.Draw(g, MemoirIcon.ChevronDown, new RectangleF(Width - Px(19), (Height - Px(11)) / 2f, Px(11), Px(11)), _palette.Muted);
        MemoirIcons.Draw(g, Icon, new RectangleF(x, (Height - icon) / 2f, icon, icon), ink);
        if (text > 0) TextRenderer.DrawText(g, Text, bold ?? Font, new Rectangle(x + icon + gap, 0, Math.Max(1, Width - x - icon - gap), Height), ink, flags);
        if (Underlined && Active) using (var line = new SolidBrush(_palette.Accent)) g.FillRectangle(line, 0, Height - Px(2), Width, Px(2));
        if (Focused && ShowFocusCues)
            using (GraphicsPath path = MemoirIcons.Rounded(RectangleF.Inflate(box, -1, -1), Px(6))) using (var ring = new Pen(_palette.Accent, Px(2))) g.DrawPath(ring, path);
    }

    /// <summary>The main action of an empty place: filled with the accent.</summary>
    private void PaintPrimary(Graphics g)
    {
        var box = new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f);
        Color ink = _palette.OnAccent;
        using (GraphicsPath path = MemoirIcons.Rounded(box, Px(8)))
        {
            using (var fill = new SolidBrush(_palette.Accent)) g.FillPath(fill, path);
            if (Hovered || Pressed) using (var veil = new SolidBrush(Color.FromArgb(Pressed ? 60 : 30, ink))) g.FillPath(veil, path);
        }
        using var bold = new Font(Font, FontStyle.Bold);
        MemoirIcons.Draw(g, Icon, new RectangleF(Px(18), (Height - Px(16)) / 2f, Px(16), Px(16)), ink);
        int x = Px(18 + 16 + 9);
        TextRenderer.DrawText(g, Text, bold, new Rectangle(x, 0, Math.Max(1, Width - x), Height), ink,
            TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues)
            using (GraphicsPath path = MemoirIcons.Rounded(RectangleF.Inflate(box, -Px(3), -Px(3)), Px(5))) using (var ring = new Pen(ink, Px(2))) g.DrawPath(ring, path);
    }
}

/// <summary>
/// The middle of the workspace without a page: what is missing, why, and the one button that adds it. Read-only data show
/// no button.
/// </summary>
internal sealed class EmptyState : Control
{
    private const int TextWidth = 440, Tile = 56;
    private readonly Font _title = new("Segoe UI", 15.75f, FontStyle.Bold);
    private MemoirPalette _palette = MemoirPalette.For(true);
    private MemoirIcon _icon;
    private string _heading = "", _text = "";
    public QuietButton Action { get; } = new() { Name = "MemoirEmptyAction", Primary = true, Icon = MemoirIcon.Plus };

    public EmptyState()
    {
        Name = "MemoirEmpty";
        AccessibleRole = AccessibleRole.Grouping;
        TabStop = false;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Controls.Add(Action);
    }

    private int Px(float logical) => (int)Math.Round(logical * DeviceDpi / 96f);
    private const TextFormatFlags Flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

    public void Show(MemoirIcon icon, string heading, string text, string? action)
    {
        (_icon, _heading, _text) = (icon, heading, text);
        AccessibleName = heading + ". " + text;
        Action.Visible = action is not null;
        if (action is not null) Action.Text = Action.AccessibleName = action;
        Invalidate();
    }

    public void ApplyPalette(MemoirPalette palette)
    {
        _palette = palette;
        BackColor = palette.Page;
        Action.ApplyPalette(palette, palette.Page);
        Invalidate();
    }

    private (Rectangle Tile, Rectangle Heading, Rectangle Text) Places(int width)
    {
        var tile = new Rectangle((width - Px(Tile)) / 2, 0, Px(Tile), Px(Tile));
        int heading = TextRenderer.MeasureText(_heading, _title, new Size(width, 0), Flags).Height, text = TextRenderer.MeasureText(_text, Font, new Size(width, 0), Flags).Height;
        var first = new Rectangle(0, tile.Bottom + Px(18), width, heading);
        return (tile, first, new(0, first.Bottom + Px(8), width, text));
    }

    /// <summary>Lays the parts out for the available width and returns the size they need.</summary>
    public Size Arrange(int available)
    {
        int width = Math.Clamp(available, 1, Px(TextWidth));
        Rectangle text = Places(width).Text;
        if (!Action.Visible) return new(width, text.Bottom);
        int button = Math.Min(width, Action.ContentWidth());
        Action.SetBounds((width - button) / 2, text.Bottom + Px(20), button, Px(38));
        return new(width, Action.Bottom);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var (tile, heading, text) = Places(Width);
        using (GraphicsPath path = MemoirIcons.Rounded(tile, Px(14))) using (var fill = new SolidBrush(_palette.Tint)) g.FillPath(fill, path);
        MemoirIcons.Draw(g, _icon, RectangleF.Inflate(tile, -Px(14), -Px(14)), _palette.TintText);
        TextRenderer.DrawText(g, _heading, _title, heading, _palette.Text, Flags);
        TextRenderer.DrawText(g, _text, Font, text, _palette.Muted, Flags);
    }

    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) _title.Dispose(); }
}

/// <summary>
/// The handle of a note: dragging it moves or reorders the note, a plain click or the keyboard opens the note's menu.
/// </summary>
internal class NoteHandle : QuietButton
{
    private Point _press;
    private bool _pressed, _moved;

    /// <summary>Takes a press that selects the note instead of moving it.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<Message, bool>? Pick { get; set; }
    protected override void WndProc(ref Message m) { if (Pick?.Invoke(m) != true) base.WndProc(ref m); }

    public event Action<Point>? DragStarted, DragMoved;
    public event Action<bool>? DragEnded;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CanDrag { get; set; }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _pressed = CanDrag && e.Button == MouseButtons.Left;
        _moved = false;
        _press = PointToScreen(e.Location);
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_pressed) return;
        Point now = PointToScreen(e.Location);
        Size limit = SystemInformation.DragSize;
        if (!_moved && (Math.Abs(now.X - _press.X) > limit.Width || Math.Abs(now.Y - _press.Y) > limit.Height))
        {
            _moved = true;
            DragStarted?.Invoke(_press);
        }
        if (_moved) DragMoved?.Invoke(now);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool moved = _moved;
        _pressed = false;
        if (moved) DragEnded?.Invoke(true);
        base.OnMouseUp(e); // raises Click; _moved still says that it ended a drag
        _moved = false;
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (Capture || !_pressed) return;
        _pressed = false;
        if (_moved) DragEnded?.Invoke(true);
    }

    /// <summary>Escape during a drag: the note returns, the following mouse release does nothing.</summary>
    public void CancelDrag() => _pressed = false;

    protected override void OnClick(EventArgs e) { if (!_moved) base.OnClick(e); }
}

/// <summary>The search field: a rounded frame with the magnifier, the shared text box and the shortcut.</summary>
internal sealed class MemoirSearchField : Control
{
    private MemoirPalette _palette = MemoirPalette.For(true);
    public FluentTextBox Box { get; } = new()
    {
        Name = "MemoirSearch", BorderStyle = BorderStyle.None, PlaceholderText = "Hledat", AccessibleName = "Hledat v poznámkách (Ctrl+K)"
    };

    public MemoirSearchField()
    {
        Name = "MemoirSearchField";
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Controls.Add(Box);
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
        Box.EnabledChanged += (_, _) => Invalidate();
        Box.TextChanged += (_, _) => { PerformLayout(); Invalidate(); };
        Cursor = Cursors.IBeam;
    }

    private int Px(float logical) => (int)Math.Round(logical * DeviceDpi / 96f);
    private bool Hint => Box.TextLength == 0 && !Box.Focused;

    public void ApplyPalette(MemoirPalette palette)
    {
        _palette = palette;
        BackColor = palette.Nav;
        Box.BackColor = palette.Page; Box.ForeColor = palette.Text; Box.Accent = palette.Accent;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Box.Focus(); }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int height = Box.PreferredHeight;
        Box.SetBounds(Px(35), (Height - height) / 2, Math.Max(1, Width - Px(35) - Px(Box.TextLength == 0 ? 56 : 10)), height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float edge = Box.Focused ? Px(2) : 1;
        using GraphicsPath path = MemoirIcons.Rounded(new RectangleF(edge / 2, edge / 2, Width - edge - 1, Height - edge - 1), Px(8));
        using (var fill = new SolidBrush(_palette.Page)) g.FillPath(fill, path);
        using (var pen = new Pen(Box.Focused ? _palette.Accent : _palette.Line, edge)) g.DrawPath(pen, path);
        Color ink = Box.Enabled ? _palette.Muted : _palette.Guide; // nothing to search yet
        MemoirIcons.Draw(g, MemoirIcon.Search, new RectangleF(Px(10), (Height - Px(16)) / 2f, Px(16), Px(16)), ink);
        if (!Hint) return;
        using var small = new Font(Font.FontFamily, 8f);
        TextRenderer.DrawText(g, "Ctrl+K", small, new Rectangle(0, 0, Width - Px(10), Height), ink, _palette.Page,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

/// <summary>A rounded floating bar over the board with its commands and an optional text in front of them.</summary>
internal sealed class FloatingBar : Control
{
    private MemoirPalette _palette = MemoirPalette.For(true);
    private readonly QuietButton[][] _groups;
    /// <summary>What the commands belong to, for example the number of selected notes.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Caption { get; set { if (field == value) return; field = value; Invalidate(); } } = "";
    private int CaptionWidth => Caption.Length == 0 ? 0 : TextRenderer.MeasureText(Caption, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + Px(19);
    public IEnumerable<QuietButton> Buttons => _groups.SelectMany(group => group);

    public FloatingBar(params QuietButton[][] groups)
    {
        _groups = groups;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        AccessibleRole = AccessibleRole.ToolBar;
        TabStop = false;
        foreach (QuietButton button in groups.SelectMany(group => group)) Controls.Add(button);
    }

    private int Px(float logical) => (int)Math.Round(logical * DeviceDpi / 96f);

    public void ApplyPalette(MemoirPalette palette)
    {
        _palette = palette;
        BackColor = palette.Page;
        foreach (QuietButton button in _groups.SelectMany(group => group)) button.ApplyPalette(palette, palette.Popup);
        Invalidate();
    }

    /// <summary>Lays the commands out; when they do not fit into <paramref name="room"/>, those with an icon lose their text.</summary>
    public Size Arrange(int room = int.MaxValue)
    {
        foreach (QuietButton button in Buttons) button.Compact = false;
        Size full = Lay();
        if (full.Width <= room) return full;
        foreach (QuietButton button in Buttons) button.Compact = true;
        return Lay();
    }

    private Size Lay()
    {
        int x = Px(5) + (Caption.Length == 0 ? 0 : CaptionWidth + Px(9)), height = Px(40);
        for (int i = 0; i < _groups.Length; i++)
        {
            if (_groups[i].All(button => button.LeftOut)) continue;
            if (x > Px(5)) x += Px(9);
            foreach (QuietButton button in _groups[i])
            {
                if (button.LeftOut) continue;
                int width = button.ContentWidth();
                button.SetBounds(x, Px(5), width, height - Px(10));
                x += width + Px(2);
            }
        }
        return new(x + Px(3), height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath path = MemoirIcons.Rounded(new RectangleF(.5f, .5f, Width - 2, Height - 2), Px(9));
        using (var fill = new SolidBrush(_palette.Popup)) g.FillPath(fill, path);
        using var pen = new Pen(_palette.Line);
        g.DrawPath(pen, path);
        if (Caption.Length > 0)
            TextRenderer.DrawText(g, Caption, Font, new Rectangle(Px(14), 0, Width, Height), _palette.Muted, _palette.Popup,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        bool line = Caption.Length > 0;
        foreach (QuietButton[] group in _groups)
        {
            if (Array.Find(group, button => !button.LeftOut) is not { } first) continue;
            if (!line) { line = true; continue; }
            int x = first.Left - Px(6);
            g.DrawLine(pen, x, Px(11), x, Height - Px(11));
        }
    }
}

/// <summary>Menus in the colours of the module, readable in the dark theme as well.</summary>
internal sealed class MemoirMenuRenderer(MemoirPalette palette) : ToolStripProfessionalRenderer(new Colors(palette))
{
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = !e.Item.Enabled ? palette.Faint : e.Item.Selected ? palette.SelectedText : palette.Text;
        base.OnRenderItemText(e);
    }

    /// <summary>The tick of the current choice; a colour swatch keeps the frame around it.</summary>
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        if (e.Item.Image is not null) { base.OnRenderItemCheck(e); return; }
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle box = e.ImageRectangle;
        float unit = Math.Min(box.Width, box.Height) / 16f;
        using var pen = new Pen(palette.Accent, 2 * unit) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        e.Graphics.DrawLines(pen, [new PointF(box.X + 3.5f * unit, box.Y + 8.5f * unit), new PointF(box.X + 6.5f * unit, box.Y + 11.5f * unit), new PointF(box.X + 12.5f * unit, box.Y + 4.5f * unit)]);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = e.Item?.Enabled == false ? palette.Faint : palette.Text;
        base.OnRenderArrow(e);
    }

    private sealed class Colors(MemoirPalette palette) : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => palette.Popup;
        public override Color ImageMarginGradientBegin => palette.Popup;
        public override Color ImageMarginGradientMiddle => palette.Popup;
        public override Color ImageMarginGradientEnd => palette.Popup;
        public override Color MenuBorder => palette.Line;
        public override Color MenuItemBorder => palette.Selected;
        public override Color MenuItemSelected => palette.Selected;
        public override Color MenuItemSelectedGradientBegin => palette.Selected;
        public override Color MenuItemSelectedGradientEnd => palette.Selected;
        public override Color CheckBackground => palette.Selected;
        public override Color CheckSelectedBackground => palette.Selected;
        public override Color ButtonSelectedBorder => palette.Accent;
        public override Color SeparatorDark => palette.Line;
        public override Color SeparatorLight => palette.Popup;
    }
}

internal static class NativeTheme
{
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    /// <summary>Many parts of a control change at once and are drawn together.</summary>
    public static void DrawOnce(Control control, Action change)
    {
        bool shown = control.IsHandleCreated && control.Visible;
        if (shown) SendMessage(control.Handle, 0xB, 0, 0); // WM_SETREDRAW
        try { change(); }
        finally { if (shown) { SendMessage(control.Handle, 0xB, 1, 0); control.Invalidate(true); } }
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(nint window, string? app, string? id);

    /// <summary>The dark or light system style of a native control's scroll bars.</summary>
    public static void Apply(Control control, bool dark)
    {
        if (control.IsHandleCreated) SetWindowTheme(control.Handle, SystemInformation.HighContrast ? null : dark ? "DarkMode_Explorer" : "Explorer", null);
    }
}
