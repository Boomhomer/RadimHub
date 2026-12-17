namespace RadimHub.Mastermind;

internal static class MapTemplates
{
    public static Map Plan() => Create("Plán projektu", Structure.Mind, MapTheme.Forest,
        ["Cíl", "Milníky", "Úkoly", "Rizika"]);

    public static Map Meeting() => Create("Porada", Structure.Tree, MapTheme.Blue,
        ["Program", "Rozhodnutí", "Další kroky"]);

    private static Map Create(string title, Structure layout, MapTheme theme, string[] topics)
    {
        var map = Map.New();
        map = map.Change([map.RootId], n => n with { Text = title });
        foreach (var topic in topics)
            map = map.Add(map.RootId, default, out var id).Change([id], n => n with { Text = topic });
        return theme.Apply(Geometry.Switch(map, layout));
    }
}
