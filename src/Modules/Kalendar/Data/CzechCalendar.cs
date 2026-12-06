using System.Globalization;

namespace RadimHub.Modules.Kalendar.Data;

public readonly record struct IsoWeek(int Year, int Week)
{
    public DateOnly Monday => DateOnly.FromDateTime(ISOWeek.ToDateTime(Year, Week, DayOfWeek.Monday));
    public DateOnly Sunday => Monday.AddDays(6);
    public IEnumerable<DateOnly> Days => Enumerable.Range(0, 7).Select(Monday.AddDays);

    public static IsoWeek Of(DateOnly day)
    {
        DateTime date = day.ToDateTime(TimeOnly.MinValue);
        return new(ISOWeek.GetYear(date), ISOWeek.GetWeekOfYear(date));
    }

    public IsoWeek Next => Of(Monday.AddDays(7));
    public IsoWeek Previous => Of(Monday.AddDays(-7));
    public static int WeeksInYear(int year) => ISOWeek.GetWeeksInYear(year);
    // Výchozí ToString recordu by vypisoval i Next/Previous a zacyklil se.
    public override string ToString() => $"{Year}-W{Week:00}";
}

/// <summary>Týdny podle ISO 8601 a 13 dnů pracovního klidu v ČR, počítané bez internetu.</summary>
public static class CzechCalendar
{
    /// <summary>Velikonoční neděle (gregoriánský kalendář, anonymní algoritmus Meeus/Jones/Butcher).</summary>
    public static DateOnly EasterSunday(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100, d = b / 4, e = b % 4;
        int f = (b + 8) / 25, g = (b - f + 1) / 3, h = (19 * a + b - d - g + 15) % 30;
        int i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7;
        int m = (a + 11 * h + 22 * l) / 451;
        int month = (h + l - 7 * m + 114) / 31, day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, day);
    }

    /// <summary>Všech 13 dnů pracovního klidu v roce, seřazených podle data.</summary>
    public static IReadOnlyList<(DateOnly Date, string Name)> Holidays(int year)
    {
        DateOnly easter = EasterSunday(year);
        return
        [
            (new(year, 1, 1), "Nový rok, Den obnovy samostatného českého státu"),
            (easter.AddDays(-2), "Velký pátek"),
            (easter.AddDays(1), "Velikonoční pondělí"),
            (new(year, 5, 1), "Svátek práce"),
            (new(year, 5, 8), "Den vítězství"),
            (new(year, 7, 5), "Den slovanských věrozvěstů Cyrila a Metoděje"),
            (new(year, 7, 6), "Den upálení mistra Jana Husa"),
            (new(year, 9, 28), "Den české státnosti"),
            (new(year, 10, 28), "Den vzniku samostatného československého státu"),
            (new(year, 11, 17), "Den boje za svobodu a demokracii a Mezinárodní den studentstva"),
            (new(year, 12, 24), "Štědrý den"),
            (new(year, 12, 25), "1. svátek vánoční"),
            (new(year, 12, 26), "2. svátek vánoční"),
        ];
    }

    public static string? HolidayName(DateOnly day)
    {
        foreach (var (date, name) in Holidays(day.Year)) if (date == day) return name;
        return null;
    }

    public static bool IsWeekend(DateOnly day) => day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    /// <summary>Pracovní den: pondělí až pátek, který není dnem pracovního klidu.</summary>
    public static bool IsWorkingDay(DateOnly day) => !IsWeekend(day) && HolidayName(day) == null;

    /// <summary>
    /// Most: pracovní den, který má z obou stran nepracovní den (víkend nebo svátek).
    /// Jen jednodenní mosty; svátky sousedního roku se počítají (například 2. 1. nebo 31. 12.).
    /// </summary>
    public static bool IsBridge(DateOnly day) =>
        day > DateOnly.MinValue && day < DateOnly.MaxValue &&
        IsWorkingDay(day) && !IsWorkingDay(day.AddDays(-1)) && !IsWorkingDay(day.AddDays(1));
}
