using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

namespace RadimHub.Modules.Kalendar.Data;

/// <summary>
/// Neměnný obsah kalendáře. Operace vracejí nový dokument, takže při chybě uložení
/// stačí ponechat předchozí instanci a data v paměti zůstanou beze změny.
/// Číslo schématu je součástí stavu (RH-077): dokument zůstává ve schématu 1, dokud nepoužije čas nebo
/// podrobnosti; celodenní událost či přesah vyžaduje 3. Schéma neklesá (<see cref="Schema"/>).
/// </summary>
public sealed class CalendarDocument
{
    /// <summary>Nejvyšší schéma, které tato verze čte i zapisuje.</summary>
    public const int CurrentSchema = 3;
    public const int OriginalSchema = 1;
    public static readonly CalendarDocument Empty = new([], 1, OriginalSchema);

    private CalendarDocument(ImmutableArray<CalendarNote> notes, long nextSequence, int schema)
    {
        Notes = notes;
        NextSequence = nextSequence;
        Schema = schema;
    }

    /// <summary>Schéma dokumentu: 1 (původní), 2 (čas a podrobnosti), 3 (celý den a přesahy). Trvalé, nikdy neklesá.</summary>
    public int Schema { get; }

    /// <summary>Poznámky seřazené podle pořadí zápisu.</summary>
    public ImmutableArray<CalendarNote> Notes { get; }
    /// <summary>Další volné pořadí; roste monotónně a po smazání se nevrací.</summary>
    public long NextSequence { get; }

    /// <summary>
    /// Vytvoří validovaný dokument. Výsledné schéma je nejvyšší z požadovaného <paramref name="schema"/>
    /// a schématu, které vyžaduje obsah, včetně již dosaženého schématu 3.
    /// </summary>
    public static CalendarDocument Create(IEnumerable<CalendarNote> notes, long nextSequence, int schema = OriginalSchema)
    {
        if (schema is < OriginalSchema or > CurrentSchema) throw new InvalidDataException("Calendar má nepodporované schéma.");
        var sorted = notes.OrderBy(n => n.Sequence).ToImmutableArray();
        var ids = new HashSet<Guid>();
        long previous = 0;
        foreach (CalendarNote note in sorted)
        {
            string? problem = NoteRules.Problem(note);
            if (problem != null) throw new InvalidDataException(problem);
            if (!ids.Add(note.Id)) throw new InvalidDataException("Calendar obsahuje duplicitní ID poznámky.");
            if (note.Sequence == previous) throw new InvalidDataException("Calendar obsahuje duplicitní pořadí poznámky.");
            previous = note.Sequence;
        }
        if (nextSequence < 1 || nextSequence <= previous)
            throw new InvalidDataException("Calendar má neplatné další pořadí.");
        return new(sorted, nextSequence, Math.Max(schema, sorted.Any(n => n.RequiresSchema3) ? 3 : sorted.Any(n => n.UsesSchema2) ? 2 : 1));
    }

    public CalendarNote? Find(Guid id)
    {
        foreach (CalendarNote note in Notes) if (note.Id == id) return note;
        return null;
    }

    public IEnumerable<CalendarNote> On(DateOnly day) => Notes.Where(n => n.Covers(day));

    public IEnumerable<CalendarNote> Between(DateOnly first, DateOnly last) => Notes.Where(n => n.Overlaps(first, last));

    internal CalendarDocument With(CalendarNote note) => Create(Notes.Append(note), Math.Max(NextSequence, note.Sequence + 1), Schema);

    internal CalendarDocument Replace(CalendarNote note) =>
        Create(Notes.Select(n => n.Id == note.Id ? note : n), NextSequence, Schema);

    internal CalendarDocument Without(Guid id) => Create(Notes.Where(n => n.Id != id), NextSequence, Schema);

    /// <summary>Stejný obsah, pořadí, čítač i schéma (porovnání dokumentů, například kontrola zapsaného kandidáta).</summary>
    public bool SameAs(CalendarDocument other) =>
        Schema == other.Schema && NextSequence == other.NextSequence && Notes.SequenceEqual(other.Notes);

    // ---- JSON -------------------------------------------------------------------------

    internal const string DateFormat = "yyyy-MM-dd";
    private static readonly string[] RootNames = ["schemaVersion", "nextSequence", "notes"];
    private static readonly string[] NoteNames = ["id", "sequence", "text", "from", "to", "kind"];
    private static readonly string[] TimeNames = ["start", "durationMinutes"];
    private const string DetailName = "detail";
    internal const string TimeFormat = "HH:mm";

    internal static string KindName(NoteKind kind) => kind switch
    {
        NoteKind.Volno => "volno",
        NoteKind.HomeOffice => "homeOffice",
        NoteKind.Lekar => "lekar",
        NoteKind.Jine => "jine",
        _ => throw new InvalidDataException("Neznámý druh poznámky."),
    };

    internal static NoteKind ParseKind(string? name) => name switch
    {
        "volno" => NoteKind.Volno,
        "homeOffice" => NoteKind.HomeOffice,
        "lekar" => NoteKind.Lekar,
        "jine" => NoteKind.Jine,
        _ => throw new InvalidDataException("Neznámý druh poznámky."),
    };

    public byte[] ToJson()
    {
        using var stream = new MemoryStream();
        // Soubor je určený i pro ruční kontrolu a zálohu: čeština zůstává čitelná.
        // Uvozovky, zpětná lomítka a řídicí znaky escapuje i tento encoder.
        var options = new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using (var writer = new Utf8JsonWriter(stream, options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", Schema);
            writer.WriteNumber("nextSequence", NextSequence);
            writer.WriteStartArray("notes");
            foreach (CalendarNote note in Notes)
            {
                writer.WriteStartObject();
                writer.WriteString("id", note.Id.ToString("D"));
                writer.WriteNumber("sequence", note.Sequence);
                writer.WriteString("text", note.Text);
                writer.WriteString("from", note.From.ToString(DateFormat, CultureInfo.InvariantCulture));
                writer.WriteString("to", note.To.ToString(DateFormat, CultureInfo.InvariantCulture));
                writer.WriteString("kind", KindName(note.Kind));
                // Schéma 1 nové vlastnosti nezná; čas a detail jsou od 2, allDay od 3.
                if (note.Time is { } time)
                {
                    writer.WriteString("start", FormatMinute(time.StartMinute));
                    writer.WriteNumber("durationMinutes", time.DurationMinutes);
                }
                if (note.AllDay) writer.WriteBoolean("allDay", true);
                if (note.Detail is { } detail) writer.WriteString(DetailName, detail);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return stream.ToArray();
    }

    /// <summary>
    /// Striktně načte schéma 1 až 3. Neznámé schéma vyvolá <see cref="UnknownSchemaException"/>; neznámé,
    /// duplicitní nebo neúplné vlastnosti a neplatná data <see cref="InvalidDataException"/>. Schéma 1 nové
    /// vlastnosti nepřipouští; ve schématu 2 jsou volitelné skupiny start + durationMinutes (obě, nebo žádná) a detail. Schéma 3 přidává allDay a přesahy.
    /// </summary>
    public static CalendarDocument FromJson(ReadOnlyMemory<byte> json)
    {
        if (json.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) json = json[3..];
        using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Soubor kalendáře nemá platnou strukturu.");
        if (!root.TryGetProperty("schemaVersion", out JsonElement schema) || schema.ValueKind != JsonValueKind.Number ||
            !schema.TryGetInt32(out int version))
            throw new InvalidDataException("Soubor kalendáře neuvádí číslo schématu.");
        if (version is < OriginalSchema or > CurrentSchema)
            throw new UnknownSchemaException(version);
        Known(root, RootNames);
        long next = Number(root, "nextSequence");
        JsonElement notes = Required(root, "notes");
        if (notes.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Soubor kalendáře nemá platný seznam poznámek.");
        var list = new List<CalendarNote>();
        foreach (JsonElement item in notes.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Soubor kalendáře obsahuje neplatnou poznámku.");
            bool allDay = false, hasTime = false, hasDetail = false;
            if (version == OriginalSchema) Known(item, NoteNames, []);
            else
            {
                HashSet<string> optional = Known(item, NoteNames, version >= 3 ? [.. TimeNames, DetailName, "allDay"] : [.. TimeNames, DetailName]);
                if (optional.Contains("allDay"))
                {
                    if (item.GetProperty("allDay").ValueKind != JsonValueKind.True) throw new InvalidDataException("Neplatný příznak celodenní události.");
                    allDay = true;
                }
                hasTime = optional.Contains(TimeNames[0]) || optional.Contains(TimeNames[1]);
                if (hasTime && !(optional.Contains(TimeNames[0]) && optional.Contains(TimeNames[1])))
                    throw new InvalidDataException("Časovaná událost musí mít začátek i délku.");
                hasDetail = optional.Contains(DetailName);
            }
            if (!Guid.TryParseExact(Text(item, "id"), "D", out Guid id)) throw new InvalidDataException("Poznámka nemá platné ID.");
            TimeSlot? time = null;
            if (hasTime)
            {
                // Délka se čte jako long a omezí před převodem: extrémní hodnoty nesmí přetéct.
                long duration = Number(item, "durationMinutes");
                if (duration is < 1 or > CalendarNote.MaxDays * TimeSlot.MinutesPerDay) throw new InvalidDataException("Událost má neplatnou délku.");
                time = new TimeSlot(Minute(Text(item, "start")), (int)duration);
            }
            list.Add(new CalendarNote(id, Number(item, "sequence"), Text(item, "text"),
                Date(item, "from"), Date(item, "to"), ParseKind(Text(item, "kind")), time, hasDetail ? Text(item, DetailName) : null, allDay));
        }
        var result = Create(list, next, version);
        if (result.Schema != version) throw new InvalidDataException("Obsah vyžaduje vyšší schéma.");
        return result;
    }

    /// <summary>Minuta dne ve tvaru HH:mm (00:00–23:59, jen číslice 0–9).</summary>
    internal static int Minute(string? text)
    {
        if (text is not { Length: 5 } || text[2] != ':' || !char.IsAsciiDigit(text[0]) || !char.IsAsciiDigit(text[1]) ||
            !char.IsAsciiDigit(text[3]) || !char.IsAsciiDigit(text[4]))
            throw new InvalidDataException("Soubor kalendáře obsahuje neplatný čas.");
        int hours = (text[0] - '0') * 10 + text[1] - '0', minutes = (text[3] - '0') * 10 + text[4] - '0';
        if (hours > 23 || minutes > 59) throw new InvalidDataException("Soubor kalendáře obsahuje neplatný čas.");
        return hours * 60 + minutes;
    }

    internal static string FormatMinute(int minute) =>
        (minute / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (minute % 60).ToString("00", CultureInfo.InvariantCulture);

    /// <summary>Povinné vlastnosti musí být všechny, volitelné jen povolené; vrací přítomné volitelné.</summary>
    private static HashSet<string> Known(JsonElement element, string[] names, string[] optional)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var present = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!seen.Add(property.Name)) throw new InvalidDataException("Soubor kalendáře obsahuje nejednoznačné nebo nepodporované údaje.");
            if (optional.Contains(property.Name, StringComparer.Ordinal)) present.Add(property.Name);
            else if (!names.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException("Soubor kalendáře obsahuje nejednoznačné nebo nepodporované údaje.");
        }
        if (seen.Count - present.Count != names.Length) throw new InvalidDataException("Soubor kalendáře neobsahuje všechny povinné údaje.");
        return present;
    }

    private static void Known(JsonElement element, string[] names) => Known(element, names, []);

    private static JsonElement Required(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) ? value : throw new InvalidDataException("Soubor kalendáře neobsahuje všechny povinné údaje.");

    private static long Number(JsonElement element, string name)
    {
        JsonElement value = Required(element, name);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number)
            ? number : throw new InvalidDataException("Soubor kalendáře obsahuje neplatné číslo.");
    }

    private static string Text(JsonElement element, string name)
    {
        JsonElement value = Required(element, name);
        return value.ValueKind == JsonValueKind.String ? value.GetString()! : throw new InvalidDataException("Soubor kalendáře obsahuje neplatný text.");
    }

    private static DateOnly Date(JsonElement element, string name) =>
        DateOnly.TryParseExact(Text(element, name), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date)
            ? date : throw new InvalidDataException("Soubor kalendáře obsahuje neplatné datum.");
}

public sealed class UnknownSchemaException(int version)
    : Exception($"Soubor kalendáře používá neznámé schéma {version}. Tato verze modulu ho neumí bezpečně upravit.")
{
    public int Version { get; } = version;
}
