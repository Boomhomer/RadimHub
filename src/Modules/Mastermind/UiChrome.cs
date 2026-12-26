using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using RadimHub.Controls;

namespace RadimHub.Mastermind;

internal enum UiIcon
{
    None, Sidebar, File, Save, Undo, Redo, AddTopic, AddSubtopic, Relation,
    Structure, Theme, Search, Grid, Focus, Inspector, Sheet,
    ZoomOut, ZoomIn, Fit, Close, Swap, Delete, OpenLink, Image, Plus,
    ChevronUp, ChevronDown, Minimap
}

internal static class UiChrome
{
    public static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100,
        (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(nint window, string? app, string? id);

    /// <summary>Posuvníky seznamu nebo poznámky podle motivu. Pro panely stejnou práci dělá sdílený PanelScroll, tyto prvky ale neumí.</summary>
    public static void ThemeScrollBars(Control list, bool dark)
    {
        void Apply() => _ = SetWindowTheme(list.Handle, SystemInformation.HighContrast ? null : dark ? "DarkMode_Explorer" : "Explorer", null);
        if (list.IsHandleCreated) Apply();
        else list.HandleCreated += (_, _) => Apply();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScrollInfo { public int Size, Mask, Min, Max, Page, Position, Track; }
    [DllImport("user32.dll")] private static extern bool GetScrollInfo(nint window, int bar, ref ScrollInfo info);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    /// <summary>
    /// Seznam, poznámka a textové pole spolknou kolečko myši, i když samy nemají co posouvat, a panel pod kurzorem se
    /// zastaví. Kolečko proto dostane panel, jakmile pole v daném směru dál posunout nejde.
    /// </summary>
    public static void PassWheel(ScrollableControl panel, Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is ListBox or TextBoxBase)
                child.MouseWheel += (_, e) =>
                {
                    if (child.Parent is UpDownBase { ContainsFocus: true } || Scrolls(child, e.Delta)) return;
                    if (e is HandledMouseEventArgs handled) handled.Handled = true;
                    PanelScroll.Wheel(panel, e.Delta);
                };
            PassWheel(panel, child);
        }

        static bool Scrolls(Control control, int delta)
        {
            const int Style = -16, VerticalBar = 0x00200000, Vertical = 1, RangePagePosition = 7, VerticalScroll = 0x0115, Top = 6, Bottom = 7;
            if ((GetWindowLong(control.Handle, Style) & VerticalBar) == 0) return false;
            var info = new ScrollInfo { Size = Marshal.SizeOf<ScrollInfo>(), Mask = RangePagePosition };
            if (!GetScrollInfo(control.Handle, Vertical, ref info)) return false;
            // Seznam počítá rozsah v položkách včetně poslední, poznámka v bodech bez ní.
            int end = info.Max - Math.Max(info.Page, 1) + (control is ListBox ? 1 : 0);
            int left = delta > 0 ? info.Position - info.Min : end - info.Position;
            if (control is ListBox || left <= 0 || left > control.Font.Height) return left > 0;
            // Poznámka jezdí po celých řádcích a zbytek menší než řádek by kolečkem nedojela nikdy.
            SendMessage(control.Handle, VerticalScroll, delta > 0 ? Top : Bottom, 0);
            return false;
        }
    }

    public static void DrawIcon(Graphics g, UiIcon icon, RectangleF r, Color color, float strokeWidth = 1.5f)
    {
        if (icon == UiIcon.None || r.Width < 4 || r.Height < 4) return;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(color, strokeWidth) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(color);
        float x = r.X, y = r.Y, w = r.Width, h = r.Height, cx = x + w / 2f, cy = y + h / 2f;
        float u = Math.Min(w, h) / 16f;
        PointF P(float px, float py) => new(cx + (px - 8) * u, cy + (py - 8) * u);
        RectangleF R(float px, float py, float pw, float ph) => new(cx + (px - 8) * u, cy + (py - 8) * u, pw * u, ph * u);

        switch (icon)
        {
            case UiIcon.Sidebar:
                g.DrawRoundedRectangle(pen, Rectangle.Round(R(1.5f, 2.5f, 13, 11)), new Size(Math.Max(2, (int)(2 * u)), Math.Max(2, (int)(2 * u))));
                g.DrawLine(pen, P(5.8f, 2.5f), P(5.8f, 13.5f));
                break;
            case UiIcon.Inspector:
                g.DrawRoundedRectangle(pen, Rectangle.Round(R(1.5f, 2.5f, 13, 11)), new Size(Math.Max(2, (int)(2 * u)), Math.Max(2, (int)(2 * u))));
                g.DrawLine(pen, P(10.2f, 2.5f), P(10.2f, 13.5f));
                break;
            case UiIcon.File:
                g.DrawLines(pen, [P(3, 1.8f), P(9.8f, 1.8f), P(13, 5), P(13, 14.2f), P(3, 14.2f), P(3, 1.8f)]);
                g.DrawLines(pen, [P(9.6f, 2), P(9.6f, 5.2f), P(12.8f, 5.2f)]);
                break;
            case UiIcon.Save:
                g.DrawLines(pen, [P(2.2f, 2.2f), P(11.4f, 2.2f), P(13.8f, 4.6f), P(13.8f, 13.8f), P(2.2f, 13.8f), P(2.2f, 2.2f)]);
                g.DrawRectangle(pen, R(5, 2.2f, 5.5f, 3.8f));
                g.DrawRectangle(pen, R(4.5f, 9.2f, 7, 4.6f));
                break;
            case UiIcon.Undo:
                g.DrawArc(pen, R(3, 5.5f, 10, 8), 270, 175);
                g.DrawLines(pen, [P(5.8f, 3.2f), P(3, 5.6f), P(5.8f, 8.1f)]);
                g.DrawLine(pen, P(3.4f, 5.6f), P(8.5f, 5.6f));
                break;
            case UiIcon.Redo:
                g.DrawArc(pen, R(3, 5.5f, 10, 8), 95, 175);
                g.DrawLines(pen, [P(10.2f, 3.2f), P(13, 5.6f), P(10.2f, 8.1f)]);
                g.DrawLine(pen, P(7.5f, 5.6f), P(12.6f, 5.6f));
                break;
            case UiIcon.AddTopic:
                g.DrawRoundedRectangle(pen, Rectangle.Round(R(1.8f, 3.8f, 12.4f, 8.4f)), new Size(Math.Max(2, (int)(3 * u)), Math.Max(2, (int)(3 * u))));
                g.DrawLine(pen, P(8, 5.8f), P(8, 10.2f));
                g.DrawLine(pen, P(5.8f, 8), P(10.2f, 8));
                break;
            case UiIcon.AddSubtopic:
                g.DrawEllipse(pen, R(1.8f, 6, 4, 4));
                g.DrawLines(pen, [P(5.8f, 8), P(8.5f, 8), P(8.5f, 4.5f), P(11, 4.5f)]);
                g.DrawLines(pen, [P(8.5f, 8), P(8.5f, 11.5f), P(11, 11.5f)]);
                g.DrawEllipse(pen, R(11, 2.8f, 3.2f, 3.2f));
                g.DrawLine(pen, P(12.6f, 9.8f), P(12.6f, 13.2f));
                g.DrawLine(pen, P(10.9f, 11.5f), P(14.3f, 11.5f));
                break;
            case UiIcon.Relation:
                g.DrawEllipse(pen, R(1.8f, 9.8f, 3.6f, 3.6f));
                g.DrawEllipse(pen, R(10.6f, 2.6f, 3.6f, 3.6f));
                using (var dash = new Pen(color, strokeWidth) { DashStyle = DashStyle.Dash, StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawBezier(dash, P(4.8f, 10.2f), P(5.5f, 4.2f), P(8.5f, 4.2f), P(11, 5.2f));
                break;
            case UiIcon.Structure:
                g.FillEllipse(fill, R(6.4f, 2, 3.2f, 3.2f));
                g.DrawLines(pen, [P(8, 5.2f), P(8, 8.2f)]);
                g.DrawLines(pen, [P(3.2f, 11), P(3.2f, 8.2f), P(12.8f, 8.2f), P(12.8f, 11)]);
                g.FillEllipse(fill, R(1.8f, 11, 2.8f, 2.8f));
                g.FillEllipse(fill, R(6.6f, 11, 2.8f, 2.8f));
                g.FillEllipse(fill, R(11.4f, 11, 2.8f, 2.8f));
                break;
            case UiIcon.Theme:
                g.DrawEllipse(pen, R(2, 2, 12, 12));
                g.FillEllipse(fill, R(5.2f, 5, 2.2f, 2.2f));
                g.FillEllipse(fill, R(9.2f, 5, 2.2f, 2.2f));
                g.FillEllipse(fill, R(5.2f, 9.2f, 2.2f, 2.2f));
                break;
            case UiIcon.Search:
                g.DrawEllipse(pen, R(2.2f, 2.2f, 8.6f, 8.6f));
                g.DrawLine(pen, P(9.8f, 9.8f), P(13.8f, 13.8f));
                break;
            case UiIcon.Grid:
                for (int gx = 0; gx < 3; gx++)
                    for (int gy = 0; gy < 3; gy++)
                        g.FillEllipse(fill, R(2.8f + gx * 4.4f, 2.8f + gy * 4.4f, 1.8f, 1.8f));
                break;
            case UiIcon.Focus:
                g.DrawLines(pen, [P(2.2f, 5.8f), P(2.2f, 2.2f), P(5.8f, 2.2f)]);
                g.DrawLines(pen, [P(10.2f, 2.2f), P(13.8f, 2.2f), P(13.8f, 5.8f)]);
                g.DrawLines(pen, [P(13.8f, 10.2f), P(13.8f, 13.8f), P(10.2f, 13.8f)]);
                g.DrawLines(pen, [P(5.8f, 13.8f), P(2.2f, 13.8f), P(2.2f, 10.2f)]);
                break;
            case UiIcon.Sheet:
                g.DrawRoundedRectangle(pen, Rectangle.Round(R(2, 3, 12, 10)), new Size(Math.Max(2, (int)(2 * u)), Math.Max(2, (int)(2 * u))));
                g.DrawLine(pen, P(2, 10), P(14, 10));
                g.DrawLine(pen, P(7, 10), P(7, 13));
                break;
            case UiIcon.ZoomOut:
                g.DrawLine(pen, P(3.5f, 8), P(12.5f, 8));
                break;
            case UiIcon.ZoomIn:
            case UiIcon.Plus:
                g.DrawLine(pen, P(3.5f, 8), P(12.5f, 8));
                g.DrawLine(pen, P(8, 3.5f), P(8, 12.5f));
                break;
            case UiIcon.Fit:
                g.DrawLines(pen, [P(2.5f, 5.5f), P(2.5f, 2.5f), P(5.5f, 2.5f)]);
                g.DrawLines(pen, [P(10.5f, 2.5f), P(13.5f, 2.5f), P(13.5f, 5.5f)]);
                g.DrawLines(pen, [P(13.5f, 10.5f), P(13.5f, 13.5f), P(10.5f, 13.5f)]);
                g.DrawLines(pen, [P(5.5f, 13.5f), P(2.5f, 13.5f), P(2.5f, 10.5f)]);
                g.DrawRectangle(pen, R(5.8f, 5.8f, 4.4f, 4.4f));
                break;
            case UiIcon.Minimap:
                g.DrawRoundedRectangle(pen, Rectangle.Round(R(1.8f, 2.6f, 12.4f, 10.8f)), new Size(Math.Max(2, (int)(2 * u)), Math.Max(2, (int)(2 * u))));
                g.FillRectangle(fill, R(3.6f, 4.8f, 2.6f, 1.8f));
                g.FillRectangle(fill, R(3.6f, 8.8f, 2.2f, 1.6f));
                g.DrawRectangle(pen, R(7.4f, 5.6f, 5.2f, 5.8f));
                break;
            case UiIcon.Close:
                g.DrawLine(pen, P(4, 4), P(12, 12));
                g.DrawLine(pen, P(12, 4), P(4, 12));
                break;
            case UiIcon.Swap:
                g.DrawLine(pen, P(2.5f, 5.5f), P(13, 5.5f));
                g.DrawLines(pen, [P(10.5f, 3.2f), P(13.2f, 5.5f), P(10.5f, 7.8f)]);
                g.DrawLine(pen, P(13.5f, 10.5f), P(3, 10.5f));
                g.DrawLines(pen, [P(5.5f, 8.2f), P(2.8f, 10.5f), P(5.5f, 12.8f)]);
                break;
            case UiIcon.Delete:
                g.DrawLine(pen, P(2.8f, 4.2f), P(13.2f, 4.2f));
                g.DrawLine(pen, P(6, 2.5f), P(10, 2.5f));
                g.DrawLines(pen, [P(4.2f, 4.2f), P(5, 13.5f), P(11, 13.5f), P(11.8f, 4.2f)]);
                break;
            case UiIcon.OpenLink:
                g.DrawLines(pen, [P(8.5f, 2.5f), P(13.5f, 2.5f), P(13.5f, 7.5f)]);
                g.DrawLine(pen, P(7.5f, 8.5f), P(13.2f, 2.8f));
                g.DrawLines(pen, [P(11.5f, 10), P(11.5f, 13.5f), P(2.5f, 13.5f), P(2.5f, 4.5f), P(6, 4.5f)]);
                break;
            case UiIcon.Image:
                g.DrawRoundedRectangle(pen, Rectangle.Round(R(2, 2.8f, 12, 10.4f)), new Size(Math.Max(2, (int)(2 * u)), Math.Max(2, (int)(2 * u))));
                g.FillEllipse(fill, R(4.5f, 5, 2, 2));
                g.DrawLines(pen, [P(2.8f, 12), P(6.5f, 8.2f), P(9, 10.5f), P(11.2f, 8.4f), P(13.5f, 11.8f)]);
                break;
            case UiIcon.ChevronUp:
                g.DrawLines(pen, [P(4, 10), P(8, 6), P(12, 10)]);
                break;
            case UiIcon.ChevronDown:
                g.DrawLines(pen, [P(4, 6), P(8, 10), P(12, 6)]);
                break;
        }
        g.Restore(state);
    }
}

internal sealed class ToolActionButton : FluentButton
{
    private bool active;
    private bool compact;
    private string fullLabel = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public UiIcon Icon { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool DropDown { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Active
    {
        get => active;
        set { if (active != value) { active = value; Invalidate(); } }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Compact
    {
        get => compact;
        set { if (compact != value) { compact = value; UpdateWidth(); Invalidate(); } }
    }

    public ToolActionButton(UiIcon icon, string label, string accessibleName, bool dropDown = false)
    {
        Icon = icon;
        fullLabel = label;
        DropDown = dropDown;
        Text = label;
        AccessibleName = accessibleName;
        Height = 32;
        Margin = new(1, 0, 1, 0);
        UpdateWidth();
    }

    public void SetLabel(string label)
    {
        if (fullLabel == label) return;
        fullLabel = label;
        Text = label;
        UpdateWidth();
        Invalidate();
    }

    public void UpdateWidth()
    {
        bool showText = !compact && fullLabel.Length > 0;
        int iconW = Icon == UiIcon.None ? 0 : LogicalToDeviceUnits(16);
        int textW = showText ? TextRenderer.MeasureText(fullLabel, Font).Width : 0;
        int dropW = DropDown ? LogicalToDeviceUnits(11) : 0;
        int pad = LogicalToDeviceUnits(showText ? 16 : 12);
        int gap = showText && iconW > 0 ? LogicalToDeviceUnits(5) : 0;
        int min = LogicalToDeviceUnits(32);
        Width = Math.Max(min, pad + iconW + gap + textW + dropW);
    }

    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); UpdateWidth(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); UpdateWidth(); }

    /// <summary>Šířka se počítá z textu už pro skutečné měřítko, hromadný přepočet by ji zvětšil podruhé.</summary>
    protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
    {
        base.ScaleControl(factor, specified);
        UpdateWidth();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color parentBg = Parent?.BackColor ?? BackColor;
        g.Clear(parentBg);
        var tokens = ControlTokens.For(parentBg.GetBrightness() < .5f);
        bool showFrame = active || Hovered || Pressed || (Focused && ShowFocusCues);
        if (showFrame)
        {
            Color surface = !Enabled ? parentBg :
                Pressed ? UiChrome.Blend(tokens.Raised, Accent, 32) :
                active ? UiChrome.Blend(tokens.Raised, Accent, Hovered ? 28 : 18) :
                UiChrome.Blend(tokens.Raised, Accent, 12);
            Color edge = Focused && ShowFocusCues ? Accent :
                active ? Accent :
                Hovered && Enabled ? UiChrome.Blend(tokens.Border, Accent, 60) : tokens.Border;
            var box = Rectangle.Inflate(ClientRectangle, -LogicalToDeviceUnits(1), -LogicalToDeviceUnits(2));
            int curve = Math.Min(LogicalToDeviceUnits(10), Math.Min(box.Width, box.Height));
            using var brush = new SolidBrush(surface);
            g.FillRoundedRectangle(brush, box, new Size(curve, curve));
            using var pen = new Pen(edge, LogicalToDeviceUnits(Focused && ShowFocusCues ? 2 : 1));
            g.DrawRoundedRectangle(pen, box, new Size(curve, curve));
        }

        Color ink = !Enabled ? UiChrome.Blend(parentBg, tokens.Muted, 55) :
            active ? (parentBg.GetBrightness() < .5f ? Color.White : tokens.Text) : tokens.Text;
        bool showText = !compact && fullLabel.Length > 0;
        int iconSize = LogicalToDeviceUnits(15);
        int dropW = DropDown ? LogicalToDeviceUnits(10) : 0;
        int textW = showText ? TextRenderer.MeasureText(fullLabel, Font).Width : 0;
        int gap = showText && Icon != UiIcon.None ? LogicalToDeviceUnits(5) : 0;
        int contentW = (Icon != UiIcon.None ? iconSize : 0) + gap + textW + dropW;
        int x = Math.Max(LogicalToDeviceUnits(4), (Width - contentW) / 2);
        int yOff = Pressed && Enabled ? LogicalToDeviceUnits(1) : 0;

        if (Icon != UiIcon.None)
        {
            UiChrome.DrawIcon(g, Icon, new RectangleF(x, (Height - iconSize) / 2f + yOff, iconSize, iconSize),
                active && Enabled ? Accent : ink, LogicalToDeviceUnits(15) / 10f);
            x += iconSize + gap;
        }
        if (showText)
        {
            var tr = new Rectangle(x, yOff, Math.Max(1, Width - x - dropW - LogicalToDeviceUnits(2)), Height);
            TextRenderer.DrawText(g, fullLabel, Font, tr, ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            x += textW;
        }
        if (DropDown)
        {
            int cw = LogicalToDeviceUnits(8);
            UiChrome.DrawIcon(g, UiIcon.ChevronDown, new RectangleF(x + LogicalToDeviceUnits(2), (Height - cw) / 2f + yOff, cw, cw),
                Enabled ? tokens.Muted : ink, 1.3f);
        }
    }
}

internal sealed class ColorSwatchButton : FluentButton
{
    private int rgb = 0xffffff;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Rgb
    {
        get => rgb;
        set { if (rgb != value) { rgb = value; Text = $"#{rgb:X6}"; Invalidate(); } }
    }

    public Color SwatchColor => Color.FromArgb(255, Color.FromArgb(rgb));

    public ColorSwatchButton()
    {
        Height = 30;
        Text = "#FFFFFF";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color parentBg = Parent?.BackColor ?? BackColor;
        var tokens = ControlTokens.For(parentBg.GetBrightness() < .5f);
        PaintSurface(g, tokens.Raised, tokens.Text);
        int pad = LogicalToDeviceUnits(6);
        int chip = Math.Max(LogicalToDeviceUnits(14), Height - pad * 2 - LogicalToDeviceUnits(2));
        var chipRect = new Rectangle(pad + LogicalToDeviceUnits(2), (Height - chip) / 2, chip, chip);
        int curve = LogicalToDeviceUnits(4);
        using (var fill = new SolidBrush(SwatchColor))
            g.FillRoundedRectangle(fill, chipRect, new Size(curve, curve));
        Color chipEdge = SwatchColor.GetBrightness() > .75f ? Color.FromArgb(140, 60, 72, 94) : Color.FromArgb(130, 255, 255, 255);
        using (var pen = new Pen(chipEdge, 1f))
            g.DrawRoundedRectangle(pen, chipRect, new Size(curve, curve));
        var textRect = new Rectangle(chipRect.Right + LogicalToDeviceUnits(7), 0,
            Math.Max(1, Width - chipRect.Right - LogicalToDeviceUnits(10)), Height);
        TextRenderer.DrawText(g, Text, Font, textRect, Enabled ? tokens.Text : tokens.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

internal sealed class ThemedNumberBox : Panel
{
    private ControlTokens tokens = ControlTokens.Light;
    private Color accent = SystemColors.Highlight;

    public NumericUpDown Input { get; }

    public ThemedNumberBox(int min, int max, string accessibleName)
    {
        Height = 30;
        Padding = new(6, 5, 4, 4);
        DoubleBuffered = true;
        Input = new NumericUpDown
        {
            Minimum = min, Maximum = max, BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill, AccessibleName = accessibleName
        };
        Controls.Add(Input);
        Input.GotFocus += (_, _) => Invalidate();
        Input.LostFocus += (_, _) => Invalidate();
        Input.EnabledChanged += (_, _) => Invalidate();
    }

    public void ApplyTheme(ControlTokens t, Color a)
    {
        tokens = t;
        accent = a;
        BackColor = t.Raised;
        Input.BackColor = t.Raised;
        Input.ForeColor = t.Text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (SystemInformation.HighContrast) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var box = Rectangle.Inflate(ClientRectangle, -1, -1);
        int curve = LogicalToDeviceUnits(8);
        Color edge = Input.Focused && Input.Enabled ? accent : tokens.Border;
        using var pen = new Pen(edge, Input.Focused && Input.Enabled ? 1.6f : 1f);
        e.Graphics.DrawRoundedRectangle(pen, box, new Size(curve, curve));
    }
}

internal sealed class FluentMenuRenderer : ToolStripProfessionalRenderer
{
    private readonly ControlTokens tokens;
    private readonly Color accent;

    public FluentMenuRenderer(bool dark, Color accent) : base(new MenuColors(ControlTokens.For(dark), accent))
    {
        tokens = ControlTokens.For(dark);
        this.accent = accent;
        RoundedEdges = false;
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(tokens.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? tokens.Text : tokens.Muted;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        int y = e.Item.Height / 2;
        using var pen = new Pen(tokens.Border);
        e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var rect = new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2);
        if (e.Item.Selected && e.Item.Enabled)
        {
            using var brush = new SolidBrush(UiChrome.Blend(tokens.Raised, accent, 22));
            e.Graphics.FillRectangle(brush, rect);
        }
        else
        {
            using var brush = new SolidBrush(tokens.Panel);
            e.Graphics.FillRectangle(brush, e.Item.ContentRectangle);
        }
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = e.ImageRectangle;
        using var pen = new Pen(accent, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(pen, [new Point(r.Left + 3, r.Top + r.Height / 2),
            new Point(r.Left + r.Width / 2 - 1, r.Bottom - 4), new Point(r.Right - 3, r.Top + 4)]);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = e.Item?.Enabled == true ? tokens.Muted : UiChrome.Blend(tokens.Panel, tokens.Muted, 45);
        base.OnRenderArrow(e);
    }

    private sealed class MenuColors(ControlTokens t, Color a) : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => t.Panel;
        public override Color MenuBorder => t.Border;
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => UiChrome.Blend(t.Raised, a, 22);
        public override Color ImageMarginGradientBegin => t.Panel;
        public override Color ImageMarginGradientMiddle => t.Panel;
        public override Color ImageMarginGradientEnd => t.Panel;
        public override Color SeparatorDark => t.Border;
        public override Color SeparatorLight => t.Border;
    }
}

internal sealed class PopupHost : ToolStripDropDown
{
    public PopupHost(Control content)
    {
        AutoSize = true;
        Padding = Padding.Empty;
        Margin = Padding.Empty;
        DropShadowEnabled = true;
        Items.Add(new ToolStripControlHost(content) { Padding = Padding.Empty, Margin = Padding.Empty, AutoSize = true });
    }

    public void ApplyTheme(bool dark, Color accent)
    {
        var t = ControlTokens.For(dark);
        BackColor = t.Panel;
        Renderer = new FluentMenuRenderer(dark, accent);
    }
}

/// <summary>
/// Popisek řádku inspektoru. Výběrové pole si výšku určuje samo podle písma a mřížka o ní neví, proto ji za něj
/// hlásí popisek; jinak by pole při větším měřítku překrylo další řádek.
/// </summary>
internal sealed class FieldLabel : Label
{
    private readonly ComboBox? choice;

    public FieldLabel(ComboBox? choice)
    {
        this.choice = choice;
        AutoSize = true;
    }

    public bool Fits => choice == null || Height >= choice.Height;

    public override Size GetPreferredSize(Size proposedSize)
    {
        // Na jeden řádek: při stavbě má sloupec ještě nulovou šířku a zalomený popisek by řádek natrvalo zvýšil.
        var size = base.GetPreferredSize(Size.Empty);
        return choice == null ? size : new(size.Width, Math.Max(size.Height, choice.Height));
    }
}

/// <summary>
/// Pozastaví rozmístění celého stromu prvků, dokud se neposkládá. Uvolňuje se zevnitř ven, takže se každý panel
/// rozmístí jednou, až když jeho obsah zná svou velikost.
/// </summary>
internal sealed class LayoutHold
{
    private readonly Control root;
    private readonly HashSet<Control> held = [];

    public LayoutHold(Control root) { this.root = root; Include(root); }

    public void Include(Control control)
    {
        if (held.Add(control)) control.SuspendLayout();
        foreach (Control child in control.Controls) Include(child);
    }

    public void Release() => Release(root);

    private void Release(Control control)
    {
        foreach (Control child in control.Controls) Release(child);
        if (held.Remove(control)) control.ResumeLayout(true);
    }
}

/// <summary>
/// Řada tlačítek v inspektoru, která se zalomí podle skutečné šířky panelu. Samotný FlowLayoutPanel mřížka měří
/// s užší šířkou, než jakou nakonec dostane, a nechává pod ním prázdné místo.
/// </summary>
internal sealed class WrapRow : FlowLayoutPanel
{
    public WrapRow() { AutoSize = true; WrapContents = true; }

    public override Size GetPreferredSize(Size proposedSize)
    {
        int width = Available(this);
        if (width <= 0) return base.GetPreferredSize(proposedSize);
        var size = base.GetPreferredSize(new(width, 0));
        return new(Math.Min(size.Width, width), size.Height);
    }

    internal static int Available(Control control)
    {
        if (control.Parent is not { } parent) return 0;
        if (parent is not TableLayoutPanel grid) return Available(parent) - parent.Padding.Horizontal;
        int width = grid.ClientSize.Width - grid.Padding.Horizontal - control.Margin.Horizontal;
        return grid.GetColumnSpan(control) > 1 ? width : width - (int)Math.Ceiling(grid.ColumnStyles[0].Width);
    }
}

/// <summary>
/// Víceřádkový popisek v inspektoru. Panel oddílu se na výšku ptá bez omezení šířky; obyčejný popisek by ohlásil jediný
/// řádek a po zalomení by oddíl uřízl konec textu.
/// </summary>
internal sealed class WrapLabel : Label
{
    public WrapLabel() => AutoSize = true;

    public override Size GetPreferredSize(Size proposedSize)
    {
        int width = WrapRow.Available(this);
        return base.GetPreferredSize(width > 0 ? new(width, 0) : proposedSize);
    }
}
