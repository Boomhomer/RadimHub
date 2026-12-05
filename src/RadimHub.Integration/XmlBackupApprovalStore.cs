using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Core;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Integration;

/// <summary>
/// The local approval of the free text in the XML Feed Explorer backup (SPB-07E.5): the fingerprint of the exact reviewed
/// configuration snapshot. It lives only on this computer, next to the Shell settings; no backup carries it and no restore
/// writes it. Any change of the XML configuration changes the fingerprint, so its free text needs a new approval.
/// A missing, unreadable or invalid document means no approval; nothing is approved by default.
/// </summary>
public sealed class XmlBackupApprovalStore(HubPaths paths, Func<IDisposable>? enterWriter = null)
{
    public const string FileName = "xml-backup-approval.json";
    private const int MaxBytes = 4 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 4,
        AllowDuplicateProperties = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };
    private readonly DocumentFile _file = new(Path.Combine(paths.ShellDirectory, FileName));

    /// <summary>The approved fingerprint, or null when nothing valid is approved.</summary>
    public string? Approved()
    {
        try
        {
            var info = new FileInfo(_file.FilePath);
            if (!info.Exists || info.Length > MaxBytes) return null;
            return _file.Read().Bytes is { } bytes ? Decode(bytes) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Approves exactly the reviewed fingerprint, through the shared writer gate.</summary>
    public void Approve(string fingerprint)
    {
        if (!IsFingerprint(fingerprint)) throw new ArgumentException("Neplatný otisk schváleného obsahu.", nameof(fingerprint));
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new Approval(1, fingerprint, DateTimeOffset.UtcNow), Json);
        using var lease = enterWriter?.Invoke();
        Directory.CreateDirectory(paths.ShellDirectory);
        LocalStoragePath.Require(_file.FilePath, ".write.lock");
        _file.Write(_file.Read().Revision, bytes);
    }

    private static string? Decode(byte[] bytes)
    {
        try
        {
            var approval = JsonSerializer.Deserialize<Approval>(bytes, Json);
            return approval is { Version: 1 } && IsFingerprint(approval.Fingerprint) ? approval.Fingerprint : null;
        }
        catch (JsonException) { return null; }
    }

    private static bool IsFingerprint(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private sealed record Approval(int Version, string Fingerprint, DateTimeOffset ApprovedUtc);
}
