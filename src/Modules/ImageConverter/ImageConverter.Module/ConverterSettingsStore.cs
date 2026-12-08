using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using RadimHub.ImageProcessing;
using RadimHub.Profiles;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.ImageConverter;

/// <summary>
/// The working draft, engine batch parameters and preview layout of one workspace. <paramref name="ProfileId"/> names the
/// profile the draft belongs to. It is written atomically with the draft, so an interrupted profile switch can never attach
/// the draft to another profile; the library's last active choice is only a preference.
/// </summary>
internal sealed record ConverterState(ConverterProfile Draft, ConverterBatch Batch, PreviewLayout Layout, Guid? ProfileId = null)
{
    internal static ConverterState Factory { get; } = new(ConverterRules.Factory, ConverterBatch.Default, new());
    internal ImageBatchSettings ToSettings() => Draft.ToSettings(Batch);
}

internal enum ConverterLoadKind { Fresh, Current, Migrated, Blocked }

internal sealed record ConverterLoad(ConverterState State, ConverterLoadKind Kind, string? Message);

/// <summary>
/// Versioned workspace document <c>workspace.json</c> and the one-time migration of the unversioned
/// <c>image-converter-settings.json</c>. The legacy file is never written: it stays readable by older builds and an exact
/// verified copy is kept in <c>migration\</c>. Writes check the loaded revision; an unreadable, newer or externally changed
/// document blocks writing instead of being replaced.
/// <para>
/// Initialization (migration or the first save of a new installation) writes the initial profile before
/// <c>workspace.json</c>, all under one lease of the shared gate. The existence of <c>workspace.json</c> therefore marks a
/// completed initialization: an interrupted one is repeated and reuses what it already wrote, a completed one never
/// recreates a profile the user deleted later. Initialization never completes without the profile library: when it cannot
/// be opened or read, for whatever reason, the first save fails and the migration waits, nothing is marked complete.
/// </para>
/// </summary>
internal sealed class ConverterSettingsStore
{
    internal const string FileName = "workspace.json";
    internal const string LegacyFileName = "image-converter-settings.json";
    internal const string MigrationDirectoryName = "migration";
    private const string Format = "radimhub-imageconverter-workspace";
    /// <summary>2 since IC-B B3 (draft with orderable operations). Version 1 is upgraded once at load, see <see cref="Upgrade"/>.</summary>
    private const int FormatVersion = 2;

    internal static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        WriteIndented = true
    };

    private readonly string _directory;
    private readonly DocumentFile _file;
    private readonly Func<IDisposable>? _enterWriter;
    private readonly object _gate = new();
    private DocumentRevision _revision;
    private string? _blocked = "Nastavení Prismu ještě nebylo načteno.";
    private bool _frozen;

    /// <param name="enterWriter">Optional shared restore gate. The store and its own profile library join one reentrant
    /// lease of it.</param>
    internal ConverterSettingsStore(string directory, Func<IDisposable>? enterWriter = null)
        : this(new ImageConverterServices(directory, enterWriter)) { }

    /// <summary>Store over the application's shared gate and profile library.</summary>
    internal ConverterSettingsStore(ImageConverterServices services)
    {
        _directory = services.DataDirectory;
        _file = new(Path.Combine(_directory, FileName));
        _enterWriter = services.EnterWriter;
        Profiles = services.Profiles;
        ProfilesError = services.ProfilesError;
    }

    internal string FilePath => _file.FilePath;
    internal string LegacyFilePath => Path.Combine(_directory, LegacyFileName);
    internal ProfileStore<ConverterProfile>? Profiles { get; }
    internal string? ProfilesError { get; }
    /// <summary>Set by the workspace while a data restore runs: every save is refused, nothing is written.</summary>
    internal bool Frozen { get { lock (_gate) return _frozen; } set { lock (_gate) _frozen = value; } }

    /// <summary>Reason why writing is permanently blocked for this session, or null.</summary>
    internal string? BlockReason { get { lock (_gate) return _blocked; } }

    internal static string LibraryError(Exception error) => (error is InvalidDataException
        ? "Knihovna profilů Prismu není čitelná, profily nejsou dostupné. "
        : "Knihovnu profilů Prismu nelze otevřít, profily nejsou dostupné. ") + error.Message;

    /// <summary>Live settings, profiles and migration copies stay on a fixed local volume without redirection.</summary>
    internal static void RequireLocal(string path) => LocalStoragePath.Require(path, ".write.lock");

    internal ConverterLoad Load()
    {
        lock (_gate)
        {
            DocumentSnapshot snapshot;
            try
            {
                RequireLocal(FilePath);
                snapshot = _file.Read();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return Block("Nastavení Prismu nelze přečíst. " + error.Message);
            }
            if (snapshot.Bytes is { } bytes)
            {
                ConverterState state;
                int version;
                try { state = Decode(bytes, out version); }
                catch (InvalidDataException error) { return Block(error.Message); }
                _revision = snapshot.Revision;
                if (version < FormatVersion) return Upgrade(state);
                _blocked = null;
                return new(state, ConverterLoadKind.Current, UpgradeProfiles());
            }
            _revision = snapshot.Revision;
            if (!File.Exists(LegacyFilePath))
            {
                _blocked = null;
                return new(ConverterState.Factory, ConverterLoadKind.Fresh, null);
            }
            return Migrate();
        }
    }

    /// <summary>
    /// Saves the draft. The first save of a new installation also creates the factory profile when the library is empty.
    /// Returns false with a reason; the stored documents stay unchanged.
    /// </summary>
    internal bool Save(ConverterState state, out string? error) => Save(state, out _, out error);

    /// <param name="saved">The stored state. The first save of a new installation attaches the draft to the initial profile
    /// it creates.</param>
    internal bool Save(ConverterState state, out ConverterState saved, out string? error)
    {
        saved = state;
        if (Frozen) { error = "Probíhá obnova dat. Nastavení Prismu se teď neuloží."; return false; }
        try { Validate(state); }
        catch (InvalidDataException invalid) { error = invalid.Message; return false; }
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception gate) when (gate is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error = "Nastavení Prismu je zablokované probíhající nebo dokončenou obnovou dat. Změna se neuložila.";
            return false;
        }
        using (lease)
        lock (_gate)
        {
            if (_blocked is not null) { error = _blocked; return false; }
            if (_frozen) { error = "Probíhá obnova dat. Nastavení Prismu se teď neuloží."; return false; }
            if (!_revision.Exists)
            {
                if (Profiles is not { } profiles)
                {
                    error = "Nastavení Prismu se neuložilo, protože nejde vytvořit jeho výchozí profil. " + ProfilesError;
                    return false;
                }
                try
                {
                    profiles.Reload();
                    if (profiles.Inspect().Profiles.Count == 0)
                    {
                        Guid initial = EnsureInitialProfile(profiles, ConverterRules.Factory);
                        if (state.ProfileId is null) saved = state with { ProfileId = initial };
                    }
                }
                catch (Exception failure) when (failure is InvalidDataException or IOException or UnauthorizedAccessException or
                    InvalidOperationException or KeyNotFoundException)
                {
                    error = "Výchozí profil Prismu se nepodařilo vytvořit, nastavení se neuložilo. " + failure.Message;
                    return false;
                }
            }
            return SaveCore(saved, out error);
        }
    }

    private bool SaveCore(ConverterState state, out string? error)
    {
        error = null;
        try
        {
            RequireLocal(FilePath);
            _revision = _file.Write(_revision, Encode(state));
            return true;
        }
        catch (DocumentChangedException changed)
        {
            _blocked = (changed.Deleted
                ? "Soubor nastavení Prismu mezitím zmizel."
                : "Soubor nastavení Prismu změnil jiný program.") +
                " Zápis je zablokovaný, aby se jeho změny nepřepsaly. Otevřete RadimNexus znovu.";
            error = _blocked;
            return false;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            error = "Nastavení Prismu se nepodařilo uložit. " + failure.Message;
            return false;
        }
    }

    private ConverterLoad Block(string message, ConverterState? state = null)
    {
        _blocked = message + " Změny nastavení se do vyřešení neuloží. Soubor: " + FilePath;
        return new(state ?? ConverterState.Factory, ConverterLoadKind.Blocked, _blocked);
    }

    // ---- migration -------------------------------------------------------------------------------------------------

    private ConverterLoad Migrate()
    {
        byte[] legacy;
        try
        {
            RequireLocal(LegacyFilePath);
            legacy = File.ReadAllBytes(LegacyFilePath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return Block("Původní nastavení Prismu nelze přečíst. " + error.Message);
        }
        var (state, valid) = ReadLegacy(legacy);

        // One lease for the copy, the initial profile and the new document; the profile library joins it.
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return Block("Převod nastavení Prismu čeká na dokončení obnovy dat. " + error.Message, state);
        }
        string? note;
        using (lease)
        {
            string copy;
            try { copy = CopyLegacy(legacy); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return Block("Bezpečnostní kopii původního nastavení Prismu se nepodařilo vytvořit. " + error.Message, state);
            }
            note = valid ? null
                : "Původní nastavení Prismu nebylo platné, použily se výchozí hodnoty. Přesná kopie původního souboru: " + copy + ".";
            if (Profiles is not { } profiles)
                return Block("Převod nastavení Prismu čeká na dostupnou knihovnu profilů. " + ProfilesError, state);
            try
            {
                profiles.Reload();
                state = state with { ProfileId = EnsureInitialProfile(profiles, state.Draft) };
            }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or
                InvalidOperationException or KeyNotFoundException)
            {
                return Block("Převod nastavení Prismu čeká na dostupnou knihovnu profilů. " +
                    (error is InvalidDataException ? LibraryError(error) : error.Message), state);
            }

            try
            {
                RequireLocal(FilePath);
                _revision = _file.Write(default, Encode(state));
            }
            catch (DocumentChangedException)
            {
                // Another writer created the document first: use it, never overwrite it.
                var current = Load();
                return current with { Message = Join(note, current.Message) };
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return Block("Převedené nastavení Prismu se nepodařilo uložit. " + error.Message, state);
            }
        }
        _blocked = null;
        return new(state, ConverterLoadKind.Migrated, note);
    }

    // ---- upgrade to version 2 (IC-B B3) ------------------------------------------------------------------------------

    /// <summary>
    /// One-way upgrade of <c>workspace.json</c> version 1 and of the profile library to the current versions: a verified
    /// exact copy of each original in <c>migration\</c>, then one atomic write checked against the revision that was read,
    /// then a read-back check. A failure up to the atomic write leaves the original, blocks writing for this session and
    /// the upgrade is repeated at the next start. A failed check after the write blocks writing too, but nothing is
    /// restored automatically (that could replace another writer's change); the copy stays for a manual return. A change
    /// by another writer, before or after the write, is read again instead of being overwritten. Older builds cannot read
    /// the upgraded files (see docs/PRISM_IC_B.md, kap. 5).
    /// </summary>
    private ConverterLoad Upgrade(ConverterState state)
    {
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return Block("Převod nastavení Prismu na novou verzi čeká na dokončení obnovy dat. " + error.Message, state);
        }
        using (lease)
        {
            string migration = Path.Combine(_directory, MigrationDirectoryName);
            byte[] candidate = Encode(state);
            string copy;
            try
            {
                RequireLocal(Path.Combine(migration, FileName));
                UpgradeStepForTest?.Invoke("before-write");
                (_revision, copy) = _file.WriteMigration(_revision, candidate, migration);
            }
            catch (DocumentChangedException)
            {
                // Another writer changed the document first: read it again instead of overwriting it.
                return Load();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or
                InvalidDataException)
            {
                if (Holds(candidate))
                    return Block("Nastavení Prismu bylo převedeno na novou verzi, ale zápis nebyl potvrzen. Kopie původního souboru je ve " +
                        "složce " + migration + "; nic se automaticky neobnovuje. " + error.Message, state);
                return Block("Nastavení Prismu se nepodařilo převést na novou verzi; původní soubor zůstal beze změny. " + error.Message, state);
            }
            // After the atomic write the upgraded document is on disk.
            try
            {
                UpgradeStepForTest?.Invoke("after-write");
                var written = _file.Read();
                // A different revision is another writer's change after ours: read it, never write over it.
                if (written.Revision != _revision) return Load();
                if (written.Bytes is not { } check || !check.AsSpan().SequenceEqual(candidate) || Decode(check) != state)
                    throw new IOException("Převedený soubor nastavení neodpovídá zapsaným datům.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or
                InvalidDataException)
            {
                return Block("Nastavení Prismu bylo převedeno na novou verzi, ale kontrolu zapsaného souboru se nepodařilo dokončit. " +
                    "Kopie původního souboru je " + copy + "; nic se automaticky neobnovuje. " + error.Message, state);
            }
            _blocked = null;
            return new(state, ConverterLoadKind.Current, Join(
                "Nastavení Prismu bylo převedeno na novou verzi s řaditelnými úpravami. Kopie původního souboru je ve složce " +
                Path.Combine(_directory, MigrationDirectoryName) + ".", UpgradeProfiles()));
        }
    }

    /// <summary>Test hook of the upgrade write: "before-write" and "after-write" (after the atomic write).</summary>
    internal Action<string>? UpgradeStepForTest { get; set; }

    private bool Holds(byte[] candidate)
    {
        try { return _file.Read().Revision == DocumentRevision.Of(candidate); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Upgrades a profile library of an older version now; returns a note when that is not possible yet.</summary>
    private string? UpgradeProfiles()
    {
        if (Profiles is not { UpgradePending: true } profiles) return null;
        try
        {
            profiles.CompleteUpgrade();
            return null;
        }
        catch (ProfileUpgradeVerificationException error)
        {
            // Written, but not confirmed: the library must be read again; nothing is restored automatically.
            return error.Message;
        }
        catch (DocumentChangedException)
        {
            return "Knihovnu profilů Prismu mezitím změnil jiný zápis; nebyla přepsána a převede se při dalším zápisu nebo startu.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
            InvalidDataException or System.Security.SecurityException)
        {
            // The library stays readable in its upgraded form; its next write repeats the upgrade with a new copy.
            return "Knihovnu profilů Prismu se zatím nepodařilo převést na novou verzi; původní soubor zůstal beze změny. " + error.Message;
        }
    }

    private static string? Join(string? first, string? second) =>
        first is null ? second : second is null ? first : first + " " + second;

    /// <summary>
    /// Interprets the unversioned file exactly as the workspace did: a policy of Skip without
    /// <c>CollisionPolicyConfigured</c> means Overwrite, values outside the editing controls are invalid. The settings and the
    /// preview layout are taken independently when only one of them is usable.
    /// </summary>
    internal static (ConverterState State, bool Valid) ReadLegacy(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) bytes = bytes[3..];
        ConverterProfile? draft = null;
        ConverterBatch batch = ConverterBatch.Default;
        PreviewLayout layout = new();
        JsonDocument document;
        try { document = JsonDocument.Parse(bytes.ToArray()); }
        catch (JsonException) { return (ConverterState.Factory, false); }
        using (document)
        {
            var root = document.RootElement;
            try
            {
                if (root.Deserialize<ImageBatchSettings>() is { Conversion: { Resize: not null, WhiteBorderTrim: not null } } saved)
                {
                    if (saved.CollisionPolicy == BatchCollisionPolicy.Skip && !root.TryGetProperty("CollisionPolicyConfigured", out _))
                        saved = saved with { CollisionPolicy = BatchCollisionPolicy.Overwrite };
                    // As before: invalid choices, ranges or engine options reject the settings, while an invalid
                    // subfolder only falls back to "Converted" (in Effective).
                    ConverterRules.ValidateValues(ConverterProfile.From(saved));
                    var effective = ConverterRules.Effective(saved);
                    ConverterRules.ValidateDraft(effective);
                    draft = effective;
                    var stored = ConverterBatch.Of(saved);
                    try { ConverterRules.ValidateBatch(stored); batch = stored; }
                    catch (InvalidDataException) { }
                }
            }
            catch (Exception error) when (error is JsonException or InvalidDataException or ArgumentException or OverflowException) { }
            try
            {
                if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("PreviewLayout", out var stored))
                {
                    var read = stored.Deserialize<LegacyLayout>();
                    var candidate = read is null ? new PreviewLayout() : new PreviewLayout(read.Visible, read.Width, read.Height);
                    ConverterRules.ValidateLayout(candidate);
                    layout = candidate;
                }
            }
            catch (Exception error) when (error is JsonException or InvalidDataException or ArgumentException or OverflowException) { }
        }
        return (new(draft ?? ConverterRules.Factory, batch, layout), draft is not null);
    }

    private sealed record LegacyLayout(bool Visible = true, double? Width = null, double? Height = null);

    /// <summary>Exact copy named by its SHA-256, so an interrupted migration reuses it. Verified by reading back.</summary>
    private string CopyLegacy(byte[] bytes)
    {
        string name = "image-converter-settings." + Convert.ToHexStringLower(SHA256.HashData(bytes)) + ".pre-migration.json";
        var copy = new DocumentFile(Path.Combine(_directory, MigrationDirectoryName, name));
        RequireLocal(copy.FilePath);
        if (copy.Read().Bytes is null)
        {
            try { copy.Write(default, bytes); }
            catch (DocumentChangedException) { }
        }
        if (copy.Read().Bytes is not { } written || !written.AsSpan().SequenceEqual(bytes))
            throw new IOException("Kopie neodpovídá původnímu souboru.");
        return copy.FilePath;
    }

    /// <summary>
    /// Makes sure a profile with exactly <paramref name="value"/> exists and is selected where no choice was made yet.
    /// Repeating it after an interruption reuses the profile instead of creating another one.
    /// </summary>
    internal static Guid EnsureInitialProfile(ProfileStore<ConverterProfile> profiles, ConverterProfile value)
    {
        var selection = profiles.Inspect();
        Guid? id = selection.Profiles.FirstOrDefault(profile => profiles.BeginDraft(profile.Id).Value == value)?.Id;
        if (id is null)
        {
            string name = ConverterRules.InitialProfileName;
            for (int n = 2; selection.Profiles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); n++)
                name = ConverterRules.InitialProfileName + " " + n;
            id = profiles.Create(name, value).Id;
        }
        if (selection.DefaultId is null) profiles.SetDefault(id);
        if (selection.LastActiveId is null) profiles.SetLastActive(id);
        return id.Value;
    }

    // ---- document codec --------------------------------------------------------------------------------------------

    // activeProfileId was added before version 1 was released; version 1 documents without it have no active profile.
    private sealed record Document(string Format, int FormatVersion, ConverterProfile Draft, ConverterBatch Batch, PreviewLayout PreviewLayout,
        Guid? ActiveProfileId = null);

    internal static byte[] Encode(ConverterState state) =>
        JsonSerializer.SerializeToUtf8Bytes(new Document(Format, FormatVersion, state.Draft, state.Batch, state.Layout, state.ProfileId), Wire);

    internal static ConverterState Decode(ReadOnlySpan<byte> bytes) => Decode(bytes, out _);

    /// <param name="version">Format version of the document; version 1 drafts are upgraded to the current profile.</param>
    internal static ConverterState Decode(ReadOnlySpan<byte> bytes, out int version)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) bytes = bytes[3..];
        try
        {
            using var parsed = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = parsed.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) ||
                format.ValueKind != JsonValueKind.String || format.GetString() != Format ||
                !root.TryGetProperty("formatVersion", out var stored) || !stored.TryGetInt32(out int number) || number < 1)
                throw new InvalidDataException("Soubor nastavení Prismu je poškozený nebo neznámý.");
            if (number > FormatVersion)
                throw new InvalidDataException("Soubor nastavení Prismu pochází z novější verze RadimNexusu.");
            version = number;
            var current = root;
            if (number < FormatVersion)
            {
                if (JsonNode.Parse(root.GetRawText()) is not JsonObject upgraded || upgraded["draft"] is not JsonObject draft)
                    throw new InvalidDataException("Soubor nastavení Prismu je poškozený nebo neznámý.");
                upgraded["draft"] = JsonNode.Parse(ConverterRules.UpgradeProfile(number, JsonSerializer.SerializeToElement(draft)).GetRawText());
                upgraded["formatVersion"] = FormatVersion;
                current = JsonSerializer.SerializeToElement(upgraded);
            }
            var document = current.Deserialize<Document>(Wire) ?? throw new InvalidDataException("Chybí nastavení.");
            var state = new ConverterState(document.Draft, document.Batch, document.PreviewLayout, document.ActiveProfileId);
            Validate(state);
            return state;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Soubor nastavení Prismu je poškozený nebo neznámý.", error);
        }
    }

    internal static void Validate(ConverterState state)
    {
        ConverterRules.ValidateDraft(state.Draft);
        ConverterRules.ValidateBatch(state.Batch);
        ConverterRules.ValidateLayout(state.Layout);
        if (state.ProfileId == Guid.Empty) throw new InvalidDataException("Nastavení odkazuje na neplatný profil.");
    }
}
