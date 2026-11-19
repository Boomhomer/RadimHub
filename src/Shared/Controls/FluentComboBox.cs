namespace RadimHub.Controls;

public sealed class FluentComboBox : ComboBox, IAccentControl
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    public FluentComboBox() { DrawMode = DrawMode.OwnerDrawFixed; FlatStyle = FlatStyle.Flat; ItemHeight = Font.Height + LogicalToDeviceUnits(6); }
    protected override void OnFontChanged(EventArgs e)
    { base.OnFontChanged(e); ItemHeight = Font.Height + LogicalToDeviceUnits(6); }
    protected override void OnDpiChangedAfterParent(EventArgs e)
    { base.OnDpiChangedAfterParent(e); ItemHeight = Font.Height + LogicalToDeviceUnits(6); }
    protected override void WndProc(ref Message message)
    {
        base.WndProc(ref message);
        const int paint = 0x000F, print = 0x0317, printClient = 0x0318;
        if (message.Msg is not (paint or print or printClient) || !IsHandleCreated || Width < 24 || Height < 8 ||
            DropDownStyle != ComboBoxStyle.DropDownList || RightToLeft == RightToLeft.Yes || SystemInformation.HighContrast) return;
        using var graphics = message.Msg == paint ? Graphics.FromHwnd(Handle) : Graphics.FromHdc(message.WParam);
        int inset = LogicalToDeviceUnits(4), button = SystemInformation.VerticalScrollBarWidth;
        graphics.Clear(Parent?.BackColor ?? BackColor);
        FluentPaint.Frame(this, graphics, FluentPaint.Edge(this, Accent), BackColor);
        TextRenderer.DrawText(graphics, Text, Font, Rectangle.FromLTRB(inset + 2, inset / 2, Width - button - inset, Height - inset / 2),
            Enabled ? ForeColor : FluentPaint.Blend(BackColor, ForeColor, 70),
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        int x = Width - button / 2 - inset, y = Height / 2, half = LogicalToDeviceUnits(3);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var pen = new Pen(Enabled ? ForeColor : SystemColors.GrayText, Math.Max(1, DeviceDpi / 80f));
        graphics.DrawLines(pen, new Point[] { new(x - half, y - half / 2), new(x, y + half / 2), new(x + half, y - half / 2) });
    }
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        bool selected = (e.State & DrawItemState.Selected) != 0;
        Color fillColor = selected ? SystemInformation.HighContrast ? SystemColors.Highlight : FluentPaint.Blend(BackColor, Accent, 28) : BackColor;
        Color textColor = selected && SystemInformation.HighContrast ? SystemColors.HighlightText : Enabled ? ForeColor : SystemColors.GrayText;
        using var fill = new SolidBrush(fillColor); e.Graphics.FillRectangle(fill, e.Bounds);
        string text = e.Index >= 0 && e.Index < Items.Count ? GetItemText(Items[e.Index]) ?? "" : Text;
        TextRenderer.DrawText(e.Graphics, text, Font, Rectangle.Inflate(e.Bounds, -3, 0), textColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
    }
}
