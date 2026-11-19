using RadimHub.Controls;
using RadimHub.Contracts;

namespace Rozcestnik;

internal sealed record ModulePalette(bool IsDark)
{
    public static ModulePalette Light { get; } = new(false);
    public static ModulePalette Dark { get; } = new(true);
    public static ModulePalette For(HubTheme theme) => theme == HubTheme.Dark ? Dark : Light;
    private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));
    private ControlTokens Tokens => ControlTokens.For(IsDark);
    public Color Canvas => Tokens.Canvas;
    public Color Surface => Tokens.Panel;
    public Color SurfaceMuted => Tokens.Raised;
    public Color SurfaceHover => Hex(IsDark ? 0x28566A : 0xE7F2F3);
    public Color Border => Tokens.Border;
    public Color BorderStrong => Border;
    public Color CardShadow => Canvas;
    public Color CardShadowHover => Canvas;
    public Color Text => Tokens.Text;
    public Color TextMuted => Tokens.Muted;
    public Color TextSubtle => TextMuted;
    public Color Accent => Hex(IsDark ? 0x21B7AA : 0x087F77);
    public Color AccentHover => Hex(IsDark ? 0x70DDD0 : 0x096F68);
    public Color AccentPressed => Hex(IsDark ? 0x45CBBE : 0x076B64);
    public Color AccentSoft => Hex(IsDark ? 0x28566A : 0xE7F2F3);
    public Color AccentText => IsDark ? Canvas : Color.White;
    public Color AccentInk => AccentHover;
    public Color Danger => Tokens.Error;
    // The sidebar deliberately keeps a dark surface in both themes.
    public Color Sidebar => Hex(0x172A3B);
    public Color SidebarHover => Hex(0x243F53);
    public Color SidebarSelected => Hex(0x28566A);
    public Color SidebarText => Hex(0xF2F5F7);
    public Color SidebarMuted => Hex(0xACBDCB);
    public Color SidebarAccent => Hex(0x70DDD0);
}
