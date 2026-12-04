using RadimHub.Restore;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>
/// Merge of the portable XML catalog (SPB-07D.3.3). It only reads: the candidate is built from the local catalog
/// and the shared identity analysis by <see cref="XmlCatalogRun"/>, and no store is opened or written.
/// <list type="bullet">
/// <item>Local items stay with their own references. Nothing is removed and no local author revision changes.</item>
/// <item>Items taken over replace the local item in place under the same identity. Equal items and earlier copies
/// add nothing, so a repeated import with the same decisions changes nothing.</item>
/// <item>A feed taken over lists the incoming sources in their confirmed order and keeps the local sources it omits
/// after them in their relative order. Where that changes priority or fallback, every kept source needs
/// <see cref="RestoreChoice.KeepLocal"/> on its order conflict. No source is removed or moved to another feed.</item>
/// <item>A current generation whose configuration a taken-over item changes is invalidated and protected
/// (<see cref="XmlGenerationPlanner"/>).</item>
/// </list>
/// </summary>
internal sealed class XmlRestoreMerge : IXmlCatalogMerge
{
    private const string Code = "XmlRestoreMerge";

    public XmlCatalogProjection Merge(XmlRestoreAnalysis analysis, XmlBackupCatalog? local, XmlBackupCatalog? incoming,
        IXmlHistoryDependencies history)
    {
        XmlCatalogRun.Check(Code, RestoreMode.Merge, analysis, local, incoming, history);
        if (incoming is null) return XmlCatalogRun.Unchanged(analysis, local);
        return new Run(analysis, local, incoming, history).Project();
    }

    private sealed class Run(XmlRestoreAnalysis analysis, XmlBackupCatalog? local, XmlBackupCatalog incoming,
        IXmlHistoryDependencies history) : XmlCatalogRun(Code, analysis, local, incoming, history)
    {
        protected override bool Removes => false;

        // Local items keep their place; imported items follow in incoming order.
        protected override void Build()
        {
            Load();
            Import();
        }

        private void Load()
        {
            if (Local is null) return;
            var schema = Local.SemanticSchema;
            foreach (var category in schema.Categories) Categories.Set(XmlIdentity.Category(category.Key), category);
            foreach (var group in schema.Groups) SchemaGroups.Set(new(XmlItemKind.SchemaGroup, group.Id), group);
            foreach (var field in schema.Fields) Fields.Set(new(XmlItemKind.Field, field.Id), field);
            foreach (var group in Local.Groups) Groups.Set(new(XmlItemKind.Group, group.Id), group);
            foreach (var feed in Local.Feeds)
            {
                var identity = new XmlIdentity(XmlItemKind.Feed, feed.Id);
                Feeds.Set(identity, feed);
                LocalLists[identity] = [.. feed.Sources.Select(source => new XmlIdentity(XmlItemKind.Source, source.Id))];
                Lists[identity] = [.. LocalLists[identity]];
                foreach (var source in feed.Sources) Sources.Set(new(XmlItemKind.Source, source.Id), source);
            }
            foreach (var profile in Local.MappingProfiles)
            {
                Profiles.Set(new(XmlItemKind.Profile, profile.Id), profile.Feed);
                foreach (var revision in profile.Revisions)
                    Revisions.Set(new(XmlItemKind.Revision, revision.Id), (profile.Id, revision));
            }
            foreach (var entry in Local.UpdatePolicies) Policies.Set(XmlIdentity.Policy(entry.Feed), entry);
        }

        protected override void List(XmlBackupFeed feed, XmlIdentityMapEntry entry, List<XmlIdentity> listed)
        {
            var item = entry.Result;
            if (entry.Disposition != XmlDisposition.UseIncoming || !LocalLists.TryGetValue(item, out var before))
            {
                Lists[item] = listed;
                return;
            }

            // Local sources that the incoming feed omits stay after the incoming sources in their relative order.
            var retained = before.Where(source => !listed.Contains(source)).ToList();
            var after = listed.Concat(retained).ToList();
            Lists[item] = after;
            Retained[item] = retained;
            // A kept source becomes a fallback behind the incoming sources, or local sources change their relative
            // order: either changes which source is tried first or next, so each kept source needs a decision.
            // Without fallback and with the local order intact, kept sources are never tried and change nothing.
            bool reordered = !after.Where(before.Contains).SequenceEqual(before);
            if (retained.Count == 0 || !(feed.Fallback || reordered)) return;
            foreach (var source in retained)
            {
                var key = new ConflictKey(Target, item.ConflictId, RestoreConflictKind.Reference, source.ConflictId);
                if (Analysis.Decision(key)?.Choice != RestoreChoice.KeepLocal)
                    Conflict(key, feed.Fallback
                        ? "Místní zdroj zůstane za příchozími zdroji jako další záložní zdroj. Potvrďte jeho ponechání v uvedeném pořadí."
                        : "Místní zdroj zůstane za příchozími zdroji a mění se pořadí místních zdrojů. Potvrďte jeho ponechání v uvedeném pořadí.");
            }
        }

        // Invariants of a merge that no decision can change: every local source stays listed by its own feed, and
        // every local author revision stays the same object in the same profile.
        protected override void GuardLocal()
        {
            foreach (var (feed, before) in LocalLists)
                if (!before.All(Lists[feed].Contains)) throw new InvalidOperationException(Failure("Inconsistent"));
            foreach (var profile in Local?.MappingProfiles ?? [])
                foreach (var revision in profile.Revisions)
                {
                    var kept = Revisions.Get(new(XmlItemKind.Revision, revision.Id));
                    if (kept.Profile != profile.Id || !ReferenceEquals(kept.Revision, revision))
                        throw new InvalidOperationException(Failure("Inconsistent"));
                }
        }
    }
}
