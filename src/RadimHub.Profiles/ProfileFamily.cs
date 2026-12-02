using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadimHub.Profiles;

/// <summary>Module-owned payload codec and validator. Validators reject invalid data with InvalidDataException.</summary>
public sealed class ProfileFamily<T> where T : notnull
{
    private readonly Action<T> _validate;

    public ProfileFamily(string componentId, string profileKind, int payloadVersion, Action<T> validate)
    {
        ComponentId = NormalizeKey(componentId, nameof(componentId));
        ProfileKind = NormalizeKey(profileKind, nameof(profileKind));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(payloadVersion);
        ArgumentNullException.ThrowIfNull(validate);
        PayloadVersion = payloadVersion;
        _validate = validate;
    }

    public string ComponentId { get; }
    public string ProfileKind { get; }
    public int PayloadVersion { get; }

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
