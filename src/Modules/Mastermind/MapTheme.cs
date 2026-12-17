namespace RadimHub.Mastermind;

internal sealed record MapTheme(int Background, Style Root, Style Main, Style Topic)
{
    public bool Valid => Background is >= 0 and <= 0xffffff
        && Root is { Valid: true } && Main is { Valid: true } && Topic is { Valid: true };

    public static MapTheme From(Map map)
    {
        var root = map.Nodes.Single(n => n.Id == map.RootId).Style;
        var main = map.Nodes.FirstOrDefault(n => n.ParentId == map.RootId)?.Style ?? map.Theme?.Main ?? Style.Main(0);
        var topic = map.Nodes.FirstOrDefault(n => n.Id != map.RootId && n.ParentId != map.RootId)?.Style
            ?? map.Theme?.Topic ?? new Style();
        return new(map.Background, root, main, topic);
    }

    public Map Apply(Map map) => map.Change(map.Nodes.Select(n => n.Id),
        n => n with { Style = n.Id == map.RootId ? Root : n.ParentId == map.RootId ? Main : Topic })
        with { Background = Background, Theme = this };

    public static MapTheme Forest { get; } = new(0xf0f6ee,
        Style.Main(0) with { Fill = 0x214732, Shape = Shape.Capsule, Size = 24 },
        Style.Main(0) with { Fill = 0x327351, Line = 0x327351, Shape = Shape.Capsule },
        new Style { Fill = 0xffffff, Ink = 0x214732, Border = 0x9dbcaa, Line = 0x327351 });

    public static MapTheme Night { get; } = new(0x171b2c,
        Style.Main(0) with { Fill = 0x4f428a, Shape = Shape.Rectangle, Size = 24 },
        Style.Main(0) with { Fill = 0x3c4773, Line = 0xa59ce2, Shape = Shape.Rectangle },
        new Style { Fill = 0x242c46, Ink = 0xe7eaff, Border = 0x65749b, Line = 0xa59ce2 });

    public static MapTheme Blue { get; } = From(Map.New());
}
