using RadimHub.Modules.Kalendar.Data;

/// <summary>Etapa K-A, blok 1: pevný seznam jmenin podle českého občanského kalendáře.</summary>
internal static partial class DataTests
{
    private static void RegisterNameDays(Action<string, Action> run)
    {
        run("Name days: every day of leap and common years resolves, 29. 2. only in leap years", NameDayCoverage);
        run("Name days: days without a name are exactly the documented ones", NameDayGaps);
        run("Name days: holidays with names, several names and joined text", NameDaySpecialDays);
        run("Name days: spot check of each month against the verified list", NameDaySpotCheck);
        run("Name days: names are clean, capitalised and not repeated", NameDayHygiene);
    }

    private static IEnumerable<DateOnly> YearDays(int year)
    {
        for (var d = new DateOnly(year, 1, 1); d.Year == year; d = d.AddDays(1)) yield return d;
    }

    private static void NameDayCoverage()
    {
        Assert.Equal(366, CzechNameDays.DaysInTable);
        foreach (int year in new[] { 2026, 2027, 2028, 2100 })
            foreach (DateOnly day in YearDays(year))
                Assert.True(CzechNameDays.Names(day) != null, $"{day} has no entry");
        // 29. 2. existuje jen v přestupném roce; v ostatních letech se Horymír nezobrazí jinde.
        Assert.Equal("Horymír", CzechNameDays.Text(new DateOnly(2028, 2, 29)));
        Assert.Equal("Lumír", CzechNameDays.Text(new DateOnly(2027, 2, 28)));
        Assert.Equal("Bedřich", CzechNameDays.Text(new DateOnly(2027, 3, 1)));
        Assert.Equal("Lumír", CzechNameDays.Text(new DateOnly(2028, 2, 28)));
        Assert.Equal("Bedřich", CzechNameDays.Text(new DateOnly(2028, 3, 1)));
        Assert.True(YearDays(2027).All(d => CzechNameDays.Text(d) != "Horymír"), "Horymír must not appear in a common year");
        // Pořadí dnů nezávisí na roce: stejný den v běžném i přestupném roce má stejná jména.
        foreach (DateOnly day in YearDays(2027))
            Assert.Equal(CzechNameDays.Text(day), CzechNameDays.Text(new DateOnly(2028, day.Month, day.Day)));
    }

    private static void NameDayGaps()
    {
        DateOnly[] expected =
        [
            new(2026, 1, 1),   // Nový rok, Den obnovy samostatného českého státu
            new(2026, 1, 6),   // Tři králové (není křestní jméno)
            new(2026, 5, 1),   // Svátek práce
            new(2026, 5, 8),   // Den vítězství
            new(2026, 7, 5),   // Den slovanských věrozvěstů Cyrila a Metoděje (kalendář uvádí jen svátek)
            new(2026, 7, 6),   // Den upálení mistra Jana Husa
            new(2026, 10, 28), // Den vzniku samostatného československého státu
            new(2026, 11, 2),  // Památka zesnulých
            new(2026, 12, 25), // 1. svátek vánoční
        ];
        DateOnly[] actual = YearDays(2026).Where(d => CzechNameDays.Names(d).Count == 0).ToArray();
        Assert.Equal(string.Join(", ", expected), string.Join(", ", actual));
        foreach (DateOnly day in expected) Assert.Equal<string?>(null, CzechNameDays.Text(day));
    }

    private static void NameDaySpecialDays()
    {
        // Státní svátky, které mají i jména.
        Assert.Equal("Václav", CzechNameDays.Text(new DateOnly(2026, 9, 28)));
        Assert.Equal("Mahulena", CzechNameDays.Text(new DateOnly(2026, 11, 17)));
        Assert.Equal("Adam a Eva", CzechNameDays.Text(new DateOnly(2026, 12, 24)));
        Assert.Equal("Štěpán", CzechNameDays.Text(new DateOnly(2026, 12, 26)));
        // Názvy svátků a památných dnů nejsou jména.
        Assert.Equal("Nela", CzechNameDays.Text(new DateOnly(2026, 2, 2)));
        Assert.Equal("Klaudie", CzechNameDays.Text(new DateOnly(2026, 5, 5)));
        // Více jmen v jednom dni: seznam i spojený text.
        Assert.True(CzechNameDays.Names(new DateOnly(2026, 3, 14)).SequenceEqual(["Rút", "Matylda"]), "14. 3.");
        Assert.Equal("Rút a Matylda", CzechNameDays.Text(new DateOnly(2026, 3, 14)));
        Assert.Equal("Petr a Pavel", CzechNameDays.Text(new DateOnly(2026, 6, 29)));
        Assert.Equal("Libuše a Amálie", CzechNameDays.Text(new DateOnly(2026, 7, 10)));
        Assert.Equal("Linda a Samuel", CzechNameDays.Text(new DateOnly(2026, 9, 1)));
        Assert.Equal("Olívie a Oliver", CzechNameDays.Text(new DateOnly(2026, 10, 2)));
        Assert.Equal("Štefan a Sára", CzechNameDays.Text(new DateOnly(2026, 10, 9)));
        Assert.Equal("Benjamín", CzechNameDays.Text(new DateOnly(2026, 12, 7)));
        Assert.Equal("A, B a C", CzechNameDays.Join(["A", "B", "C"]));
        Assert.Equal<string?>(null, CzechNameDays.Join([]));
        Assert.Equal("Silvestr", CzechNameDays.Text(new DateOnly(2026, 12, 31)));
    }

    private static void NameDaySpotCheck()
    {
        (int Month, int Day, string Text)[] cases =
        [
            (1, 2, "Karina"), (1, 23, "Zdeněk"), (2, 14, "Valentýn"), (3, 19, "Josef"), (3, 25, "Marián"),
            (4, 14, "Vincenc"), (4, 24, "Jiří"), (5, 24, "Jana"), (6, 24, "Jan"), (6, 26, "Adriana"),
            (7, 22, "Magdaléna"), (7, 26, "Anna"), (8, 25, "Radim"), (9, 12, "Marie"), (10, 4, "František"),
            (10, 7, "Justýna"), (10, 23, "Teodor"), (11, 4, "Karel"), (11, 11, "Martin"), (11, 22, "Cecílie"),
            (12, 2, "Blanka"), (12, 6, "Mikuláš"), (12, 14, "Lýdie"),
        ];
        foreach (var (month, day, text) in cases)
            Assert.Equal(text, CzechNameDays.Text(new DateOnly(2026, month, day)), $"{day}. {month}.");
    }

    private static void NameDayHygiene()
    {
        int total = 0;
        foreach (DateOnly day in YearDays(2028))
        {
            IReadOnlyList<string> names = CzechNameDays.Names(day);
            Assert.True(names.Count <= 2, $"{day}: more than two names");
            Assert.True(names.Distinct().Count() == names.Count, $"{day}: repeated name");
            foreach (string name in names)
            {
                total++;
                Assert.True(name.Length >= 2 && name == name.Trim() && char.IsUpper(name[0]), $"{day}: '{name}'");
                Assert.True(name.All(c => char.IsLetter(c) || c == '-'), $"{day}: '{name}' has invalid characters");
            }
        }
        Assert.True(total > 360, "Unexpectedly few names: " + total);
    }
}
