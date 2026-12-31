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

internal enum StructureVariant
{
    Mind, Tree, Organization, Radial,
    Flowchart, ProcessRow, Timeline, Cycle,
    Network, Free,
    Swot, PriorityMatrix, Ishikawa
}

internal sealed record StructureOption(
    StructureVariant Variant,
    string Group,
    Structure Structure,
    string FullName,
    string CompactName,
    ProcessDirection Direction = ProcessDirection.TopDown);

internal static class StructureRules
{
    public static readonly Structure[] LegacySeven =
    [
        Structure.Mind,
        Structure.Tree,
        Structure.Organization,
        Structure.Timeline,
        Structure.Ishikawa,
        Structure.Radial,
        Structure.Free
    ];

    public static readonly Structure[] All =
    [
        Structure.Mind,
        Structure.Tree,
        Structure.Organization,
        Structure.Radial,
        Structure.Process,
        Structure.Timeline,
        Structure.Cycle,
        Structure.Network,
        Structure.Free,
        Structure.Matrix,
        Structure.Ishikawa
    ];

    public static readonly StructureOption[] GalleryOptions =
    [
        new(StructureVariant.Mind, "Mapy", Structure.Mind, "Myšlenková mapa", "Myšlenková"),
        new(StructureVariant.Tree, "Mapy", Structure.Tree, "Logický strom", "Strom"),
        new(StructureVariant.Organization, "Mapy", Structure.Organization, "Organizační diagram", "Org. diagram"),
        new(StructureVariant.Radial, "Mapy", Structure.Radial, "Radiální diagram", "Radiální"),

        new(StructureVariant.Flowchart, "Postup a čas", Structure.Process, "Vývojový diagram", "Vývojový", ProcessDirection.TopDown),
        new(StructureVariant.ProcessRow, "Postup a čas", Structure.Process, "Procesní řada", "Procesní řada", ProcessDirection.LeftRight),
        new(StructureVariant.Timeline, "Postup a čas", Structure.Timeline, "Časová osa (Timeline)", "Časová osa"),
        new(StructureVariant.Cycle, "Postup a čas", Structure.Cycle, "Cyklus", "Cyklus"),

        new(StructureVariant.Network, "Souvislosti", Structure.Network, "Síť", "Síť"),
        new(StructureVariant.Free, "Souvislosti", Structure.Free, "Volné rozložení", "Volné"),

        new(StructureVariant.Swot, "Rozbor", Structure.Matrix, "SWOT", "SWOT"),
        new(StructureVariant.PriorityMatrix, "Rozbor", Structure.Matrix, "Matice priorit", "Priority"),
        new(StructureVariant.Ishikawa, "Rozbor", Structure.Ishikawa, "Ishikawa (rybí kostra)", "Ishikawa")
    ];

    public static StructureVariant ActiveVariant(Map map) => map.Layout switch
    {
        Structure.Mind => StructureVariant.Mind,
        Structure.Tree => StructureVariant.Tree,
        Structure.Organization => StructureVariant.Organization,
        Structure.Radial => StructureVariant.Radial,
        Structure.Process => map.Direction == ProcessDirection.LeftRight ? StructureVariant.ProcessRow : StructureVariant.Flowchart,
        Structure.Timeline => StructureVariant.Timeline,
        Structure.Cycle => StructureVariant.Cycle,
        Structure.Network => StructureVariant.Network,
        Structure.Free => StructureVariant.Free,
        Structure.Matrix => map.AxisLabels is { Length: 4 } && map.AxisLabels.Any(a => !string.IsNullOrWhiteSpace(a))
            ? StructureVariant.PriorityMatrix
            : StructureVariant.Swot,
        Structure.Ishikawa => StructureVariant.Ishikawa,
        _ => StructureVariant.Mind
    };

    public static Map SwitchToVariant(Map map, StructureVariant variant)
    {
        bool brandNewEmpty = map.Nodes.Length == 1 && map.Nodes[0].Id == map.RootId;
        switch (variant)
        {
            case StructureVariant.Flowchart:
                return Geometry.Switch(map, Structure.Process) with { Direction = ProcessDirection.TopDown };
            case StructureVariant.ProcessRow:
                return Geometry.Switch(map, Structure.Process) with { Direction = ProcessDirection.LeftRight };
            case StructureVariant.Swot:
            {
                var switched = Geometry.Switch(map, Structure.Matrix);
                if (brandNewEmpty)
                {
                    switched = switched.Change([switched.RootId], n => n with { Text = n.Text == "Centrální téma" ? "SWOT analýza" : n.Text });
                    (string Name, int Fill)[] swot = [("Silné stránky", 0x16a34a), ("Slabé stránky", 0xdc2626), ("Příležitosti", 0x2563eb), ("Hrozby", 0xd97706)];
                    foreach (var (name, fill) in swot)
                    {
                        switched = switched.Add(switched.RootId, default, out var qid).Change([qid], n => n with
                        {
                            Text = name, InheritStyle = false,
                            Style = new Style { Fill = fill, Ink = 0xffffff, Line = fill, Border = fill, Weight = 0, Bold = true, Size = 15, Padding = 10, Align = Alignment.Left }
                        });
                    }
                    switched = switched with { AxisLabels = [] };
                }
                return switched;
            }
            case StructureVariant.PriorityMatrix:
            {
                var switched = Geometry.Switch(map, Structure.Matrix);
                if (brandNewEmpty)
                {
                    switched = switched.Change([switched.RootId], n => n with { Text = n.Text == "Centrální téma" ? "Matice priorit" : n.Text });
                    (string Name, int Fill)[] prio = [("Udělat hned", 0xdc2626), ("Naplánovat", 0x2563eb), ("Předat dál", 0xd97706), ("Vypustit", 0x64748b)];
                    foreach (var (name, fill) in prio)
                    {
                        switched = switched.Add(switched.RootId, default, out var qid).Change([qid], n => n with
                        {
                            Text = name, InheritStyle = false,
                            Style = new Style { Fill = fill, Ink = 0xffffff, Line = fill, Border = fill, Weight = 0, Bold = true, Size = 15, Padding = 10, Align = Alignment.Left }
                        });
                    }
                    switched = switched with { AxisLabels = ["Naléhavé", "Nenaléhavé", "Důležité", "Méně důležité"] };
                }
                else if (switched.AxisLabels.Length == 0)
                {
                    switched = switched with { AxisLabels = ["Naléhavé", "Nenaléhavé", "Důležité", "Méně důležité"] };
                }
                return switched;
            }
            default:
            {
                var opt = GalleryOptions.First(o => o.Variant == variant);
                return Geometry.Switch(map, opt.Structure);
            }
        }
    }

    public static string ShortNameFor(Map map) => ActiveVariant(map) switch
    {
        StructureVariant.Flowchart => "Vývojový",
        StructureVariant.ProcessRow => "Řada",
        StructureVariant.Swot => "SWOT",
        StructureVariant.PriorityMatrix => "Priority",
        _ => ShortName(map.Layout)
    };

    public static bool UsesManualPositions(Structure layout) =>
        layout is Structure.Free or Structure.Network;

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
        Structure.Process => "Vývojový diagram je celolistová struktura; rozložení jednotlivých větví nelze přepsat.",
        Structure.Matrix => "Matice 2×2 je celolistová struktura; rozložení jednotlivých větví nelze přepsat.",
        Structure.Cycle => "Cyklus je celolistová struktura; rozložení jednotlivých větví nelze přepsat.",
        Structure.Network => "Síť používá ruční pozice na celém listu; rozložení větví se neuplatňuje.",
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
        Structure.Process => compact ? "Vývojový" : "Vývojový diagram",
        Structure.Matrix => compact ? "Matice 2×2" : "Matice 2×2",
        Structure.Cycle => compact ? "Cyklus" : "Cyklus",
        Structure.Network => compact ? "Síť" : "Síť",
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
        Structure.Process => "Vývojový",
        Structure.Matrix => "Matice",
        Structure.Cycle => "Cyklus",
        Structure.Network => "Síť",
        _ => "Volné"
    };
}
