using System.Globalization;
using System.Text;
using RadimHub.Backup;

namespace RadimHub.Archivist;

/// <param name="Id">The name of the file inside the component of Backup V2.</param>
/// <param name="Path">The name of the file in the folder of the catalogues.</param>
public sealed record SnapshotFile(string Id, string Path, long Length, string Sha256);

/// <summary>
/// AR-07A, contract for the pairing with the media (AR-07B): the identity of one saved state of all catalogues. The
/// fingerprint is the SHA-256 of a UTF-8 text with LF line ends and no byte order mark:
/// <code>
/// radimnexus.archivist.snapshot/1
/// payload 1
/// {id} {path} {length} {sha256}     one line per file, ascending by the ordinal order of the id
/// </code>
/// IDs, paths and digests hold only ASCII letters, digits, hyphens and dots, so the text is unambiguous. The digests are of
/// the exact bytes; no JSON is rewritten or compared by meaning, so data that differ in anything have another fingerprint.
/// </summary>
public sealed class CatalogSnapshot
{
    public const int ContractVersion = 1;
    public const string Contract = "radimnexus.archivist.snapshot/1";

    internal CatalogSnapshot(int payloadVersion, IEnumerable<SnapshotFile> files)
    {
        PayloadVersion = payloadVersion;
        Files = [.. files.OrderBy(f => f.Id, StringComparer.Ordinal)];
        CatalogIds = [.. Files.Select(f => CatalogSet.Member(f.Path)?.Id).OfType<string>().Distinct(StringComparer.Ordinal)];
        var text = new StringBuilder(Contract).Append('\n').Append(CultureInfo.InvariantCulture, $"payload {payloadVersion}\n");
        foreach (var file in Files) text.Append(CultureInfo.InvariantCulture, $"{file.Id} {file.Path} {file.Length} {file.Sha256}\n");
        Fingerprint = StrictJson.Sha256(Encoding.UTF8.GetBytes(text.ToString()));
    }

    public int PayloadVersion { get; }
    public IReadOnlyList<SnapshotFile> Files { get; }
    /// <summary>The permanent IDs of the catalogues, see <see cref="OpenCatalog.Id"/>.</summary>
    public IReadOnlyList<string> CatalogIds { get; }
    public string Fingerprint { get; }

    /// <summary>The state that is saved on the disk now, under the same protection and checks as a backup takes it.</summary>
    /// <exception cref="InvalidDataException">No consistent state can be taken now; the text says why.</exception>
    public static CatalogSnapshot OfStore(string moduleDirectory, CancellationToken token = default)
    {
        using (Hold(moduleDirectory, out var snapshot, token)) return snapshot;
    }

    /// <summary>The same state, held against every change until the result is disposed.</summary>
    internal static IDisposable Hold(string moduleDirectory, out CatalogSnapshot snapshot, CancellationToken token = default)
    {
        var capture = ArchivistTransfer.Capture(new(moduleDirectory), token);
        snapshot = new(ArchivistTransfer.PayloadVersion, capture.Files.Select(f => new SnapshotFile(f.Id, ArchivistTransfer.MemberName(f.Id), f.Source.Length, f.Source.ExpectedSha256!)));
        return capture;
    }
}

/// <summary>
/// The state of the catalogues inside one archive of Backup V2. The archive is known by the identity that its manifest
/// carries, never by its file name or place; the fingerprint is made of what the archive holds, not of the live catalogue.
/// </summary>
public sealed record ArchivedCatalogs(Guid BackupId, DateTimeOffset CreatedUtc, string ComponentId, CatalogSnapshot Snapshot)
{
    /// <summary>Verifies the whole archive and reads the identity. Null when it has no component of Archivist.</summary>
    /// <exception cref="InvalidDataException">The archive is damaged, or its part of Archivist is not complete or not known.</exception>
    public static async Task<ArchivedCatalogs?> ReadAsync(string archive, CancellationToken token = default)
    {
        // The adapter is here for its check of the stored payload only; nothing is captured with it.
        var registry = new BackupRegistry([ArchivistTransfer.Backup(Path.GetTempPath())]);
        RadimHub.Backup.V2.VerifiedBackup backup;
        try { backup = await new BackupContentReader(registry).ReadAsync(archive, null, token).ConfigureAwait(false); }
        catch (BackupReadException error) { throw new InvalidDataException("Soubor není platná záloha RadimNexusu nebo je poškozený.", error); }
        if (backup.Components.FirstOrDefault(c => c.Id.Equals(ArchivistTransfer.ComponentId, StringComparison.OrdinalIgnoreCase)) is not { } component) return null;
        if (component.Status != BackupComponentStatus.Supported || backup.Warnings.Any(w => w.ComponentId.Equals(component.Id, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Záloha nemá úplný nebo známý obsah Archivistu.");
        var data = backup.Data.ToDictionary(e => e.Name, StringComparer.Ordinal);
        return new(backup.BackupId, backup.CreatedUtc, ArchivistTransfer.ComponentId, new(component.PayloadVersion,
            component.Files.Select(f => new SnapshotFile(f.Id, ArchivistTransfer.MemberName(f.Id), data[f.Entry].Size, data[f.Entry].Sha256))));
    }
}
