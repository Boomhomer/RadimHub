using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Backup;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.Memoir.Data;

/// <summary>A note in the backup, payload 1: exactly the fields of memoir.json schema 1 (MEM-02C).</summary>
public sealed record MemoirPortableNote(Guid Id, string Kind, string? Title, string Rtf, string Text, string? Color,
    int X, int Y, int Width, int Height,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Pinned = false);

public sealed record MemoirPortablePage(Guid Id, string Title, DateTimeOffset Modified, MemoirPortableNote[] Notes);

public sealed record MemoirPortableNotebook(Guid Id, string Name, MemoirPortablePage[] Pages);

/// <summary>Memoir in the backup, payload 1 (Memoir 0.1): the whole hierarchy with RTF, plain text, colour, place, size and pin.</summary>
public sealed record MemoirPortable(int SchemaVersion, MemoirPortableNotebook[] Notebooks);

/// <summary>A checklist item in the backup, payload 2.</summary>
public sealed record MemoirPortableItem(Guid Id, string Text, bool Done);

/// <summary>A note in the backup, payload 2: the fields of memoir.json schema 2 (MEM-EW).</summary>
public sealed record MemoirPortableNoteV2(Guid Id, string Kind, string? Title, string Rtf, string Text, string? Color,
    int X, int Y, int Width, int Height,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Pinned = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MemoirPortableItem[]? Items = null);

/// <summary>A page in the backup, payload 2; a missing mode is a board, a missing parent a topic.</summary>
public sealed record MemoirPortablePageV2(Guid Id, string Title, DateTimeOffset Modified, MemoirPortableNoteV2[] Notes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Mode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ParentId = null);

public sealed record MemoirPortableNotebookV2(Guid Id, string Name, MemoirPortablePageV2[] Pages);

/// <summary>Memoir in the backup, payload 2: payload 1 plus page modes, subpages and checklists.</summary>
public sealed record MemoirPortableV2(int SchemaVersion, MemoirPortableNotebookV2[] Notebooks);

/// <summary>The content of an image or a file in the backup, payload 3; the bytes are in <see cref="MemoirMediaTransfer"/>.</summary>
public sealed record MemoirPortableMedia(string Sha256, string Name, string Type, long Bytes, int Width, int Height, string Size);

/// <summary>A table in the backup, payload 3.</summary>
public sealed record MemoirPortableColumn(int Width, string Align);
public sealed record MemoirPortableTable(bool Header, MemoirPortableColumn[] Columns, string[][] Rows);

/// <summary>A note in the backup, payload 3: the fields of memoir.json schema 3 (MEM-RC).</summary>
public sealed record MemoirPortableNoteV3(Guid Id, string Kind, string? Title, string Rtf, string Text, string? Color,
    int X, int Y, int Width, int Height,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Pinned = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MemoirPortableItem[]? Items = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MemoirPortableMedia? Media = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Target = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Callout = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MemoirPortableTable? Table = null);

public sealed record MemoirPortablePageV3(Guid Id, string Title, DateTimeOffset Modified, MemoirPortableNoteV3[] Notes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Mode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ParentId = null);

public sealed record MemoirPortableNotebookV3(Guid Id, string Name, MemoirPortablePageV3[] Pages);

/// <summary>Memoir in the backup, payload 3: payload 2 plus images, files, links, callouts and tables.</summary>
public sealed record MemoirPortableV3(int SchemaVersion, MemoirPortableNotebookV3[] Notebooks);

/// <summary>A tag in the backup, payload 4 (MEM-KM).</summary>
public sealed record MemoirPortableTag(Guid Id, string Name, string Color);

/// <summary>A page version snapshot in the backup, payload 4 (MEM-KM).</summary>
public sealed record MemoirPortableSnapshot(Guid Id, DateTimeOffset Created, string Label, string Title, MemoirPortableNoteV3[] Notes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Mode = null);

/// <summary>A custom page template in the backup, payload 4 (MEM-KM).</summary>
public sealed record MemoirPortableTemplate(Guid Id, string Name, string Description, MemoirPortableNoteV3[] Notes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Mode = null);

public sealed record MemoirPortablePageV4(Guid Id, string Title, DateTimeOffset Modified, MemoirPortableNoteV3[] Notes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Mode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ParentId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Favorite = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid[]? TagIds = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? State = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? StateChanged = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? OriginalNotebookId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? OriginalParentId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MemoirPortableSnapshot[]? Snapshots = null);

public sealed record MemoirPortableNotebookV4(Guid Id, string Name, MemoirPortablePageV4[] Pages);

/// <summary>Memoir in the backup, payload 4: payload 3 plus tags, favorites, archive/trash, snapshots, internal links and custom templates.</summary>
public sealed record MemoirPortableV4(int SchemaVersion, MemoirPortableNotebookV4[] Notebooks,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MemoirPortableTag[]? Tags = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MemoirPortableTemplate[]? Templates = null);

/// <summary>
/// Backup and restore of Memoir without its UI (MEM-02C), like Calendar's: reading creates no folder or file, a missing
/// file is an empty Memoir, a damaged, newer or redirected file refuses the selection and is never replaced. The Home board
/// preference belongs to the Shell's appearance and travels with the Shell component. Payload 3 is always written; payloads 1
/// and 2 are read by their original contracts and converted on the single path <see cref="Decode"/>, for the backup check and the
/// restore. The payload holds no image data, so the notes stay in configuration backups and can be merged.
/// </summary>
public static class MemoirTransfer
{
    public const string TargetId = "memoir.notes";
    public const int PayloadVersion = 4, MinimumPayloadVersion = 1;

    private static readonly JsonSerializerOptions PayloadJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    public static string FilePath(string directory) => Path.Combine(directory, MemoirStore.FileName);

    public static BackupAdapter Backup(string directory) => BackupAdapter.Create<MemoirPortableV4>(BackupComponentIds.Memoir,
        PayloadVersion, _ => ValueTask.FromResult(ToPortable(Read(directory))), portable => ToDocument(portable), MinimumPayloadVersion, Upgrade);

    public static IRestoreTarget Restore(string directory) => new MemoirRestoreTarget(directory);

    /// <summary>The saved document, read only. A redirected or unsupported location is refused like a restore.</summary>
    public static MemoirDocument Read(string directory)
    {
        string path = FilePath(directory);
        LocalStoragePath.Require(path, ".write.lock");
        byte[]? bytes = new DocumentFile(path).Read().Bytes;
        return bytes is null ? new MemoirDocument() : MemoirDocument.FromJson(bytes);
    }

    private static string KindName(NoteKind kind) => kind switch
    {
        NoteKind.Sticky => "sticky", NoteKind.Checklist => "checklist", NoteKind.Image => "image",
        NoteKind.File => "file", NoteKind.Link => "link", NoteKind.Callout => "callout", NoteKind.Table => "table", _ => "text"
    };

    private static string SizeName(MediaSize size) => size switch { MediaSize.Small => "small", MediaSize.Full => "full", _ => "medium" };

    private static string CalloutName(CalloutKind kind) => kind switch
    {
        CalloutKind.Tip => "tip", CalloutKind.Warning => "warning", CalloutKind.Quote => "quote", CalloutKind.Decision => "decision", _ => "info"
    };

    private static string AlignName(CellAlign align) => align switch { CellAlign.Center => "center", CellAlign.Right => "right", _ => "left" };

    private static string StateName(PageState state) => state switch { PageState.Archived => "archived", PageState.Trashed => "trashed", _ => "active" };

    private static MemoirPortableNoteV3 ToPortableNote(MemoirNote note) => new(note.Id, KindName(note.Kind),
        note.Title, note.Rtf, note.Text, note.Color, note.X, note.Y, note.Width, note.Height, note.Pinned,
        note.Items is { } items ? [.. items.Select(item => new MemoirPortableItem(item.Id, item.Text, item.Done))] : null,
        note.Media is { } media ? new(media.Sha256, media.Name, media.Type, media.Bytes, media.Width, media.Height, SizeName(media.Size)) : null,
        note.Target, note.Callout is { } callout ? CalloutName(callout) : null,
        note.Table is { } table ? new(table.Header, [.. table.Columns.Select(column => new MemoirPortableColumn(column.Width, AlignName(column.Align)))], table.Rows) : null);

    public static MemoirPortableV4 ToPortable(MemoirDocument document) => new(MemoirDocument.Schema,
        [.. document.Notebooks.Select(notebook => new MemoirPortableNotebookV4(notebook.Id, notebook.Name,
            [.. notebook.Pages.Select(page => new MemoirPortablePageV4(page.Id, page.Title, page.Modified,
                [.. page.Notes.Select(ToPortableNote)],
                page.Mode == PageMode.Page ? "page" : null, page.ParentId, page.Favorite,
                page.TagIds is { Count: > 0 } ? [.. page.TagIds] : null,
                page.State == PageState.Active ? null : StateName(page.State),
                page.StateChanged, page.OriginalNotebookId, page.OriginalParentId,
                page.Snapshots is { Count: > 0 } snaps ? [.. snaps.Select(s => new MemoirPortableSnapshot(s.Id, s.Created, s.Label, s.Title,
                    [.. s.Notes.Select(ToPortableNote)], s.Mode == PageMode.Page ? "page" : null))] : null))]))],
        document.Tags is { Count: > 0 } tags ? [.. tags.Select(t => new MemoirPortableTag(t.Id, t.Name, t.Color))] : null,
        document.Templates is { Count: > 0 } tpls ? [.. tpls.Select(t => new MemoirPortableTemplate(t.Id, t.Name, t.Description,
            [.. t.Notes.Select(ToPortableNote)], t.Mode == PageMode.Page ? "page" : null))] : null);

    /// <summary>
    /// Converts payload 1, 2 or 3 to payload 4. An old payload is first read strictly by its original contract, so new fields and
    /// kinds never pass in it; the pages of payload 1 become topics shown as boards.
    /// </summary>
    public static JsonElement Upgrade(int version, JsonElement payload) => version switch
    {
        1 => UpgradeThird(UpgradeSecond(UpgradeFirst(payload))),
        2 => UpgradeThird(UpgradeSecond(payload)),
        3 => UpgradeThird(payload),
        _ => throw new InvalidDataException("Nepodporovaná verze zálohy Memoiru.")
    };

    private static JsonElement UpgradeThird(JsonElement payload)
    {
        MemoirPortableV3 original = payload.Deserialize<MemoirPortableV3>(PayloadJson)
            ?? throw new InvalidDataException("Záloha Memoiru neobsahuje data.");
        if (original.SchemaVersion != 3) throw new InvalidDataException("Záloha Memoiru uvádí nepodporované schéma.");
        if (original.Notebooks is null || original.Notebooks.Any(notebook => notebook?.Pages is null ||
            notebook.Pages.Any(page => page?.Notes is null || page.Notes.Any(note => note is null
                || (note.Kind == "link" && MemoirTarget.IsInternal(note.Target))))))
            throw new InvalidDataException(InvalidContent);
        var upgraded = new MemoirPortableV4(MemoirDocument.Schema, [.. original.Notebooks.Select(notebook => new MemoirPortableNotebookV4(notebook.Id, notebook.Name,
            [.. notebook.Pages.Select(page => new MemoirPortablePageV4(page.Id, page.Title, page.Modified, page.Notes, page.Mode, page.ParentId))]))]);
        return JsonSerializer.SerializeToElement(upgraded, PayloadJson);
    }

    private static JsonElement UpgradeSecond(JsonElement payload)
    {
        MemoirPortableV2 original = payload.Deserialize<MemoirPortableV2>(PayloadJson)
            ?? throw new InvalidDataException("Záloha Memoiru neobsahuje data.");
        if (original.SchemaVersion != 2) throw new InvalidDataException("Záloha Memoiru uvádí nepodporované schéma.");
        if (original.Notebooks is null || original.Notebooks.Any(notebook => notebook?.Pages is null ||
            notebook.Pages.Any(page => page?.Notes is null || page.Notes.Any(note => note?.Kind is not ("text" or "sticky" or "checklist")))))
            throw new InvalidDataException(InvalidContent);
        var upgraded = new MemoirPortableV3(3, [.. original.Notebooks.Select(notebook => new MemoirPortableNotebookV3(notebook.Id, notebook.Name,
            [.. notebook.Pages.Select(page => new MemoirPortablePageV3(page.Id, page.Title, page.Modified,
                [.. page.Notes.Select(note => new MemoirPortableNoteV3(note.Id, note.Kind, note.Title, note.Rtf, note.Text, note.Color,
                    note.X, note.Y, note.Width, note.Height, note.Pinned, note.Items))], page.Mode, page.ParentId))]))]);
        return JsonSerializer.SerializeToElement(upgraded, PayloadJson);
    }

    private static JsonElement UpgradeFirst(JsonElement payload)
    {
        MemoirPortable original = payload.Deserialize<MemoirPortable>(PayloadJson)
            ?? throw new InvalidDataException("Záloha Memoiru neobsahuje data.");
        if (original.SchemaVersion != MemoirDocument.OriginalSchema) throw new InvalidDataException("Záloha Memoiru uvádí nepodporované schéma.");
        if (original.Notebooks is null || original.Notebooks.Any(notebook => notebook?.Pages is null ||
            notebook.Pages.Any(page => page?.Notes is null || page.Notes.Any(note => note?.Kind is not ("text" or "sticky")))))
            throw new InvalidDataException(InvalidContent);
        var upgraded = new MemoirPortableV2(2, [.. original.Notebooks.Select(notebook => new MemoirPortableNotebookV2(notebook.Id, notebook.Name,
            [.. notebook.Pages.Select(page => new MemoirPortablePageV2(page.Id, page.Title, page.Modified,
                [.. page.Notes.Select(note => new MemoirPortableNoteV2(note.Id, note.Kind, note.Title, note.Rtf, note.Text, note.Color,
                    note.X, note.Y, note.Width, note.Height, note.Pinned))]))]))]);
        return JsonSerializer.SerializeToElement(upgraded, PayloadJson);
    }

    /// <summary>The validated document of a payload 1 to 4; anything else is refused.</summary>
    public static MemoirDocument Decode(int version, JsonElement payload)
    {
        JsonElement current = version switch
        {
            PayloadVersion => payload,
            >= MinimumPayloadVersion and < PayloadVersion => Upgrade(version, payload),
            _ => throw new InvalidDataException("Nepodporovaná verze zálohy Memoiru.")
        };
        MemoirPortableV4 portable = current.Deserialize<MemoirPortableV4>(PayloadJson)
            ?? throw new InvalidDataException("Záloha Memoiru neobsahuje data.");
        return ToDocument(portable);
    }

    private const string InvalidContent = "Záloha Memoiru neobsahuje platný seznam bloků, stránek a poznámek.";

    private static MemoirNote FromPortableNote(MemoirPortableNoteV3 note)
    {
        if (note is null || note.Items?.Any(item => item is null) == true ||
            note.Table is { } tbl && (tbl.Columns is null || tbl.Columns.Any(column => column is null)))
            throw new InvalidDataException(InvalidContent);
        return new MemoirNote
        {
            Id = note.Id, Title = note.Title, Rtf = note.Rtf, Text = note.Text, Color = note.Color,
            X = note.X, Y = note.Y, Width = note.Width, Height = note.Height, Pinned = note.Pinned,
            Items = note.Items is { } items ? [.. items.Select(item => new MemoirItem { Id = item.Id, Text = item.Text, Done = item.Done })] : null,
            Media = note.Media is { } media ? new(media.Sha256, media.Name, media.Type, media.Bytes, media.Width, media.Height, media.Size switch
            {
                "small" => MediaSize.Small, "medium" => MediaSize.Medium, "full" => MediaSize.Full,
                _ => throw new InvalidDataException("Záloha Memoiru obsahuje neznámou velikost obrázku.")
            }) : null,
            Target = note.Target,
            Callout = note.Callout switch
            {
                null => null, "info" => CalloutKind.Info, "tip" => CalloutKind.Tip, "warning" => CalloutKind.Warning, "quote" => CalloutKind.Quote, "decision" => CalloutKind.Decision,
                _ => throw new InvalidDataException("Záloha Memoiru obsahuje neznámý druh rámečku.")
            },
            Table = note.Table is { } table ? new(table.Header, [.. table.Columns.Select(column => new MemoirColumn(column.Width, column.Align switch
            {
                "left" => CellAlign.Left, "center" => CellAlign.Center, "right" => CellAlign.Right,
                _ => throw new InvalidDataException("Záloha Memoiru obsahuje neznámé zarovnání sloupce.")
            }))], table.Rows) : null,
            Kind = note.Kind switch
            {
                "text" => NoteKind.Text, "sticky" => NoteKind.Sticky, "checklist" => NoteKind.Checklist, "image" => NoteKind.Image,
                "file" => NoteKind.File, "link" => NoteKind.Link, "callout" => NoteKind.Callout, "table" => NoteKind.Table,
                _ => throw new InvalidDataException("Záloha Memoiru obsahuje neznámý typ poznámky.")
            }
        };
    }

    private static PageMode ParseMode(string? mode) => mode switch
    {
        null or "board" => PageMode.Board,
        "page" => PageMode.Page,
        _ => throw new InvalidDataException("Záloha Memoiru obsahuje neznámý režim stránky.")
    };

    private static PageState ParseState(string? state) => state switch
    {
        null or "active" => PageState.Active,
        "archived" => PageState.Archived,
        "trashed" => PageState.Trashed,
        _ => throw new InvalidDataException("Záloha Memoiru obsahuje neznámý stav stránky.")
    };

    public static MemoirDocument ToDocument(MemoirPortableV4 portable)
    {
        if (portable.SchemaVersion != MemoirDocument.Schema) throw new InvalidDataException("Záloha Memoiru uvádí nepodporované schéma.");
        if (portable.Notebooks is null || portable.Notebooks.Any(notebook => notebook?.Pages is null ||
            notebook.Pages.Any(page => page?.Notes is null)))
            throw new InvalidDataException(InvalidContent);
        if (portable.Tags?.Any(t => t is null) == true || portable.Templates?.Any(t => t is null || t.Notes is null) == true)
            throw new InvalidDataException(InvalidContent);

        var document = new MemoirDocument
        {
            Tags = portable.Tags is { Length: > 0 } tags ? [.. tags.Select(t => new MemoirTag { Id = t.Id, Name = t.Name, Color = t.Color })] : null,
            Templates = portable.Templates is { Length: > 0 } tpls ? [.. tpls.Select(t => new MemoirTemplate
            {
                Id = t.Id, Name = t.Name, Description = t.Description, Mode = ParseMode(t.Mode),
                Notes = [.. t.Notes.Select(FromPortableNote)]
            })] : null,
            Notebooks = [.. portable.Notebooks.Select(notebook => new MemoirNotebook
            {
                Id = notebook.Id, Name = notebook.Name,
                Pages = [.. notebook.Pages.Select(page => new MemoirPage
                {
                    Id = page.Id, Title = page.Title, Modified = page.Modified, ParentId = page.ParentId,
                    Mode = ParseMode(page.Mode),
                    Favorite = page.Favorite,
                    TagIds = page.TagIds is { Length: > 0 } ? [.. page.TagIds] : null,
                    State = ParseState(page.State),
                    StateChanged = page.StateChanged,
                    OriginalNotebookId = page.OriginalNotebookId,
                    OriginalParentId = page.OriginalParentId,
                    Snapshots = page.Snapshots is { Length: > 0 } snaps ? [.. snaps.Select(s =>
                    {
                        if (s is null || s.Notes is null) throw new InvalidDataException(InvalidContent);
                        return new MemoirSnapshot
                        {
                            Id = s.Id, Created = s.Created, Label = s.Label, Title = s.Title,
                            Mode = ParseMode(s.Mode), Notes = [.. s.Notes.Select(FromPortableNote)]
                        };
                    })] : null,
                    Notes = [.. page.Notes.Select(FromPortableNote)]
                })]
            })]
        };
        MemoirDocument.Validate(document);
        MemoirDocument.DeriveTexts(document);
        return document;
    }
}

/// <summary>
/// The restore plan of Memoir. Replace takes the backup as it is (IDs, order, places and pins). Merge works per notebook and
/// deletes nothing: a notebook only in the backup is added after the local ones, an identical one stays, a different one with
/// the same ID is a conflict the user decides (keep the local or use the backup's notebook). A merge whose result would carry
/// one ID twice (for example a page moved to another notebook since the backup) is refused; Replace stays available.
/// </summary>
public static class MemoirRestorePlanner
{
    public static (MemoirDocument Candidate, IReadOnlyList<RestoreChange> Changes, IReadOnlyList<RestoreConflict> Conflicts) Plan(
        string targetId, MemoirDocument local, MemoirDocument incoming, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions)
    {
        var conflicts = new List<RestoreConflict>();
        List<MemoirNotebook> result;
        List<MemoirTag>? mergedTags;
        List<MemoirTemplate>? mergedTemplates;
        if (mode == RestoreMode.Replace)
        {
            result = [.. incoming.Notebooks];
            mergedTags = incoming.Tags is { Count: > 0 } ? [.. incoming.Tags] : null;
            mergedTemplates = incoming.Templates is { Count: > 0 } ? [.. incoming.Templates] : null;
        }
        else
        {
            var decisions = resolutions.ToDictionary(resolution => resolution.Key);
            result = [.. local.Notebooks];
            foreach (MemoirNotebook notebook in incoming.Notebooks)
            {
                int index = result.FindIndex(existing => existing.Id == notebook.Id);
                if (index < 0) { result.Add(notebook); continue; }
                if (Same(result[index], notebook)) continue;
                var key = new ConflictKey(targetId, notebook.Id, RestoreConflictKind.Identity);
                switch (decisions.GetValueOrDefault(key)?.Choice)
                {
                    case RestoreChoice.KeepLocal: break;
                    case RestoreChoice.UseIncoming: result[index] = notebook; break;
                    default: conflicts.Add(new(key, $"Blok „{notebook.Name}“ se stejným ID má v záloze jiný obsah.")); break;
                }
            }
            var tagList = new List<MemoirTag>(local.Tags ?? []);
            foreach (MemoirTag t in incoming.Tags ?? [])
                if (tagList.All(e => e.Id != t.Id && !string.Equals(e.Name.Trim(), t.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
                    tagList.Add(t);
            // Remap any incoming page TagIds whose name matched a local tag with a different ID
            var localTagByName = tagList.ToDictionary(t => t.Name.Trim(), t => t.Id, StringComparer.OrdinalIgnoreCase);
            var incomingTagById = (incoming.Tags ?? []).ToDictionary(t => t.Id, t => t.Name.Trim());
            var validTagIds = tagList.Select(t => t.Id).ToHashSet();
            foreach (MemoirPage page in result.SelectMany(n => n.Pages))
            {
                if (page.TagIds is not { Count: > 0 }) continue;
                var mapped = new List<Guid>(page.TagIds.Count);
                foreach (Guid tid in page.TagIds)
                {
                    Guid resolved = validTagIds.Contains(tid) ? tid
                        : incomingTagById.TryGetValue(tid, out string? name) && localTagByName.TryGetValue(name, out Guid localId) ? localId
                        : Guid.Empty;
                    if (resolved != Guid.Empty && !mapped.Contains(resolved)) mapped.Add(resolved);
                }
                page.TagIds = mapped.Count > 0 ? mapped : null;
            }
            mergedTags = tagList.Count > 0 ? tagList : null;

            var tplList = new List<MemoirTemplate>(local.Templates ?? []);
            foreach (MemoirTemplate tpl in incoming.Templates ?? [])
                if (tplList.All(e => e.Id != tpl.Id)) tplList.Add(tpl);
            mergedTemplates = tplList.Count > 0 ? tplList : null;
        }
        var candidate = new MemoirDocument { Notebooks = result, Tags = mergedTags, Templates = mergedTemplates };
        try { MemoirDocument.Validate(candidate); }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException("Sloučení poznámek Memoiru by vytvořilo duplicitní položky (například stránku přesunutou do " +
                "jiného bloku). Použijte nahrazení, nebo obnovu zrušte.", error);
        }
        var changes = local.Notebooks.Select(notebook => notebook.Id).Union(result.Select(notebook => notebook.Id)).Select(id =>
        {
            MemoirNotebook? before = local.Notebooks.FirstOrDefault(n => n.Id == id), after = result.FirstOrDefault(n => n.Id == id);
            var kind = before is null ? RestoreChangeKind.Added : after is null ? RestoreChangeKind.Removed :
                Same(before, after) ? RestoreChangeKind.Preserved : RestoreChangeKind.Changed;
            return new RestoreChange(id, kind, before is null ? null : Describe(before), after is null ? null : Describe(after));
        }).ToArray();
        return (candidate, changes, conflicts);
    }

    internal static bool Same(MemoirNotebook a, MemoirNotebook b) =>
        JsonSerializer.Serialize(MemoirTransfer.ToPortable(new() { Notebooks = [a] })) ==
        JsonSerializer.Serialize(MemoirTransfer.ToPortable(new() { Notebooks = [b] }));

    internal static string Describe(MemoirNotebook notebook)
    {
        int notes = notebook.Pages.Sum(page => page.Notes.Count), pinned = notebook.Pages.Sum(page => page.Notes.Count(note => note.Pinned));
        return $"Blok {notebook.Name} · stránky {notebook.Pages.Count} · poznámky {notes}" + (pinned > 0 ? $" · na Domů {pinned}" : "");
    }
}

internal sealed class MemoirRestoreTarget(string directory)
    : DocumentRestoreTarget(BackupComponentIds.Memoir, MemoirTransfer.TargetId, MemoirTransfer.FilePath(directory))
{
    public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
        PathRemapper paths)
    {
        var (revision, bytes) = ReadCurrent();
        MemoirDocument local;
        try { local = bytes is null ? new MemoirDocument() : MemoirDocument.FromJson(bytes); }
        catch (Exception error) when (error is JsonException or InvalidDataException or MemoirSchemaException)
        {
            throw new InvalidDataException("Místní poznámky Memoiru nelze bezpečně přečíst. Obnova je nepřepíše.", error);
        }
        MemoirDocument incoming = MemoirTransfer.Decode(input.PayloadVersion, input.Payload);
        var plan = MemoirRestorePlanner.Plan(TargetId, local, incoming, mode, resolutions);
        return new(revision, plan.Candidate.ToJson(), plan.Changes, plan.Conflicts);
    }

    protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) => MemoirDocument.FromJson(candidate);
}
