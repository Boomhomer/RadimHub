using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Storage;

namespace RadimHub.Profiles;

public sealed record ProfileInfo(Guid Id, string Name, int PayloadVersion);

public sealed record ProfileSelection(IReadOnlyList<ProfileInfo> Profiles, Guid? DefaultId, Guid? LastActiveId)
{
    public Guid? PreferredId => LastActiveId ?? DefaultId;
}

public enum ProfileImportMode { RejectConflicts, ReplaceById, Copy }

/// <summary>One profile of a library document, as used by backup and restore of the whole library.</summary>
public sealed record ProfileContent<T>(Guid Id, string Name, T Value) where T : notnull;

/// <summary>The whole content of a library document: profiles in their stored order and the selection preferences.</summary>
public sealed record ProfileLibraryContent<T>(IReadOnlyList<ProfileContent<T>> Profiles, Guid? DefaultId, Guid? LastActiveId)
    where T : notnull;

public enum ProfileConflict { Id, Name, DraftChanged }

public sealed class ProfileConflictException(ProfileConflict conflict, string message) : InvalidOperationException(message)
{
    public ProfileConflict Conflict { get; } = conflict;
}

/// <summary>A session over a single family. Reload before retrying an operation rejected for a stale document.</summary>
public sealed class ProfileStore<T> where T : notnull
{
    private const int FormatVersion = 1;
    private const string DocumentFormat = "radimhub-profile-library";
    private const string ExportFormat = "radimhub-profile";
    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        WriteIndented = true
    };

    private readonly object _gate = new();
    private readonly DocumentFile _file;
    private readonly ProfileFamily<T> _family;
    private readonly Func<IDisposable>? _enterWriter;
    private readonly Action<string>? _requireLocation;
    private Library? _library;
    private DocumentRevision _revision;
    // The library on disk holds older payload versions; the next write migrates it after keeping a verified copy.
    private bool _upgradePending;

    /// <param name="enterWriter">Optional shared restore gate. Acquired before the store lock for every write;
    /// a busy gate rejects only the current operation and leaves the library unchanged.</param>
    /// <param name="requireLocation">Optional host check of the library file path (for example a local-volume guard).
    /// Runs before every read and every write and rejects the operation by throwing.</param>
    public ProfileStore(string dataDirectory, ProfileFamily<T> family, Func<IDisposable>? enterWriter = null,
        Action<string>? requireLocation = null)
    {
        _family = family;
        _enterWriter = enterWriter;
        _requireLocation = requireLocation;
        _file = new(PathOf(dataDirectory, family));
        Reload();
    }

    public string FilePath => _file.FilePath;

    /// <summary>Library document path of a family below <paramref name="dataDirectory"/>.</summary>
    public static string PathOf(string dataDirectory, ProfileFamily<T> family) =>
        Path.Combine(dataDirectory, "profiles", "component-" + family.ComponentId, "kind-" + family.ProfileKind + ".json");

    /// <summary>Reads and fully validates a library document without opening a store.</summary>
    public static ProfileLibraryContent<T> DecodeLibrary(ProfileFamily<T> family, ReadOnlyMemory<byte> json)
    {
        var library = ReadLibrary(family, json, out _);
        return new(library.Profiles.Select(entry => new ProfileContent<T>(entry.Id, entry.Name, family.Read(entry.Payload))).ToArray(),
            library.DefaultId, library.LastActiveId);
    }

    /// <summary>Writes a library document with the same rules as the store: valid names and payloads, unique IDs and names,
    /// selection preferences that name existing profiles. The result is the exact bytes a store would publish.</summary>
    public static byte[] EncodeLibrary(ProfileFamily<T> family, ProfileLibraryContent<T> content)
    {
        ArgumentNullException.ThrowIfNull(content.Profiles);
        var library = new Library(DocumentFormat, FormatVersion, family.ComponentId, family.ProfileKind,
            content.Profiles.Select(profile => new Entry(profile.Id, NormalizeName(profile.Name), family.PayloadVersion,
                family.Normalize(family.Encode(profile.Value)))).ToArray(), content.DefaultId, content.LastActiveId);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(library, Wire);
        ReadLibrary(family, bytes, out _);
        return bytes;
    }

    public void Reload()
    {
        lock (_gate)
        {
            _library = null;
            _requireLocation?.Invoke(_file.FilePath);
            var snapshot = _file.Read();
            bool upgraded = false;
            _library = snapshot.Bytes is { } bytes
                ? ReadLibrary(_family, bytes, out upgraded)
                : new(DocumentFormat, FormatVersion, _family.ComponentId, _family.ProfileKind, [], null, null);
            _revision = snapshot.Revision;
            _upgradePending = upgraded;
        }
    }

    /// <summary>The stored library holds profiles of an older payload version, read here as current ones.</summary>
    public bool UpgradePending { get { lock (_gate) return _upgradePending; } }

    /// <summary>Test hook of the upgrade write: "before-write" and "after-write" (after the atomic write).</summary>
    internal Action<string>? UpgradeStepForTest { get; set; }

    /// <summary>Exact copy of the original library kept by the last upgrade of this session, or null.</summary>
    public string? UpgradeCopy { get; private set; }

    /// <summary>Folder of the verified copies an upgrade keeps next to the library document.</summary>
    public string MigrationDirectory => Path.Combine(Path.GetDirectoryName(_file.FilePath)!, "migration");

    /// <summary>
    /// Writes an upgraded library now instead of at the next change: one atomic write of the current version after a
    /// verified copy of the original document. Does nothing when nothing is pending. A failure leaves the document as it was.
    /// </summary>
    public void CompleteUpgrade()
    {
        using (EnterWriter())
        lock (_gate)
        {
            if (_upgradePending) Commit(Current);
        }
    }

    public ProfileSelection Inspect()
    {
        lock (_gate)
        {
            var library = Current;
            return new(library.Profiles.Select(Info).ToArray(), library.DefaultId, library.LastActiveId);
        }
    }

    public ProfileInfo Create(string name, T value) => Change(library =>
        Put(library, new(Guid.NewGuid(), NormalizeName(name), _family.PayloadVersion, _family.Normalize(_family.Encode(value)))));

    public ProfileInfo Rename(Guid id, string name) =>
        Change(library => Put(library, Find(library, id) with { Name = NormalizeName(name) }));

    public ProfileInfo Duplicate(Guid id, string name) =>
        Change(library => Put(library, Find(library, id) with { Id = Guid.NewGuid(), Name = NormalizeName(name) }));

    public void Remove(Guid id)
    {
        using (EnterWriter())
        lock (_gate)
        {
            var library = Current;
            var removed = Find(library, id);
            Commit(library with
            {
                Profiles = library.Profiles.Where(p => p != removed).ToArray(),
                DefaultId = library.DefaultId == id ? null : library.DefaultId,
                LastActiveId = library.LastActiveId == id ? null : library.LastActiveId
            });
        }
    }

    public void SetDefault(Guid? id) => Select(id, (library, next) => library with { DefaultId = next });

    public void SetLastActive(Guid? id) => Select(id, (library, next) => library with { LastActiveId = next });

    public Draft BeginDraft(Guid id)
    {
        lock (_gate) return new(this, id, Find(Current, id).Payload);
    }

    public byte[] Export(Guid id)
    {
        lock (_gate)
        {
            return JsonSerializer.SerializeToUtf8Bytes(
                new Exchange(ExportFormat, FormatVersion, _family.ComponentId, _family.ProfileKind, Find(Current, id)), Wire);
        }
    }

    public ProfileInfo Import(ReadOnlyMemory<byte> json, ProfileImportMode mode = ProfileImportMode.RejectConflicts, string? name = null)
    {
        var source = Deserialize<Exchange>(json);
        CheckHeader(_family, source.Format, source.FormatVersion, source.ComponentId, source.ProfileKind, ExportFormat);
        var candidate = Validate(_family, source.Profile);
        return Change(library => mode switch
        {
            ProfileImportMode.RejectConflicts when library.Profiles.Any(p => p.Id == candidate.Id) =>
                throw new ProfileConflictException(ProfileConflict.Id, "Profil s tímto ID již existuje."),
            ProfileImportMode.ReplaceById when library.Profiles.All(p => p.Id != candidate.Id) =>
                throw new ProfileConflictException(ProfileConflict.Id, "Profil k nahrazení již není k dispozici."),
            ProfileImportMode.RejectConflicts or ProfileImportMode.ReplaceById =>
                Put(library, candidate with { Name = name is null ? candidate.Name : NormalizeName(name) }),
            ProfileImportMode.Copy => Put(library, candidate with
            {
                Id = Guid.NewGuid(), Name = name is null ? candidate.Name : NormalizeName(name)
            }),
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        });
    }

    private ProfileInfo Change(Func<Library, (Library Next, Entry Entry)> edit)
    {
        using (EnterWriter())
        lock (_gate)
        {
            var (next, entry) = edit(Current);
            Commit(next);
            return Info(entry);
        }
    }

    private void Select(Guid? id, Func<Library, Guid?, Library> edit)
    {
        using (EnterWriter())
        lock (_gate)
        {
            var library = Current;
            if (id is Guid selected) Find(library, selected);
            Commit(edit(library, id));
        }
    }

    private JsonElement SaveDraft(Guid id, JsonElement baseline, T value)
    {
        using (EnterWriter())
        lock (_gate)
        {
            var library = Current;
            var entry = library.Profiles.FirstOrDefault(p => p.Id == id);
            if (entry is null || !JsonElement.DeepEquals(entry.Payload, baseline))
                throw new ProfileConflictException(ProfileConflict.DraftChanged, "Uložený profil byl mezitím změněn nebo odstraněn.");
            var payload = _family.Normalize(_family.Encode(value));
            Commit(Put(library, entry with { Payload = payload }).Next);
            return payload;
        }
    }

    private IDisposable? EnterWriter() => _enterWriter?.Invoke();

    private Library Current => _library ?? throw new InvalidOperationException("Nejprve znovu načtěte knihovnu profilů.");

    private void Commit(Library candidate)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(candidate, Wire);
        _requireLocation?.Invoke(_file.FilePath);
        if (!_upgradePending)
        {
            try { _revision = _file.Write(_revision, bytes); }
            catch (DocumentChangedException) { _library = null; throw; }
            _library = candidate;
            return;
        }
        // One-way upgrade: a verified copy of the exact original first, then one atomic write checked against the
        // revision that was read. A failure up to the write leaves the original; a concurrent change is refused.
        _requireLocation?.Invoke(Path.Combine(MigrationDirectory, Path.GetFileName(_file.FilePath)));
        string copy;
        UpgradeStepForTest?.Invoke("before-write");
        try { (_revision, copy) = _file.WriteMigration(_revision, bytes, MigrationDirectory); }
        catch (DocumentChangedException) { _library = null; throw; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException &&
            Holds(bytes))
        {
            // The atomic write took place although the call failed afterwards: the document is upgraded, nothing is restored.
            _library = null;
            throw new ProfileUpgradeVerificationException("Knihovna profilů byla převedena, ale zápis nebyl potvrzen. Kopie původního " +
                "souboru je ve složce " + MigrationDirectory + "; nic se automaticky neobnovuje. " + error.Message, MigrationDirectory, error);
        }
        UpgradeStepForTest?.Invoke("after-write");
        // After the atomic write: the upgraded document is on disk. A failed check forces a reload; it never writes the
        // original back, because that could replace a change another writer made meanwhile.
        try
        {
            var written = _file.Read();
            if (written.Revision != _revision) throw new DocumentChangedException(deleted: !written.Revision.Exists);
            if (written.Bytes is not { } check || !check.AsSpan().SequenceEqual(bytes))
                throw new IOException("Zapsaná knihovna profilů neodpovídá převedeným datům.");
            ReadLibrary(_family, check, out _);
        }
        catch (DocumentChangedException) { _library = null; throw; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or
            InvalidDataException or JsonException)
        {
            _library = null;
            throw new ProfileUpgradeVerificationException("Knihovna profilů byla převedena, ale kontrolu zapsaného souboru se nepodařilo " +
                "dokončit. Kopie původního souboru je " + copy + "; nic se automaticky neobnovuje. " + error.Message, copy, error);
        }
        _library = candidate;
        _upgradePending = false;
        UpgradeCopy = copy;
    }

    private bool Holds(byte[] bytes)
    {
        try { return _file.Read().Revision == DocumentRevision.Of(bytes); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    private static Library ReadLibrary(ProfileFamily<T> family, ReadOnlyMemory<byte> json, out bool upgraded)
    {
        var library = Deserialize<Library>(json);
        CheckHeader(family, library.Format, library.FormatVersion, library.ComponentId, library.ProfileKind, DocumentFormat);
        if (library.Profiles is null) throw new InvalidDataException("Chybí seznam profilů.");
        upgraded = library.Profiles.Any(entry => entry is not null && entry.PayloadVersion != family.PayloadVersion);
        var profiles = library.Profiles.Select(entry => Validate(family, entry)).ToArray();
        var ids = profiles.Select(p => p.Id).ToHashSet();
        if (ids.Count != profiles.Length ||
            profiles.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != profiles.Length ||
            (library.DefaultId is Guid defaultId && !ids.Contains(defaultId)) ||
            (library.LastActiveId is Guid lastId && !ids.Contains(lastId)))
            throw new InvalidDataException("Knihovna obsahuje duplicitní záznamy nebo neplatné odkazy.");
        return library with { Profiles = profiles };
    }

    private static void CheckHeader(ProfileFamily<T> family, string format, int version, string component, string kind, string expectedFormat)
    {
        if (format != expectedFormat || version != FormatVersion || component != family.ComponentId || kind != family.ProfileKind)
            throw new InvalidDataException("Nepodporovaný formát nebo jiná rodina profilu.");
    }

    private static Entry Validate(ProfileFamily<T> family, Entry? entry)
    {
        if (entry is null || entry.Id == Guid.Empty || entry.PayloadVersion < 1)
            throw new InvalidDataException("Neplatné ID nebo nepodporovaná verze obsahu profilu.");
        // Older supported versions are upgraded here; the store always holds and writes the current version.
        var payload = family.Upgrade(entry.PayloadVersion, entry.Payload);
        return entry with { Name = NormalizeName(entry.Name), PayloadVersion = family.PayloadVersion, Payload = family.Normalize(payload) };
    }

    private static TWire Deserialize<TWire>(ReadOnlyMemory<byte> json) where TWire : class
    {
        try
        {
            if (json.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) json = json[3..];
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
            return document.RootElement.Deserialize<TWire>(Wire) ?? throw new InvalidDataException("Chybí dokument profilu.");
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Neplatný dokument profilu.", error);
        }
    }

    private static string NormalizeName(string? name)
    {
        name = name?.Trim().Normalize();
        if (name is not { Length: > 0 and <= 100 } || name.Any(char.IsControl))
            throw new InvalidDataException("Název profilu musí obsahovat 1 až 100 znaků bez řídicích znaků.");
        return name;
    }

    private static Entry Find(Library library, Guid id) =>
        library.Profiles.FirstOrDefault(p => p.Id == id) ?? throw new KeyNotFoundException("Profil nebyl nalezen.");

    private static ProfileInfo Info(Entry entry) => new(entry.Id, entry.Name, entry.PayloadVersion);

    private static (Library Next, Entry Entry) Put(Library library, Entry entry)
    {
        if (library.Profiles.Any(p => p.Id != entry.Id && p.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase)))
            throw new ProfileConflictException(ProfileConflict.Name, "Profil s tímto názvem již existuje.");
        int index = Array.FindIndex(library.Profiles, p => p.Id == entry.Id);
        Entry[] updated = index < 0 ? [..library.Profiles, entry] : (Entry[])library.Profiles.Clone();
        if (index >= 0) updated[index] = entry;
        return (library with { Profiles = updated }, entry);
    }

    private sealed record Entry(Guid Id, string Name, int PayloadVersion, JsonElement Payload);
    private sealed record Library(string Format, int FormatVersion, string ComponentId, string ProfileKind,
        Entry[] Profiles, Guid? DefaultId = null, Guid? LastActiveId = null);
    private sealed record Exchange(string Format, int FormatVersion, string ComponentId, string ProfileKind, Entry Profile);

    /// <summary>Editor-owned working copy. A successful save updates its baseline.</summary>
    public sealed class Draft
    {
        private readonly ProfileStore<T> _owner;
        private JsonElement _baseline;

        internal Draft(ProfileStore<T> owner, Guid id, JsonElement baseline)
        {
            _owner = owner;
            Id = id;
            _baseline = baseline;
            Value = owner._family.Read(baseline);
        }

        public Guid Id { get; }
        public T Value { get; set; }
        public bool IsDirty => !JsonElement.DeepEquals(_baseline, _owner._family.Encode(Value));

        public void Save()
        {
            _baseline = _owner.SaveDraft(Id, _baseline, Value);
            Value = _owner._family.Read(_baseline);
        }

        public void Discard() => Value = _owner._family.Read(_baseline);
    }
}

/// <summary>
/// The upgraded library was published atomically, but confirming it afterwards failed. The original is kept in
/// <see cref="RecoveryFile"/> (a file, or the migration directory when the copy's name is unknown); nothing is restored
/// automatically. The store must be reloaded before further use.
/// </summary>
public sealed class ProfileUpgradeVerificationException(string message, string recoveryFile, Exception? inner = null)
    : IOException(message, inner)
{
    public string RecoveryFile { get; } = recoveryFile;
}
