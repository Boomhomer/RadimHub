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

/// <summary>Memoir in the backup, payload 1: the whole hierarchy with RTF, plain text, colour, place, size and pin.</summary>
public sealed record MemoirPortable(int SchemaVersion, MemoirPortableNotebook[] Notebooks);

/// <summary>
/// Backup and restore of Memoir without its UI (MEM-02C), like Calendar's: reading creates no folder or file, a missing
/// file is an empty Memoir, a damaged, newer or redirected file refuses the selection and is never replaced. The Home board
/// preference belongs to the Shell's appearance and travels with the Shell component.
/// </summary>
public static class MemoirTransfer
{
    public const string TargetId = "memoir.notes";
    public const int PayloadVersion = 1;

    private static readonly JsonSerializerOptions PayloadJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    public static string FilePath(string directory) => Path.Combine(directory, MemoirStore.FileName);

    public static BackupAdapter Backup(string directory) => BackupAdapter.Create<MemoirPortable>(BackupComponentIds.Memoir,
        PayloadVersion, _ => ValueTask.FromResult(ToPortable(Read(directory))), portable => ToDocument(portable));

    public static IRestoreTarget Restore(string directory) => new MemoirRestoreTarget(directory);

    /// <summary>The saved document, read only. A redirected or unsupported location is refused like a restore.</summary>
    public static MemoirDocument Read(string directory)
    {
        string path = FilePath(directory);
        LocalStoragePath.Require(path, ".write.lock");
        byte[]? bytes = new DocumentFile(path).Read().Bytes;
        return bytes is null ? new MemoirDocument() : MemoirDocument.FromJson(bytes);
    }

    public static MemoirPortable ToPortable(MemoirDocument document) => new(MemoirDocument.Schema,
        [.. document.Notebooks.Select(notebook => new MemoirPortableNotebook(notebook.Id, notebook.Name,
            [.. notebook.Pages.Select(page => new MemoirPortablePage(page.Id, page.Title, page.Modified,
                [.. page.Notes.Select(note => new MemoirPortableNote(note.Id, note.Kind == NoteKind.Sticky ? "sticky" : "text",
                    note.Title, note.Rtf, note.Text, note.Color, note.X, note.Y, note.Width, note.Height, note.Pinned))]))]))]);

    /// <summary>The validated document of a payload 1; anything outside schema 1 is refused.</summary>
    public static MemoirDocument Decode(int version, JsonElement payload)
    {
        if (version != PayloadVersion) throw new InvalidDataException("Nepodporovaná verze zálohy Memoiru.");
        MemoirPortable portable = payload.Deserialize<MemoirPortable>(PayloadJson)
            ?? throw new InvalidDataException("Záloha Memoiru neobsahuje data.");
        return ToDocument(portable);
    }

    public static MemoirDocument ToDocument(MemoirPortable portable)
    {
        if (portable.SchemaVersion != MemoirDocument.Schema) throw new InvalidDataException("Záloha Memoiru uvádí nepodporované schéma.");
        if (portable.Notebooks is null || portable.Notebooks.Any(notebook => notebook?.Pages is null ||
            notebook.Pages.Any(page => page?.Notes is null || page.Notes.Any(note => note is null))))
            throw new InvalidDataException("Záloha Memoiru neobsahuje platný seznam bloků, stránek a poznámek.");
        var document = new MemoirDocument
        {
            Notebooks = [.. portable.Notebooks.Select(notebook => new MemoirNotebook
            {
                Id = notebook.Id, Name = notebook.Name,
                Pages = [.. notebook.Pages.Select(page => new MemoirPage
                {
                    Id = page.Id, Title = page.Title, Modified = page.Modified,
                    Notes = [.. page.Notes.Select(note => new MemoirNote
                    {
                        Id = note.Id, Title = note.Title, Rtf = note.Rtf, Text = note.Text, Color = note.Color,
                        X = note.X, Y = note.Y, Width = note.Width, Height = note.Height, Pinned = note.Pinned,
                        Kind = note.Kind switch
                        {
                            "text" => NoteKind.Text, "sticky" => NoteKind.Sticky,
                            _ => throw new InvalidDataException("Záloha Memoiru obsahuje neznámý typ poznámky.")
                        }
                    })]
                })]
            })]
        };
        MemoirDocument.Validate(document);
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
        if (mode == RestoreMode.Replace) result = [.. incoming.Notebooks];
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
        }
        var candidate = new MemoirDocument { Notebooks = result };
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
