using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// The shown paper. It holds one page and one bitmap of it in the current size. The paper is white and has the colours of the
/// print in both themes; only what is around it belongs to the theme.
/// </summary>
internal sealed class PrintCanvas : ScrollableControl
{
    private DialogTheme _look = new(true);
    private PrintPage? _page;
    private double _width = LabelSettings.PageWidth, _height = LabelSettings.PageHeight;
    private bool _actual, _bad;
    private string _message = "";
    private Bitmap? _drawn;

    public PrintCanvas(string name)
    {
        Name = name;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        TabStop = true;
        AccessibleRole = AccessibleRole.Graphic;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        PanelScroll.Attach(this);
    }

    /// <summary>Times the paper was drawn, for tests.</summary>
    internal int Drawn { get; private set; }
    internal bool ShowsPaper => _page != null;
    internal string Message => _message;

    /// <param name="actual">In the real size by the scale of Windows, otherwise the whole paper in the window.</param>
    public void Show(PrintPage page, double width, double height, bool actual, string description)
    {
        (_page, _width, _height, _actual, _message) = (page, width, height, actual, "");
        AccessibleName = description;
        Forget();
    }

    /// <param name="bad">The text is a reason why nothing can be printed.</param>
    public void Say(string message, bool bad = false)
    {
        (_page, _message, _bad) = (null, message, bad);
        AccessibleName = message;
        Forget();
    }

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        BackColor = look.Dark ? look.Tokens.Canvas : look.Tokens.Raised;
        PanelScroll.ApplyTheme(this, look.Dark);
        Invalidate();
    }

    private void Forget()
    {
        _drawn?.Dispose();
        _drawn = null;
        Fit();
        Invalidate();
    }

    private int Edge => LogicalToDeviceUnits(14);
    private double Scale()
    {
        if (_actual) return PrintUnits.Pixels(1, DeviceDpi);
        return Math.Max(.05, Math.Min((Width - 2 * Edge) / _width, (Height - 2 * Edge) / _height));
    }

    private void Fit()
    {
        var size = _page != null && _actual ? Paper().Size + new Size(2 * Edge, 2 * Edge) : Size.Empty;
        if (AutoScrollMinSize != size) AutoScrollMinSize = size;
    }

    private Rectangle Paper()
    {
        double scale = Scale();
        var size = new Size(Math.Max(1, (int)Math.Round(_width * scale)), Math.Max(1, (int)Math.Round(_height * scale)));
        return new(new(Math.Max(Edge, (ClientSize.Width - size.Width) / 2), Math.Max(Edge, (ClientSize.Height - size.Height) / 2)), size);
    }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Fit(); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); }

    protected override bool IsInputKey(Keys keyData) => _actual && keyData is Keys.Up or Keys.Down or Keys.Left or Keys.Right || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int step = LogicalToDeviceUnits(60);
        var move = e.KeyCode switch { Keys.Up => new Size(0, -step), Keys.Down => new(0, step), Keys.Left => new(-step, 0), Keys.Right => new(step, 0), _ => Size.Empty };
        if (!_actual || move.IsEmpty) return;
        AutoScrollPosition = new(-AutoScrollPosition.X + move.Width, -AutoScrollPosition.Y + move.Height);
        e.Handled = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        if (_page == null)
        {
            TextRenderer.DrawText(g, _message, Font, Rectangle.Inflate(ClientRectangle, -2 * Edge, -Edge), _bad ? _look.Tokens.Error : _look.Tokens.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
        else
        {
            var paper = Paper();
            if (_drawn == null || _drawn.Size != paper.Size)
            {
                _drawn?.Dispose();
                _drawn = Draw(_page, paper.Size, paper.Width / _width);
                Drawn++;
            }
            paper.Offset(AutoScrollPosition);
            g.DrawImageUnscaled(_drawn, paper.Location);
            using var edge = new Pen(_look.Tokens.Border);
            g.DrawRectangle(edge, paper.X - 1, paper.Y - 1, paper.Width + 1, paper.Height + 1);
        }
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -2, -2));
    }

    /// <summary>White paper with the page on it.</summary>
    internal static Bitmap Draw(PrintPage page, Size size, double pixelsPerMm)
    {
        var bitmap = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);
        PrintPainter.Draw(g, page, pixelsPerMm);
        return bitmap;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _drawn?.Dispose(); _drawn = null; }
        base.Dispose(disposing);
    }
}
