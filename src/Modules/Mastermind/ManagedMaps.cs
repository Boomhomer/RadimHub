using RadimHub.Backup;
using RadimHub.Restore;

namespace RadimHub.Mastermind;

internal sealed class ManagedMaps(string directory)
{
    internal const string Catalogue = "library.json";
    internal const int MapLimit = 63;
    internal const int TemplateLimit = 32;
    internal const int IconLimit = 128;

    public string Parent => Path.Combine(directory, "managed");
    public string Folder => Path.Combine(Parent, "maps");
    private string LibraryFile => Path.Combine(Folder, Catalogue);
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

    public static bool ValidIconName(string name) =>
        name.StartsWith("i-", StringComparison.Ordinal)
        && name.EndsWith(".png", StringComparison.Ordinal)
        && name.Length == 2 + 32 + 4
        && name.AsSpan(2, 32).IndexOfAnyExcept("0123456789abcdef") == -1;

    public static string IconFileName(string sha256) => $"i-{sha256[..32]}.png";
    public static string TemplateFileName(string id) => $"t-{id}.mmtemplate";

    public bool Contains(string path) => Path.GetDirectoryName(Path.GetFullPath(path)) is { } parent &&
        parent.Equals(Folder, StringComparison.OrdinalIgnoreCase);

    public bool Inside(string path) => Path.GetFullPath(path).StartsWith(Folder + Path.DirectorySeparatorChar,
        StringComparison.OrdinalIgnoreCase);

    public string Resolve(string reference) => ValidName(reference) ? Path.Combine(Folder, reference) : reference;
    public string ResolveIcon(string sha256) => Path.Combine(Folder, IconFileName(sha256));
    public string ResolveTemplate(string fileName)
    {
        if (!ValidTemplateName(fileName)) throw new InvalidDataException("Neplatný název souboru šablony.");
        return Path.Combine(Folder, fileName);
    }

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

    public byte[]? ReadCustomIconBytes(string sha256)
    {
        if (!AttachmentRules.IsValidSha256(sha256)) return null;
        string path = ResolveIcon(sha256);
        LocalStoragePath.Require(path);
        if (!File.Exists(path)) return null;
        var bytes = File.ReadAllBytes(path);
        return bytes.Length <= CustomIconRef.MaxBytes && AttachmentRules.ComputeSha256(bytes) == sha256 ? bytes : null;
    }

    public bool WriteCustomIcon(CustomIconRef icon)
    {
        if (icon.Bytes == null || !icon.Valid) throw new InvalidDataException("Neplatná vlastní ikona.");
        EnsureStore();
        string path = ResolveIcon(icon.Sha256);
        LocalStoragePath.Require(path);
        if (File.Exists(path)) return false;
        string temp = Path.Combine(Parent, $"{Guid.NewGuid():N}.tmp");
        LocalStoragePath.Require(temp);
        using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            output.Write(icon.Bytes);
            output.Flush(true);
            output.Dispose();
            File.Move(temp, path, true);
            return true;
        }
        finally { output.Dispose(); if (File.Exists(temp)) File.Delete(temp); }
    }

    public void DeleteCustomIcon(string sha256)
    {
        if (!AttachmentRules.IsValidSha256(sha256)) return;
        string path = ResolveIcon(sha256);
        LocalStoragePath.Require(path);
        if (File.Exists(path)) File.Delete(path);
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

    /// <summary>
    /// Atomically validates capacity, deduplicates, writes icon file and updates library.json under a single writer lease.
    /// On catalog write failure, removes only a file newly created by this operation.
    /// </summary>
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
            // Ensure file exists on disk if previously missing, without consuming another capacity slot
            if (ReadCustomIconBytes(existing.Sha256) == null)
                WriteCustomIcon(validated);
            entry = existing;
            deduplicated = true;
            return current;
        }

        if ((current.CustomIcons?.Length ?? 0) >= IconLimit)
            throw new InvalidDataException($"Knihovna pojme nejvýše {IconLimit} vlastních ikon.");

        entry = new LibraryIconEntry(validated.Sha256, validated.Name, validated.Width, validated.Height);
        var next = current with { CustomIcons = [.. (current.CustomIcons ?? []), entry] };

        bool createdNewFile = WriteCustomIcon(validated);
        try
        {
            if (writeLibraryOverride != null) writeLibraryOverride(next);
            else WriteLibrary(next);
            deduplicated = false;
            return next;
        }
        catch
        {
            if (createdNewFile)
            {
                try { DeleteCustomIcon(validated.Sha256); } catch { }
            }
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
        try { DeleteCustomIcon(sha256); } catch { }
        return next;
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

        string id = Guid.NewGuid().ToString("N");
        string fileName = TemplateFileName(id);
        entry = new LibraryTemplateEntry(id, name, category, fileName, DateTimeOffset.UtcNow);
        var next = current with { Templates = [.. (current.Templates ?? []), entry] };

        WriteCustomTemplate(template, id);
        try
        {
            if (writeLibraryOverride != null) writeLibraryOverride(next);
            else WriteLibrary(next);
            return next;
        }
        catch
        {
            try { DeleteCustomTemplate(fileName); } catch { }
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
        try { DeleteCustomTemplate(fileName); } catch { }
        return next;
    }

    /// <summary>
    /// Non-destructive diagnostic check for missing or orphaned icon/template files in managed/maps.
    /// Never deletes user data automatically.
    /// </summary>
    public (string[] MissingFiles, string[] OrphanFiles) DiagnoseAssets()
    {
        if (!RestoreGate.Exists(Folder)) return ([], []);
        var lib = ReadLibrary();
        var diskFiles = Directory.EnumerateFileSystemEntries(Folder)
            .Select(Path.GetFileName)
            .Where(n => n != null)
            .Select(n => n!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var referencedIcons = (lib.CustomIcons ?? []).Select(i => IconFileName(i.Sha256)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var referencedTemplates = (lib.Templates ?? []).Select(t => t.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var missing = new List<string>();
        foreach (var f in referencedIcons.Concat(referencedTemplates))
            if (!diskFiles.Contains(f)) missing.Add(f);

        var orphan = new List<string>();
        foreach (var f in diskFiles)
        {
            if (ValidIconName(f) && !referencedIcons.Contains(f)) orphan.Add(f);
            else if (ValidTemplateName(f) && !referencedTemplates.Contains(f)) orphan.Add(f);
        }
        return (missing.Order().ToArray(), orphan.Order().ToArray());
    }

    public string WriteCustomTemplate(Map template, string id)
    {
        EnsureStore();
        string fileName = TemplateFileName(id);
        string path = ResolveTemplate(fileName);
        MapFile.WriteTemplate(path, template, Parent);
        return fileName;
    }

    public Map ReadCustomTemplate(string fileName)
    {
        string path = ResolveTemplate(fileName);
        return MapFile.ReadTemplate(path).Map;
    }

    public void DeleteCustomTemplate(string fileName)
    {
        if (!ValidTemplateName(fileName)) return;
        string path = ResolveTemplate(fileName);
        LocalStoragePath.Require(path);
        if (File.Exists(path)) File.Delete(path);
    }

    public void RequireSavePath(string path)
    {
        if (!Inside(path)) return;
        if (!Contains(path) || !ValidName(Path.GetFileName(path)))
            throw new InvalidDataException("Ve spravované složce použijte 1 až 60 písmen bez diakritiky, číslic nebo pomlček. Název začněte písmenem nebo číslicí.");
        EnsureStore();
        if (!File.Exists(path) && Directory.EnumerateFiles(Folder, "*.mmind").Count() >= MapLimit)
            throw new InvalidDataException($"Spravovaná složka pojme {MapLimit} map. Zvolte soubor mimo ni nebo uvolněte místo.");
    }
}
