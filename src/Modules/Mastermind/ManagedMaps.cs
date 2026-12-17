using RadimHub.Backup;
using RadimHub.Restore;

namespace RadimHub.Mastermind;

internal sealed class ManagedMaps(string directory)
{
    internal const string Catalogue = "library.json";
    internal const int MapLimit = 63;
    public string Parent => Path.Combine(directory, "managed");
    public string Folder => Path.Combine(Parent, "maps");
    private string LibraryFile => Path.Combine(Folder, Catalogue);
    private string LegacyLibrary => Path.Combine(directory, Catalogue);

    public static bool ValidName(string name) =>
        name.EndsWith(".mmind", StringComparison.OrdinalIgnoreCase) && name.Length is > 6 and <= 66
        && char.IsAsciiLetterOrDigit(name[0]) && !BinaryBackupSnapshot.Reserved(name)
        && name.AsSpan(0, name.Length - 6).IndexOfAnyExcept("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-") == -1;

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
