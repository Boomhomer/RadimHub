using RadimHub.Restore;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>
/// Replace of the portable XML catalog (SPB-07D.3.4). It only reads: the candidate is built from the incoming catalog,
/// the local items the result keeps and the shared identity analysis by <see cref="XmlCatalogRun"/>; no store is
/// opened or written.
/// <list type="bullet">
/// <item>The result follows the incoming catalog and its order: new, copied and taken-over items come from it with
/// references remapped by the map. Equal items, earlier copies and items kept with
/// <see cref="RestoreChoice.KeepLocal"/> are the local objects with their own references. Author revisions are never
/// taken over, so none changes under its ID.</item>
/// <item>A feed lists exactly its sources in the result, in the confirmed order; <see cref="XmlCatalogProjection.SourceOrders"/>
/// shows every changed order. Sources never move to another feed.</item>
/// <item>Every local item missing from the result is removed and listed in <see cref="XmlCatalogProjection.Removals"/>
/// with its local data. Removing an item with history (<see cref="IXmlHistoryDependencies"/>) is a conflict without
/// a choice that allows it; the safe way out is a merge. History is never removed to let a replace pass.</item>
/// <item>An absent incoming catalog leaves the local catalog unchanged; a present empty catalog removes every local
/// item, which the history may block.</item>
/// <item>A current generation of a remaining feed whose source, mapping, record keys or index definition changes is
/// invalidated and protected (<see cref="XmlGenerationPlanner"/>).</item>
/// </list>
/// </summary>
internal sealed class XmlRestoreReplace : IXmlCatalogReplace
{
    private const string Code = "XmlRestoreReplace";

    public XmlCatalogProjection Replace(XmlRestoreAnalysis analysis, XmlBackupCatalog? local, XmlBackupCatalog? incoming,
        IXmlHistoryDependencies history)
    {
        XmlCatalogRun.Check(Code, RestoreMode.Replace, analysis, local, incoming, history);
        if (incoming is null) return XmlCatalogRun.Unchanged(analysis, local);
        return new Run(analysis, local, incoming, history).Project();
    }

    private sealed class Run : XmlCatalogRun
    {
        private readonly Dictionary<string, SemanticCategory> _categories = [];
        private readonly Dictionary<Guid, SemanticGroup> _schemaGroups = [];
        private readonly Dictionary<Guid, SemanticField> _fields = [];
        private readonly Dictionary<Guid, FeedGroup> _groups = [];
        private readonly Dictionary<Guid, XmlBackupFeed> _feeds = [];
        private readonly Dictionary<Guid, XmlBackupSource> _sources = [];
        private readonly Dictionary<Guid, Guid> _profiles = [];
        private readonly Dictionary<Guid, (Guid Profile, XmlBackupRevision Revision)> _revisions = [];
        private readonly Dictionary<Guid, PolicyEntry> _policies = [];

        internal Run(XmlRestoreAnalysis analysis, XmlBackupCatalog? local, XmlBackupCatalog incoming, IXmlHistoryDependencies history)
            : base(Code, analysis, local, incoming, history)
        {
            if (local is null) return;
            foreach (var category in local.SemanticSchema.Categories) _categories.Add(category.Key, category);
            foreach (var group in local.SemanticSchema.Groups) _schemaGroups.Add(group.Id, group);
            foreach (var field in local.SemanticSchema.Fields) _fields.Add(field.Id, field);
            foreach (var group in local.Groups) _groups.Add(group.Id, group);
            foreach (var feed in local.Feeds)
            {
                _feeds.Add(feed.Id, feed);
                foreach (var source in feed.Sources) _sources.Add(source.Id, source);
            }
            foreach (var profile in local.MappingProfiles)
            {
                _profiles.Add(profile.Id, profile.Feed);
                foreach (var revision in profile.Revisions) _revisions.Add(revision.Id, (profile.Id, revision));
            }
            foreach (var entry in local.UpdatePolicies) _policies.Add(entry.Feed, entry);
        }

        protected override bool Removes => true;

        // The result order is the incoming order; the local order of each feed's sources is kept for the preview.
        protected override void Build()
        {
            foreach (var feed in Local?.Feeds ?? [])
                LocalLists[new(XmlItemKind.Feed, feed.Id)] = [.. feed.Sources.Select(source => new XmlIdentity(XmlItemKind.Source, source.Id))];
            Import();
        }

        // An imported feed lists exactly the incoming sources it owns, as the map resolves them.
        protected override void List(XmlBackupFeed feed, XmlIdentityMapEntry entry, List<XmlIdentity> listed) =>
            Lists[entry.Result] = listed;

        // The local object behind an equal item, an earlier copy or a kept item, with its own references. A kept feed
        // lists its local sources; the analysis requires each of them in the result.
        protected override void Keep(XmlIdentityMapEntry entry)
        {
            var item = entry.Result;
            switch (item.Kind)
            {
                case XmlItemKind.Category: Categories.Set(item, Find(_categories, item.Key!)); break;
                case XmlItemKind.SchemaGroup: SchemaGroups.Set(item, Find(_schemaGroups, item.Id)); break;
                case XmlItemKind.Field: Fields.Set(item, Find(_fields, item.Id)); break;
                case XmlItemKind.Group: Groups.Set(item, Find(_groups, item.Id)); break;
                case XmlItemKind.Source: Sources.Set(item, Find(_sources, item.Id)); break;
                case XmlItemKind.Profile: Profiles.Set(item, Find(_profiles, item.Id)); break;
                case XmlItemKind.Revision: Revisions.Set(item, Find(_revisions, item.Id)); break;
                case XmlItemKind.Policy: Policies.Set(item, Find(_policies, item.Id)); break;
                case XmlItemKind.Feed:
                    Feeds.Set(item, Find(_feeds, item.Id));
                    Lists[item] = [.. LocalLists[item]];
                    break;
                default: throw new InvalidOperationException(Failure("Inconsistent"));
            }
        }

        private TValue Find<TKey, TValue>(Dictionary<TKey, TValue> items, TKey key) where TKey : notnull =>
            items.TryGetValue(key, out var value) ? value : throw new InvalidOperationException(Failure("Inconsistent"));

        // Every revision the result keeps from the local catalog is the same object in the same profile.
        protected override void GuardLocal()
        {
            foreach (var (item, value) in Revisions.Items)
            {
                if (Imported.Contains(item)) continue;
                var local = Find(_revisions, item.Id);
                if (local.Profile != value.Profile || !ReferenceEquals(local.Revision, value.Revision))
                    throw new InvalidOperationException(Failure("Inconsistent"));
            }
        }
    }
}
