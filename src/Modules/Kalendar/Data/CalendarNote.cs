namespace RadimHub.Modules.Kalendar.Data;

/// <summary>Druh poznámky. Pořadí odpovídá schválené legendě.</summary>
public enum NoteKind { Volno, HomeOffice, Lekar, Jine }

/// <summary>
/// Čas události v rámci jednoho dne (RH-077): nominální údaj na hodinách v místním čase, nikoli okamžik.
/// Nepřevádí se do UTC ani při změně časového pásma. Autoritativní jsou začátek a délka v minutách,
/// konec se jen odvozuje. Platnost hodnot ověřuje <see cref="Problem(int, int)"/>; konec počítejte až po ní.
/// </summary>
public readonly record struct TimeSlot(int StartMinute, int DurationMinutes)
{
    public const int MinutesPerDay = 1440;

    /// <summary>Konec v minutách dne; 1 440 znamená 24:00. Platný jen pro ověřený čas.</summary>
    public int EndMinute => StartMinute + DurationMinutes;

    /// <summary>
    /// Vrátí důvod neplatnosti nebo null. Nejdřív ověří jednotlivé hodnoty a jejich meze, teprve potom
    /// porovná délku se zbytkem dne; součet se nepočítá, takže extrémní hodnoty nepřetečou.
    /// </summary>
    public static string? Problem(int startMinute, int durationMinutes)
    {
        if (startMinute is < 0 or >= MinutesPerDay) return "Začátek události musí být mezi 00:00 a 23:59.";
        if (durationMinutes < 1) return "Délka události musí být aspoň 1 minuta.";
        if (durationMinutes > MinutesPerDay - startMinute)
            return "Událost musí skončit nejpozději ve 24:00 téhož dne. Události přes půlnoc zatím nejsou podporované.";
        return null;
    }

    public string? Problem() => Problem(StartMinute, DurationMinutes);
}

/// <summary>
/// Záznam kalendáře: celodenní nebo časově neurčená poznámka, nebo časovaná událost (<see cref="Time"/>).
/// Vícedenní poznámka je uložená jednou s rozsahem From–To. Sequence je pořadí zápisu; nemění se úpravou
/// ani vrácením smazání. <see cref="Detail"/> jsou volitelné víceřádkové podrobnosti (RH-077).
/// </summary>
public sealed record CalendarNote(Guid Id, long Sequence, string Text, DateOnly From, DateOnly To, NoteKind Kind,
    TimeSlot? Time = null, string? Detail = null, bool AllDay = false)
{
    public const int MaxTextLength = 500;
    public const int MaxDays = 366;
    public const int MaxDetailLength = 2000;

    public int DayCount => To.DayNumber - From.DayNumber + 1;
    public bool IsMultiDay => To != From;
    public bool IsTimed => Time is not null;
    /// <summary>Záznam používá údaje, které vyžadují schéma 2.</summary>
    public bool UsesSchema2 => Time is not null || Detail is not null;
    public bool RequiresSchema3 => AllDay || (IsTimed && IsMultiDay);
    public int ExclusiveDay => To.DayNumber + 1;
    public bool Covers(DateOnly day) => day >= From && day.DayNumber < ExclusiveDay;

    public TimeSlot Slice(DateOnly day)
    {
        if (!Covers(day) || Time is not { } slot) throw new ArgumentOutOfRangeException(nameof(day));
        int offset = (day.DayNumber - From.DayNumber) * TimeSlot.MinutesPerDay;
        int start = Math.Max(0, slot.StartMinute - offset);
        return new(start, Math.Min(TimeSlot.MinutesPerDay, slot.EndMinute - offset) - start);
    }
    public bool Overlaps(DateOnly first, DateOnly last) => From <= last && ExclusiveDay > first.DayNumber;
}

/// <summary>Úplný obsah záznamu bez identity a pořadí; společný vstup přidání i úpravy.</summary>
public sealed record NoteDraft(string Text, DateOnly From, DateOnly To, NoteKind Kind, TimeSlot? Time = null, string? Detail = null, bool AllDay = false);

public static class NoteRules
{
    /// <summary>
    /// Převede vstup z pole na jednořádkový text: oříznutí okrajů a nahrazení zalomení
    /// a jiných řídicích znaků mezerou (například při vložení ze schránky).
    /// </summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var buffer = new char[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            buffer[i] = char.IsControl(c) || c is (char)0x2028 or (char)0x2029 ? ' ' : c;
        }
        return new string(buffer).Trim();
    }

    /// <summary>
    /// Podrobnosti: zalomení řádků (CRLF, CR, U+2028/2029) sjednotí na LF, ostatní řídicí znaky nahradí
    /// mezerou a ořízne okraje. Prázdný výsledek znamená „bez podrobností“ (null).
    /// </summary>
    public static string? CleanDetail(string? detail)
    {
        if (string.IsNullOrEmpty(detail)) return null;
        var builder = new System.Text.StringBuilder(detail.Length);
        for (int i = 0; i < detail.Length; i++)
        {
            char c = detail[i];
            if (c == '\r') { builder.Append('\n'); if (i + 1 < detail.Length && detail[i + 1] == '\n') i++; }
            else if (c is '\n' or (char)0x2028 or (char)0x2029) builder.Append('\n');
            else builder.Append(char.IsControl(c) ? ' ' : c);
        }
        string result = builder.ToString().Trim();
        return result.Length == 0 ? null : result;
    }

    /// <summary>Vrátí důvod neplatnosti nebo null. Zpráva nikdy neobsahuje text poznámky.</summary>
    public static string? Problem(string text, DateOnly from, DateOnly to, NoteKind kind)
    {
        if (string.IsNullOrWhiteSpace(text)) return "Text poznámky nesmí být prázdný.";
        if (text.Length > CalendarNote.MaxTextLength) return $"Text poznámky může mít nejvýše {CalendarNote.MaxTextLength} znaků.";
        if (text != text.Trim() || text.Any(c => char.IsControl(c) || c is (char)0x2028 or (char)0x2029))
            return "Text poznámky musí být jednořádkový.";
        if (to < from) return "Konec poznámky nesmí být před začátkem.";
        if (to.DayNumber - from.DayNumber + 1 > CalendarNote.MaxDays)
            return $"Poznámka může trvat nejvýše {CalendarNote.MaxDays} dní.";
        if (!Enum.IsDefined(kind)) return "Neznámý druh poznámky.";
        return null;
    }

    /// <summary>Úplná pravidla záznamu včetně času a podrobností (RH-077).</summary>
    public static string? Problem(NoteDraft draft) =>
        Problem(draft.Text, draft.From, draft.To, draft.Kind) ?? (draft.AllDay && draft.Time != null ? "Celodenní událost nemůže mít čas." : null) ?? TimeProblem(draft.Time, draft.From, draft.To) ?? DetailProblem(draft.Detail);

    public static string? TimeProblem(TimeSlot? time, DateOnly from, DateOnly to)
    {
        if (time is not { } slot) return null;
        if (slot.StartMinute is < 0 or >= 1440 || slot.DurationMinutes is < 1 or > CalendarNote.MaxDays * 1440)
            return "Neplatný začátek nebo délka události.";
        return (slot.EndMinute - 1) / 1440 == to.DayNumber - from.DayNumber
            ? null : "Datum konce neodpovídá délce události.";
    }

    public static string? DetailProblem(string? detail)
    {
        if (detail is null) return null;
        if (detail.Length == 0 || detail != detail.Trim()) return "Podrobnosti nesmí být prázdné ani začínat či končit mezerou.";
        if (detail.Length > CalendarNote.MaxDetailLength) return $"Podrobnosti mohou mít nejvýše {CalendarNote.MaxDetailLength} znaků.";
        if (detail.Any(c => c != '\n' && (char.IsControl(c) || c is (char)0x2028 or (char)0x2029)))
            return "Podrobnosti obsahují nepovolené řídicí znaky.";
        return null;
    }

    public static string? Problem(CalendarNote note) =>
        note.Id == Guid.Empty ? "Poznámka nemá platné ID."
        : note.Sequence < 1 ? "Poznámka nemá platné pořadí."
        : Problem(Draft(note));

    public static NoteDraft Draft(CalendarNote note) => new(note.Text, note.From, note.To, note.Kind, note.Time, note.Detail, note.AllDay);

    public static string Label(NoteKind kind) => kind switch
    {
        NoteKind.Volno => "Volno",
        NoteKind.HomeOffice => "Home office",
        NoteKind.Lekar => "Lékař",
        _ => "Jiné",
    };
}
