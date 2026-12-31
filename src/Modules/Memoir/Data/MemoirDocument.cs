using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadimHub.Modules.Memoir.Data;

/// <summary>A note on a page: a plain text block, a coloured sticky note, a checklist (schema 2), or an image, a stored file, a link, a callout and a table (schema 3).</summary>
public enum NoteKind { Text, Sticky, Checklist, Image, File, Link, Callout, Table }

/// <summary>What a callout says at first sight: its colour, icon and usual heading (schema 3).</summary>
public enum CalloutKind { Info, Tip, Warning, Quote, Decision }

/// <summary>The width of an image on a page; on a board the note has its own size.</summary>
public enum MediaSize { Medium, Small, Full }

/// <summary>
/// What a note knows about its stored content (schema 3). The content itself lies in <see cref="MemoirMediaStore"/> under
/// its SHA-256, so a copy of the note shares it and a note whose content is missing keeps everything else. Never changed in
/// place: another size is another record, which makes every change one step of the history.
/// </summary>
/// <param name="Type">The format of the content as a file extension without the dot; empty for a file without a usual one.</param>
/// <param name="Width">The pixels of an image as it is shown, after its orientation; 0 for a file.</param>
public sealed record MemoirMedia(string Sha256, string Name, string Type, long Bytes, int Width, int Height,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] MediaSize Size = MediaSize.Medium)
{
    public const int MaxFileName = 200, MaxSide = 2560, MaxType = 20;
    /// <summary>The largest stored file; a larger one can only be linked.</summary>
    public const long MaxFile = 50L * 1024 * 1024;
    internal bool IsImage => Type is "png" or "jpg" && Width is >= 1 and <= MaxSide && Height is >= 1 and <= MaxSide;
    internal bool IsFile => Width == 0 && Height == 0 && Size == MediaSize.Medium;
    internal bool IsValid => Sha256 is { Length: 64 } && Sha256.All(char.IsAsciiHexDigitLower) && !string.IsNullOrWhiteSpace(Name) && Name.Length <= MaxFileName &&
        IsType(Type) && Bytes > 0 && Enum.IsDefined(Size);
    internal static bool IsType(string? type) => type is { Length: <= MaxType } && type.All(char.IsAsciiLetterOrDigit);
}

/// <summary>How a page shows its notes: placed freely on a board, or flowing below each other as a page (schema 2).</summary>
public enum PageMode { Board, Page }

/// <summary>One item of a checklist; the ID is unique in the whole document like every other ID.</summary>
public sealed class MemoirItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Text { get; set; } = "";
    public bool Done { get; set; }
}

/// <summary>
/// One note of a page. The ID is stable and independent of title, position or order (for MEM-02 pinning). Position and
/// size are logical pixels (96 DPI) on the page canvas. <see cref="Rtf"/> holds the formatted content and
/// <see cref="Text"/> its plain text for search; the editor keeps both in step.
/// </summary>
public sealed class MemoirNote
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public NoteKind Kind { get; set; }
    public string? Title { get; set; }
    public string Rtf { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>Sticky note colour key (<see cref="MemoirDocument.StickyColors"/>); null for a text block.</summary>
    public string? Color { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    /// <summary>
    /// Shown on Home (MEM-02). The same note, not a copy; written only when true, so a file without pins stays exactly as
    /// schema 1 of MEM-01 wrote it. Deleting the note, its page or notebook removes the pin with it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Pinned { get; set; }
    /// <summary>The items of a checklist, null for every other kind. <see cref="Text"/> is derived from them for search.</summary>
    public List<MemoirItem>? Items { get; set; }
    /// <summary>The content of an image or a file, null for every other kind. The caption is the <see cref="Title"/>.</summary>
    public MemoirMedia? Media { get; set; }
    /// <summary>Where a link leads (<see cref="MemoirTarget"/>): a web address, or the path of a file or folder outside Memoir.</summary>
    public string? Target { get; set; }
    /// <summary>The kind of a callout, null for every other note.</summary>
    public CalloutKind? Callout { get; set; }
    /// <summary>The cells of a table, null for every other kind. <see cref="Text"/> is derived from them for search.</summary>
    public MemoirTable? Table { get; set; }

    /// <summary>The same note with a new ID and without a pin.</summary>
    internal MemoirNote Copy() => new()
    {
        Kind = Kind, Title = Title, Rtf = Rtf, Text = Text, Color = Color, X = X, Y = Y, Width = Width, Height = Height, Media = Media, Target = Target, Callout = Callout, Table = Table,
        Items = Items is { } items ? [.. items.Select(item => new MemoirItem { Text = item.Text, Done = item.Done })] : null
    };

    /// <summary>The searchable text of a checklist: one item per line.</summary>
    internal static string ItemsText(IEnumerable<MemoirItem> items) => string.Join('\n', items.Select(item => item.Text));
}

public sealed class MemoirPage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public DateTimeOffset Modified { get; set; }
    /// <summary>Written only for a page; a missing mode is a board, as every page of schema 1 was.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public PageMode Mode { get; set; }
    /// <summary>The topic this subpage belongs to (same notebook, itself without a parent); null for a topic.</summary>
    public Guid? ParentId { get; set; }
    public List<MemoirNote> Notes { get; set; } = [];
}

public sealed class MemoirNotebook
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    /// <summary>Flat list; its order is the order of the topics and of the subpages below each topic.</summary>
    public List<MemoirPage> Pages { get; set; } = [];

    public IEnumerable<MemoirPage> Topics() => Pages.Where(page => page.ParentId is null);
    public IEnumerable<MemoirPage> Subpages(MemoirPage topic) => Pages.Where(page => page.ParentId == topic.Id);
}

/// <summary>A memoir.json written by a newer build; it is never overwritten.</summary>
public sealed class MemoirSchemaException(int schema)
    : IOException($"Soubor poznámek má novější formát (schéma {schema}), než tato verze Memoiru zná.")
{
    public int Schema { get; } = schema;
}

/// <summary>
/// The whole Memoir data: notebooks with pages with notes. Schema 2 (MEM-EW) adds page modes, subpages and checklists,
/// schema 3 (MEM-RC) images, files, links, callouts and tables; the older ones are read as well and become schema 3 with the next save, never by opening alone. Reading validates everything
/// and refuses an unknown schema; a refused file is never replaced (<see cref="MemoirStore"/>).
/// </summary>
public sealed class MemoirDocument
{
    public const int Schema = 3, OriginalSchema = 1;
    public const int MaxItems = 500, MaxItemText = 1000;
    public const int MaxName = 200, MaxRtf = 4_000_000, MinWidth = 140, MinHeight = 90, RowHeight = 54, MaxSize = 4000, MaxPosition = 50_000;
    /// <summary>Sticky note colour keys in menu order.</summary>
    public static readonly string[] StickyColors = ["yellow", "green", "blue", "pink", "purple", "orange"];

    /// <summary>A file and a link are a single row, everything else needs the space of a card.</summary>
    internal static int LeastHeight(NoteKind kind) => kind is NoteKind.File or NoteKind.Link ? RowHeight : MinHeight;

    public List<MemoirNotebook> Notebooks { get; set; } = [];

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        // Czech text stays readable in the file; HTML-sensitive characters are still escaped.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private sealed record FileModel(int Schema, List<MemoirNotebook>? Notebooks);

    public byte[] ToJson()
    {
        Validate(this);
        return JsonSerializer.SerializeToUtf8Bytes(new FileModel(Schema, Notebooks), Options);
    }

    public static MemoirDocument FromJson(ReadOnlySpan<byte> bytes)
    {
        int version;
        using (JsonDocument probe = JsonDocument.Parse(bytes.ToArray()))
        {
            if (probe.RootElement.ValueKind != JsonValueKind.Object ||
                !probe.RootElement.TryGetProperty("schema", out JsonElement schema) || !schema.TryGetInt32(out version))
                throw new InvalidDataException("Soubor poznámek nemá platné schéma.");
            if (version > Schema) throw new MemoirSchemaException(version);
            if (version < OriginalSchema) throw new InvalidDataException("Soubor poznámek má neplatné schéma.");
        }
        FileModel model = JsonSerializer.Deserialize<FileModel>(bytes, Options)
            ?? throw new InvalidDataException("Soubor poznámek je prázdný.");
        var document = new MemoirDocument { Notebooks = model.Notebooks ?? throw new InvalidDataException("Chybí seznam bloků.") };
        Validate(document);
        if (version < 2 && UsesSchema2(document) || version < 3 && UsesSchema3(document))
            throw new InvalidDataException($"Soubor poznámek schématu {version} obsahuje údaje novějšího schématu.");
        DeriveTexts(document);
        return document;
    }

    private static bool UsesSchema2(MemoirDocument document) => document.Notebooks.SelectMany(notebook => notebook.Pages).Any(page =>
        page.Mode != PageMode.Board || page.ParentId is not null || page.Notes.Any(note => note.Kind == NoteKind.Checklist));

    private static bool UsesSchema3(MemoirDocument document) => document.Notebooks.SelectMany(notebook => notebook.Pages)
        .Any(page => page.Notes.Any(note => note.Kind > NoteKind.Checklist));

    /// <summary>The searched text of a checklist or a table follows its items or cells and of an image, file or link its name or target, whatever the source said.</summary>
    internal static void DeriveTexts(MemoirDocument document)
    {
        foreach (MemoirNote note in document.Notebooks.SelectMany(notebook => notebook.Pages).SelectMany(page => page.Notes))
            if (note.Items is { } items) note.Text = MemoirNote.ItemsText(items);
            else if (note.Media is { } media) note.Text = media.Name;
            else if (note.Target is { } target) note.Text = target;
            else if (note.Table is { } table) note.Text = table.ToText();
    }

    /// <summary>The stored contents the notes refer to.</summary>
    internal HashSet<string> UsedContents() => [.. Notebooks.SelectMany(notebook => notebook.Pages).SelectMany(page => page.Notes)
        .Where(note => note.Media is not null).Select(note => note.Media!.Sha256)];

    /// <summary>
    /// Refuses missing or duplicate IDs, empty names, unknown kinds, modes or colours, sizes outside the limits, invalid
    /// checklist items and a parent that is missing, in another notebook or itself a subpage.
    /// </summary>
    public static void Validate(MemoirDocument document)
    {
        var ids = new HashSet<Guid>();
        void Id(Guid id) { if (id == Guid.Empty || !ids.Add(id)) throw new InvalidDataException("Duplicitní nebo chybějící ID."); }
        static void Name(string? name, bool required)
        {
            if (name is null ? required : name.Length > MaxName || required && string.IsNullOrWhiteSpace(name))
                throw new InvalidDataException("Neplatný název.");
        }
        foreach (MemoirNotebook notebook in document.Notebooks ?? throw new InvalidDataException("Chybí seznam bloků."))
        {
            if (notebook is null) throw new InvalidDataException("Prázdný blok.");
            Id(notebook.Id); Name(notebook.Name, true);
            foreach (MemoirPage page in notebook.Pages ?? throw new InvalidDataException("Chybí stránky."))
            {
                if (page is null) throw new InvalidDataException("Prázdná stránka.");
                Id(page.Id); Name(page.Title, true);
                if (!Enum.IsDefined(page.Mode)) throw new InvalidDataException("Neznámý režim stránky.");
                foreach (MemoirNote note in page.Notes ?? throw new InvalidDataException("Chybí poznámky."))
                {
                    if (note is null) throw new InvalidDataException("Prázdná poznámka.");
                    Id(note.Id); Name(note.Title, false);
                    if (!Enum.IsDefined(note.Kind)) throw new InvalidDataException("Neznámý typ poznámky.");
                    if (note.Rtf is null || note.Text is null || note.Rtf.Length > MaxRtf) throw new InvalidDataException("Neplatný obsah poznámky.");
                    if (note.Kind == NoteKind.Sticky ? !StickyColors.Contains(note.Color) : note.Color is not null)
                        throw new InvalidDataException("Neplatná barva poznámky.");
                    if (note.X is < 0 or > MaxPosition || note.Y is < 0 or > MaxPosition ||
                        note.Width is < MinWidth or > MaxSize || note.Height < LeastHeight(note.Kind) || note.Height > MaxSize)
                        throw new InvalidDataException("Neplatná poloha nebo velikost poznámky.");
                    if (note.Kind == NoteKind.Checklist ? note.Items is null || note.Items.Count > MaxItems || note.Rtf.Length > 0 : note.Items is not null)
                        throw new InvalidDataException("Neplatný checklist.");
                    if (note.Kind is NoteKind.Image or NoteKind.File
                        ? note.Media is not { IsValid: true } media || !(note.Kind == NoteKind.Image ? media.IsImage : media.IsFile) || note.Rtf.Length > 0 : note.Media is not null)
                        throw new InvalidDataException("Neplatný obrázek nebo soubor.");
                    if (note.Kind == NoteKind.Link ? !MemoirTarget.IsValid(note.Target) || note.Rtf.Length > 0 : note.Target is not null)
                        throw new InvalidDataException("Neplatný odkaz.");
                    if (note.Kind == NoteKind.Callout ? note.Callout is not { } callout || !Enum.IsDefined(callout) : note.Callout is not null)
                        throw new InvalidDataException("Neplatný rámeček.");
                    if (note.Kind == NoteKind.Table ? note.Table is not { IsValid: true } || note.Rtf.Length > 0 : note.Table is not null)
                        throw new InvalidDataException("Neplatná tabulka.");
                    foreach (MemoirItem item in note.Items ?? [])
                    {
                        if (item?.Text is null || item.Text.Length > MaxItemText) throw new InvalidDataException("Neplatná položka checklistu.");
                        Id(item.Id);
                    }
                }
            }
            HashSet<Guid> topics = [.. notebook.Topics().Select(page => page.Id)];
            if (notebook.Pages.Any(page => page.ParentId is { } parent && !topics.Contains(parent)))
                throw new InvalidDataException("Neplatné zařazení podstránky.");
        }
    }

    /// <summary>The pinned notes in document order (notebook, page, note) with their place.</summary>
    public IEnumerable<(MemoirNotebook Notebook, MemoirPage Page, MemoirNote Note)> PinnedNotes() =>
        Notebooks.SelectMany(notebook => notebook.Pages.SelectMany(page =>
            page.Notes.Where(note => note.Pinned).Select(note => (notebook, page, note))));

    /// <summary>The notebook and page of a note, or null when it no longer exists.</summary>
    public (MemoirNotebook Notebook, MemoirPage Page)? Locate(MemoirNote note)
    {
        foreach (MemoirNotebook notebook in Notebooks)
            foreach (MemoirPage page in notebook.Pages)
                if (page.Notes.Contains(note)) return (notebook, page);
        return null;
    }

    /// <summary>Where a search hit lies; <see cref="Note"/> is null for a notebook or page name.</summary>
    public sealed record Hit(MemoirNotebook Notebook, MemoirPage? Page, MemoirNote? Note, string Snippet, int Index);

    /// <summary>
    /// Case- and accent-insensitive search in notebook names, page titles, note titles and the plain note text (never in
    /// RTF control words). At most <paramref name="limit"/> hits in document order.
    /// </summary>
    public IReadOnlyList<Hit> Search(string query, int limit = 40)
    {
        query = query.Trim();
        var hits = new List<Hit>();
        if (query.Length == 0) return hits;
        // The invariant comparison treats č, ř, š, ž as accented letters (Czech collation does not), so "zluty" finds "žlutý".
        CompareInfo compare = CultureInfo.InvariantCulture.CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        int Find(string? text) => text is null ? -1 : compare.IndexOf(text, query, options);
        foreach (MemoirNotebook notebook in Notebooks)
        {
            if (Find(notebook.Name) >= 0) hits.Add(new(notebook, null, null, notebook.Name, -1));
            foreach (MemoirPage page in notebook.Pages)
            {
                if (Find(page.Title) >= 0) hits.Add(new(notebook, page, null, page.Title, -1));
                foreach (MemoirNote note in page.Notes)
                {
                    int index = Find(note.Text);
                    if (index >= 0) hits.Add(new(notebook, page, note, Snippet(note.Text, index), index));
                    else if (Find(note.Title) >= 0) hits.Add(new(notebook, page, note, note.Title!, -1));
                    if (hits.Count >= limit) return hits;
                }
            }
        }
        return hits;
    }

    private static string Snippet(string text, int index)
    {
        int start = Math.Max(0, index - 24), end = Math.Min(text.Length, index + 56);
        string part = text[start..end].ReplaceLineEndings(" ").Trim();
        return (start > 0 ? "…" : "") + part + (end < text.Length ? "…" : "");
    }
}
