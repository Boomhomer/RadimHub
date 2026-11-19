namespace RadimHub.Controls;

/// <summary>Neutral surfaces and metrics from the RadimHub UI manual. The host supplies its accent.</summary>
public sealed record ControlTokens(Color Canvas, Color Panel, Color Raised, Color Border, Color Text, Color Muted, Color Error)
{
    public const int Height = 36;
    public const int PaddingX = 12;
    public const int CornerDiameter = 12;
    public const int FocusWidth = 2;
    private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));
    public static ControlTokens Dark { get; } = new(Hex(0x0B1220), Hex(0x111B2E), Hex(0x17243D),
        Hex(0x2A3B5C), Hex(0xF3F5FF), Hex(0xAFBBD3), Hex(0xEF4444));
    public static ControlTokens Light { get; } = new(Hex(0xF4F6FC), Color.White, Hex(0xECF0FA),
        Hex(0xBDC8DC), Hex(0x18243A), Hex(0x52617C), Hex(0xB42318));
    public static ControlTokens For(bool dark) => dark ? Dark : Light;
    internal static ControlTokens On(Color surface) => For(surface.GetBrightness() < .5f);
}
