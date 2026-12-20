using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>One record of the browser database. Damaged means that the saved bytes no longer match the manifest. Matching bytes
/// are exactly what the browser held, which is no proof of a usable picture; <paramref name="Format"/> is the first bytes only.</summary>
public sealed record BrowserBlob(string Key, string File, long Length, string Sha256, string DeclaredType, string Format, bool Damaged);

/// <summary>
/// A folder written by the browser export: manifest.json and blobs/NNNNNN.ext with the exact bytes of every image. Loading
/// reads every blob again. A database that could not be read gives no folder at all, so "nothing exported" is never "empty".
/// </summary>
public sealed record BrowserExport(string ManifestSha256, bool Complete, IReadOnlyList<BrowserBlob> Blobs, IReadOnlyList<string> Problems)
{
    public const string Format = "radimnexus.archivist.browser-export", ManifestName = "manifest.json", BlobFolder = "blobs";
    public const string Database = "postcard-images", Store = "images";

    public static BrowserExport Load(string folder, CancellationToken token = default)
    {
        using var root = MediaRoot.Open(folder);
        byte[] bytes;
        using (var file = root.OpenRead(ManifestName))
        {
            if (file.Length > StrictJson.MaxBytes) throw new MigrationException("tooLarge", "Soubor překračuje limit velikosti.");
            file.ReadExactly(bytes = new byte[file.Length]);
        }
        try
        {
            var manifest = StrictJson.Parse(bytes).AsObject();
            if (StrictJson.Text(manifest["format"]) != Format || manifest["version"]!.ToJsonString() != "1" ||
                StrictJson.Text(manifest["database"]) != Database || StrictJson.Text(manifest["store"]) != Store) throw new InvalidOperationException();
            bool complete = manifest["complete"]!.GetValue<bool>();
            var problems = manifest["problems"]!.AsArray().Select(p => p!["reason"]!.GetValue<string>()).ToList();
            var blobs = new List<BrowserBlob>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            byte[] buffer = new byte[1 << 17];
            foreach (var entry in manifest["entries"]!.AsArray().Select(e => e!.AsObject()))
            {
                string name = entry["file"]!.GetValue<string>(), key = entry["key"]!.GetValue<string>(), sha = entry["sha256"]!.GetValue<string>();
                long length = entry["bytes"]!.GetValue<long>();
                if (!IsBlobName(name) || !names.Add(name) || !keys.Add(key)) throw new InvalidOperationException();
                bool damaged = true;
                string format = ImageFormat.Unknown;
                try
                {
                    using var file = root.OpenRead($"{BlobFolder}/{name}");
                    (long actual, string digest, format) = DiskInventory.Digest(file, buffer, token);
                    damaged = actual != length || digest != sha;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                if (damaged) problems.Add("damagedBlob");
                blobs.Add(new(key, name, length, sha, entry["type"]!.GetValue<string>(), format, damaged));
            }
            // Equal lists of keys do not prove equal contents. Without the second reading of all values the copy is only a copy.
            if (manifest["recheckedKeys"]?.GetValue<int>() != manifest["keyCount"]!.GetValue<int>() && !problems.Contains(NotProven)) problems.Add(NotProven);
            if (complete && manifest["keyCount"]!.GetValue<int>() != blobs.Count) problems.Add("keyCountMismatch");
            return new(StrictJson.Sha256(bytes), complete && problems.Count == 0, blobs, problems);
        }
        catch (Exception error) when (error is InvalidOperationException or NullReferenceException or FormatException) { throw new MigrationException("invalidExport", "Složka neobsahuje platný export z prohlížeče.", error); }
    }

    internal const string NotProven = "consistencyNotProven";

    internal static bool IsBlobName(string name) => name.Length is >= 10 and <= 11 && name[6] == '.' && name.Take(6).All(char.IsAsciiDigit) && name[7..].All(char.IsAsciiLetterLower);

    /// <summary>Counts only.</summary>
    public JsonObject Summary() => new()
    {
        ["complete"] = Complete, ["blobs"] = Blobs.Count, ["originalKeys"] = Blobs.Count(b => !IsThumb(b.Key)), ["thumbnailKeys"] = Blobs.Count(b => IsThumb(b.Key)),
        ["recognizedFormat"] = Blobs.Count(b => b.Format != ImageFormat.Unknown), ["notRecognized"] = Blobs.Count(b => b.Format == ImageFormat.Unknown), ["empty"] = Blobs.Count(b => b.Length == 0), ["decoding"] = ImageFormat.NotVerified,
        ["bytes"] = Blobs.Sum(b => b.Length), ["types"] = ImportPlan.Counts(Blobs.Select(b => b.Format)), ["problems"] = ImportPlan.Counts(Problems)
    };

    /// <summary>1.7.0 derives every thumbnail key this way. A thumbnail is a 480 px JPEG and never stands for an original.</summary>
    internal static bool IsThumb(string key) => key.EndsWith("-thumb", StringComparison.Ordinal);
}
