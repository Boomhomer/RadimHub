using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadimHub.Mastermind;

internal sealed record StyleOverride
{
    public Shape? Shape { get; init; }
    public int? Fill { get; init; }
    public int? Opacity { get; init; }
    public int? Border { get; init; }
    public int? Weight { get; init; }
    public Stroke? Stroke { get; init; }
    public string? Family { get; init; }
    public int? Size { get; init; }
    public int? Ink { get; init; }
    public bool? Bold { get; init; }
    public bool? Italic { get; init; }
    public Alignment? Align { get; init; }
    public bool? Wrap { get; init; }
    public int? Padding { get; init; }
    public Link? Link { get; init; }
    public int? Line { get; init; }
    public int? Thickness { get; init; }

    [JsonIgnore]
    public bool IsEmpty => Shape == null && Fill == null && Opacity == null && Border == null
        && Weight == null && Stroke == null && Family == null && Size == null && Ink == null
        && Bold == null && Italic == null && Align == null && Wrap == null && Padding == null
        && Link == null && Line == null && Thickness == null;

    [JsonIgnore]
    public bool Valid => (Shape is null || Enum.IsDefined(Shape.Value))
        && (Stroke is null || Enum.IsDefined(Stroke.Value))
        && (Align is null || Enum.IsDefined(Align.Value))
        && (Link is null || Enum.IsDefined(Link.Value))
        && (Family is null || (Family is { Length: > 0 and <= 128 } && !Family.Any(char.IsControl)))
        && (Size is null || Size.Value is >= 8 and <= 96)
        && (Padding is null || Padding.Value is >= 0 and <= 64)
        && (Weight is null || Weight.Value is >= 0 and <= 12)
        && (Thickness is null || Thickness.Value is >= 1 and <= 12)
        && (Opacity is null || Opacity.Value is >= 0 and <= 100)
        && (Fill is null || Fill.Value is >= 0 and <= 0xffffff)
        && (Border is null || Border.Value is >= 0 and <= 0xffffff)
        && (Ink is null || Ink.Value is >= 0 and <= 0xffffff)
        && (Line is null || Line.Value is >= 0 and <= 0xffffff);

    public StyleOverride Merge(StyleOverride? over)
    {
        if (over is null || over.IsEmpty) return this;
        return new StyleOverride
        {
            Shape = over.Shape ?? Shape,
            Fill = over.Fill ?? Fill,
            Opacity = over.Opacity ?? Opacity,
            Border = over.Border ?? Border,
            Weight = over.Weight ?? Weight,
            Stroke = over.Stroke ?? Stroke,
            Family = over.Family ?? Family,
            Size = over.Size ?? Size,
            Ink = over.Ink ?? Ink,
            Bold = over.Bold ?? Bold,
            Italic = over.Italic ?? Italic,
            Align = over.Align ?? Align,
            Wrap = over.Wrap ?? Wrap,
            Padding = over.Padding ?? Padding,
            Link = over.Link ?? Link,
            Line = over.Line ?? Line,
            Thickness = over.Thickness ?? Thickness
        };
    }

    public Style ApplyTo(Style baseStyle) => new()
    {
        Shape = Shape ?? baseStyle.Shape,
        Fill = Fill ?? baseStyle.Fill,
        Opacity = Opacity ?? baseStyle.Opacity,
        Border = Border ?? baseStyle.Border,
        Weight = Weight ?? baseStyle.Weight,
        Stroke = Stroke ?? baseStyle.Stroke,
        Family = Family ?? baseStyle.Family,
        Size = Size ?? baseStyle.Size,
        Ink = Ink ?? baseStyle.Ink,
        Bold = Bold ?? baseStyle.Bold,
        Italic = Italic ?? baseStyle.Italic,
        Align = Align ?? baseStyle.Align,
        Wrap = Wrap ?? baseStyle.Wrap,
        Padding = Padding ?? baseStyle.Padding,
        Link = Link ?? baseStyle.Link,
        Line = Line ?? baseStyle.Line,
        Thickness = Thickness ?? baseStyle.Thickness
    };

    public static StyleOverride Diff(Style baseStyle, Style target) => new()
    {
        Shape = target.Shape != baseStyle.Shape ? target.Shape : null,
        Fill = target.Fill != baseStyle.Fill ? target.Fill : null,
        Opacity = target.Opacity != baseStyle.Opacity ? target.Opacity : null,
        Border = target.Border != baseStyle.Border ? target.Border : null,
        Weight = target.Weight != baseStyle.Weight ? target.Weight : null,
        Stroke = target.Stroke != baseStyle.Stroke ? target.Stroke : null,
        Family = target.Family != baseStyle.Family ? target.Family : null,
        Size = target.Size != baseStyle.Size ? target.Size : null,
        Ink = target.Ink != baseStyle.Ink ? target.Ink : null,
        Bold = target.Bold != baseStyle.Bold ? target.Bold : null,
        Italic = target.Italic != baseStyle.Italic ? target.Italic : null,
        Align = target.Align != baseStyle.Align ? target.Align : null,
        Wrap = target.Wrap != baseStyle.Wrap ? target.Wrap : null,
        Padding = target.Padding != baseStyle.Padding ? target.Padding : null,
        Link = target.Link != baseStyle.Link ? target.Link : null,
        Line = target.Line != baseStyle.Line ? target.Line : null,
        Thickness = target.Thickness != baseStyle.Thickness ? target.Thickness : null
    };

    public static StyleOverride FromFullStyle(Style s) => new()
    {
        Shape = s.Shape, Fill = s.Fill, Opacity = s.Opacity, Border = s.Border,
        Weight = s.Weight, Stroke = s.Stroke, Family = s.Family, Size = s.Size,
        Ink = s.Ink, Bold = s.Bold, Italic = s.Italic, Align = s.Align,
        Wrap = s.Wrap, Padding = s.Padding, Link = s.Link, Line = s.Line,
        Thickness = s.Thickness
    };
}

internal sealed record BranchPalette(string Name, int[] Colors, bool ColorMainBranches = true, bool TintSubtopics = true)
{
    [JsonIgnore]
    public bool Valid => !string.IsNullOrWhiteSpace(Name) && Name.Length <= 80 && !Name.Any(char.IsControl)
        && Colors is { Length: >= 2 and <= 12 } && Colors.All(c => c is >= 0 and <= 0xffffff);

    public bool Equals(BranchPalette? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null) return false;
        return Name == other.Name && ColorMainBranches == other.ColorMainBranches
            && TintSubtopics == other.TintSubtopics
            && (Colors ?? []).SequenceEqual(other.Colors ?? []);
    }

    public override int GetHashCode() => HashCode.Combine(Name, ColorMainBranches, TintSubtopics, Colors?.Length ?? 0);

    public static BranchPalette Corporate { get; } = new("Kancelář", [0x1f2f46, 0x3e5c82, 0x4b6b8a, 0x2b4c7e, 0x5c768d, 0x334155]);
    public static BranchPalette WarmEarth { get; } = new("Teplá země", [0x5b3a22, 0x93643b, 0x8c4a27, 0x6b5344, 0xa47148, 0x7f4f24]);
    public static BranchPalette DeepOcean { get; } = new("Hluboký oceán", [0x1fa8a8, 0x5b5bf0, 0x0e7490, 0x4338ca, 0x0284c7, 0x0f766e]);
    public static BranchPalette PastelSpectrum { get; } = new("Pastelové spektrum", [0xe9a6b8, 0x9ccfc0, 0xf2c891, 0xb8b2e8, 0xa8d5e5, 0xf4b6a6]);
    public static BranchPalette Grayscale { get; } = new("Odstíny šedi", [0x111111, 0x4a4a4a, 0x6b7280, 0x374151, 0x52525b, 0x27272a]);
    public static BranchPalette Primary { get; } = new("Primární", [0x1d4e9e, 0x141414, 0xd3261f, 0x0f5c99, 0x3f3f46, 0xb91c1c], ColorMainBranches: true, TintSubtopics: false);
    public static BranchPalette Botanical { get; } = new("Botanická", [0x3d5229, 0x7c9150, 0x4d7c0f, 0x65a30d, 0x5f7161, 0x3f6212]);
    public static BranchPalette Arctic { get; } = new("Arktická", [0x2e4a4b, 0x5f8583, 0x476b6e, 0x3b6e75, 0x64888b, 0x2c5258]);

    public static readonly BranchPalette[] BuiltIn =
    [
        new("Klasická", [0x385ac9, 0x06796f, 0x8841aa, 0xb44b29, 0x286897, 0x3b7a57]),
        new("Oceán", [0x0369a1, 0x0f766e, 0x1d4ed8, 0x0284c7, 0x155e75, 0x3730a3]),
        new("Podzim", [0xb45309, 0x9a3412, 0x991b1b, 0x4d7c0f, 0xa16207, 0x7c2d12]),
        new("Pastel", [0x6366f1, 0x14b8a6, 0xf59e0b, 0xec4899, 0x8b5cf6, 0x0ea5e9]),
        new("Korporátní", [0x1e3a8a, 0x334155, 0x0f766e, 0x475569, 0x1d4ed8, 0x64748b]),
        new("Vysoký kontrast", [0x0050b3, 0xa8071a, 0x237804, 0xad6800, 0x531dab, 0x006d75]),
        Corporate,
        WarmEarth,
        DeepOcean,
        PastelSpectrum,
        Grayscale,
        Primary,
        Botanical,
        Arctic
    ];
}

internal enum PresetTarget { Node, Relation }

internal sealed record StylePreset(
    string Name,
    PresetTarget Target,
    StyleOverride? NodeStyle = null,
    int? RelationColor = null,
    int? RelationThickness = null,
    Stroke? RelationStroke = null,
    ArrowEnds? RelationArrows = null)
{
    [JsonIgnore]
    public bool Valid => !string.IsNullOrWhiteSpace(Name) && Name.Length <= 80 && !Name.Any(char.IsControl)
        && Enum.IsDefined(Target)
        && (Target == PresetTarget.Node
            ? NodeStyle is { Valid: true, IsEmpty: false }
            : (RelationColor is null || RelationColor.Value is >= 0 and <= 0xffffff)
              && (RelationThickness is null || RelationThickness.Value is >= 1 and <= 12)
              && (RelationStroke is null || Enum.IsDefined(RelationStroke.Value))
              && (RelationArrows is null || Enum.IsDefined(RelationArrows.Value)));

    public static readonly StylePreset[] BuiltInNodePresets =
    [
        new("Riziko", PresetTarget.Node, new StyleOverride { Fill = 0xfef2f2, Border = 0xdc2626, Weight = 2, Ink = 0x991b1b, Bold = true, Line = 0xdc2626 }),
        new("Rozhodnutí", PresetTarget.Node, new StyleOverride { Fill = 0xfffbeb, Border = 0xd97706, Weight = 2, Ink = 0x92400e, Bold = true, Shape = Shape.Capsule }),
        new("Milník", PresetTarget.Node, new StyleOverride { Fill = 0x1e3a8a, Border = 0x1e40af, Weight = 0, Ink = 0xffffff, Bold = true, Shape = Shape.Capsule, Padding = 14 }),
        new("Akce", PresetTarget.Node, new StyleOverride { Fill = 0xeff6ff, Border = 0x2563eb, Weight = 2, Ink = 0x1e40af, Bold = true }),
        new("Otázka", PresetTarget.Node, new StyleOverride { Fill = 0xf5f3ff, Border = 0x7c3aed, Weight = 2, Stroke = Stroke.Dashed, Ink = 0x5b21b6 }),
        new("Poznámka", PresetTarget.Node, new StyleOverride { Fill = 0xf8fafc, Border = 0x94a3b8, Weight = 1, Stroke = Stroke.Dashed, Ink = 0x475569, Italic = true }),
        new("Priorita", PresetTarget.Node, new StyleOverride { Fill = 0xfff7ed, Border = 0xea580c, Weight = 2, Ink = 0x9a3412, Bold = true }),
        new("Hotovo", PresetTarget.Node, new StyleOverride { Fill = 0xf0fdf4, Border = 0x16a34a, Weight = 2, Ink = 0x166534 })
    ];

    public static readonly StylePreset[] BuiltInRelationPresets =
    [
        new("Závislost", PresetTarget.Relation, RelationColor: 0x2563eb, RelationThickness: 2, RelationStroke: Stroke.Solid, RelationArrows: ArrowEnds.End),
        new("Konflikt", PresetTarget.Relation, RelationColor: 0xdc2626, RelationThickness: 2, RelationStroke: Stroke.Dashed, RelationArrows: ArrowEnds.Both),
        new("Souvislost", PresetTarget.Relation, RelationColor: 0x64748b, RelationThickness: 2, RelationStroke: Stroke.Dotted, RelationArrows: ArrowEnds.None)
    ];

    public Relation ApplyToRelation(Relation r) => r with
    {
        Color = RelationColor ?? r.Color,
        Thickness = RelationThickness ?? r.Thickness,
        Stroke = RelationStroke ?? r.Stroke,
        Arrows = RelationArrows ?? r.Arrows
    };
}

internal sealed record LevelStyleRule(int Depth, StyleOverride Style)
{
    [JsonIgnore]
    public bool Valid => Depth is >= 0 and <= 16 && Style is { Valid: true, IsEmpty: false };
}

internal sealed record SheetStyleRules(LevelStyleRule[] Levels, BranchPalette? Palette = null)
{
    internal const int MaxLevelRules = 16;

    [JsonIgnore]
    public bool Valid => Levels != null && Levels.Length <= MaxLevelRules
        && Levels.All(l => l is { Valid: true })
        && Levels.Select(l => l.Depth).Distinct().Count() == Levels.Length
        && (Palette is null || Palette.Valid);

    [JsonIgnore]
    public bool IsEmpty => (Levels == null || Levels.Length == 0) && Palette == null;

    public bool Equals(SheetStyleRules? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null) return false;
        return Equals(Palette, other.Palette) && (Levels ?? []).SequenceEqual(other.Levels ?? []);
    }

    public override int GetHashCode() => HashCode.Combine(Palette, Levels?.Length ?? 0);
}

internal static class StyleResolver
{
    public static Dictionary<Guid, Style> ResolveSheet(Sheet sheet)
    {
        var result = new Dictionary<Guid, Style>(sheet.Nodes.Length);
        var byId = sheet.Nodes.ToDictionary(n => n.Id);
        var theme = sheet.Theme ?? MapTheme.Blue;
        var levelMap = sheet.StyleRules?.Levels?.ToDictionary(l => l.Depth, l => l.Style);
        var palette = sheet.StyleRules?.Palette;

        // Assign main branch index (for children of RootId) ordered by Order
        var mainBranchOrder = sheet.Nodes
            .Where(n => n.ParentId == sheet.RootId)
            .OrderBy(n => n.Order)
            .Select((n, idx) => (n.Id, idx))
            .ToDictionary(x => x.Id, x => x.idx);

        var chain = new List<Node>(16);
        foreach (var node in sheet.Nodes)
        {
            // Legacy / explicit non-inheriting node keeps its concrete Node.Style (+ LocalStyle if any)
            if (!node.InheritStyle)
            {
                result[node.Id] = node.LocalStyle != null ? node.LocalStyle.ApplyTo(node.Style) : node.Style;
                continue;
            }

            chain.Clear();
            var cur = node;
            int guard = 0;
            while (cur != null && guard++ < 260)
            {
                chain.Add(cur);
                cur = cur.ParentId is Guid pid && byId.TryGetValue(pid, out var p) ? p : null;
            }
            // chain[0] = node, chain[^1] = root (or free-topic root)
            int depth = chain[^1].Id == sheet.RootId ? chain.Count - 1 : chain.Count;

            // 1. Theme base by depth (v Síti se kořen kreslí jako běžný uzel)
            Style resolved = sheet.Layout == Structure.Network
                ? theme.Topic
                : node.Id == sheet.RootId
                    ? theme.Root
                    : depth == 1
                        ? theme.Main
                        : theme.Topic;

            // 2. Palette rule for main branches & subtopics
            if (palette != null && palette.Colors.Length > 0 && chain[^1].Id == sheet.RootId && chain.Count >= 2)
            {
                var mainBranchNode = chain[^2];
                if (mainBranchOrder.TryGetValue(mainBranchNode.Id, out int branchIdx))
                {
                    int color = palette.Colors[branchIdx % palette.Colors.Length];
                    if (depth == 1 && palette.ColorMainBranches)
                    {
                        resolved = resolved with
                        {
                            Fill = color,
                            Line = color,
                            Ink = Renderer.IsDarkColor(color) ? 0xffffff : 0x111827
                        };
                    }
                    else if (depth >= 2 && palette.TintSubtopics)
                    {
                        resolved = resolved with { Line = color, Border = color };
                    }
                }
            }

            // 3. Level override rule
            if (levelMap != null && levelMap.TryGetValue(depth, out var levelOv))
                resolved = levelOv.ApplyTo(resolved);

            // 4. Inherited branch overrides (root -> nearest ancestor -> node's own BranchStyle if any)
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                if (chain[i].BranchStyle is { IsEmpty: false } bOv)
                    resolved = bOv.ApplyTo(resolved);
            }

            // 5. Local explicit override on the node itself
            if (node.LocalStyle is { IsEmpty: false } lOv)
                resolved = lOv.ApplyTo(resolved);

            result[node.Id] = resolved;
        }
        return result;
    }

    public static Dictionary<Guid, Style> ResolveInheritedBaseMap(Sheet sheet)
    {
        var result = new Dictionary<Guid, Style>(sheet.Nodes.Length);
        var byId = sheet.Nodes.ToDictionary(n => n.Id);
        var theme = sheet.Theme ?? MapTheme.Blue;
        var levelMap = sheet.StyleRules?.Levels?.ToDictionary(l => l.Depth, l => l.Style);
        var palette = sheet.StyleRules?.Palette;

        var mainBranchOrder = sheet.Nodes
            .Where(n => n.ParentId == sheet.RootId)
            .OrderBy(n => n.Order)
            .Select((n, idx) => (n.Id, idx))
            .ToDictionary(x => x.Id, x => x.idx);

        var chain = new List<Node>(16);
        foreach (var node in sheet.Nodes)
        {
            chain.Clear();
            var cur = node;
            int guard = 0;
            while (cur != null && guard++ < 260)
            {
                chain.Add(cur);
                cur = cur.ParentId is Guid pid && byId.TryGetValue(pid, out var p) ? p : null;
            }
            int depth = chain[^1].Id == sheet.RootId ? chain.Count - 1 : chain.Count;

            Style resolved = node.Id == sheet.RootId
                ? theme.Root
                : depth == 1
                    ? theme.Main
                    : theme.Topic;

            if (palette != null && palette.Colors.Length > 0 && chain[^1].Id == sheet.RootId && chain.Count >= 2)
            {
                var mainBranchNode = chain[^2];
                if (mainBranchOrder.TryGetValue(mainBranchNode.Id, out int branchIdx))
                {
                    int color = palette.Colors[branchIdx % palette.Colors.Length];
                    if (depth == 1 && palette.ColorMainBranches)
                    {
                        resolved = resolved with
                        {
                            Fill = color,
                            Line = color,
                            Ink = Renderer.IsDarkColor(color) ? 0xffffff : 0x111827
                        };
                    }
                    else if (depth >= 2 && palette.TintSubtopics)
                    {
                        resolved = resolved with { Line = color, Border = color };
                    }
                }
            }

            if (levelMap != null && levelMap.TryGetValue(depth, out var levelOv))
                resolved = levelOv.ApplyTo(resolved);

            for (int i = chain.Count - 1; i >= 0; i--)
            {
                if (chain[i].BranchStyle is { IsEmpty: false } bOv)
                    resolved = bOv.ApplyTo(resolved);
            }

            result[node.Id] = resolved;
        }
        return result;
    }

    /// <summary>
    /// Converts legacy non-inheriting nodes (v1-v5, InheritStyle == false) to InheritStyle = true
    /// while preserving all explicit visual differences from the current inherited base as LocalStyle.
    /// </summary>
    public static Node MigrateLegacyNodeToInherit(Node node, Style currentInheritedBase)
    {
        if (node.InheritStyle) return node;
        var effective = node.LocalStyle != null ? node.LocalStyle.ApplyTo(node.Style) : node.Style;
        var diff = StyleOverride.Diff(currentInheritedBase, effective);
        return node with
        {
            InheritStyle = true,
            LocalStyle = diff.IsEmpty ? null : diff
        };
    }

    public static Map MigrateLegacyNodes(Map map, IEnumerable<Guid>? subset = null)
    {
        var ids = subset?.ToHashSet();
        if (!map.Nodes.Any(n => !n.InheritStyle && (ids == null || ids.Contains(n.Id))))
            return map;
        var baseMap = ResolveInheritedBaseMap(map.Active);
        return map with
        {
            Nodes = map.Nodes.Select(n =>
                !n.InheritStyle && (ids == null || ids.Contains(n.Id)) && baseMap.TryGetValue(n.Id, out var b)
                    ? MigrateLegacyNodeToInherit(n, b)
                    : n).ToArray()
        };
    }

    public static Style ResolveNode(Sheet sheet, Guid nodeId)
    {
        var all = ResolveSheet(sheet);
        return all.TryGetValue(nodeId, out var style) ? style : new Style();
    }
}

internal sealed record StylePackage(
    int Version,
    NamedTheme[] Themes,
    BranchPalette[] Palettes,
    StylePreset[] Presets)
{
    internal const int CurrentVersion = 1;
    internal const int MaxBytes = 512 * 1024;
    internal const int MaxItemsPerKind = 64;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 10
    };

    public void Validate()
    {
        if (Version != CurrentVersion || Themes == null || Palettes == null || Presets == null)
            throw new InvalidDataException("Nepodporovaná verze nebo neplatná struktura balíčku stylů.");
        if (Themes.Length > MaxItemsPerKind || Palettes.Length > MaxItemsPerKind || Presets.Length > MaxItemsPerKind)
            throw new InvalidDataException("Balíček stylů překračuje povolený počet položek.");
        var tNames = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        if (Themes.Any(t => t?.Name is not { Length: > 0 and <= 80 } || t.Name.Any(char.IsControl) || !tNames.Add(t.Name) || t.Theme is not { Valid: true }))
            throw new InvalidDataException("Balíček obsahuje neplatný nebo duplicitní motiv.");
        var pNames = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        if (Palettes.Any(p => p is not { Valid: true } || !pNames.Add(p.Name)))
            throw new InvalidDataException("Balíček obsahuje neplatnou nebo duplicitní paletu.");
        var prNames = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        if (Presets.Any(p => p is not { Valid: true } || !prNames.Add(p.Name)))
            throw new InvalidDataException("Balíček obsahuje neplatný nebo duplicitní preset.");
    }

    public byte[] Serialize()
    {
        Validate();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this, Options);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Balíček stylů překračuje povolenou velikost.");
        return bytes;
    }

    public static StylePackage Deserialize(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0 || bytes.Length > MaxBytes)
            throw new InvalidDataException("Soubor balíčku stylů je prázdný nebo příliš velký.");
        var pkg = JsonSerializer.Deserialize<StylePackage>(bytes, Options)
            ?? throw new InvalidDataException("Balíček stylů je prázdný.");
        pkg.Validate();
        return pkg;
    }
}
