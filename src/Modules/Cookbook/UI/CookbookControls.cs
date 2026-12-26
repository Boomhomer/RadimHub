using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Controls;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>A block of a vertical page that says how tall it is in a given width.</summary>
internal interface IPageBlock { int HeightFor(int width); }

/// <summary>A button with an icon of the shared catalogue; without a text it is a square with its accessible name in a tooltip.</summary>
internal sealed class IconButton : FluentButton, ICookbookSurface
{
    private static readonly ToolTip Tips = new();
    private readonly string _icon;
    private CookbookLook _look = new(true);
    private bool _marked, _compact;

    public IconButton(string icon, string text, bool showText = true)
    {
        _icon = icon;
        Text = showText ? text : "";
        AccessibleName = text;
        Font = new Font("Segoe UI", 9.5f);
        UseMnemonic = false;
        if (!showText) Tips.SetToolTip(this, text);
    }

    /// <summary>The accented state of a button that switches something on.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Marked { get => _marked; set { if (_marked != value) { _marked = value; ApplyLook(_look); } } }

    /// <summary>Only the icon with its name in a tooltip, where the whole text has no room.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Compact
    {
        get => _compact;
        set
        {
            if (_compact == value) return;
            _compact = value;
            Tips.SetToolTip(this, value ? AccessibleName : null);
            Invalidate();
        }
    }

    private bool IconOnly => Compact || Text.Length == 0;
    private int TextWidth => TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;

    protected override void Dispose(bool disposing)
    {
        // The shared tooltip would keep the button alive.
        if (disposing) Tips.SetToolTip(this, null);
        base.Dispose(disposing);
    }

    /// <summary>The width that shows the whole text.</summary>
    public int NaturalWidth => IconOnly ? LogicalToDeviceUnits(ControlTokens.Height) : TextWidth + LogicalToDeviceUnits(54);

    public void ApplyLook(CookbookLook look)
    {
        _look = look;
        Accent = look.Accent;
        BackColor = Primary ? look.Accent : Marked ? look.Tint : look.Tokens.Raised;
        ForeColor = Primary ? look.OnAccent : Marked ? look.Ink : look.Tokens.Text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Color surface = Primary ? Accent : BackColor;
        if (CookbookLook.Contrast)
        {
            e.Graphics.Clear(BackColor);
            using var frame = new Pen(ForeColor, Focused ? 3 : 1);
            e.Graphics.DrawRectangle(frame, 1, 1, Width - 3, Height - 3);
        }
        else PaintSurface(e.Graphics, surface, ForeColor);
        Color ink = Enabled ? ForeColor : CookbookLook.Mix(BackColor, ForeColor, 45);
        int icon = LogicalToDeviceUnits(16), gap = LogicalToDeviceUnits(9),
            left = IconOnly ? (Width - icon) / 2 : Math.Max(LogicalToDeviceUnits(14), (Width - icon - gap - TextWidth) / 2);
        _look.Icon(e.Graphics, _icon, new RectangleF(left, (Height - icon) / 2f, icon, icon), ink, surface);
        if (IconOnly) return;
        int start = left + icon + gap;
        TextRenderer.DrawText(e.Graphics, Text, Font, Rectangle.FromLTRB(start, 0, Width - LogicalToDeviceUnits(8), Height), ink,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }
}

/// <summary>A multi-line text in the frame of the single-line boxes; it grows with its text up to a limit.</summary>
internal sealed class TextArea : Panel, IPageBlock, ICookbookSurface
{
    private readonly TextBox _box;
    private readonly int _minLines, _maxLines;
    private CookbookLook _look = new(true);

    public TextArea(string name, string label, int minLines, int maxLines = 16)
    {
        (_minLines, _maxLines) = (minLines, maxLines);
        _box = new TextBox
        {
            Name = name, AccessibleName = label, Multiline = true, AcceptsReturn = true, WordWrap = true, BorderStyle = BorderStyle.None,
            ScrollBars = ScrollBars.None, Font = new Font("Segoe UI", 10)
        };
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        Controls.Add(_box);
        _box.GotFocus += (_, _) => Invalidate();
        _box.LostFocus += (_, _) => Invalidate();
        _box.HandleCreated += (_, _) => _look.ScrollBars(_box);
        _box.TextChanged += (_, _) => { if (Height != HeightFor(Width)) PageBody.Relayout(this); };
        Click += (_, _) => _box.Focus();
    }

    public TextBox Box => _box;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Value { get => _box.Text; set => _box.Text = value; }

    public int HeightFor(int width)
    {
        int inner = Math.Max(20, width - LogicalToDeviceUnits(20)), line = _box.Font.Height;
        int text = TextRenderer.MeasureText(_box.Text + " ", _box.Font, new Size(inner, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height;
        return Math.Clamp(text, _minLines * line, _maxLines * line) + LogicalToDeviceUnits(18);
    }

    public void ApplyLook(CookbookLook look)
    {
        _look = look;
        BackColor = _box.BackColor = look.Tokens.Raised;
        _box.ForeColor = look.Tokens.Text;
        look.ScrollBars(_box);
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_box is null) return;
        int x = LogicalToDeviceUnits(10), y = LogicalToDeviceUnits(9);
        _box.SetBounds(x, y, Math.Max(1, Width - 2 * x), Math.Max(1, Height - 2 * y));
        ScrollBars bars = HeightFor(Width) > LogicalToDeviceUnits(18) + _maxLines * _box.Font.Height - 1 ? ScrollBars.Vertical : ScrollBars.None;
        if (_box.ScrollBars != bars) _box.ScrollBars = bars;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? BackColor);
        Paint2.Round(e.Graphics, new(1, 1, Width - 3, Height - 3), LogicalToDeviceUnits(6), BackColor,
            _box.Focused ? _look.Accent : CookbookLook.Mix(_look.Tokens.Border, _look.Tokens.Muted, CookbookLook.Contrast ? 100 : 32), _box.Focused ? LogicalToDeviceUnits(2) : 1);
    }
}

internal static class Paint2
{
    public static GraphicsPath Rounded(RectangleF box, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Max(1, Math.Min(2 * radius, Math.Min(box.Width, box.Height)));
        path.AddArc(box.X, box.Y, d, d, 180, 90);
        path.AddArc(box.Right - d, box.Y, d, d, 270, 90);
        path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
        path.AddArc(box.X, box.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Round(Graphics g, RectangleF box, float radius, Color fill, Color? edge = null, float width = 1)
    {
        if (box.Width < 1 || box.Height < 1) return;
        SmoothingMode mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath path = Rounded(box, radius);
        using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
        if (edge is { } color) { using var pen = new Pen(color, width); g.DrawPath(pen, path); }
        g.SmoothingMode = mode;
    }

    /// <summary>The image cut to the proportions of the box, so it fills all of it.</summary>
    public static void Cover(Graphics g, Image image, RectangleF box)
    {
        float scale = Math.Max(box.Width / image.Width, box.Height / image.Height);
        var part = new SizeF(box.Width / scale, box.Height / scale);
        Scaled(g, image, box, new((image.Width - part.Width) / 2, (image.Height - part.Height) / 2, part.Width, part.Height));
    }

    /// <summary>The whole image in the middle of the box, never enlarged.</summary>
    public static void Contain(Graphics g, Image image, RectangleF box)
    {
        float scale = Math.Min(1, Math.Min(box.Width / image.Width, box.Height / image.Height));
        var size = new SizeF(image.Width * scale, image.Height * scale);
        Scaled(g, image, new(box.X + (box.Width - size.Width) / 2, box.Y + (box.Height - size.Height) / 2, size.Width, size.Height), new(0, 0, image.Width, image.Height));
    }

    private static void Scaled(Graphics g, Image image, RectangleF box, RectangleF part)
    {
        var state = g.Save();
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(image, box, part, GraphicsUnit.Pixel);
        g.Restore(state);
    }
}

/// <summary>A caption above one input.</summary>
internal sealed class Field : Panel, IPageBlock, ICookbookSurface
{
    private readonly Label _caption;
    private readonly Control _input;

    public Field(string caption, Control input)
    {
        _input = input;
        _caption = new Label { Text = caption, UseMnemonic = false, AutoEllipsis = true, Font = new Font("Segoe UI", 9), TextAlign = ContentAlignment.BottomLeft };
        Controls.AddRange([_caption, input]);
    }

    private int CaptionHeight => _caption.Font.Height + LogicalToDeviceUnits(5);
    public int HeightFor(int width) => CaptionHeight + (_input is IPageBlock block ? block.HeightFor(width) : LogicalToDeviceUnits(ControlTokens.Height));

    public void ApplyLook(CookbookLook look)
    {
        BackColor = _caption.BackColor = look.Tokens.Panel;
        _caption.ForeColor = look.Tokens.Muted;
        look.Apply(_input);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_input is null) return;
        _caption.SetBounds(0, 0, Width, CaptionHeight - LogicalToDeviceUnits(3));
        _input.SetBounds(0, CaptionHeight, Width, Math.Max(1, Height - CaptionHeight));
    }
}

/// <summary>Blocks side by side in columns of the same width; as many in a line as fit.</summary>
internal sealed class FieldGrid : Panel, IPageBlock, ICookbookSurface
{
    private readonly int _minWidth;

    public FieldGrid(int minWidth, params Control[] fields)
    {
        _minWidth = minWidth;
        Controls.AddRange(fields);
    }

    public int HeightFor(int width) => Arrange(width, place: false);

    public void ApplyLook(CookbookLook look)
    {
        BackColor = look.Tokens.Panel;
        foreach (Control child in Controls) look.Apply(child);
    }

    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Arrange(Width, place: true); }

    private int Arrange(int width, bool place)
    {
        if (Controls.Count == 0) return 0;
        int gap = LogicalToDeviceUnits(12);
        int columns = Math.Clamp((width + gap) / (LogicalToDeviceUnits(_minWidth) + gap), 1, Controls.Count);
        int column = (width - (columns - 1) * gap) / columns, y = 0;
        for (int i = 0; i < Controls.Count; i += columns)
        {
            Control[] line = [.. Controls.Cast<Control>().Skip(i).Take(columns)];
            int height = line.Max(child => child is IPageBlock block ? block.HeightFor(column) : LogicalToDeviceUnits(ControlTokens.Height));
            if (y > 0) y += gap;
            if (place) for (int c = 0; c < line.Length; c++) line[c].SetBounds(c * (column + gap), y, column, height);
            y += height;
        }
        return y;
    }
}

/// <summary>A titled card of a form with its blocks one under another.</summary>
internal sealed class FormSection : Panel, IPageBlock, ICookbookSurface
{
    private readonly Label _title;
    private Color _border;

    public FormSection(string title, params Control[] blocks)
    {
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        _title = new Label { Text = title, UseMnemonic = false, Font = new Font("Segoe UI", 11.5f, FontStyle.Bold), AccessibleRole = AccessibleRole.StaticText };
        Controls.Add(_title);
        Controls.AddRange(blocks);
    }

    public int HeightFor(int width) => Arrange(width, place: false);

    public void ApplyLook(CookbookLook look)
    {
        BackColor = _title.BackColor = look.Tokens.Panel;
        _title.ForeColor = look.Tokens.Text;
        _border = look.Tokens.Border;
        foreach (Control child in Controls) if (child != _title) look.Apply(child);
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); if (_title is not null) Arrange(Width, place: true); }

    private int Arrange(int width, bool place)
    {
        int pad = LogicalToDeviceUnits(18), gap = LogicalToDeviceUnits(12), inner = Math.Max(1, width - 2 * pad), y = LogicalToDeviceUnits(14);
        foreach (Control child in Controls)
        {
            int height = child == _title ? _title.Font.Height + LogicalToDeviceUnits(2)
                : child is IPageBlock block ? block.HeightFor(inner) : LogicalToDeviceUnits(ControlTokens.Height);
            if (place) child.SetBounds(pad, y, inner, height);
            y += height + gap;
        }
        return y - gap + pad;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? BackColor);
        Paint2.Round(e.Graphics, new(.5f, .5f, Width - 2, Height - 2), LogicalToDeviceUnits(10), BackColor, _border);
    }
}

/// <summary>The scrolling page: blocks one under another in a limited width, scrolled on its own.</summary>
internal sealed class PageBody : Panel, ICookbookSurface
{
    private readonly int _maxWidth;
    private bool _arranging;

    public PageBody(int maxWidth, params Control[] blocks)
    {
        _maxWidth = maxWidth;
        DoubleBuffered = true;
        PanelScroll.Attach(this);
        Controls.AddRange(blocks);
    }

    /// <summary>A block inside the page changed its height.</summary>
    public static void Relayout(Control block)
    {
        for (Control? parent = block.Parent; parent is not null; parent = parent.Parent)
            if (parent is PageBody body) { body.PerformLayout(); return; }
    }

    public void ApplyLook(CookbookLook look)
    {
        BackColor = look.Tokens.Canvas;
        PanelScroll.ApplyTheme(this, look.Dark);
        foreach (Control child in Controls) look.Apply(child);
        Invalidate();
    }

    public void ScrollToTop() => AutoScrollPosition = Point.Empty;

    protected override void OnLayout(LayoutEventArgs e) => Arrange(e);

    // The blocks go first: the scroll bars are computed from their places.
    private void Arrange(LayoutEventArgs e)
    {
        if (_arranging) { base.OnLayout(e); return; }
        _arranging = true;
        try
        {
            // A second pass when the scroll bar appeared or went away and changed the width.
            for (int pass = 0; pass < 2; pass++)
            {
                int viewport = ClientSize.Width, side = LogicalToDeviceUnits(24), gap = LogicalToDeviceUnits(14), y = LogicalToDeviceUnits(4);
                int width = Math.Clamp(viewport - 2 * side, 1, LogicalToDeviceUnits(_maxWidth));
                foreach (Control child in Controls)
                {
                    int height = ((IPageBlock)child).HeightFor(width);
                    child.SetBounds(side, y + AutoScrollPosition.Y, width, height);
                    y += height + gap;
                }
                AutoScrollMinSize = new(0, y - gap + side);
                base.OnLayout(e);
                if (viewport == ClientSize.Width) break;
            }
        }
        finally { _arranging = false; }
    }

    // Focusing a tall block must not jump to its top; the inputs inside are scrolled into view one by one.
    protected override Point ScrollToControl(Control activeControl) =>
        activeControl is TextBoxBase or ButtonBase or ComboBox ? base.ScrollToControl(activeControl) : AutoScrollPosition;
}
