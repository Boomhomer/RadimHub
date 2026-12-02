namespace RadimHub.Controls;

/// <summary>One outlined control with separately focusable action and menu segments.</summary>
public sealed class FluentSplitButton : UserControl
{
    public FluentButton ActionButton { get; }
    public FluentButton MenuButton { get; }

    public FluentSplitButton(string action, string menu)
    {
        TabStop = false;
        ActionButton = new Segment(false) { Text = action, TabIndex = 0 };
        MenuButton = new Segment(true) { Text = "▾", AccessibleName = menu, TabIndex = 1 };
        Controls.AddRange([ActionButton, MenuButton]);
        Size = new(165, ControlTokens.Height);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (ActionButton is null || MenuButton is null) return;
        int menuWidth = Math.Min(Width, LogicalToDeviceUnits(35));
        ActionButton.SetBounds(0, 0, Width - menuWidth, Height);
        MenuButton.SetBounds(Width - menuWidth, 0, menuWidth, Height);
    }

    private sealed class Segment(bool menu) : FluentButton
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast || Parent is not FluentSplitButton owner)
            {
                base.OnPaint(e);
                return;
            }
            PaintSurface(e.Graphics, BackColor, ForeColor, new Rectangle(-Left, 0, owner.Width, Height));
            var colors = ControlTokens.On(owner.BackColor);
            if (menu)
            {
                using var divider = new Pen(colors.Border);
                int inset = LogicalToDeviceUnits(3);
                e.Graphics.DrawLine(divider, 0, inset, 0, Height - inset);
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? ForeColor : colors.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
