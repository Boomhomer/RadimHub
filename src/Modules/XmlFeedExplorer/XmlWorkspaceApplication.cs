using RadimHub.Restore;
using RadimHub.Storage;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal enum XmlWorkspacePublishPoint { BeforePublish, AfterPublish }
internal enum XmlFileRollbackPoint { BeforeWorkspace, AfterWorkspace, BeforeCatalogOpen, BeforeCatalogMove, AfterCatalogMove }

/// <summary>Converts a confirmed workspace projection to the module's on-disk format.</summary>
internal static class XmlWorkspaceApplication
{
    internal static void Rollback(string path, VerifiedRecoveryCopy? copy, RestoreRevision expected,
        RestoreRevision original, Action<XmlFileRollbackPoint>? checkpoint)
    {
        var document = new DocumentFile(path);
        byte[] live;
        string identity;
        using (var current = XmlFeedExplorerBackup.OpenExisting(path, FileShare.Read) ?? throw WorkspaceMismatch())
        {
            live = XmlFeedExplorerBackup.ReadBytes(current);
            RequireRevision(live, expected);
            identity = WorkJournal.Identity(current);
        }

        void CheckBeforeMutation()
        {
            checkpoint?.Invoke(XmlFileRollbackPoint.BeforeWorkspace);
            LocalStoragePath.Require(path, ".write.lock");
        }

        if (original.Exists)
        {
            var bytes = copy?.ReadAllBytes() ?? throw new InvalidDataException("XmlRestoreWorkspaceCopyRequired");
            RequireRevision(bytes, original);
            try
            {
                document.Write(DocumentRevision.Of(live), bytes, () =>
                {
                    CheckBeforeMutation();
                    using var current = XmlFeedExplorerBackup.OpenExisting(path, FileShare.Read) ?? throw WorkspaceMismatch();
                    if (WorkJournal.Identity(current) != identity) throw WorkspaceMismatch();
                });
            }
            catch (DocumentChangedException) { throw WorkspaceMismatch(); }
        }
        else
        {
            using var writer = document.AcquireWriter();
            CheckBeforeMutation();
            using var file = WorkJournal.Open(path, mutable: true, exclusive: true) ?? throw WorkspaceMismatch();
            if (WorkJournal.Identity(file) != identity) throw WorkspaceMismatch();
            RequireRevision(XmlFeedExplorerBackup.ReadBytes(file), expected);
            WorkJournal.Delete(file);
        }
        checkpoint?.Invoke(XmlFileRollbackPoint.AfterWorkspace);
    }

    private static void RequireRevision(byte[]? bytes, RestoreRevision revision)
    {
        if (XmlRestoreRevisions.Workspace(bytes) != revision) throw WorkspaceMismatch();
    }

    private static RestoreEvidenceMismatchException WorkspaceMismatch() => new("XmlRestoreWorkspaceRevisionMismatch");

    internal static RestoreRevision Run(XmlRestorePlanner planner, byte[]? originalBytes, ReadOnlyMemory<byte> candidate,
        RestoreRevision original, RestoreRevision? expected, CancellationToken token, Action<XmlWorkspacePublishPoint>? checkpoint)
    {
        token.ThrowIfCancellationRequested();
        if (XmlRestoreRevisions.Workspace(originalBytes) != original) throw new RestorePlanChangedException();
        var confirmed = XmlRestorePlanDocument.ReadWorkspace(candidate);
        var workspace = confirmed.Projection.Candidate;
        if (workspace is null && original.Exists) throw new InvalidDataException("XmlRestorePlanInconsistent");
        WorkingFeed? originalWorkingFeed = null;
        var local = originalBytes is null ? null : XmlFeedExplorerBackup.ReadWorkspace(originalBytes, out originalWorkingFeed);
        byte[]? bytes = workspace is null ? null : Encode(workspace, confirmed, local);
        var result = XmlRestoreRevisions.Workspace(bytes);
        if (bytes is not null && local is not null && originalWorkingFeed == confirmed.WorkingFeed &&
            XmlRestoreGraph.Canonical(local) == XmlRestoreGraph.Canonical(XmlFeedExplorerBackup.ReadWorkspace(bytes, out _)))
            result = original;
        else if (bytes?.Length > XmlFeedExplorerBackup.WorkspaceLimit)
            throw new InvalidDataException("XmlBackupWorkspaceBudget");
        if (expected is null) return result;
        if (result != expected) throw new InvalidDataException("XmlRestoreExpectedRevisionMismatch");

        void CheckCatalog()
        {
            token.ThrowIfCancellationRequested();
            if (workspace is null) return;
            var snapshot = planner.ReadCatalog(token, history: false);
            var catalog = snapshot is null ? null : XmlFeedExplorerBackup.Project(snapshot);
            XmlBackupValidation.Check(new(catalog is null ? new(XmlBackupState.absent) : new(XmlBackupState.present, catalog),
                new(XmlBackupState.present, workspace)));
            if (XmlRestoreWorkspace.WorkingFeed(workspace, catalog) != confirmed.WorkingFeed)
                throw new RestorePlanChangedException();
        }

        if (result == original)
        {
            CheckCatalog();
            return result;
        }

        try
        {
            var file = new DocumentFile(planner.WorkspacePath);
            file.Write(originalBytes is null ? default : DocumentRevision.Of(originalBytes), bytes!, () =>
            {
                checkpoint?.Invoke(XmlWorkspacePublishPoint.BeforePublish);
                LocalStoragePath.Require(planner.WorkspacePath, ".write.lock");
                CheckCatalog();
            });
        }
        catch (DocumentChangedException)
        {
            throw new RestorePlanChangedException();
        }
        checkpoint?.Invoke(XmlWorkspacePublishPoint.AfterPublish);
        return result;
    }

    private static byte[] Encode(XmlBackupWorkspace workspace, XmlWorkspaceCandidate confirmed, XmlBackupWorkspace? local)
    {
        var pending = confirmed.Projection.PublicHttpApprovals.Select(item => item.Id).ToHashSet();
        var localImages = (local?.ImageProfiles ?? []).ToDictionary(profile => profile.Id);
        ProductImageProfile StoreImage(XmlBackupImageProfile profile)
        {
            var settings = profile.Settings;
            if (settings.Network is { } network)
            {
                bool approved = profile.RequiresPublicHttpApproval && !pending.Contains(profile.Id) &&
                    localImages.TryGetValue(profile.Id, out var previous) && previous.Settings.Network?.AllowPublicHttp == true &&
                    XmlRestoreGraph.Canonical(previous) == XmlRestoreGraph.Canonical(profile);
                settings = settings with { Network = network with { AllowPublicHttp = approved } };
            }
            return new(profile.Version, profile.Id, profile.Name, settings);
        }

        var layout = workspace.Layout;
        var analytics = layout?.Analytics;
        AnalyticsPreferences? preferences = null;
        if (analytics is not null || workspace.EnrichmentPresets is not null || workspace.ExportProfiles is not null ||
            workspace.ImageProfiles is not null)
            preferences = new(analytics?.Duplicates, analytics?.Quality, analytics?.Rules?.Write(), analytics?.Structure,
                analytics?.Assortment, analytics?.ValuePair, analytics?.Timeline, workspace.EnrichmentPresets,
                workspace.ExportProfiles, workspace.ImageProfiles?.Select(StoreImage).ToArray());

        // The stored schema nests all three libraries inside Layout.Analytics.
        WorkLayout? stored = layout is null
            ? preferences is null ? null : new(null, null, Analytics: preferences)
            : new(layout.Panels, layout.Tables, layout.ViewerPageSize, layout.LibraryFeed, layout.Analysis, preferences,
                layout.UpdateScope, layout.XmlTreeModes, layout.MappingLayoutRevision, layout.MappingHideMapped, confirmed.WorkingFeed);
        return ExplorerSettings.Encode(workspace.SchemaVersion, workspace.Section, workspace.Group, workspace.Search, stored);
    }
}
