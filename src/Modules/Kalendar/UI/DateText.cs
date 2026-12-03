using System.Globalization;
using System.Text.RegularExpressions;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

/// <summary>Česká podoba dat v rozhraní a čtení data zadaného z klávesnice.</summary>
internal static partial class DateText
{
    public static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");

    public static string Short(DateOnly day) => $"{day.Day}. {day.Month}.";
    public static string Full(DateOnly day) => $"{day.Day}. {day.Month}. {day.Year}";

    public static string Range(DateOnly from, DateOnly to) =>
        from == to ? Full(from)
        : from.Year == to.Year ? $"{Short(from)} – {Full(to)}"
        : $"{Full(from)} – {Full(to)}";

    /// <summary>Krátký rozsah k poznámce v týdnu; rok jen při přechodu přes konec roku.</summary>
    public static string NoteRange(DateOnly from, DateOnly to) =>
        from.Year == to.Year ? $"{Short(from)} – {Short(to)}" : $"{Full(from)} – {Full(to)}";

    public static string DayName(DateOnly day)
    {
        string name = Czech.DateTimeFormat.GetDayName(day.DayOfWeek);
        return char.ToUpper(name[0], Czech) + name[1..];
    }

    public static string LongDate(DateOnly day) => $"{day.Day}. {Czech.DateTimeFormat.MonthGenitiveNames[day.Month - 1]} {day.Year}";

    public static string WeekTitle(IsoWeek week) => $"Týden {week.Week}";

    public static string WeekRange(IsoWeek week) => Range(week.Monday, week.Sunday);

    // Jen číslice 0–9: \d by propustilo i jiné Unicode číslice, které int.Parse nepřečte.
    [GeneratedRegex(@"^\s*([0-9]{1,2})\s*\.\s*([0-9]{1,2})\s*(?:\.\s*([0-9]{4})?)?\s*$")]
    private static partial Regex Pattern();

    /// <summary>
    /// Přečte „5. 12.“, „5.12“, „5. 12. 2026“ nebo „5.12.2026“. Bez roku se použije nejbližší
    /// výskyt od <paramref name="reference"/>, aby „do 3. 1.“ v prosinci znamenalo příští rok.
    /// </summary>
    public static bool TryParse(string? text, DateOnly reference, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        Match match = Pattern().Match(text);
        if (!match.Success) return false;
        int day = int.Parse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
        int month = int.Parse(match.Groups[2].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
        if (match.Groups[3].Success)
        {
            int year = int.Parse(match.Groups[3].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
            return Valid(year, month, day, out date);
        }
        if (!Valid(reference.Year, month, day, out date) && !Valid(reference.Year + 1, month, day, out date)) return false;
        if (date < reference && !Valid(reference.Year + 1, month, day, out date)) return false;
        return true;
    }

    [GeneratedRegex(@"^\+ ?([0-9]{1,4})$")]
    private static partial Regex Offset();

    /// <summary>Názvy dnů a jejich zkratky bez diakritiky a malými písmeny.</summary>
    private static readonly Dictionary<string, DayOfWeek> DayWords = new()
    {
        ["pondeli"] = DayOfWeek.Monday, ["po"] = DayOfWeek.Monday,
        ["utery"] = DayOfWeek.Tuesday, ["ut"] = DayOfWeek.Tuesday,
        ["streda"] = DayOfWeek.Wednesday, ["st"] = DayOfWeek.Wednesday,
        ["ctvrtek"] = DayOfWeek.Thursday, ["ct"] = DayOfWeek.Thursday,
        ["patek"] = DayOfWeek.Friday, ["pa"] = DayOfWeek.Friday,
        ["sobota"] = DayOfWeek.Saturday, ["so"] = DayOfWeek.Saturday,
        ["nedele"] = DayOfWeek.Sunday, ["ne"] = DayOfWeek.Sunday,
    };

    /// <summary>
    /// Přečte datum zadané slovem. „dnes“, „zítra“ a „pozítří“ mají přirozený význam vůči skutečnému
    /// dnešku <paramref name="today"/>. Název dne nebo zkratka (po–ne) je nejbližší takový den po
    /// výchozím bodu <paramref name="reference"/> (nikdy tentýž den) a „+N“ je výchozí bod + N dní.
    /// Velikost písmen ani diakritika nerozhodují.
    /// </summary>
    public static bool TryParseWord(string? text, DateOnly reference, DateOnly today, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string word = CalendarQueries.Fold(text);
        DateOnly start = reference;
        int days;
        if (word == "dnes") (start, days) = (today, 0);
        else if (word == "zitra") (start, days) = (today, 1);
        else if (word == "pozitri") (start, days) = (today, 2);
        else if (DayWords.TryGetValue(word, out DayOfWeek target)) days = ((int)target - (int)reference.DayOfWeek + 6) % 7 + 1;
        else if (Offset().Match(word) is { Success: true } offset &&
                 int.TryParse(offset.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int count)) days = count;
        else return false;
        if (days > DateOnly.MaxValue.DayNumber - start.DayNumber) return false;
        date = start.AddDays(days);
        return true;
    }

    private static bool Valid(int year, int month, int day, out DateOnly date)
    {
        date = default;
        if (year is < 1 or > 9999 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return false;
        date = new DateOnly(year, month, day);
        return true;
    }
}
