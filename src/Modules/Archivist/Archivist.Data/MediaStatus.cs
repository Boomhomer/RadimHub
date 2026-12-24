namespace RadimHub.Archivist;

/// <summary>
/// What the settings say about the backups of the media: read from the repository as it is now, never from a memory of a
/// success. The last backups are those of the catalogues of this profile; the repository may hold those of others as well.
/// </summary>
/// <param name="Check">The last complete check of the contents by this profile, null when there was none.</param>
/// <param name="Problem">Why the list of the backups cannot be read although the repository is there.</param>
public sealed record MediaStatus(RepositoryLook Look, IReadOnlyList<SnapshotEntry> Snapshots, MediaSnapshot? LastComplete, MediaSnapshot? LastIncomplete, MediaCheckNote? Check, string? Problem)
{
    /// <summary>Touches the disk or the network, so it does not belong on the UI thread. Writes nothing.</summary>
    public static MediaStatus Read(CatalogStore store, CancellationToken token = default)
    {
        var look = MediaRepository.Look(store.MediaBackup.Folder);
        if (look.State != RepositoryState.Ready) return new(look, [], null, null, null, null);
        try
        {
            using var repository = MediaRepository.Open(look.Folder!);
            var snapshots = repository.Snapshots(token);
            HashSet<string> own;
            try { own = [.. store.Set.Read().Select(e => e.Id)]; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException) { own = []; }
            var mine = snapshots.Select(s => s.Snapshot).OfType<MediaSnapshot>().Where(s => s.Catalogs.Any(c => own.Contains(c.Id))).ToArray();
            return new(look, snapshots, mine.FirstOrDefault(s => s.Complete), mine.FirstOrDefault(s => !s.Complete), store.Local.MediaCheck(repository.Id), null);
        }
        catch (MigrationException error) { return new(look, [], null, null, null, error.Message); }
    }

    /// <summary>Why a folder must not become the repository: it would lie in the data of the application or in the originals, or they in it. Null when nothing speaks against it.</summary>
    public static string? RepositoryProblem(CatalogStore store, string folder)
    {
        string place;
        try { place = MediaPlace.Repository(folder); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MigrationException or ArgumentException) { return null; } // the look at the folder says it better
        if (MediaPlace.Overlap(place, MediaPlace.Profile(store.ModuleDirectory))) return "Úložiště médií nesmí ležet v datech programu. Vyberte jinou složku.";
        return store.Names().Any(name => store.MediaFolder(name) is { } media && MediaPlace.Overlap(place, media)) ? "Úložiště médií se nesmí překrývat se složkou originálů. Vyberte jinou složku, nejlépe na jiném disku." : null;
    }

    /// <summary>
    /// Looks for the archive of Backup V2 that belongs to a snapshot at the places where it was seen. What is found there is
    /// verified by its BackupId and fingerprint, so another archive of the same name is never taken for it. Null when it is not there.
    /// </summary>
    public static string? FindArchive(CatalogStore store, MediaSnapshot snapshot, CancellationToken token = default) =>
        FindArchive(store, snapshot, null, token);

    /// <summary>
    /// HER-13-02: looks for the paired Backup V2 archive in remembered locations and then via the Shell's Backup V2 bridge
    /// (managed automatic backups and manual V2 archives), verifying BackupId and Fingerprint.
    /// </summary>
    public static string? FindArchive(CatalogStore store, MediaSnapshot snapshot, ICatalogBackupBridge? bridge, CancellationToken token = default)
    {
        foreach (string? place in (string?[])[store.Local.MediaArchive(snapshot.CatalogBackup.BackupId), snapshot.CatalogBackup.HintPath])
        {
            // The path in a manifest may come from another computer; only a place on a drive of this one is looked at.
            if (place is not { Length: > 2 } || place[1] != ':' || !Path.IsPathFullyQualified(place) || !File.Exists(place)) continue;
            try { if (snapshot.CatalogBackup.Matches(MediaBackup.ReadArchive(place, token))) return place; }
            catch (MigrationException) { }
        }
        if (bridge != null)
        {
            try
            {
                var found = bridge.FindArchiveByIdAsync(snapshot.CatalogBackup.BackupId, snapshot.CatalogBackup.Fingerprint, token).GetAwaiter().GetResult();
                if (found != null && File.Exists(found.ArchivePath) && snapshot.CatalogBackup.Matches(MediaBackup.ReadArchive(found.ArchivePath, token)))
                {
                    store.Local.SetMediaArchive(snapshot.CatalogBackup.BackupId, found.ArchivePath);
                    return found.ArchivePath;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { }
        }
        return null;
    }

    /// <summary>An archive that the user found. It is remembered only when it really belongs to the snapshot.</summary>
    public static void RememberArchive(CatalogStore store, MediaSnapshot snapshot, string path, CancellationToken token = default)
    {
        if (!snapshot.CatalogBackup.Matches(MediaBackup.ReadArchive(path, token))) throw new MigrationException("notPaired", "Vybraná katalogová záloha k těmto obrázkům nepatří. Vyberte tu, se kterou záloha médií vznikla.");
        store.Local.SetMediaArchive(snapshot.CatalogBackup.BackupId, path);
    }
}
