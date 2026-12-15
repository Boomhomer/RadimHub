using System.Globalization;
using System.IO.Compression;
using System.Text.Json;

namespace RadimHub.Shell.BackupV2;

/// <summary>
/// SET-09: one row of the restore list. Only the manifest is read (bounded), never the data: the full integrity check runs
/// after the user picks the archive. Rows are ordered by the manifest time, never by file timestamps.
/// </summary>
internal sealed record ArchiveEntry(string File, DateTimeOffset? Created, string Kind, string[] Components, long Length, bool Valid)
{
    public override string ToString()
    {
        string name = Path.GetFileName(File);
        if (!Valid) return name + "  ·  neplatný nebo nepodporovaný archiv";
        string when = Created is { } time ? time.ToLocalTime().ToString("d. M. yyyy  HH:mm", CultureInfo.GetCultureInfo("cs-CZ")) : "čas nedoložen";
        return $"{when}  ·  {KindText(Kind)}  ·  {name}";
    }

    internal static string KindText(string kind) => kind switch
    {
        "manual" => "ruční",
        "scheduled" => "automatická",
        _ => "nedoloženo"
    };
}

internal static class ArchiveList
{
    private const long ManifestLimit = 4L * 1024 * 1024;
    private static readonly EnumerationOptions Top = new() { AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden, IgnoreInaccessible = true };

    /// <summary>The visible .rhbackup files of the folders, newest manifest first; invalid archives last. Off the UI thread.</summary>
    internal static ArchiveEntry[] Scan(IEnumerable<string> folders, CancellationToken token)
    {
        var files = folders.Where(Directory.Exists).SelectMany(folder => Directory.EnumerateFiles(folder, "*.rhbackup", Top))
            .Where(f => !Path.GetFileName(f).StartsWith('.')).Distinct(StringComparer.OrdinalIgnoreCase);
        var entries = new List<ArchiveEntry>();
        foreach (string file in files)
        {
            token.ThrowIfCancellationRequested();
            entries.Add(Read(file));
        }
        return entries.OrderByDescending(e => e.Valid).ThenByDescending(e => e.Created ?? DateTimeOffset.MinValue)
            .ThenBy(e => e.File, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static ArchiveEntry Read(string file)
    {
        long length = 0;
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            length = stream.Length;
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            var manifest = zip.GetEntry("manifest.json");
            if (manifest is null || manifest.Length > ManifestLimit) return Invalid();
            using var content = manifest.Open();
            using var document = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 16 });
            var root = document.RootElement;
            if (Text(root, "format") != "radimhub.backup" || !root.TryGetProperty("version", out var version) ||
                version.ValueKind != JsonValueKind.Number || version.GetInt32() != 2)
                return Invalid();
            DateTimeOffset? created = DateTimeOffset.TryParse(Text(root, "createdUtc"), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var time) ? time : null;
            string[] components = root.TryGetProperty("components", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Select(c => c.ValueKind == JsonValueKind.Object ? Text(c, "id") : null)
                    .OfType<string>().ToArray() : [];
            return new(file, created, Text(root, "kind") ?? "", components, length, true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
            JsonException or InvalidOperationException or FormatException or NotSupportedException)
        {
            return Invalid();
        }

        ArchiveEntry Invalid() => new(file, null, "", [], length, false);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
