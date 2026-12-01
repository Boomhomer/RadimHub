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

    internal static Color Edge(Control c, Color accent)
    {
        var tokens = ControlTokens.On(c.BackColor);
        if (!c.Enabled) return Blend(tokens.Border, tokens.Muted, 24);
        if (c.Focused) return accent;
        return c.ClientRectangle.Contains(c.PointToClient(Control.MousePosition))
            ? Blend(tokens.Border, accent, 75) : Blend(tokens.Border, tokens.Muted, 32);
    }

    internal static void Frame(Control c, Graphics g, Color edge, Color? surface = null, bool pressed = false,
        bool flatFill = false, Rectangle? bounds = null)
    {
        if (c.Width < 8 || c.Height < 8) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int inset = c.LogicalToDeviceUnits(pressed ? 3 : 2);
        var box = Rectangle.Inflate(bounds ?? c.ClientRectangle, -inset, -inset);
        if (box.Width < 2 || box.Height < 2) return;
        int curve = Math.Min(c.LogicalToDeviceUnits(ControlTokens.CornerDiameter), Math.Min(box.Width, box.Height));
        var radius = new Size(curve, curve);
        if (surface is Color color)
        {
            using Brush fill = flatFill ? new SolidBrush(color) : new LinearGradientBrush(box,
                Blend(color, Color.White, c.Enabled ? 10 : 3), Blend(color, Color.Black, pressed ? 20 : 7), 90f);
            g.FillRoundedRectangle(fill, box, radius);
        }
        if (c.Focused && c.Enabled)
        {
            using var halo = new Pen(Color.FromArgb(72, edge), c.LogicalToDeviceUnits(4));
            g.DrawRoundedRectangle(halo, box, radius);
        }
        using var border = new Pen(edge, c.LogicalToDeviceUnits(c.Focused && c.Enabled ? ControlTokens.FocusWidth : 1));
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
        Size = new(112, ControlTokens.Height);
    }
    protected override void OnMouseEnter(EventArgs e) { Hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Pressed = e.Button == MouseButtons.Left; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) Pressed = false; Invalidate(); base.OnMouseCaptureChanged(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) Pressed = true; Invalidate(); base.OnKeyDown(e); }
    protected override void OnKeyUp(KeyEventArgs e) { Pressed = false; Invalidate(); base.OnKeyUp(e); }
    protected override void OnLostFocus(EventArgs e) { Pressed = false; Invalidate(); base.OnLostFocus(e); }
    protected void PaintSurface(Graphics g, Color fill, Color ink, Rectangle? bounds = null)
    {
        Control? ancestor = Parent;
        while (ancestor is not null && ancestor.BackColor.A != 255) ancestor = ancestor.Parent;
        Color parent = ancestor?.BackColor ?? SystemColors.Control;
        g.Clear(parent);
        if (fill.A == 0) fill = parent;
        Color surface = !Enabled ? FluentPaint.Blend(parent, Parent?.ForeColor ?? ink, 10) :
            Pressed ? FluentPaint.Blend(fill, Color.Black, 22) : FluentPaint.Blend(fill, Accent, Hovered ? 18 : 0);
        var edge = Focused && ShowFocusCues ? (fill == Accent ? ink : Accent) : Hovered && Enabled ? Accent : FluentPaint.Blend(ControlTokens.On(parent).Border, ink, 20);
        FluentPaint.Frame(this, g, edge, surface, Pressed && Enabled, bounds: bounds);
        if (Pressed && Enabled) g.TranslateTransform(0, LogicalToDeviceUnits(1));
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
