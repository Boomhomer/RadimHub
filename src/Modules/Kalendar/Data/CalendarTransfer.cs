using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Backup;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.Kalendar.Data;

/// <summary>Přenosná podoba poznámky, payload verze 1. Obsahuje výslovně vybraná pole schématu 1; nové údaje nepřijímá.</summary>
public sealed record CalendarPortableNote(Guid Id, long Sequence, string Text, string From, string To, string Kind);

/// <summary>Přenosná podoba kalendáře, payload verze 1 (zálohy do Calendaru 0.4.0).</summary>
public sealed record CalendarPortable(long NextSequence, CalendarPortableNote[] Notes);

/// <summary>Přenosná podoba záznamu, payload verze 2 (RH-077): navíc volitelný čas (start + délka) a podrobnosti.</summary>
public sealed record CalendarPortableNoteV2(Guid Id, long Sequence, string Text, string From, string To, string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Start = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DurationMinutes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Detail = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool AllDay = false);

/// <summary>
/// Preference rozložení v záloze. <see cref="State"/>: „saved“ (s hodnotou), „default“ (soubor neexistoval)
/// nebo „unreadable“ (soubor byl nečitelný a do zálohy se nedostal; náhled obnovy to uvádí).
/// </summary>
public sealed record CalendarPortableLayout(string State,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? WeekPercent = null)
{
    public const string Saved = "saved", Default = "default", Unreadable = "unreadable";
}

/// <summary>
/// Přenosná podoba kalendáře, payload verze 2. <see cref="SchemaVersion"/> je schéma dokumentu (1 nebo 2),
/// aby se při nahrazení neztratilo. <see cref="Layout"/> chybí u payloadu převedeného z verze 1.
/// </summary>
public sealed record CalendarPortableV2(int SchemaVersion, long NextSequence, CalendarPortableNoteV2[] Notes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CalendarPortableLayout? Layout = null);

/// <summary>
/// Záloha a obnova Kalendáře bez otevření UI. Čtení nezakládá složku ani soubor.
/// Chybějící soubor je platný prázdný kalendář, poškozená nebo neznámá data výběr odmítnou.
/// Payload verze 2 (RH-077) se zapisuje vždy; verze 1 se čte a jedinou cestou <see cref="Decode"/>
/// převádí na verzi 2 pro validaci zálohy i pro obnovu. Payload 1 se validuje podle původního kontraktu.
/// </summary>
public static class CalendarTransfer
{
    public const string TargetId = "kalendar.calendar";
    public const string LayoutTargetId = "kalendar.workspace";
    public const int PayloadVersion = 2;
    public const int MinimumPayloadVersion = 1;

    internal static readonly JsonSerializerOptions PayloadJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    public static string FilePath(string directory) => Path.Combine(directory, CalendarStore.FileName);

    /// <summary>
    /// SPB-V2-07B-INT-2: true only for the refusal of an unreadable target workspace.json (CAL-R09), the one case in which
    /// a caller may offer a new plan that leaves the layout unchanged (<see cref="LayoutTargetId"/>). Any other error is false.
    /// </summary>
    public static bool IsLayoutUnavailable(Exception error) =>
        error is InvalidDataException { Message: CalendarLayoutRestoreTarget.Unavailable };

    public static BackupAdapter Backup(string directory) => BackupAdapter.Create<CalendarPortableV2>(BackupComponentIds.Kalendar, PayloadVersion,
        _ => ValueTask.FromResult(ToPortable(Read(directory), ReadLayout(directory))), Validate, MinimumPayloadVersion, Upgrade,
        portable => portable.Layout?.State == CalendarPortableLayout.Unreadable
            ? [new("calendar.layout.unreadable", LayoutTargetId)] : []);

    /// <summary>Cíl obnovy poznámek (calendar.json).</summary>
    public static IRestoreTarget Restore(string directory) => new CalendarRestoreTarget(directory);

    /// <summary>Oba cíle obnovy Calendaru: poznámky a preference rozložení (workspace.json).</summary>
    public static IReadOnlyList<IRestoreTarget> RestoreTargets(string directory) =>
        [new CalendarRestoreTarget(directory), new CalendarLayoutRestoreTarget(directory)];

    /// <summary>Čistě čtecí přístup k dokumentu. Přesměrované nebo nepodporované umístění odmítne stejně jako obnova.</summary>
    public static CalendarDocument Read(string directory)
    {
        string path = FilePath(directory);
        LocalStoragePath.Require(path, ".write.lock");
        var snapshot = new DocumentFile(path).Read();
        return snapshot.Bytes is { } bytes ? CalendarDocument.FromJson(bytes) : CalendarDocument.Empty;
    }

    /// <summary>
    /// Preference pro zálohu. Nečitelný soubor zálohu poznámek nezastaví: v payloadu je označený jako
    /// „unreadable“ bez hodnoty, nikdy jako úspěšně zálohovaná preference.
    /// </summary>
    public static CalendarPortableLayout ReadLayout(string directory)
    {
        try
        {
            string path = CalendarLayoutStore.PathOf(directory);
            LocalStoragePath.Require(path, ".write.lock");
            byte[]? bytes = new DocumentFile(path).Read().Bytes;
            return bytes is null ? new(CalendarPortableLayout.Default)
                : new(CalendarPortableLayout.Saved, CalendarLayoutStore.Decode(bytes).WeekPercent);
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or
            NotSupportedException or System.Security.SecurityException)
        {
            return new(CalendarPortableLayout.Unreadable);
        }
    }

    public static CalendarPortableV2 ToPortable(CalendarDocument document, CalendarPortableLayout? layout = null) =>
        new(document.Schema, document.NextSequence, document.Notes.Select(note => new CalendarPortableNoteV2(note.Id, note.Sequence, note.Text,
            note.From.ToString(CalendarDocument.DateFormat, CultureInfo.InvariantCulture),
            note.To.ToString(CalendarDocument.DateFormat, CultureInfo.InvariantCulture),
            CalendarDocument.KindName(note.Kind),
            note.Time is { } time ? CalendarDocument.FormatMinute(time.StartMinute) : null,
            note.Time?.DurationMinutes, note.Detail, note.AllDay)).ToArray(), layout);

    /// <summary>
    /// Převod payloadu verze 1 na verzi 2. Verze 1 se nejdřív striktně načte původním kontraktem
    /// (<see cref="CalendarPortable"/>), takže nové vlastnosti v ní neprojdou.
    /// </summary>
    public static JsonElement Upgrade(int version, JsonElement payload)
    {
        if (version != 1) throw new InvalidDataException("Nepodporovaná verze zálohy kalendáře.");
        CalendarPortable original = payload.Deserialize<CalendarPortable>(PayloadJson)
            ?? throw new InvalidDataException("Záloha kalendáře neobsahuje data.");
        if (original.Notes is null || original.Notes.Any(note => note is null))
            throw new InvalidDataException("Záloha kalendáře neobsahuje platný seznam poznámek.");
        var upgraded = new CalendarPortableV2(CalendarDocument.OriginalSchema, original.NextSequence,
            original.Notes.Select(note => new CalendarPortableNoteV2(note.Id, note.Sequence, note.Text, note.From, note.To, note.Kind)).ToArray());
        return JsonSerializer.SerializeToElement(upgraded, PayloadJson);
    }

    /// <summary>Jediná cesta od uloženého payloadu (verze 1 nebo 2) k přenosné podobě verze 2.</summary>
    public static CalendarPortableV2 Decode(int version, JsonElement payload)
    {
        JsonElement current = version switch
        {
            PayloadVersion => payload,
            >= MinimumPayloadVersion and < PayloadVersion => Upgrade(version, payload),
            _ => throw new InvalidDataException("Nepodporovaná verze zálohy kalendáře.")
        };
        CalendarPortableV2 portable = current.Deserialize<CalendarPortableV2>(PayloadJson)
            ?? throw new InvalidDataException("Záloha kalendáře neobsahuje data.");
        Validate(portable);
        return portable;
    }

    private static void Validate(CalendarPortableV2 portable)
    {
        ToDocument(portable);
        ToLayout(portable.Layout);
    }

    public static CalendarDocument ToDocument(CalendarPortableV2 portable)
    {
        if (portable.Notes is null || portable.Notes.Any(note => note is null || note.Text is null))
            throw new InvalidDataException("Záloha kalendáře neobsahuje platný seznam poznámek.");
        if (portable.SchemaVersion is < CalendarDocument.OriginalSchema or > CalendarDocument.CurrentSchema)
            throw new InvalidDataException("Záloha kalendáře uvádí nepodporované schéma.");
        CalendarNote[] notes = portable.Notes.Select(Note).ToArray();
        if (portable.SchemaVersion == CalendarDocument.OriginalSchema && notes.Any(note => note.UsesSchema2))
            throw new InvalidDataException("Záloha kalendáře schématu 1 obsahuje údaje schématu 2.");
        var document = CalendarDocument.Create(notes, portable.NextSequence, portable.SchemaVersion);
        if (document.Schema != portable.SchemaVersion) throw new InvalidDataException("Obsah vyžaduje vyšší schéma.");
        return document;
    }

    /// <summary>Platná preference ze zálohy, nebo null, pokud záloha žádnou hodnotu nenese.</summary>
    public static CalendarLayout? ToLayout(CalendarPortableLayout? layout) => layout switch
    {
        null => null,
        { State: CalendarPortableLayout.Saved, WeekPercent: int percent } when CalendarLayout.Problem(percent) is null => new(percent),
        { State: CalendarPortableLayout.Default or CalendarPortableLayout.Unreadable, WeekPercent: null } => null,
        _ => throw new InvalidDataException("Záloha kalendáře obsahuje neplatné preference rozložení.")
    };

    private static CalendarNote Note(CalendarPortableNoteV2 note)
    {
        TimeSlot? time = null;
        if (note.Start is not null || note.DurationMinutes is not null)
        {
            if (note.Start is null || note.DurationMinutes is not int duration)
                throw new InvalidDataException("Časovaná událost v záloze musí mít začátek i délku.");
            time = new TimeSlot(CalendarDocument.Minute(note.Start), duration);
        }
        return new CalendarNote(note.Id, note.Sequence, note.Text, Date(note.From), Date(note.To),
            CalendarDocument.ParseKind(note.Kind), time, note.Detail, note.AllDay);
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
/// rozsahu a přečíslování je vidět v náhledu. Obsah zahrnuje čas a podrobnosti (RH-077), takže jejich
/// rozdíl je konflikt a převzetí nebo kopie je přenesou. Schéma kandidáta je nejvyšší z místního a
/// zálohovaného: obnova starší zálohy dokument schématu 2 nikdy nevrátí na schéma 1.
/// </summary>
public static class CalendarRestorePlanner
{
    public static CalendarRestorePlan Plan(string targetId, CalendarDocument local, CalendarDocument incoming,
        RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions)
    {
        var renumbered = new Dictionary<Guid, long>();
        var conflicts = new List<RestoreConflict>();
        CalendarDocument candidate;
        int schema = Math.Max(local.Schema, incoming.Schema);
        if (mode == RestoreMode.Replace) candidate = CalendarDocument.Create(incoming.Notes, incoming.NextSequence, schema);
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
                            existing with { Text = note.Text, From = note.From, To = note.To, Kind = note.Kind, Time = note.Time, Detail = note.Detail, AllDay = note.AllDay };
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
            candidate = CalendarDocument.Create(kept.Concat(placed), Math.Max(next, incoming.NextSequence), schema);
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

    /// <summary>Úplný obsah bez identity a pořadí: text, data, druh, čas i podrobnosti.</summary>
    internal static bool SameContent(CalendarNote a, CalendarNote b) => NoteRules.Draft(a) == NoteRules.Draft(b);

    internal static string Describe(CalendarNote note) =>
        note.From.ToString(CalendarDocument.DateFormat, CultureInfo.InvariantCulture) +
        (note.IsMultiDay ? "–" + note.To.ToString(CalendarDocument.DateFormat, CultureInfo.InvariantCulture) : "") +
        (note.Time is { } time ? " " + CalendarDocument.FormatMinute(time.StartMinute) + "–" + TimeText.FormatEnd(time.EndMinute) : note.AllDay ? " celý den" : "") +
        " · " + NoteRules.Label(note.Kind) + " · " + note.Text + (note.Detail is { } detail ? " · podrobnosti: " + Excerpt(detail) : "");

    private static string Excerpt(string detail)
    {
        string line = detail.Split('\n', 2)[0];
        return line.Length > 60 || detail.Contains('\n') ? line[..Math.Min(line.Length, 60)] + "…" : line;
    }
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
        // Stejná validace a převod jako u zálohovacího adaptéru, podle verze payloadu v záloze.
        var portable = CalendarTransfer.Decode(input.PayloadVersion, input.Payload);
        var plan = CalendarRestorePlanner.Plan(TargetId, local, CalendarTransfer.ToDocument(portable), mode, resolutions);
        return new(revision, plan.Candidate.ToJson(), plan.Changes, plan.Conflicts);
    }

    protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) => CalendarDocument.FromJson(candidate.ToArray());
}

/// <summary>
/// Cíl obnovy preferencí rozložení (workspace.json). Nahrazení převezme platnou hodnotu ze zálohy, sloučení
/// ponechá místní stav. Chybějící hodnota v záloze (starší záloha, výchozí nebo nečitelné preference) nic nemění.
/// Poškozený, ale čitelný místní soubor se nepřepíše a obnovu poznámek nezastaví; soubor, který nelze přečíst ani ověřit (zámek, oprávnění, přesměrování), obnovu Calendaru odmítne (CAL-R09). Beze změny vrací prázdného kandidáta: soubor
/// se pak nezapisuje ani nevytváří; pro zbytek transakce (kopie, návrat) platí běžný <see cref="DocumentRestoreTarget"/>.
/// </summary>
internal sealed class CalendarLayoutRestoreTarget(string directory) : IRestoreTarget, IIndependentPreviewOmission, IReadOnlyPreviewCapacity
{
    private static readonly Guid ItemId = new("7a3c9a5e-2f41-4d8e-9b0c-4c1a6d0e7713");

    /// <summary>Zpráva při fyzicky nepřístupném workspace.json (CAL-R09). Neobsahuje cestu ani data.</summary>
    internal const string Unavailable = "Preference rozložení Calendaru (workspace.json) nelze přečíst ani ověřit: soubor je uzamčený " +
        "jiným programem, nepřístupný nebo v nepodporovaném umístění. Obnova Calendaru se neprovede a poznámky ani preference " +
        "se nezmění. Zavřete program, který soubor používá, případně opravte oprávnění, a obnovu opakujte.";
    private readonly LayoutDocument _document = new(CalendarLayoutStore.PathOf(directory));

    public string ComponentId => _document.ComponentId;
    public string TargetId => _document.TargetId;
    public string StorageIdentity => _document.StorageIdentity;
    string IReadOnlyPreviewCapacity.LivePath => _document.FilePath;

    // Both modes of CalendarRestoreTarget read and project calendar.json only. Layout is presentation data.
    bool IIndependentPreviewOmission.MayOmit(RestoreMode mode, IReadOnlyList<string> otherComponentTargets) =>
        mode is RestoreMode.Merge or RestoreMode.Replace &&
        otherComponentTargets is [CalendarTransfer.TargetId];

    IReadOnlyList<PreviewSpaceDemand> IReadOnlyPreviewCapacity.EstimatePreviewSpace(ReadOnlyMemory<byte> candidate,
        RestoreRevision original, string recoveryRoot) =>
        ((IReadOnlyPreviewCapacity)_document).EstimatePreviewSpace(candidate, original, recoveryRoot);

    public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths)
    {
        RestoreRevision revision;
        byte[]? bytes;
        // CAL-R09: poškozený obsah je čitelný a má revizi, ponechá se beze změny. Soubor, který nelze přečíst vůbec
        // (zámek jiného procesu, oprávnění, přesměrované nebo offline umístění), nemá ověřitelnou revizi ani ochrannou
        // kopii; transakci pak nelze zaručit, a proto se obnova Calendaru odmítne.
        try { (revision, bytes) = _document.Current(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            throw new InvalidDataException(Unavailable, error);
        }
        CalendarLayout? local = null;
        bool unreadable = false;
        if (bytes is not null)
        {
            try { local = CalendarLayoutStore.Decode(bytes); }
            catch (InvalidDataException) { unreadable = true; }
        }
        CalendarPortableLayout? stored = CalendarTransfer.Decode(input.PayloadVersion, input.Payload).Layout;
        CalendarLayout? incoming = CalendarTransfer.ToLayout(stored);
        string before = unreadable ? "Preference rozložení: nečitelné" : Describe(local);
        if (mode == RestoreMode.Replace && incoming is not null && !unreadable && incoming != local)
            return new(revision, CalendarLayoutStore.Encode(incoming), [new(ItemId, local is null ? RestoreChangeKind.Added : RestoreChangeKind.Changed,
                bytes is null ? null : before, Describe(incoming))], []);
        string reason = unreadable ? " (místní soubor je nečitelný, obnova ho nepřepíše)"
            : stored is null ? " (záloha preference neobsahuje)"
            : stored.State == CalendarPortableLayout.Unreadable ? " (při zálohování byly nečitelné a záloha je neobsahuje)"
            : mode == RestoreMode.Merge && incoming is not null && incoming != local ? " (sloučení ponechává místní hodnotu)" : "";
        return new(revision, [], [new(ItemId, RestoreChangeKind.Preserved, before, before + reason)], []);
    }

    private static string Describe(CalendarLayout? layout) =>
        "Preference rozložení: týden " + (layout ?? CalendarLayout.Default).WeekPercent + " %" + (layout is null ? " (výchozí)" : "");

    /// <summary>
    /// Revize pro kontroly koordinátoru. Soubor zamčený nebo nepřístupný až po náhledu se ohlásí srozumitelnou zprávou;
    /// typ výjimky (<see cref="IOException"/>) zůstává, takže koordinátor odmítne nebo vrátí obnovu jako dosud.
    /// </summary>
    public RestoreRevision ReadRevision()
    {
        try { return _document.ReadRevision(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            throw new IOException(Unavailable, error);
        }
    }
    public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) =>
        _document.ExpectedRevision(candidate, operationId);
    public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId, CancellationToken token) =>
        candidate.IsEmpty ? original : _document.ExpectedRevision(candidate, operationId);
    public long Preflight(ReadOnlyMemory<byte> candidate) => candidate.IsEmpty ? NoChange() : _document.Preflight(candidate);
    public void CreateRecoveryCopy(string path) => _document.CreateRecoveryCopy(path);
    public void VerifyRecoveryCopy(string path, RestoreRevision original) => _document.VerifyRecoveryCopy(path, original);

    public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId)
    {
        if (!candidate.IsEmpty) { _document.Apply(candidate, original, operationId); return; }
        if (_document.ReadRevision() != original) throw new IOException("Preference Calendaru se změnily mimo řízenou obnovu.");
    }

    public void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original)
    {
        // Beze změny (expected == original) není co vracet; soubor se ani při návratu nepřepisuje.
        if (expected == original && _document.ReadRevision() == original) return;
        _document.RestoreOriginal(copy, expected, original);
    }

    private long NoChange()
    {
        _document.ReadRevision(); // ověří umístění
        return 0;
    }

    private sealed class LayoutDocument(string path)
        : DocumentRestoreTarget(BackupComponentIds.Kalendar, CalendarTransfer.LayoutTargetId, path)
    {
        public (RestoreRevision Revision, byte[]? Bytes) Current() => ReadCurrent();

        public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
            PathRemapper paths) => throw new NotSupportedException();

        protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) => CalendarLayoutStore.Decode(candidate.ToArray());
    }
}
