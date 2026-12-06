using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;

/// <summary>Etapa K-A, blok 3: týden jako prostý text do schránky. Všechna data jsou smyšlená.</summary>
internal static partial class DataTests
{
    private static void RegisterWeekText(Action<string, Action> run)
    {
        run("Week text: title, only days with notes or holidays, '; ' between notes, ranges in parentheses", WeekTextBasic);
        run("Week text: holidays without notes, no name days or bridges, empty week", WeekTextHolidays);
        run("Week text: week 53 across the year boundary", WeekTextYearBoundary);
    }

    private static string Lines(params string[] lines) => string.Join(Environment.NewLine, lines);

    private static void WeekTextBasic()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        Added(book, "Porada týmu Alfa", new DateOnly(2026, 11, 30));
        Added(book, "Práce z domu", new DateOnly(2026, 12, 1), kind: NoteKind.HomeOffice);
        Added(book, "Zubní lékař 14:30", new DateOnly(2026, 12, 2), kind: NoteKind.Lekar);
        Added(book, "Odevzdat smyšlený report", new DateOnly(2026, 12, 2));
        Added(book, "Dovolená", new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 8), NoteKind.Volno);
        Added(book, "Mimo týden", new DateOnly(2026, 12, 9));
        string expected = Lines(
            "Týden 49 (30. 11. – 6. 12. 2026)",
            "Po 30. 11.: Jiné – Porada týmu Alfa",
            "Út 1. 12.: Home office – Práce z domu",
            "St 2. 12.: Lékař – Zubní lékař 14:30; Jiné – Odevzdat smyšlený report",
            "Čt 3. 12.: Volno – Dovolená (3. 12. – 8. 12.)",
            "Pá 4. 12.: Volno – Dovolená (3. 12. – 8. 12.)",
            "So 5. 12.: Volno – Dovolená (3. 12. – 8. 12.)",
            "Ne 6. 12.: Volno – Dovolená (3. 12. – 8. 12.)");
        Assert.Equal(expected, WeekText.Build(new IsoWeek(2026, 49), book.Document));
        Assert.True(Environment.NewLine == "\r\n", "Windows line endings expected in the clipboard text");
    }

    private static void WeekTextHolidays()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        Added(book, "Vánoce u rodiny", new DateOnly(2026, 12, 24), kind: NoteKind.Volno);
        Added(book, "Smyšlený nákup", new DateOnly(2026, 12, 22));
        string expected = Lines(
            "Týden 52 (21. 12. – 27. 12. 2026)",
            "Út 22. 12.: Jiné – Smyšlený nákup",
            "Čt 24. 12. (Štědrý den): Volno – Vánoce u rodiny",
            "Pá 25. 12. (1. svátek vánoční)",
            "So 26. 12. (2. svátek vánoční)");
        string text = WeekText.Build(new IsoWeek(2026, 52), book.Document);
        Assert.Equal(expected, text);
        Assert.True(!text.Contains("Adam") && !text.Contains("Štěpán"), "Name days must not be copied");

        // Týden 47 s mostem 16. 11. a svátkem 17. 11.: most ani jmeniny se nevkládají.
        Assert.Equal(Lines("Týden 47 (16. 11. – 22. 11. 2026)", "Út 17. 11. (Den boje za svobodu a demokracii a Mezinárodní den studentstva)"),
            WeekText.Build(new IsoWeek(2026, 47), book.Document));
        // Týden bez poznámek a svátků: jen nadpis.
        Assert.Equal("Týden 50 (7. 12. – 13. 12. 2026)", WeekText.Build(new IsoWeek(2026, 50), book.Document));
    }

    private static void WeekTextYearBoundary()
    {
        using var temp = new TempFolder();
        var (book, _, _) = Open(temp);
        Added(book, "Hory", new DateOnly(2026, 12, 30), new DateOnly(2027, 1, 2), NoteKind.Volno);
        string expected = Lines(
            "Týden 53 (28. 12. 2026 – 3. 1. 2027)",
            "St 30. 12.: Volno – Hory (30. 12. 2026 – 2. 1. 2027)",
            "Čt 31. 12.: Volno – Hory (30. 12. 2026 – 2. 1. 2027)",
            "Pá 1. 1. (Nový rok, Den obnovy samostatného českého státu): Volno – Hory (30. 12. 2026 – 2. 1. 2027)",
            "So 2. 1.: Volno – Hory (30. 12. 2026 – 2. 1. 2027)");
        Assert.Equal(expected, WeekText.Build(new IsoWeek(2026, 53), book.Document));
    }
}
