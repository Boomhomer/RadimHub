using RadimHub.Controls;
using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace RadimHub.Shell.UI;

// Button keeps native keyboard, mnemonic, UI Automation and default-action behavior.
public class HubButton : FluentButton
{
    private ShellPalette _palette = ShellPalette.For(Contracts.HubTheme.Dark);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ShellPalette Palette { get => _palette; set { _palette = value; Invalidate(); } }
    [DefaultValue(null)]
    public HubIcon? Icon { get; set; }
    protected float DpiScale => DeviceDpi / 96f;
    public HubButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.PushButton;
        Size = new(112, 36);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Accent = Palette.Accent;
        PaintSurface(g, Primary ? Palette.Accent : BackColor, Primary ? Palette.PrimaryText : Palette.Text);
        g.ScaleTransform(DpiScale, DpiScale);
        float w = Width / DpiScale, h = Height / DpiScale;
        Color text = Enabled ? Primary ? Palette.PrimaryText : Palette.Text : Palette.Muted;
        if (Icon is HubIcon icon) HubDrawing.Icon(g, icon, new(string.IsNullOrEmpty(Text) ? (w - 20) / 2 : 12, (h - 20) / 2, 20, 20), text);
        using var font = HubDrawing.Font(13, FontStyle.Bold);
        if (!string.IsNullOrEmpty(Text)) HubDrawing.Text(g, Text.Replace("&", ""), font, text,
            new(Icon is null ? 10 : 40, 0, w - (Icon is null ? 20 : 48), h), alignment: Icon is null ? StringAlignment.Center : StringAlignment.Near);
        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(Palette.AccentLight, 1.5f);
            using var focus = HubDrawing.Rounded(new(3, 3, w - 6, h - 6), 6); g.DrawPath(pen, focus);
        }
    }
}

public sealed class HubIconButton : HubButton
{
    public HubIconButton(HubIcon icon, string accessibleName)
    { Icon = icon; AccessibleName = accessibleName; AccessibleDescription = accessibleName; Size = new(36, 36); }
}
