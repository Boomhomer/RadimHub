using RadimHub.Controls;
using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

// Shell-only colors. Modules keep their own palette and ApplyTheme implementation.
public sealed record ShellPalette(Color Canvas, Color Chrome, Color Surface, Color Hover,
    Color Accent, Color AccentLight, Color Text, Color Muted, Color Border, Color Error)
{
    public bool IsDark => Canvas.GetBrightness() < .5f;
    public Color PrimaryText => IsDark ? Canvas : Color.White;
    private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));
    public static ShellPalette For(HubTheme theme)
    {
        bool dark = theme == HubTheme.Dark;
        var t = ControlTokens.For(dark);
        return new(t.Canvas, t.Panel, t.Raised, dark ? Hex(0x203A47) : Hex(0xE7F2F3),
            Hex(dark ? 0x21B7AA : 0x087F77), Hex(dark ? 0x70DDD0 : 0x096F68),
            t.Text, t.Muted, t.Border, t.Error);
    }
}
