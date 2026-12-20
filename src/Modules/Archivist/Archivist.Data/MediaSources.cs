using System.Globalization;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.Archivist;

/// <summary>One image of a record that names a file. Path is null when the text of the catalogue is not a usable relative path.</summary>
internal sealed record SourceLink(string Link, string? Path);
/// <param name="Folder">The folder with the originals as it is set on this computer now.</param>
internal sealed record SourceCatalog(string Id, string Name, string? Folder, IReadOnlyList<SourceLink> Links, int WithoutPath);
/// <param name="Below">The path below the parent root, empty without one.</param>
/// <param name="Problem">A reason of <see cref="MediaReason.OfRoot"/> when the folder cannot be read now.</param>
internal sealed record SourceRoot(string Id, string Folder, string? Parent, string Below, string? Problem);
internal sealed record SourceFile(string Root, string Path, FileFacts Facts, bool Linked);
/// <summary>A folder that must not meet the originals.</summary>
/// <param name="Both">The originals may not lie in it either; otherwise only it may not lie among them.</param>
internal sealed record ApartFolder(string Name, string Folder, bool Both);

/// <summary>
/// AR-07B: what exactly a backup of the originals would take now. The folders are only listed and every file is opened for a
/// moment for reading, nothing is hashed. The same question asked twice has the same <see cref="Signature"/> only when no
/// folder, file, time or obstacle changed in between.
/// </summary>
internal sealed class MediaSources
{
    private const string CaseLeftover = ".ar06a-case-", OwnCopy = ".archivist-copy-", Unfinished = ".tmp";
    private static readonly string[] Regenerable = ["Thumbs.db", "ehthumbs.db"], OfDriveRoot = ["$RECYCLE.BIN", "System Volume Information"];

    internal IReadOnlyList<SourceCatalog> Catalogs { get; }
    internal IReadOnlyList<SourceRoot> Roots { get; }
    internal IReadOnlyList<SourceFile> Files { get; }
    internal IReadOnlyList<MediaException> Exceptions { get; }
    /// <summary>What is left out on purpose: caches of Windows and own unfinished copies.</summary>
    internal IReadOnlyList<string> Excluded { get; }
    internal string Signature { get; }

    /// <summary>Which folders and links the saved catalogues have. The caller holds them, see <see cref="CatalogStore.Hold"/>.</summary>
    internal static IReadOnlyList<SourceCatalog> Scope(CatalogStore store, CancellationToken token)
    {
        var result = new List<SourceCatalog>();
        foreach (var entry in store.Set.Read())
        {
            token.ThrowIfCancellationRequested();
            var links = new List<SourceLink>();
            int without = 0;
            foreach (var slot in MediaSlot.Declared(CatalogFolder.Read(store.Set.Place(entry.Id)).Catalog).Where(s => !s.IsMainDocumentMirror))
                if (slot.Path.Length > 0) links.Add(new($"{slot.RecordId}#{slot.Role}", RelativePath.Refusal(slot.Path, out var parts) == null ? string.Join('/', parts) : null));
                else if (!slot.Embedded) without++;
            result.Add(new(entry.Id, entry.Name, store.Local.MediaFolder(entry.Id), links, without));
        }
        return result;
    }

    internal MediaSources(IReadOnlyList<SourceCatalog> catalogs, IReadOnlyList<ApartFolder> apart, CancellationToken token, Action<int>? found = null)
    {
        Catalogs = catalogs;
        Roots = RootsOf(catalogs, apart);
        var rootById = Roots.ToDictionary(r => r.Id, StringComparer.Ordinal);

        var linked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var catalog in catalogs)
            if (catalog.Folder != null) foreach (var link in catalog.Links) if (link.Path != null) linked.Add(At(Full(catalog.Folder), link.Path));

        var files = new List<SourceFile>();
        var excluded = new List<string>();
        var obstacles = new Dictionary<string, MediaException>(StringComparer.OrdinalIgnoreCase); // by the full path
        foreach (var root in Roots) if (root.Problem != null) obstacles[root.Folder] = new(root.Problem, null, root.Id, null, null, 0);
        var forbidden = apart.SelectMany(a => MediaPlace.Above(a.Folder).Take(1).Select(id => (a.Name, Id: id))).ToArray();
        var leftovers = new List<string>();
        // A folder inside another readable one is read as a part of it, so no file is read twice.
        foreach (var root in Roots.Where(r => r.Problem == null && !Parents(r).Any(p => p.Problem == null)))
            Walk(root.Folder, [.. Roots.Where(r => MediaPlace.Holds(root.Folder, r.Folder)).OrderByDescending(r => r.Folder.Length)]);
        if (leftovers.Count > 0)
            throw new MigrationException("renameLeftover", $"Ve složce médií zůstal dočasný soubor po přejmenování obrázků: {Some(leftovers)}. Může to být jediná kopie originálu. Srovnejte ho v nabídce Diagnostika a párování obrázků a zálohu spusťte znovu.");

        Files = [.. files.OrderBy(f => f.Root, StringComparer.Ordinal).ThenBy(f => f.Path, StringComparer.Ordinal)];
        Excluded = [.. excluded.Order(StringComparer.Ordinal)];
        if (Files.Count > MediaSnapshot.MaxFiles) throw new MigrationException("tooMany", $"Složky médií mají víc než {MediaSnapshot.MaxFiles} souborů. To jedna záloha neumí.");
        Exceptions = [.. Missing(obstacles)];
        if (Exceptions.Count > MediaSnapshot.MaxExceptions) throw new MigrationException("tooMany", $"Překážek je víc než {MediaSnapshot.MaxExceptions}. Nejspíš je nastavená jiná složka médií, zkontrolujte ji.");

        var names = new MediaNames();
        foreach (var root in Roots.Where(r => r.Parent != null)) RequireUnique(names, Place(root, ""), folder: true);
        foreach (var file in Files) RequireUnique(names, Place(rootById[file.Root], file.Path), folder: false);
        Signature = Sign();

        IEnumerable<SourceRoot> Parents(SourceRoot root) { for (string? p = root.Parent; p != null; p = rootById[p].Parent) yield return rootById[p]; }
        (string Tree, string Path) Place(SourceRoot root, string path)
        {
            path = MediaSnapshot.Join(root.Below, path);
            foreach (var parent in Parents(root)) { root = parent; path = MediaSnapshot.Join(parent.Below, path); }
            return (root.Id, path);
        }

        void Walk(string folder, SourceRoot[] inside)
        {
            token.ThrowIfCancellationRequested();
            var root = inside.First(r => MediaPlace.Holds(r.Folder, folder));
            bool top = root.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase);
            string relative = top ? "" : folder[(root.Folder.TrimEnd('\\').Length + 1)..].Replace('\\', '/');
            // Held while it is listed and entered, so it cannot become a link to another place.
            SafeFileHandle held;
            try { held = FileHandle.Folder(folder); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Stop(error is PathRefusedException ? MediaReason.FolderLink : MediaReason.FolderNoAccess); return; }
            using (held)
            {
                var identity = FileHandle.Identity(held);
                if (forbidden.FirstOrDefault(f => f.Id == identity) is { Name: { } name }) throw Overlap(name);
                if (MediaRepository.LooksLikeOne(folder)) throw new MigrationException("overlap", $"Ve složce médií leží úložiště záloh médií („{Display(Path.GetFileName(folder))}“). Přesuňte ho jinam, jinak by se zálohovaly zálohy.");
                FileSystemInfo[] entries;
                try { entries = [.. new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }).OrderBy(e => e.Name, StringComparer.Ordinal)]; }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Stop(MediaReason.FolderNoAccess); return; }
                foreach (var entry in entries) Take(folder, relative, root, inside, entry);
            }

            void Stop(string reason) => obstacles[folder] = top ? new(MediaReason.RootNoAccess, null, root.Id, null, null, 0) : new(reason, null, root.Id, Display(relative), null, 0);
        }

        void Take(string folder, string relative, SourceRoot root, SourceRoot[] inside, FileSystemInfo entry)
        {
            string path = MediaSnapshot.Join(relative, entry.Name), full = Path.Join(folder, entry.Name), shown = Display(path);
            bool isFolder = (entry.Attributes & FileAttributes.Directory) != 0;
            if (isFolder && Path.GetPathRoot(folder) == folder && OfDriveRoot.Contains(entry.Name, StringComparer.OrdinalIgnoreCase)) { excluded.Add(shown); return; }
            if (obstacles.ContainsKey(full)) return; // a root of its own that cannot be read
            if (!MediaSnapshot.IsPath(path)) { Obstacle(MediaReason.BadName); return; }
            if (isFolder)
            {
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) Obstacle(MediaReason.FolderLink); else Walk(full, inside);
                return;
            }
            if (Between(entry.Name, CaseLeftover)) { leftovers.Add(shown); return; }
            bool isLinked = linked.Contains(full);
            if (!isLinked && (Regenerable.Contains(entry.Name, StringComparer.OrdinalIgnoreCase) || Between(entry.Name, OwnCopy))) { excluded.Add(shown); return; }
            try
            {
                using var file = FileHandle.Read(full);
                files.Add(new(root.Id, path, FileHandle.Facts(file), isLinked));
                found?.Invoke(files.Count);
            }
            catch (FileNotFoundException) { throw new MigrationException("sourceChanged", $"Složka médií se během čtení mění, zmizel soubor „{shown}“. Zkuste to znovu."); }
            catch (PathRefusedException error) { Obstacle(error.Reason switch { "notLocal" => MediaReason.NotLocal, "link" => MediaReason.FileLink, _ => MediaReason.BadName }); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Obstacle(MediaReason.FileNoAccess); }

            void Obstacle(string reason) => obstacles[full] = new(reason, null, root.Id, shown, null, 0);
            static bool Between(string name, string start) => name.StartsWith(start, StringComparison.OrdinalIgnoreCase) && name.EndsWith(Unfinished, StringComparison.OrdinalIgnoreCase);
        }

        static void RequireUnique(MediaNames names, (string Tree, string Path) place, bool folder)
        {
            if (names.Add(place.Tree, place.Path, folder) is { } other)
                throw new MigrationException("nameCollision", $"Dva názvy ve složce médií se liší jen velikostí písmen nebo zápisem diakritiky: „{other}“ a „{place.Path}“. Na jiném disku by splynuly. Jeden z nich přejmenujte a zálohu spusťte znovu.");
        }
    }

    /// <summary>The obstacles of the folders with the number of links that each of them covers, and then every link that nothing covers.</summary>
    private List<MediaException> Missing(Dictionary<string, MediaException> obstacles)
    {
        var rootById = Roots.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var present = new HashSet<string>(Files.Select(f => At(rootById[f.Root].Folder, f.Path)), StringComparer.OrdinalIgnoreCase);
        var missing = new List<MediaException>();
        foreach (var catalog in Catalogs)
        {
            if (catalog.Folder == null) { if (catalog.Links.Count > 0) missing.Add(new(MediaReason.NoMediaFolder, catalog.Id, null, null, null, catalog.Links.Count)); continue; }
            string folder = Full(catalog.Folder);
            foreach (var link in catalog.Links)
            {
                if (link.Path == null) { missing.Add(new(MediaReason.OutsideScope, catalog.Id, null, null, link.Link, 1)); continue; }
                string full = At(folder, link.Path);
                if (present.Contains(full)) continue;
                string? known = full;
                while (known != null && !obstacles.ContainsKey(known)) known = Path.GetDirectoryName(known);
                if (known != null) obstacles[known] = obstacles[known] with { Links = obstacles[known].Links + 1 };
                else missing.Add(new(MediaReason.Missing, catalog.Id, RootOf(catalog), link.Path, link.Link, 1));
            }
        }
        return [.. obstacles.OrderBy(o => o.Key, StringComparer.OrdinalIgnoreCase).Select(o => o.Value), .. missing];
    }

    internal string? RootOf(SourceCatalog catalog) => catalog.Folder == null ? null : Roots.First(r => r.Folder.Equals(Full(catalog.Folder), StringComparison.OrdinalIgnoreCase)).Id;

    /// <summary>The distinct folders, the outer ones before those inside them. What cannot be decided stops the backup.</summary>
    private static IReadOnlyList<SourceRoot> RootsOf(IReadOnlyList<SourceCatalog> catalogs, IReadOnlyList<ApartFolder> apart)
    {
        var known = new List<(string Folder, string? Problem, (uint, ulong)? Identity)>();
        foreach (string folder in catalogs.Where(c => c.Folder != null).Select(c => Full(c.Folder!)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f.Length).ThenBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            switch (LocalSettings.Check(folder))
            {
                case MediaFolderState.Refused: throw new MigrationException("rootRefused", "Složka médií vede přes odkaz nebo neleží na pevném disku tohoto počítače, takže není jisté, co by se zálohovalo. Nastavte ji znovu.");
                case MediaFolderState.Missing: known.Add((folder, MediaReason.RootMissing, null)); break;
                case MediaFolderState.Available:
                    try { known.Add((folder, null, FileHandle.FolderIdentity(folder))); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { known.Add((folder, MediaReason.RootNoAccess, null)); }
                    break;
                default: known.Add((folder, MediaReason.RootNoAccess, null)); break;
            }
            foreach (var other in apart) if (other.Both ? MediaPlace.Overlap(folder, other.Folder) : MediaPlace.Holds(folder, other.Folder)) throw Overlap(other.Name);
        }
        if (known.Where(k => k.Identity != null).GroupBy(k => k.Identity).Any(g => g.Count() > 1))
            throw new MigrationException("rootsUnclear", "Dva katalogy mají stejnou složku médií pod různými cestami. Nastavte u obou stejnou cestu.");
        var result = new List<SourceRoot>();
        foreach (var (folder, problem, _) in known)
        {
            var parent = result.Where(r => MediaPlace.Holds(r.Folder, folder)).MaxBy(r => r.Folder.Length);
            string below = parent == null ? "" : folder[(parent.Folder.TrimEnd('\\').Length + 1)..].Replace('\\', '/');
            if (parent != null && !MediaSnapshot.IsPath(below)) throw new MigrationException("rootsUnclear", "Složka médií leží uvnitř jiné pod názvem, který nejde bezpečně obnovit. Přejmenujte ji.");
            result.Add(new($"r{result.Count + 1}", folder, parent?.Id, below, problem));
        }
        return result;
    }

    private static MigrationException Overlap(string name) => new("overlap", $"Složka médií se překrývá s jiným místem: {name}. Musí být oddělené, jinak by se zálohovaly vlastní zálohy nebo data programu.");
    internal static string Full(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
    internal static string At(string folder, string path) => Path.Join(folder, path.Replace('/', '\\'));
    private static string Some(List<string> names) => string.Join(", ", names.Take(3).Select(n => $"„{n}“")) + (names.Count > 3 ? $" a další, celkem {names.Count}" : "");
    // A name can hold half of a character; a report must stay a valid text.
    private static string Display(string text) => string.Concat(text.EnumerateRunes().Select(r => r.ToString()));

    private string Sign()
    {
        var text = new StringBuilder("media sources 1\n");
        foreach (var c in Catalogs) text.Append(CultureInfo.InvariantCulture, $"catalog\t{c.Id}\t{c.Name}\t{(c.Folder == null ? "" : Full(c.Folder).ToUpperInvariant())}\t{c.Links.Count}\t{c.WithoutPath}\n");
        foreach (var r in Roots) text.Append(CultureInfo.InvariantCulture, $"root\t{r.Id}\t{r.Folder.ToUpperInvariant()}\t{r.Parent}\t{r.Below}\t{r.Problem}\n");
        foreach (var f in Files) text.Append(CultureInfo.InvariantCulture, $"file\t{f.Root}\t{f.Path}\t{f.Facts.Volume}\t{f.Facts.File}\t{f.Facts.Length}\t{f.Facts.Modified}\t{f.Facts.Changed}\n");
        foreach (var e in Exceptions) text.Append(CultureInfo.InvariantCulture, $"exception\t{e.Reason}\t{e.Catalog}\t{e.Root}\t{e.Path}\t{e.Link}\t{e.Links}\n");
        return StrictJson.Sha256(Encoding.UTF8.GetBytes(text.ToString()));
    }

    /// <summary>The first thing that is different, for the user.</summary>
    internal string Difference(MediaSources now)
    {
        if (!Roots.SequenceEqual(now.Roots) || !Catalogs.Select(c => c.Folder).SequenceEqual(now.Catalogs.Select(c => c.Folder))) return "změnilo se nastavení nebo dostupnost složky médií";
        var before = Files.ToDictionary(f => (f.Root, f.Path), f => f.Facts);
        foreach (var file in now.Files)
            if (!before.Remove((file.Root, file.Path), out var facts)) return $"přibyl soubor „{file.Path}“";
            else if (facts != file.Facts) return $"změnil se soubor „{file.Path}“";
        return before.Count > 0 ? $"chybí soubor „{before.Keys.First().Path}“" : "objevila se jiná překážka";
    }
}
