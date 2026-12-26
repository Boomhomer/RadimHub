namespace RadimHub.Mastermind;

/// <summary>Správa map v knihovně. Dialog knihovny jen volá tyto operace.</summary>
internal sealed partial class Workspace
{
    internal Library CurrentLibrary => library;
    internal ManagedMaps Store => managed;

    /// <summary>Otevřené mapy podle ID položky, aby hledání vidělo i neuložené změny.</summary>
    internal Dictionary<string, Map> OpenDocuments()
    {
        CommitInspectorContent();
        var open = new Dictionary<string, Map>(StringComparer.Ordinal);
        foreach (var session in sessions)
            if (EntryOf(session) is { } entry) open[entry.Id] = session.Document;
        return open;
    }

    /// <summary>Provede změnu souborů i katalogu pod jedním zápisovým zámkem.</summary>
    private bool UpdateStore(Func<Library> change, bool notify = true)
    {
        try
        {
            using var writes = enterWriter?.Invoke();
            library = change();
            RefreshSidebarGroups();
            UpdateStatus();
            return true;
        }
        catch (Exception e) when (MapFile.Expected(e))
        {
            notice = "Knihovnu nelze uložit";
            UpdateStatus();
            if (notify) Warn($"Knihovnu nelze uložit.\n{e.Message}");
            return false;
        }
    }

    internal bool ChangeLibrary(Func<Library, Library> change, bool notify = true) => UpdateStore(() =>
    {
        var next = change(managed.ReadLibrary());
        managed.WriteLibrary(next);
        return next.Upgraded();
    }, notify);

    /// <summary>Vytvoří spravovaný soubor a zapíše ho do katalogu. Když se katalog nezapíše, nový soubor zase odstraní.</summary>
    private string? AddManaged(Func<string> create, Func<Library, LibraryEntry, LibraryEntry> describe)
    {
        string? id = null;
        bool done = UpdateStore(() =>
        {
            var current = managed.ReadLibrary();
            string name = create();
            try
            {
                var next = current.Remember(name);
                var entry = next.At(name)!;
                next = next.Edit(entry.Id, e => describe(current, e));
                managed.WriteLibrary(next);
                id = entry.Id;
                return next.Upgraded();
            }
            catch
            {
                File.Delete(managed.Resolve(name));
                throw;
            }
        });
        return done ? id : null;
    }

    private string PathOf(LibraryEntry entry) => managed.Resolve(entry.Path);

    /// <summary>Otevřenou mapu nejdřív zavře. Vrací false, když ji uživatel nechal otevřenou.</summary>
    private bool Release(LibraryEntry entry) => FindSession(PathOf(entry)) is not { } open || CloseSession(open);

    internal bool RenameEntry(string id, string title) => ChangeLibrary(l => l.Rename(id, title));

    internal bool ArchiveEntry(string id) =>
        library.ById(id) is { } entry && Release(entry) && ChangeLibrary(l => l.Archive(id));

    internal bool TrashEntry(string id) =>
        library.ById(id) is { } entry && Release(entry) && ChangeLibrary(l => l.Trash(id));

    internal bool RestoreEntry(string id) => ChangeLibrary(l => l.Restore(id));

    internal bool DeleteEntry(string id)
    {
        if (library.ById(id) is not { State: EntryState.Trashed } entry || !Release(entry)) return false;
        if (Ask($"Trvale smazat mapu „{entry.Name}“?\n\nSoubor {entry.Path} zmizí z disku a nepůjde vrátit. Koš není záloha.",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
        return UpdateStore(() => managed.DeleteTrashed(id));
    }

    /// <summary>Odebere odkaz na soubor mimo spravovanou složku. Souboru se nedotkne.</summary>
    internal bool RemoveLink(string id)
    {
        if (library.ById(id) is not { Managed: false } entry) return false;
        if (Ask($"Odebrat „{entry.Name}“ z knihovny?\n\nSoubor zůstane na místě:\n{entry.Path}", MessageBoxButtons.YesNo) != DialogResult.Yes)
            return false;
        return ChangeLibrary(l => l.Without(id));
    }

    /// <summary>Nezávislá kopie s novými identitami. Z otevřené mapy vezme i neuložené změny.</summary>
    internal string? DuplicateEntry(string id)
    {
        if (library.ById(id) is not { } entry) return null;
        CommitInspectorContent();
        try
        {
            var source = FindSession(PathOf(entry))?.Document ?? MapFile.Read(PathOf(entry), out _).Map;
            return AddManaged(() => managed.Create(name => MapTemplates.Duplicate(source, name), entry.Name + " kopie"),
                (l, e) => e with { Title = l.FreeTitle(Shorten(entry.Name, " – kopie")), GroupId = entry.GroupId, Group = entry.Group, Tags = entry.Tags });
        }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); return null; }
    }

    private static string Shorten(string name, string suffix) =>
        name[..Math.Min(name.Length, Library.MaxTitle - suffix.Length)].TrimEnd() + suffix;

    /// <summary>Uloží kopii souboru do spravované složky. Zdroj zůstane beze změny.</summary>
    internal string? AddCopy(string path)
    {
        if (managed.Contains(path)) return AddLink(path);
        string title = Path.GetFileNameWithoutExtension(path).Trim();
        if (title.Length > Library.MaxTitle) title = title[..Library.MaxTitle].TrimEnd();
        var original = library.At(path);
        return AddManaged(() => managed.Import(path, title), (l, e) => e with
        {
            Title = l.FreeTitle(original?.Name ?? title), GroupId = original?.GroupId, Group = original?.Group ?? "", Tags = original?.Tags ?? []
        });
    }

    /// <summary>Přidá odkaz na soubor tam, kde leží. Mapa mimo spravovanou složku není v Backup V2.</summary>
    internal string? AddLink(string path)
    {
        try
        {
            if (RecoveryFiles.Is(directory, path)) throw new InvalidDataException("Zotavovací kopii nelze přidat do knihovny.");
            path = Path.GetFullPath(path);
            _ = MapFile.Read(path, out _);
            string reference = managed.Reference(path);
            return ChangeLibrary(l => l.Remember(reference)) ? library.At(reference)?.Id : null;
        }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); return null; }
    }

    /// <summary>Otevře mapu z knihovny a přejde na nález. Mapu z koše nejdřív nabídne obnovit.</summary>
    internal bool OpenEntry(string id, Guid? sheet = null, Guid? node = null)
    {
        if (library.ById(id) is not { } entry) return false;
        if (!OpenMap(PathOf(entry))) return false;
        if (node is Guid topic)
        {
            var target = Document.Sheets.FirstOrDefault(s => s.Nodes.Any(n => n.Id == topic));
            if (target != null) FocusTargetNode(target.SheetId, topic);
            else Warn("Mapa se od hledání změnila a téma v ní už není.");
        }
        else if (sheet is Guid page)
        {
            if (Document.Sheets.Any(s => s.SheetId == page)) NavigateSheet(page);
            else Warn("Mapa se od hledání změnila a list v ní už není.");
        }
        return true;
    }

    /// <summary>Mapa z koše se otevře jen po obnovení, jinak by se ukládalo do souboru určeného ke smazání.</summary>
    private bool LeavesTrash(string path)
    {
        if (library.At(managed.Reference(path)) is not { State: EntryState.Trashed } entry) return true;
        return Ask($"Mapa „{entry.Name}“ je v koši. Obnovit ji a otevřít?", MessageBoxButtons.YesNo) == DialogResult.Yes
            && RestoreEntry(entry.Id);
    }
}
