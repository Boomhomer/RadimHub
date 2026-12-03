using RadimHub.Modules.Kalendar.Data;

/// <summary>Etapa K-A, blok 2: mosty (jednodenní pracovní den mezi nepracovními dny).</summary>
internal static partial class DataTests
{
    private static void RegisterBridges(Action<string, Action> run)
    {
        run("Bridges: exact list for 2024–2030 around Easter, May, July, autumn holidays and Christmas", BridgeList);
        run("Bridges: definition holds for every day, including the year boundary", BridgeDefinition);
    }

    private static void BridgeList()
    {
        // Spočítáno nezávisle (mimo implementaci) podle definice ze zadání a 13 dnů pracovního klidu.
        DateOnly[] expected =
        [
            new(2024, 12, 23), new(2024, 12, 27),                   // Štědrý den v úterý, 26. 12. ve čtvrtek
            new(2025, 5, 2), new(2025, 5, 9), new(2025, 10, 27),    // 1. 5. a 8. 5. ve čtvrtek, 28. 10. v úterý
            new(2026, 1, 2), new(2026, 11, 16),                     // Nový rok ve čtvrtek, 17. 11. v úterý
            new(2027, 9, 27), new(2027, 10, 29),                    // 28. 9. v úterý, 28. 10. ve čtvrtek
            new(2028, 7, 7), new(2028, 9, 29),                      // 5.–6. 7. středa a čtvrtek, 28. 9. ve čtvrtek
            new(2029, 4, 30), new(2029, 5, 7), new(2029, 12, 31),   // 1. 5. a 8. 5. v úterý, Nový rok 2030 v úterý
            new(2030, 12, 23), new(2030, 12, 27),
        ];
        DateOnly[] actual = Enumerable.Range(0, new DateOnly(2031, 1, 1).DayNumber - new DateOnly(2024, 1, 1).DayNumber)
            .Select(i => new DateOnly(2024, 1, 1).AddDays(i)).Where(CzechCalendar.IsBridge).ToArray();
        Assert.Equal(string.Join(", ", expected), string.Join(", ", actual));

        // Kolem Velikonoc mosty nevznikají: Velký pátek a pondělí sousedí s víkendem.
        foreach (int year in new[] { 2025, 2026, 2027, 2028 })
        {
            DateOnly easter = CzechCalendar.EasterSunday(year);
            for (int offset = -7; offset <= 7; offset++)
                Assert.True(!CzechCalendar.IsBridge(easter.AddDays(offset)), $"Easter {year} {offset:+0;-0}");
        }
        // 5. a 6. 7. 2027 (pondělí a úterý): dva svátky po sobě, pátek 2. 7. ani středa 7. 7. mostem nejsou.
        Assert.True(!CzechCalendar.IsBridge(new DateOnly(2027, 7, 2)) && !CzechCalendar.IsBridge(new DateOnly(2027, 7, 7)), "July 2027");
        // Vánoce 2026 (čtvrtek až sobota): středa 23. 12. ani 31. 12. mostem nejsou; svátek ani víkend most být nemůže.
        Assert.True(!CzechCalendar.IsBridge(new DateOnly(2026, 12, 23)) && !CzechCalendar.IsBridge(new DateOnly(2026, 12, 31)), "Christmas 2026");
        Assert.True(!CzechCalendar.IsBridge(new DateOnly(2026, 12, 25)) && !CzechCalendar.IsBridge(new DateOnly(2026, 12, 27)), "Holiday and weekend are not bridges");
    }

    private static void BridgeDefinition()
    {
        for (var day = new DateOnly(2024, 1, 1); day.Year < 2031; day = day.AddDays(1))
        {
            bool expected = day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && CzechCalendar.HolidayName(day) == null
                && !CzechCalendar.IsWorkingDay(day.AddDays(-1)) && !CzechCalendar.IsWorkingDay(day.AddDays(1));
            Assert.Equal(expected, CzechCalendar.IsBridge(day), day.ToString());
            if (CzechCalendar.IsBridge(day))
                Assert.True(CzechCalendar.IsWorkingDay(day) && !CzechCalendar.IsWeekend(day), $"{day} bridge must be a working day");
        }
        // Přelom roku: 2. 1. 2026 má vlevo Nový rok, 31. 12. 2029 vpravo Nový rok 2030.
        Assert.True(CzechCalendar.IsBridge(new DateOnly(2026, 1, 2)) && CzechCalendar.IsBridge(new DateOnly(2029, 12, 31)), "Year boundary");
        Assert.True(!CzechCalendar.IsBridge(DateOnly.MinValue) && !CzechCalendar.IsBridge(DateOnly.MaxValue), "Range ends");
    }
}
