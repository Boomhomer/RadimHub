namespace RadimHub.Mastermind;

internal sealed record MapTheme(int Background, Style Root, Style Main, Style Topic)
{
    public bool Valid => Background is >= 0 and <= 0xffffff
        && Root is { Valid: true } && Main is { Valid: true } && Topic is { Valid: true };

    public static MapTheme From(Map map)
    {
        var resolved = StyleResolver.ResolveSheet(map.Active);
        var root = resolved[map.RootId];
        var mainNode = map.Nodes.FirstOrDefault(n => n.ParentId == map.RootId);
        var main = mainNode != null ? resolved[mainNode.Id] : map.Theme?.Main ?? Style.Main(0);
        var topicNode = map.Nodes.FirstOrDefault(n => n.Id != map.RootId && n.ParentId != map.RootId);
        var topic = topicNode != null ? resolved[topicNode.Id] : map.Theme?.Topic ?? new Style();
        return new(map.Background, root, main, topic);
    }

    public Map Apply(Map map, bool preserveLocalOverrides = true)
    {
        var source = preserveLocalOverrides ? StyleResolver.MigrateLegacyNodes(map) : map;
        return source.Change(source.Nodes.Select(n => n.Id),
            n => n with
            {
                Style = n.Id == source.RootId ? Root : n.ParentId == source.RootId ? Main : Topic,
                InheritStyle = true,
                LocalStyle = preserveLocalOverrides ? n.LocalStyle : null
            })
            with { Background = Background, Theme = this };
    }

    public static MapTheme Blue { get; } = new(0xf6f8fc,
        Style.Main(0) with { Fill = 0x182e53, Size = 24, Padding = 21, Shape = Shape.Capsule },
        Style.Main(0),
        new Style());

    public static MapTheme Forest { get; } = new(0xf0f6ee,
        Style.Main(0) with { Fill = 0x214732, Shape = Shape.Capsule, Size = 24 },
        Style.Main(0) with { Fill = 0x327351, Line = 0x327351, Shape = Shape.Capsule },
        new Style { Fill = 0xffffff, Ink = 0x214732, Border = 0x9dbcaa, Line = 0x327351 });

    public static MapTheme Night { get; } = new(0x171b2c,
        Style.Main(0) with { Fill = 0x4f428a, Shape = Shape.Rectangle, Size = 24 },
        Style.Main(0) with { Fill = 0x3c4773, Line = 0xa59ce2, Shape = Shape.Rectangle },
        new Style { Fill = 0x242c46, Ink = 0xe7eaff, Border = 0x65749b, Line = 0xa59ce2 });

    public static MapTheme Slate { get; } = new(0xf1f5f9,
        Style.Main(0) with { Fill = 0x0f172a, Ink = 0xffffff, Shape = Shape.Rounded, Size = 24, Padding = 18 },
        Style.Main(0) with { Fill = 0x334155, Ink = 0xffffff, Line = 0x475569, Shape = Shape.Rounded },
        new Style { Fill = 0xffffff, Ink = 0x1e293b, Border = 0xcbd5e1, Line = 0x64748b });

    public static MapTheme Sand { get; } = new(0xfdf8f0,
        Style.Main(0) with { Fill = 0x7c2d12, Ink = 0xffffff, Shape = Shape.Capsule, Size = 24, Padding = 18 },
        Style.Main(0) with { Fill = 0xb45309, Ink = 0xffffff, Line = 0xb45309, Shape = Shape.Rounded },
        new Style { Fill = 0xfffbeb, Ink = 0x451a03, Border = 0xfcd34d, Line = 0xd97706 });

    public static MapTheme Nordic { get; } = new(0xf0f9ff,
        Style.Main(0) with { Fill = 0x0c4a6e, Ink = 0xffffff, Shape = Shape.Capsule, Size = 24, Padding = 18 },
        Style.Main(0) with { Fill = 0x0284c7, Ink = 0xffffff, Line = 0x0284c7, Shape = Shape.Capsule },
        new Style { Fill = 0xffffff, Ink = 0x0c4a6e, Border = 0xbae6fd, Line = 0x38bdf8 });

    public static MapTheme Rose { get; } = new(0xfff1f2,
        Style.Main(0) with { Fill = 0x881337, Ink = 0xffffff, Shape = Shape.Rounded, Size = 24, Padding = 18 },
        Style.Main(0) with { Fill = 0xbe123c, Ink = 0xffffff, Line = 0xbe123c, Shape = Shape.Rounded },
        new Style { Fill = 0xffffff, Ink = 0x4c0519, Border = 0xfecdd3, Line = 0xe11d48 });

    public static MapTheme Contrast { get; } = new(0xffffff,
        Style.Main(0) with { Fill = 0x000000, Ink = 0xffffff, Shape = Shape.Rectangle, Size = 24, Weight = 2, Border = 0x000000 },
        Style.Main(0) with { Fill = 0x1e3a8a, Ink = 0xffffff, Line = 0x000000, Shape = Shape.Rectangle, Weight = 2, Border = 0x000000 },
        new Style { Fill = 0xffffff, Ink = 0x000000, Border = 0x000000, Weight = 2, Line = 0x000000, Shape = Shape.Rectangle });

    public static readonly (string Name, MapTheme Theme)[] BuiltIn =
    [
        ("Modrý", Blue),
        ("Lesní", Forest),
        ("Noční", Night),
        ("Břidlice", Slate),
        ("Písek", Sand),
        ("Severský", Nordic),
        ("Vínový", Rose),
        ("Vysoký kontrast", Contrast)
    ];
}
