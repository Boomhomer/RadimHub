using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using RadimHub.Restore;
using RadimHub.Storage;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal enum XmlCatalogPublishPoint { BeforePublish, AfterPublish }
internal sealed record XmlCatalogStageEntry(string Name, Guid? Operation);

/// <summary>Creates a detached v15 catalog and publishes only the verified file into an absent destination.</summary>
internal static class XmlCatalogPublication
{
    private static readonly string[] Sidecars = ["-wal", "-shm", "-journal"];
    private const string Prefix = "restore-catalog-";
    private const string Extension = ".db";

    internal static string DetachedPath(string directory, Guid operation) =>
        Path.Combine(directory, $"detached-{operation:N}.db");

    internal static void VerifyDetachment(string database, string directory, Guid operation, RestoreRevision expected)
    {
        if (ReadDetachable(database, expected).Catalog.Identity.Marker!.Operation != operation)
            throw DetachmentMismatch();
        CheckDestination(DetachedPath(directory, operation));
    }

    internal static void VerifyDetached(string directory, Guid operation, RestoreRevision expected)
    {
        string path = DetachedPath(directory, operation);
        LocalStoragePath.Require(path, Sidecars);
        CheckSidecars(path);
        using var guard = XmlFeedExplorerBackup.OpenExisting(path, FileShare.Read) ?? throw DetachmentMismatch();
        _ = new RestoreGate(directory);
        try
        {
            if (RequireDetachable(path, expected).Identity.Marker!.Operation != operation)
                throw DetachmentMismatch();
        }
        catch (InvalidDataException error) when (error.InnerException is InvalidDataException or SqliteException { SqliteErrorCode: 11 or 26 })
        {
            throw DetachmentMismatch();
        }
        CheckSidecars(path);
    }

    internal static void Detach(string database, string directory, RestoreRevision expected, Action<XmlFileRollbackPoint>? checkpoint)
    {
        var (identity, verified) = ReadDetachable(database, expected);
        Guid operation = verified.Identity.Marker!.Operation!.Value;

        // The module staging and library share a fixed local volume. The native rename also refuses cross-volume moves.
        _ = new RestoreGate(directory);
        string destination = DetachedPath(directory, operation);
        checkpoint?.Invoke(XmlFileRollbackPoint.BeforeCatalogOpen);
        using (var file = WorkJournal.Open(database, mutable: true, exclusive: true) ?? throw DetachmentMismatch())
        {
            if (WorkJournal.Identity(file) != identity || file.Length != verified.Bytes ||
                Convert.ToHexString(SHA256.HashData(file)) != verified.Sha256)
                throw DetachmentMismatch();
            checkpoint?.Invoke(XmlFileRollbackPoint.BeforeCatalogMove);
            try { TransientFileSystem.Run(() => WorkJournal.MoveNew(file, destination), CheckLocations); }
            catch (IOException) when (Exists(destination)) { throw DetachmentMismatch(); }
        }
        checkpoint?.Invoke(XmlFileRollbackPoint.AfterCatalogMove);

        void CheckLocations()
        {
            LocalStoragePath.Require(database, Sidecars);
            CheckSidecars(database);
            CheckDestination(destination);
        }
    }

    private static (string FileIdentity, CatalogCopyResult Catalog) ReadDetachable(string database, RestoreRevision expected)
    {
        if (Sidecars.Any(suffix => Exists(database + suffix)))
        {
            // A live SQLite reader can still be releasing WAL handles. Distinguish sharing failure
            // from orphaned sidecars, which are evidence and must stay in place.
            using var closed = WorkJournal.Open(database, mutable: true, exclusive: true) ?? throw DetachmentMismatch();
            CheckSidecars(database);
        }
        using var guard = XmlFeedExplorerBackup.OpenExisting(database, FileShare.Read) ?? throw DetachmentMismatch();
        return (WorkJournal.Identity(guard), RequireDetachable(database, expected));
    } // Close all verification and SQLite handles before opening the rename handle.

    private static void CheckDestination(string path)
    {
        LocalStoragePath.Require(path, Sidecars);
        if (Exists(path)) throw DetachmentMismatch();
        CheckSidecars(path);
    }

    private static CatalogCopyResult RequireDetachable(string database, RestoreRevision expected)
    {
        try
        {
            var verified = CatalogCopy.InspectForDetachment(database);
            if (new RestoreRevision(true, XmlRestoreRevisions.Catalog(verified.Identity)) != expected ||
                verified.Identity.Marker is not { Sequence: 2, Operation: not null })
                throw DetachmentMismatch();
            return verified;
        }
        catch (InvalidDataException error) when (error.InnerException is InvalidDataException { Message: "CatalogDetachmentOperationalData" })
        {
            throw new RestoreEvidenceMismatchException("XmlRestoreCatalogOperationalData");
        }
    }

    private static void CheckSidecars(string path)
    {
        if (Sidecars.Any(suffix => Exists(path + suffix)))
            throw new RestoreEvidenceMismatchException("XmlRestoreCatalogDetachmentSidecar");
    }

    private static RestoreEvidenceMismatchException DetachmentMismatch() => new("XmlRestoreCatalogDetachmentMismatch");

    internal static RestoreRevision Run(string database, string staging, ReadOnlyMemory<byte> bytes, Guid operation,
        RestoreRevision? expected, CancellationToken token, Action<XmlCatalogPublishPoint>? checkpoint = null)
    {
        if (operation == Guid.Empty) throw new ArgumentException("CatalogOperation", nameof(operation));
        token.ThrowIfCancellationRequested();
        var candidate = XmlRestorePlanDocument.ReadCatalog(bytes);
        RequireAbsent(database);
        var missing = RestoreRevision.Missing;
        if (candidate.Projection.Candidate is null)
        {
            XmlRestoreFinal.VerifyCatalogWrite(XmlCatalogApplication.Missing, candidate);
            if (expected is not null && expected != missing) throw new InvalidDataException("XmlRestoreExpectedRevisionMismatch");
            return missing;
        }

        // The trial and detached file start from the same schema and marker. The trial is an in-memory SQLite rollback.
        if (expected is null) return XmlCatalogApplication.Write(null, candidate, missing, operation, null, token);
        if (!expected.Exists) throw new InvalidDataException("XmlRestoreExpectedRevisionMismatch");
        Directory.CreateDirectory(Path.GetDirectoryName(database)!);
        string stage = Path.Combine(staging, $"{Prefix}{operation:N}{Extension}");
        RequireAbsent(stage);
        Directory.CreateDirectory(staging);
        RequireAbsent(stage);
        using (RestoreGate.CreatePrivateFile(stage)) { }

        // Keep interrupted preparations with the operation ID used by the coordinator's journal. D4.6 can correlate them.
        var result = XmlCatalogApplication.Write(stage, candidate, missing, operation, expected, token);
        using (var flush = new FileStream(stage, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) flush.Flush(flushToDisk: true);
        var verified = CatalogCopy.InspectPublication(stage);
        if (new RestoreRevision(true, XmlRestoreRevisions.Catalog(verified.Identity)) != expected)
            throw new InvalidDataException("XmlRestoreExpectedRevisionMismatch");

        using (var file = WorkJournal.Open(stage, mutable: true) ?? throw new IOException("XmlRestoreCatalogStageMissing"))
        {
            if (file.Length != verified.Bytes || Convert.ToHexString(SHA256.HashData(file)) != verified.Sha256)
                throw new InvalidDataException("XmlRestoreCatalogStageChanged");
            bool first = true;
            TransientFileSystem.Run(() =>
            {
                if (first)
                {
                    first = false;
                    checkpoint?.Invoke(XmlCatalogPublishPoint.BeforePublish);
                }
                token.ThrowIfCancellationRequested();
                WorkJournal.MoveNew(file, database);
            }, () =>
            {
                token.ThrowIfCancellationRequested();
                RequireAbsent(database);
                RequireNoSidecars(stage);
            });
        }
        checkpoint?.Invoke(XmlCatalogPublishPoint.AfterPublish);
        return result;
    }

    /// <summary>Read-only inventory. A name associates an artifact with a journal but grants no cleanup authority.</summary>
    internal static IReadOnlyList<XmlCatalogStageEntry> Inventory(string staging)
    {
        LocalStoragePath.Require(staging);
        if (!Directory.Exists(staging)) return [];
        var entries = new List<XmlCatalogStageEntry>();
        foreach (string path in Directory.EnumerateFileSystemEntries(staging).Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(path);
            var attributes = File.GetAttributes(path);
            string main = name;
            foreach (string suffix in Sidecars)
                if (main.EndsWith(suffix, StringComparison.Ordinal)) main = main[..^suffix.Length];
            Guid? operation = (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Offline)) == 0 &&
                main.Length == Prefix.Length + 32 + Extension.Length && main.StartsWith(Prefix, StringComparison.Ordinal) &&
                main.EndsWith(Extension, StringComparison.Ordinal) && Guid.TryParseExact(main.AsSpan(Prefix.Length, 32), "N", out var id) &&
                id != Guid.Empty ? id : null;
            entries.Add(new(name, operation));
        }
        return entries;
    }

    private static void RequireAbsent(string path)
    {
        LocalStoragePath.Require(path, Sidecars);
        if (Exists(path)) throw new RestorePlanChangedException();
        RequireNoSidecars(path);
    }

    private static void RequireNoSidecars(string path)
    {
        if (Sidecars.Any(suffix => Exists(path + suffix))) throw new IOException("XmlRestoreCatalogSidecar");
    }

    private static bool Exists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }
}
