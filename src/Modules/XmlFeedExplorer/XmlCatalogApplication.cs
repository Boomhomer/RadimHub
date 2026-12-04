using RadimHub.Restore;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal enum XmlCatalogCommitPoint { BeforeCommit, AfterCommit }

/// <summary>Applies exactly the confirmed XML projection to a v15 catalog under the coordinator's locks.</summary>
internal static class XmlCatalogApplication
{
    internal static RestoreRevision Run(string database, ReadOnlyMemory<byte> bytes, RestoreRevision original, Guid operation,
        RestoreRevision? expected, CancellationToken token, Action<XmlCatalogCommitPoint>? checkpoint = null)
    {
        if (!original.Exists || !File.Exists(database)) throw new RestorePlanChangedException();
        return Write(database, XmlRestorePlanDocument.ReadCatalog(bytes), original, operation, expected, token, checkpoint);
    }

    internal static XmlRestoreSnapshot Missing { get; } = new(new(new(XmlBackupState.absent), new(XmlBackupState.absent)),
        XmlHistoryDependencies.None, RestoreRevision.Missing, RestoreRevision.Missing);

    internal static RestoreRevision Write(string? database, XmlCatalogCandidate candidate, RestoreRevision original, Guid operation,
        RestoreRevision? expected, CancellationToken token, Action<XmlCatalogCommitPoint>? checkpoint = null)
    {
        var portable = candidate.Projection.Candidate ?? throw new InvalidDataException("XmlRestorePlanInconsistent");
        var requirements = candidate.Projection.Requirements;
        var invalidSources = requirements.Where(row => row.Kind == XmlLocalRequirementKind.SourceCompletion)
            .Select(row => row.Item.Id).ToHashSet();
        var suspensions = requirements.Select(row => new RestoreSuspension(Enum.Parse<RestoreSuspensionKind>(row.Kind.ToString()),
            row.Kind == XmlLocalRequirementKind.PolicyActivation ? row.Item.Owner!.Value : row.Item.Id, operation)).ToArray();
        var protections = candidate.Projection.Protections.SelectMany(row => row.Reasons.Select(reason => (
            Row: new GenerationProtection(row.Generation, Enum.Parse<GenerationProtectionReason>(reason.ToString()), operation),
            row.Snapshots))).ToArray();
        var protectedSnapshots = protections.SelectMany(protection => protection.Snapshots
            .Select(hash => new ProtectedSnapshot(protection.Row, hash))).ToArray();
        var retire = candidate.Projection.Protections.Select(row => row.Generation).ToHashSet();

        return FeedCatalog.WriteRestore(database, operation, trial: expected is null, initialize: !original.Exists, session =>
        {
            token.ThrowIfCancellationRequested();
            var before = FeedCatalog.ReadRestoreContent(session, token);
            if (original.Exists && new RestoreRevision(true, XmlRestoreRevisions.Catalog(before)) != original)
                throw new RestorePlanChangedException();

            var local = !original.Exists ? Missing : new XmlRestoreSnapshot(new(new(XmlBackupState.present, XmlFeedExplorerBackup.Project(before)),
                new(XmlBackupState.absent)), XmlHistoryDependencies.From(before), original, RestoreRevision.Missing)
            {
                LocalState = before.Local ?? CatalogLocalState.Empty,
                ProtectedOwners = before.History!.ProtectedOwners
            };
            XmlRestoreFinal.VerifyCatalogWrite(local, candidate);
            var target = LocalProjection(before, portable, invalidSources);
            FeedCatalog.WriteRestoreConfiguration(session, before, target, invalidSources, token);
            FeedCatalog.WriteLocalState(session, operation, suspensions, protections.Select(row => row.Row), protectedSnapshots);
            FeedCatalog.RetireRestoreGenerations(session, retire);
            return (Target: target, PreviousState: local.LocalState);
        }, (session, applied) =>
        {
            var after = FeedCatalog.ReadRestoreContent(session, token);
            var localState = after.Local!;
            if (FeedCatalog.Pack(after) != FeedCatalog.Pack(applied.Target) ||
                !Equals(session.One("SELECT offered FROM SemanticSchemaOptions WHERE id=1"), 1L) ||
                !localState.Suspensions.ToHashSet().SetEquals(applied.PreviousState.Suspensions.Concat(suspensions)) ||
                !localState.Protections.ToHashSet().SetEquals(applied.PreviousState.Protections.Concat(protections.Select(row => row.Row))) ||
                !(localState.Snapshots ?? []).ToHashSet().SetEquals((applied.PreviousState.Snapshots ?? []).Concat(protectedSnapshots)) ||
                after.History!.Current.Any(generation => retire.Contains(generation.Id)) ||
                invalidSources.Any(source => session.One("SELECT 1 FROM Validators WHERE source=$p0", source.ToString()) is not null))
                throw new InvalidDataException("XmlRestoreResultInconsistent");
            var stamp = new RestoreRevision(true, XmlRestoreRevisions.Catalog(after));
            if (expected is not null && stamp != expected) throw new InvalidDataException("XmlRestoreExpectedRevisionMismatch");
            if (expected is not null) checkpoint?.Invoke(XmlCatalogCommitPoint.BeforeCommit);
            token.ThrowIfCancellationRequested();
            return stamp;
        }, checkpoint is null ? null : () => checkpoint(XmlCatalogCommitPoint.AfterCommit));
    }

    private static CatalogConfigurationSnapshot LocalProjection(CatalogConfigurationSnapshot original, XmlBackupCatalog candidate,
        IReadOnlySet<Guid> invalidSources)
    {
        var oldSources = original.Feeds.SelectMany(feed => feed.Sources).ToDictionary(source => source.Id);
        Source LocalSource(XmlBackupSource source)
        {
            if (invalidSources.Contains(source.Id))
                return new(source.Id, source.Kind, source.Location ?? "", source.Archive, source.Entry, source.Pattern,
                    source.OldestFirst, Auth: source.Auth, PrivateQuery: source.PrivateQuery, ApprovalRequired: true);
            if (!oldSources.TryGetValue(source.Id, out var previous) || XmlFeedExplorerBackup.Project(previous) != source)
                throw new InvalidDataException("XmlRestoreSourceContext");
            return previous;
        }

        var oldRevisions = original.MappingProfiles.SelectMany(profile => profile.Revisions).ToDictionary(row => row.Revision.RevisionId);
        var feeds = Ordered(candidate.Feeds, feed => feed.Id).Select(feed => new Feed(feed.Id, feed.Name,
            feed.Sources.Select(LocalSource).ToArray(), Ordered(feed.Groups, group => group).ToArray(), feed.Description,
            feed.Enabled, feed.Fallback, feed.UpdateIntervalMinutes)).ToArray();
        var profiles = Ordered(candidate.MappingProfiles, profile => profile.Id).Select(profile =>
            new CatalogAuthorProfile(profile.Id, profile.Feed, profile.Revisions.OrderBy(revision => revision.Number).Select(revision =>
                oldRevisions.TryGetValue(revision.Id, out var author) ? author :
                    new(new(profile.Id, revision.Id, profile.Feed, revision.Number, revision.Created, null, revision.Plan), revision.RecordKeys)).ToArray()))
            .ToArray();
        return new(Ordered(candidate.Groups, group => group.Id).ToArray(), feeds,
            candidate.SemanticSchema.Categories.OrderBy(category => category.Key, StringComparer.Ordinal).ToArray(),
            new(1, Ordered(candidate.SemanticSchema.Groups, group => group.Id).ToArray(),
                Ordered(candidate.SemanticSchema.Fields, field => field.Id).ToArray()),
            profiles, Ordered(candidate.UpdatePolicies, policy => policy.Feed).ToArray());
    }

    private static IOrderedEnumerable<T> Ordered<T>(IEnumerable<T> items, Func<T, Guid> id) =>
        items.OrderBy(item => id(item).ToString("D"), StringComparer.Ordinal);
}
