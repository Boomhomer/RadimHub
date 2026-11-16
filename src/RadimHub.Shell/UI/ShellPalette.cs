using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

// Shell-only colors. Modules keep their own palette and ApplyTheme implementation.
public sealed record ShellPalette(Color Canvas, Color Chrome, Color Surface, Color Hover,
    Color Accent, Color AccentLight, Color Text, Color Muted, Color Border, Color Error)
{
    public bool IsDark => Canvas.GetBrightness() < .5f;
    public Color PrimaryText => IsDark ? Canvas : Color.White;
    private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));
    public static ShellPalette For(HubTheme theme) => theme == HubTheme.Dark
        ? new(Hex(0x101D2B), Hex(0x172A3B), Hex(0x203549), Hex(0x28566A),
            Hex(0x21B7AA), Hex(0x70DDD0), Hex(0xF2F5F7), Hex(0xACBDCB), Hex(0x304354), Hex(0xFFB4AB))
        : new(Hex(0xF4F7FA), Hex(0xFFFFFF), Hex(0xFFFFFF), Hex(0xE7F2F3),
            Hex(0x087F77), Hex(0x096F68), Hex(0x182D3E), Hex(0x526778), Hex(0xD9E2E9), Hex(0xB42318));
}
