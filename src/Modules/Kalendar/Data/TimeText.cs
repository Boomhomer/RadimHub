namespace RadimHub.Modules.Kalendar.Data;

/// <summary>Změna času v daném dni na hodinách: <see cref="AtMinute"/> se ručičky přesunou na <see cref="ToMinute"/>.</summary>
public sealed record ClockChange(int AtMinute, int ToMinute)
{
    public bool Forward => ToMinute > AtMinute;
}

/// <summary>
/// Čtení, formátování a výpočty času a délky událostí (RH-077). Čistě funkční, bez UI a bez zaokrouhlování:
/// neplatný vstup se odmítne, nikdy tiše nezkrátí ani neposune. Přijímá jen číslice 0–9 (pravidlo K-A).
/// <list type="bullet">
/// <item>Čas: <c>9</c>, <c>09</c>, <c>9:30</c>, <c>09:30</c>, <c>9.30</c>, <c>930</c>, <c>0930</c>.</item>
/// <item>Konec dne: v poli konce <c>24:00</c>; <c>0:00</c> v poli konce při nenulovém začátku je také konec dne.
/// 00:00–00:00 je nejednoznačné a odmítá se; celý den je 00:00–24:00.</item>
/// <item>Délka: <c>90</c>, <c>90 min</c>, <c>1:30</c>, <c>1 h</c>, <c>1,5 h</c>, <c>1 h 30 min</c> (jen celé minuty).</item>
/// </list>
/// Časy jsou nominální údaje na hodinách v místním čase; délka je rozdíl údajů na hodinách.
/// </summary>
public static class TimeText
{
    public static string? Warning(DateOnly day, TimeSlot slot, TimeZoneInfo zone)
    {
        string? Check(int minutes)
        {
            if (day.DayNumber + minutes / Day > DateOnly.MaxValue.DayNumber) return null;
            var civil = day.ToDateTime(TimeOnly.MinValue).AddMinutes(minutes);
            return zone.IsInvalidTime(civil) ? "Neexistující místní čas" :
                zone.IsAmbiguousTime(civil) ? "Dvojznačný místní čas" : null;
        }
        return Check(slot.StartMinute) ?? Check(slot.EndMinute);
    }

    public static bool Range(DateOnly from, DateOnly to, int start, int end, out TimeSlot slot)
    {
        slot = default;
        if (start is < 0 or >= Day || end is < 0 or > Day || to < from) return false;
        long duration = ((long)to.DayNumber - from.DayNumber) * Day + end - start;
        if (to == from && end == 0 && start > 0) duration += Day;
        if (duration <= 0 || duration > CalendarNote.MaxDays * Day - start) return false;
        slot = new(start, (int)duration);
        return true;
    }

    public const int DefaultDuration = 60;
    public static readonly IReadOnlyList<int> QuickDurations = [15, 30, 60, 90, 120];
    private const int Day = TimeSlot.MinutesPerDay;

    public const string AmbiguousDay = "Interval 00:00–00:00 je nejednoznačný. Pro celý den zadejte 00:00–24:00.";
    public const string EndBeforeStart = "Konec události musí být po začátku. Pro přesah nastavte další datum.";

    /// <summary>Formát začátku 00:00–23:59.</summary>
    public static string Format(int minute) => CalendarDocument.FormatMinute(minute);

    /// <summary>Čas konce modulo den, kladné násobky 1 440 jsou „24:00“.</summary>
    public static string FormatEnd(int minute) => minute > 0 && minute % Day == 0 ? "24:00" : Format(minute % Day);

    public static string FormatSlot(TimeSlot slot) => Format(slot.StartMinute) + "–" + FormatEnd(slot.EndMinute);

    /// <summary>Délka česky: „45 min“, „1 h“, „1 h 30 min“.</summary>
    public static string FormatDuration(int minutes) =>
        minutes < 60 ? minutes + " min" : minutes % 60 == 0 ? minutes / 60 + " h" : minutes / 60 + " h " + minutes % 60 + " min";

    /// <summary>Čas začátku: minuta 0–1439. 24:00 jako začátek neplatí.</summary>
    public static bool TryParseStart(string? text, out int minute) =>
        TryParseClock(text, out minute) && minute < Day;

    /// <summary>
    /// Čas konce jako zadaný údaj: 0–1440. Hodnota 0 („0:00“) se jako konec dne vyhodnotí až s konkrétním
    /// začátkem v <see cref="TryInterval"/>.
    /// </summary>
    public static bool TryParseEnd(string? text, out int minute) => TryParseClock(text, out minute);

    private static bool TryParseClock(string? text, out int minute)
    {
        minute = 0;
        string value = (text ?? "").Trim();
        int hours, minutes;
        int separator = value.IndexOfAny([':', '.']);
        if (separator >= 0)
        {
            string h = value[..separator], m = value[(separator + 1)..];
            if (h.Length is < 1 or > 4 || m.Length != 2 || !Digits(h) || !Digits(m)) return false;
            hours = int.Parse(h, System.Globalization.CultureInfo.InvariantCulture);
            minutes = int.Parse(m, System.Globalization.CultureInfo.InvariantCulture);
        }
        else
        {
            if (value.Length is < 1 or > 6 || !Digits(value)) return false;
            int number = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
            (hours, minutes) = value.Length <= 2 ? (number, 0) : (number / 100, number % 100);
        }
        if (minutes > 59 || hours > 24 || (hours == 24 && minutes != 0)) return false;
        minute = hours * 60 + minutes;
        return true;
    }

    /// <summary>Délka v celých minutách do zadaného limitu (výchozí jeden den, editor až 366 dní). Nulu, záporné, necelé a extrémní hodnoty odmítne.</summary>
    public static bool TryParseDuration(string? text, out int minutes, int limit = Day)
    {
        minutes = 0;
        string value = (text ?? "").Trim().ToLowerInvariant();
        long total;
        if (value.EndsWith("min", StringComparison.Ordinal) && value[..^3].Contains('h'))
        {
            // CAL-R08: kombinovaný tvar z FormatDuration, „1 h 30 min“ (i bez mezer). Hodiny podle limitu, minuty 1–59.
            string[] parts = value[..^3].Split('h');
            string h = parts[0].Trim(), m = parts.Length == 2 ? parts[1].Trim() : "";
            if (parts.Length != 2 || h.Length is < 1 or > 4 || m.Length is < 1 or > 2 || !Digits(h) || !Digits(m)) return false;
            int hours = int.Parse(h, System.Globalization.CultureInfo.InvariantCulture), rest = int.Parse(m, System.Globalization.CultureInfo.InvariantCulture);
            if (hours < 1 || rest is < 1 or > 59) return false;
            total = hours * 60L + rest;
        }
        else if (value.EndsWith("min", StringComparison.Ordinal))
        {
            string number = value[..^3].TrimEnd();
            if (number.Length is < 1 or > 6 || !Digits(number)) return false;
            total = long.Parse(number, System.Globalization.CultureInfo.InvariantCulture);
        }
        else if (value.EndsWith('h'))
        {
            string number = value[..^1].TrimEnd();
            int comma = number.IndexOfAny([',', '.']);
            string whole = comma < 0 ? number : number[..comma], fraction = comma < 0 ? "" : number[(comma + 1)..];
            if (whole.Length is < 1 or > 4 || !Digits(whole) || fraction.Length > 2 || (comma >= 0 && (fraction.Length == 0 || !Digits(fraction))))
                return false;
            // Desetinná část hodin musí dát celé minuty (1,5 h = 90; 1,25 h = 75), jinak se odmítne.
            long hundredths = long.Parse(whole, System.Globalization.CultureInfo.InvariantCulture) * 100 +
                (fraction.Length == 0 ? 0 : long.Parse(fraction.PadRight(2, '0'), System.Globalization.CultureInfo.InvariantCulture));
            if (hundredths * 60 % 100 != 0) return false;
            total = hundredths * 60 / 100;
        }
        else if (value.Contains(':'))
        {
            string[] parts = value.Split(':');
            if (parts.Length != 2 || parts[0].Length is < 1 or > 2 || parts[1].Length != 2 || !Digits(parts[0]) || !Digits(parts[1])) return false;
            int m = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            if (m > 59) return false;
            total = int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture) * 60L + m;
        }
        else
        {
            if (value.Length is < 1 or > 6 || !Digits(value)) return false;
            total = long.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        }
        if (total < 1 || total > limit) return false;
        minutes = (int)total;
        return true;
    }

    /// <summary>
    /// Interval ze začátku a zadaného konce. „0:00“ v konci při nenulovém začátku znamená 24:00;
    /// 00:00–00:00 je nejednoznačné. Konec před začátkem nebo rovný začátku je chyba (bez přesahu přes půlnoc).
    /// </summary>
    public static bool TryInterval(int start, int end, out TimeSlot slot, out string? error)
    {
        slot = default;
        error = null;
        if (start is < 0 or >= Day) { error = TimeSlot.Problem(start, 1); return false; }
        if (end is < 0 or > Day) { error = "Konec události musí být mezi 00:00 a 24:00."; return false; }
        if (end == 0)
        {
            if (start == 0) { error = AmbiguousDay; return false; }
            end = Day;
        }
        if (end <= start) { error = EndBeforeStart; return false; }
        slot = new TimeSlot(start, end - start);
        return true;
    }

    /// <summary>Událost s výchozí délkou (60 min). Přesah se nezkracuje.</summary>
    public static bool TryDefault(int start, out TimeSlot slot, out string? error) => TryDuration(start, DefaultDuration, out slot, out error);

    /// <summary>Změna začátku zachová délku a posune konec; včetně přesahu do dalšího dne.</summary>
    public static bool TryWithStart(TimeSlot current, int start, out TimeSlot slot, out string? error) =>
        TryDuration(start, current.DurationMinutes, out slot, out error);

    /// <summary>Změna konce přepočte délku.</summary>
    public static bool TryWithEnd(TimeSlot current, int end, out TimeSlot slot, out string? error) =>
        TryInterval(current.StartMinute, end, out slot, out error);

    /// <summary>Změna délky přepočte konec.</summary>
    public static bool TryWithDuration(TimeSlot current, int duration, out TimeSlot slot, out string? error) =>
        TryDuration(current.StartMinute, duration, out slot, out error);

    private static bool TryDuration(int start, int duration, out TimeSlot slot, out string? error)
    {
        error = TimeSlot.Problem(start, duration);
        slot = error is null ? new TimeSlot(start, duration) : default;
        return error is null;
    }

    /// <summary>
    /// Změna letního/zimního času v daném dni podle pásma (pro záhlaví dne), nebo null. Časová osa zůstává
    /// nominální (24 stejných hodin); uložené časy se nemění.
    /// </summary>
    public static ClockChange? ClockChangeOn(TimeZoneInfo zone, DateOnly day)
    {
        DateTime midnight = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        if (zone.GetUtcOffset(midnight) == zone.GetUtcOffset(midnight.AddMinutes(Day - 1)) &&
            !zone.IsInvalidTime(midnight.AddMinutes(Day - 1)) && !zone.IsAmbiguousTime(midnight.AddMinutes(Day - 1)))
        {
            // Rychlá cesta: stejný posun na začátku i konci dne obvykle znamená den bez změny.
            bool any = false;
            for (int m = 0; m < Day && !any; m += 30) any = zone.IsInvalidTime(midnight.AddMinutes(m)) || zone.IsAmbiguousTime(midnight.AddMinutes(m));
            if (!any) return null;
        }
        for (int m = 0; m < Day; m++)
        {
            DateTime local = midnight.AddMinutes(m);
            if (zone.IsInvalidTime(local))
            {
                int end = m;
                while (end < Day && zone.IsInvalidTime(midnight.AddMinutes(end))) end++;
                return new ClockChange(m, end);
            }
            if (zone.IsAmbiguousTime(local))
            {
                int end = m;
                while (end < Day && zone.IsAmbiguousTime(midnight.AddMinutes(end))) end++;
                return new ClockChange(end, m);
            }
        }
        return null;
    }

    private static bool Digits(string text) => text.Length > 0 && text.All(char.IsAsciiDigit);
}
