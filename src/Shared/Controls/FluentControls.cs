using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace RadimHub.Controls;

public interface IAccentControl
{
    Color Accent { get; set; }
}

internal static class FluentPaint
{
    internal static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100,
        (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);

    internal static Color Edge(Control c, Color accent) => c.Focused && c.Enabled ? accent :
        Blend(c.BackColor, c.ForeColor, c.Enabled && c.ClientRectangle.Contains(c.PointToClient(Control.MousePosition)) ? 62 : 35);

    internal static void Frame(Control c, Graphics g, Color edge, Color? surface = null)
    {
        if (c.Width < 8 || c.Height < 8) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int inset = Math.Max(1, c.LogicalToDeviceUnits(1));
        var box = Rectangle.Inflate(c.ClientRectangle, -inset, -inset);
        var radius = new Size(c.LogicalToDeviceUnits(5), c.LogicalToDeviceUnits(5));
        if (surface is Color color)
        {
            using var fill = new SolidBrush(color);
            g.FillRoundedRectangle(fill, box, radius);
        }
        using var border = new Pen(edge, c.LogicalToDeviceUnits(c.Focused ? 2 : 1));
        g.DrawRoundedRectangle(border, box, radius);
    }
}

public class FluentButton : Button, IAccentControl
{
    [DefaultValue(false)]
    public bool Primary { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;
    protected bool Hovered { get; private set; }
    protected bool Pressed { get; private set; }
    public FluentButton()
    {
        FlatStyle = FlatStyle.Flat;
        UseVisualStyleBackColor = false;
        DoubleBuffered = true;
        Size = new(112, 34);
    }
    protected override void OnMouseEnter(EventArgs e) { Hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Pressed = e.Button == MouseButtons.Left; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) Pressed = false; Invalidate(); base.OnMouseCaptureChanged(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) Pressed = true; Invalidate(); base.OnKeyDown(e); }
    protected override void OnKeyUp(KeyEventArgs e) { Pressed = false; Invalidate(); base.OnKeyUp(e); }
    protected override void OnLostFocus(EventArgs e) { Pressed = false; Invalidate(); base.OnLostFocus(e); }
    protected void PaintSurface(Graphics g, Color fill, Color ink)
    {
        Control? ancestor = Parent;
        while (ancestor is not null && ancestor.BackColor.A != 255) ancestor = ancestor.Parent;
        Color parent = ancestor?.BackColor ?? SystemColors.Control;
        g.Clear(parent);
        if (fill.A == 0) fill = parent;
        Color surface = !Enabled ? FluentPaint.Blend(parent, Parent?.ForeColor ?? ink, 10) :
            FluentPaint.Blend(fill, ink, Pressed ? 18 : Hovered ? 9 : 0);
        var edge = Focused && ShowFocusCues ? (fill == Accent ? ink : Accent) : FluentPaint.Blend(surface, ink, 32);
        FluentPaint.Frame(this, g, edge, surface);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
        PaintSurface(e.Graphics, Primary ? Accent : BackColor, ForeColor);
        Color disabledText = Parent is Control owner ? FluentPaint.Blend(owner.BackColor, owner.ForeColor, 75) : SystemColors.GrayText;
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? ForeColor : disabledText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

public sealed class FluentTextBox : TextBox, IAccentControl
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;
    public FluentTextBox() => BorderStyle = BorderStyle.FixedSingle;
    [DllImport("user32.dll")] private static extern nint SendMessage(nint hwnd, uint msg, nint w, nint l);
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SetMargins(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); SetMargins(); }
    private void SetMargins()
    {
        int margin = LogicalToDeviceUnits(5);
        SendMessage(Handle, 0xD3, 3, margin | margin << 16); // EM_SETMARGINS
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg != 15 || !IsHandleCreated || Multiline || BorderStyle == BorderStyle.None || SystemInformation.HighContrast) return;
        using var g = Graphics.FromHwnd(Handle);
        using var pen = new Pen(FluentPaint.Edge(this, Accent), LogicalToDeviceUnits(Focused ? 2 : 1));
        g.DrawLine(pen, 0, ClientSize.Height - 1, ClientSize.Width, ClientSize.Height - 1);
    }
}
