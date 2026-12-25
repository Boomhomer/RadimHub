namespace RadimHub.Archivist;

/// <summary>A verified Backup V2 archive managed by the Shell that contains Heritage catalogues.</summary>
public sealed record CatalogBackupMatch(
    Guid BackupId,
    string ArchivePath,
    DateTimeOffset CreatedUtc,
    string Fingerprint,
    bool IsManaged,
    bool IsPinned);

/// <summary>
/// HER-13-02: thin bridge between Heritage media backup and the Shell's Backup V2 services.
/// Shell owns catalog backup, restore, scheduling, and retention; Heritage owns original media backup and restore.
/// </summary>
public interface ICatalogBackupBridge
{
    /// <summary>Finds the newest verified Shell Backup V2 archive whose Heritage catalogue fingerprint matches <paramref name="fingerprint"/>.</summary>
    Task<CatalogBackupMatch?> FindMatchingArchiveAsync(string fingerprint, CancellationToken token = default);

    /// <summary>Creates a fresh verified Backup V2 archive of Heritage catalogues in Shell's own backup store.</summary>
    Task<CatalogBackupMatch> CreateCatalogArchiveAsync(CancellationToken token = default);

    /// <summary>Protects a paired Shell managed archive from automatic retention (pins it in ManagedIndex). Manual archives are already protected.</summary>
    Task<bool> ProtectArchiveAsync(Guid backupId, CancellationToken token = default);

    /// <summary>Locates a paired Shell Backup V2 archive by BackupId and Fingerprint across Shell's managed and manual stores (legacy v1 R4).</summary>
    Task<CatalogBackupMatch?> FindArchiveByIdAsync(Guid backupId, string fingerprint, CancellationToken token = default);

    /// <summary>
    /// HER-142-01: strictly read-only lookup of the newest verified Shell Backup V2 archive containing Heritage catalogues
    /// across managed and manual stores, for backup age-mismatch diagnostics only. Never creates or modifies any archive.
    /// </summary>
    Task<CatalogBackupMatch?> FindLatestArchiveAsync(CancellationToken token = default) => Task.FromResult<CatalogBackupMatch?>(null);
}
