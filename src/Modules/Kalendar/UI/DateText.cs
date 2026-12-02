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

    [GeneratedRegex(@"^\s*(\d{1,2})\s*\.\s*(\d{1,2})\s*(?:\.\s*(\d{4})?)?\s*$")]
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
        int day = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        int month = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        if (match.Groups[3].Success)
        {
            int year = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
            return Valid(year, month, day, out date);
        }
        if (!Valid(reference.Year, month, day, out date) && !Valid(reference.Year + 1, month, day, out date)) return false;
        if (date < reference && !Valid(reference.Year + 1, month, day, out date)) return false;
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
