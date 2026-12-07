using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

/// <summary>
/// Ordered editing steps of the settings panel (IC-B B3). Rows are reordered by dragging, by Alt+↑/↓ or by the panel's
/// buttons; Delete removes and Space switches the selected step. Disabled steps stay in place and are drawn muted.
/// </summary>
internal sealed class PipelineStepList : ListBox, IAccentControl
{
    private int _dragFrom = -1;
    private Point _dragStart;
    private int _dropLine = -1;

    internal PipelineStepList()
    {
        Name = "PipelineSteps";
        AccessibleName = "Pořadí úprav";
        AccessibleDescription = "Kroky se provedou shora dolů. Pořadí změníte přetažením nebo klávesami Alt+šipka nahoru a dolů, Delete krok odebere, mezerník ho zapne nebo vypne.";
        DrawMode = DrawMode.OwnerDrawFixed;
        IntegralHeight = false;
        BorderStyle = BorderStyle.FixedSingle;
        Height = 150;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<int, string>? Describe { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<int, bool>? IsEnabledStep { get; set; }
    /// <summary>Raised with (from, to) when a row was dropped at another position.</summary>
    internal event Action<int, int>? MoveRequested;
    internal event Action<int>? MoveByKey;
    internal event Action? RemoveRequested;
    internal event Action? ToggleRequested;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ItemHeight = LogicalToDeviceUnits(30);
        // OLE drag and drop needs an STA thread; without it the buttons and keys still reorder.
        AllowDrop = Thread.CurrentThread.GetApartmentState() == ApartmentState.STA;
    }

    private Color Muted => Blend(ForeColor, BackColor, 0.45);
    private static Color Blend(Color a, Color b, double amount) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * amount), (int)(a.G + (b.G - a.G) * amount), (int)(a.B + (b.B - a.B) * amount));

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        var g = e.Graphics;
        using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, e.Bounds);
        if (e.Index < 0 || e.Index >= Items.Count) return;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        bool enabled = IsEnabledStep?.Invoke(e.Index) ?? true;
        var row = e.Bounds;
        if (selected)
        {
            using var fill = new SolidBrush(Color.FromArgb(SystemInformation.HighContrast ? 255 : 48, SystemInformation.HighContrast ? SystemColors.Highlight : Accent));
            g.FillRectangle(fill, row);
            using var bar = new SolidBrush(SystemInformation.HighContrast ? SystemColors.HighlightText : Accent);
            g.FillRectangle(bar, row.Left, row.Top + 4, LogicalToDeviceUnits(3), row.Height - 8);
        }
        var ink = SystemInformation.HighContrast && selected ? SystemColors.HighlightText : enabled ? ForeColor : Muted;
        string number = (e.Index + 1) + ".";
        int numberWidth = LogicalToDeviceUnits(26);
        var numberBox = new Rectangle(row.Left + LogicalToDeviceUnits(8), row.Top, numberWidth, row.Height);
        TextRenderer.DrawText(g, number, Font, numberBox, Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix);
        var textBox = Rectangle.FromLTRB(numberBox.Right + LogicalToDeviceUnits(8), row.Top, row.Right - LogicalToDeviceUnits(6), row.Bottom);
        string text = (Describe?.Invoke(e.Index) ?? Items[e.Index]?.ToString() ?? "") + (enabled ? "" : " · vypnuto");
        TextRenderer.DrawText(g, text, Font, textBox, ink,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        if ((e.State & DrawItemState.Focus) != 0 && Focused) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(row, -1, -1), ink, BackColor);
        if (_dropLine >= 0 && (_dropLine == e.Index || (_dropLine == Items.Count && e.Index == Items.Count - 1)))
        {
            int y = _dropLine == e.Index ? row.Top : row.Bottom - 2;
            using var pen = new Pen(Accent, LogicalToDeviceUnits(2)) { DashStyle = DashStyle.Solid };
            g.DrawLine(pen, row.Left + 2, y + 1, row.Right - 2, y + 1);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if ((e.Alt || e.Control) && e.KeyCode is Keys.Up or Keys.Down)
        {
            MoveByKey?.Invoke(e.KeyCode == Keys.Up ? -1 : 1);
            e.Handled = e.SuppressKeyPress = true;
            return;
        }
        if (e.KeyCode == Keys.Delete) { RemoveRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; return; }
        if (e.KeyCode == Keys.Space) { ToggleRequested?.Invoke(); e.Handled = e.SuppressKeyPress = true; return; }
        base.OnKeyDown(e);
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _dragFrom = e.Button == MouseButtons.Left ? IndexFromPoint(e.Location) : -1;
        _dragStart = e.Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragFrom < 0 || e.Button != MouseButtons.Left || !AllowDrop) return;
        var size = SystemInformation.DragSize;
        if (Math.Abs(e.X - _dragStart.X) < size.Width && Math.Abs(e.Y - _dragStart.Y) < size.Height) return;
        int from = _dragFrom;
        _dragFrom = -1;
        DoDragDrop(new DataObject(typeof(PipelineStepList).FullName!, from), DragDropEffects.Move);
        SetDropLine(-1);
    }

    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _dragFrom = -1; }

    private int DropIndex(Point screen)
    {
        var point = PointToClient(screen);
        int index = IndexFromPoint(point);
        if (index == NoMatches) return Items.Count;
        var bounds = GetItemRectangle(index);
        return point.Y > bounds.Top + bounds.Height / 2 ? index + 1 : index;
    }

    private void SetDropLine(int line) { if (_dropLine != line) { _dropLine = line; Invalidate(); } }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        if (e.Data?.GetDataPresent(typeof(PipelineStepList).FullName!) != true) { e.Effect = DragDropEffects.None; return; }
        e.Effect = DragDropEffects.Move;
        SetDropLine(DropIndex(new Point(e.X, e.Y)));
    }

    protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); SetDropLine(-1); }

    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        SetDropLine(-1);
        if (e.Data?.GetData(typeof(PipelineStepList).FullName!) is not int from) return;
        int to = DropIndex(new Point(e.X, e.Y));
        if (to > from) to--;
        if (to != from) MoveRequested?.Invoke(from, Math.Clamp(to, 0, Items.Count - 1));
    }
}

/// <summary>
/// A fixed phase of the conversion, shown above and below the orderable steps: framed by a dashed line and written in
/// muted ink, so it reads as information, not as an editable step.
/// </summary>
internal sealed class PipelinePhase : Control
{
    internal PipelinePhase(string name, string title, string text)
    {
        Name = name;
        Title = title;
        Text = text;
        AccessibleName = title;
        AccessibleDescription = text;
        AccessibleRole = AccessibleRole.StaticText;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Height = 52;
    }

    internal string Title { get; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);
        var muted = Color.FromArgb((ForeColor.R + BackColor.R * 2) / 3, (ForeColor.G + BackColor.G * 2) / 3, (ForeColor.B + BackColor.B * 2) / 3);
        var border = SystemInformation.HighContrast ? ForeColor : muted;
        using (var pen = new Pen(border) { DashStyle = DashStyle.Dash })
            g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        var ink = SystemInformation.HighContrast ? ForeColor : Color.FromArgb((ForeColor.R + BackColor.R) / 2, (ForeColor.G + BackColor.G) / 2, (ForeColor.B + BackColor.B) / 2);
        int pad = LogicalToDeviceUnits(8);
        var area = Rectangle.FromLTRB(pad, LogicalToDeviceUnits(4), Width - pad, Height - LogicalToDeviceUnits(4));
        using var bold = new Font(Font, FontStyle.Bold);
        var titleSize = TextRenderer.MeasureText(g, Title, bold, area.Size, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        TextRenderer.DrawText(g, Title, bold, area, ink, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        var body = Rectangle.FromLTRB(area.Left, area.Top + titleSize.Height, area.Right, area.Bottom);
        TextRenderer.DrawText(g, Text, Font, body, ink, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
}
