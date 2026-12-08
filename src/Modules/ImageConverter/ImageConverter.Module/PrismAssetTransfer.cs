using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using RadimHub.Backup;
using RadimHub.ImageProcessing;
using RadimHub.Profiles;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.ImageConverter;

/// <summary>
/// A library asset with its content, as a backup and a profile package carry it (IC-D). The content travels as Base64 and
/// is checked against its size and SHA-256 before anything uses it.
/// </summary>
internal sealed record PrismPortableAsset(
    Guid Id, string Name, string Category, string OriginalName,
    [property: JsonConverter(typeof(JsonStringEnumConverter<ImageFileFormat>))] ImageFileFormat Format,
    int Width, int Height, long Bytes, bool HasAlpha, DateTime ImportedUtc, string Sha256, byte[] Data)
{
    internal PrismAsset Record => new(Id, Name, Category, OriginalName, Format, Width, Height, Bytes, HasAlpha, ImportedUtc, Sha256);

    internal static PrismPortableAsset Of(PrismAsset a, byte[] data) =>
        new(a.Id, a.Name, a.Category, a.OriginalName, a.Format, a.Width, a.Height, a.Bytes, a.HasAlpha, a.ImportedUtc, a.Sha256, data);

    /// <summary>Checks the records like a library manifest and every content against its size and SHA-256.</summary>
    internal static PrismAssetManifest Validate(IReadOnlyList<PrismPortableAsset>? assets)
    {
        if (assets is null || assets.Any(a => a is null)) throw new InvalidDataException("Grafické podklady jsou neúplné.");
        var manifest = new PrismAssetManifest(PrismAssetManifest.DocumentFormat, PrismAssetManifest.CurrentVersion, [.. assets.Select(a => a.Record)]);
        PrismAssetLibrary.Validate(manifest);
        foreach (var asset in assets)
            if (asset.Data is null || asset.Data.LongLength != asset.Bytes || ImageAsset.HashOf(asset.Data) != asset.Sha256)
                throw new InvalidDataException($"Data grafického podkladu „{asset.Name}“ jsou poškozená (nesouhlasí otisk obsahu).");
        return manifest;
    }
}

/// <summary>Result of merging incoming assets into a library.</summary>
/// <param name="Manifest">The resulting library.</param>
/// <param name="Remap">Incoming asset ID → ID in the resulting library, only for IDs that change.</param>
/// <param name="Content">
/// Every incoming content the resulting library takes from the incoming data, also content the local library already names
/// (IC-D7, review P2-01): whether a local copy is intact is checked again when the content is written, so a copy damaged
/// after the preview is still repaired from the verified incoming content.
/// </param>
/// <param name="Repaired">Hashes of local assets whose copy was missing or damaged at planning and is restored from the incoming content.</param>
internal sealed record PrismAssetMergeResult(PrismAssetManifest Manifest, IReadOnlyDictionary<Guid, Guid> Remap,
    IReadOnlyList<PrismPortableAsset> Content, IReadOnlySet<string> Repaired);

/// <summary>
/// The one deterministic merge of incoming assets shared by the restore targets of assets, profiles and workspace (IC-D):
/// the same ID with the same content changes nothing; the same content under another ID uses the local asset; the same ID
/// with other content gets a new ID derived from both; a taken name gets a number. Local assets are never removed.
/// Replacing adopts the incoming library exactly. No incoming assets (backups before IC-D) leave the library unchanged.
/// The identity of content is its hash in the manifest; its physical copy is a separate question (IC-D7, review P2-01):
/// a local asset whose copy is missing or damaged keeps its identity and is repaired from the identical incoming content.
/// </summary>
internal static class PrismAssetMerge
{
    private static readonly IReadOnlyDictionary<Guid, Guid> NoRemap = new Dictionary<Guid, Guid>();
    private static readonly IReadOnlySet<string> NoRepair = new HashSet<string>();

    /// <param name="intact">Whether the local copy of an asset is intact; null when only references matter (no content is written).</param>
    internal static PrismAssetMergeResult Plan(PrismAssetManifest local, IReadOnlyList<PrismPortableAsset>? incoming, RestoreMode mode,
        Func<PrismAsset, bool>? intact = null)
    {
        if (incoming is null) return new(local, NoRemap, [], NoRepair);
        var damaged = intact is null ? NoRepair
            : local.Assets.Where(a => !intact(a)).Select(a => a.Sha256).ToHashSet(StringComparer.Ordinal);
        IReadOnlySet<string> Repaired() => incoming.Select(a => a.Sha256).Where(damaged.Contains).ToHashSet(StringComparer.Ordinal);
        if (mode == RestoreMode.Replace)
        {
            var replaced = local with { Assets = [.. incoming.Select(a => a.Record)] };
            PrismAssetLibrary.Validate(replaced);
            return new(replaced, NoRemap, [.. incoming], Repaired());
        }
        var result = local;
        var remap = new Dictionary<Guid, Guid>();
        var content = new List<PrismPortableAsset>();
        foreach (var asset in incoming)
        {
            if (result.Assets.FirstOrDefault(a => a.Sha256 == asset.Sha256) is { } same)
            {
                if (same.Id != asset.Id) remap[asset.Id] = same.Id;
                content.Add(asset);
                continue;
            }
            Guid id = asset.Id;
            if (result.Assets.Any(a => a.Id == id))
            {
                id = DerivedId(asset.Id, asset.Sha256);
                for (int i = 1; result.Assets.Any(a => a.Id == id) || incoming.Any(a => a.Id == id); i++) id = DerivedId(asset.Id, asset.Sha256 + i);
                remap[asset.Id] = id;
            }
            var record = asset.Record with { Id = id, Name = PrismAssetLibrary.UniqueName(result, asset.Name, null) };
            result = result with { Assets = result.Assets.Add(record) };
            content.Add(asset);
        }
        PrismAssetLibrary.Validate(result);
        return new(result, remap, content, Repaired());
    }

    /// <summary>A stable identity for incoming content whose ID is taken locally by other content.</summary>
    internal static Guid DerivedId(Guid id, string salt)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes("radimnexus-prism-asset:" + id.ToString("D") + ":" + salt));
        hash[7] = (byte)(hash[7] & 0x0F | 0x50);
        hash[8] = (byte)(hash[8] & 0x3F | 0x80);
        return new Guid(hash.AsSpan(0, 16));
    }

    /// <summary>The profile with its graphic steps pointing at the remapped assets.</summary>
    internal static ConverterProfile Remap(ConverterProfile profile, IReadOnlyDictionary<Guid, Guid> remap)
    {
        if (remap.Count == 0 || profile.Operations.IsDefault || !profile.AssetIds().Any(remap.ContainsKey)) return profile;
        return profile with
        {
            Operations = [.. profile.Operations.Select(operation => operation.Overlay is { } overlay && remap.TryGetValue(overlay.AssetId, out var id)
                ? operation with { Overlay = overlay with { AssetId = id } } : operation)]
        };
    }

    /// <summary>Refuses a profile whose graphic steps name an asset the library does not hold.</summary>
    internal static void RequireAssets(string what, ConverterProfile profile, PrismAssetManifest manifest)
    {
        foreach (var id in profile.AssetIds())
            if (manifest.Assets.All(a => a.Id != id))
                throw new InvalidDataException($"{what} odkazuje na grafický podklad, který není v knihovně ani v přenášených datech.");
    }
}

/// <summary>
/// Export and import of a Prism profile with its graphic assets (IC-D). A profile without graphics keeps the plain profile
/// export of the profile library, byte for byte. A profile with graphics becomes a package: the plain export and each asset
/// it uses once, with its content. Importing writes the assets first and the profile after them; when the profile import
/// fails, the assets it added are removed again, so no profile ever names an asset that was not imported.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal static class PrismProfilePackage
{
    internal const string Format = "radimnexus-prism-profile-package";
    internal const int FormatVersion = 1;

    private sealed record Package(string Format, int FormatVersion, JsonElement Profile, PrismPortableAsset[] Assets);

    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        WriteIndented = true
    };

    internal static byte[] Export(ProfileStore<ConverterProfile> profiles, PrismAssetLibrary library, Guid id)
    {
        byte[] plain = profiles.Export(id);
        var ids = profiles.BeginDraft(id).Value.AssetIds().ToArray();
        if (ids.Length == 0) return plain;
        var assets = ids.Select(assetId =>
        {
            var asset = library.Find(assetId) ?? throw new InvalidDataException(
                "Profil používá grafický podklad, který v knihovně není; bez něj ho nelze exportovat.");
            return PrismPortableAsset.Of(asset, library.ReadContent(asset));
        }).ToArray();
        using var profile = JsonDocument.Parse(plain);
        return JsonSerializer.SerializeToUtf8Bytes(new Package(Format, FormatVersion, profile.RootElement.Clone(), assets), Wire);
    }

    /// <summary>True when the JSON is a package of this format (any version); other content is a plain profile export.</summary>
    internal static bool IsPackage(ReadOnlyMemory<byte> json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("format", out var format) &&
                format.ValueKind == JsonValueKind.String && format.GetString() == Format;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>The overlay step objects of a plain profile export (<c>profile.payload.operations[].overlay</c>).</summary>
    private static IEnumerable<JsonObject> Overlays(JsonNode? export) =>
        export?["profile"]?["payload"]?["operations"] is JsonArray operations
            ? operations.Select(operation => operation?["overlay"]).OfType<JsonObject>() : [];

    /// <summary>
    /// Refuses a plain profile export (without carried assets) whose graphic steps name an asset this library does not
    /// hold (IC-D7, review): such a profile would be saved with a reference that cannot work. Content that is not a readable
    /// export is left to the profile library, which refuses it with its own message.
    /// </summary>
    internal static void RequirePlainAssets(PrismAssetLibrary library, ReadOnlyMemory<byte> json)
    {
        JsonNode? export;
        try { export = JsonNode.Parse(json.Span, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }); }
        catch (JsonException) { return; }
        var ids = Overlays(export).Select(overlay => overlay["assetId"] is JsonValue value && value.TryGetValue<string>(out var text) && Guid.TryParse(text, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0) return;
        var known = library.List().Select(a => a.Id).ToHashSet();
        int missing = ids.Count(id => !known.Contains(id));
        if (missing > 0)
            throw new InvalidDataException(
                (missing == 1 ? "Profil odkazuje na grafický podklad, který v knihovně grafiky není" : $"Profil odkazuje na {missing} grafické podklady, které v knihovně grafiky nejsou") +
                ", a soubor podklady nenese. Importujte balíček profilu s grafikou (export profilu z Prismu na původním počítači), " +
                "nebo podklady nejprve přidejte do knihovny grafiky.");
    }

    internal static ProfileInfo Import(ProfileStore<ConverterProfile> profiles, PrismAssetLibrary library, ReadOnlyMemory<byte> json,
        ProfileImportMode mode, string? name)
    {
        Package package;
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
            if (!document.RootElement.TryGetProperty("formatVersion", out var version) || !version.TryGetInt32(out int number) || number < 1)
                throw new InvalidDataException("Balíček profilu Prismu je poškozený.");
            if (number > FormatVersion) throw new InvalidDataException("Balíček profilu Prismu pochází z novější verze RadimNexusu.");
            package = document.RootElement.Deserialize<Package>(Wire) ?? throw new InvalidDataException("Balíček profilu Prismu je prázdný.");
        }
        catch (JsonException error) { throw new InvalidDataException("Balíček profilu Prismu je poškozený.", error); }
        if (package.Format != Format || package.Profile.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Balíček profilu Prismu je poškozený.");
        PrismPortableAsset.Validate(package.Assets);

        // Assets first: identical content is reused, a free ID is kept, a taken one or other content gets a new ID.
        var remap = new Dictionary<Guid, Guid>();
        var added = new List<Guid>();
        try
        {
            foreach (var asset in package.Assets)
            {
                var result = library.ImportAsync(asset.Data, asset.OriginalName, asset.Name, asset.Category, asset.Name, id: asset.Id)
                    .GetAwaiter().GetResult();
                if (!result.Succeeded) throw new InvalidDataException($"Grafický podklad „{asset.Name}“ z balíčku nelze importovat: {result.Error}");
                if (!result.Existing) added.Add(result.Asset!.Id);
                if (result.Asset!.Id != asset.Id) remap[asset.Id] = result.Asset.Id;
            }
            var profile = JsonNode.Parse(package.Profile.GetRawText())!;
            foreach (var overlay in Overlays(profile))
                if (Guid.TryParse(overlay["assetId"]?.GetValue<string>(), out var assetId))
                {
                    if (package.Assets.All(a => a.Id != assetId))
                        throw new InvalidDataException("Profil v balíčku odkazuje na grafický podklad, který balíček neobsahuje.");
                    if (remap.TryGetValue(assetId, out var mapped)) overlay["assetId"] = mapped.ToString("D");
                }
            return profiles.Import(Encoding.UTF8.GetBytes(profile.ToJsonString()), mode, name);
        }
        catch
        {
            // The profile was not imported: assets this import added are not used by anything and go again.
            foreach (var id in added)
                try { library.Remove(id); }
                catch (Exception error) when (error is InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException) { }
            throw;
        }
    }
}

/// <summary>
/// The profile library of central management with Prism's export and import of graphics (IC-D); every other operation is
/// the plain library.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class PrismProfileLibrary(IProfileLibrary inner, ImageConverterServices services) : IProfileLibrary
{
    private ProfileStore<ConverterProfile> Store => services.Profiles ?? throw new InvalidDataException(services.ProfilesError);
    public bool CanEditContent => inner.CanEditContent;
    public void Reload() => inner.Reload();
    public ProfileSelection Inspect() => inner.Inspect();
    public ProfileInfo Create(string name, string? content = null) => inner.Create(name, content);
    public ProfileInfo Rename(Guid id, string name) => inner.Rename(id, name);
    public ProfileInfo Duplicate(Guid id, string name) => inner.Duplicate(id, name);
    public void Remove(Guid id) => inner.Remove(id);
    public void SetDefault(Guid? id) => inner.SetDefault(id);
    public void SetLastActive(Guid? id) => inner.SetLastActive(id);
    public IProfileDraft BeginDraft(Guid id) => inner.BeginDraft(id);
    public byte[] Export(Guid id) => PrismProfilePackage.Export(Store, services.Assets, id);
    public ProfileInfo Import(ReadOnlyMemory<byte> json, ProfileImportMode mode = ProfileImportMode.RejectConflicts, string? name = null)
    {
        if (PrismProfilePackage.IsPackage(json)) return PrismProfilePackage.Import(Store, services.Assets, json, mode, name);
        PrismProfilePackage.RequirePlainAssets(services.Assets, json);
        return inner.Import(json, mode, name);
    }
}

/// <summary>
/// Restore target of the asset library (<c>assets\library.json</c> and its content). The revision is the hash of the
/// manifest. The candidate is the resulting manifest with every content it takes from the backup. Applying writes the
/// content first – an intact local copy is kept, a missing or damaged one is replaced by the verified content of the same
/// hash (IC-D7, review P2-01) – checks every such copy and only then writes the manifest; a rollback restores the manifest,
/// added content stays as orphans the next library write removes. Content of the previous manifest is never deleted here.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class ImageConverterAssetsTarget : IRestoreTarget
{
    private sealed record Candidate(byte[]? Manifest, PrismPortableAsset[] Content);

    private readonly string _directory;
    private readonly PrismAssetLibrary _library;
    private readonly DocumentFile _manifest;

    internal ImageConverterAssetsTarget(string directory)
    {
        _directory = Path.GetFullPath(directory);
        _library = new PrismAssetLibrary(_directory);
        _manifest = new(_library.ManifestPath);
        StorageIdentity = Hash(Encoding.UTF8.GetBytes(_manifest.FilePath.ToUpperInvariant()));
    }

    public string ComponentId => BackupComponentIds.ImageConverter;
    public string TargetId => ImageConverterTransfer.AssetsTargetId;
    public string StorageIdentity { get; }

    public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths)
    {
        var (revision, bytes) = ReadCurrent();
        PrismAssetManifest local;
        try { local = bytes is null ? PrismAssetManifest.Empty : PrismAssetLibrary.Decode(bytes); }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException("Místní knihovnu grafických podkladů Prismu nelze bezpečně přečíst. Obnova ji nepřepíše.", error);
        }
        var (_, merge) = ImageConverterTransfer.Prepare(input, paths, _directory, mode, asset => _library.IsIntact(asset.Sha256, asset.Bytes));
        // Unchanged libraries keep their exact bytes (or their absence), so the revision does not change.
        bool unchanged = merge.Manifest.Assets.SequenceEqual(local.Assets);
        byte[]? manifest = unchanged ? bytes : PrismAssetLibrary.Encode(merge.Manifest);
        var before = local.Assets.ToDictionary(a => a.Id);
        var after = merge.Manifest.Assets.ToDictionary(a => a.Id);
        // A repaired copy is a visible change of the asset: same identity and metadata, data restored from the backup.
        string? After(PrismAsset? asset) => asset is null ? null
            : Describe(asset) + (merge.Repaired.Contains(asset.Sha256) && before.ContainsKey(asset.Id) ? " · poškozená nebo chybějící data budou obnovena ze zálohy" : "");
        var changes = before.Keys.Union(after.Keys)
            .Select(id => ImageConverterTransfer.Change(id, Describe(before.GetValueOrDefault(id)), After(after.GetValueOrDefault(id))))
            .ToArray();
        return new(revision, Encode(new(manifest, [.. merge.Content])), changes, []);
    }

    private static string? Describe(PrismAsset? asset) => asset is null ? null
        : $"Grafický podklad „{asset.Name}“ · {asset.Category} · {asset.Width} × {asset.Height} px · {ImageFormats.Label(asset.Format)}";

    public RestoreRevision ReadRevision() => ReadCurrent().Revision;

    public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) =>
        Decode(candidate.Span).Manifest is { } manifest ? new(true, Hash(manifest)) : RestoreRevision.Missing;

    public long Preflight(ReadOnlyMemory<byte> candidate)
    {
        var value = Decode(candidate.Span);
        RequireLocation();
        var current = _manifest.Read();
        string existing = _library.Root;
        while (!Directory.Exists(existing))
            existing = Path.GetDirectoryName(existing) ?? throw new DirectoryNotFoundException("Cílový svazek knihovny podkladů neexistuje.");
        long required = checked((current.Bytes?.LongLength ?? 0L) + 2L * (value.Manifest?.LongLength ?? 0L) + 2L * value.Content.Sum(a => a.Data.LongLength));
        if (new DriveInfo(Path.GetPathRoot(existing)!).AvailableFreeSpace < required)
            throw new IOException("Na cílovém svazku není dost místa pro obnovu knihovny grafických podkladů.");
        if (existing == _library.Root)
        {
            string probe = Path.Combine(existing, $".restore-probe-{Guid.NewGuid():N}");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose)) { }
        }
        if (current.Bytes is not null)
            using (new FileStream(_manifest.FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) { }
        return required;
    }

    public void CreateRecoveryCopy(string path)
    {
        RequireLocation();
        var current = _manifest.Read();
        if (current.Bytes is null) throw new IOException("Původní knihovna podkladů mezitím zmizela.");
        RecoveryCopyFile.Write(path, current.Bytes);
    }

    public void VerifyRecoveryCopy(string path, RestoreRevision original) => Require(Revision(File.ReadAllBytes(path)), original);

    public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId)
    {
        var value = Decode(candidate.Span);
        RequireLocation();
        using var lease = AcquireLock();
        var current = _manifest.Read();
        Require(Revision(current.Bytes), original);
        // Intact copies stay, missing or damaged ones (also since the preview) are replaced by the verified content.
        foreach (var asset in value.Content) _library.WriteBlob(asset.Data);
        // The manifest is published only when every copy it takes from the backup is intact; otherwise nothing names it.
        foreach (var asset in value.Content)
            if (!_library.IsIntact(asset.Sha256, asset.Bytes))
                throw new IOException($"Data grafického podkladu „{asset.Name}“ se nepodařilo obnovit; knihovna podkladů zůstává beze změny.");
        if (value.Manifest is { } manifest) _manifest.Write(current.Revision, manifest);
        else if (current.Bytes is not null) throw new IOException("Knihovna podkladů se změnila mimo řízenou obnovu.");
    }

    public void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original)
    {
        RequireLocation();
        using var lease = AcquireLock();
        var current = _manifest.Read();
        Require(Revision(current.Bytes), expected);
        if (copy is null)
        {
            if (original.Exists) throw new IOException("Chybí bezpečnostní kopie existující knihovny podkladů.");
            if (current.Bytes is not null) File.Delete(_manifest.FilePath);
            return;
        }
        byte[] bytes = copy.ReadAllBytes();
        Require(Revision(bytes), original);
        _manifest.Write(current.Revision, bytes);
    }

    private (RestoreRevision Revision, byte[]? Bytes) ReadCurrent()
    {
        RequireLocation();
        var snapshot = _manifest.Read();
        return (Revision(snapshot.Bytes), snapshot.Bytes);
    }

    private FileStream AcquireLock()
    {
        Directory.CreateDirectory(_library.Root);
        return new FileStream(Path.Combine(_library.Root, PrismAssetLibrary.LockName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private void RequireLocation()
    {
        LocalStoragePath.Require(_manifest.FilePath, ".write.lock");
        LocalStoragePath.Require(Path.Combine(_library.Root, PrismAssetLibrary.LockName));
        LocalStoragePath.Require(Path.Combine(_library.BlobDirectory, "probe.bin"));
    }

    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    private static byte[] Encode(Candidate candidate) => JsonSerializer.SerializeToUtf8Bytes(candidate, Wire);

    /// <summary>Owner validation of a candidate: the manifest and every content.</summary>
    private static Candidate Decode(ReadOnlySpan<byte> bytes)
    {
        Candidate? value;
        try { value = JsonSerializer.Deserialize<Candidate>(bytes, Wire); }
        catch (JsonException error) { throw new InvalidDataException("Kandidát obnovy knihovny podkladů je poškozený.", error); }
        if (value?.Content is null) throw new InvalidDataException("Kandidát obnovy knihovny podkladů je neúplný.");
        var manifest = value.Manifest is null ? PrismAssetManifest.Empty : PrismAssetLibrary.Decode(value.Manifest);
        foreach (var asset in value.Content)
            if (asset?.Data is null || ImageAsset.HashOf(asset.Data) != asset.Sha256 || manifest.Assets.All(a => a.Sha256 != asset.Sha256))
                throw new InvalidDataException("Kandidát obnovy knihovny podkladů obsahuje neplatná data.");
        return value;
    }

    private static RestoreRevision Revision(byte[]? bytes) => bytes is null ? RestoreRevision.Missing : new(true, Hash(bytes));

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static void Require(RestoreRevision actual, RestoreRevision expected)
    {
        if (actual != expected) throw new IOException("Knihovna podkladů se změnila mimo řízenou obnovu.");
    }
}
