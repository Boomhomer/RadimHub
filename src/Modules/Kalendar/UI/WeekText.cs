using System.Text;
using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

/// <summary>
/// Týden jako prostý text do schránky (není export). První řádek „Týden 49 (30. 11. – 6. 12. 2026)“,
/// pak jen dny s poznámkou nebo svátkem: „Po 30. 11.: Volno – text; Jiné – text“. Svátek je
/// v závorce za datem, vícedenní poznámka má rozsah v závorce. Jmeniny ani mosty se nevkládají.
/// </summary>
internal static class WeekText
{
    private static readonly string[] Days = ["Po", "Út", "St", "Čt", "Pá", "So", "Ne"];

    public static string Build(IsoWeek week, CalendarDocument document)
    {
        var text = new StringBuilder();
        text.Append(DateText.WeekTitle(week)).Append(" (").Append(DateText.WeekRange(week)).Append(')');
        CalendarNote[] notes = document.Between(week.Monday, week.Sunday).ToArray();
        for (int i = 0; i < 7; i++)
        {
            DateOnly day = week.Monday.AddDays(i);
            string? holiday = CzechCalendar.HolidayName(day);
            string[] items = CalendarQueries.Order(notes.Where(n => n.Covers(day)), day).Select(Item).ToArray();
            if (holiday == null && items.Length == 0) continue;
            text.AppendLine().Append(Days[i]).Append(' ').Append(DateText.Short(day));
            if (holiday != null) text.Append(" (").Append(holiday).Append(')');
            if (items.Length > 0) text.Append(": ").AppendJoin("; ", items);
        }
        return text.ToString();
    }

    private static string Item(CalendarNote note) =>
        NoteRules.Label(note.Kind) + " – " + (note.Time is { } slot ? TimeText.FormatSlot(slot) + " " : note.AllDay ? "Celý den · " : "") + note.Text + (note.IsMultiDay ? " (" + DateText.NoteRange(note.From, note.To) + ")" : "");
}
