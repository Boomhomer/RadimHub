using System.Globalization;
using System.Text;

namespace RadimHub.Modules.Kalendar.Data;

/// <summary>Dotazy pro přehledy a hledání. Pracují nad neměnným dokumentem, bez úprav dat.</summary>
public static class CalendarQueries
{
    public const int UpcomingDays = 14;

    /// <summary>
    /// Záznamy dne v jediném společném pořadí (RH-077): nejdřív záznamy bez času podle pořadí zápisu
    /// (dosavadní chování), pak časované události podle začátku, konce a pořadí zápisu.
    /// </summary>
    public static IReadOnlyList<CalendarNote> Agenda(CalendarDocument document, DateOnly day) =>
        Order(document.On(day), day).ToArray();

    /// <summary>V rámci dne řadí podle výřezu. Bez dne zůstává řazení podle původního času.</summary>
    public static IOrderedEnumerable<CalendarNote> Order(IEnumerable<CalendarNote> notes, DateOnly? day = null) =>
        ThenByTime(notes.OrderBy(n => n.IsTimed), day);

    private static TimeSlot? VisibleTime(CalendarNote note, DateOnly? first) =>
        first is { } day && note.IsTimed && note.Covers(day) ? note.Slice(day) : note.Time;

    private static IOrderedEnumerable<CalendarNote> ThenByTime(IOrderedEnumerable<CalendarNote> notes, DateOnly? first) =>
        notes.ThenBy(n => VisibleTime(n, first)?.StartMinute ?? 0)
            .ThenBy(n => VisibleTime(n, first)?.EndMinute ?? 0).ThenBy(n => n.Sequence);

    /// <summary>
    /// Poznámky na 14 dní včetně dneška, i ty, které už probíhají. Každá poznámka jen jednou,
    /// seřazené podle prvního dne v období a v rámci dne jako <see cref="Agenda"/>.
    /// </summary>
    public static IReadOnlyList<CalendarNote> Upcoming(CalendarDocument document, DateOnly today, int days = UpcomingDays)
    {
        DateOnly last = today.AddDays(days - 1);
        return ThenByTime(document.Between(today, last)
            .OrderBy(n => n.From < today ? today : n.From).ThenBy(n => n.IsTimed), today)
            .ToArray();
    }

    /// <summary>Dny v rozsahu, na které připadá aspoň jedna poznámka (i vícedenní).</summary>
    public static HashSet<DateOnly> DaysWithNotes(CalendarDocument document, DateOnly first, DateOnly last)
    {
        var days = new HashSet<DateOnly>();
        foreach (CalendarNote note in document.Between(first, last))
        {
            DateOnly from = note.From < first ? first : note.From;
            DateOnly to = note.To > last ? last : note.To;
            for (DateOnly day = from; day <= to; day = day.AddDays(1)) days.Add(day);
        }
        return days;
    }

    /// <summary>Malá písmena bez diakritiky a se sjednocenými mezerami.</summary>
    public static string Fold(string text)
    {
        string decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        bool space = false;
        foreach (char c in decomposed)
        {
            UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark) continue;
            if (char.IsWhiteSpace(c)) { space = builder.Length > 0; continue; }
            if (space) { builder.Append(' '); space = false; }
            builder.Append(char.ToLowerInvariant(c));
        }
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Hledá v textu, druhu a podrobnostech všech poznámek bez ohledu na velikost písmen a diakritiku.
    /// Všechna slova dotazu se musí vyskytnout. Výsledky jsou seřazené podle začátku poznámky a v rámci dne
    /// jako <see cref="Agenda"/>. Podrobnosti jen rozšiřují prohledávaný text; bez nich se výsledky nemění.
    /// </summary>
    public static IReadOnlyList<CalendarNote> Search(CalendarDocument document, string query, DateOnly? from = null, DateOnly? until = null)
    {
        string[] terms = Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length == 0 && from == null && until == null) return [];
        if (from >= until) return [];
        IEnumerable<CalendarNote> found = document.Notes
            .Where(n => (from == null || n.To >= from) && (until == null || n.From < until))
            .Where(n =>
            {
                string haystack = Fold(n.Text) + " " + Fold(NoteRules.Label(n.Kind));
                if (n.Detail is { } detail) haystack += " " + Fold(detail);
                return terms.All(t => haystack.Contains(t, StringComparison.Ordinal));
            });
        return ThenByTime(found.OrderBy(n => from is { } day && n.From < day ? day : n.From).ThenBy(n => n.IsTimed), from).ToArray();
    }
}
