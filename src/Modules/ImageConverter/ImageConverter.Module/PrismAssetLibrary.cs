using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.ImageProcessing;
using RadimHub.Profiles;
using RadimHub.Storage;

namespace RadimHub.Modules.ImageConverter;

/// <summary>
/// One graphic asset of the library (IC-D, RH-026). <see cref="Id"/> is the stable identity referenced by profiles;
/// <see cref="Sha256"/> names the immutable content. Only the name and the category ever change.
/// </summary>
internal sealed record PrismAsset(
    Guid Id, string Name, string Category, string OriginalName,
    [property: JsonConverter(typeof(JsonStringEnumConverter<ImageFileFormat>))] ImageFileFormat Format,
    int Width, int Height, long Bytes, bool HasAlpha, DateTime ImportedUtc, string Sha256);

/// <summary>Library document <c>assets\library.json</c>.</summary>
internal sealed record PrismAssetManifest(string Format, int FormatVersion, ImmutableArray<PrismAsset> Assets)
{
    internal const string DocumentFormat = "radimnexus-prism-assets";
    internal const int CurrentVersion = 1;
    internal static PrismAssetManifest Empty { get; } = new(DocumentFormat, CurrentVersion, []);
}

/// <summary>Outcome of importing one file.</summary>
internal sealed record PrismAssetImport(string Source, PrismAsset? Asset, bool Existing, string? Error)
{
    internal bool Succeeded => Asset is not null;
}

/// <summary>
/// The managed library of graphic assets of Prism (IC-D). Content lives in <c>assets\blobs\&lt;sha256&gt;.bin</c> and is
/// never changed; the manifest <c>assets\library.json</c> holds the metadata. Every write runs under the shared writer gate
/// of Prism (refused while a restore runs) and the library lock, writes missing content first and then the manifest
/// atomically; content no manifest entry needs is removed at the next write. The user's original file is only read.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class PrismAssetLibrary
{
    internal const string DirectoryName = "assets";
    internal const string ManifestName = "library.json";
    internal const string BlobDirectoryName = "blobs";
    internal const string LockName = "library.lock";
    internal const int MaxAssets = 200;
    internal const long MaxTotalBytes = 16L * 1024 * 1024;
    internal const int MaxNameLength = 100;
    internal const int MaxCategoryLength = 40;
    internal static readonly ImmutableArray<string> Categories = ["Logo", "Vodoznak", "Štítek", "Ostatní"];
    internal const string DefaultCategory = "Ostatní";

    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        WriteIndented = true
    };

    private readonly DocumentFile _manifest;
    private readonly Func<IDisposable>? _enterWriter;
    private readonly ImageConverterServices? _services;
    private readonly object _gate = new();

    internal PrismAssetLibrary(string dataDirectory, Func<IDisposable>? enterWriter = null, ImageConverterServices? services = null)
    {
        Root = Path.Combine(Path.GetFullPath(dataDirectory), DirectoryName);
        _manifest = new(Path.Combine(Root, ManifestName));
        _enterWriter = enterWriter;
        _services = services;
    }

    internal string Root { get; }
    internal string ManifestPath => _manifest.FilePath;
    internal string BlobDirectory => Path.Combine(Root, BlobDirectoryName);
    internal string BlobPath(string sha256) => Path.Combine(BlobDirectory, RequireHash(sha256) + ".bin");

    /// <summary>Test hook between writing the content and the manifest of an import ("after-blob").</summary>
    internal Action<string>? StepForTest { get; set; }

    // ---------------------------------------------------------------- reading

    /// <summary>The current assets, ordered by name. Throws <see cref="InvalidDataException"/> for an unreadable library.</summary>
    internal IReadOnlyList<PrismAsset> List() => Read().Manifest.Assets.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();

    internal PrismAsset? Find(Guid id) => Read().Manifest.Assets.FirstOrDefault(a => a.Id == id);

    /// <summary>Content of an asset after checking its size and SHA-256; a missing or damaged file is reported.</summary>
    internal byte[] ReadContent(PrismAsset asset)
    {
        string path = BlobPath(asset.Sha256);
        RequireLocal(path);
        byte[] bytes;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) throw new InvalidDataException($"Data grafického podkladu „{asset.Name}“ chybí.");
            if (info.Length != asset.Bytes) throw new InvalidDataException($"Data grafického podkladu „{asset.Name}“ jsou poškozená (nesouhlasí velikost).");
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { throw new InvalidDataException($"Data grafického podkladu „{asset.Name}“ nelze přečíst. {error.Message}", error); }
        if (bytes.LongLength != asset.Bytes || ImageAsset.HashOf(bytes) != asset.Sha256)
            throw new InvalidDataException($"Data grafického podkladu „{asset.Name}“ jsou poškozená (nesouhlasí otisk obsahu).");
        return bytes;
    }

    /// <summary>
    /// True when the content file of <paramref name="sha256"/> exists as a plain local file of exactly <paramref name="bytes"/>
    /// bytes whose SHA-256 matches (IC-D7, review P2-01). The identity of an asset is its hash in the manifest; this checks
    /// the physical copy, which can be missing, truncated, replaced or unreadable while the manifest is intact. Never throws
    /// for a damaged or unreadable file.
    /// </summary>
    internal bool IsIntact(string sha256, long bytes)
    {
        string path = BlobPath(sha256);
        RequireLocal(path);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != bytes || (info.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            return ImageAsset.HashOf(File.ReadAllBytes(path)) == sha256;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// The decoded asset for a conversion: checked content decoded once by the engine. A missing, damaged or undecodable
    /// asset throws <see cref="InvalidDataException"/> with the reason; a conversion must not start without it.
    /// </summary>
    internal async Task<ImageAsset> LoadAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var asset = Find(id) ?? throw new InvalidDataException($"Grafický podklad {id} v knihovně není (byl odstraněn nebo pochází z jiného počítače).");
        byte[] content = ReadContent(asset);
        var result = await ImageAsset.LoadAsync(content, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!result.Succeeded)
            throw new InvalidDataException($"Grafický podklad „{asset.Name}“ nelze dekódovat: {result.Error!.Message}");
        if (result.Asset!.Sha256 != asset.Sha256 || result.Asset.Width != asset.Width || result.Asset.Height != asset.Height)
            throw new InvalidDataException($"Grafický podklad „{asset.Name}“ neodpovídá svým metadatům.");
        return result.Asset;
    }

    // ---------------------------------------------------------------- import

    /// <summary>
    /// Imports files one by one; each result says whether it was added, reused (identical content) or refused and why.
    /// The originals are opened read-only and never changed.
    /// </summary>
    internal async Task<IReadOnlyList<PrismAssetImport>> ImportFilesAsync(IEnumerable<string> paths, string category, CancellationToken cancellationToken = default)
    {
        var results = new List<PrismAssetImport>();
        foreach (string path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = Path.GetFileName(path);
            byte[] content;
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                if (stream.Length > ImageAssetLimits.DefaultMaxEncodedBytes)
                { results.Add(new(path, null, false, $"Soubor je větší než {ImageAssetLimits.DefaultMaxEncodedBytes / 1024 / 1024} MiB.")); continue; }
                content = new byte[stream.Length];
                await stream.ReadExactlyAsync(content, cancellationToken).ConfigureAwait(false);
                if (stream.ReadByte() != -1) { results.Add(new(path, null, false, "Soubor se během čtení změnil.")); continue; }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            { results.Add(new(path, null, false, "Soubor nelze přečíst. " + error.Message)); continue; }
            results.Add(await ImportAsync(content, name, null, category, path, cancellationToken).ConfigureAwait(false));
        }
        return results;
    }

    /// <summary>
    /// Imports content. Identical content (SHA-256) returns the existing asset without a copy. Otherwise the content is
    /// decoded by the engine (real format, size, limits) and stored with a new ID.
    /// </summary>
    /// <param name="name">Wanted name, or null for the original name without extension; a taken name gets a number.</param>
    /// <param name="id">Wanted identity (for example from a profile package); a taken one gives a new ID.</param>
    internal async Task<PrismAssetImport> ImportAsync(ReadOnlyMemory<byte> content, string originalName, string? name, string category,
        string? source = null, CancellationToken cancellationToken = default, Guid? id = null)
    {
        source ??= originalName;
        string original;
        try
        {
            original = OriginalName(originalName);
            category = NormalizeCategory(category);
            if (name is not null) name = NormalizeName(name);
        }
        catch (ArgumentException error) { return new(source, null, false, error.Message); }
        var decoded = await ImageAsset.LoadAsync(content, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!decoded.Succeeded) return new(source, null, false, "Soubor nelze použít jako grafický podklad: " + decoded.Error!.Message);
        var asset = decoded.Asset!;
        try
        {
            return Change(manifest =>
            {
                // Identical content keeps the existing asset and its identity; a missing or damaged copy of it is repaired
                // from the verified incoming content (IC-D7, review P2-01) without touching the manifest.
                if (manifest.Assets.FirstOrDefault(a => a.Sha256 == asset.Sha256) is { } existing)
                    return (manifest, new PrismAssetImport(source, existing, true, null),
                        IsIntact(existing.Sha256, existing.Bytes) ? null : content.ToArray());
                if (manifest.Assets.Length >= MaxAssets)
                    throw new InvalidOperationException($"Knihovna může mít nejvýše {MaxAssets} podkladů.");
                if (manifest.Assets.Sum(a => a.Bytes) + asset.EncodedBytes > MaxTotalBytes)
                    throw new InvalidOperationException($"Data knihovny mohou mít celkem nejvýše {MaxTotalBytes / 1024 / 1024} MiB.");
                string wanted = name ?? NormalizeName(DefaultName(original));
                Guid identity = id is Guid requested && requested != Guid.Empty && manifest.Assets.All(a => a.Id != requested) ? requested : Guid.NewGuid();
                var record = new PrismAsset(identity, UniqueName(manifest, wanted, null), category, original, asset.Format,
                    asset.Width, asset.Height, asset.EncodedBytes, asset.HasTransparency, DateTime.UtcNow, asset.Sha256);
                return (manifest with { Assets = manifest.Assets.Add(record) }, new PrismAssetImport(source, record, false, null), content.ToArray());
            });
        }
        catch (Exception error) when (error is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException)
        { return new(source, null, false, error.Message); }
    }

    // ---------------------------------------------------------------- metadata

    internal PrismAsset Rename(Guid id, string name)
    {
        name = NormalizeName(name);
        return Change<PrismAsset>(manifest =>
        {
            var asset = Require(manifest, id);
            if (UniqueName(manifest, name, id) != name) throw new InvalidOperationException($"Podklad s názvem „{name}“ už v knihovně je.");
            var renamed = asset with { Name = name };
            return (manifest with { Assets = manifest.Assets.Replace(asset, renamed) }, renamed, null);
        });
    }

    internal PrismAsset SetCategory(Guid id, string category)
    {
        category = NormalizeCategory(category);
        return Change<PrismAsset>(manifest =>
        {
            var asset = Require(manifest, id);
            var changed = asset with { Category = category };
            return (manifest with { Assets = manifest.Assets.Replace(asset, changed) }, changed, null);
        });
    }

    // ---------------------------------------------------------------- usage and removal

    /// <summary>
    /// Where an asset is used: saved profiles (all of them, so also the default and the last used one), the stored working
    /// settings, unsaved changes of an open Prism and running conversions. A place that cannot be checked is reported too,
    /// so an unverifiable use blocks removal instead of being ignored.
    /// </summary>
    internal IReadOnlyList<string> Usage(Guid id)
    {
        var places = new List<string>();
        if (_services is null) return places;
        try
        {
            string library = ProfileStore<ConverterProfile>.PathOf(_services.DataDirectory, ConverterRules.Family);
            if (File.Exists(library))
            {
                var content = ProfileStore<ConverterProfile>.DecodeLibrary(ConverterRules.Family, File.ReadAllBytes(library));
                foreach (var profile in content.Profiles.Where(p => p.Value.AssetIds().Contains(id)))
                    places.Add($"profil „{profile.Name}“" + (profile.Id == content.DefaultId ? " (výchozí)" : ""));
            }
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or JsonException)
        { places.Add("knihovna profilů (nelze ověřit: " + error.Message + ")"); }
        try
        {
            string workspace = Path.Combine(_services.DataDirectory, ConverterSettingsStore.FileName);
            if (File.Exists(workspace) && ConverterSettingsStore.Decode(File.ReadAllBytes(workspace)).Draft.AssetIds().Contains(id))
                places.Add("uložené pracovní nastavení Prismu");
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        { places.Add("pracovní nastavení Prismu (nelze ověřit: " + error.Message + ")"); }
        places.AddRange(_services.AssetUsage.LiveUses(id));
        return places;
    }

    /// <summary>Removes an unused asset; a used one is kept and the exception names where it is used.</summary>
    internal void Remove(Guid id)
    {
        Change<PrismAsset>(manifest =>
        {
            var asset = Require(manifest, id);
            // Checked under the shared writer gate: profiles and the workspace cannot change meanwhile in this process.
            var usage = Usage(id);
            if (usage.Count > 0)
                throw new InvalidOperationException($"Podklad „{asset.Name}“ je používán, nelze ho odstranit: " + string.Join("; ", usage) + ".");
            return (manifest with { Assets = manifest.Assets.Remove(asset) }, asset, null);
        });
    }

    // ---------------------------------------------------------------- document

    internal static byte[] Encode(PrismAssetManifest manifest)
    {
        Validate(manifest);
        return JsonSerializer.SerializeToUtf8Bytes(manifest, Wire);
    }

    internal static PrismAssetManifest Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) bytes = bytes[3..];
        PrismAssetManifest? manifest;
        try
        {
            using var parsed = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = parsed.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) ||
                format.ValueKind != JsonValueKind.String || format.GetString() != PrismAssetManifest.DocumentFormat ||
                !root.TryGetProperty("formatVersion", out var version) || !version.TryGetInt32(out int number) || number < 1)
                throw new InvalidDataException("Knihovna grafických podkladů je poškozená nebo neznámá.");
            if (number > PrismAssetManifest.CurrentVersion)
                throw new InvalidDataException("Knihovna grafických podkladů pochází z novější verze RadimNexusu.");
            manifest = root.Deserialize<PrismAssetManifest>(Wire);
        }
        catch (JsonException error) { throw new InvalidDataException("Knihovna grafických podkladů je poškozená nebo neznámá.", error); }
        if (manifest is null) throw new InvalidDataException("Knihovna grafických podkladů je prázdná.");
        Validate(manifest);
        return manifest;
    }

    internal static void Validate(PrismAssetManifest manifest)
    {
        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException("Knihovna grafických podkladů: " + message);
        }
        Require(manifest is { Format: PrismAssetManifest.DocumentFormat, FormatVersion: PrismAssetManifest.CurrentVersion, Assets.IsDefault: false },
            "neznámý formát.");
        Require(manifest.Assets.Length <= MaxAssets, $"nejvýše {MaxAssets} podkladů.");
        Require(manifest.Assets.All(a => a is not null), "chybí záznam podkladu.");
        Require(manifest.Assets.Sum(a => a.Bytes) <= MaxTotalBytes, "data překračují limit knihovny.");
        Require(manifest.Assets.Select(a => a.Id).Distinct().Count() == manifest.Assets.Length && manifest.Assets.All(a => a.Id != Guid.Empty),
            "podklady nemají jedinečná ID.");
        Require(manifest.Assets.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == manifest.Assets.Length, "názvy podkladů nejsou jedinečné.");
        Require(manifest.Assets.Select(a => a.Sha256).Distinct(StringComparer.Ordinal).Count() == manifest.Assets.Length, "obsah podkladu je uložen vícekrát.");
        foreach (var a in manifest.Assets)
        {
            Require(a.Name is not null && Valid(a.Name, MaxNameLength) && a.Category is not null && Valid(a.Category, MaxCategoryLength) &&
                a.OriginalName is not null && a.OriginalName.Length is >= 1 and <= 255 && a.OriginalName == Path.GetFileName(a.OriginalName) &&
                a.OriginalName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0, "neplatný název, kategorie nebo původní název.");
            Require(Enum.IsDefined(a.Format) && a.Width is >= 1 and <= ImageAssetLimits.DefaultMaxDimension &&
                a.Height is >= 1 and <= ImageAssetLimits.DefaultMaxDimension && (long)a.Width * a.Height <= ImageAssetLimits.DefaultMaxPixels &&
                a.Bytes is >= 1 and <= ImageAssetLimits.DefaultMaxEncodedBytes && a.ImportedUtc.Kind == DateTimeKind.Utc, "neplatné technické údaje.");
            Require(IsHash(a.Sha256), "neplatný otisk obsahu.");
        }
    }

    internal static bool IsHash(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string RequireHash(string sha256) => IsHash(sha256) ? sha256 : throw new InvalidDataException("Neplatný otisk obsahu podkladu.");

    private static bool Valid(string text, int max) => text.Length is >= 1 && text.Length <= max && text == text.Trim() && !text.Any(char.IsControl);

    internal static string NormalizeName(string name)
    {
        string value = (name ?? "").Trim();
        if (!Valid(value, MaxNameLength)) throw new ArgumentException($"Název podkladu musí mít 1–{MaxNameLength} znaků bez řídicích znaků.");
        return value;
    }

    internal static string NormalizeCategory(string category)
    {
        string value = (category ?? "").Trim();
        if (!Valid(value, MaxCategoryLength)) throw new ArgumentException($"Kategorie musí mít 1–{MaxCategoryLength} znaků bez řídicích znaků.");
        return Categories.FirstOrDefault(c => string.Equals(c, value, StringComparison.CurrentCultureIgnoreCase)) ?? value;
    }

    private static string OriginalName(string name)
    {
        string value = Path.GetFileName(name ?? "");
        if (value.Length is < 1 or > 255 || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("Neplatný název souboru podkladu.");
        return value;
    }

    private static string DefaultName(string original)
    {
        string stem = Path.GetFileNameWithoutExtension(original).Trim();
        if (stem.Length == 0) stem = "Podklad";
        return stem.Length > MaxNameLength - 6 ? stem[..(MaxNameLength - 6)].TrimEnd() : stem;
    }

    /// <summary>The name, or with a number when another asset (not <paramref name="self"/>) has it.</summary>
    internal static string UniqueName(PrismAssetManifest manifest, string name, Guid? self)
    {
        bool Taken(string candidate) => manifest.Assets.Any(a => a.Id != self && string.Equals(a.Name, candidate, StringComparison.OrdinalIgnoreCase));
        if (!Taken(name)) return name;
        string stem = name.Length > MaxNameLength - 6 ? name[..(MaxNameLength - 6)].TrimEnd() : name;
        for (int i = 2; ; i++)
        {
            string candidate = string.Create(CultureInfo.InvariantCulture, $"{stem} ({i})");
            if (!Taken(candidate)) return candidate;
        }
    }

    private static PrismAsset Require(PrismAssetManifest manifest, Guid id) =>
        manifest.Assets.FirstOrDefault(a => a.Id == id) ?? throw new InvalidOperationException("Podklad už v knihovně není.");

    private static void RequireLocal(string path) => ConverterSettingsStore.RequireLocal(path);

    private (PrismAssetManifest Manifest, DocumentRevision Revision) Read()
    {
        RequireLocal(ManifestPath);
        var snapshot = _manifest.Read();
        return (snapshot.Bytes is { } bytes ? Decode(bytes) : PrismAssetManifest.Empty, snapshot.Revision);
    }

    /// <summary>Exclusive lock of the whole library (content and manifest) for cooperating writers, also of other processes.</summary>
    private FileStream AcquireLock()
    {
        Directory.CreateDirectory(Root);
        string path = Path.Combine(Root, LockName);
        RequireLocal(path);
        return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    /// <summary>
    /// One write: reads the manifest, applies <paramref name="edit"/>, stores new content (when given) and publishes the
    /// manifest with a revision check, then removes content no entry needs. Nothing is published when the edit throws.
    /// </summary>
    private T Change<T>(Func<PrismAssetManifest, (PrismAssetManifest Next, T Result, byte[]? Content)> edit)
    {
        using (_enterWriter?.Invoke())
        lock (_gate)
        using (AcquireLock())
        {
            var (manifest, revision) = Read();
            var (next, result, content) = edit(manifest);
            if (ReferenceEquals(next, manifest))
            {
                // Only a repair of content the unchanged manifest already names.
                if (content is not null) WriteBlob(content);
                return result;
            }
            Validate(next);
            if (content is not null) WriteBlob(content);
            StepForTest?.Invoke("after-blob");
            _manifest.Write(revision, Encode(next));
            Sweep(next);
            return result;
        }
    }

    /// <summary>
    /// Stores content under its hash; an intact file is kept, a missing, damaged or unreadable one is replaced atomically by
    /// the verified content. The identity (hash) never changes. A file that cannot be replaced fails with the reason.
    /// </summary>
    internal void WriteBlob(ReadOnlySpan<byte> content)
    {
        string sha = ImageAsset.HashOf(content);
        string target = BlobPath(sha);
        RequireLocal(target);
        Directory.CreateDirectory(BlobDirectory);
        if (IsIntact(sha, content.Length)) return;
        string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                file.Write(content);
                file.Flush(flushToDisk: true);
            }
            if (ImageAsset.HashOf(File.ReadAllBytes(temporary)) != sha) throw new IOException("Zapsaná data podkladu neodpovídají otisku.");
            try
            {
                // A replaced damaged file must not be a link: the managed copy is always a plain file of the library.
                if ((File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0) File.Delete(target);
            }
            catch (FileNotFoundException) { }
            File.Move(temporary, target, overwrite: true);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException && error is not FileNotFoundException)
        {
            throw new IOException($"Data grafického podkladu ({sha[..12]}…) nelze uložit ani opravit: {error.Message}", error);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Removes content files and stale temporaries no manifest entry needs. Failures are left for the next write.</summary>
    internal void Sweep(PrismAssetManifest manifest)
    {
        if (!Directory.Exists(BlobDirectory)) return;
        var needed = manifest.Assets.Select(a => a.Sha256 + ".bin").ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(BlobDirectory))
        {
            string name = Path.GetFileName(file);
            if (needed.Contains(name)) continue;
            if (!(name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))) continue;
            try { if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0) File.Delete(file); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }
}

/// <summary>
/// Uses of assets outside stored documents: unsaved drafts of open Prism windows and running conversions. Thread-safe.
/// </summary>
internal sealed class PrismAssetUsage
{
    private readonly object _gate = new();
    private readonly List<Func<IEnumerable<Guid>>> _drafts = [];
    private readonly Dictionary<Guid, ImmutableArray<Guid>> _running = [];

    /// <summary>Registers the live draft of an open workspace; dispose to unregister.</summary>
    internal IDisposable RegisterDraft(Func<IEnumerable<Guid>> assets)
    {
        lock (_gate) _drafts.Add(assets);
        return new Release(() => { lock (_gate) _drafts.Remove(assets); });
    }

    /// <summary>Registers the assets of a running conversion until it ends; dispose to unregister.</summary>
    internal IDisposable RegisterConversion(IEnumerable<Guid> assets)
    {
        var key = Guid.NewGuid();
        var ids = assets.Distinct().ToImmutableArray();
        lock (_gate) _running[key] = ids;
        return new Release(() => { lock (_gate) _running.Remove(key); });
    }

    internal IReadOnlyList<string> LiveUses(Guid id)
    {
        Func<IEnumerable<Guid>>[] drafts;
        int running;
        lock (_gate)
        {
            drafts = [.. _drafts];
            running = _running.Values.Count(ids => ids.Contains(id));
        }
        var uses = new List<string>();
        if (drafts.Any(draft => draft().Contains(id))) uses.Add("neuložené změny v otevřeném Prismu");
        if (running > 0) uses.Add(running == 1 ? "probíhající konverze" : $"{running} probíhající konverze");
        return uses;
    }

    private sealed class Release(Action release) : IDisposable
    {
        private Action? _release = release;
        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }
}
