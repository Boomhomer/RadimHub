using System.IO.Compression;
using RadimHub.Backup;
using RadimHub.Restore;

namespace RadimHub.Mastermind;

internal sealed class ManagedMaps(string directory)
{
    internal const string Catalogue = "library.json";
    internal const string IconsArchive = "icons.mmassets";
    internal const string TemplatesArchive = "templates.mmassets";
    internal const int MapLimit = 63;
    internal const int CollectionFileLimit = 64;
    internal const int TemplateLimit = 32;
    internal const int IconLimit = 128;

    public string Parent => Path.Combine(directory, "managed");
    public string Folder => Path.Combine(Parent, "maps");
    private string LibraryFile => Path.Combine(Folder, Catalogue);
    private string IconsArchivePath => Path.Combine(Folder, IconsArchive);
    private string TemplatesArchivePath => Path.Combine(Folder, TemplatesArchive);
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

    public static string IconEntryName(string sha256) => $"{sha256}.png";
    public static string TemplateFileName(string id) => $"t-{id}.mmtemplate";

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

    public Library ReadLibrary()
    {
        LocalStoragePath.Require(LibraryFile);
        if (RestoreGate.Exists(LibraryFile)) return Library.Read(LibraryFile);
        if (RestoreGate.Exists(Folder) && Directory.EnumerateFileSystemEntries(Folder).Any())
            throw new InvalidDataException("Ve spravovaném úložišti chybí knihovna Mastermind.");
        return Library.Read(LegacyLibrary);
    }

    public void EnsureStore()
    {
        EnsureParent();
        RestoreGate.EnsurePrivateRoot(Folder);
        if (RestoreGate.Exists(LibraryFile)) return;
        var initial = ReadLibrary();
        try { initial.Write(LibraryFile, Parent, overwrite: false); }
        catch (IOException) when (File.Exists(LibraryFile)) { _ = Library.Read(LibraryFile); }
    }

    public void WriteLibrary(Library library)
    {
        EnsureStore();
        library.Write(LibraryFile, Parent);
    }

    public static byte[] ReadValidatedIconFileBytes(string sourceFilePath)
    {
        if (string.IsNullOrWhiteSpace(sourceFilePath))
            throw new InvalidDataException("Nebyla vybrána cesta ke souboru ikony.");
        LocalStoragePath.Require(sourceFilePath);
        var info = new FileInfo(sourceFilePath);
        if (!info.Exists) throw new FileNotFoundException("Soubor ikony neexistuje.", sourceFilePath);
        if (info.Length <= 0 || info.Length > CustomIconRef.MaxBytes)
            throw new InvalidDataException($"Vlastní ikona musí být PNG soubor o velikosti nejvýše {CustomIconRef.MaxBytes / 1024} KiB.");
        return File.ReadAllBytes(sourceFilePath);
    }

    public byte[]? ReadCustomIconBytes(string sha256)
    {
        if (!AttachmentRules.IsValidSha256(sha256)) return null;
        if (!File.Exists(IconsArchivePath)) return null;
        LocalStoragePath.Require(IconsArchivePath);
        try
        {
            using var zip = ZipFile.OpenRead(IconsArchivePath);
            var entry = zip.GetEntry(IconEntryName(sha256));
            if (entry == null || entry.Length is <= 0 or > CustomIconRef.MaxBytes) return null;
            using var s = entry.Open();
            var bytes = new byte[entry.Length];
            s.ReadExactly(bytes);
            return AttachmentRules.ComputeSha256(bytes) == sha256 ? bytes : null;
        }
        catch (Exception ex) when (MapFile.Expected(ex))
        {
            return null;
        }
    }

    public void WriteCustomIcon(CustomIconRef icon)
    {
        if (icon.Bytes == null || !icon.Valid) throw new InvalidDataException("Neplatná vlastní ikona.");
        EnsureStore();
        UpdateArchiveAtomic(IconsArchivePath, dict => dict[IconEntryName(icon.Sha256)] = icon.Bytes);
    }

    public Library ImportCustomIconTransactional(
        byte[] pngBytes,
        string displayName,
        Func<IDisposable?>? enterWriter,
        out LibraryIconEntry entry,
        out bool deduplicated,
        Action<Library>? writeLibraryOverride = null)
    {
        var validated = IconLibrary.LoadAndValidatePng(pngBytes, displayName);
        using var lease = enterWriter?.Invoke();
        EnsureStore();
        var current = ReadLibrary();
        var existing = (current.CustomIcons ?? []).FirstOrDefault(i => i.Sha256 == validated.Sha256);
        if (existing != null)
        {
            if (ReadCustomIconBytes(existing.Sha256) == null)
                UpdateArchiveAtomic(IconsArchivePath, dict => dict[IconEntryName(validated.Sha256)] = validated.Bytes!);
            entry = existing;
            deduplicated = true;
            return current;
        }

        if ((current.CustomIcons?.Length ?? 0) >= IconLimit)
            throw new InvalidDataException($"Knihovna pojme nejvýše {IconLimit} vlastních ikon.");

        if (!File.Exists(IconsArchivePath) && CountManagedEntries() >= CollectionFileLimit)
            throw new InvalidDataException("Spravovaná složka dosáhla maximálního počtu položek zálohy.");

        entry = new LibraryIconEntry(validated.Sha256, validated.Name, validated.Width, validated.Height);
        var next = current with { CustomIcons = [.. (current.CustomIcons ?? []), entry] };

        byte[]? previousArchive = File.Exists(IconsArchivePath) ? File.ReadAllBytes(IconsArchivePath) : null;
        UpdateArchiveAtomic(IconsArchivePath, dict => dict[IconEntryName(validated.Sha256)] = validated.Bytes!);
        try
        {
            if (writeLibraryOverride != null) writeLibraryOverride(next);
            else WriteLibrary(next);
            deduplicated = false;
            return next;
        }
        catch
        {
            RestoreArchiveBytes(IconsArchivePath, previousArchive);
            throw;
        }
    }

    public Library DeleteCustomIconTransactional(string sha256, Func<IDisposable?>? enterWriter)
    {
        using var lease = enterWriter?.Invoke();
        EnsureStore();
        var current = ReadLibrary();
        var next = current with
        {
            CustomIcons = (current.CustomIcons ?? []).Where(i => i.Sha256 != sha256).ToArray(),
            FavoriteIcons = (current.FavoriteIcons ?? []).Where(k => k != "custom:" + sha256).ToArray()
        };
        WriteLibrary(next);
        try
        {
            UpdateArchiveAtomic(IconsArchivePath, dict => dict.Remove(IconEntryName(sha256)));
        }
        catch { }
        return next;
    }

    public string WriteCustomTemplate(Map template, string id)
    {
        EnsureStore();
        string fileName = TemplateFileName(id);
        byte[] bytes = MapFile.SerializeTemplateBytes(template);
        UpdateArchiveAtomic(TemplatesArchivePath, dict => dict[fileName] = bytes);
        return fileName;
    }

    public Map ReadCustomTemplate(string fileName)
    {
        if (!ValidTemplateName(fileName)) throw new InvalidDataException("Neplatný název souboru šablony.");
        if (!File.Exists(TemplatesArchivePath)) throw new FileNotFoundException("Archiv vlastních šablon neexistuje.", TemplatesArchivePath);
        LocalStoragePath.Require(TemplatesArchivePath);
        using var zip = ZipFile.OpenRead(TemplatesArchivePath);
        var entry = zip.GetEntry(fileName) ?? throw new InvalidDataException($"Vlastní šablona „{fileName}“ nebyla nalezena.");
        if (entry.Length is <= 0 or > MapFile.Limit) throw new InvalidDataException("Neplatná velikost vlastní šablony.");
        using var s = entry.Open();
        using var ms = new MemoryStream((int)entry.Length);
        s.CopyTo(ms);
        ms.Position = 0;
        return MapFile.Read(ms, recovery: false).Map;
    }

    public Library SaveCustomTemplateTransactional(
        Map template,
        string name,
        string category,
        Func<IDisposable?>? enterWriter,
        out LibraryTemplateEntry entry,
        Action<Library>? writeLibraryOverride = null)
    {
        using var lease = enterWriter?.Invoke();
        EnsureStore();
        var current = ReadLibrary();
        if ((current.Templates?.Length ?? 0) >= TemplateLimit)
            throw new InvalidDataException($"Knihovna pojme nejvýše {TemplateLimit} vlastních šablon.");

        if (!File.Exists(TemplatesArchivePath) && CountManagedEntries() >= CollectionFileLimit)
            throw new InvalidDataException("Spravovaná složka dosáhla maximálního počtu položek zálohy.");

        string id = Guid.NewGuid().ToString("N");
        string fileName = TemplateFileName(id);
        entry = new LibraryTemplateEntry(id, name, category, fileName, DateTimeOffset.UtcNow);
        var next = current with { Templates = [.. (current.Templates ?? []), entry] };

        byte[] templateBytes = MapFile.SerializeTemplateBytes(template);
        byte[]? previousArchive = File.Exists(TemplatesArchivePath) ? File.ReadAllBytes(TemplatesArchivePath) : null;
        UpdateArchiveAtomic(TemplatesArchivePath, dict => dict[fileName] = templateBytes);
        try
        {
            if (writeLibraryOverride != null) writeLibraryOverride(next);
            else WriteLibrary(next);
            return next;
        }
        catch
        {
            RestoreArchiveBytes(TemplatesArchivePath, previousArchive);
            throw;
        }
    }

    public Library DeleteCustomTemplateTransactional(string id, string fileName, Func<IDisposable?>? enterWriter)
    {
        using var lease = enterWriter?.Invoke();
        EnsureStore();
        var current = ReadLibrary();
        var next = current with
        {
            Templates = (current.Templates ?? []).Where(t => t.Id != id).ToArray()
        };
        WriteLibrary(next);
        try
        {
            UpdateArchiveAtomic(TemplatesArchivePath, dict => dict.Remove(fileName));
        }
        catch { }
        return next;
    }

    public (string[] MissingAssets, string[] OrphanAssets) DiagnoseAssets()
    {
        if (!RestoreGate.Exists(Folder)) return ([], []);
        var lib = ReadLibrary();
        var missing = new List<string>();
        var orphan = new List<string>();

        var refIcons = (lib.CustomIcons ?? []).Select(i => IconEntryName(i.Sha256)).ToHashSet(StringComparer.Ordinal);
        var diskIcons = ReadArchiveEntryNames(IconsArchivePath);
        foreach (var r in refIcons) if (!diskIcons.Contains(r)) missing.Add($"icons:{r}");
        foreach (var d in diskIcons) if (!refIcons.Contains(d)) orphan.Add($"icons:{d}");

        var refTpls = (lib.Templates ?? []).Select(t => t.FileName).ToHashSet(StringComparer.Ordinal);
        var diskTpls = ReadArchiveEntryNames(TemplatesArchivePath);
        foreach (var r in refTpls) if (!diskTpls.Contains(r)) missing.Add($"templates:{r}");
        foreach (var d in diskTpls) if (!refTpls.Contains(d)) orphan.Add($"templates:{d}");

        return (missing.Order().ToArray(), orphan.Order().ToArray());
    }

    private static HashSet<string> ReadArchiveEntryNames(string archivePath)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (!File.Exists(archivePath)) return set;
        using var zip = ZipFile.OpenRead(archivePath);
        foreach (var e in zip.Entries) set.Add(e.FullName);
        return set;
    }

    private int CountManagedEntries() =>
        RestoreGate.Exists(Folder) ? Directory.EnumerateFileSystemEntries(Folder).Count() : 0;

    private void UpdateArchiveAtomic(string archivePath, Action<Dictionary<string, byte[]>> mutate)
    {
        LocalStoragePath.Require(archivePath);
        var map = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (File.Exists(archivePath))
        {
            using var zip = ZipFile.OpenRead(archivePath);
            foreach (var e in zip.Entries)
            {
                using var s = e.Open();
                var buf = new byte[e.Length];
                s.ReadExactly(buf);
                map[e.FullName] = buf;
            }
        }
        mutate(map);
        if (map.Count == 0)
        {
            if (File.Exists(archivePath)) File.Delete(archivePath);
            return;
        }
        string temp = Path.Combine(Parent, $"{Guid.NewGuid():N}.tmp");
        LocalStoragePath.Require(temp);
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
                {
                    foreach (var kv in map.OrderBy(k => k.Key, StringComparer.Ordinal))
                    {
                        using var es = zip.CreateEntry(kv.Key, CompressionLevel.NoCompression).Open();
                        es.Write(kv.Value, 0, kv.Value.Length);
                    }
                }
                output.Flush(true);
            }
            File.Move(temp, archivePath, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private void RestoreArchiveBytes(string archivePath, byte[]? previousBytes)
    {
        try
        {
            if (previousBytes == null)
            {
                if (File.Exists(archivePath)) File.Delete(archivePath);
                return;
            }
            string temp = Path.Combine(Parent, $"{Guid.NewGuid():N}.rollback.tmp");
            File.WriteAllBytes(temp, previousBytes);
            File.Move(temp, archivePath, overwrite: true);
        }
        catch { }
    }

    public void RequireSavePath(string path)
    {
        if (!Inside(path)) return;
        if (!Contains(path) || !ValidName(Path.GetFileName(path)))
            throw new InvalidDataException("Ve spravované složce použijte 1 až 60 písmen bez diakritiky, číslic nebo pomlček. Název začněte písmenem nebo číslicí.");
        EnsureStore();
        if (!File.Exists(path) && (Directory.EnumerateFiles(Folder, "*.mmind").Count() >= MapLimit || CountManagedEntries() >= CollectionFileLimit))
            throw new InvalidDataException($"Spravovaná složka pojme nejvýše {MapLimit} map (celkem {CollectionFileLimit} souborů včetně knihovny). Zvolte soubor mimo ni nebo uvolněte místo.");
    }
}
