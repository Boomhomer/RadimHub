using System.Globalization;
using System.IO.Compression;
using System.Text;
using RadimHub.Restore;

namespace RadimHub.Mastermind;

internal sealed partial class ManagedMaps
{
    internal const string OriginalCatalogues = "library-before-0.7.0";

    private static string FullMessage => $"Spravovaná složka pojme {MapLimit} map včetně archivu a koše. "
        + "Uvolněte místo trvalým smazáním mapy z koše, nebo mapu uložte mimo spravovanou složku.";

    private void WriteCatalogue(Library library)
    {
        PreserveOriginalCatalogue();
        library.Write(LibraryFile, Parent);
    }

    /// <summary>
    /// Před prvním zápisem schématu 2 uloží bajtovou kopii původního katalogu, i poškozeného. Leží mimo spravovanou
    /// složku, protože v ní by neznámý soubor zablokoval Backup V2.
    /// </summary>
    private void PreserveOriginalCatalogue()
    {
        foreach (string source in new[] { LibraryPackFile, LibraryFile })
            if (RestoreGate.Exists(source) && StoredSchema(source) < Library.CurrentSchema) Preserve(source);
    }

    private void Preserve(string source)
    {
        string folder = Path.Combine(directory, OriginalCatalogues);
        string hash = ComputeFileSha256(source);
        string target = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(source)}-{hash[..16]}{Path.GetExtension(source)}");
        LocalStoragePath.Require(target);
        if (File.Exists(target) && ComputeFileSha256(target) == hash) return;
        Directory.CreateDirectory(folder);
        string temp = Path.Combine(folder, $"{Guid.NewGuid():N}.tmp");
        try
        {
            File.Copy(source, temp);
            if (ComputeFileSha256(temp) != hash) throw new IOException("Kopii původní knihovny se nepodařilo ověřit.");
            File.Move(temp, target, true);
        }
        finally { File.Delete(temp); }
    }

    /// <summary>Schéma uloženého katalogu; nečitelný se počítá jako starý, aby se před přepsáním zachoval.</summary>
    private static int StoredSchema(string path)
    {
        try
        {
            if (!path.EndsWith(".mmpack", StringComparison.OrdinalIgnoreCase))
            {
                using var file = File.OpenRead(path);
                return Library.SchemaOf(file);
            }
            using var zip = ZipFile.OpenRead(path);
            if (zip.GetEntry(Catalogue) is not { } entry) return 0;
            using var json = new MemoryStream(ReadBoundedEntry(entry, 4 * 1024 * 1024), false);
            return Library.SchemaOf(json);
        }
        catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException) { return 0; }
    }

    /// <summary>Volný název souboru odvozený od názvu mapy: bez diakritiky, jen písmena, číslice a pomlčky.</summary>
    internal string FreeFileName(string title)
    {
        var slug = new StringBuilder();
        foreach (char c in title.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsAsciiLetterOrDigit(c)) slug.Append(c);
            else if (slug.Length > 0 && slug[^1] != '-') slug.Append('-');
        }
        string stem = slug.ToString()[..Math.Min(slug.Length, 54)].Trim('-');
        if (!ValidName(stem + ".mmind")) stem = "Mapa";
        for (int i = 1; ; i++)
        {
            string name = i == 1 ? $"{stem}.mmind" : $"{stem}-{i}.mmind";
            if (!File.Exists(Path.Combine(Folder, name))) return name;
        }
    }

    /// <summary>Vytvoří nový spravovaný soubor. Existující nikdy nepřepíše. Volá se se zápisovým zámkem.</summary>
    internal string Create(Func<string, Map> map, string title)
    {
        EnsureStore();
        string name = FreeFileName(title), path = Path.Combine(Folder, name);
        RequireSavePath(path);
        _ = MapFile.Write(path, map(name), null, staging: Parent);
        return name;
    }

    /// <summary>Uloží bajtovou kopii ověřené mapy do spravované složky.</summary>
    internal string Import(string source, string title)
    {
        _ = MapFile.Read(source, out var original);
        EnsureStore();
        string name = FreeFileName(title), path = Path.Combine(Folder, name);
        RequireSavePath(path);
        string temp = Path.Combine(Parent, $"{Guid.NewGuid():N}.tmp");
        LocalStoragePath.Require(temp);
        try
        {
            using (var from = File.OpenRead(source))
            using (var to = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                from.CopyTo(to);
                to.Flush(true);
            }
            if (!ComputeFileSha256(temp).Equals(original.Revision, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Soubor se během kopírování změnil. Zkuste to znovu.");
            File.Move(temp, path, false);
        }
        finally { File.Delete(temp); }
        return name;
    }

    /// <summary>
    /// Trvale smaže mapu z koše. Nejdřív odebere položku, potom soubor; když soubor smazat nejde, položku vrátí,
    /// takže katalog nikdy neukazuje na chybějící soubor.
    /// </summary>
    internal Library DeleteTrashed(string id)
    {
        var library = ReadLibrary();
        var entry = library.ById(id) ?? throw new InvalidDataException("Mapa už v knihovně není.");
        if (entry.State != EntryState.Trashed || !entry.Managed)
            throw new InvalidDataException("Trvale smazat lze jen spravovanou mapu z koše.");
        string path = Path.Combine(Folder, entry.Path);
        if (!Contains(path)) throw new InvalidDataException("Mapa neleží ve spravované složce.");
        LocalStoragePath.Require(path);
        var next = library.Without(id);
        WriteLibrary(next);
        try { File.Delete(path); }
        catch
        {
            WriteLibrary(library);
            throw;
        }
        return next;
    }

    /// <summary>Spravované soubory bez položky v katalogu; vznikaly dřívějším „Odebrat z knihovny“.</summary>
    internal string[] Unlisted(Library library) => !RestoreGate.Exists(Folder) ? []
        : Directory.EnumerateFiles(Folder, "*.mmind").Select(p => Path.GetFileName(p))
            .Where(n => ValidName(n) && library.At(n) == null).Order(StringComparer.OrdinalIgnoreCase).ToArray();
}
