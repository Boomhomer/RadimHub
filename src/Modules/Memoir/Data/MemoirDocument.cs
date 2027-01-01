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

/// <summary>Lifecycle state of a page (schema 4): active in the main tree, archived or in the recycle bin.</summary>
public enum PageState { Active, Archived, Trashed }

/// <summary>A colour tag attached to pages (schema 4).</summary>
public sealed class MemoirTag
{
    public const int MaxName = 40;
    public static readonly string[] Colors = ["blue", "green", "yellow", "orange", "pink", "purple", "teal", "gray"];

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Color { get; set; } = "blue";
}

/// <summary>A point-in-time snapshot of a page stored in its local version history (schema 4).</summary>
public sealed class MemoirSnapshot
{
    public const int MaxPerPage = 10, MaxLabel = 100, MaxTotalRtf = 512_000;

    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTimeOffset Created { get; set; }
    public string Label { get; set; } = "";
    public string Title { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public PageMode Mode { get; set; }
    public List<MemoirNote> Notes { get; set; } = [];
}

/// <summary>A reusable custom page template stored in the document (schema 4).</summary>
public sealed class MemoirTemplate
{
    public const int MaxCustom = 32, MaxName = 80, MaxDescription = 200;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public PageMode Mode { get; set; } = PageMode.Page;
    public List<MemoirNote> Notes { get; set; } = [];
}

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
    public const int MaxTags = 20;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public DateTimeOffset Modified { get; set; }
    /// <summary>Written only for a page; a missing mode is a board, as every page of schema 1 was.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public PageMode Mode { get; set; }
    /// <summary>The topic this subpage belongs to (same notebook, itself without a parent); null for a topic.</summary>
    public Guid? ParentId { get; set; }
    /// <summary>Starred page (schema 4).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Favorite { get; set; }
    /// <summary>Tag IDs referencing <see cref="MemoirDocument.Tags"/> (schema 4).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<Guid>? TagIds { get; set; }
    /// <summary>Active, Archived or Trashed (schema 4).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public PageState State { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? StateChanged { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? OriginalNotebookId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? OriginalParentId { get; set; }
    /// <summary>Local version snapshots of this page (schema 4).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<MemoirSnapshot>? Snapshots { get; set; }
    public List<MemoirNote> Notes { get; set; } = [];

    [JsonIgnore]
    public bool IsActive => State == PageState.Active;
}

public sealed class MemoirNotebook
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    /// <summary>Flat list; its order is the order of the topics and of the subpages below each topic.</summary>
    public List<MemoirPage> Pages { get; set; } = [];

    public IEnumerable<MemoirPage> Topics() => Pages.Where(page => page.ParentId is null && page.State == PageState.Active);
    public IEnumerable<MemoirPage> Subpages(MemoirPage topic) => Pages.Where(page => page.ParentId == topic.Id && page.State == PageState.Active);
    public IEnumerable<MemoirPage> AllTopics() => Pages.Where(page => page.ParentId is null);
    public IEnumerable<MemoirPage> AllSubpages(MemoirPage topic) => Pages.Where(page => page.ParentId == topic.Id);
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
    public const int Schema = 4, OriginalSchema = 1;
    public const int MaxItems = 500, MaxItemText = 1000, MaxTags = 100;
    public const int MaxName = 200, MaxRtf = 4_000_000, MinWidth = 140, MinHeight = 90, RowHeight = 54, MaxSize = 4000, MaxPosition = 50_000;
    /// <summary>Sticky note colour keys in menu order.</summary>
    public static readonly string[] StickyColors = ["yellow", "green", "blue", "pink", "purple", "orange"];

    /// <summary>A file and a link are a single row, everything else needs the space of a card.</summary>
    internal static int LeastHeight(NoteKind kind) => kind is NoteKind.File or NoteKind.Link ? RowHeight : MinHeight;

    public List<MemoirNotebook> Notebooks { get; set; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<MemoirTag>? Tags { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<MemoirTemplate>? Templates { get; set; }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        // Czech text stays readable in the file; HTML-sensitive characters are still escaped.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private sealed record FileModel(int Schema, List<MemoirNotebook>? Notebooks, List<MemoirTag>? Tags = null, List<MemoirTemplate>? Templates = null);

    public byte[] ToJson()
    {
        Validate(this);
        return JsonSerializer.SerializeToUtf8Bytes(new FileModel(Schema, Notebooks,
            Tags is { Count: > 0 } ? Tags : null,
            Templates is { Count: > 0 } ? Templates : null), Options);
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
        var document = new MemoirDocument
        {
            Notebooks = model.Notebooks ?? throw new InvalidDataException("Chybí seznam bloků."),
            Tags = model.Tags,
            Templates = model.Templates
        };
        Validate(document);
        if (version < 2 && UsesSchema2(document) || version < 3 && UsesSchema3(document) || version < 4 && UsesSchema4(document))
            throw new InvalidDataException($"Soubor poznámek schématu {version} obsahuje údaje novějšího schématu.");
        DeriveTexts(document);
        return document;
    }

    private static bool UsesSchema2(MemoirDocument document) => document.Notebooks.SelectMany(notebook => notebook.Pages).Any(page =>
        page.Mode != PageMode.Board || page.ParentId is not null || page.Notes.Any(note => note.Kind == NoteKind.Checklist));

    private static bool UsesSchema3(MemoirDocument document) => document.Notebooks.SelectMany(notebook => notebook.Pages)
        .Any(page => page.Notes.Any(note => note.Kind > NoteKind.Checklist));

    private static bool UsesSchema4(MemoirDocument document) =>
        document.Tags is { Count: > 0 }
        || document.Templates is { Count: > 0 }
        || document.Notebooks.SelectMany(notebook => notebook.Pages).Any(page =>
            page.Favorite
            || page.TagIds is { Count: > 0 }
            || page.State != PageState.Active
            || page.StateChanged is not null
            || page.OriginalNotebookId is not null
            || page.OriginalParentId is not null
            || page.Snapshots is { Count: > 0 }
            || page.Notes.Any(note => note.Kind == NoteKind.Link && MemoirTarget.IsInternal(note.Target)));

    /// <summary>The searched text of a checklist or a table follows its items or cells and of an image, file or link its name or target, whatever the source said.</summary>
    internal static void DeriveTexts(MemoirDocument document)
    {
        static void DeriveList(IEnumerable<MemoirNote> notes)
        {
            foreach (MemoirNote note in notes)
                if (note.Items is { } items) note.Text = MemoirNote.ItemsText(items);
                else if (note.Media is { } media) note.Text = media.Name;
                else if (note.Target is { } target) note.Text = target;
                else if (note.Table is { } table) note.Text = table.ToText();
        }
        foreach (MemoirPage page in document.Notebooks.SelectMany(notebook => notebook.Pages))
        {
            DeriveList(page.Notes);
            if (page.Snapshots is { } snaps)
                foreach (MemoirSnapshot snap in snaps) DeriveList(snap.Notes);
        }
        if (document.Templates is { } templates)
            foreach (MemoirTemplate tpl in templates) DeriveList(tpl.Notes);
    }

    /// <summary>The stored contents the notes, archive, trash, snapshots and templates refer to.</summary>
    internal HashSet<string> UsedContents()
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        void Collect(IEnumerable<MemoirNote> notes)
        {
            foreach (MemoirNote note in notes)
                if (note.Media is not null) used.Add(note.Media.Sha256);
        }
        foreach (MemoirPage page in Notebooks.SelectMany(notebook => notebook.Pages))
        {
            Collect(page.Notes);
            if (page.Snapshots is { } snaps)
                foreach (MemoirSnapshot snap in snaps) Collect(snap.Notes);
        }
        if (Templates is { } templates)
            foreach (MemoirTemplate tpl in templates) Collect(tpl.Notes);
        return used;
    }

    private static void ValidateNote(MemoirNote note, Action<Guid> checkId, bool allowPinned)
    {
        if (note is null) throw new InvalidDataException("Prázdná poznámka.");
        checkId(note.Id);
        if (note.Title is not null && note.Title.Length > MaxName) throw new InvalidDataException("Neplatný název.");
        if (!allowPinned && note.Pinned) throw new InvalidDataException("Šablona nebo verze nesmí mít připnutou poznámku.");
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
            checkId(item.Id);
        }
    }

    /// <summary>
    /// Refuses missing or duplicate IDs, empty names, unknown kinds, modes or colours, sizes outside the limits, invalid
    /// checklist items, tags, snapshots, templates and a parent that is missing, in another notebook or itself a subpage.
    /// </summary>
    public static void Validate(MemoirDocument document)
    {
        var ids = new HashSet<Guid>();
        void Id(Guid id) { if (id == Guid.Empty || !ids.Add(id)) throw new InvalidDataException("Duplicitní nebo chybějící ID."); }
        static void Name(string? name, bool required, int max = MaxName)
        {
            if (name is null ? required : name.Length > max || required && string.IsNullOrWhiteSpace(name))
                throw new InvalidDataException("Neplatný název.");
        }

        // Validate document-level tags (schema 4)
        var tagIds = new HashSet<Guid>();
        var tagNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (document.Tags is { } tags)
        {
            if (tags.Count > MaxTags) throw new InvalidDataException("Příliš mnoho štítků.");
            foreach (MemoirTag tag in tags)
            {
                if (tag is null) throw new InvalidDataException("Prázdný štítek.");
                Id(tag.Id);
                Name(tag.Name, true, MemoirTag.MaxName);
                if (tag.Name.Any(char.IsControl) || !tagNames.Add(tag.Name.Trim()))
                    throw new InvalidDataException("Neplatný nebo duplicitní název štítku.");
                if (!MemoirTag.Colors.Contains(tag.Color))
                    throw new InvalidDataException("Neplatná barva štítku.");
                tagIds.Add(tag.Id);
            }
        }

        // Validate custom templates (schema 4)
        if (document.Templates is { } templates)
        {
            if (templates.Count > MemoirTemplate.MaxCustom) throw new InvalidDataException("Příliš mnoho vlastních šablon.");
            foreach (MemoirTemplate tpl in templates)
            {
                if (tpl is null) throw new InvalidDataException("Prázdná šablona.");
                Id(tpl.Id);
                Name(tpl.Name, true, MemoirTemplate.MaxName);
                if (tpl.Description is null || tpl.Description.Length > MemoirTemplate.MaxDescription)
                    throw new InvalidDataException("Neplatný popis šablony.");
                if (!Enum.IsDefined(tpl.Mode)) throw new InvalidDataException("Neznámý režim šablony.");
                var localIds = new HashSet<Guid>();
                void LocalId(Guid id) { if (id == Guid.Empty || !localIds.Add(id)) throw new InvalidDataException("Duplicitní nebo chybějící ID v šabloně."); }
                foreach (MemoirNote note in tpl.Notes ?? throw new InvalidDataException("Chybí poznámky šablony."))
                    ValidateNote(note, LocalId, allowPinned: false);
            }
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
                if (!Enum.IsDefined(page.State)) throw new InvalidDataException("Neznámý stav stránky.");
                if (page.TagIds is { } pageTags)
                {
                    if (pageTags.Count > MemoirPage.MaxTags) throw new InvalidDataException("Příliš mnoho štítků na stránce.");
                    var seen = new HashSet<Guid>();
                    foreach (Guid tid in pageTags)
                        if (!tagIds.Contains(tid) || !seen.Add(tid)) throw new InvalidDataException("Neplatný nebo duplicitní štítek na stránce.");
                }
                if (page.Snapshots is { } snaps)
                {
                    if (snaps.Count > MemoirSnapshot.MaxPerPage) throw new InvalidDataException("Příliš mnoho verzí stránky.");
                    foreach (MemoirSnapshot snap in snaps)
                    {
                        if (snap is null) throw new InvalidDataException("Prázdná verze stránky.");
                        Id(snap.Id);
                        Name(snap.Title, true);
                        if (snap.Label is null || snap.Label.Length > MemoirSnapshot.MaxLabel)
                            throw new InvalidDataException("Neplatný popisek verze stránky.");
                        if (!Enum.IsDefined(snap.Mode)) throw new InvalidDataException("Neznámý režim verze stránky.");
                        var snapIds = new HashSet<Guid>();
                        void SnapId(Guid id) { if (id == Guid.Empty || !snapIds.Add(id)) throw new InvalidDataException("Duplicitní nebo chybějící ID ve verzi stránky."); }
                        long rtfSum = 0;
                        foreach (MemoirNote note in snap.Notes ?? throw new InvalidDataException("Chybí poznámky verze."))
                        {
                            ValidateNote(note, SnapId, allowPinned: false);
                            rtfSum += note.Rtf.Length;
                        }
                        if (rtfSum > MemoirSnapshot.MaxTotalRtf) throw new InvalidDataException("Verze stránky překračuje povolenou velikost.");
                    }
                }
                foreach (MemoirNote note in page.Notes ?? throw new InvalidDataException("Chybí poznámky."))
                    ValidateNote(note, Id, allowPinned: true);
            }
            HashSet<Guid> topics = [.. notebook.AllTopics().Select(page => page.Id)];
            if (notebook.Pages.Any(page => page.ParentId is { } parent && !topics.Contains(parent)))
                throw new InvalidDataException("Neplatné zařazení podstránky.");
        }
    }

    /// <summary>The pinned notes on active pages in document order (notebook, page, note) with their place.</summary>
    public IEnumerable<(MemoirNotebook Notebook, MemoirPage Page, MemoirNote Note)> PinnedNotes() =>
        Notebooks.SelectMany(notebook => notebook.Pages.Where(page => page.State == PageState.Active).SelectMany(page =>
            page.Notes.Where(note => note.Pinned).Select(note => (notebook, page, note))));

    /// <summary>The notebook and page of a note, or null when it no longer exists.</summary>
    public (MemoirNotebook Notebook, MemoirPage Page)? Locate(MemoirNote note)
    {
        foreach (MemoirNotebook notebook in Notebooks)
            foreach (MemoirPage page in notebook.Pages)
                if (page.Notes.Contains(note)) return (notebook, page);
        return null;
    }

    /// <summary>Finds a page by stable GUID anywhere in the document (including archive and trash).</summary>
    public (MemoirNotebook Notebook, MemoirPage Page)? FindPage(Guid pageId)
    {
        foreach (MemoirNotebook notebook in Notebooks)
            foreach (MemoirPage page in notebook.Pages)
                if (page.Id == pageId) return (notebook, page);
        return null;
    }

    /// <summary>Finds a note by stable GUID anywhere in the document (including archive and trash).</summary>
    public (MemoirNotebook Notebook, MemoirPage Page, MemoirNote Note)? FindNote(Guid noteId)
    {
        foreach (MemoirNotebook notebook in Notebooks)
            foreach (MemoirPage page in notebook.Pages)
                foreach (MemoirNote note in page.Notes)
                    if (note.Id == noteId) return (notebook, page, note);
        return null;
    }

    /// <summary>Where a search hit lies; <see cref="Note"/> is null for a notebook or page name.</summary>
    public sealed record Hit(MemoirNotebook Notebook, MemoirPage? Page, MemoirNote? Note, string Snippet, int Index);

    /// <summary>
    /// Case- and accent-insensitive search in notebook names, page titles, tag names, note titles and the plain note text
    /// (never in RTF control words). By default searches active pages only; archive/trash and filters are optional.
    /// </summary>
    public IReadOnlyList<Hit> Search(string query, int limit = 40, bool includeArchived = false, bool includeTrashed = false, Guid? tagId = null, bool favoritesOnly = false)
    {
        query = query.Trim();
        var hits = new List<Hit>();
        bool hasFilter = tagId is not null || favoritesOnly || includeArchived || includeTrashed;
        if (query.Length == 0 && !hasFilter) return hits;
        // The invariant comparison treats č, ř, š, ž as accented letters (Czech collation does not), so "zluty" finds "žlutý".
        CompareInfo compare = CultureInfo.InvariantCulture.CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        int Find(string? text) => text is null ? -1 : compare.IndexOf(text, query, options);
        var tagNamesById = (Tags ?? []).ToDictionary(t => t.Id, t => t.Name);

        foreach (MemoirNotebook notebook in Notebooks)
        {
            if (query.Length > 0 && tagId is null && !favoritesOnly && Find(notebook.Name) >= 0)
            {
                hits.Add(new(notebook, null, null, notebook.Name, -1));
                if (hits.Count >= limit) return hits;
            }
            foreach (MemoirPage page in notebook.Pages)
            {
                if (page.State == PageState.Archived && !includeArchived) continue;
                if (page.State == PageState.Trashed && !includeTrashed) continue;
                if (favoritesOnly && !page.Favorite) continue;
                if (tagId is { } wantedTag && (page.TagIds is null || !page.TagIds.Contains(wantedTag))) continue;

                if (query.Length == 0)
                {
                    hits.Add(new(notebook, page, null, page.Title, -1));
                    if (hits.Count >= limit) return hits;
                    continue;
                }

                bool pageHit = false;
                if (Find(page.Title) >= 0)
                {
                    hits.Add(new(notebook, page, null, page.Title, -1));
                    pageHit = true;
                }
                else if (page.TagIds is { Count: > 0 } pTags)
                {
                    foreach (Guid tid in pTags)
                    {
                        if (tagNamesById.TryGetValue(tid, out string? tName) && Find(tName) >= 0)
                        {
                            hits.Add(new(notebook, page, null, "#" + tName, -1));
                            pageHit = true;
                            break;
                        }
                    }
                }
                if (hits.Count >= limit) return hits;

                foreach (MemoirNote note in page.Notes)
                {
                    int index = Find(note.Text);
                    if (index >= 0) hits.Add(new(notebook, page, note, Snippet(note.Text, index), index));
                    else if (Find(note.Title) >= 0) hits.Add(new(notebook, page, note, note.Title!, -1));
                    if (hits.Count >= limit) return hits;
                }
                _ = pageHit;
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
