using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadimHub.Backup;

public static class BackupComponentIds
{
    public const string Shell = "Shell";
    public const string Rozcestnik = "Rozcestnik";
    public const string ImageConverter = "ImageConverter";
    public const string XmlFeedExplorer = "XmlFeedExplorer";
    public const string Kalendar = "Kalendar";
    public const string Memoir = "Memoir";
}

public sealed record BackupCaptureWarning(string Code, string? TargetId = null);

public sealed class BackupAdapter
{
    private static readonly JsonSerializerOptions PayloadJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    private BackupAdapter(string id, int payloadVersion, int minimumPayloadVersion,
        Func<CancellationToken, ValueTask<JsonElement>> capture, Action<int, JsonElement> validate,
        Func<CancellationToken, ValueTask<(JsonElement Payload, IReadOnlyList<BackupCaptureWarning> Warnings)>>? captureWithWarnings = null)
    {
        Id = id;
        PayloadVersion = payloadVersion;
        MinimumPayloadVersion = minimumPayloadVersion;
        Capture = capture;
        Validate = validate;
        CaptureWithWarnings = captureWithWarnings;
    }

    public string Id { get; }
    /// <summary>Version of the payloads this adapter writes.</summary>
    public int PayloadVersion { get; }
    /// <summary>Oldest payload version the adapter still reads (restore of older backups); equal to <see cref="PayloadVersion"/> by default.</summary>
    public int MinimumPayloadVersion { get; }
    internal Func<CancellationToken, ValueTask<JsonElement>> Capture { get; }
    /// <summary>Validates a stored payload of the given supported version.</summary>
    internal Action<int, JsonElement> Validate { get; }
    private Func<CancellationToken, ValueTask<(JsonElement Payload, IReadOnlyList<BackupCaptureWarning> Warnings)>>?
        CaptureWithWarnings { get; }
    internal Func<CancellationToken, ValueTask<BinaryBackupSnapshot>>? CaptureFiles { get; private init; }

    // The existing registration and V1 capture stay usable with the same component ID and domain validator.
    internal BackupAdapter WithFiles(Func<CancellationToken, ValueTask<BinaryBackupSnapshot>> capture) =>
        new(Id, PayloadVersion, MinimumPayloadVersion, Capture, Validate, CaptureWithWarnings)
        {
            CaptureFiles = capture ?? throw new ArgumentNullException(nameof(capture))
        };

    internal async ValueTask<(JsonElement Payload, IReadOnlyList<BackupCaptureWarning> Warnings)> CaptureForV2Async(
        CancellationToken token) => CaptureWithWarnings is { } capture
            ? await capture(token).ConfigureAwait(false)
            : (await Capture(token).ConfigureAwait(false), []);
    internal bool Supports(int payloadVersion) => payloadVersion >= MinimumPayloadVersion && payloadVersion <= PayloadVersion;

    /// <summary>
    /// The adapter owns the allowlist. Project the live snapshot into a dedicated portable DTO
    /// with explicitly selected fields before returning from readPortable.
    /// </summary>
    public static BackupAdapter Create<T>(string id, int payloadVersion,
        Func<CancellationToken, ValueTask<T>> readPortable, Action<T>? validatePortable = null) where T : class
    {
        if (!IsComponentId(id)) throw new ArgumentException("Neplatné ID komponenty.", nameof(id));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(payloadVersion);
        ArgumentNullException.ThrowIfNull(readPortable);
        return new(id, payloadVersion, payloadVersion,
            async token => JsonSerializer.SerializeToElement(await readPortable(token).ConfigureAwait(false), PayloadJson),
            (_, payload) =>
            {
                var value = payload.Deserialize<T>(PayloadJson) ?? throw new InvalidDataException("Chybí obsah komponenty.");
                validatePortable?.Invoke(value);
            });
    }

    /// <summary>
    /// An adapter that also restores payloads of older versions from <paramref name="minimumPayloadVersion"/> on:
    /// <paramref name="upgrade"/> converts such a payload with its stored version to the current one before validation.
    /// The component's restore reads the version from the backup and must apply the same upgrade.
    /// </summary>
    public static BackupAdapter Create<T>(string id, int payloadVersion,
        Func<CancellationToken, ValueTask<T>> readPortable, Action<T>? validatePortable,
        int minimumPayloadVersion, Func<int, JsonElement, JsonElement> upgrade) where T : class =>
        Create(id, payloadVersion, readPortable, validatePortable, minimumPayloadVersion, upgrade, null);

    /// <summary>Reports structured omissions from the same portable snapshot used for internal V2 capture.</summary>
    public static BackupAdapter Create<T>(string id, int payloadVersion,
        Func<CancellationToken, ValueTask<T>> readPortable, Action<T>? validatePortable,
        int minimumPayloadVersion, Func<int, JsonElement, JsonElement> upgrade,
        Func<T, IReadOnlyList<BackupCaptureWarning>>? reportWarnings) where T : class
    {
        if (!IsComponentId(id)) throw new ArgumentException("Neplatné ID komponenty.", nameof(id));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(payloadVersion);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minimumPayloadVersion);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minimumPayloadVersion, payloadVersion);
        ArgumentNullException.ThrowIfNull(readPortable);
        ArgumentNullException.ThrowIfNull(upgrade);
        return new(id, payloadVersion, minimumPayloadVersion,
            async token => JsonSerializer.SerializeToElement(await readPortable(token).ConfigureAwait(false), PayloadJson),
            (version, payload) =>
            {
                JsonElement current;
                try { current = version == payloadVersion ? payload : upgrade(version, payload); }
                catch (Exception error) when (error is KeyNotFoundException or InvalidOperationException or FormatException)
                { throw new InvalidDataException("Starší obsah komponenty nelze převést.", error); }
                var value = current.Deserialize<T>(PayloadJson) ?? throw new InvalidDataException("Chybí obsah komponenty.");
                validatePortable?.Invoke(value);
            }, reportWarnings is null ? null : async token =>
            {
                var portable = await readPortable(token).ConfigureAwait(false);
                return (JsonSerializer.SerializeToElement(portable, PayloadJson), reportWarnings(portable));
            });
    }

    internal static bool IsComponentId(string? id) =>
        id is { Length: > 0 and <= 64 } && char.IsAsciiLetterOrDigit(id[0]) &&
        id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}

public sealed class BackupRegistry
{
    private readonly Dictionary<string, BackupAdapter> _adapters = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<string> DefaultSelection { get; }

    public BackupRegistry(IEnumerable<BackupAdapter> adapters)
    {
        foreach (var adapter in adapters)
        {
            ArgumentNullException.ThrowIfNull(adapter);
            if (!_adapters.TryAdd(adapter.Id, adapter)) throw new ArgumentException("Duplicitní ID zálohovacího adaptéru.", nameof(adapters));
            if (_adapters.Count > BackupLimits.ComponentCount) throw new ArgumentException("Příliš mnoho zálohovacích adaptérů.", nameof(adapters));
        }
        DefaultSelection = Array.AsReadOnly(_adapters.Keys.ToArray());
    }

    internal BackupAdapter? Find(string id) => _adapters.GetValueOrDefault(id);

    internal IReadOnlyList<BackupAdapter> Select(IReadOnlyCollection<string>? selection)
    {
        selection ??= DefaultSelection;
        if (selection.Count is < 1 or > BackupLimits.ComponentCount)
            throw new ArgumentException("Vyberte alespoň jednu komponentu v podporovaném rozsahu.", nameof(selection));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<BackupAdapter>(selection.Count);
        foreach (string id in selection)
        {
            if (!BackupAdapter.IsComponentId(id) || !seen.Add(id) || Find(id) is not { } adapter)
                throw new ArgumentException("Výběr obsahuje neznámou nebo duplicitní komponentu.", nameof(selection));
            result.Add(adapter);
        }
        return result;
    }
}
