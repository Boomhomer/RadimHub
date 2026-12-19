using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>One logical image of a record: a side, or a page of a component. What it declares proves nothing yet.</summary>
/// <param name="Role">front, back, or components/i/pages/j with the positions in the record.</param>
public sealed record MediaSlot(string RecordId, string Role, string Key, string ThumbKey, string Path, string FileName, string OriginalName, bool Embedded, JsonNode? PartId)
{
    public bool IsPage => Role.StartsWith("components/", StringComparison.Ordinal);

    /// <summary>All slots that declare anything. A page that only points to the front or back of its record is not another image.</summary>
    public static IEnumerable<MediaSlot> Declared(NativeCatalog catalog)
    {
        foreach (var item in catalog.Items)
        {
            foreach (string side in (string[])["Front", "Back"])
            {
                string prefix = "image" + side;
                if (Slot(item.Id, side.ToLowerInvariant(), item.Raw, prefix, prefix + "Key", prefix + "ThumbKey", prefix + "RelativePath", prefix + "FileName", prefix + "OriginalName", null) is { } slot) yield return slot;
            }
            if (item.Raw["components"] is not JsonArray components) continue;
            for (int i = 0; i < components.Count; i++)
            {
                if (components[i] is not JsonObject component || component["pages"] is not JsonArray pages) continue;
                for (int j = 0; j < pages.Count; j++)
                    if (pages[j] is JsonObject page && Slot(item.Id, $"components/{i}/pages/{j}", page, "image", "imageKey", "imageThumbKey", "relativePath", "fileName", "originalName",
                        new JsonArray(component["id"]?.DeepClone(), page["id"]?.DeepClone())) is { } slot) yield return slot;
            }
        }
    }

    private static MediaSlot? Slot(string record, string role, JsonObject from, string direct, string key, string thumb, string path, string name, string original, JsonNode? part)
    {
        string Text(string field) => StrictJson.Text(from[field]) ?? "";
        bool embedded = Text(direct).StartsWith("data:", StringComparison.OrdinalIgnoreCase);
        // 1.7.0 trims a path and nothing else; keys are used exactly.
        var slot = new MediaSlot(record, role, Text(key), Text(thumb), LegacyContract.Trim(Text(path)), Text(name), Text(original), embedded, part);
        return slot is { Key: "", ThumbKey: "", Path: "", FileName: "", OriginalName: "", Embedded: false } ? null : slot;
    }
}

/// <summary>The format of an image by its first bytes. A name or a declared type is never trusted.</summary>
internal static class ImageFormat
{
    internal const int HeaderBytes = 32;

    internal static string Of(ReadOnlySpan<byte> b) => b switch
    {
        [0xFF, 0xD8, 0xFF, ..] => "jpg",
        [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, ..] => "png",
        [(byte)'G', (byte)'I', (byte)'F', (byte)'8', ..] => "gif",
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..] => "webp",
        [(byte)'I', (byte)'I', 0x2A, 0x00, ..] or [(byte)'M', (byte)'M', 0x00, 0x2A, ..] => "tif",
        [_, _, _, _, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'a', (byte)'v', (byte)'i', ..] => "avif",
        [_, _, _, _, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'h', (byte)'e', ..] or [_, _, _, _, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'m', (byte)'i', (byte)'f', ..] => "heic",
        [(byte)'B', (byte)'M', _, _, _, _, 0, 0, 0, 0, ..] => "bmp",
        _ => "bin"
    };
}
