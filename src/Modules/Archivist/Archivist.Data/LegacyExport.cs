using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>
/// A file for PostcardCollector 1.7.0, separate from the lossless native format. The old application can drop or change
/// values when it loads the file, and it knows nothing of the quarantine, the original IDs and the conflicts. Both are
/// listed before anything is written; an export with losses needs the consent to that very list.
/// </summary>
public sealed class LegacyExport
{
    private LegacyExport(byte[] bytes, IReadOnlyList<Difference> losses, int defaults, JsonObject nativeOnly)
    {
        Bytes = bytes; Losses = losses; FilledDefaults = defaults; NativeOnly = nativeOnly;
        Id = StrictJson.Sha256([.. bytes, .. Encoding.UTF8.GetBytes(string.Join('\n', losses) + nativeOnly.ToJsonString())])[..16];
    }

    public string Id { get; }
    /// <summary>Values that 1.7.0 itself drops or changes after loading this file.</summary>
    public IReadOnlyList<Difference> Losses { get; }
    /// <summary>Missing fields that 1.7.0 fills with its defaults. Nothing is lost.</summary>
    public int FilledDefaults { get; }
    /// <summary>Information that the file cannot carry at all.</summary>
    public JsonObject NativeOnly { get; }
    public bool IsLossless => Losses.Count == 0 && NativeOnly.Count == 0;
    internal byte[] Bytes { get; }

    public static LegacyExport Prepare(NativeCatalog catalog)
    {
        JsonNode root = catalog.Catalog.DeepClone();
        if (StrictJson.Text(catalog.Source["shape"]) == "array" && root.AsObject().Count == 1)
        {
            var bare = root["postcards"]!;
            root.AsObject().Remove("postcards");
            root = bare;
        }
        var only = new JsonObject();
        void Count(string name, int count) { if (count > 0) only[name] = count; }
        Count("setAside", catalog.SetAside.Count);
        Count("originalIdentities", catalog.Identities.Count);
        Count("openConflicts", catalog.Conflicts.Count(c => StrictJson.Text(c!["state"]) == "open"));
        Count("mediaManifest", catalog.Media == null ? 0 : 1);

        JsonNode expected = root is JsonArray list ? new JsonObject { ["postcards"] = list.DeepClone() } : root;
        var differences = StrictJson.Differences(expected, Legacy170.Import(root));
        return new(StrictJson.Write(root), [.. differences.Where(d => d.Kind != DifferenceKind.Added)], differences.Count(d => d.Kind == DifferenceKind.Added), only);
    }

    public void Save(string target, string? consent)
    {
        if (!IsLossless && consent != Id) throw new MigrationException("lossesNotAccepted", "Export pro 1.7.0 by ztratil data. Potvrďte číslo předloženého výpisu.");
        NewFile.Write(target, Bytes);
    }

    /// <summary>Counts only. The kinds are names of 1.7.0 fields; any other name is reported as (unknown).</summary>
    public JsonObject Summary() => new()
    {
        ["exportId"] = Id, ["lossless"] = IsLossless, ["imagesIncluded"] = false, ["nativeOnly"] = NativeOnly.DeepClone(), ["filledDefaults"] = FilledDefaults,
        ["losses"] = ImportPlan.Counts(Losses.Select(l => $"{l.Kind.ToString().ToLowerInvariant()} {Place(l.Pointer)}"))
    };

    private static string Place(string pointer)
    {
        var parts = pointer.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(p => !int.TryParse(p, out _)).ToArray();
        var known = LegacyContract.Root.Keys.Concat(LegacyContract.Record.Keys).Concat(LegacyContract.Location.Keys).Concat(LegacyContract.Component.Keys).Concat(LegacyContract.Page.Keys)
            .Concat(LegacyContract.Collection.Keys).Concat(LegacyContract.Place.Keys).Concat(["(order)", "items", "labels", "typography", "version", "ignoredWarnings"]).ToHashSet(StringComparer.Ordinal);
        return string.Join('/', parts.SelectMany(p => p.Split(' ')).Select(p => known.Contains(p) ? p : "(unknown)"));
    }
}
