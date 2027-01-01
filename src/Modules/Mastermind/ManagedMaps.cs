using System.IO.Compression;
using RadimHub.Backup;
using RadimHub.Restore;

namespace RadimHub.Mastermind;

internal sealed partial class ManagedMaps(string directory)
{
    internal const string Catalogue = "library.json";
    internal const string LibraryPack = "library.mmpack";
    internal const string LegacyIconsArchive = "icons.mmassets";
    internal const string LegacyTemplatesArchive = "templates.mmassets";

    internal const int MapLimit = 63;
    internal const int CollectionFileLimit = 64;
    internal const int TemplateLimit = 32;
    internal const int IconLimit = 128;
    internal const long MaxPackBytes = 128L * 1024 * 1024;
    internal const long MaxPackExpandedBytes = 192L * 1024 * 1024;

    public string Parent => Path.Combine(directory, "managed");
    public string Folder => Path.Combine(Parent, "maps");
    private string LibraryFile => Path.Combine(Folder, Catalogue);
    private string LibraryPackFile => Path.Combine(Folder, LibraryPack);
    private string LegacyLibrary => Path.Combine(directory, Catalogue);

    public static bool ValidName(string name) =>
        name.EndsWith(".mmind", StringComparison.OrdinalIgnoreCase) && name.Length is > 6 and <= 66
        && char.IsAsciiLetterOrDigit(name[0]) && !BinaryBackupSnapshot.Reserved(name)
        && name.AsSpan(0, name.Length - 6).IndexOfAnyExcept("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-") == -1;

    public static bool ValidTemplateName(string name) =>
        name.StartsWith("t-", StringComparison.Ordinal)
        && name.EndsWith(".mmtemplate", StringComparison.Ordinal)
        && name.Length == 2 + 32 + 11
        && Guid.TryParseExact(name.AsSpan(2, 32), "N", out _);

    public static bool ValidLegacyIconFileName(string name) =>
        name.StartsWith("i-", StringComparison.Ordinal)
        && name.EndsWith(".png", StringComparison.Ordinal)
        && (name.Length == 2 + 32 + 4 || name.Length == 2 + 64 + 4)
        && name.AsSpan(2, name.Length - 6).IndexOfAnyExcept("0123456789abcdef") == -1;

    public static string IconPackEntry(string sha256) => $"icons/{sha256}.png";
    public static string IconPackSvgEntry(string sha256) => $"icons/{sha256}.svg";
    public static string IconPackEntryFor(string sha256, byte[] bytes) => SafeSvg.LooksLikeSvg(bytes) ? IconPackSvgEntry(sha256) : IconPackEntry(sha256);
    public static string TemplatePackEntry(string fileName) => $"templates/{fileName}";
    public static string TemplateFileName(string id) => $"t-{id}.mmtemplate";
    public static string LegacyIconFileName32(string sha256) => $"i-{sha256[..32]}.png";
    public static string LegacyIconFileName64(string sha256) => $"i-{sha256}.png";

    public bool Contains(string path) => Path.GetDirectoryName(Path.GetFullPath(path)) is { } parent &&
        parent.Equals(Folder, StringComparison.OrdinalIgnoreCase);

    public bool Inside(string path) => Path.GetFullPath(path).StartsWith(Folder + Path.DirectorySeparatorChar,
        StringComparison.OrdinalIgnoreCase);

    public string Resolve(string reference) => ValidName(reference) ? Path.Combine(Folder, reference) : reference;

    public string Reference(string path) => Contains(path) && ValidName(Path.GetFileName(path))
        ? Path.GetFileName(path) : path;

    public void EnsureParent()
    {
        LocalStoragePath.Require(LibraryFile);
        Directory.CreateDirectory(directory);
        RestoreGate.EnsurePrivateRoot(Parent);
    }

    /// <summary>
    /// Validates a library.mmpack ZIP stream thoroughly: entry path safety, no duplicates,
    /// bounded expanded size, 1:1 completeness against library.json, PNG + SHA-256 check for icons,
    /// and MapFile.Read validation for templates.
    /// </summary>
    internal static Library ValidateLibraryPackStream(Stream input, out Dictionary<string, byte[]>? entriesOut, bool retainBytes = false)
    {
        if (input.Length <= 0 || input.Length > MaxPackBytes)
            throw new InvalidDataException("Kontejner knihovny Mastermind má neplatnou velikost.");

        using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        long remaining = MaxPackExpandedBytes;
        var seen = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        foreach (var item in zip.Entries)
        {
            if (!IsSafePackEntryName(item.FullName) || item.Length <= 0 || item.Length > remaining
                || (remaining -= item.Length) < 0 || !seen.TryAdd(item.FullName, item))
                throw new InvalidDataException($"Kontejner knihovny obsahuje neplatnou, příliš velkou nebo duplicitní položku: {item.FullName}");
        }

        if (!seen.Remove(Catalogue, out var libEntry))
            throw new InvalidDataException("V kontejneru knihovny Mastermind chybí library.json.");

        byte[] libBytes = ReadBoundedEntry(libEntry, 4 * 1024 * 1024);
        Library library;
        using (var libMs = new MemoryStream(libBytes, writable: false))
            library = Library.Read(libMs);

        var retained = retainBytes ? new Dictionary<string, byte[]>(StringComparer.Ordinal) { [Catalogue] = libBytes } : null;

        // Verify 1:1 completeness for every icon in library.CustomIcons
        foreach (var icon in library.CustomIcons ?? [])
        {
            string entryName = IconPackEntry(icon.Sha256);
            if (!seen.Remove(entryName, out var iconEntry))
            {
                entryName = IconPackSvgEntry(icon.Sha256);
                if (!seen.Remove(entryName, out iconEntry))
                    throw new InvalidDataException($"V kontejneru knihovny chybí vlastní ikona „{icon.Name}“ ({icon.Sha256[..12]}).");
            }
            if (iconEntry.Length > CustomIconRef.MaxBytes)
                throw new InvalidDataException($"Vlastní ikona „{icon.Name}“ překračuje povolenou velikost.");
            byte[] iconBytes = ReadBoundedEntry(iconEntry, CustomIconRef.MaxBytes);
            var validated = IconLibrary.LoadAndValidateIcon(iconBytes, icon.Name);
            if (validated.Sha256 != icon.Sha256 || validated.Width != icon.Width || validated.Height != icon.Height)
                throw new InvalidDataException($"Vlastní ikona „{icon.Name}“ je poškozená nebo nesouhlasí její SHA-256.");
            if (retained != null) retained[entryName] = iconBytes;
        }

        // Verify 1:1 completeness for every template in library.Templates
        foreach (var tpl in library.Templates ?? [])
        {
            string entryName = TemplatePackEntry(tpl.FileName);
            if (!seen.Remove(entryName, out var tplEntry))
                throw new InvalidDataException($"V kontejneru knihovny chybí vlastní šablona „{tpl.Name}“.");
            if (tplEntry.Length > MapFile.Limit)
                throw new InvalidDataException($"Vlastní šablona „{tpl.Name}“ překračuje povolenou velikost.");
            byte[] tplBytes = ReadBoundedEntry(tplEntry, MapFile.Limit);
            using (var tplMs = new MemoryStream(tplBytes, writable: false))
                _ = MapFile.Read(tplMs, recovery: false);
            if (retained != null) retained[entryName] = tplBytes;
        }

        if (seen.Count > 0)
            throw new InvalidDataException($"Kontejner knihovny obsahuje osiřelé nebo nepovolené položky ({string.Join(", ", seen.Keys.Take(3))}).");

        entriesOut = retained;
        return library;
    }

    private static bool IsSafePackEntryName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.StartsWith('/') || name.Contains('\\')
            || name.Contains("..", StringComparison.Ordinal) || name.Contains(':'))
            return false;
        if (name == Catalogue) return true;
        if (name.StartsWith("icons/", StringComparison.Ordinal)
            && (name.EndsWith(".png", StringComparison.Ordinal) || name.EndsWith(".svg", StringComparison.Ordinal))
            && name.Length == 6 + 64 + 4)
            return AttachmentRules.IsValidSha256(name.Substring(6, 64));
        if (name.StartsWith("templates/", StringComparison.Ordinal))
            return ValidTemplateName(name[10..]);
        return false;
    }

    private static byte[] ReadBoundedEntry(ZipArchiveEntry entry, long maxBytes)
    {
        if (entry.Length <= 0 || entry.Length > maxBytes)
            throw new InvalidDataException("Položka kontejneru překračuje povolenou velikost.");
        using var s = entry.Open();
        var buf = new byte[entry.Length];
        s.ReadExactly(buf);
        if (s.ReadByte() != -1)
            throw new InvalidDataException("Skutečná velikost položky kontejneru neodpovídá hlavičce.");
        return buf;
    }

    private bool HasLegacyAssetFiles()
    {
        if (!RestoreGate.Exists(Folder)) return false;
        foreach (var path in Directory.EnumerateFiles(Folder))
        {
            string name = Path.GetFileName(path);
            if (ValidLegacyIconFileName(name) || ValidTemplateName(name)
                || name.Equals(LegacyIconsArchive, StringComparison.OrdinalIgnoreCase)
                || name.Equals(LegacyTemplatesArchive, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Safely migrates 0.6.0 loose icon/template files (and/or draft 0.6.1 .mmassets archives)
    /// into a single atomic library.mmpack under the shared writer lease.
    /// Idempotent and crash-recoverable: never deletes source files until library.mmpack is written and verified.
    /// </summary>
    public bool MigrateLegacyStorageIfNeeded(Func<IDisposable?>? enterWriter = null)
    {
        if (!RestoreGate.Exists(Folder)) return false;
        bool packExists = RestoreGate.Exists(LibraryPackFile);
        bool jsonExists = RestoreGate.Exists(LibraryFile);
        bool legacyAssetsExist = HasLegacyAssetFiles();

        if (!legacyAssetsExist && !(packExists && jsonExists))
            return false;

        using var lease = enterWriter?.Invoke();
        packExists = RestoreGate.Exists(LibraryPackFile);
        jsonExists = RestoreGate.Exists(LibraryFile);
        legacyAssetsExist = HasLegacyAssetFiles();
        if (!legacyAssetsExist && !(packExists && jsonExists))
            return false;

        // Crash-recovery path: if a valid, complete library.mmpack ALREADY exists alongside leftover legacy files,
        // verify it first and clean up ONLY legacy files whose full SHA-256 content matches the verified pack.
        if (packExists)
        {
            try
            {
                Library verifiedPack;
                Dictionary<string, string> packHashes;
                using (var fs = File.OpenRead(LibraryPackFile))
                    verifiedPack = ValidateLibraryPackStreamWithHashes(fs, out packHashes);

                CleanupVerifiedLegacySources(verifiedPack, packHashes, jsonExists);
                return true;
            }
            catch (Exception ex) when (MapFile.Expected(ex))
            {
                // Incomplete/corrupted pack from interrupted migration: only rebuild if library.json still exists!
                if (!jsonExists) throw;
            }
        }

        if (!jsonExists)
            throw new InvalidDataException("Ve spravovaném úložišti Mastermind chybí library.json pro migraci.");

        var lib = Library.Read(LibraryFile);
        bool hasAnyBinaryAssets = (lib.CustomIcons?.Length ?? 0) > 0 || (lib.Templates?.Length ?? 0) > 0;
        if (!hasAnyBinaryAssets)
        {
            // No referenced icons/templates in library.json -> do not delete unreferenced/conflicting files automatically!
            return false;
        }

        var packEntries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var migratedFilesToDelete = new List<string>();

        // 1. Gather and verify every referenced custom icon from legacy loose files or legacy icons.mmassets
        foreach (var icon in lib.CustomIcons ?? [])
        {
            byte[]? bytes = TryReadLegacyIconBytes(icon.Sha256, out string? sourceLoosePath);
            if (bytes == null)
                throw new InvalidDataException($"Migrace přerušena: chybí soubor vlastní ikony „{icon.Name}“.");
            var validated = IconLibrary.LoadAndValidatePng(bytes, icon.Name);
            if (validated.Sha256 != icon.Sha256 || validated.Width != icon.Width || validated.Height != icon.Height)
                throw new InvalidDataException($"Migrace přerušena: vlastní ikona „{icon.Name}“ má neplatný SHA-256 nebo rozměry.");
            packEntries[IconPackEntry(icon.Sha256)] = bytes;
            if (sourceLoosePath != null) migratedFilesToDelete.Add(sourceLoosePath);
        }

        // 2. Gather and verify every referenced custom template from legacy loose files or legacy templates.mmassets
        foreach (var tpl in lib.Templates ?? [])
        {
            byte[]? bytes = TryReadLegacyTemplateBytes(tpl.FileName, out string? sourceLoosePath);
            if (bytes == null)
                throw new InvalidDataException($"Migrace přerušena: chybí soubor vlastní šablony „{tpl.Name}“.");
            using (var ms = new MemoryStream(bytes, writable: false))
                _ = MapFile.Read(ms, recovery: false);
            packEntries[TemplatePackEntry(tpl.FileName)] = bytes;
            if (sourceLoosePath != null) migratedFilesToDelete.Add(sourceLoosePath);
        }

        // 3. Write library.mmpack atomically
        WriteLibraryPackAtomic(lib, packEntries);

        // 4. Verify the newly written library.mmpack and compute full SHA-256 of every entry before deleting ANY original file
        Library verifiedNewPack;
        Dictionary<string, string> newPackHashes;
        using (var verifyFs = File.OpenRead(LibraryPackFile))
            verifiedNewPack = ValidateLibraryPackStreamWithHashes(verifyFs, out newPackHashes);

        // 5. Remove ONLY original files whose full SHA-256 content is proven identical to verified library.mmpack
        CleanupVerifiedLegacySources(verifiedNewPack, newPackHashes, removeLegacyJson: true);

        return true;
    }

    internal static Library ValidateLibraryPackStreamWithHashes(Stream input, out Dictionary<string, string> entryHashes)
    {
        var lib = ValidateLibraryPackStream(input, out var entries, retainBytes: true);
        entryHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (entries != null)
        {
            foreach (var kv in entries)
                entryHashes[kv.Key] = AttachmentRules.ComputeSha256(kv.Value);
        }
        return lib;
    }

    private static string ComputeFileSha256(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fs)).ToLowerInvariant();
    }

    private void CleanupVerifiedLegacySources(Library verifiedPack, Dictionary<string, string> packEntryHashes, bool removeLegacyJson)
    {
        foreach (var icon in verifiedPack.CustomIcons ?? [])
        {
            if (!packEntryHashes.TryGetValue(IconPackEntry(icon.Sha256), out var expectedHash)) continue;
            foreach (string candidate in new[] { Path.Combine(Folder, LegacyIconFileName32(icon.Sha256)), Path.Combine(Folder, LegacyIconFileName64(icon.Sha256)) })
            {
                if (File.Exists(candidate) && string.Equals(ComputeFileSha256(candidate), expectedHash, StringComparison.Ordinal))
                    File.Delete(candidate);
            }
        }
        foreach (var tpl in verifiedPack.Templates ?? [])
        {
            if (!packEntryHashes.TryGetValue(TemplatePackEntry(tpl.FileName), out var expectedHash)) continue;
            string tp = Path.Combine(Folder, tpl.FileName);
            if (File.Exists(tp) && string.Equals(ComputeFileSha256(tp), expectedHash, StringComparison.Ordinal))
                File.Delete(tp);
        }
        string legIconsArch = Path.Combine(Folder, LegacyIconsArchive);
        if (File.Exists(legIconsArch) && AllArchiveEntriesContentMatch(legIconsArch, packEntryHashes, "icons/"))
            File.Delete(legIconsArch);
        string legTplsArch = Path.Combine(Folder, LegacyTemplatesArchive);
        if (File.Exists(legTplsArch) && AllArchiveEntriesContentMatch(legTplsArch, packEntryHashes, "templates/"))
            File.Delete(legTplsArch);

        if (removeLegacyJson && File.Exists(LibraryFile))
        {
            bool contentMatches = false;
            try
            {
                if (packEntryHashes.TryGetValue(Catalogue, out var packJsonHash)
                    && string.Equals(ComputeFileSha256(LibraryFile), packJsonHash, StringComparison.Ordinal))
                {
                    contentMatches = true;
                }
                else
                {
                    var diskLib = Library.Read(LibraryFile);
                    if (diskLib.SerializeValidatedBytes().AsSpan().SequenceEqual(verifiedPack.SerializeValidatedBytes()))
                        contentMatches = true;
                }
            }
            catch (Exception ex) when (MapFile.Expected(ex))
            {
                contentMatches = false;
            }
            if (contentMatches)
                File.Delete(LibraryFile);
        }
    }

    private static bool AllArchiveEntriesContentMatch(string archivePath, Dictionary<string, string> packEntryHashes, string prefix)
    {
        try
        {
            using var zip = ZipFile.OpenRead(archivePath);
            if (zip.Entries.Count == 0) return false;
            foreach (var e in zip.Entries)
            {
                if (!packEntryHashes.TryGetValue(prefix + e.FullName, out var expectedHash))
                    return false;
                if (e.Length <= 0 || e.Length > MapFile.Limit)
                    return false;
                byte[] bytes = ReadBoundedEntry(e, MapFile.Limit);
                if (!string.Equals(AttachmentRules.ComputeSha256(bytes), expectedHash, StringComparison.Ordinal))
                    return false;
            }
            return true;
        }
        catch (Exception ex) when (MapFile.Expected(ex))
        {
            return false;
        }
    }

    private byte[]? TryReadLegacyIconBytes(string sha256, out string? loosePath)
    {
        loosePath = null;
        foreach (string candidate in new[] { Path.Combine(Folder, LegacyIconFileName32(sha256)), Path.Combine(Folder, LegacyIconFileName64(sha256)) })
        {
            if (File.Exists(candidate))
            {
                loosePath = candidate;
                return ReadValidatedIconFileBytes(candidate);
            }
        }
        string legArch = Path.Combine(Folder, LegacyIconsArchive);
        if (File.Exists(legArch))
        {
            using var zip = ZipFile.OpenRead(legArch);
            var e = zip.GetEntry($"{sha256}.png");
            if (e != null) return ReadBoundedEntry(e, CustomIconRef.MaxBytes);
        }
        return null;
    }

    private byte[]? TryReadLegacyTemplateBytes(string fileName, out string? loosePath)
    {
        loosePath = null;
        string candidate = Path.Combine(Folder, fileName);
        if (File.Exists(candidate))
        {
            var info = new FileInfo(candidate);
            if (info.Length is <= 0 or > MapFile.Limit)
                throw new InvalidDataException($"Vlastní šablona „{fileName}“ má neplatnou velikost.");
            loosePath = candidate;
            return File.ReadAllBytes(candidate);
        }
        string legArch = Path.Combine(Folder, LegacyTemplatesArchive);
        if (File.Exists(legArch))
        {
            using var zip = ZipFile.OpenRead(legArch);
            var e = zip.GetEntry(fileName);
            if (e != null) return ReadBoundedEntry(e, MapFile.Limit);
        }
        return null;
    }

    public Library ReadLibrary()
    {
        LocalStoragePath.Require(LibraryFile);
        if (RestoreGate.Exists(LibraryPackFile))
        {
            using var fs = File.OpenRead(LibraryPackFile);
            return ValidateLibraryPackStream(fs, out _);
        }
        if (RestoreGate.Exists(LibraryFile)) return Library.Read(LibraryFile);
        if (RestoreGate.Exists(Folder) && Directory.EnumerateFileSystemEntries(Folder).Any())
            throw new InvalidDataException("Ve spravovaném úložišti chybí knihovna Mastermind.");
        return Library.Read(LegacyLibrary);
    }

    public void EnsureStore()
    {
        EnsureParent();
        RestoreGate.EnsurePrivateRoot(Folder);
        if (RestoreGate.Exists(LibraryPackFile) || RestoreGate.Exists(LibraryFile)) return;
        var initial = ReadLibrary();
        try { initial.Write(LibraryFile, Parent, overwrite: false); }
        catch (IOException) when (File.Exists(LibraryFile)) { _ = Library.Read(LibraryFile); }
    }

    public void WriteLibrary(Library library)
    {
        EnsureStore();
        bool needsPack = (library.CustomIcons?.Length ?? 0) > 0 || (library.Templates?.Length ?? 0) > 0;
        if (needsPack)
        {
            var existingEntries = LoadPackAssetEntriesOrEmpty();
            WriteLibraryPackAtomic(library, existingEntries);
            if (File.Exists(LibraryFile)) File.Delete(LibraryFile);
        }
        else
        {
            WriteCatalogue(library);
            if (File.Exists(LibraryPackFile)) File.Delete(LibraryPackFile);
        }
    }

    private Dictionary<string, byte[]> LoadPackAssetEntriesOrEmpty()
    {
        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (!File.Exists(LibraryPackFile)) return entries;
        using var fs = File.OpenRead(LibraryPackFile);
        _ = ValidateLibraryPackStream(fs, out var loaded, retainBytes: true);
        if (loaded != null)
        {
            foreach (var kv in loaded)
                if (kv.Key != Catalogue) entries[kv.Key] = kv.Value;
        }
        return entries;
    }

    private void WriteLibraryPackAtomic(Library library, Dictionary<string, byte[]> assetEntries)
    {
        byte[] libBytes = library.SerializeValidatedBytes();
        LocalStoragePath.Require(LibraryPackFile);
        PreserveOriginalCatalogue();
        string temp = Path.Combine(Parent, $"{Guid.NewGuid():N}.mmpack.tmp");
        LocalStoragePath.Require(temp);
        bool created = false;
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
                {
                    using (var ls = zip.CreateEntry(Catalogue, CompressionLevel.Optimal).Open())
                        ls.Write(libBytes, 0, libBytes.Length);
                    foreach (var kv in assetEntries.OrderBy(k => k.Key, StringComparer.Ordinal))
                    {
                        if (kv.Key == Catalogue) continue;
                        using var es = zip.CreateEntry(kv.Key, CompressionLevel.NoCompression).Open();
                        es.Write(kv.Value, 0, kv.Value.Length);
                    }
                }
                output.Flush(true);
            }
            using (var verify = File.OpenRead(temp))
                _ = ValidateLibraryPackStream(verify, out _);
            Library.MoveWithRetry(temp, LibraryPackFile, overwrite: true);
            created = false;
        }
        finally
        {
            if (created && File.Exists(temp)) File.Delete(temp);
        }
    }

    public static byte[] ReadValidatedIconFileBytes(string sourceFilePath)
    {
        if (string.IsNullOrWhiteSpace(sourceFilePath))
            throw new InvalidDataException("Nebyla vybrána cesta ke souboru ikony.");
        LocalStoragePath.Require(sourceFilePath);
        var info = new FileInfo(sourceFilePath);
        if (!info.Exists) throw new FileNotFoundException("Soubor ikony neexistuje.", sourceFilePath);
        if (info.Length <= 0 || info.Length > CustomIconRef.MaxBytes)
            throw new InvalidDataException($"Vlastní ikona musí být PNG nebo SVG soubor o velikosti nejvýše {CustomIconRef.MaxBytes / 1024} KiB.");
        return File.ReadAllBytes(sourceFilePath);
    }

    public byte[]? ReadCustomIconBytes(string sha256)
    {
        if (!AttachmentRules.IsValidSha256(sha256)) return null;
        if (File.Exists(LibraryPackFile))
        {
            LocalStoragePath.Require(LibraryPackFile);
            try
            {
                using var zip = ZipFile.OpenRead(LibraryPackFile);
                var entry = zip.GetEntry(IconPackEntry(sha256)) ?? zip.GetEntry(IconPackSvgEntry(sha256));
                if (entry == null || entry.Length is <= 0 or > CustomIconRef.MaxBytes) return null;
                byte[] bytes = ReadBoundedEntry(entry, CustomIconRef.MaxBytes);
                return AttachmentRules.ComputeSha256(bytes) == sha256 ? bytes : null;
            }
            catch (Exception ex) when (MapFile.Expected(ex)) { return null; }
        }
        // Fallback for unmigrated 0.6.0 read
        try
        {
            var legacy = TryReadLegacyIconBytes(sha256, out _);
            return legacy != null && AttachmentRules.ComputeSha256(legacy) == sha256 ? legacy : null;
        }
        catch (Exception ex) when (MapFile.Expected(ex)) { return null; }
    }

    public Library ImportCustomIconTransactional(
        byte[] pngBytes,
        string displayName,
        Func<IDisposable?>? enterWriter,
        out LibraryIconEntry entry,
        out bool deduplicated,
        Action<Library>? writeLibraryOverride = null)
    {
        var validated = IconLibrary.LoadAndValidateIcon(pngBytes, displayName);
        using var lease = enterWriter?.Invoke();
        EnsureStore();
        MigrateLegacyStorageIfNeeded();
        var current = ReadLibrary();
        var existing = (current.CustomIcons ?? []).FirstOrDefault(i => i.Sha256 == validated.Sha256);
        if (existing != null)
        {
            entry = existing;
            deduplicated = true;
            return current;
        }

        if ((current.CustomIcons?.Length ?? 0) >= IconLimit)
            throw new InvalidDataException($"Knihovna pojme nejvýše {IconLimit} vlastních ikon.");

        entry = new LibraryIconEntry(validated.Sha256, validated.Name, validated.Width, validated.Height);
        var next = current with { CustomIcons = [.. (current.CustomIcons ?? []), entry] };

        if (writeLibraryOverride != null)
        {
            writeLibraryOverride(next);
            deduplicated = false;
            return next;
        }

        var assets = LoadPackAssetEntriesOrEmpty();
        assets[IconPackEntryFor(validated.Sha256, validated.Bytes!)] = validated.Bytes!;
        WriteLibraryPackAtomic(next, assets);
        if (File.Exists(LibraryFile)) File.Delete(LibraryFile);
        deduplicated = false;
        return next;
    }

    public Library DeleteCustomIconTransactional(string sha256, Func<IDisposable?>? enterWriter)
    {
        using var lease = enterWriter?.Invoke();
        EnsureStore();
        MigrateLegacyStorageIfNeeded();
        var current = ReadLibrary();
        var next = current with
        {
            CustomIcons = (current.CustomIcons ?? []).Where(i => i.Sha256 != sha256).ToArray(),
            FavoriteIcons = (current.FavoriteIcons ?? []).Where(k => k != "custom:" + sha256).ToArray()
        };
        var assets = LoadPackAssetEntriesOrEmpty();
        assets.Remove(IconPackEntry(sha256));
        assets.Remove(IconPackSvgEntry(sha256));
        if (assets.Count > 0)
        {
            WriteLibraryPackAtomic(next, assets);
            if (File.Exists(LibraryFile)) File.Delete(LibraryFile);
        }
        else
        {
            WriteCatalogue(next);
            if (File.Exists(LibraryPackFile)) File.Delete(LibraryPackFile);
        }
        return next;
    }

    public Map ReadCustomTemplate(string fileName)
    {
        if (!ValidTemplateName(fileName)) throw new InvalidDataException("Neplatný název souboru šablony.");
        if (File.Exists(LibraryPackFile))
        {
            LocalStoragePath.Require(LibraryPackFile);
            using var zip = ZipFile.OpenRead(LibraryPackFile);
            var entry = zip.GetEntry(TemplatePackEntry(fileName))
                ?? throw new InvalidDataException($"Vlastní šablona „{fileName}“ nebyla nalezena.");
            byte[] bytes = ReadBoundedEntry(entry, MapFile.Limit);
            using var ms = new MemoryStream(bytes, writable: false);
            return MapFile.Read(ms, recovery: false).Map;
        }
        var legacy = TryReadLegacyTemplateBytes(fileName, out _)
            ?? throw new FileNotFoundException($"Vlastní šablona „{fileName}“ neexistuje.");
        using var lms = new MemoryStream(legacy, writable: false);
        return MapFile.Read(lms, recovery: false).Map;
    }

    public Library SaveCustomTemplateTransactional(
        Map template,
        string name,
        string category,
        Func<IDisposable?>? enterWriter,
        out LibraryTemplateEntry entry,
        Action<Library>? writeLibraryOverride = null)
    {
        byte[] templateBytes = MapFile.SerializeTemplateBytes(template);
        using var lease = enterWriter?.Invoke();
        EnsureStore();
        MigrateLegacyStorageIfNeeded();
        var current = ReadLibrary();
        if ((current.Templates?.Length ?? 0) >= TemplateLimit)
            throw new InvalidDataException($"Knihovna pojme nejvýše {TemplateLimit} vlastních šablon.");

        string id = Guid.NewGuid().ToString("N");
        string fileName = TemplateFileName(id);
        entry = new LibraryTemplateEntry(id, name, category, fileName, DateTimeOffset.UtcNow);
        var next = current with { Templates = [.. (current.Templates ?? []), entry] };

        if (writeLibraryOverride != null)
        {
            writeLibraryOverride(next);
            return next;
        }

        var assets = LoadPackAssetEntriesOrEmpty();
        assets[TemplatePackEntry(fileName)] = templateBytes;
        WriteLibraryPackAtomic(next, assets);
        if (File.Exists(LibraryFile)) File.Delete(LibraryFile);
        return next;
    }

    public Library DeleteCustomTemplateTransactional(string id, string fileName, Func<IDisposable?>? enterWriter)
    {
        using var lease = enterWriter?.Invoke();
        EnsureStore();
        MigrateLegacyStorageIfNeeded();
        var current = ReadLibrary();
        var next = current with
        {
            Templates = (current.Templates ?? []).Where(t => t.Id != id).ToArray()
        };
        var assets = LoadPackAssetEntriesOrEmpty();
        assets.Remove(TemplatePackEntry(fileName));
        if (assets.Count > 0)
        {
            WriteLibraryPackAtomic(next, assets);
            if (File.Exists(LibraryFile)) File.Delete(LibraryFile);
        }
        else
        {
            WriteCatalogue(next);
            if (File.Exists(LibraryPackFile)) File.Delete(LibraryPackFile);
        }
        return next;
    }

    public (string[] MissingAssets, string[] OrphanAssets) DiagnoseAssets()
    {
        if (!RestoreGate.Exists(Folder)) return ([], []);
        var missing = new List<string>();
        var orphan = new List<string>();

        if (File.Exists(LibraryPackFile))
        {
            try
            {
                using var fs = File.OpenRead(LibraryPackFile);
                _ = ValidateLibraryPackStream(fs, out _);
            }
            catch (Exception ex) when (MapFile.Expected(ex))
            {
                missing.Add(ex.Message);
            }
        }

        // Report any leftover loose legacy files or conflicting library.json without deleting them
        foreach (var path in Directory.EnumerateFiles(Folder))
        {
            string name = Path.GetFileName(path);
            if (ValidLegacyIconFileName(name) || ValidTemplateName(name)
                || name.Equals(LegacyIconsArchive, StringComparison.OrdinalIgnoreCase)
                || name.Equals(LegacyTemplatesArchive, StringComparison.OrdinalIgnoreCase)
                || (File.Exists(LibraryPackFile) && name.Equals(Catalogue, StringComparison.OrdinalIgnoreCase)))
                orphan.Add(name);
        }
        return (missing.Order().ToArray(), orphan.Order().ToArray());
    }

    public void RequireSavePath(string path)
    {
        if (!Inside(path)) return;
        if (!Contains(path) || !ValidName(Path.GetFileName(path)))
            throw new InvalidDataException("Ve spravované složce použijte 1 až 60 písmen bez diakritiky, číslic nebo pomlček. Název začněte písmenem nebo číslicí.");
        EnsureStore();
        if (!File.Exists(path) && Directory.EnumerateFiles(Folder, "*.mmind").Count() >= MapLimit)
            throw new InvalidDataException(FullMessage);
    }
}
