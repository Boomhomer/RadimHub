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
}

public sealed class BackupAdapter
{
    private static readonly JsonSerializerOptions PayloadJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    private BackupAdapter(string id, int payloadVersion, Func<CancellationToken, ValueTask<JsonElement>> capture,
        Action<JsonElement> validate)
    {
        Id = id;
        PayloadVersion = payloadVersion;
        Capture = capture;
        Validate = validate;
    }

    public string Id { get; }
    public int PayloadVersion { get; }
    internal Func<CancellationToken, ValueTask<JsonElement>> Capture { get; }
    internal Action<JsonElement> Validate { get; }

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
        return new(id, payloadVersion,
            async token => JsonSerializer.SerializeToElement(await readPortable(token).ConfigureAwait(false), PayloadJson),
            payload =>
            {
                var value = payload.Deserialize<T>(PayloadJson) ?? throw new InvalidDataException("Chybí obsah komponenty.");
                validatePortable?.Invoke(value);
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
