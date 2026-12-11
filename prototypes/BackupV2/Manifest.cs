using System.Text.Json;
using System.Text.Json.Serialization;

namespace BackupV2;

internal sealed record Manifest(string Format, int Version, Guid BackupId, DateTimeOffset CreatedUtc,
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
internal sealed record CaptureItem(long Size, Func<Stream> Open, bool Compress, string? LogicalId = null);
internal sealed record CaptureComponent(string Id, int PayloadVersion, CaptureItem Payload, CaptureItem[] Files);

internal sealed record Budgets(int DataEntries, int DirectoryBytes, int ManifestBytes, int PayloadBytes,
    long ExpandedBytes, long ArchiveBytes)
{
    public const long GiB = 1L << 30;
    public static readonly Budgets Qualification = new(10_000, 2 * 1024 * 1024, 4 * 1024 * 1024,
        1024 * 1024, 10 * GiB, 10 * GiB);
}
