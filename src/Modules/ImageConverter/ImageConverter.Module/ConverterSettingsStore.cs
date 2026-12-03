using System.Security.Cryptography;
using System.Text.Json;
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
    private const int FormatVersion = 1;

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
    private string? _blocked = "Nastavení Image Converteru ještě nebylo načteno.";
    private bool _frozen;

    /// <param name="enterWriter">Optional shared restore gate. It is made reentrant for this store and the profile library it
    /// opens; a host passing a shared <paramref name="profiles"/> instance must give both the same
    /// <see cref="ReentrantWriterGate"/>.</param>
    /// <param name="profiles">The shared profile library; null opens the module's own instance.</param>
    internal ConverterSettingsStore(string directory, Func<IDisposable>? enterWriter = null, ProfileStore<ConverterProfile>? profiles = null)
    {
        _directory = Path.GetFullPath(directory);
        _file = new(Path.Combine(_directory, FileName));
        _enterWriter = enterWriter is null ? null : new ReentrantWriterGate(enterWriter).Enter;
        if (profiles is not null) Profiles = profiles;
        else
        {
            try { Profiles = new(_directory, ConverterRules.Family, _enterWriter, RequireLocal); }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                ProfilesError = LibraryError(error);
            }
        }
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
        ? "Knihovna profilů Image Converteru není čitelná, profily nejsou dostupné. "
        : "Knihovnu profilů Image Converteru nelze otevřít, profily nejsou dostupné. ") + error.Message;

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
                return Block("Nastavení Image Converteru nelze přečíst. " + error.Message);
            }
            if (snapshot.Bytes is { } bytes)
            {
                try
                {
                    var state = Decode(bytes);
                    _revision = snapshot.Revision;
                    _blocked = null;
                    return new(state, ConverterLoadKind.Current, null);
                }
                catch (InvalidDataException error) { return Block(error.Message); }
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
        if (Frozen) { error = "Probíhá obnova dat. Nastavení Image Converteru se teď neuloží."; return false; }
        try { Validate(state); }
        catch (InvalidDataException invalid) { error = invalid.Message; return false; }
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception gate) when (gate is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error = "Nastavení Image Converteru je zablokované probíhající nebo dokončenou obnovou dat. Změna se neuložila.";
            return false;
        }
        using (lease)
        lock (_gate)
        {
            if (_blocked is not null) { error = _blocked; return false; }
            if (_frozen) { error = "Probíhá obnova dat. Nastavení Image Converteru se teď neuloží."; return false; }
            if (!_revision.Exists)
            {
                if (Profiles is not { } profiles)
                {
                    error = "Nastavení Image Converteru se neuložilo, protože nejde vytvořit jeho výchozí profil. " + ProfilesError;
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
                    error = "Výchozí profil Image Converteru se nepodařilo vytvořit, nastavení se neuložilo. " + failure.Message;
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
                ? "Soubor nastavení Image Converteru mezitím zmizel."
                : "Soubor nastavení Image Converteru změnil jiný program.") +
                " Zápis je zablokovaný, aby se jeho změny nepřepsaly. Otevřete RadimHub znovu.";
            error = _blocked;
            return false;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            error = "Nastavení Image Converteru se nepodařilo uložit. " + failure.Message;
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
            return Block("Původní nastavení Image Converteru nelze přečíst. " + error.Message);
        }
        var (state, valid) = ReadLegacy(legacy);

        // One lease for the copy, the initial profile and the new document; the profile library joins it.
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return Block("Převod nastavení Image Converteru čeká na dokončení obnovy dat. " + error.Message, state);
        }
        string? note;
        using (lease)
        {
            string copy;
            try { copy = CopyLegacy(legacy); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return Block("Bezpečnostní kopii původního nastavení Image Converteru se nepodařilo vytvořit. " + error.Message, state);
            }
            note = valid ? null
                : "Původní nastavení Image Converteru nebylo platné, použily se výchozí hodnoty. Přesná kopie původního souboru: " + copy + ".";
            if (Profiles is not { } profiles)
                return Block("Převod nastavení Image Converteru čeká na dostupnou knihovnu profilů. " + ProfilesError, state);
            try
            {
                profiles.Reload();
                state = state with { ProfileId = EnsureInitialProfile(profiles, state.Draft) };
            }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or
                InvalidOperationException or KeyNotFoundException)
            {
                return Block("Převod nastavení Image Converteru čeká na dostupnou knihovnu profilů. " +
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
                return Block("Převedené nastavení Image Converteru se nepodařilo uložit. " + error.Message, state);
            }
        }
        _blocked = null;
        return new(state, ConverterLoadKind.Migrated, note);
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

    // activeProfileId was added before the format was released; version 1 documents without it have no active profile.
    private sealed record Document(string Format, int FormatVersion, ConverterProfile Draft, ConverterBatch Batch, PreviewLayout PreviewLayout,
        Guid? ActiveProfileId = null);

    internal static byte[] Encode(ConverterState state) =>
        JsonSerializer.SerializeToUtf8Bytes(new Document(Format, FormatVersion, state.Draft, state.Batch, state.Layout, state.ProfileId), Wire);

    internal static ConverterState Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) bytes = bytes[3..];
        try
        {
            using var parsed = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = parsed.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) ||
                format.ValueKind != JsonValueKind.String || format.GetString() != Format ||
                !root.TryGetProperty("formatVersion", out var version) || !version.TryGetInt32(out int number) || number < 1)
                throw new InvalidDataException("Soubor nastavení Image Converteru je poškozený nebo neznámý.");
            if (number > FormatVersion)
                throw new InvalidDataException("Soubor nastavení Image Converteru pochází z novější verze RadimHubu.");
            var document = root.Deserialize<Document>(Wire) ?? throw new InvalidDataException("Chybí nastavení.");
            var state = new ConverterState(document.Draft, document.Batch, document.PreviewLayout, document.ActiveProfileId);
            Validate(state);
            return state;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Soubor nastavení Image Converteru je poškozený nebo neznámý.", error);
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
