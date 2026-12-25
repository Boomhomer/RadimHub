using System.Runtime.Versioning;
using RadimHub.Archivist;
using RadimHub.Backup;
using RadimHub.Modules.Archivist;

namespace RadimHub.Shell.BackupV2;

/// <summary>
/// HER-13-02: exposes the Shell's Backup V2 stores (managed automatic backups and manual V2 archives) to Heritage
/// through <see cref="ICatalogBackupBridge"/> so Heritage never needs its own catalog backup engine or manual file picking,
/// while paired managed archives are pinned against automatic retention.
/// </summary>
internal sealed partial class V2Live : ICatalogBackupBridge
{
    public async Task<CatalogBackupMatch?> FindMatchingArchiveAsync(string fingerprint, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(fingerprint)) return null;
        Check();

        // 1. Check managed automatic backups first (newest first).
        if (Directory.Exists(Managed))
        {
            try
            {
                var state = new AutomaticBackups(Engine, Managed).InspectManaged(Profile);
                foreach (var item in state.Backups
                    .Where(b => b.Complete && b.Format == 2 && b.Payloads.Any(p => p.Id.Equals(ArchivistModule.Id, StringComparison.OrdinalIgnoreCase)))
                    .OrderByDescending(b => b.PublishedUtc ?? DateTimeOffset.MinValue))
                {
                    token.ThrowIfCancellationRequested();
                    string path = Path.Combine(Managed, item.Name);
                    if (!File.Exists(path)) continue;
                    try
                    {
                        var archived = await ArchivedCatalogs.ReadAsync(path, token).ConfigureAwait(false);
                        if (archived != null && string.Equals(archived.Snapshot.Fingerprint, fingerprint, StringComparison.Ordinal))
                            return new(archived.BackupId, path, archived.CreatedUtc, archived.Snapshot.Fingerprint, IsManaged: true, IsPinned: item.Pinned);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception) { }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { }
        }

        // 2. Check manual/published V2 archives in Shell's Backups\V2\archives (newest first).
        foreach (string path in Published.Reverse())
        {
            token.ThrowIfCancellationRequested();
            if (!File.Exists(path)) continue;
            try
            {
                var archived = await ArchivedCatalogs.ReadAsync(path, token).ConfigureAwait(false);
                if (archived != null && string.Equals(archived.Snapshot.Fingerprint, fingerprint, StringComparison.Ordinal))
                    return new(archived.BackupId, path, archived.CreatedUtc, archived.Snapshot.Fingerprint, IsManaged: false, IsPinned: true);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { }
        }

        return null;
    }

    public async Task<CatalogBackupMatch> CreateCatalogArchiveAsync(CancellationToken token = default)
    {
        string path = await ArchiveCatalogsAsync(Archives, token).ConfigureAwait(false);
        var archived = await ArchivedCatalogs.ReadAsync(path, token).ConfigureAwait(false)
            ?? throw new InvalidDataException("Vytvořená katalogová záloha neobsahuje katalogy Heritage.");
        return new(archived.BackupId, path, archived.CreatedUtc, archived.Snapshot.Fingerprint, IsManaged: false, IsPinned: true);
    }

    public Task<bool> ProtectArchiveAsync(Guid backupId, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (backupId == Guid.Empty || !Directory.Exists(Managed)) return Task.FromResult(true);
        var owner = new AutomaticBackups(Engine, Managed);
        var state = owner.InspectManaged(Profile);
        var item = state.Backups.FirstOrDefault(b => b.Id == backupId);
        if (item == null) return Task.FromResult(true); // manual archive in Archives is already outside automatic retention
        if (item.Pinned) return Task.FromResult(true);
        owner.PinManaged(Profile, state.Revision, backupId, pinned: true);
        return Task.FromResult(true);
    }

    public async Task<CatalogBackupMatch?> FindArchiveByIdAsync(Guid backupId, string fingerprint, CancellationToken token = default)
    {
        if (backupId == Guid.Empty) return null;

        // 1. Check managed automatic backups.
        if (Directory.Exists(Managed))
        {
            try
            {
                var state = new AutomaticBackups(Engine, Managed).InspectManaged(Profile);
                var item = state.Backups.FirstOrDefault(b => b.Id == backupId);
                if (item != null)
                {
                    string path = Path.Combine(Managed, item.Name);
                    if (File.Exists(path))
                    {
                        var archived = await ArchivedCatalogs.ReadAsync(path, token).ConfigureAwait(false);
                        if (archived != null && archived.BackupId == backupId &&
                            (string.IsNullOrEmpty(fingerprint) || string.Equals(archived.Snapshot.Fingerprint, fingerprint, StringComparison.Ordinal)))
                            return new(archived.BackupId, path, archived.CreatedUtc, archived.Snapshot.Fingerprint, IsManaged: true, IsPinned: item.Pinned);
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { }
        }

        // 2. Check manual/published V2 archives.
        foreach (string path in Published.Reverse())
        {
            token.ThrowIfCancellationRequested();
            if (!File.Exists(path)) continue;
            try
            {
                var archived = await ArchivedCatalogs.ReadAsync(path, token).ConfigureAwait(false);
                if (archived != null && archived.BackupId == backupId &&
                    (string.IsNullOrEmpty(fingerprint) || string.Equals(archived.Snapshot.Fingerprint, fingerprint, StringComparison.Ordinal)))
                    return new(archived.BackupId, path, archived.CreatedUtc, archived.Snapshot.Fingerprint, IsManaged: false, IsPinned: true);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { }
        }

        return null;
    }

    public async Task<CatalogBackupMatch?> FindLatestArchiveAsync(CancellationToken token = default)
    {
        CatalogBackupMatch? best = null;

        // 1. Inspect managed automatic backups (newest first, read-only).
        if (Directory.Exists(Managed))
        {
            try
            {
                var state = new AutomaticBackups(Engine, Managed).InspectManaged(Profile);
                foreach (var item in state.Backups
                    .Where(b => b.Complete && b.Format == 2 && b.Payloads.Any(p => p.Id.Equals(ArchivistModule.Id, StringComparison.OrdinalIgnoreCase)))
                    .OrderByDescending(b => b.PublishedUtc ?? DateTimeOffset.MinValue))
                {
                    token.ThrowIfCancellationRequested();
                    string path = Path.Combine(Managed, item.Name);
                    if (!File.Exists(path)) continue;
                    try
                    {
                        var archived = await ArchivedCatalogs.ReadAsync(path, token).ConfigureAwait(false);
                        if (archived != null && (best == null || archived.CreatedUtc > best.CreatedUtc))
                            best = new(archived.BackupId, path, archived.CreatedUtc, archived.Snapshot.Fingerprint, IsManaged: true, IsPinned: item.Pinned);
                        if (best != null) break; // sorted newest first
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception) { }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { }
        }

        // 2. Inspect manual/published V2 archives (newest first, read-only).
        foreach (string path in Published.Reverse())
        {
            token.ThrowIfCancellationRequested();
            if (!File.Exists(path)) continue;
            try
            {
                var archived = await ArchivedCatalogs.ReadAsync(path, token).ConfigureAwait(false);
                if (archived != null && (best == null || archived.CreatedUtc > best.CreatedUtc))
                    best = new(archived.BackupId, path, archived.CreatedUtc, archived.Snapshot.Fingerprint, IsManaged: false, IsPinned: true);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { }
        }

        return best;
    }
}
