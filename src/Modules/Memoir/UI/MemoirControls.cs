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

    private int Px(float logical) => (int)Math.Round(logical * DeviceDpi / 96f);

    /// <summary>The width the icon and text need.</summary>
    public int ContentWidth()
    {
        using var bold = new Font(Font, FontStyle.Bold);
        int text = Text.Length == 0 ? 0 : TextRenderer.MeasureText(Text, Underlined ? bold : Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
        return text + (Icon == MemoirIcon.None ? 0 : Px(16) + (text > 0 ? Px(6) : 0)) + (Underlined ? Px(4) : Px(16)) + (Drop ? Px(15) : 0);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool filled = !Underlined && Enabled && (Active || Hovered || Pressed);
        var box = new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f);
        if (filled) using (GraphicsPath path = MemoirIcons.Rounded(box, Px(6))) using (var fill = new SolidBrush(_palette.Selected)) g.FillPath(fill, path);
        Color ink = !Enabled ? _palette.Faint : filled ? _palette.SelectedText : Active || Hovered ? _palette.Text : _palette.Muted;
        using var bold = Underlined && Active ? new Font(Font, FontStyle.Bold) : Style != FontStyle.Regular ? new Font(Font, Style) : null;
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        int icon = Icon == MemoirIcon.None ? 0 : Px(16), gap = icon > 0 && Text.Length > 0 ? Px(6) : 0;
        int text = Text.Length == 0 ? 0 : TextRenderer.MeasureText(g, Text, bold ?? Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width; // with an ellipsis it would measure the shortened text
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
}

/// <summary>
/// The handle of a note: dragging it moves or reorders the note, a plain click or the keyboard opens the note's menu.
/// </summary>
internal sealed class NoteHandle : QuietButton
{
    private Point _press;
    private bool _pressed, _moved;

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
        MemoirIcons.Draw(g, MemoirIcon.Search, new RectangleF(Px(10), (Height - Px(16)) / 2f, Px(16), Px(16)), _palette.Muted);
        if (!Hint) return;
        using var small = new Font(Font.FontFamily, 8f);
        TextRenderer.DrawText(g, "Ctrl+K", small, new Rectangle(0, 0, Width - Px(10), Height), _palette.Muted, _palette.Page,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

/// <summary>A rounded floating bar over the board with its insert commands.</summary>
internal sealed class FloatingBar : Control
{
    private MemoirPalette _palette = MemoirPalette.For(true);
    private readonly QuietButton[][] _groups;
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

    public Size Arrange()
    {
        int x = Px(5), height = Px(40);
        for (int i = 0; i < _groups.Length; i++)
        {
            if (i > 0) x += Px(9);
            foreach (QuietButton button in _groups[i])
            {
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
        for (int i = 1; i < _groups.Length; i++)
        {
            int x = _groups[i][0].Left - Px(6);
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
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(nint window, string? app, string? id);

    /// <summary>The dark or light system style of a native control's scroll bars.</summary>
    public static void Apply(Control control, bool dark)
    {
        if (control.IsHandleCreated) SetWindowTheme(control.Handle, SystemInformation.HighContrast ? null : dark ? "DarkMode_Explorer" : "Explorer", null);
    }
}
