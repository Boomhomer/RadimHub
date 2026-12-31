using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadimHub.Backup.V2;

internal sealed record Manifest(string Format, int Version, Guid BackupId, string CreatedUtc,
    string Kind, string Scope, Component[] Components, Entry[] Entries, Warning[] Warnings)
{
    public const string EntryName = "manifest.json";
    public const string FormatId = "radimhub.backup";
    public const int FormatVersion = 2;

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 16
    };
}

internal sealed record Component(string Id, int PayloadVersion, string Payload, FileReference[] Files);
internal sealed record FileReference(string Id, string Entry);
internal sealed record Entry(string Name, long Size, string Sha256, string Compression);
internal sealed record Warning(string ComponentId, string Code, string? TargetId = null);

internal sealed record Budgets(int DataEntries, int DirectoryBytes, int ManifestBytes, int PayloadBytes,
    long ExpandedBytes, long ArchiveBytes)
{
    public const long GiB = 1L << 30;
    public static readonly Budgets Internal = new(10_000, 2 * 1024 * 1024, 4 * 1024 * 1024,
        8 * 1024 * 1024, 10 * GiB, 10 * GiB);
}
