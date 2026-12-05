using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using RadimHub.Backup;
using RadimHub.Restore;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>One local review of the exact portable snapshot. Display these values only to the reviewer.</summary>
public sealed class XmlBackupReview
{
    internal XmlBackupReview(string fingerprint, IReadOnlyList<XmlBackupReviewText> text)
    { Fingerprint = fingerprint; Text = text; }

    public string Fingerprint { get; }
    public IReadOnlyList<XmlBackupReviewText> Text { get; }
}

public sealed class XmlBackupReviewText
{
    internal XmlBackupReviewText(string field, string value) { Field = field; Value = value; }
    public string Field { get; }
    public string Value { get; }
}

/// <summary>Read-only portable export of the saved XML Feed Explorer configuration.</summary>
public static class XmlFeedExplorerBackup
{
    private static readonly JsonSerializerOptions StoredJson = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = BackupLimits.JsonDepth
    };

    public static BackupAdapter Create(string directory, string? reviewedFingerprint = null) =>
        Create(directory, () => reviewedFingerprint);

    /// <summary>
    /// The export with a local approval that is read at every capture (SPB-07E.5), so an approval given or revoked later
    /// applies to the next backup. Free text is exported only when the approved fingerprint matches the exact snapshot.
    /// </summary>
    public static BackupAdapter Create(string directory, Func<string?> reviewedFingerprint) =>
        BackupAdapter.Create<JsonObject>(BackupComponentIds.XmlFeedExplorer, 1, token =>
        {
            var snapshot = Prepare(directory, token);
            if (snapshot.Review.Text.Count != 0 &&
                !snapshot.Review.Fingerprint.Equals(reviewedFingerprint(), StringComparison.Ordinal))
                throw new InvalidDataException("XmlBackupReviewRequired");
            return ValueTask.FromResult(JsonNode.Parse(snapshot.Bytes)!.AsObject());
        }, payload => XmlBackupValidation.Read(JsonSerializer.SerializeToElement(payload)));

    public static XmlBackupReview Review(string directory, CancellationToken token = default) => Prepare(directory, token).Review;

    private static (byte[] Bytes, XmlBackupReview Review) Prepare(string directory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            var payload = Capture(directory, token, OpenExisting);
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(payload, XmlBackupContract.Json);
            if (bytes.Length > BackupLimits.PayloadBytes) throw new InvalidDataException("XmlBackupPayloadBudget");
            using var document = JsonDocument.Parse(bytes, new() { MaxDepth = BackupLimits.JsonDepth });
            XmlBackupValidation.Check(payload);
            var text = XmlBackupContract.ReviewText(document.RootElement);
            token.ThrowIfCancellationRequested();
            return (bytes, new(Convert.ToHexString(SHA256.HashData(bytes)), text.AsReadOnly()));
        }
        catch (InvalidDataException error) when (!error.Message.StartsWith("XmlBackup", StringComparison.Ordinal))
        {
            throw new InvalidDataException("XmlBackupInvalidConfiguration");
        }
        catch (Exception error) when (error is JsonException or FormatException or ArgumentException or
            InvalidOperationException or NullReferenceException or KeyNotFoundException or OverflowException or
            Microsoft.Data.Sqlite.SqliteException or RadimHub.XmlProcessing.XmlProcessingException)
        {
            // JSON paths, provider exceptions and domain error details may include local data.
            throw new InvalidDataException("XmlBackupInvalidConfiguration");
        }
        catch (IOException error) when (!error.Message.StartsWith("XmlBackup", StringComparison.Ordinal))
        {
            throw new IOException("XmlBackupStorageUnavailable");
        }
        catch (UnauthorizedAccessException)
        {
            throw new IOException("XmlBackupStorageUnavailable");
        }
    }

    internal static XmlBackupPayload Capture(string directory, CancellationToken token,
        Func<string, FileShare, FileStream?> openExisting) => Capture(directory, token, openExisting, history: false).Payload;

    /// <summary>
    /// The local side of a restore plan (D3.4, D3.6): the portable payload, the history of the same catalog read and the
    /// revisions of both stores, taken by the export's read-only protocol from one consistent snapshot. A missing store
    /// has the revision <see cref="RestoreRevision.Missing"/>; a missing catalog has no history.
    /// </summary>
    internal static XmlRestoreSnapshot CaptureForRestore(string directory, CancellationToken token,
        Func<string, FileShare, FileStream?> openExisting)
    {
        var (payload, catalog, workspace) = Capture(directory, token, openExisting, history: true);
        return new(payload, catalog is null ? XmlHistoryDependencies.None : XmlHistoryDependencies.From(catalog),
            catalog is null ? RestoreRevision.Missing : new(true, XmlRestoreRevisions.Catalog(catalog)),
            XmlRestoreRevisions.Workspace(workspace))
            { LocalState = catalog?.Local ?? CatalogLocalState.Empty, ProtectedOwners = catalog?.History?.ProtectedOwners ?? [] };
    }

    private static (XmlBackupPayload Payload, CatalogConfigurationSnapshot? Catalog, byte[]? Workspace) Capture(string directory,
        CancellationToken token, Func<string, FileShare, FileStream?> openExisting, bool history)
    {
        string workspacePath = Path.Combine(directory, "workspace.json");
        string catalogPath = Path.Combine(directory, "library", "feed.db");
        LocalStoragePath.Require(workspacePath);
        using var workspaceFile = openExisting(workspacePath, FileShare.Read);
        byte[]? workspaceBytes = workspaceFile is null ? null : ReadBytes(workspaceFile);
        var workspace = workspaceBytes is null ? null : ReadWorkspace(workspaceBytes, out _);
        var catalog = ReadCatalog(catalogPath, token, openExisting, history, workspaceFile is null ? () => !Exists(workspacePath) : null);
        return (new(Part(catalog is null ? null : Project(catalog)), Part(workspace)), catalog, workspaceBytes);
    }

    internal static CatalogConfigurationSnapshot? ReadCatalog(string catalogPath, CancellationToken token,
        Func<string, FileShare, FileStream?> openExisting, bool history, Func<bool>? stillCurrent = null)
    {
        LocalStoragePath.Require(catalogPath, "-wal", "-shm", "-journal");
        using var wal = openExisting(catalogPath + "-wal", FileShare.ReadWrite);
        using var sharedMemory = openExisting(catalogPath + "-shm", FileShare.ReadWrite);
        if ((wal is null) != (sharedMemory is null) || Exists(catalogPath + "-journal"))
            throw new IOException("XmlBackupCatalogBusy");
        bool immutable = wal is null;
        FileStream? held;
        try { held = openExisting(catalogPath, immutable ? FileShare.Read : FileShare.ReadWrite); }
        catch (IOException error) when (immutable && (error.HResult & 0xFFFF) == 32)
        {
            // A live writer holds the catalog between its transactions: the open module keeps a handle on it for its whole
            // life (SPB-07D.5). The catalog is not cold, so read a WAL snapshot in a read transaction like the module's own
            // readers. The read-only connection may create the WAL sidecars SQLite needs; it never writes the catalog.
            immutable = false;
            held = openExisting(catalogPath, FileShare.ReadWrite);
        }
        using var catalogFile = held;
        if (catalogFile is null && !immutable)
            throw new InvalidDataException("XmlBackupCatalogIntegrity");
        // A cold catalog can be read without opening WAL sidecars. The main-file handle
        // excludes writers, and the second check excludes an outstanding WAL.
        if (immutable && (Exists(catalogPath + "-wal") || Exists(catalogPath + "-shm") || Exists(catalogPath + "-journal")))
            throw new IOException("XmlBackupCatalogBusy");
        if (catalogFile is null && (Exists(catalogPath) || stillCurrent?.Invoke() == false))
            throw new IOException("XmlBackupSnapshotChanged");
        return catalogFile is null ? null : FeedCatalog.ReadBackupSnapshot(catalogPath, immutable, stillCurrent, token, history);
    }

    private static XmlBackupPart<T> Part<T>(T? value) where T : class =>
        new(value is null ? XmlBackupState.absent : XmlBackupState.present, value);

    internal static FileStream? OpenExisting(string path, FileShare share)
    {
        try { return new FileStream(path, FileMode.Open, FileAccess.Read, share); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static bool Exists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    internal static XmlBackupCatalog Project(CatalogConfigurationSnapshot catalog)
    {
        var semanticIds = catalog.Schema.Fields.Select(field => field.Id).ToHashSet();
        return new(catalog.Groups,
            catalog.Feeds.Select(feed => new XmlBackupFeed(feed.Id, feed.Name, feed.Description, feed.Enabled,
                feed.Fallback, feed.UpdateIntervalMinutes, feed.Groups, feed.Sources.Select(Project).ToArray())).ToArray(),
            new(catalog.Categories, catalog.Schema.Groups, catalog.Schema.Fields),
            catalog.MappingProfiles.Select(profile => new XmlBackupProfile(profile.Id, profile.Feed,
                profile.Revisions.Select(row => new XmlBackupRevision(row.Revision.RevisionId, row.Revision.Number,
                    row.Revision.Created, row.Revision.Plan, row.RecordKeys, row.Revision.Plan.Fields
                        .Select(field => field.FieldId).Where(id => !semanticIds.Contains(id)).ToArray())).ToArray())).ToArray(),
            catalog.UpdatePolicies);
    }

    internal static XmlBackupSource Project(Source source)
    {
        string? address = source.Location.Length == 0 ? null : source.Location;
        if (source.Kind == SourceKind.Http && (source.SecretId is not null || source.PrivateQuery ||
            source.Auth != Authentication.None || source.TrustNetwork || source.TrustedAddresses is { Length: > 0 } ||
            !XmlBackupContract.PublicUrl(source.Location)))
            address = null;
        return new(source.Id, source.Kind, address, source.Archive, source.Entry, source.Pattern,
            source.OldestFirst, source.Auth, source.PrivateQuery);
    }

    // The open handle denies writers, so these bytes are the stored document the revision names.
    internal static byte[] ReadBytes(FileStream stream)
    {
        if (stream.Length is > WorkspaceLimit or 0) throw new InvalidDataException("XmlBackupWorkspaceBudget");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new IOException("XmlBackupSnapshotChanged");
        return bytes;
    }

    internal const int WorkspaceLimit = 512 * 1024;

    internal static XmlBackupWorkspace ReadWorkspace(byte[] bytes, out WorkingFeed? workingFeed)
    {
        using var document = JsonDocument.Parse(bytes, new() { AllowDuplicateProperties = false, MaxDepth = BackupLimits.JsonDepth });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var version) ||
            !version.TryGetInt32(out int schema) || schema is not (1 or 2) ||
            !root.TryGetProperty("section", out var section) || !Enum.TryParse(section.GetString(), out ExplorerSection current) ||
            Enum.GetName(current) != section.GetString() ||
            root.EnumerateObject().Any(p => p.Name is not ("schemaVersion" or "section" or "group" or "search" or "layout")))
            throw new InvalidDataException("XmlBackupWorkspaceVersion");

        T? Read<T>(string name) where T : class =>
            root.TryGetProperty(name, out var value) ? value.Deserialize<T>(StoredJson) : null;
        var layout = Read<WorkLayout>("layout");
        if (schema == 1 && layout is not null) throw new InvalidDataException("XmlBackupWorkspaceVersion");
        workingFeed = layout?.WorkingFeed;
        var analytics = layout?.Analytics;
        return new(schema, current, Read<string>("group"), Read<SearchPreferences>("search"),
            layout is null ? null : new(Sorted(layout.Panels), Sorted(layout.Tables), layout.ViewerPageSize, layout.LibraryFeed,
                layout.Analysis, analytics is null ? null : new(analytics.Duplicates, analytics.Quality,
                    analytics.Rules is null ? null : QualityConfiguration.Read(analytics.Rules),
                    analytics.Structure, analytics.Assortment, analytics.ValuePair, analytics.Timeline),
                layout.UpdateScope, Sorted(layout.XmlTreeModes), layout.MappingLayoutRevision, layout.MappingHideMapped, layout.WorkingFeed?.Id),
            analytics?.Enrichment, analytics?.Exports, analytics?.ImageProfiles?.Select(p =>
                new XmlBackupImageProfile(p.Version, p.Id, p.Name, p.Settings, p.Settings.Network?.AllowPublicHttp == true)).ToArray());
    }

    private static Dictionary<string, T>? Sorted<T>(Dictionary<string, T>? items) =>
        items?.OrderBy(item => item.Key, StringComparer.Ordinal).ToDictionary();
}
