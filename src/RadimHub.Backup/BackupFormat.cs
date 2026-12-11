using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadimHub.Backup;

public static class BackupLimits
{
    public const int DocumentBytes = 64 * 1024 * 1024;
    public const int PayloadBytes = 32 * 1024 * 1024;
    public const int ComponentCount = 64;
    public const int JsonDepth = 48;
}

public enum BackupKind { Manual, Scheduled }
public enum BackupComponentStatus { Supported, UnknownComponent, UnsupportedPayloadVersion }

public sealed record BackupComponent(string Id, int PayloadVersion, JsonElement Payload, BackupComponentStatus Status);
public sealed record BackupDocument(Guid BackupId, DateTimeOffset CreatedUtc, BackupKind Kind, IReadOnlyList<BackupComponent> Components);

internal sealed class BackupFormat(BackupRegistry registry)
{
    private const string Format = "radimhub-backup";
    private const int Version = 1;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = BackupLimits.JsonDepth
    };

    internal sealed record Entry(string Id, int PayloadVersion, JsonElement Payload);
    private sealed record Body(Guid BackupId, DateTimeOffset CreatedUtc, string Kind, Entry[] Components);
    private sealed record Integrity(string Algorithm, string BodySha256);

    internal byte[] Encode(Guid id, DateTimeOffset now, BackupKind kind, Entry[] entries)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(new Body(id, now, kind == BackupKind.Manual ? "manual" : "scheduled", entries), Wire);
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("format", Format);
            json.WriteNumber("formatVersion", Version);
            json.WritePropertyName("body");
            json.WriteRawValue(body, skipInputValidation: true);
            json.WritePropertyName("integrity");
            JsonSerializer.Serialize(json, new Integrity("SHA-256", Convert.ToHexString(SHA256.HashData(body))), Wire);
            json.WriteEndObject();
        }
        return buffer.ToArray();
    }

    internal BackupDocument Read(ReadOnlyMemory<byte> bytes, bool internalDiagnostics = false)
    {
        if (bytes.Length > BackupLimits.DocumentBytes) throw new InvalidDataException("Záloha překročila velikostní limit.");
        if (bytes.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) bytes = bytes[3..];
        try
        {
            StrictUtf8.GetCharCount(bytes.Span);
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { AllowDuplicateProperties = false, MaxDepth = BackupLimits.JsonDepth });
            var root = document.RootElement;
            if (internalDiagnostics && root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("format", out var knownFormat) && knownFormat.ValueKind == JsonValueKind.String)
            {
                if (!knownFormat.ValueEquals(Format))
                    throw new BackupReadException(BackupReadIssue.UnknownFormat, "Unknown JSON backup format.");
                if (root.TryGetProperty("formatVersion", out var storedVersion) && storedVersion.ValueKind == JsonValueKind.Number &&
                    storedVersion.TryGetInt32(out int parsedVersion) && parsedVersion != Version)
                    throw new BackupReadException(BackupReadIssue.Unsupported, "Unsupported JSON backup version.");
            }
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 4 ||
                !root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.String || !format.ValueEquals(Format) ||
                !root.TryGetProperty("formatVersion", out var version) || version.ValueKind != JsonValueKind.Number ||
                !version.TryGetInt32(out int number) || number != Version ||
                !root.TryGetProperty("body", out var body) || body.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("integrity", out var integrity))
                throw new InvalidDataException("Neplatná nebo nepodporovaná obálka zálohy.");

            var digest = integrity.Deserialize<Integrity>(Wire);
            if (digest is not { Algorithm: "SHA-256" } || !BackupFiles.IsDigest(digest.BodySha256) ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(digest.BodySha256), SHA256.HashData(BodyBytes(bytes.Span))))
                throw internalDiagnostics
                    ? new BackupReadException(BackupReadIssue.Integrity, "V1 body hash mismatch.")
                    : new InvalidDataException("Kontrolní součet těla zálohy nesouhlasí.");

            if (!body.TryGetProperty("components", out var components) || components.ValueKind != JsonValueKind.Array ||
                components.GetArrayLength() is < 1 or > BackupLimits.ComponentCount)
                throw new InvalidDataException("Neplatný počet komponent zálohy.");
            if (!body.TryGetProperty("createdUtc", out var time) || time.ValueKind != JsonValueKind.String ||
                time.GetString() is not { } isoTime || !(isoTime.EndsWith('Z') || isoTime.EndsWith("+00:00", StringComparison.Ordinal)))
                throw new InvalidDataException("Čas vytvoření zálohy musí uvádět UTC.");
            var data = body.Deserialize<Body>(Wire)!;
            if (data.BackupId == Guid.Empty || data.CreatedUtc.Offset != TimeSpan.Zero ||
                data.CreatedUtc == default || data.Kind is not ("manual" or "scheduled"))
                throw new InvalidDataException("Neplatná metadata zálohy.");

            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var parsed = new List<BackupComponent>(data.Components.Length);
            foreach (var entry in data.Components)
            {
                if (entry is null || !BackupAdapter.IsComponentId(entry.Id) || !ids.Add(entry.Id) || entry.PayloadVersion < 1)
                    throw new InvalidDataException("Neplatné nebo duplicitní ID či verze komponenty.");
                CheckPayload(entry.Payload);
                var adapter = registry.Find(entry.Id);
                var status = adapter is null ? BackupComponentStatus.UnknownComponent
                    : adapter.Supports(entry.PayloadVersion) ? BackupComponentStatus.Supported
                    : BackupComponentStatus.UnsupportedPayloadVersion;
                if (status == BackupComponentStatus.Supported)
                {
                    try { adapter!.Validate(entry.PayloadVersion, entry.Payload); }
                    catch (Exception error) when (error is JsonException or InvalidDataException)
                    { throw new InvalidDataException($"Neplatný obsah komponenty {entry.Id}.", error); }
                }
                parsed.Add(new(entry.Id, entry.PayloadVersion, entry.Payload, status));
            }
            return new(data.BackupId, data.CreatedUtc, data.Kind == "manual" ? BackupKind.Manual : BackupKind.Scheduled, parsed.AsReadOnly());
        }
        catch (Exception error) when (error is JsonException or DecoderFallbackException)
        {
            throw new InvalidDataException("Neplatný JSON dokument zálohy.", error);
        }
    }

    internal static int CheckPayload(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Obsah komponenty musí být objekt JSON.");
        int size = Encoding.UTF8.GetByteCount(payload.GetRawText());
        if (size > BackupLimits.PayloadBytes) throw new InvalidDataException("Obsah komponenty překročil velikostní limit.");
        return size;
    }

    private static ReadOnlySpan<byte> BodyBytes(ReadOnlySpan<byte> bytes)
    {
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = BackupLimits.JsonDepth });
        reader.Read();
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            bool isBody = reader.ValueTextEquals("body"u8);
            reader.Read();
            int start = (int)reader.TokenStartIndex;
            reader.Skip();
            if (isBody) return bytes[start..(int)reader.BytesConsumed];
        }
        throw new InvalidDataException("Chybí tělo zálohy.");
    }
}
