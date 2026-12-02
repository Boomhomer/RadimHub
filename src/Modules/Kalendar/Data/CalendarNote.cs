namespace RadimHub.Modules.Kalendar.Data;

/// <summary>Druh poznámky. Pořadí odpovídá schválené legendě.</summary>
public enum NoteKind { Volno, HomeOffice, Lekar, Jine }

/// <summary>
/// Celodenní poznámka. Vícedenní poznámka je uložená jednou s rozsahem From–To.
/// Sequence je pořadí zápisu; řadí poznámky v rámci dne a nemění se úpravou ani vrácením smazání.
/// </summary>
public sealed record CalendarNote(Guid Id, long Sequence, string Text, DateOnly From, DateOnly To, NoteKind Kind)
{
    public const int MaxTextLength = 500;
    public const int MaxDays = 366;

    public int DayCount => To.DayNumber - From.DayNumber + 1;
    public bool IsMultiDay => To != From;
    public bool Covers(DateOnly day) => day >= From && day <= To;
    public bool Overlaps(DateOnly first, DateOnly last) => From <= last && To >= first;
}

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

    public static string? Problem(CalendarNote note) =>
        note.Id == Guid.Empty ? "Poznámka nemá platné ID."
        : note.Sequence < 1 ? "Poznámka nemá platné pořadí."
        : Problem(note.Text, note.From, note.To, note.Kind);

    public static string Label(NoteKind kind) => kind switch
    {
        NoteKind.Volno => "Volno",
        NoteKind.HomeOffice => "Home office",
        NoteKind.Lekar => "Lékař",
        _ => "Jiné",
    };
}
