using System.Globalization;
using System.Text;
using System.Text.Json;

namespace RadimHub.Backup.V2;

internal static class V2ReadRules
{
    internal static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static void Require(bool condition, string message, BackupReadIssue issue = BackupReadIssue.Structure)
    {
        if (!condition)
            throw new BackupReadException(issue, message);
    }

    internal static DateTimeOffset Timestamp(Manifest manifest) =>
        DateTimeOffset.Parse(manifest.CreatedUtc, CultureInfo.InvariantCulture, DateTimeStyles.None);

    internal static JsonElement JsonPayload(ReadOnlyMemory<byte> bytes)
    {
        try
        {
            _ = StrictUtf8.GetCharCount(bytes.Span);
            using var document = JsonDocument.Parse(bytes, new()
            {
                MaxDepth = BackupLimits.JsonDepth,
                AllowDuplicateProperties = false
            });
            Require(document.RootElement.ValueKind == JsonValueKind.Object, "Expected a JSON payload object.");
            return document.RootElement.Clone();
        }
        catch (Exception error) when (error is JsonException or DecoderFallbackException)
        {
            throw new BackupReadException(BackupReadIssue.Structure, "Invalid JSON payload.");
        }
    }
}
