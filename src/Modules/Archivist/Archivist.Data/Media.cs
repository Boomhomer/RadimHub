using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>One logical image of a record: a side, or a page of a component. What it declares proves nothing yet.</summary>
/// <param name="Role">front, back, or components/i/pages/j with the positions in the record.</param>
public sealed record MediaSlot(string RecordId, string Role, string Key, string ThumbKey, string Path, string FileName, string OriginalName, string? EmbeddedFormat, JsonNode? PartId, bool IsMainDocumentMirror = false)
{
    /// <summary>A data: text is in the catalogue. Only its first bytes were looked at, see <see cref="EmbeddedFormat"/>.</summary>
    public bool Embedded => EmbeddedFormat != null;
    public bool IsPage => Role.StartsWith("components/", StringComparison.Ordinal);

    /// <summary>All slots that declare anything. A page that only points to the front or back of its record is not another image.</summary>
    public static IEnumerable<MediaSlot> Declared(NativeCatalog catalog) => catalog.Items.SelectMany(Declared);

    public static IEnumerable<MediaSlot> Declared(CatalogItem item)
    {
        string frontPath = "", backPath = "";
        foreach (string side in (string[])["Front", "Back"])
        {
            string prefix = "image" + side;
            if (Slot(item.Id, side.ToLowerInvariant(), item.Raw, prefix, prefix + "Key", prefix + "ThumbKey", prefix + "RelativePath", prefix + "FileName", prefix + "OriginalName", null, false) is { } slot)
            {
                if (side == "Front") frontPath = slot.Path;
                else backPath = slot.Path;
                yield return slot;
            }
        }
        if (item.Raw["components"] is not JsonArray components) yield break;
        var coverRef = DocumentStructure.ReadCoverRef(item.Raw);
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is not JsonObject component || component["pages"] is not JsonArray pages) continue;
            bool isMainDoc = StrictJson.Text(component["componentType"]) == "mainDocument";
            string compId = StrictJson.Text(component["id"]) ?? "";
            for (int j = 0; j < pages.Count; j++)
            {
                if (pages[j] is not JsonObject page) continue;
                string? legacyField = StrictJson.Text(page["legacyImageField"]);
                string pageId = StrictJson.Text(page["id"]) ?? "";
                string pagePath = LegacyContract.Trim(StrictJson.Text(page["relativePath"]) ?? "");
                bool isMirror = (isMainDoc && (
                    (legacyField == "imageFront" && frontPath.Length > 0 && string.Equals(pagePath, frontPath, StringComparison.OrdinalIgnoreCase)) ||
                    (legacyField == "imageBack" && backPath.Length > 0 && string.Equals(pagePath, backPath, StringComparison.OrdinalIgnoreCase))))
                    || (coverRef.HasValue && coverRef.Value.ComponentId == compId && coverRef.Value.PageId == pageId && frontPath.Length > 0 && string.Equals(pagePath, frontPath, StringComparison.OrdinalIgnoreCase));
                if (Slot(item.Id, $"components/{i}/pages/{j}", page, "image", "imageKey", "imageThumbKey", "relativePath", "fileName", "originalName",
                    new JsonArray(component["id"]?.DeepClone(), page["id"]?.DeepClone()), isMirror) is { } slot) yield return slot;
            }
        }
    }

    private static MediaSlot? Slot(string record, string role, JsonObject from, string direct, string key, string thumb, string path, string name, string original, JsonNode? part, bool isMainDocumentMirror)
    {
        string Text(string field) => StrictJson.Text(from[field]) ?? "";
        string? embedded = Text(direct) is var data && data.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? ImageFormat.OfDataUrl(data) : null;
        // 1.7.0 trims a path and nothing else; keys are used exactly.
        var slot = new MediaSlot(record, role, Text(key), Text(thumb), LegacyContract.Trim(Text(path)), Text(name), Text(original), embedded, part, isMainDocumentMirror);
        return slot is { Key: "", ThumbKey: "", Path: "", FileName: "", OriginalName: "", EmbeddedFormat: null } ? null : slot;
    }
}

/// <summary>
/// The format of an image by its first bytes. A name or a declared type is never trusted. A recognized format is no proof that
/// the rest can be decoded; nothing in this library decodes an image, so every output says <see cref="NotVerified"/>.
/// </summary>
internal static class ImageFormat
{
    internal const string NotVerified = "notVerified", Unknown = "bin";

    internal static string OfDataUrl(string url)
    {
        int comma = url.IndexOf(',');
        if (comma < 0 || !url[..comma].EndsWith(";base64", StringComparison.OrdinalIgnoreCase)) return Unknown;
        // 64 characters are 48 bytes, enough for every known header.
        string head = url.Substring(comma + 1, Math.Min(64, url.Length - comma - 1));
        byte[] bytes = new byte[48];
        return Convert.TryFromBase64String(head[..(head.Length / 4 * 4)], bytes, out int count) ? Of(bytes.AsSpan(0, count)) : Unknown;
    }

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
        _ => Unknown
    };
}
