using System.Globalization;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>A restore was refused because a rename of images runs or did not finish. Nothing was changed; the text is for the user.</summary>
public sealed class PendingRenameException(string message) : IOException(message);

/// <param name="Catalog">The name from the list of catalogues or from the journal. Null when neither can be read.</param>
/// <param name="Files">How many files the journal still holds. Null when it cannot be read.</param>
public sealed record PendingRename(string JournalName, string? Catalog, string? MediaFolder, int? Files)
{
    /// <summary>The exact journal that was shown to the user. A confirmation belongs to no other.</summary>
    internal string Sha256 { get; init; } = "";
}

/// <summary>How one unfinished rename ended. Obstacle says why the recovery cannot finish it, null when it did.</summary>
/// <param name="OnlyJournalLeft">The files and the catalogue agree, only the journal could not be removed. Setting it aside is refused then; the recovery is to be repeated.</param>
public sealed record RenameResolution(PendingRename Rename, string Message, string? Obstacle, bool OnlyJournalLeft = false);

/// <summary>
/// AR07A-RV-02: what to do with the journals of unfinished renames (R3). A restore of the catalogues replaces them but not the
/// originals, so a journal must not outlive it: it would be applied to a catalogue that it does not belong to. Therefore
/// <list type="number">
/// <item>a restore is refused while any journal is there, see <see cref="RequireNone"/>,</item>
/// <item>the rename is finished by the recovery of R3, see <see cref="Resolve"/>,</item>
/// <item>only when that is not possible, the user may confirm that the journal is set aside, see <see cref="SetAside"/>. It is
/// moved as it is, to a place where no recovery looks for it. The originals and the catalogues stay as they are.</item>
/// </list>
/// </summary>
public static class PendingRenames
{
    internal const string AsideName = "set-aside";

    /// <summary>The folder with the journals that were set aside. It may not exist.</summary>
    public static string AsideFolder(CatalogStore store) => Path.Combine(store.Set.Parent, AsideName);

    internal static void RequireNone(CatalogSet set)
    {
        if (set.Journals() is not [var first, ..]) return;
        string name = NameOf(set, Path.GetFileName(first)) is { } known ? $" v katalogu „{known}“" : "";
        throw new PendingRenameException($"Obnova se nezahájila, data zůstala beze změny. V Archivistu{name} probíhá nebo zůstalo nedokončené přejmenování obrázků. " +
            "Otevřete Archivist, na stránce Nastavení ho vyřešte a potom připravte obnovu znovu.");
    }

    private static string? NameOf(CatalogSet set, string journal)
    {
        try { return set.Read().FirstOrDefault(e => journal == $"c-{e.Id}.{ImageRenameEngine.JournalFileName}")?.Name; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { return null; }
    }

    /// <summary>Every journal that is there now, whatever its state and the state of its catalogue. Touches the disk.</summary>
    public static IReadOnlyList<PendingRename> Find(CatalogStore store)
    {
        var result = new List<PendingRename>();
        string[] journals;
        try { journals = store.Set.Journals(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
        foreach (string path in journals)
            try { result.Add(Look(store.Set, path, File.ReadAllBytes(path))); }
            catch (FileNotFoundException) { } // the rename has just finished
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { result.Add(Look(store.Set, path, null)); }
        return result;
    }

    private static PendingRename Look(CatalogSet set, string path, byte[]? bytes)
    {
        JsonObject? doc = null;
        try { doc = bytes == null ? null : StrictJson.Parse(bytes) as JsonObject; } catch (MigrationException) { }
        string name = Path.GetFileName(path);
        return new(name, NameOf(set, name) ?? StrictJson.Text(doc?["catalogName"]), StrictJson.Text(doc?["mediaFolder"]), ((doc?["entries"] ?? doc?["renamed"]) as JsonArray)?.Count)
        { Sha256 = bytes == null ? "" : StrictJson.Sha256(bytes) };
    }

    /// <summary>Finishes the rename by the recovery of R3. When that is not possible, changes nothing more and says why.</summary>
    public static RenameResolution Resolve(CatalogStore store, PendingRename rename, CancellationToken token = default)
    {
        var (open, media, obstacle) = Reach(store, rename);
        if (obstacle != null) return new(rename, obstacle, obstacle);
        try
        {
            var done = ImageRenameEngine.RecoverPendingJournal(store, open!, media!, token);
            return new(rename, done.Message, done.Resolved ? null : done.Message, done.OnlyJournalLeft);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new(rename, Unreachable(media!), Unreachable(media!)); }
    }

    /// <summary>
    /// Moves the journal away from its catalogue, byte for byte, so that nothing uses it any more. It is the last resort: while
    /// the recovery could finish the rename, this is refused. Nobody renames, backs up or restores meanwhile.
    /// </summary>
    /// <param name="confirmed">What the user saw and confirmed. A journal that changed since then is refused.</param>
    /// <returns>The file with the journal.</returns>
    public static string SetAside(CatalogStore store, PendingRename confirmed, CancellationToken token = default)
    {
        using var held = store.Lease(token);
        string journal = Path.Combine(store.Set.Parent, confirmed.JournalName);
        if (!store.Set.Journals().Contains(journal, StringComparer.OrdinalIgnoreCase)) throw Changed();
        try
        {
            if (confirmed.Sha256.Length == 0 || StrictJson.Sha256(File.ReadAllBytes(journal)) != confirmed.Sha256) throw Changed();
            var (open, media, obstacle) = Reach(store, confirmed);
            if (obstacle == null && Finishes(store, held, open!, media!))
                throw new MigrationException("recoverFirst", "Přejmenování jde bezpečně dokončit, proto se jeho záznam neodloží. Nic se nezměnilo.");
            string folder = AsideFolder(store);
            GuardedReplace.EnsureFolder(folder);
            string target = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}.{confirmed.JournalName}"));
            File.Move(journal, target, overwrite: false);
            return target;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { throw new MigrationException("setAsideFailed", "Záznam o přejmenování se nepodařilo odložit. Zůstal na svém místě a nic se nezměnilo.", error); }

        static MigrationException Changed() => new("journalChanged", "Záznam o přejmenování se mezitím změnil. Nic se nestalo, zkontrolujte ho znovu.");
    }

    private static bool Finishes(CatalogStore store, StoreLease held, OpenCatalog open, string media)
    {
        try { return ImageRenameEngine.Reconcile(store, held, open, media, change: false).Resolved; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    private static (OpenCatalog? Open, string? Media, string? Obstacle) Reach(CatalogStore store, PendingRename rename)
    {
        if (store.Problem is { } problem) return (null, null, problem);
        if (NameOf(store.Set, rename.JournalName) is not { } name) return (null, null, "Katalog, ke kterému přejmenování patří, v tomto profilu není.");
        OpenCatalog open;
        try { open = store.Load(name); }
        catch (MigrationException error) { return (null, null, $"Katalog „{name}“ nejde otevřít. {error.Message}"); }
        if (store.MediaFolder(name) is not { } media)
            return (open, null, "Katalog nemá nastavenou složku médií." + (rename.MediaFolder is { } noted ? $" Přejmenování probíhalo ve složce „{noted}“." : ""));
        return (open, media, null);
    }

    private static string Unreachable(string media) => $"Složka médií „{media}“ teď není dostupná. Připojte ji a zkuste to znovu.";
}
