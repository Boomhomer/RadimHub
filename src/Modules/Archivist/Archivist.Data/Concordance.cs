using System.Text;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

public enum SlotStatus
{
    /// <summary>Found in both places with the same bytes.</summary>
    BothMatch,
    /// <summary>Found more than once with different bytes. The user decides which one is the original.</summary>
    BothConflict,
    BrowserOnly, DiskOnly,
    /// <summary>Found in one place while the other relevant place was not completely examined.</summary>
    BrowserDiskUnknown, DiskBrowserUnknown,
    /// <summary>The image is inside the catalogue itself.</summary>
    Embedded,
    /// <summary>Every relevant place was completely examined and the image is in none.</summary>
    Missing,
    /// <summary>The declared path is unusable and nothing else is declared or found.</summary>
    InvalidReference,
    /// <summary>Not enough evidence: a place was not examined, a blob is damaged, or only a file name is known.</summary>
    Unresolved
}

/// <param name="Flags">Doubts about the link itself, such as a key shared by several records. They do not change the status.</param>
/// <param name="Hints">Possible sources that are not declared, such as a file of the same name. Never used on their own.</param>
public sealed record SlotResult(MediaSlot Slot, SlotStatus Status, string Browser, string Disk, IReadOnlyList<string> Sha256, IReadOnlyList<string> Files, IReadOnlyList<string> Flags, IReadOnlyList<string> Hints);

/// <summary>
/// Compares what the catalogue declares with what really is on the disk and in the browser export. A source that was not
/// given or is incomplete is unknown, not empty.
/// </summary>
public sealed class Concordance
{
    private readonly NativeCatalog _catalog;
    private readonly bool _disk, _browser;
    private Concordance(NativeCatalog catalog, bool disk, bool browser) { _catalog = catalog; _disk = disk; _browser = browser; }

    public IReadOnlyList<SlotResult> Slots { get; private set; } = [];
    public IReadOnlyList<string> OrphanKeys { get; private set; } = [];
    public IReadOnlyList<string> OrphanThumbKeys { get; private set; } = [];
    public IReadOnlyList<string> OrphanFiles { get; private set; } = [];
    public IReadOnlyList<string> CaseCollisions { get; private set; } = [];
    public int Remapped { get; private set; }

    /// <param name="remap">An absolute folder of an old computer that the user declares equal to the scanned root. Only the
    /// lookup changes; the stored path stays as it is.</param>
    public static Concordance Build(NativeCatalog catalog, DiskInventory? disk, BrowserExport? browser, string? remap = null)
    {
        var result = new Concordance(catalog, disk?.Complete == true, browser?.Complete == true);
        var declared = MediaSlot.Declared(catalog).ToArray();
        var files = (disk?.Files ?? []).ToDictionary(f => f.Path, StringComparer.Ordinal);
        var filesIgnoringCase = (disk?.Files ?? []).ToLookup(f => f.Path, StringComparer.OrdinalIgnoreCase);
        var byName = (disk?.Files ?? []).ToLookup(f => Plain(f.Path[(f.Path.LastIndexOf('/') + 1)..]), StringComparer.Ordinal);
        var byHash = (disk?.Files ?? []).ToLookup(f => f.Sha256, StringComparer.Ordinal);
        var blobs = (browser?.Blobs ?? []).ToDictionary(b => b.Key, StringComparer.Ordinal);
        var keyUses = declared.Where(s => s.Key.Length > 0).GroupBy(s => s.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var originalIds = catalog.Identities.Select(i => i!.AsObject()).Where(i => StrictJson.Text(i["section"]) == "postcards")
            .ToDictionary(i => StrictJson.Text(i["id"])!, i => StrictJson.Text(i["originalId"]), StringComparer.Ordinal);
        var usedKeys = new HashSet<string>(StringComparer.Ordinal);
        var usedFiles = new HashSet<string>(StringComparer.Ordinal);
        var slots = new List<SlotResult>();
        var paths = declared.Select(s => Resolve(s.Path)).ToArray();
        var pathUses = paths.Where(p => p.File != null).GroupBy(p => p.File!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

        for (int i = 0; i < declared.Length; i++)
        {
            var slot = declared[i];
            var (lookup, refusal, file, remapped) = paths[i];
            if (remapped) result.Remapped++;
            var flags = new List<string>();
            var hints = new List<string>();
            var hashes = new List<string>();
            var sources = new List<string>();

            // 1.7.0 can keep a second copy of a side under img:<path> and prefers it.
            var keys = new List<string>();
            if (slot.Key.Length > 0) keys.Add(slot.Key);
            if (!slot.IsPage && slot.Path.Length > 0) keys.Add("img:" + slot.Path.Replace('\\', '/'));
            if (slot.ThumbKey.Length > 0) usedKeys.Add(slot.ThumbKey);
            bool damaged = false, found = false;
            foreach (string key in keys.Distinct(StringComparer.Ordinal))
            {
                usedKeys.Add(key);
                if (!blobs.TryGetValue(key, out var blob)) continue;
                if (BrowserExport.IsThumb(key)) { flags.Add("keyIsThumbnail"); damaged = true; continue; }
                if (blob.Damaged) { flags.Add("damagedBlob"); damaged = true; continue; }
                found = true;
                hashes.Add(blob.Sha256);
                sources.Add($"browser:{BrowserExport.BlobFolder}/{blob.File}");
            }
            bool keyed = slot.Key.Length > 0;
            string inBrowser = found ? "present" : damaged ? "unknown" : !keyed && !(browser != null && keys.Count > 0) ? "notDeclared" : result._browser ? "absent" : "unknown";
            if (keyed)
            {
                if (keyUses[slot.Key] > 1) flags.Add("sharedKey");
                if (slot.Key.StartsWith("-image", StringComparison.Ordinal) || slot.Key.StartsWith("__draft__", StringComparison.Ordinal)) flags.Add("draftKey");
                else if (!slot.Key.StartsWith("img:", StringComparison.Ordinal) && !slot.Key.StartsWith(Owner(slot) + "_", StringComparison.Ordinal)) flags.Add("foreignKey");
            }

            string onDisk = slot.Path.Length == 0 ? "notDeclared" : refusal != null ? "invalid" : file != null ? "present" : result._disk ? "absent" : "unknown";
            if (refusal != null) flags.Add("path." + refusal);
            if (file != null)
            {
                usedFiles.Add(file);
                hashes.Add(files[file].Sha256);
                sources.Add("disk:" + file);
                if (file != lookup) flags.Add("pathCaseDiffers");
                if (files[file].Format == "bin") flags.Add("notAnImage");
                if (pathUses[file] > 1) flags.Add("sharedPath");
            }

            if (disk != null && onDisk != "present")
            {
                foreach (string name in new[] { slot.Path[(slot.Path.Replace('\\', '/').LastIndexOf('/') + 1)..], slot.FileName, slot.OriginalName }.Where(n => n.Length > 0).Select(Plain).Distinct(StringComparer.Ordinal))
                    hints.AddRange(byName[name].Select(f => "sameName:" + f.Path));
                hints.AddRange(hashes.SelectMany(h => byHash[h]).Select(f => "sameContent:" + f.Path));
            }
            if (!found && slot.ThumbKey.Length > 0 && blobs.ContainsKey(slot.ThumbKey)) hints.Add("thumbnailInBrowser");
            if (slot.Embedded && (found || file != null)) flags.Add("alsoEmbedded");

            var status = (found, file != null) switch
            {
                _ when hashes.Distinct(StringComparer.Ordinal).Count() > 1 => SlotStatus.BothConflict,
                (true, true) => SlotStatus.BothMatch,
                // Without a declared path the file can still lie in the folder under its name, so the disk is relevant too.
                (true, false) => result._disk ? SlotStatus.BrowserOnly : SlotStatus.BrowserDiskUnknown,
                (false, true) => inBrowser is "absent" or "notDeclared" && result._browser ? SlotStatus.DiskOnly : SlotStatus.DiskBrowserUnknown,
                _ when slot.Embedded => SlotStatus.Embedded,
                _ when damaged || (!keyed && slot.Path.Length == 0) => SlotStatus.Unresolved,
                _ when onDisk == "invalid" && inBrowser is "absent" or "notDeclared" => SlotStatus.InvalidReference,
                _ when result._browser && result._disk => SlotStatus.Missing,
                _ => SlotStatus.Unresolved
            };
            slots.Add(new(slot, status, inBrowser, onDisk, [.. hashes.Distinct(StringComparer.Ordinal)], sources, flags, [.. hints.Distinct(StringComparer.Ordinal)]));
        }
        result.Slots = slots;
        var orphans = blobs.Keys.Where(k => !usedKeys.Contains(k)).Order(StringComparer.Ordinal).ToArray();
        result.OrphanKeys = [.. orphans.Where(k => !BrowserExport.IsThumb(k))];
        result.OrphanThumbKeys = [.. orphans.Where(BrowserExport.IsThumb)];
        result.OrphanFiles = [.. files.Values.Where(f => f.Format != "bin" && !usedFiles.Contains(f.Path)).Select(f => f.Path).Order(StringComparer.Ordinal)];
        result.CaseCollisions = [.. filesIgnoringCase.Where(g => g.Count() > 1).SelectMany(g => g).Select(f => f.Path).Order(StringComparer.Ordinal)];
        return result;

        string Owner(MediaSlot slot) => originalIds.TryGetValue(slot.RecordId, out string? original) ? LegacyContract.Trim(original ?? "\0") : LegacyContract.Trim(slot.RecordId);

        (string Lookup, string? Refusal, string? File, bool Remapped) Resolve(string path)
        {
            bool mapped = false;
            if (path.Length > 0 && remap != null && Under(remap, path) is { } rest) { path = rest; mapped = true; }
            if (path.Length == 0) return ("", null, null, false);
            if (RelativePath.Refusal(path, out var segments) is { } refusal) return (path, refusal, null, false);
            string joined = string.Join('/', segments);
            // Windows opens a name regardless of case; with several candidates none is chosen.
            string? file = files.ContainsKey(joined) ? joined : filesIgnoringCase[joined].ToArray() is [var only] ? only.Path : null;
            return (joined, null, file, mapped);
        }
    }

    private static string? Under(string folder, string path)
    {
        string prefix = folder.Replace('\\', '/').TrimEnd('/') + "/", text = path.Replace('\\', '/');
        return prefix.Length > 1 && text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? text[prefix.Length..] : null;
    }

    // Only for hints: the two Unicode encodings of an accented letter and the case are the same name to a person.
    private static string Plain(string name) => name.Normalize(NormalizationForm.FormC).ToUpperInvariant();

    /// <summary>Counts only. Safe to share.</summary>
    public JsonObject Summary() => new()
    {
        ["sources"] = new JsonObject { ["catalog"] = "declarations only", ["disk"] = _disk ? "complete" : "unknown", ["browser"] = _browser ? "complete" : "unknown" },
        ["slots"] = Slots.Count, ["componentPages"] = Slots.Count(s => s.Slot.IsPage),
        ["status"] = new JsonObject(Enum.GetValues<SlotStatus>().Select(s => KeyValuePair.Create(Name(s), (JsonNode?)Slots.Count(r => r.Status == s)))),
        ["flags"] = ImportPlan.Counts(Slots.SelectMany(s => s.Flags.Distinct())), ["hints"] = ImportPlan.Counts(Slots.SelectMany(s => s.Hints.Select(h => h.Split(':')[0]).Distinct())),
        ["orphanBrowserOriginals"] = OrphanKeys.Count, ["orphanBrowserThumbnails"] = OrphanThumbKeys.Count, ["orphanFiles"] = OrphanFiles.Count, ["remappedPaths"] = Remapped, ["caseCollisions"] = CaseCollisions.Count
    };

    /// <summary>The complete mapping of logical images to verified bytes. Private: it contains IDs, keys and paths.</summary>
    public JsonObject Details()
    {
        var result = new JsonObject { ["format"] = "radimnexus.archivist.concordance", ["version"] = 1, ["sourceSha256"] = StrictJson.Text(_catalog.Source["sha256"]), ["summary"] = Summary() };
        result["media"] = new JsonArray([.. Slots.Select(s => (JsonNode)new JsonObject
        {
            ["record"] = s.Slot.RecordId, ["role"] = s.Slot.Role, ["part"] = s.Slot.PartId?.DeepClone(), ["key"] = s.Slot.Key, ["path"] = s.Slot.Path, ["fileName"] = s.Slot.FileName,
            ["status"] = Name(s.Status), ["browser"] = s.Browser, ["disk"] = s.Disk, ["sha256"] = List(s.Sha256), ["verifiedSources"] = List(s.Files), ["flags"] = List(s.Flags), ["hints"] = List(s.Hints)
        })]);
        result["orphanBrowserKeys"] = List([.. OrphanKeys, .. OrphanThumbKeys]);
        result["orphanFiles"] = List(OrphanFiles);
        result["caseCollisions"] = List(CaseCollisions);
        return result;
    }

    private static string Name<T>(T value) where T : struct, Enum => char.ToLowerInvariant(value.ToString()[0]) + value.ToString()[1..];
    private static JsonArray List(IEnumerable<string> values) => [.. values.Select(v => (JsonNode)v)];
}
