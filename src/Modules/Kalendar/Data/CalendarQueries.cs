using System.Globalization;
using System.Text;

namespace RadimHub.Modules.Kalendar.Data;

/// <summary>Dotazy pro přehledy a hledání. Pracují nad neměnným dokumentem, bez úprav dat.</summary>
public static class CalendarQueries
{
    public const int UpcomingDays = 14;

    /// <summary>
    /// Poznámky na 14 dní včetně dneška, i ty, které už probíhají. Každá poznámka jen jednou,
    /// seřazené podle prvního dne v období a pak podle pořadí zápisu.
    /// </summary>
    public static IReadOnlyList<CalendarNote> Upcoming(CalendarDocument document, DateOnly today, int days = UpcomingDays)
    {
        DateOnly last = today.AddDays(days - 1);
        return document.Between(today, last)
            .OrderBy(n => n.From < today ? today : n.From)
            .ThenBy(n => n.Sequence)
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
    /// Hledá v textu a druhu všech poznámek bez ohledu na velikost písmen a diakritiku.
    /// Všechna slova dotazu se musí vyskytnout. Výsledky jsou seřazené podle začátku poznámky.
    /// </summary>
    public static IReadOnlyList<CalendarNote> Search(CalendarDocument document, string query)
    {
        string[] terms = Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length == 0) return [];
        return document.Notes
            .Where(n =>
            {
                string haystack = Fold(n.Text) + " " + Fold(NoteRules.Label(n.Kind));
                return terms.All(t => haystack.Contains(t, StringComparison.Ordinal));
            })
            .OrderBy(n => n.From).ThenBy(n => n.Sequence)
            .ToArray();
    }
}
