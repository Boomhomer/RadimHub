using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadimHub.Profiles;

/// <summary>Module-owned payload codec and validator. Validators reject invalid data with InvalidDataException.</summary>
public sealed class ProfileFamily<T> where T : notnull
{
    private readonly Action<T> _validate;
    private readonly Func<int, JsonElement, JsonElement>? _upgrade;

    public ProfileFamily(string componentId, string profileKind, int payloadVersion, Action<T> validate)
        : this(componentId, profileKind, payloadVersion, validate, payloadVersion, null) { }

    /// <summary>
    /// A family that also reads payloads of older versions from <paramref name="minimumPayloadVersion"/> on.
    /// <paramref name="upgrade"/> converts such a payload (with its stored version) to the current version; it runs only
    /// for versions below <paramref name="payloadVersion"/> and its result is validated like any current payload.
    /// Stores write only the current version; the first write of an upgraded library keeps a verified copy of the original.
    /// </summary>
    public ProfileFamily(string componentId, string profileKind, int payloadVersion, Action<T> validate,
        int minimumPayloadVersion, Func<int, JsonElement, JsonElement>? upgrade)
    {
        ComponentId = NormalizeKey(componentId, nameof(componentId));
        ProfileKind = NormalizeKey(profileKind, nameof(profileKind));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(payloadVersion);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minimumPayloadVersion);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minimumPayloadVersion, payloadVersion);
        ArgumentNullException.ThrowIfNull(validate);
        if (minimumPayloadVersion < payloadVersion) ArgumentNullException.ThrowIfNull(upgrade);
        PayloadVersion = payloadVersion;
        MinimumPayloadVersion = minimumPayloadVersion;
        _validate = validate;
        _upgrade = upgrade;
    }

    public string ComponentId { get; }
    public string ProfileKind { get; }
    public int PayloadVersion { get; }
    /// <summary>Oldest payload version this family still reads; equal to <see cref="PayloadVersion"/> without an upgrade.</summary>
    public int MinimumPayloadVersion { get; }

    /// <summary>The payload of a stored version as a current payload; newer and unsupported versions are refused.</summary>
    internal JsonElement Upgrade(int version, JsonElement payload)
    {
        if (version > PayloadVersion)
            throw new InvalidDataException("Profil pochází z novější verze RadimHubu a tato verze ho neumí přečíst.");
        if (version < MinimumPayloadVersion) throw new InvalidDataException("Nepodporovaná verze obsahu profilu.");
        if (version == PayloadVersion) return payload;
        try
        {
            if (payload.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Profil vyžaduje objekt nastavení.");
            var upgraded = _upgrade!(version, payload);
            if (upgraded.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Převod profilu nevrátil objekt nastavení.");
            return upgraded;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new InvalidDataException("Profil starší verze nelze převést.", error);
        }
    }

    internal static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false
    };

    internal JsonElement Encode(T value) => JsonSerializer.SerializeToElement(value, PayloadJson);

    internal T Read(JsonElement payload)
    {
        try
        {
            if (payload.ValueKind != JsonValueKind.Object || payload.Deserialize<T>(PayloadJson) is not { } value)
                throw new InvalidDataException("Profil vyžaduje objekt nastavení.");
            return value;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Neplatný obsah profilu.", error);
        }
    }

    internal JsonElement Normalize(JsonElement payload)
    {
        T value = Read(payload);
        _validate(value);
        return Encode(value);
    }

    private static string NormalizeKey(string value, string parameter)
    {
        if (value is not { Length: > 0 and <= 64 } || !char.IsAsciiLetterOrDigit(value[0]) ||
            value.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            throw new ArgumentException("ID rodiny smí obsahovat pouze ASCII písmena, číslice a pomlčku.", parameter);
        return value.ToLowerInvariant();
    }
}
