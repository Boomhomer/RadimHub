using System.Drawing.Drawing2D;

namespace RadimHub.Shell.UI;

/// <summary>
/// SET-03: the launcher of Application Dock. A band across the bottom of the home view (on the canvas, so the main
/// area scrolls under it) holds a rounded plate, centered and as wide as its tiles, with the module tiles of the dock
/// layout; categories are divided by thin separators. When the tiles do not fit, the band scrolls on its own
/// horizontally (scroll bar, mouse wheel over the band, keyboard focus) and the home never does.
/// </summary>
internal sealed class HomeDockBar : Panel
{
    private readonly List<int> _separators = [];
    private ShellPalette _palette = ShellPalette.For(Contracts.HubTheme.Dark);

    internal HomeDockBar()
    {
        Name = "HomeDock";
        AccessibleName = "Spouštěč modulů";
        AccessibleRole = AccessibleRole.ToolBar;
        TabStop = false;
        DoubleBuffered = true;
        ResizeRedraw = true;
        Visible = false;
        // Horizontal scrolling only: the vertical bar is switched off before AutoScroll is turned on.
        VerticalScroll.Enabled = false;
        VerticalScroll.Visible = false;
        VerticalScroll.Maximum = 0;
        AutoScroll = true;
        HorizontalScroll.SmallChange = 40;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal ShellPalette Palette { get => _palette; set { _palette = value; BackColor = Surface; ThemeScrollBar(); Invalidate(); } }

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetWindowTheme(nint hwnd, string? app, string? id);

    /// <summary>The bar's own scroll bar follows the theme (as in the Prism file list).</summary>
    private void ThemeScrollBar()
    {
        if (IsHandleCreated) SetWindowTheme(Handle, SystemInformation.HighContrast ? null : _palette.IsDark ? "DarkMode_Explorer" : "Explorer", null);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ThemeScrollBar(); }

    internal Color Surface => SystemInformation.HighContrast ? SystemColors.Window : _palette.Chrome;

    /// <summary>Content x positions (without the scroll offset) of the separators between categories.</summary>
    internal void SetSeparators(IEnumerable<int> positions)
    {
        _separators.Clear();
        _separators.AddRange(positions);
        Invalidate();
    }

    internal IReadOnlyList<int> Separators => _separators;

    /// <summary>The rounded plate in client coordinates (it does not scroll; the tiles do).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Rectangle Plate { get; set { if (field != value) { field = value; Invalidate(); } } }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? _palette.Canvas);
        if (Plate.Width <= 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        using var shape = HubDrawing.Rounded(new RectangleF(Plate.X + .5f, Plate.Y + .5f, Plate.Width - 1.5f, Plate.Height - 1.5f), 14 * scale);
        using (var fill = new SolidBrush(Surface)) g.FillPath(fill, shape);
        using (var edge = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : _palette.Border)) g.DrawPath(edge, shape);
        using var line = new Pen(SystemInformation.HighContrast ? SystemColors.GrayText : _palette.Border, Math.Max(1, scale));
        int top = Plate.Top + (int)(16 * scale), bottom = Plate.Bottom - (int)(16 * scale);
        foreach (int x in _separators)
        {
            int at = x + AutoScrollPosition.X;
            if (at > Plate.Left && at < Plate.Right) g.DrawLine(line, at, top, at, bottom);
        }
    }

    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }

    /// <summary>The wheel over the bar scrolls it sideways; without overflow it does nothing.</summary>
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!HorizontalScroll.Visible) return;
        int x = Math.Clamp(-AutoScrollPosition.X - e.Delta / 120 * LogicalToDeviceUnits(96), 0,
            Math.Max(0, DisplayRectangle.Width - ClientSize.Width));
        AutoScrollPosition = new Point(x, 0);
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
        Invalidate();
    }
}
