using SkiaSharp;

namespace RadimHub.Mastermind;

internal readonly record struct SubtreeMetrics(
    float Width,
    float Height,
    float RootCenterX,
    float RootCenterY,
    Structure EffectiveLayout,
    int Direction);

internal readonly record struct SpineGuide(
    SKPoint Start,
    SKPoint End,
    int Color,
    float Thickness,
    bool ArrowHead = false);

internal readonly record struct RingGuide(
    SKPoint Center,
    float Radius);

internal readonly record struct EdgeVisual(
    Guid ParentId,
    Guid ChildId,
    SKPoint From,
    SKPoint To,
    bool Vertical,
    float BusCoord,
    bool Straight = false,
    bool Hanging = false);

internal static class StructureRules
{
    public static readonly Structure[] All =
    [
        Structure.Mind,
        Structure.Tree,
        Structure.Organization,
        Structure.Timeline,
        Structure.Ishikawa,
        Structure.Radial,
        Structure.Free
    ];

    public static readonly Structure[] BranchSupported =
    [
        Structure.Mind,
        Structure.Tree,
        Structure.Organization
    ];

    public static bool SupportsBranchLayout(Structure sheetLayout) =>
        sheetLayout is Structure.Mind or Structure.Tree or Structure.Organization;

    public static bool IsValidBranchLayout(Structure layout) =>
        layout is Structure.Mind or Structure.Tree or Structure.Organization;

    public static Structure ResolveBranchLayout(Structure sheetLayout, Structure inherited, Structure? explicitLayout) =>
        SupportsBranchLayout(sheetLayout) && explicitLayout is { } chosen && IsValidBranchLayout(chosen)
            ? chosen
            : inherited;

    public static string UnsupportedBranchReason(Structure sheetLayout) => sheetLayout switch
    {
        Structure.Timeline => "Časová osa je celolistová struktura; rozložení jednotlivých větví nelze přepsat.",
        Structure.Ishikawa => "Rybí kostra (Ishikawa) je celolistová struktura; rozložení jednotlivých větví nelze přepsat.",
        Structure.Radial => "Radiální diagram je celolistová struktura; rozložení jednotlivých větví nelze přepsat.",
        Structure.Free => "Volné rozložení používá ruční pozice na celém listu; rozložení větví se neuplatňuje.",
        _ => "Pro tuto strukturu listu nelze nastavit odlišné rozložení větve."
    };

    public static string DisplayName(Structure s, bool compact = false) => s switch
    {
        Structure.Mind => compact ? "Myšlenková" : "Myšlenková mapa",
        Structure.Tree => compact ? "Strom" : "Logický strom",
        Structure.Organization => compact ? "Org. diagram" : "Organizační diagram",
        Structure.Timeline => compact ? "Časová osa" : "Časová osa (Timeline)",
        Structure.Ishikawa => compact ? "Ishikawa" : "Ishikawa (rybí kostra)",
        Structure.Radial => compact ? "Radiální" : "Radiální diagram",
        _ => compact ? "Volné" : "Volné rozložení"
    };

    public static string ShortName(Structure s) => s switch
    {
        Structure.Mind => "Mapa",
        Structure.Tree => "Strom",
        Structure.Organization => "Org. diagram",
        Structure.Timeline => "Časová osa",
        Structure.Ishikawa => "Ishikawa",
        Structure.Radial => "Radiální",
        _ => "Volné"
    };
}
