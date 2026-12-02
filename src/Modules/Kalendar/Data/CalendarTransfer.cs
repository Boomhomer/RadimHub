using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Backup;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.Kalendar.Data;

/// <summary>Přenosná podoba poznámky. Obsahuje výslovně vybraná pole schématu 1.</summary>
public sealed record CalendarPortableNote(Guid Id, long Sequence, string Text, string From, string To, string Kind);

/// <summary>Přenosná podoba kalendáře, payload verze 1.</summary>
public sealed record CalendarPortable(long NextSequence, CalendarPortableNote[] Notes);

/// <summary>
/// Záloha a obnova Kalendáře bez otevření UI. Čtení nezakládá složku ani soubor.
/// Chybějící soubor je platný prázdný kalendář, poškozená nebo neznámá data výběr odmítnou.
/// </summary>
public static class CalendarTransfer
{
    public const string TargetId = "kalendar.calendar";
    public const int PayloadVersion = 1;

    internal static readonly JsonSerializerOptions PayloadJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    public static string FilePath(string directory) => Path.Combine(directory, CalendarStore.FileName);

    public static BackupAdapter Backup(string directory) => BackupAdapter.Create(BackupComponentIds.Kalendar, PayloadVersion,
        _ => ValueTask.FromResult(ToPortable(Read(directory))), portable => ToDocument(portable));

    public static IRestoreTarget Restore(string directory) => new CalendarRestoreTarget(directory);

    /// <summary>Čistě čtecí přístup k dokumentu. Přesměrované nebo nepodporované umístění odmítne stejně jako obnova.</summary>
    public static CalendarDocument Read(string directory)
    {
        string path = FilePath(directory);
        LocalStoragePath.Require(path, ".write.lock");
        var snapshot = new DocumentFile(path).Read();
        return snapshot.Bytes is { } bytes ? CalendarDocument.FromJson(bytes) : CalendarDocument.Empty;
    }

    public static CalendarPortable ToPortable(CalendarDocument document) => new(document.NextSequence,
        document.Notes.Select(note => new CalendarPortableNote(note.Id, note.Sequence, note.Text,
            note.From.ToString(CalendarDocument.DateFormat, CultureInfo.InvariantCulture),
            note.To.ToString(CalendarDocument.DateFormat, CultureInfo.InvariantCulture),
            CalendarDocument.KindName(note.Kind))).ToArray());

    public static CalendarDocument ToDocument(CalendarPortable portable)
    {
        if (portable.Notes is null || portable.Notes.Any(note => note is null || note.Text is null))
            throw new InvalidDataException("Záloha kalendáře neobsahuje platný seznam poznámek.");
        return CalendarDocument.Create(portable.Notes.Select(note =>
            new CalendarNote(note.Id, note.Sequence, note.Text, Date(note.From), Date(note.To),
                CalendarDocument.ParseKind(note.Kind))), portable.NextSequence);
    }

    private static DateOnly Date(string? text) =>
        DateOnly.TryParseExact(text, CalendarDocument.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date)
            ? date : throw new InvalidDataException("Záloha kalendáře obsahuje neplatné datum.");
}

/// <summary>Výsledek plánu obnovy Kalendáře.</summary>
public sealed record CalendarRestorePlan(CalendarDocument Candidate, IReadOnlyList<RestoreChange> Changes,
    IReadOnlyList<RestoreConflict> Conflicts);

/// <summary>
/// Pravidla nahrazení a sloučení. Nahrazení zachová ID, pořadí i nextSequence zálohy.
/// Sloučení nic nemaže, zachová místní pořadí a nové záznamy přidá v jejich původním
/// relativním pořadí za místní posloupnost. Obsazená nebo starší čísla se přidělí z volného
/// rozsahu a přečíslování je vidět v náhledu.
/// </summary>
public static class CalendarRestorePlanner
{
    public static CalendarRestorePlan Plan(string targetId, CalendarDocument local, CalendarDocument incoming,
        RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions)
    {
        var renumbered = new Dictionary<Guid, long>();
        var conflicts = new List<RestoreConflict>();
        CalendarDocument candidate;
        if (mode == RestoreMode.Replace) candidate = incoming;
        else
        {
            var decisions = resolutions.ToDictionary(resolution => resolution.Key);
            var kept = local.Notes.ToList();
            var appended = new List<CalendarNote>();
            var used = local.Notes.Select(note => note.Id).Concat(incoming.Notes.Select(note => note.Id)).ToHashSet();
            foreach (CalendarNote note in incoming.Notes)
            {
                CalendarNote? existing = local.Find(note.Id);
                if (existing is null) { appended.Add(note); continue; }
                if (SameContent(existing, note)) continue;
                var key = new ConflictKey(targetId, note.Id, RestoreConflictKind.Identity);
                var resolution = decisions.GetValueOrDefault(key);
                switch (resolution?.Choice)
                {
                    case RestoreChoice.KeepLocal:
                        break;
                    case RestoreChoice.UseIncoming:
                        // Místní pořadí zůstává, převezme se jen obsah.
                        kept[kept.FindIndex(item => item.Id == note.Id)] =
                            existing with { Text = note.Text, From = note.From, To = note.To, Kind = note.Kind };
                        break;
                    case RestoreChoice.CopyIncoming when resolution.Id is Guid copy && copy != Guid.Empty && used.Add(copy):
                        appended.Add(note with { Id = copy });
                        break;
                    default:
                        conflicts.Add(new(key, "Poznámka se stejným ID má v záloze jiný obsah."));
                        break;
                }
            }

            long next = local.NextSequence;
            var placed = new List<CalendarNote>(appended.Count);
            try
            {
                foreach (CalendarNote note in appended)
                {
                    long sequence = Math.Max(next, note.Sequence);
                    next = checked(sequence + 1);
                    if (sequence != note.Sequence) renumbered[note.Id] = note.Sequence;
                    placed.Add(note with { Sequence = sequence });
                }
            }
            catch (OverflowException)
            {
                throw new InvalidDataException("Pořadí poznámek by přeteklo. Sloučení nelze bezpečně provést.");
            }
            candidate = CalendarDocument.Create(kept.Concat(placed), Math.Max(next, incoming.NextSequence));
        }

        var changes = local.Notes.Select(note => note.Id).Union(candidate.Notes.Select(note => note.Id)).Select(id =>
        {
            CalendarNote? before = local.Find(id), after = candidate.Find(id);
            var kind = before is null ? RestoreChangeKind.Added : after is null ? RestoreChangeKind.Removed :
                before == after ? RestoreChangeKind.Preserved : RestoreChangeKind.Changed;
            string? afterName = after is null ? null : Describe(after) +
                (renumbered.TryGetValue(id, out long original) ? $" · pořadí {original} → {after.Sequence}" : "");
            return new RestoreChange(id, kind, before is null ? null : Describe(before), afterName);
        }).ToArray();
        return new(candidate, changes, conflicts.ToArray());
    }

    private static bool SameContent(CalendarNote a, CalendarNote b) =>
        a.Text == b.Text && a.From == b.From && a.To == b.To && a.Kind == b.Kind;

    private static string Describe(CalendarNote note) =>
        note.From.ToString(CalendarDocument.DateFormat, CultureInfo.InvariantCulture) +
        (note.IsMultiDay ? "–" + note.To.ToString(CalendarDocument.DateFormat, CultureInfo.InvariantCulture) : "") +
        " · " + NoteRules.Label(note.Kind) + " · " + note.Text;
}

internal sealed class CalendarRestoreTarget(string directory)
    : DocumentRestoreTarget(BackupComponentIds.Kalendar, CalendarTransfer.TargetId, CalendarTransfer.FilePath(directory))
{
    public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
        PathRemapper paths)
    {
        var (revision, bytes) = ReadCurrent();
        CalendarDocument local;
        try { local = bytes is null ? CalendarDocument.Empty : CalendarDocument.FromJson(bytes); }
        catch (Exception error) when (error is JsonException or InvalidDataException or UnknownSchemaException)
        {
            throw new InvalidDataException("Místní kalendář nelze bezpečně přečíst. Obnova ho nepřepíše.", error);
        }
        var portable = input.Payload.Deserialize<CalendarPortable>(CalendarTransfer.PayloadJson)
            ?? throw new InvalidDataException("Záloha kalendáře neobsahuje data.");
        var plan = CalendarRestorePlanner.Plan(TargetId, local, CalendarTransfer.ToDocument(portable), mode, resolutions);
        return new(revision, plan.Candidate.ToJson(), plan.Changes, plan.Conflicts);
    }

    protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) => CalendarDocument.FromJson(candidate.ToArray());
}
