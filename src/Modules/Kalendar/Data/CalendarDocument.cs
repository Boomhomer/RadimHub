using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

namespace RadimHub.Modules.Kalendar.Data;

/// <summary>
/// Neměnný obsah kalendáře. Operace vracejí nový dokument, takže při chybě uložení
/// stačí ponechat předchozí instanci a data v paměti zůstanou beze změny.
/// </summary>
public sealed class CalendarDocument
{
    public const int CurrentSchema = 1;
    public static readonly CalendarDocument Empty = new([], 1);

    private CalendarDocument(ImmutableArray<CalendarNote> notes, long nextSequence)
    {
        Notes = notes;
        NextSequence = nextSequence;
    }

    /// <summary>Poznámky seřazené podle pořadí zápisu.</summary>
    public ImmutableArray<CalendarNote> Notes { get; }
    /// <summary>Další volné pořadí; roste monotónně a po smazání se nevrací.</summary>
    public long NextSequence { get; }

    public static CalendarDocument Create(IEnumerable<CalendarNote> notes, long nextSequence)
    {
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
        return new(sorted, nextSequence);
    }

    public CalendarNote? Find(Guid id)
    {
        foreach (CalendarNote note in Notes) if (note.Id == id) return note;
        return null;
    }

    public IEnumerable<CalendarNote> On(DateOnly day) => Notes.Where(n => n.Covers(day));

    public IEnumerable<CalendarNote> Between(DateOnly first, DateOnly last) => Notes.Where(n => n.Overlaps(first, last));

    internal CalendarDocument With(CalendarNote note) => Create(Notes.Append(note), Math.Max(NextSequence, note.Sequence + 1));

    internal CalendarDocument Replace(CalendarNote note) =>
        Create(Notes.Select(n => n.Id == note.Id ? note : n), NextSequence);

    internal CalendarDocument Without(Guid id) => Create(Notes.Where(n => n.Id != id), NextSequence);

    // ---- JSON -------------------------------------------------------------------------

    internal const string DateFormat = "yyyy-MM-dd";
    private static readonly string[] RootNames = ["schemaVersion", "nextSequence", "notes"];
    private static readonly string[] NoteNames = ["id", "sequence", "text", "from", "to", "kind"];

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
            writer.WriteNumber("schemaVersion", CurrentSchema);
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
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return stream.ToArray();
    }

    /// <summary>Striktně načte schéma 1. Neznámé schéma, vlastnosti nebo neplatná data vyvolají výjimku.</summary>
    public static CalendarDocument FromJson(ReadOnlyMemory<byte> json)
    {
        if (json.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) json = json[3..];
        using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Soubor kalendáře nemá platnou strukturu.");
        if (!root.TryGetProperty("schemaVersion", out JsonElement schema) || schema.ValueKind != JsonValueKind.Number ||
            !schema.TryGetInt32(out int version))
            throw new InvalidDataException("Soubor kalendáře neuvádí číslo schématu.");
        if (version != CurrentSchema)
            throw new UnknownSchemaException(version);
        Known(root, RootNames);
        long next = Number(root, "nextSequence");
        JsonElement notes = Required(root, "notes");
        if (notes.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Soubor kalendáře nemá platný seznam poznámek.");
        var list = new List<CalendarNote>();
        foreach (JsonElement item in notes.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Soubor kalendáře obsahuje neplatnou poznámku.");
            Known(item, NoteNames);
            if (!Guid.TryParseExact(Text(item, "id"), "D", out Guid id)) throw new InvalidDataException("Poznámka nemá platné ID.");
            list.Add(new CalendarNote(id, Number(item, "sequence"), Text(item, "text"),
                Date(item, "from"), Date(item, "to"), ParseKind(Text(item, "kind"))));
        }
        return Create(list, next);
    }

    private static void Known(JsonElement element, string[] names)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!seen.Add(property.Name) || !names.Contains(property.Name, StringComparer.Ordinal))
                throw new InvalidDataException("Soubor kalendáře obsahuje nejednoznačné nebo nepodporované údaje.");
        if (seen.Count != names.Length) throw new InvalidDataException("Soubor kalendáře neobsahuje všechny povinné údaje.");
    }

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
