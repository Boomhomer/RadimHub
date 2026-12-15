using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rozcestnik;

internal enum StoreLoadState
{
    NotLoaded, Created, Loaded, Migrated, AccessError, CorruptData,
    InvalidData, UnsupportedSchema, BackupError, SaveError
}

internal sealed record StoreLoadResult(
    StoreLoadState State,
    AppData? Data,
    string? WarningMessage = null,
    string? BackupPath = null)
{
    public bool CanEdit => Data is not null &&
        State is StoreLoadState.Created or StoreLoadState.Loaded or StoreLoadState.Migrated;
}

// Small I/O boundary for deterministic regression tests of failures.
internal class LinkStoreFileOperations
{
    public virtual Stream OpenRead(string path) =>
        new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

    public virtual void WriteBackup(string path, byte[] content)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
            FileShare.None, 4096, FileOptions.WriteThrough);
        stream.Write(content);
        stream.Flush(flushToDisk: true);
    }

    public virtual void Publish(string temporaryPath, string path, bool overwrite) =>
        File.Move(temporaryPath, path, overwrite);
}

internal sealed class LinkStore
{
    private static readonly JsonSerializerOptions JsonOptions = CreateOptions();
    private readonly LinkStoreFileOperations _files;
    private readonly Func<IDisposable>? _enterWriter;
    private byte[]? _loadedHash;
    private bool _canWrite;
    private volatile bool _frozen;

    public LinkStore(string filePath, LinkStoreFileOperations? files = null, Func<IDisposable>? enterWriter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        FilePath = Path.GetFullPath(filePath);
        _files = files ?? new LinkStoreFileOperations();
        _enterWriter = enterWriter;
    }

    public string FilePath { get; }
    public StoreLoadState State { get; private set; } = StoreLoadState.NotLoaded;

    /// <summary>Restore freeze: refuses every save without blocking the store permanently.</summary>
    internal bool Frozen { get => _frozen; set => _frozen = value; }

    public StoreLoadResult LoadOrCreate()
    {
        // A retry must establish permission to write from scratch.
        _canWrite = false;
        _loadedHash = null;
        byte[] original;
        try
        {
            original = ReadBytes();
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            AppData initialData = AppData.CreateDefault();
            initialData.Normalize();
            if (!WriteData(initialData, createNew: true, out string? error))
                return Failure(StoreLoadState.SaveError, "Výchozí soubor se nepodařilo bezpečně vytvořit. " +
                    "Pokud mezitím vznikl jiný soubor, nebyl přepsán.\n\n" + error);
            _canWrite = true;
            State = StoreLoadState.Created;
            return new(State, initialData);
        }
        catch (Exception exception) when (IsAccessException(exception))
        {
            return Failure(StoreLoadState.AccessError,
                "Datový soubor nelze přečíst. Zápis je zablokován.\n\n" + exception.Message);
        }

        JsonDocument document;
        try
        {
            // Accept historical UTF-8 files with a BOM without changing the backup bytes.
            ReadOnlyMemory<byte> json = original;
            if (original.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
                json = json[3..];
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            return BackupCorruptFile(original, exception);
        }

        using (document)
        {
            try
            {
                JsonElement root = document.RootElement;
                (int version, bool legacy) = ReadSchema(root);
                if (version > AppData.CurrentSchemaVersion)
                    return Failure(StoreLoadState.UnsupportedSchema,
                        $"Soubor používá schéma {version}, ale aplikace podporuje nejvýše " +
                        $"{AppData.CurrentSchemaVersion}. Použijte novější aplikaci. Soubor nebyl změněn.");

                if (legacy || version < AppData.CurrentSchemaVersion)
                    return Failure(StoreLoadState.InvalidData,
                        "Starší schéma vyžaduje samostatně schválenou migraci. Soubor nebyl změněn.");
                ValidateStructure(root);
                AppData data = root.Deserialize<AppData>(JsonOptions)
                    ?? throw new JsonException("Datový soubor neobsahuje data.");
                ValidateModel(data);
                bool migrate = legacy || version < AppData.CurrentSchemaVersion;
                // formatVersion is input-only; retaining it would conflict with schemaVersion.
                if (data.AdditionalData is not null)
                    foreach (string key in data.AdditionalData.Keys.Where(key =>
                        key.Equals("formatVersion", StringComparison.OrdinalIgnoreCase)).ToArray())
                        data.AdditionalData.Remove(key);
                data.Normalize();
                _loadedHash = SHA256.HashData(original);

                string? backupPath = null;
                if (migrate)
                {
                    try
                    {
                        backupPath = CreateBackup(original, "pre-migration");
                    }
                    catch (Exception exception) when (IsAccessException(exception))
                    {
                        return Failure(StoreLoadState.BackupError,
                            "Nelze vytvořit zálohu před migrací. Migrace nebyla zapsána.\n\n" + exception.Message);
                    }
                    if (!WriteData(data, createNew: false, out string? error))
                        return Failure(StoreLoadState.SaveError,
                            "Migraci se nepodařilo uložit. Editace je zablokována.\n\n" + error, backupPath);
                }
                _canWrite = true;
                State = migrate ? StoreLoadState.Migrated : StoreLoadState.Loaded;
                return new(State, data, BackupPath: backupPath);
            }
            catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidDataException)
            {
                // Unknown enums and semantic errors never authorize replacing user data.
                return Failure(StoreLoadState.InvalidData,
                    "Datový soubor obsahuje neplatná nebo nepodporovaná data. " +
                    "Nebyl změněn a zápis je zablokován.\n\n" + exception.Message);
            }
        }
    }

    public bool TrySave(AppData data, out string? errorMessage)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (!_canWrite)
        {
            errorMessage = "Zápis je zablokován. Ukončete a znovu spusťte aplikaci, aby se datový soubor bezpečně načetl.";
            return false;
        }
        if (_frozen)
        {
            errorMessage = FrozenMessage;
            return false;
        }
        try
        {
            if (data.SchemaVersion != AppData.CurrentSchemaVersion)
                throw new InvalidDataException("Uložit lze pouze úspěšně načtené aktuální schéma.");
            ValidateModel(data);
            // Normalize a detached candidate: a failed save must not mutate the UI model.
            AppData candidate = JsonSerializer.Deserialize<AppData>(
                JsonSerializer.SerializeToUtf8Bytes(data, JsonOptions), JsonOptions)!;
            candidate.Normalize();
            return WriteData(candidate, createNew: false, out errorMessage);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidDataException)
        {
            errorMessage = exception.Message;
            return false;
        }
    }

    private const string FrozenMessage = "Změny Pathfinderu jsou zablokované probíhající nebo dokončenou obnovou dat. Změna nebyla uložena.";

    private bool WriteData(AppData data, bool createNew, out string? errorMessage)
    {
        string directory = Path.GetDirectoryName(FilePath)!;
        string temporaryPath = Path.Combine(directory,
            $".{Path.GetFileName(FilePath)}.{Guid.NewGuid():N}.tmp");
        IDisposable? lease = null;
        try
        {
            // The shared restore gate is held from the revision check through publication.
            // Acquisition never waits, so the order relative to the instance mutex cannot deadlock.
            try { lease = _enterWriter?.Invoke(); }
            catch (IOException exception)
            {
                errorMessage = FrozenMessage + "\n\n" + exception.Message;
                return false;
            }
            Directory.CreateDirectory(directory);
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew,
                       FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                JsonSerializer.Serialize(stream, data, JsonOptions);
                stream.Flush(flushToDisk: true);
            }
            byte[] savedHash = SHA256.HashData(File.ReadAllBytes(temporaryPath));
            if (!createNew && (_loadedHash is null ||
                !SHA256.HashData(ReadBytes()).AsSpan().SequenceEqual(_loadedHash)))
            {
                _canWrite = false;
                State = StoreLoadState.AccessError;
                errorMessage = "Soubor se od načtení změnil. Zápis je zablokován. " +
                    "Ukončete a znovu spusťte aplikaci, aby se načetla aktuální data.";
                return false;
            }
            _files.Publish(temporaryPath, FilePath, overwrite: !createNew);
            _loadedHash = savedHash;
            errorMessage = null;
            return true;
        }
        catch (Exception exception) when (IsAccessException(exception) ||
            exception is JsonException or NotSupportedException)
        {
            errorMessage = exception.Message;
            return false;
        }
        finally
        {
            lease?.Dispose();
            try { File.Delete(temporaryPath); }
            catch (Exception exception) when (IsAccessException(exception)) { }
        }
    }

    /// <summary>
    /// Strict read-only parser of the current schema 4 for transfer and restore. It never creates,
    /// backs up or migrates files: older, newer, legacy, corrupt or invalid input throws InvalidDataException.
    /// </summary>
    internal static AppData ParseCurrent(ReadOnlySpan<byte> original)
    {
        try
        {
            ReadOnlySpan<byte> json = original.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }) ? original[3..] : original;
            using var document = JsonDocument.Parse(json.ToArray());
            JsonElement root = document.RootElement;
            (int version, bool legacy) = ReadSchema(root);
            if (legacy || version != AppData.CurrentSchemaVersion)
                throw new InvalidDataException("Datový soubor Pathfinderu nepoužívá aktuální schéma 4.");
            ValidateStructure(root);
            AppData data = root.Deserialize<AppData>(JsonOptions) ?? throw new JsonException("Datový soubor neobsahuje data.");
            ValidateModel(data);
            if (data.AdditionalData is not null)
                foreach (string key in data.AdditionalData.Keys.Where(key =>
                    key.Equals("formatVersion", StringComparison.OrdinalIgnoreCase)).ToArray())
                    data.AdditionalData.Remove(key);
            data.Normalize();
            return data;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or ArgumentException)
        {
            throw new InvalidDataException("Datový soubor Pathfinderu je poškozený nebo neplatný.", exception);
        }
    }

    /// <summary>Validates and serializes a normalized model exactly like a regular save.</summary>
    internal static byte[] Serialize(AppData data)
    {
        if (data.SchemaVersion != AppData.CurrentSchemaVersion)
            throw new InvalidDataException("Uložit lze pouze aktuální schéma.");
        ValidateModel(data);
        return JsonSerializer.SerializeToUtf8Bytes(data, JsonOptions);
    }

    private byte[] ReadBytes()
    {
        using Stream stream = _files.OpenRead(FilePath);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private StoreLoadResult BackupCorruptFile(byte[] original, Exception readException)
    {
        try
        {
            string backupPath = CreateBackup(original, "corrupt");
            return Failure(StoreLoadState.CorruptData,
                "Datový soubor je poškozený. Původní soubor zůstal zachován a jeho přesná záloha je zde:\n" +
                backupPath + "\n\nOpravte nebo obnovte soubor a opakujte načtení.\n\n" + readException.Message,
                backupPath);
        }
        catch (Exception exception) when (IsAccessException(exception))
        {
            return Failure(StoreLoadState.BackupError,
                "Datový soubor je poškozený a nelze vytvořit jeho zálohu. " +
                "Původní soubor nebyl změněn; zápis je zablokován.\n\n" + exception.Message);
        }
    }

    private string CreateBackup(byte[] original, string kind)
    {
        string path = Path.Combine(Path.GetDirectoryName(FilePath)!,
            $"{Path.GetFileNameWithoutExtension(FilePath)}.{kind}-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
        _files.WriteBackup(path, original);
        return path;
    }

    private StoreLoadResult Failure(StoreLoadState state, string message, string? backupPath = null)
    {
        _canWrite = false;
        State = state;
        return new(state, null, message, backupPath);
    }

    private static (int Version, bool Legacy) ReadSchema(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Kořen JSON musí být objekt.");
        int? schema = null, format = null;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool unknownRootProperty = false;
        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (!names.Add(property.Name))
                throw new InvalidDataException("JSON obsahuje duplicitní vlastnost: " + property.Name);
            bool isSchema = property.Name.Equals("schemaVersion", StringComparison.OrdinalIgnoreCase);
            bool isFormat = property.Name.Equals("formatVersion", StringComparison.OrdinalIgnoreCase);
            if (!isSchema && !isFormat)
            {
                // Application metadata (e.g. appVersion) is not a schema declaration.
                // Schema/format aliases still make the declared format ambiguous.
                if (property.Name.Equals("version", StringComparison.OrdinalIgnoreCase) ||
                    property.Name.StartsWith("schema", StringComparison.OrdinalIgnoreCase) ||
                    property.Name.StartsWith("format", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Nerozpoznané označení verze: " + property.Name);
                if (!property.Name.Equals("links", StringComparison.OrdinalIgnoreCase) &&
                    !property.Name.Equals("groups", StringComparison.OrdinalIgnoreCase) &&
                    !property.Name.Equals("settings", StringComparison.OrdinalIgnoreCase))
                    unknownRootProperty = true;
                continue;
            }
            if (property.Value.ValueKind != JsonValueKind.Number ||
                !property.Value.TryGetInt32(out int version) || version < 1)
                throw new InvalidDataException("Verze schématu musí být kladné celé číslo.");
            if (isSchema) schema = version;
            else format = version;
        }
        if (schema.HasValue && format.HasValue && schema != format)
            throw new InvalidDataException("schemaVersion a formatVersion si odporují.");
        if (!schema.HasValue && !format.HasValue && unknownRootProperty)
            throw new InvalidDataException("Nelze určit verzi souboru s neznámými kořenovými vlastnostmi.");
        return (schema ?? format ?? 0, format.HasValue);
    }

    private static void ValidateStructure(JsonElement root)
    {
        ValidateNoDuplicates(root);
        JsonElement links = root.EnumerateObject().FirstOrDefault(p =>
            p.Name.Equals("links", StringComparison.OrdinalIgnoreCase)).Value;
        if (links.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Chybí platné pole links. Prázdný nebo neúplný soubor nelze automaticky opravovat.");
    }

    private static void ValidateNoDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                    throw new InvalidDataException("JSON obsahuje duplicitní vlastnost: " + property.Name);
                ValidateNoDuplicates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement child in element.EnumerateArray()) ValidateNoDuplicates(child);
    }

    private static void ValidateModel(AppData data)
    {
        if (data.Links is null || data.Groups is null || data.Settings is null)
            throw new InvalidDataException("Položky, skupiny ani nastavení nesmějí být null.");
        if (data.Links.Any(item => item is null || string.IsNullOrWhiteSpace(item.Name) ||
                string.IsNullOrWhiteSpace(item.Path) || !Enum.IsDefined(item.IconType)))
            throw new InvalidDataException("Soubor obsahuje neúplnou položku nebo nepodporovanou ikonu.");
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (LinkGroup group in data.Groups)
        {
            if (group is null || string.IsNullOrWhiteSpace(group.Id) ||
                string.IsNullOrWhiteSpace(group.Name) || !ids.Add(group.Id.Trim()) ||
                group.Id.Trim().Equals(LinkGroups.AllId, StringComparison.OrdinalIgnoreCase) || !Enum.IsDefined(group.Icon))
                throw new InvalidDataException("Soubor obsahuje neplatnou nebo duplicitní skupinu.");
        }
        IReadOnlyList<LinkGroup> groups = data.Groups.Count == 0 ? LinkGroups.CreateDefaults() : data.Groups;
        var ranks = new HashSet<int>();
        foreach (LinkItem item in data.Links)
        {
            if (item.RecentRank is < 0 or > AppData.RecentLimit || item.RecentRank != 0 && !ranks.Add(item.RecentRank))
                throw new InvalidDataException("Neplatné nebo duplicitní pořadí historie Pathfinderu.");
            string assignment = string.IsNullOrWhiteSpace(item.GroupId)
                ? item.LegacyGroupName?.Trim() ?? string.Empty : item.GroupId.Trim();
            if (assignment.Length > 0 && !groups.Any(group =>
                    group.Id.Trim().Equals(assignment, StringComparison.OrdinalIgnoreCase) ||
                    group.Name.Trim().Equals(assignment, StringComparison.CurrentCultureIgnoreCase)))
                throw new InvalidDataException("Položka odkazuje na neznámou skupinu: " + item.Name);
        }
        if (data.Settings.GroupViews is null || data.Settings.GroupViews.Keys.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("Neplatné preference skupin.");
        if (!Enum.IsDefined(data.Settings.SortMode))
            throw new InvalidDataException("Nepodporované řazení.");
        IEnumerable<ViewPreferences> views = (data.Settings.GroupViews?.Values
            ?? Enumerable.Empty<ViewPreferences>()).Prepend(data.Settings);
        foreach (ViewPreferences? view in views)
            if (view is null || !Enum.IsDefined(view.ViewMode))
                throw new InvalidDataException("Nepodporovaný režim zobrazení.");
    }

    private static bool IsAccessException(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or SecurityException;

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return options;
    }
}
